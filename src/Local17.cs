// Timestream v1.7, local pass 2 (user GO, 2026-12-18). Local-first only: no scraping, no unofficial NetEase endpoints, no Overwolf;
// ImpactEngine, RankedImpact and subroles.json are only read.
// - Replay markers: the ⏱ marks in data\replays.json get a kind (death, ult ready / used, round, clip, note); times seek your
//   attached video (or copy the time + Replay ID), the same as before. Map markers stay in my-markers.json (a different thing).
// - Local analytics: survival and fight pacing, ult timing (from your markers), role-relative per-10 deltas, round pacing, each with
//   a confidence tag and its sample size; replay matrices only the game's servers have are listed as "Not captured locally".
// - COPY AI VOD PROMPT: one match as a prompt + JSON (your numbers, your markers, the role baseline) with every other player's name,
//   your own name and long ids scrubbed out.
// - Cross-tab: one "your history" chip (HEROES, TIER & META, COUNTERS), MY POOL's QP + RANKED scope and 3-game guard.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ replay markers
        internal static readonly string[][] MarkKinds = {
            new[] { "note", "Note" }, new[] { "death", "Death" }, new[] { "ultready", "Ult ready" }, new[] { "ult", "Ult used" },
            new[] { "round", "Round start" }, new[] { "clip", "Clip" } };
        static string MarkKindLabel(string k) { var m = MarkKinds.FirstOrDefault(x => x[0] == k); return m != null ? m[1] : "Note"; }
        static string MarkKindOf(object mark) { string k = J.S(mark, "k"); if (k != "") return k; return J.S(mark, "dc") != "" ? "death" : "note"; }
        static string MarkIcon(string k) { return k == "death" ? "☠" : k == "ult" ? "★" : k == "ultready" ? "☆" : k == "round" ? "⚑" : k == "clip" ? "🎬" : "⏱"; }

        // adds one marker to this game's saved replay (saving it to your list, like a ⏱ note does); "" = ok, else why not
        internal string AddMarker(string id, string at, string kind, string note, string deathCause)
        {
            string st = NormalizeStamp(at ?? ""); note = (note ?? "").Trim();
            if (st == "") return "Type a time like 3:40.";
            if (!MarkKinds.Any(x => x[0] == kind)) kind = "note";
            if (note == "" && kind == "note") return "Type what happened.";
            var e = SavedEntry(id); if (e == null) return "That game isn't in your list.";
            var mk = new Dictionary<string, object> { { "at", st }, { "n", note != "" ? note : MarkKindLabel(kind) }, { "k", kind } };
            if (kind == "death" && !string.IsNullOrEmpty(deathCause)) mk["dc"] = deathCause;
            var l = J.A(e, "marks").ToList(); l.Add(mk); e["marks"] = l.Take(50).ToArray();
            if (!SaveReplays()) return "Couldn't save replays.json.";
            if (kind == "death" && !string.IsNullOrEmpty(deathCause)) ScheduleLocalRebuild();
            return "";
        }
        int MarkerCount(string id) { return J.A(J.G(ReplaySaved, id), "marks").Length; }

        string markerKind = "note";
        FrameworkElement ReplayMarkerEditor(string id)
        {
            var s = new StackPanel { Tag = "coach:markers", Margin = new Thickness(0, 6, 0, 0) };
            var marks = J.A(J.G(ReplaySaved, id), "marks").OrderBy(x => StampSec(J.S(x, "at"))).ToList();
            foreach (var m in marks)
            {
                string k = MarkKindOf(m);
                var r = U.Row(StampChip(id, J.S(m, "at")), U.T(" " + MarkIcon(k) + " ", 12, k == "death" ? (Brush)P.Red : k.StartsWith("ult") ? P.Yellow : P.Dim),
                    StampText(MarkKindLabel(k) + (J.S(m, "n") != "" && J.S(m, "n") != MarkKindLabel(k) ? ": " + J.S(m, "n") : ""), id, 12, P.Text));
                r.Tag = "coach:marker"; r.Margin = new Thickness(-3, 0, 0, 1); s.Children.Add(r);
            }
            if (marks.Count == 0) { var t = U.T("No markers yet. Add deaths, ult windows, round starts or clips; times open your video when one is attached.", 11.5, P.Dim2); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t); }
            var at = new TextBox { Width = 62, FontSize = 12.5, ToolTip = "Time in the replay, like 3:40", Tag = "coach:marker:at" };
            var nt = new TextBox { Width = 150, FontSize = 12.5, MaxLength = 120, Tag = "coach:marker:n", ToolTip = "Optional note" };
            var kd = new ComboBox { FontSize = 12.5, MinWidth = 104, Tag = "coach:marker:k" };
            foreach (var k in MarkKinds) kd.Items.Add(new ComboBoxItem { Content = k[1], Tag = k[0] });
            kd.SelectedIndex = Math.Max(0, Array.FindIndex(MarkKinds, x => x[0] == markerKind));
            kd.SelectionChanged += (o0, e0) => { var it = kd.SelectedItem as ComboBoxItem; if (it != null) markerKind = (string)it.Tag; };
            Action add = () =>
            {
                string why = AddMarker(id, at.Text, markerKind, nt.Text, "");
                if (why != "") { SetLiveNote(why, P.Orange); return; }
                RenderLive();
            };
            nt.KeyDown += (o0, e0) => { if (e0.Key == System.Windows.Input.Key.Enter) { add(); e0.Handled = true; } };
            var row = U.Wrap(); row.Margin = new Thickness(-5, 4, 0, 0);
            var ab = U.Button("+ Marker", add); ab.Tag = "coach:marker:add";
            foreach (var el in new FrameworkElement[] { U.Field(at), kd, U.Field(nt), ab }) { el.Margin = new Thickness(5, 0, 1, 4); row.Children.Add(el); }
            s.Children.Add(row);
            return s;
        }

        // ------------------------------------------------------------ 1.7.0-local: round / fight timeline bar (click a tick to seek or copy)
        // your markers grouped into fights: events less than FightGap s apart, in the same round (round markers split rounds)
        internal const double FightGap = 20;
        internal class FightSeg { public int N, Round; public double Start, End; public List<TimelineEvent> Ev = new List<TimelineEvent>(); }
        internal static string EvKind(TimelineEvent e) { return e.Type == "ult" ? (e.Data.StartsWith("ready") ? "ultready" : "ult") : e.Type; }
        internal static List<double> RoundStarts(LocalTimelineRecord rec) { return rec == null ? new List<double>() : rec.Events.Where(e => e.Type == "round" && e.At >= 0).Select(e => e.At).OrderBy(x => x).ToList(); }
        internal static List<FightSeg> MarkerSequence(LocalTimelineRecord rec)
        {
            var o = new List<FightSeg>(); if (rec == null) return o;
            var rs = RoundStarts(rec);
            Func<double, int> roundOf = at => rs.Count == 0 ? 0 : rs.Count(x => x > 0 && x <= at) + 1;   // before the first round marker = round 1
            FightSeg cur = null;
            foreach (var e in rec.Events.Where(e => e.At >= 0 && e.Type != "round").OrderBy(e => e.At))
            {
                int r = roundOf(e.At);
                if (cur == null || e.At - cur.End > FightGap || r != cur.Round) { cur = new FightSeg { N = o.Count + 1, Round = r, Start = e.At, End = e.At }; o.Add(cur); }
                cur.End = e.At; cur.Ev.Add(e);
            }
            return o;
        }
        internal static string FightLine(FightSeg f)
        {
            var parts = f.Ev.GroupBy(EvKind).Select(g => (g.Count() > 1 ? g.Count() + "× " : "") + MarkKindLabel(g.Key).ToLowerInvariant());
            return "Fight " + f.N + (f.Round > 0 ? " (round " + f.Round + ")" : "") + " " + Clock(f.Start) + (f.End > f.Start ? "–" + Clock(f.End) : "") + ": " + string.Join(", ", parts);
        }
        static Brush KindBrush(string k) { return k == "death" ? (Brush)P.Red : k == "ult" ? P.Yellow : k == "ultready" ? P.Orange : k == "round" ? P.Blue : k == "clip" ? P.Purple : P.Dim; }
        internal const string NotCapturedLine = "Who killed whom · Damage by ability · Healing received · Damage boost received: " + LocalTimelineRecord.NotCaptured;

        FrameworkElement ReplayTimelineBar(string id, LocalTimelineRecord rec)
        {
            var s = new StackPanel { Tag = "coach:scrub", Margin = new Thickness(0, 10, 0, 4) };
            var evs = rec.Events.Where(e => e.At >= 0).OrderBy(e => e.At).ToList();
            var head = U.Wrap();
            var ht = U.T("TIMELINE", 11, P.Dim2, FontWeights.Bold); ht.Margin = new Thickness(0, 0, 12, 0); ht.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ht);
            foreach (var k in MarkKinds)
            {
                var lg = U.Row(new Border { Width = 4, Height = 10, Background = KindBrush(k[0]), CornerRadius = new CornerRadius(1), VerticalAlignment = VerticalAlignment.Center }, U.T(" " + k[1], 10.5, P.Dim2));
                lg.Margin = new Thickness(0, 0, 10, 0); head.Children.Add(lg);
            }
            s.Children.Add(head);
            if (evs.Count == 0)
            {
                var t = U.T("No markers yet: add your deaths and ults below and they show here as a bar you can click.", 11.5, P.Dim2);
                t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); t.Tag = "coach:scrub:empty"; s.Children.Add(t);
                return s;
            }
            double dur = !double.IsNaN(rec.DurationSec) && rec.DurationSec > 0 ? Math.Max(rec.DurationSec, evs.Last().At + 5) : evs.Last().At + 30;
            var rs = RoundStarts(rec); var fights = MarkerSequence(rec);
            // the bar: rounds as alternating bands, fights as soft spans, markers as ticks; positions are set once the width is known
            var cv = new Canvas { Height = 30, ClipToBounds = true, Background = P.B("#FFFFFF", 0.03), Margin = new Thickness(0, 4, 0, 0), Tag = "coach:scrub:bar" };
            var place = new List<Action<double>>();
            var bounds = new List<double> { 0 }; bounds.AddRange(rs.Where(x => x > 0)); bounds.Add(dur);
            for (int i = 0; i + 1 < bounds.Count; i++)
            {
                double a = bounds[i], b = bounds[i + 1]; if (b <= a) continue;
                var band = new Border { Height = 30, Background = P.B("#6AA8F7", i % 2 == 0 ? 0.05 : 0.10), Tag = "coach:scrub:round" };
                if (rs.Count > 0) band.ToolTip = "Round " + (i + 1) + ": " + Clock(a) + "–" + Clock(b);
                cv.Children.Add(band); place.Add(w => { Canvas.SetLeft(band, w * a / dur); band.Width = Math.Max(1, w * (b - a) / dur); });
            }
            foreach (var f in fights)
            {
                var fs = f; var span = new Border { Height = 6, Background = P.B("#F2636F", 0.30), CornerRadius = new CornerRadius(3), Tag = "coach:scrub:fight", ToolTip = FightLine(f) };
                Canvas.SetTop(span, 22); cv.Children.Add(span);
                place.Add(w => { Canvas.SetLeft(span, Math.Max(0, w * fs.Start / dur - 3)); span.Width = Math.Max(6, w * (fs.End - fs.Start) / dur + 6); });
            }
            foreach (var e in evs)
            {
                string k = EvKind(e), st = Clock(e.At); var ev = e;
                var tick = new Border { Width = 4, Height = 18, Background = KindBrush(k), CornerRadius = new CornerRadius(1), Cursor = System.Windows.Input.Cursors.Hand, Tag = "coach:tick:" + k,
                    ToolTip = st + "  " + MarkKindLabel(k) + (e.Data != "" && !e.Data.StartsWith("used") && !e.Data.StartsWith("ready") ? ": " + e.Data : "") + "\n" + (VideoOf(id) != "" ? "Click: play your video from " + st : "Click: copy " + st + " + the Replay ID") };
                Canvas.SetTop(tick, 2); cv.Children.Add(tick);
                U.Click(tick, () => { mapScrub = ev.At; ClickStamp(id, st); });   // 2.0: the 2D map follows
                place.Add(w => Canvas.SetLeft(tick, Math.Min(w - 4, Math.Max(0, w * ev.At / dur - 2))));
            }
            cv.SizeChanged += (o0, e0) => { double w = e0.NewSize.Width; if (w > 0) foreach (var a in place) a(w); };
            s.Children.Add(cv);
            var ax = U.Cols(1, 1); ax.Margin = new Thickness(0, 1, 0, 0);
            ax.Children.Add(U.At(U.T("0:00", 10, P.Dim2), 0));
            var endT = U.T(Clock(dur) + (double.IsNaN(rec.DurationSec) ? " (from your markers)" : ""), 10, P.Dim2); endT.HorizontalAlignment = HorizontalAlignment.Right; ax.Children.Add(U.At(endT, 1));
            s.Children.Add(ax);
            // fight chips: click to seek to the fight's start
            var fr = U.Wrap(); fr.Margin = new Thickness(-3, 3, 0, 0);
            foreach (var f in fights.Take(12))
            {
                string st = Clock(f.Start);
                var chip = U.Chip("F" + f.N + " " + st + (f.Ev.Any(x => x.Type == "death") ? " ☠" + f.Ev.Count(x => x.Type == "death") : "") + (f.Ev.Any(x => EvKind(x) == "ult") ? " ★" : ""), P.Text, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.10), 10.5);
                chip.Tag = "coach:fight"; chip.Cursor = System.Windows.Input.Cursors.Hand; chip.Margin = new Thickness(3, 0, 3, 3); chip.ToolTip = FightLine(f) + "\nClick: seek / copy " + st;
                var ff = f; U.Click(chip, () => { mapFight = ff.N; mapScrub = ff.End; ClickStamp(id, st); }); fr.Children.Add(chip);
            }
            if (fights.Count > 12) fr.Children.Add(U.T("+" + (fights.Count - 12) + " more", 10.5, P.Dim2));
            s.Children.Add(fr);
            return s;
        }

        // ------------------------------------------------------------ local analytics dimensions
        internal class CoachDim { public string Name, Value, Conf, Sample; }
        static string Clock(double s) { return CoachsRead.Clock(s); }
        internal static List<CoachDim> CoachDimensions(LocalTimelineRecord rec)
        {
            var o = new List<CoachDim>();
            if (rec == null) return o;
            double dur = rec.DurationSec; bool full = rec.Sources.Contains("your match page") || rec.Sources.Contains("your confirmed scoreboard line");
            string lineConf = rec.Me.Count == 0 ? "—" : full ? "HIGH" : "LOW";
            double usualN = rec.CtxOr("usualN"), lobbyN = rec.CtxOr("lobbyN");
            // survival pacing: time between deaths, against your usual on this hero
            double deaths = rec.MeNum("deaths");
            if (!double.IsNaN(deaths) && !double.IsNaN(dur) && dur >= 120)
            {
                double every = deaths > 0 ? dur / deaths : double.NaN, u10 = rec.CtxOr("usualD10");
                string val = deaths <= 0 ? "no deaths" : "a death every " + Clock(every);
                if (!double.IsNaN(u10) && u10 > 0) val += " (usual every " + Clock(600 / u10) + ")";
                o.Add(new CoachDim { Name = "Survival pacing", Value = val, Conf = lineConf, Sample = !double.IsNaN(usualN) ? "usual from " + usualN + " games on this hero" : "this game only" });
            }
            else o.Add(new CoachDim { Name = "Survival pacing", Value = "—", Conf = "—", Sample = "no stat line" });
            // fight pacing: eliminations you were in (kills + assists) per 10 min, against this lobby's role
            double k = rec.MeNum("kills"), a = rec.MeNum("assists");
            if (!double.IsNaN(k) && !double.IsNaN(a) && !double.IsNaN(dur) && dur >= 120)
            {
                double ka10 = (k + a) / (dur / 600.0), l = rec.CtxOr("lobbyKA10");
                o.Add(new CoachDim { Name = "Fight pacing", Value = ka10.ToString("0.0", CultureInfo.InvariantCulture) + " kills + assists / 10 min" + (!double.IsNaN(l) ? " (lobby " + l.ToString("0.0", CultureInfo.InvariantCulture) + ")" : ""),
                    Conf = lineConf, Sample = !double.IsNaN(lobbyN) ? "lobby: " + lobbyN + " " + (rec.Role != "" ? rec.Role.ToLowerInvariant() + "s" : "players") : "no lobby numbers" });
            }
            else o.Add(new CoachDim { Name = "Fight pacing", Value = "—", Conf = "—", Sample = "no stat line" });
            // ult timing: only from your markers (the game's own ult log is server-only)
            var used = rec.Events.Where(e => e.Type == "ult" && e.Data.Contains("used")).OrderBy(e => e.At).ToList();
            if (used.Count > 0)
            {
                string v = used.Count + " ult" + (used.Count == 1 ? "" : "s") + ", first at " + Clock(used[0].At);
                if (used.Count >= 2) v += ", every " + Clock((used[used.Count - 1].At - used[0].At) / (used.Count - 1));
                o.Add(new CoachDim { Name = "Ult timing", Value = v + "; value " + LocalTimelineRecord.NotCaptured.ToLowerInvariant(), Conf = used.Count >= 2 ? "MED" : "LOW", Sample = used.Count + " marker" + (used.Count == 1 ? "" : "s") });
            }
            else o.Add(new CoachDim { Name = "Ult timing", Value = "— (add Ult markers to see it)", Conf = "—", Sample = "0 markers" });
            // rounds: time between your round markers
            var rounds = rec.Events.Where(e => e.Type == "round").OrderBy(e => e.At).ToList();
            if (rounds.Count >= 2)
                o.Add(new CoachDim { Name = "Round pacing", Value = string.Join(" · ", rounds.Zip(rounds.Skip(1), (x, y) => Clock(y.At - x.At))), Conf = "MED", Sample = rounds.Count + " round markers" });
            // role-relative per-10 deltas (the factor strip's numbers, counted)
            int up = (int)rec.CtxOr("factorsUp"), down = (int)rec.CtxOr("factorsDown"), all = (int)rec.CtxOr("factorsN");
            if (all > 0) o.Add(new CoachDim { Name = "Against your role", Value = up + " of " + all + " stats clearly better, " + down + " clearly worse", Conf = lineConf, Sample = !double.IsNaN(lobbyN) ? "lobby: " + lobbyN + " players" : "Impact drivers" });
            var capd = CapturedItems(rec.Inbox); var left = new[] { "who killed whom", "ability use", "healing received", "damage boost" }.Where(x => !capd.Contains(x)).ToList();
            o.Add(new CoachDim { Name = "Replay matrices", Value = (capd.Count > 0 ? "From your collector file: " + string.Join(", ", capd) + (left.Count > 0 ? ". " : "") : "")
                + (left.Count > 0 ? (capd.Count > 0 ? string.Join(", ", left) : "Who killed whom, ability use, healing received, damage boost") + ": " + LocalTimelineRecord.NotCaptured : ""),
                Conf = capd.Count > 0 ? "MED" : "—", Sample = capd.Count > 0 ? "collector file" : "collector / match detail screen" });
            return o;
        }
        FrameworkElement CoachDimsBlock(LocalTimelineRecord rec)
        {
            var s = new StackPanel { Tag = "coach:dims", Margin = new Thickness(0, 10, 0, 0) };
            s.Children.Add(U.T("LOCAL ANALYTICS", 11, P.Dim2, FontWeights.Bold));
            foreach (var d in CoachDimensions(rec).Where(x => x.Name != "Replay matrices"))   // 2.0: one quiet "Not recorded" line under the board instead
            {
                var g = U.Cols(-130, 1, -48); g.Margin = new Thickness(0, 2, 0, 0); g.Tag = "coach:dim";
                g.Children.Add(U.At(U.T(d.Name, 12, P.Dim), 0));
                var v = U.T(d.Value, 12, d.Value.StartsWith("—") ? P.Dim2 : P.Text); v.TextWrapping = TextWrapping.Wrap; v.ToolTip = "Sample: " + d.Sample; g.Children.Add(U.At(v, 1));
                Brush cb = d.Conf == "HIGH" ? (Brush)P.Green : d.Conf == "MED" ? P.Yellow : d.Conf == "LOW" ? P.Orange : P.Dim2;
                var c = U.T(d.Conf, 10.5, cb, FontWeights.Bold); c.HorizontalAlignment = HorizontalAlignment.Right; c.ToolTip = "Confidence. Sample: " + d.Sample; g.Children.Add(U.At(c, 2));
                s.Children.Add(g);
            }
            return s;
        }

        // ------------------------------------------------------------ COPY AI VOD PROMPT (no other player's name, no ids)
        // every name this PC knows for other players (loaded scoreboards, saved screen reads) plus your own name and id
        internal List<string> ScrubNames()
        {
            var n = new List<string>();
            foreach (var b in liveBoards.Values) foreach (var p in b.Players) n.Add(J.S(p, "name"));
            try { foreach (var e in LoadHistory()) foreach (var p in J.A(e, "players")) n.Add(J.S(p, "name")); } catch { }
            if (curRows != null) foreach (var r in curRows) n.Add(r.Name);
            n.Add(J.S(J.G(D, "player"), "name")); n.Add(J.S(cfg, "player_name"));
            return n.Where(x => x != null && x.Trim().Length >= 2).Select(x => x.Trim()).Distinct().OrderByDescending(x => x.Length).ToList();
        }
        internal static string Scrub(string text, IEnumerable<string> names)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            foreach (var nm in names) text = Regex.Replace(text, Regex.Escape(nm), "[player]", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\d{7,}", "[id]");                     // UIDs, replay ids, match keys
            text = Regex.Replace(text, @"[\w.+-]+@[\w-]+\.[\w.]+", "[email]");
            return text;
        }
        internal string CoachVodPrompt(string id, string mode, string map, string outc)
        {
            var rec = CoachRecord(id, mode, map, outc); var finds = CoachsRead.Findings(rec); var names = ScrubNames();
            string title; var fs = CoachFactors(id, rec, out title);
            var marks = J.A(J.G(ReplaySaved, id), "marks").OrderBy(x => StampSec(J.S(x, "at")))
                .Select(m => (object)new Dictionary<string, object> { { "at", NormalizeStamp(J.S(m, "at")) }, { "kind", MarkKindOf(m) }, { "note", Scrub(J.S(m, "n"), names) }, { "deathCause", J.S(m, "dc") == "" ? null : J.S(m, "dc") } }).ToArray();
            var me = new Dictionary<string, object>(); foreach (var kv in rec.Me) me[kv.Key] = kv.Value;
            foreach (var k in LocalTimelineRecord.ServerOnly) me[k] = null;
            var baseline = new Dictionary<string, object> { { "role", rec.Role }, { "subRole", rec.SubRole }, { "usualDeathsPer10OnHero", NullIfNaN(rec.CtxOr("usualD10")) }, { "usualImpactOnHero", NullIfNaN(rec.CtxOr("ieUsual")) },
                { "lobbyRoleDeathsPer10", NullIfNaN(rec.CtxOr("lobbyD10")) }, { "lobbyRoleKillsAssistsPer10", NullIfNaN(rec.CtxOr("lobbyKA10")) },
                { "factors", fs.Select(f => (object)new Dictionary<string, object> { { "stat", f.Label }, { "delta", f.Value } }).ToArray() }, { "factorsAre", title } };
            var o = new Dictionary<string, object> {
                { "schema", "timestream-vod.v1" },
                { "match", new Dictionary<string, object> { { "mode", rec.Mode }, { "map", rec.Map }, { "result", rec.Result }, { "durationSec", NullIfNaN(rec.DurationSec) }, { "hero", rec.HeroName } } },
                { "impact", NullIfNaN(Math.Round(rec.Impact)) }, { "me", me }, { "roleBaseline", baseline }, { "markers", marks },
                { "findings", finds.Select(f => (object)new Dictionary<string, object> { { "tag", f.Tag }, { "at", double.IsNaN(f.At) ? null : CoachsRead.Clock(f.At) }, { "text", Scrub(f.Text, names) }, { "next", f.Next } }).ToArray() },
                { "rounds", RoundStarts(rec).Select(x => (object)CoachsRead.Clock(x)).ToArray() },
                { "sequence", MarkerSequence(rec).Select(f => (object)new Dictionary<string, object> { { "fight", f.N }, { "round", f.Round > 0 ? (object)f.Round : null }, { "start", CoachsRead.Clock(f.Start) }, { "end", CoachsRead.Clock(f.End) },
                    { "summary", Scrub(FightLine(f), names) }, { "events", f.Ev.Select(e => (object)new Dictionary<string, object> { { "at", CoachsRead.Clock(e.At) }, { "kind", EvKind(e) }, { "note", Scrub(e.Data, names) } }).ToArray() } }).ToArray() },
                { "analytics", CoachDimensions(rec).Select(d => (object)new Dictionary<string, object> { { "name", d.Name }, { "value", d.Value }, { "confidence", d.Conf }, { "sample", d.Sample } }).ToArray() },
                { "phases", PhaseNotes(rec).ToArray() },   // 2.0.1: the game in thirds
                { "diagnostics", CoachDiagnostics(rec).Select(L => (object)new Dictionary<string, object> { { "layer", L.Key }, { "title", L.Title }, { "value", L.Gap ? null : Scrub(L.Value, names) }, { "read", Scrub(L.Read, names) }, { "next", L.Next == "" ? null : Scrub(L.Next, names) }, { "confidence", L.Gap ? null : L.Conf }, { "sample", L.Sample == "" ? null : L.Sample } }).ToArray() },
                { "notCapturedLocally", new[] { "healingReceived", "damageBoostReceived", "abilities", "whoKilledWhom", "ultChargeLog" } } };
            string json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(o);
            string prompt = "You are reviewing one Marvel Rivals match of mine with my own recording open. Use only the data below; when something isn't in it, say so instead of guessing. "
                + "Values that are null were not captured on my PC.\r\n"
                + "1. Go through my markers in time order and say what to look for at each one in the video.\r\n"
                + "   \"sequence\" groups my markers into fights (markers under " + (int)FightGap + " s apart, split by round): walk the video fight by fight and say what decided each one.\r\n"
                + "2. Name the 3 most important things to fix, each tied to a marker time when there is one.\r\n"
                + "3. Compare my numbers with roleBaseline and say which one matters most for my role" + (rec.Role != "" ? " (" + rec.Role + (rec.SubRole != "" ? ", " + rec.SubRole : "") + ")" : "") + ".\r\n"
                + "4. Use \"phases\" (opening / mid / late) to say how the game turned, and \"diagnostics\" (fight openings, damage to final hits, survival vs engagement, ult windows) to check each layer against the video; layers with value null need markers, say so.\r\n"
                + "5. Finish with one concrete thing to try next game.\r\n\r\nDATA (JSON):\r\n";
            return Scrub(prompt + json, names);
        }
        static object NullIfNaN(double v) { return double.IsNaN(v) ? null : (object)Math.Round(v, 2); }
        internal string lastVodCopy = "";
        bool CopyVodPrompt(string id, string mode, string map, string outc)
        {
            string t = CoachVodPrompt(id, mode, map, outc); lastVodCopy = t;
            if (SelfTest) return true;
            try { Clipboard.SetText(t); return true; } catch (Exception ex) { SetLiveNote("Couldn't copy: " + ex.Message, P.Red); return false; }
        }

        // ------------------------------------------------------------ cross-tab: your history on a hero (this season, ranked + quick play)
        internal Tuple<double, double> LocalHist(string heroId)
        {
            if (string.IsNullOrEmpty(heroId)) return null;
            var seasons = J.A(J.G(D, "pool"), "seasons"); if (seasons.Length == 0) return null;   // newest season first
            var cur = seasons[0]; double g = 0, w = 0;
            foreach (var e in J.A(cur, "ranked").Concat(J.A(cur, "qp")))
                if (J.S(e, "id") == heroId) { double eg = J.N(e, "g"), ew = J.N(e, "w"); if (!double.IsNaN(eg)) g += eg; if (!double.IsNaN(ew)) w += ew; }
            return g > 0 ? Tuple.Create(g, w) : null;
        }
        // a small chip, or null when you have no games on the hero (fresh install: nothing extra anywhere)
        FrameworkElement LocalHistChip(Hero h)
        {
            if (h == null) return null;
            var lh = LocalHist(h.Id); if (lh == null) return null;
            double g = lh.Item1, w = lh.Item2; bool few = g < MinRateGames;
            string t = "YOU · " + g + (g == 1 ? " game" : " games") + (few ? "" : " · " + Math.Round(100 * w / g) + "%");
            var chip = U.Chip(t, few ? P.Dim : (w / g >= 0.5 ? (Brush)P.Green : P.Red), P.B("#181B20", 0.6), P.B("#FFFFFF", 0.12), 10.5);
            chip.Tag = "local:hist"; chip.VerticalAlignment = VerticalAlignment.Center; chip.Margin = new Thickness(8, 0, 0, 0);
            chip.ToolTip = "Your games on " + h.Name + " this season (ranked + quick play)" + (few ? ": win rate " + RateNeed(g) : "") + ". From your own profile.";
            return chip;
        }

        object[] PoolSeasons() { return J.A(J.G(D, "pool"), "seasons"); }
        // MY POOL: ranked + quick play together (games and wins summed, KDA weighted by games; pool membership stays ranked's rule)
        internal static object[] MergePoolLists(object[] ranked, object[] qp)
        {
            var o = new List<object>();
            foreach (var id in ranked.Concat(qp).Select(x => J.S(x, "id")).Distinct())
            {
                var a = ranked.FirstOrDefault(x => J.S(x, "id") == id); var b = qp.FirstOrDefault(x => J.S(x, "id") == id);
                Func<object, string, double> n = (x, k) => { double v = J.N(x, k); return double.IsNaN(v) ? 0 : v; };
                double g = n(a, "g") + n(b, "g"), w = n(a, "w") + n(b, "w");
                double kda = g > 0 ? (n(a, "kda") * n(a, "g") + n(b, "kda") * n(b, "g")) / g : 0;
                var src = a ?? b;
                o.Add(new Dictionary<string, object> { { "id", id }, { "n", J.S(src, "n") }, { "role", J.S(src, "role") }, { "g", g }, { "w", w }, { "wr", g > 0 ? Math.Round(100 * w / g) : 0 },
                    { "kda", Math.Round(kda, 2) }, { "mode", "all" }, { "pool", a != null && J.S(a, "pool") == "True" } });
            }
            return o.OrderByDescending(x => J.N(x, "g")).ToArray();
        }

        // ------------------------------------------------------------ self-tests
        void Local17SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<List<FrameworkElement>> els = () => all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
            Func<List<string>> tags = () => els().Select(x => x.Tag as string).Where(x => x != null).ToList();
            step("1.7 replay markers: kinds saved and reloaded (temp file), timeline types, seek chips", () =>
            {
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-replays-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                var keep = replays; var keepP = replaysPathTest;
                try
                {
                    replaysPathTest = tmp; replays = null;
                    var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault();
                    string id = g0 != null ? J.S(g0, "id") : "";
                    if (id == "") { var mid = LiveUseSample(); id = mid; }
                    if (AddMarker(id, "", "death", "", "") == "") throw new Exception("a marker without a time was saved");
                    foreach (var m in new[] { new[] { "0:45", "death", "caught alone" }, new[] { "2:10", "ultready", "" }, new[] { "3:30", "ult", "" }, new[] { "1:00", "round", "" }, new[] { "4:00", "round", "" }, new[] { "5:05", "clip", "nice save" } })
                    { string why = AddMarker(id, m[0], m[1], m[2], ""); if (why != "") throw new Exception("add " + m[1] + ": " + why); }
                    replays = null;   // reload from the temp file
                    var marks = J.A(J.G(ReplaySaved, id), "marks");
                    if (marks.Length != 6 || marks.Count(x => J.S(x, "k") == "round") != 2 || J.S(marks.First(x => J.S(x, "k") == "death"), "n") != "caught alone") throw new Exception("not reloaded: " + marks.Length);
                    var rec = BuildTimeline(id);
                    if (rec.Events.Count(e => e.Type == "death") != 1 || rec.Events.Count(e => e.Type == "ult") != 2 || rec.Events.Count(e => e.Type == "round") != 2 || rec.Events.Count(e => e.Type == "clip") != 1) throw new Exception("timeline types: " + string.Join(",", rec.Events.Select(e => e.Type)));
                    var dims = CoachDimensions(rec);
                    var ult = dims.FirstOrDefault(x => x.Name == "Ult timing"); if (ult == null || !ult.Value.StartsWith("1 ult, first at 3:30")) throw new Exception("ult timing: " + (ult != null ? ult.Value : "none"));
                    var rp = dims.FirstOrDefault(x => x.Name == "Round pacing"); if (rp == null || rp.Value != "3:00") throw new Exception("round pacing");
                    if (!dims.Any(x => x.Name == "Replay matrices" && x.Value.EndsWith(LocalTimelineRecord.NotCaptured))) throw new Exception("replay matrices line");
                    if (dims.Any(x => (x.Value ?? "").Contains("NaN") || x.Conf == null || x.Sample == null)) throw new Exception("a dimension without confidence / sample, or NaN");
                    var keepI = inspectId; var keepT = inspectTab;
                    try
                    {
                        markHi = ""; inspectId = id; inspectTab = "coach"; Show("match"); var tg = tags();
                        if (tg.Count(x => x == "coach:marker") != 6 || !tg.Contains("coach:marker:add") || !tg.Contains("coach:dims") || tg.Count(x => x == "coach:dim") < 3) throw new Exception("marker list / analytics not drawn");
                        if (els().Count(x => x.Tag is string && ((string)x.Tag).StartsWith("marks:at:")) == 0) { inspectId = id; replayEdit = id; Show("matchlog"); replayEdit = ""; }   // 2.1: the saved list is on READ & SAVED
                        if (els().Count(x => x.Tag is string && ((string)x.Tag).StartsWith("marks:at:")) < 6) throw new Exception("marker times aren't seek / copy chips: " + string.Join(" ", tags().Where(x => x.StartsWith("marks:"))));
                        // 1.7.0-local timeline bar: 6 ticks, 3 round bands, 4 fights; verdict / confidence / export sit above it
                        if (tg.Count(x => x.StartsWith("coach:tick:")) != 6 || tg.Count(x => x == "coach:tick:round") != 2 || tg.Count(x => x == "coach:scrub:round") != 3) throw new Exception("timeline bar ticks / rounds");
                        var seq = MarkerSequence(rec);
                        if (seq.Count != 4 || seq[0].Round != 1 || seq[1].Round != 2 || seq[3].Round != 3 || tg.Count(x => x == "coach:fight") != 4 || FightLine(seq[1]) != "Fight 2 (round 2) 2:10: ult ready") throw new Exception("fight sequence: " + string.Join(" | ", seq.Select(FightLine)));
                        int iTop = tg.IndexOf("coach:top"), iVod = tg.IndexOf("inspect:coach:vod"), iBar = tg.IndexOf("coach:scrub"), iDims = tg.IndexOf("coach:dims"), iDuel = tg.IndexOf("coach:matchup");
                        if (iTop < 0 || !tg.Contains("coach:verdict") || !tg.Contains("coach:conf") || !(iVod < iBar && iBar < iDims && (iDuel < 0 || iBar < iDuel))) throw new Exception("order: verdict + export, then the bar, then analytics / matchup");
                        var tick = els().FirstOrDefault(x => Equals(x.Tag, "coach:tick:death")); stampLast = "";
                        tick.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = tick });
                        if (!(stampLast ?? "").Contains("0:45") && stampLast != "seek:45") throw new Exception("clicking a tick didn't seek / copy 0:45: " + stampLast);
                        if (!els().OfType<TextBlock>().Any(x => Equals(x.Tag, "coach:server") && (x.Text == NotCapturedLine || x.Text.StartsWith("From your collector file:") || ReviewOf206(id) != null && x.Text.EndsWith(LocalTimelineRecord.NotCaptured)))) throw new Exception("not-captured line");
                    }
                    finally { inspectId = keepI; inspectTab = keepT; }
                }
                finally { replaysPathTest = keepP; replays = keep; try { File.Delete(tmp); } catch { } LiveClearSample(); Show("home"); }
            });
            step("1.7 AI VOD prompt: own numbers + markers + role baseline, no other player's name, no ids", () =>
            {
                if (Scrub("Psylocke (by xX_Bob) uid 9876543210 mail a.b@c.de", new[] { "xX_Bob" }) != "Psylocke (by [player]) uid [id] mail [email]") throw new Exception("scrub");
                var keep = replays; var keepP = replaysPathTest; var keepUid = J.G(cfg, "player_id");
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-replays-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                try
                {
                    replaysPathTest = tmp; replays = null;
                    if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                    string mid = LiveUseSample(); var b = liveBoards[mid];
                    var other = b.Players.Select(x => J.S(x, "name")).First(x => x.Length >= 3 && x != J.S(J.G(D, "player"), "name"));
                    AddMarker(mid, "1:10", "death", "killed by " + other + " from behind", "");
                    string pr = CoachVodPrompt(mid, null, null, null);
                    if (!pr.StartsWith("You are reviewing one Marvel Rivals match") || !pr.Contains("\"schema\":\"timestream-vod.v1\"") || !pr.Contains("\"markers\":[{\"at\":\"1:10\",\"kind\":\"death\"")) throw new Exception("prompt shape: " + pr.Substring(0, Math.Min(160, pr.Length)));
                    foreach (var n in ScrubNames()) if (n.Length >= 3 && pr.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception("a name is in the prompt: " + n);
                    if (Regex.IsMatch(pr, @"\d{7,}")) throw new Exception("a long id is in the prompt");
                    if (!pr.Contains("\"sequence\":[{\"fight\":1,\"round\":null,\"start\":\"1:10\"") || !pr.Contains("Fight 1 1:10: death")) throw new Exception("no fight sequence in the prompt");
                    if (!pr.Contains("killed by [player] from behind") || !pr.Contains("\"healingReceived\":null") || !pr.Contains("\"roleBaseline\"")) throw new Exception("scrubbed marker / nulls / baseline missing");
                    var keepI = inspectId; var keepT = inspectTab;
                    try
                    {
                        liveOpen = ""; inspectId = mid; inspectTab = "coach"; Show("match"); lastVodCopy = "";
                        var vb = els().FirstOrDefault(x => Equals(x.Tag, "inspect:coach:vod")); if (vb == null) throw new Exception("no COPY AI VOD PROMPT button");
                        vb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = vb });
                        if (lastVodCopy != CoachVodPrompt(mid, null, null, null) && !lastVodCopy.StartsWith("You are reviewing")) throw new Exception("button didn't copy the prompt");
                        var cpd = els().OfType<TextBlock>().FirstOrDefault(x => Equals(x.Tag, "inspect:coach:copied")); if (cpd == null || cpd.Text != "Copied ✓") throw new Exception("no Copied feedback for the prompt");
                    }
                    finally { inspectId = keepI; inspectTab = keepT; }
                }
                finally { replaysPathTest = keepP; replays = keep; try { File.Delete(tmp); } catch { } if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; LiveClearSample(); Show("home"); }
            });
            step("1.7 cross-tab: one trend everywhere, one breakdown, header = timeline, scopes, 3-game guards, history chips", () =>
            {
                // the RANK SCORE chart, RANKED PLAN and HOME use the same window: same delta and count
                var mine = J.G(D, "mine"); var tr = RankTrend(mine);
                var pts = J.A(mine, "rankGraph");
                if (pts.Length >= 2)
                {
                    var vals = new List<double>(); double st0 = J.N(mine, "rankStart"); if (!double.IsNaN(st0)) vals.Add(st0); foreach (var x in pts) vals.Add(J.N(x, "rs"));
                    if (Math.Abs((vals[vals.Count - 1] - vals[0]) - tr.Delta) > 0.001 || tr.N != pts.Length) throw new Exception("chart and trend disagree");
                }
                // MATCH: one breakdown, and its K/D/A = the timeline's
                var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault();
                if (g0 != null)
                {
                    var keepI = inspectId; var keepT = inspectTab;
                    try
                    {
                        string id = J.S(g0, "id"); inspectId = id; inspectTab = "analysis"; Show("match"); var tg = tags();
                        if (tg.Count(x => x == "match:inspectcard") != 1 || tg.Count(x => x == "inspect:strip") != 1) throw new Exception("breakdown mounted " + tg.Count(x => x == "inspect:strip") + " times");
                        if (!tg.Contains("inspect:conf")) throw new Exception("no data badge in the strip");
                        var rec = BuildTimeline(id); double k = rec.MeNum("kills"), d = rec.MeNum("deaths"), a = rec.MeNum("assists");
                        if (!double.IsNaN(k)) { string want = Num(k, "0") + " / " + Num(d, "0") + " / " + Num(a, "0"); if (!els().OfType<TextBlock>().Any(x => x.Text == want)) throw new Exception("strip K/D/A isn't " + want); }
                    }
                    finally { inspectId = keepI; inspectTab = keepT; }
                }
                // STATS and MY POOL offer the same three scopes; MY POOL never shows a win rate under 3 games
                Show("stats"); var st = tags();
                bool statsHas = st.Contains("stats:modes");
                Show("pool"); var pt = tags();
                if (PoolSeasons().Length > 0 && (!pt.Contains("pool:tab:ranked") || !pt.Contains("pool:tab:qp") || !pt.Contains("pool:tab:all"))) throw new Exception("MY POOL lacks QUICK PLAY / QP + RANKED / RANKED");
                if (statsHas && PoolSeasons().Length > 0)
                {
                    var keepQ = poolQp; var keepA = poolAll; var keepF = poolFav;
                    try
                    {
                        foreach (var m in new[] { "ranked", "qp", "all" })
                        {
                            poolFav = false; poolQp = m == "qp"; poolAll = m == "all"; Show("pool");
                            var texts = els().OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
                            if (texts.Any(x => Regex.IsMatch(x, @"^[12] games?$")) && !texts.Any(x => x.Contains("needs 3 games"))) throw new Exception(m + ": a win rate under 3 games");
                        }
                    }
                    finally { poolQp = keepQ; poolAll = keepA; poolFav = keepF; }
                }
                var mg = MergePoolLists(new object[] { new Dictionary<string, object> { { "id", "1036" }, { "g", 3.0 }, { "w", 1.0 }, { "kda", 3.0 }, { "pool", true }, { "role", "Duelist" } } },
                    new object[] { new Dictionary<string, object> { { "id", "1036" }, { "g", 1.0 }, { "w", 1.0 }, { "kda", 7.0 } }, new Dictionary<string, object> { { "id", "1059" }, { "g", 2.0 }, { "w", 0.0 }, { "kda", 1.0 } } });
                if (mg.Length != 2 || J.N(mg[0], "g") != 4 || J.N(mg[0], "wr") != 50 || J.N(mg[0], "kda") != 4 || J.S(mg[0], "pool") != "True" || J.S(mg[1], "pool") != "False") throw new Exception("pool merge");
                // history chips: present only for heroes you played; none on a fresh install
                var played = J.A(PoolSeasons().FirstOrDefault(), "ranked").Concat(J.A(PoolSeasons().FirstOrDefault(), "qp")).Select(x => Get(J.S(x, "id"))).FirstOrDefault(x => x != null);
                if (PoolSeasons().Length > 0 && played == null) throw new Exception("no played hero found in the pool data (test can't run)");
                if (played != null)
                {
                    if (LocalHistChip(played) == null) throw new Exception("no history chip for a hero you played");
                    Show("meta"); if (!tags().Contains("local:hist")) throw new Exception("TIER & META has no history chip");
                }
                var dd = (Dictionary<string, object>)D; var keepPool = J.G(D, "pool");
                try
                {
                    dd["pool"] = new Dictionary<string, object> { { "seasons", new object[0] } };
                    foreach (var pg in new[] { "meta", "counter" }) { Show(pg); if (tags().Contains("local:hist")) throw new Exception(pg + ": a history chip with no games"); }
                    if (played != null) { SelectHero(played.Id); if (tags().Contains("local:hist")) throw new Exception("HEROES: a history chip with no games"); }
                }
                finally { if (keepPool == null) dd.Remove("pool"); else dd["pool"] = keepPool; Show("home"); }
            });
        }
    }
}
