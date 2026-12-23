// Timestream v1.7 engine, first shippable slice (user GO, 2026-12-18). Local-first only: no Overwolf, no game files / memory / logs,
// no scraping, no unofficial NetEase or RivalsVision endpoints, nothing stored about other players.
// - RankTrend: RANKED PLAN's WINS NEEDED trend line, from the same points as the RANK SCORE chart (rankStart + mine.rankGraph)
// - BuildTimeline: a LocalTimelineRecord for one game from what this PC already has (recent games, match-stats, Impact, Tilt Guard,
//   subroles.json (read only), confirmed scoreboard lines, ⏱ marks, moments, notes, my-markers.json)
// - Coach's Read tab on MATCH BREAKDOWN (CoachsRead in Ingest17.cs) + COPY STRUCTURED SUMMARY (text + JSON)
// - YOUR LINE: after READ MY SCREEN, confirm (or edit, in the table) which row is you before it counts as your stat line
// ImpactEngine (Impact.cs, RankedImpact.cs) and subroles.json are only read, never changed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ RANKED PLAN trend (WINS NEEDED)
        internal class RankTrendInfo { public double Delta = double.NaN; public int N; public string State = "few"; }
        internal const double TrendBand = 15;
        // the RANK SCORE chart's own window: rankStart (when saved) then every point of mine.rankGraph; delta = last - first
        internal static RankTrendInfo RankTrend(object mi)
        {
            var t = new RankTrendInfo();
            var pts = J.A(mi, "rankGraph"); t.N = pts.Length;
            var vals = new List<double>();
            double st0 = J.N(mi, "rankStart"); if (!double.IsNaN(st0)) vals.Add(st0);
            foreach (var x in pts) vals.Add(J.N(x, "rs"));
            if (t.N < 2 || vals.Count < 2 || double.IsNaN(vals[0]) || double.IsNaN(vals[vals.Count - 1])) { t.State = "few"; return t; }
            t.Delta = vals[vals.Count - 1] - vals[0];
            t.State = t.Delta > TrendBand ? "up" : t.Delta < -TrendBand ? "down" : "flat";
            return t;
        }
        internal static string RankTrendText(RankTrendInfo t)
        {
            if (t == null || t.State == "few" || double.IsNaN(t.Delta)) return "Not enough ranked games yet";
            string d = (t.Delta >= 0 ? "+" : "−") + Math.Abs(t.Delta).ToString("0.0", CultureInfo.InvariantCulture);
            return d + " pts over last " + t.N + (t.N == 1 ? " game" : " games") + " · " + (t.State == "up" ? "Trending toward goal" : t.State == "down" ? "Trending away" : "Holding steady");
        }
        internal static Brush RankTrendBrush(RankTrendInfo t)
        {
            return t == null || t.State == "few" ? P.Dim : t.State == "up" ? (Brush)P.Green : t.State == "down" ? P.Red : P.Orange;
        }
        // the same trend line on any Tile (RANKED PLAN's WINS NEEDED, HOME's YOUR SEASON): its last text line takes the state colour
        internal static void StyleTrendSub(Border tile, RankTrendInfo t, string tag)
        {
            var tsp = tile != null ? tile.Child as StackPanel : null; var tsub = tsp != null ? tsp.Children.OfType<TextBlock>().LastOrDefault() : null;
            if (tsub == null) return;
            tsub.Foreground = RankTrendBrush(t); tsub.Tag = tag; tsub.TextWrapping = TextWrapping.Wrap;
            tsub.ToolTip = "How your rank score moved over the ranked games in the chart on Ranked. More than 15 points up is getting closer to your goal, more than 15 down is moving away.";
        }

        // ------------------------------------------------------------ LocalTimelineRecord from this PC's data
        static double ParseClock(string s)
        {
            if (string.IsNullOrEmpty(s)) return double.NaN;
            var p = s.Trim().Split(':'); int m, sec;
            if (p.Length == 2 && int.TryParse(p[0], out m) && int.TryParse(p[1], out sec)) return m * 60 + sec;
            double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
        }
        Dictionary<string, object> subrolesCache;
        // subroles.json: read only. "checked" heroes are the ones Impact uses; the rest are drafts.
        string SubRoleOf(string heroId, string role, out bool isChecked)
        {
            isChecked = false;
            try { if (subrolesCache == null) subrolesCache = ReadJson(Path.Combine(root, "subroles.json")) ?? new Dictionary<string, object>(); } catch { subrolesCache = new Dictionary<string, object>(); }
            if (heroId == "" || role == "") return "";
            isChecked = J.A(subrolesCache, "checked").Any(x => (x as string) == heroId || J.S(x, "id") == heroId);
            var byRole = J.G(J.G(subrolesCache, "draft"), heroId);
            string s = J.S(byRole, role); if (s == "" && byRole is string) s = (string)byRole;
            return s;
        }
        // a screenshot-read scoreboard whose YOUR LINE you confirmed, for this game (same replay code, or saved within 20 min of its end)
        Dictionary<string, object> ScreenLineFor(string id, double gameEnd)
        {
            string code = J.S(J.G(ReplaySaved, id), "code"); if (code == "" && ReplayCodes.ContainsKey(id)) code = J.S(ReplayCodes, id);
            foreach (var e in LoadHistory())
            {
                if (J.S(e, "meConfirmed") != "True") continue;
                var line = J.G(e, "myLine") as Dictionary<string, object>; if (line == null) continue;
                if (code != "" && J.S(e, "replay") == code) return line;
                DateTime at;
                if (!double.IsNaN(gameEnd) && DateTime.TryParseExact(J.S(e, "at"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out at)
                    && Math.Abs((at - UnixToLocal(gameEnd)).TotalMinutes) <= 20) return line;
            }
            return null;
        }

        internal LocalTimelineRecord BuildTimeline(string id)
        {
            var rec = new LocalTimelineRecord { MatchKey = id ?? "" };
            if (string.IsNullOrEmpty(id)) return rec;
            var p = J.G(D, "player");
            var recent = J.A(p, "recent");
            var g = recent.FirstOrDefault(x => J.S(x, "id") == id);
            var sv = J.G(ReplaySaved, id);
            var ms = J.G(MatchStats(), id); var me = J.G(ms, "me");
            double end = g != null ? J.N(g, "t") : J.N(sv, "t"), dur = g != null ? J.N(g, "dur") : J.N(ms, "dur");
            if (double.IsNaN(dur)) dur = J.N(ms, "dur");
            if (!double.IsNaN(end) && end > 0) { rec.EndedAt = UnixToLocal(end); rec.Ctx["t"] = end; }
            rec.DurationSec = dur;
            if (rec.EndedAt.HasValue && !double.IsNaN(dur)) rec.StartedAt = rec.EndedAt.Value.AddSeconds(-dur);
            object src0 = (object)g ?? sv;
            rec.Mode = J.S(src0, "mode"); rec.Map = J.S(src0, "map");
            string outc = J.S(src0, "out"); rec.Result = outc == "win" || outc == "loss" || outc == "draw" ? outc : J.S(g, "win") == "True" ? "win" : J.S(g, "win") == "False" ? "loss" : "";
            rec.HeroId = J.S(me, "hero"); if (rec.HeroId == "") rec.HeroId = J.S(src0, g != null ? "h" : "hero");
            if (rec.HeroId.Length > 4) rec.HeroId = rec.HeroId.Substring(0, 4);
            var h = rec.HeroId != "" ? Get(rec.HeroId) : null;
            rec.HeroName = h != null ? h.Name : "";
            rec.Role = J.S(me, "role"); if (rec.Role == "" && h != null) rec.Role = h.Role;
            bool chk; rec.SubRole = SubRoleOf(rec.HeroId, rec.Role, out chk); if (rec.SubRole != "") rec.SubRole += chk ? "" : " (draft)";
            rec.Impact = J.N(g, "ie");
            // your stat line: your own match page first, then a scoreboard line you confirmed, then the K/D/A from the match list
            Action<string, double> put = (k, v) => { if (!double.IsNaN(v)) rec.Me[k] = Math.Round(v, 2); };
            if (me != null)
            {
                put("kills", J.N(me, "k")); put("deaths", J.N(me, "d")); put("assists", J.N(me, "a")); put("finalHits", J.N(me, "fh"));
                put("damageDealt", J.N(me, "dmg")); put("damageTaken", J.N(me, "tk")); put("healingGiven", J.N(me, "heal"));
                double acc = J.N(me, "acc"); if (!double.IsNaN(acc)) put("accuracy", acc <= 1 ? acc * 100 : acc);
                rec.Sources.Add("your match page"); rec.Confirmed = true;
            }
            else
            {
                var line = ScreenLineFor(id, end);
                if (line != null)
                {
                    foreach (var k in new[] { "kills", "deaths", "assists", "damageDealt", "healingGiven", "damageBlocked" }) { double v = J.N(line, k); if (!double.IsNaN(v) && v >= 0) rec.Me[k] = v; }
                    rec.Sources.Add("your confirmed scoreboard line"); rec.Confirmed = true;
                }
                else if (src0 != null)
                {
                    put("kills", J.N(src0, "k")); put("deaths", J.N(src0, "d")); put("assists", J.N(src0, "a"));
                    if (rec.Me.Count > 0) rec.Sources.Add("your match list (K/D/A only)");
                }
            }
            // context for Coach's Read: your usual on this hero, the lobby for your role, Tilt Guard
            var tg = J.A(p, "targets").FirstOrDefault(x => J.S(x, "id") == rec.HeroId);
            if (tg != null) { rec.Ctx["usualD10"] = J.N(tg, "d"); double tie = J.N(tg, "ie"); if (!double.IsNaN(tie)) rec.Ctx["ieUsual"] = tie; double tgn = J.N(tg, "g"); if (!double.IsNaN(tgn)) rec.Ctx["usualN"] = tgn; }
            if (!rec.Ctx.ContainsKey("ieUsual")) { double avg = J.N(J.G(p, "ie"), "avg"); if (!double.IsNaN(avg)) rec.Ctx["ieUsual"] = avg; }
            // lobby numbers and targets are both per 10 minutes
            double lob = J.N(J.G(J.G(ms, "lobby"), rec.Role), "d"); if (!double.IsNaN(lob)) rec.Ctx["lobbyD10"] = lob;   // 2.0.4 fix: update.py saves the lobby per 10 minutes already
            var lobR = J.G(J.G(ms, "lobby"), rec.Role); double lk = J.N(lobR, "k"), la = J.N(lobR, "a"), ln = J.N(lobR, "n");
            if (!double.IsNaN(lk) && !double.IsNaN(la)) rec.Ctx["lobbyKA10"] = lk + la;
            if (!double.IsNaN(ln)) rec.Ctx["lobbyN"] = ln;
            var tilt = J.G(J.G(D, "mine"), "tilt");
            // the rolling last-3 check only belongs on your newest game (it describes now, not then)
            var newest = recent.Where(x => J.S(x, "mode") == "Quick Play" || J.S(x, "mode") == "Competitive").OrderByDescending(x => J.N(x, "t")).FirstOrDefault();
            if (newest != null && J.S(newest, "id") == id) { double l3 = J.N(tilt, "ieLast3"), ia = J.N(tilt, "ieAll"); if (!double.IsNaN(l3) && !double.IsNaN(ia)) { rec.Ctx["ieLast3"] = l3; rec.Ctx["ieAll"] = ia; } }
            if (!double.IsNaN(end))
            {
                int lb = 0;
                foreach (var x in recent.Where(x => (J.S(x, "mode") == "Quick Play" || J.S(x, "mode") == "Competitive") && J.N(x, "t") < end).OrderByDescending(x => J.N(x, "t")))
                { if (J.S(x, "win") == "False" || J.S(x, "out") == "loss") lb++; else break; }
                rec.Ctx["lossesBefore"] = lb;
            }
            // your timeline: ⏱ marks (with death causes), moments and pasted events, notes
            foreach (var m in J.A(sv, "marks"))
            {
                double at = ParseClock(J.S(m, "at")); string dc = J.S(m, "dc"), n = J.S(m, "n"), k = J.S(m, "k"); int before = rec.Events.Count;
                double mx = J.N(m, "x"), my = J.N(m, "y");   // 2.0: where you pinned it on the map (0..1), when you did
                if (k == "" || k == "note")
                {   // older ⏱ notes: a death cause makes it a death, the text a note
                    if (dc != "") rec.Events.Add(new TimelineEvent { At = at, Type = "death", Data = dc });
                    if (n != "") rec.Events.Add(new TimelineEvent { At = at, Type = "note", Data = n });
                }
                else if (k == "death") rec.Events.Add(new TimelineEvent { At = at, Type = "death", Data = dc != "" ? dc : n == "Death" ? "" : n });
                else if (k == "ult" || k == "ultready") rec.Events.Add(new TimelineEvent { At = at, Type = "ult", Data = (k == "ult" ? "used" : "ready") + (n != "" && n != MarkKindLabel(k) ? ": " + n : "") });
                else rec.Events.Add(new TimelineEvent { At = at, Type = k, Data = n != MarkKindLabel(k) ? n : "" });
                if (!double.IsNaN(mx) && !double.IsNaN(my)) for (int q = before; q < rec.Events.Count; q++) { rec.Events[q].X = mx; rec.Events[q].Y = my; rec.Events[q].Space = J.S(m, "sp") != "" ? J.S(m, "sp") : "picture"; }
            }
            try
            {
                foreach (var m in J.A(LoadMomentsCached(), id))
                {
                    double at = J.N(m, "at"); if (double.IsNaN(at)) at = ParseClock(J.S(m, "at"));
                    string k = J.S(m, "k"), ev = J.S(m, "ev"), n = J.S(m, "n");
                    rec.Events.Add(new TimelineEvent { At = at, Type = k == "death" || ev == "death" ? "death" : k == "ult" ? "ult" : "note", Data = n != "" ? n : ev });
                }
            }
            catch { }
            string snote = J.S(sv, "note"); if (snote != "") rec.Events.Add(new TimelineEvent { At = -1, Type = "note", Data = snote });
            if (rec.Events.Count > 0) rec.Sources.Add("your notes and marks");
            // your map markers (my-markers.json, read only): how many you placed on this map, and your route note
            try
            {
                var mk = MyMarks(); string slug = MapSlug(rec.Map);
                foreach (var kv in mk)
                {
                    if (rec.Map == "" || kv.Key.StartsWith("_") || !(kv.Key.Equals(rec.Map, StringComparison.OrdinalIgnoreCase) || MapSlug(kv.Key) == slug || kv.Key.StartsWith(slug + "-") || kv.Key.StartsWith(slug + "_"))) continue;
                    var byKind = J.G(kv.Value, "m") as Dictionary<string, object>;   // {a, m: {kind: [points]}, L: [lines]}
                    if (byKind != null) foreach (var pts in byKind.Values) { var arr = pts as object[]; if (arr != null) rec.MapMarkers += arr.Length; }
                }
                var notes = J.G(J.G(mk, "_notes"), rec.Map) as Dictionary<string, object>;
                if (notes != null) rec.MapNote = string.Join(" / ", notes.Values.Select(v => v as string).Where(v => !string.IsNullOrEmpty(v)).Take(2));
            }
            catch { }
            return rec;
        }

        // ------------------------------------------------------------ COACH'S READ tab
        internal string lastCoachCopy = "";
        // the breakdown strip's own mode / map / result win over the saved list, so the tab and the strip above it never disagree
        LocalTimelineRecord CoachRecord(string id, string mode, string map, string outc)
        {
            var rec = BuildTimeline(id);
            try { rec.Inbox = InboxEntryFor(rec); } catch { }   // 2.0.2: the collector's record for this game (Capture202.cs)
            rec.Review = ReviewOf206(id); try { AddReview206(rec); } catch (Exception ex_) { HookError("full review", ex_); }   // 2.0.6 (Review206.cs)
            try { Enrich204(rec, id); } catch { }   // 2.0.4: usual K/A, lobby damage / healing, award, collector line, hero tips (Pass204.cs)
            if (!string.IsNullOrEmpty(mode)) rec.Mode = mode;
            if (!string.IsNullOrEmpty(map)) rec.Map = map;
            if (outc == "win" || outc == "loss" || outc == "draw") rec.Result = outc;
            string ft; var fs = CoachFactors(id, rec, out ft);
            if (fs.Count > 0) { rec.Ctx["factorsN"] = fs.Count; rec.Ctx["factorsUp"] = fs.Count(x => x.Tone > 0); rec.Ctx["factorsDown"] = fs.Count(x => x.Tone < 0); }
            return rec;
        }
        internal string CoachSummaryText(string id) { return CoachSummaryText(id, null, null, null); }
        internal string CoachSummaryText(string id, string mode, string map, string outc)
        {
            var rec = CoachRecord(id, mode, map, outc); var lines = CoachsRead.Lines(rec);
            return rec.Summary(lines) + "\r\n\r\nJSON:\r\n" + rec.Json(lines);
        }
        bool CopyCoachSummary(string id, string mode, string map, string outc)
        {
            string t = CoachSummaryText(id, mode, map, outc); lastCoachCopy = t;
            if (SelfTest) return true;   // the self-test never touches the clipboard
            try { Clipboard.SetText(t); return true; } catch (Exception ex) { SetLiveNote("Couldn't copy: " + ex.Message, P.Red); return false; }
        }
        static string CoachModeLabel(string m) { return m == "Competitive" ? "Competitive (ranked)" : m; }
        // ---- hybrid Coach's Read (user, 2026-12-18): factor strip + moment cards + matchup + local replay slot. Every number is from
        // this PC's saved data or the scoreboard already loaded for this game (memory only); anything missing is left out or shown as —.
        internal class CoachFactor { public string Label, Value; public int Tone; }   // tone: 1 good, -1 bad, 0 neutral
        // the Impact Score's own drivers when this is your newest game (mine.recap.ie, same end time); else your stat line against
        // this game's lobby for your role, per 10 minutes (match-stats.json); else nothing
        List<CoachFactor> CoachFactors(string id, LocalTimelineRecord rec, out string title)
        {
            var o = new List<CoachFactor>(); title = "";
            var rc = J.G(J.G(D, "mine"), "recap"); double rt = J.N(rc, "t"), gt = rec.CtxOr("t");
            var drv = J.A(J.G(rc, "ie"), "drv");
            if (drv.Length > 0 && !double.IsNaN(rt) && !double.IsNaN(gt) && Math.Abs(rt - gt) < 1)
            {
                title = "IMPACT FACTORS · points against a typical " + (rec.Role != "" ? rec.Role.ToLowerInvariant() : "player");
                foreach (var d in drv)
                {
                    double pt = J.N(d, "p"); if (double.IsNaN(pt)) continue;
                    string k = J.S(d, "k"), lab; if (!ieLabel.TryGetValue(k, out lab)) lab = k;
                    o.Add(new CoachFactor { Label = lab, Value = (pt >= 0 ? "+" : "−") + Math.Abs(pt).ToString("0.0", CultureInfo.InvariantCulture), Tone = pt >= 1 ? 1 : pt <= -1 ? -1 : 0 });
                }
                return o;
            }
            var ms = J.G(MatchStats(), id); var me = J.G(ms, "me"); var lob = J.G(J.G(ms, "lobby"), rec.Role);
            double dur = rec.DurationSec;
            if (me == null || lob == null || double.IsNaN(dur) || dur < 120) return o;
            title = "VS THIS LOBBY'S " + (rec.Role != "" ? rec.Role.ToUpperInvariant() + "S" : "PLAYERS") + " · per 10 min";
            foreach (var st in new[] { new[] { "k", "Kills" }, new[] { "d", "Deaths" }, new[] { "a", "Assists" }, new[] { "fh", "Final hits" }, new[] { "dmg", "Damage" }, new[] { "heal", "Healing" } })
            {
                double v = Per10(J.N(me, st[0]), dur), l = J.N(lob, st[0]);
                if (double.IsNaN(v) || double.IsNaN(l) || l <= 0) continue;
                if (st[0] == "heal" && rec.Role != "Strategist" && l < 1000) continue;   // healing only where it's the job
                double diff = (v - l) / l * 100; bool lower = st[0] == "d";
                o.Add(new CoachFactor { Label = st[1], Value = (diff >= 0 ? "+" : "−") + Math.Abs(Math.Round(diff)) + "%", Tone = Math.Abs(diff) < 10 ? 0 : ((diff > 0) != lower ? 1 : -1) });
            }
            return o;
        }
        static Brush ToneBrush(int t) { return t > 0 ? (Brush)P.Green : t < 0 ? P.Red : P.Dim; }
        FrameworkElement CoachFactorStrip(string id, LocalTimelineRecord rec)
        {
            var s = new StackPanel { Tag = "coach:factors" };
            string title; var fs = CoachFactors(id, rec, out title);
            var top = new DockPanel();
            var iv = U.H(double.IsNaN(rec.Impact) ? "—" : Math.Round(rec.Impact).ToString(CultureInfo.InvariantCulture), 26, double.IsNaN(rec.Impact) ? P.Dim : IeBrush(rec.Impact));
            DockPanel.SetDock(iv, Dock.Right); top.Children.Add(iv);
            top.Children.Add(U.T("IMPACT", 11, P.Dim2, FontWeights.Bold));
            s.Children.Add(top);
            if (!double.IsNaN(rec.Impact)) { var bar = U.Bar(Math.Max(0, Math.Min(1, rec.Impact / 100)), IeBar(rec.Impact), 4); bar.Margin = new Thickness(0, 2, 0, 6); s.Children.Add(bar); }
            if (fs.Count == 0) { s.Children.Add(U.T("No numbers saved for this game, so there's nothing to break down.", 11.5, P.Dim2)); return s; }
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var f in fs)
            {
                var r = new DockPanel { Margin = new Thickness(0, 1, 12, 1), Tag = "coach:factor" };
                var v = U.T(f.Value, 12, ToneBrush(f.Tone), FontWeights.SemiBold); DockPanel.SetDock(v, Dock.Right); r.Children.Add(v);
                r.Children.Add(U.T(f.Label, 12, P.Text));
                g.Children.Add(r);
            }
            s.Children.Add(g);
            var tt = U.T(title.ToLowerInvariant().Replace("impact factors · ", "") , 10.5, P.Dim2); tt.Margin = new Thickness(0, 4, 0, 0); tt.TextWrapping = TextWrapping.Wrap; s.Children.Add(tt);
            return s;
        }
        // one finding as a card: tag, time when one was saved, cause and effect, and its own next-game cue
        FrameworkElement MomentCard(CoachFinding f)
        {
            var c = new StackPanel();
            var top = new DockPanel();
            if (!double.IsNaN(f.At) && f.At >= 0) { var at = U.T(CoachsRead.Clock(f.At), 11.5, P.Dim); DockPanel.SetDock(at, Dock.Right); at.Tag = "coach:at"; top.Children.Add(at); }
            var tag = U.T((f.Good ? "✓ " : "⚠ ") + f.Tag, 10.5, f.Good ? (Brush)P.Green : P.Orange, FontWeights.Bold); top.Children.Add(tag);
            c.Children.Add(top);
            var tx = U.T(f.Text, 13, P.Text); tx.TextWrapping = TextWrapping.Wrap; tx.Margin = new Thickness(0, 2, 0, 0); tx.Tag = "coach:line"; c.Children.Add(tx);
            var nx = U.T("→ " + f.Next, 12, P.Yellow); nx.TextWrapping = TextWrapping.Wrap; nx.Margin = new Thickness(0, 2, 0, 0); nx.Tag = "coach:next"; c.Children.Add(nx);
            return new Border { Child = c, Background = P.Panel2, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(0, 0, 0, 6),
                BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = f.Good ? (Brush)P.Green : P.Orange, Tag = "coach:moment" };
        }
        // your share of your team and the enemy players in your role, from the scoreboard already loaded for this game (never saved, never copied)
        FrameworkElement CoachMatchup(string id, LocalTimelineRecord rec)
        {
            var s = new StackPanel { Tag = "coach:matchup", Margin = new Thickness(0, 10, 0, 0) };
            s.Children.Add(U.T("MATCHUP", 11, P.Dim2, FontWeights.Bold));
            LiveBoard b; liveBoards.TryGetValue(id, out b);
            string uid = J.S(cfg, "player_id");
            var me = b != null ? b.Players.FirstOrDefault(p => J.S(p, "uid") == uid && uid != "") : null;
            if (b == null || me == null)
            {
                var t = U.T(b == null ? "— (needs both teams' scoreboard)" : "— (your row isn't on this scoreboard)", 11.5, P.Dim2); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
                return s;
            }
            int camp = (int)Math.Max(-1, J.N(me, "camp"));
            var team = b.Players.Where(p => (int)Math.Max(-1, J.N(p, "camp")) == camp).ToList();
            var foes = b.Players.Where(p => (int)Math.Max(-1, J.N(p, "camp")) != camp).ToList();
            Func<object, string, double> st = (p, k) => J.N(J.G(p, "stats"), k);
            // share of your team: kills, deaths, damage, healing (healing only when you healed)
            var sw = U.Wrap(); sw.Margin = new Thickness(0, 3, 0, 4);
            foreach (var k in new[] { new[] { "kills", "Kills" }, new[] { "deaths", "Deaths" }, new[] { "damage", "Damage" }, new[] { "healing", "Healing" } })
            {
                double mine = st(me, k[0]), sum = team.Sum(p => { double v = st(p, k[0]); return double.IsNaN(v) ? 0 : v; });
                if (double.IsNaN(mine) || sum <= 0 || (k[0] == "healing" && mine <= 0)) continue;
                int rank = 1 + team.Count(p => st(p, k[0]) > mine);
                bool most = rank == 1; string place = most ? "most on team" : rank + (rank == 2 ? "nd" : rank == 3 ? "rd" : "th") + " on team";
                Brush fg = k[0] == "deaths" ? (most ? (Brush)P.Red : P.Text) : (most ? (Brush)P.Green : P.Text);
                var chip = new Border { Background = P.Panel2, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, 0, 6, 4), Tag = "coach:share",
                    Child = U.Col(U.T(k[1] + "  " + Math.Round(mine / sum * 100) + "%", 12.5, fg, FontWeights.SemiBold), U.T(place, 10.5, P.Dim2)) };
                sw.Children.Add(chip);
            }
            s.Children.Add(sw);
            // the other team's players in your role (by their first hero), else their top damage
            Func<object, Hero> heroOf = p => { var hs = J.A(p, "heroes").Select(x => SafeHero(J.S(x, "id"))).Where(x => x != "").ToList(); return Get(hs.Count > 0 ? hs[0] : SafeHero(J.S(p, "hero"))); };
            var lane = foes.Where(p => { var h = heroOf(p); return h != null && rec.Role != "" && h.Role == rec.Role; }).OrderByDescending(p => st(p, "damage")).Take(3).ToList();
            string laneTitle = "Their " + (rec.Role != "" ? rec.Role.ToLowerInvariant() + "s" : "players");
            if (lane.Count == 0) { lane = foes.OrderByDescending(p => st(p, "damage")).Take(1).ToList(); laneTitle = "Their top damage"; }
            if (lane.Count == 0) return s;
            var lt = U.T(laneTitle + " against you", 11, P.Dim); lt.Margin = new Thickness(0, 2, 0, 2); s.Children.Add(lt);
            Func<double, string> f0 = v => double.IsNaN(v) ? "—" : v >= 1000 ? (v / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k" : v.ToString("0", CultureInfo.InvariantCulture);
            Func<object, bool, FrameworkElement> line = (p, isMe) =>
            {
                var g = U.Cols(-24, 1, -76, -60); g.Margin = new Thickness(0, 1, 0, 1); g.Tag = isMe ? "coach:duel:me" : "coach:duel";
                var h = heroOf(p); if (h != null) { var av = U.Avatar(h, 20); g.Children.Add(U.At(av, 0)); }
                var nm = U.T(isMe ? "You" + (h != null ? " · " + h.Name : "") : J.S(p, "name") + (h != null ? " · " + h.Name : ""), 12, isMe ? P.Yellow : P.Text, isMe ? FontWeights.SemiBold : FontWeights.Normal);
                nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(U.At(nm, 1));
                var kda = U.T(f0(st(p, "kills")) + "/" + f0(st(p, "deaths")) + "/" + f0(st(p, "assists")), 12, P.Dim); kda.HorizontalAlignment = HorizontalAlignment.Right; kda.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(U.At(kda, 2));
                double dv = st(p, "damage"), myd = st(me, "damage");
                var dm = U.T(f0(dv), 12, isMe ? P.Yellow : (!double.IsNaN(dv) && !double.IsNaN(myd) && dv > myd ? (Brush)P.Red : P.Text), FontWeights.SemiBold); dm.HorizontalAlignment = HorizontalAlignment.Right; dm.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(U.At(dm, 3));
                return g;
            };
            s.Children.Add(line(me, true));
            foreach (var p in lane) s.Children.Add(line(p, false));
            var nt = U.T("K/D/A and damage from this game's scoreboard: shown here, never saved or copied.", 10.5, P.Dim2); nt.Margin = new Thickness(0, 3, 0, 0); nt.TextWrapping = TextWrapping.Wrap; s.Children.Add(nt);
            return s;
        }
        // the replay slot: your own recording and the replay code only (no 2D viewer, no outside tracker)
        FrameworkElement CoachReplaySlot(string id)
        {
            var s = new StackPanel { Tag = "coach:replay", Margin = new Thickness(0, 10, 0, 0) };
            s.Children.Add(U.T("REPLAY", 11, P.Dim2, FontWeights.Bold));
            string code = CodeFor(id); if (code == "") code = J.S(J.G(ReplaySaved, id), "code");
            string vid = VideoOf(id);
            var st = U.T(vid == "" ? "No recording attached to this game yet." : "Your recording is attached; times in your notes open it.", 11.5, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.Tag = "coach:replay:state"; s.Children.Add(st);
            if (code != "")
            {
                var cr = U.Wrap(); cr.Margin = new Thickness(0, 3, 0, 0);
                var ct = U.T("Replay ID " + code + " (in-game Replays tab)", 12, P.Text); ct.VerticalAlignment = VerticalAlignment.Center; ct.Margin = new Thickness(0, 0, 6, 0); cr.Children.Add(ct);
                var cb = RowAct("Copy", () => CopyCode(code)); cr.Children.Add(cb);
                s.Children.Add(cr);
            }
            if (J.G(ReplaySaved, id) != null || LiveList().Any(x => x.Id == id))
            {
                var vl = VideoLine(id) as FrameworkElement; if (vl != null) { vl.Margin = new Thickness(-5, 4, 0, 0); s.Children.Add(vl); }
                s.Children.Add(ReplayMarkerEditor(id));   // v1.7 pass 2: deaths, ult windows, round starts, clips (Local17.cs)
            }
            return s;
        }
        // overall confidence of a read: your full line (match page / confirmed screen read) = HIGH, a partial line = MED, nothing = LOW
        internal static string CoachConfidence(LocalTimelineRecord rec)
        {
            if (rec == null || rec.Me.Count == 0) return "LOW";
            return rec.Sources.Contains("your match page") || rec.Sources.Contains("your confirmed scoreboard line") ? "HIGH" : "MED";
        }
        UIElement InspectCoach(string id, string mode, string map, string outc)
        {
            var s = new StackPanel { Tag = "inspect:coach" };
            var rec = CoachRecord(id, mode, map, outc); var finds = CoachsRead.Findings(rec); var lines = CoachsRead.Lines(rec);
            // 1.7.0-local hierarchy: which game, then VERDICT + CONFIDENCE + export actions, then the timeline bar, then the detail columns
            var hdr = U.T((rec.Result == "win" ? "WIN" : rec.Result == "loss" ? "LOSS" : "—") + " · " + (rec.Map != "" ? rec.Map : "—") + " · " + (rec.Mode != "" ? CoachModeLabel(rec.Mode) : "—") + (rec.HeroName != "" ? " · " + rec.HeroName : ""), 12, P.Dim);
            hdr.Tag = "coach:match"; hdr.TextWrapping = TextWrapping.Wrap; hdr.Visibility = Visibility.Collapsed; s.Children.Add(hdr);   // 2.0.1: the strip above already says it

            int bad = finds.Count(f => !f.Good), good = finds.Count(f => f.Good);
            var rd204 = CoachRead204.Build(rec);   // 2.0.4: multi-signal read (Pass204.cs)
            string verdict = finds.Count == 0 ? rd204.Headline
                : (bad > 0 ? bad + " to fix" : "") + (bad > 0 && good > 0 ? " · " : "") + (good > 0 ? good + " working" : "");
            string conf = CoachConfidence(rec);
            var vb = new StackPanel();
            var vr = U.Wrap();
            var vl = U.T("VERDICT", 10.5, P.Dim2, FontWeights.Bold); vl.VerticalAlignment = VerticalAlignment.Center; vl.Margin = new Thickness(0, 0, 8, 0); vr.Children.Add(vl);
            var vt = U.T(verdict, 15, bad > 0 || (finds.Count == 0 && rd204.Bad) ? (Brush)P.Orange : good > 0 || (finds.Count == 0 && rd204.Good) ? P.Green : P.Text, FontWeights.SemiBold); vt.TextWrapping = TextWrapping.Wrap; vt.Tag = "coach:verdict"; vt.VerticalAlignment = VerticalAlignment.Center; vt.Margin = new Thickness(0, 0, 10, 0); vr.Children.Add(vt);
            var cc = U.Chip("CONFIDENCE " + conf, conf == "HIGH" ? (Brush)P.Green : conf == "MED" ? P.Yellow : P.Orange, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.12), 10.5);
            cc.Tag = "coach:conf"; cc.VerticalAlignment = VerticalAlignment.Center;
            cc.ToolTip = "From: " + (rec.Sources.Count > 0 ? string.Join(", ", rec.Sources) : "nothing saved for this game yet") + ". High: your full stat line. Med: part of it. Low: none.";
            vr.Children.Add(cc); vb.Children.Add(vr);
            var nx = U.T(lines.Count > 0 ? lines[lines.Count - 1] : CoachsRead.NoData, 12.5, P.Text); nx.TextWrapping = TextWrapping.Wrap; nx.Margin = new Thickness(0, 3, 0, 0); nx.Tag = "coach:verdict:next"; vb.Children.Add(nx);
            // COPY + a short "Copied ✓" next to it
            var done = U.T("", 12, P.Green, FontWeights.SemiBold); done.VerticalAlignment = VerticalAlignment.Center; done.Margin = new Thickness(6, 0, 0, 0); done.Tag = "inspect:coach:copied";
            System.Windows.Threading.DispatcherTimer hide = null;
            Action flash = () =>
            {
                done.Text = "Copied ✓";
                if (SelfTest) return;
                if (hide != null) hide.Stop();
                hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                hide.Tick += (o0, e0) => { hide.Stop(); done.Text = ""; }; hide.Start();
            };
            var cp = U.Button("Copy this game as text", () => { if (CopyCoachSummary(id, mode, map, outc)) flash(); });
            cp.Tag = "inspect:coach:copy";
            cp.ToolTip = "Copies this game as plain text plus JSON (your own numbers only; unknowns are null; no other player's data) for notes or an outside AI review.";
            var vod = U.Button("Copy a prompt for an AI review", () => { if (CopyVodPrompt(id, mode, map, outc)) flash(); });
            vod.Tag = "inspect:coach:vod";
            vod.ToolTip = "Copies a prompt for an AI to review your recording: this game's numbers, your markers grouped into fights, and your role's baseline. Other players' names, your name and ids are taken out.";
            var cr2 = U.Wrap(); cr2.Margin = new Thickness(-5, 6, 0, 0);
            var els2 = new List<FrameworkElement> { cp, vod };
            if (J.S(cfg, "external_ingest") == "True")   // 2.0.1: READ MY SCREEN -> collector inbox (source.kind "ocr")
            {
                var ocr = U.Button("Save my line as a match file", () => { string err = ExportOcrSnapshot(id); if (err == "") { done.Text = "Sent to inbox ✓"; } else SetStatus(err); });
                ocr.Tag = "inspect:coach:ocr";
                ocr.ToolTip = "Saves your confirmed line from this game as a match file on this PC. Only your own numbers and UID go in it.";
                els2.Add(ocr);
            }
            els2.Add(done);
            foreach (var el in els2) cr2.Children.Add(el);
            vb.Children.Add(cr2);
            var vbox = new Border { Child = vb, Background = P.B("#FFFFFF", 0.035), BorderBrush = P.B("#FFFFFF", 0.08), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 6), Margin = new Thickness(0, 6, 0, 0), Tag = "coach:top" };
            // 2.0: zone 1 = verdict (+ the read's moments), copy actions, timeline bar, 2D map replay
            var rsp = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Tag = "coach:moments" };
            foreach (var f in finds.Where(f0 => !IsWrong206(id, f0))) rsp.Children.Add(FindingCard206(id, f));   // 2.0.6: WRONG (Pass206.cs)
            { var wl = WrongLine206(id); if (wl != null) rsp.Children.Add(wl); }
            if (finds.Count == 0) { var none = U.T(rd204.Signals.Count > 0 ? "No fixed rule fired, so the read compares every number: " + string.Join(" · ", rd204.Signals.Take(3)) + "." : lines.Count > 0 ? lines[lines.Count - 1] : CoachsRead.NoData, 13, P.Text); none.TextWrapping = TextWrapping.Wrap; none.Tag = "coach:line"; rsp.Children.Add(none); }
            var note = rec.Events.Where(e => e.Type == "note" && e.Data != "").OrderBy(e => e.At).FirstOrDefault();
            if (note != null) { var nt = U.T("✎ Your note" + (note.At >= 0 ? " at " + CoachsRead.Clock(note.At) : "") + ": " + note.Data, 12.5, P.Text); nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 2, 0, 6); rsp.Children.Add(nt); }
            vb.Children.Add(rsp);
            { var fb = Safe("fight by fight", () => FightBlock206(id, rec)); if (fb != null) vb.Children.Add(fb); }   // 2.0.6
            vb.Children.Add(CoachNext204(id, rec, rd204));   // 2.0.4: next-game directives + VOD checklist
            vb.Children.Add(ReplayTimelineBar(id, rec));   // rounds, fights, marker ticks; click = seek / copy (Local17.cs)
            vb.Children.Add(Safe("2d map replay", () => MapReplay(id, rec)) ?? new StackPanel());   // Local20.cs
            s.Children.Add(vbox);
            { var dg = Safe("diagnostics", () => DiagnosticsBlock(rec, false)); if (dg != null) s.Children.Add(Zone((FrameworkElement)dg, "coach:card:diag")); }   // 2.0.1 (Coach201.cs)

            // zone 2: two balanced columns of cards
            Func<string, FrameworkElement, FrameworkElement> card = (tag, el) => Zone(el, tag);
            var left = new StackPanel();
            left.Children.Add(card("coach:card:analytics", CoachDimsBlock(rec)));
            left.Children.Add(card("coach:card:matchup", CoachMatchup(id, rec)));
            var right = new StackPanel { Margin = new Thickness(narrow ? 0 : 10, 0, 0, 0) };
            right.Children.Add(card("coach:card:impact", CoachFactorStrip(id, rec)));
            right.Children.Add(card("coach:card:replay", CoachReplaySlot(id)));
            if (narrow) { s.Children.Add(left); s.Children.Add(right); }
            else { var cols = U.Cols(1, 1); cols.Margin = new Thickness(0, 2, 0, 0); left.Margin = new Thickness(0, 0, 10, 0); cols.Children.Add(U.At(left, 0)); cols.Children.Add(U.At(right, 1)); s.Children.Add(cols); }
            var nc = ServerLine(NotCapturedLine, rec.Inbox, "coach:server", 11); nc.Opacity = 0.85; if (rec.Review != null) nc.Text = "Who killed whom, abilities and healing received: see Full review. Damage boost received: " + LocalTimelineRecord.NotCaptured; s.Children.Add(nc);   // 2.0.2: filled from the collector record

            // what the read used + the fixed-rules promise: quiet footer
            var meta = new List<string> { "Used: " + (rec.Sources.Count > 0 ? string.Join(", ", rec.Sources) : "nothing saved for this game yet") };
            if (rec.SubRole != "") meta.Add("sub-role " + rec.SubRole);
            if (rec.MapMarkers > 0) meta.Add(rec.MapMarkers + " of your markers on " + rec.Map);
            if (rec.MapNote != "") meta.Add("your route: " + rec.MapNote);
            var used = U.T(string.Join(" · ", meta) + ". Fixed rules on your own saved data: the same game always gives the same read; nothing is sent anywhere.", 10.5, P.Dim2); used.Opacity = 0.8; used.TextWrapping = TextWrapping.Wrap; used.Margin = new Thickness(0, 8, 0, 0); used.Tag = "coach:meta"; s.Children.Add(used);
            return s;
        }

        // ------------------------------------------------------------ YOUR LINE (scoreboard read: confirm which row is you)
        int myRowIdx = -1; bool myRowConfirmed;
        void ResetMyRow() { myRowIdx = -1; myRowConfirmed = false; }
        void GuessMyRow()
        {
            myRowConfirmed = false; myRowIdx = -1;
            if (curRows == null) return;
            string me = J.S(J.G(D, "player"), "name").Trim();
            if (me == "") return;
            for (int i = 0; i < curRows.Count; i++) if (string.Equals((curRows[i].Name ?? "").Trim(), me, StringComparison.OrdinalIgnoreCase)) { myRowIdx = i; return; }
        }
        static Dictionary<string, object> MyLineOf(PlayerRow r)
        {
            Func<long, object> n = v => v < 0 ? null : (object)v;
            return new Dictionary<string, object> { { "hero", r.HeroId }, { "kills", n(r.K) }, { "deaths", n(r.D) }, { "assists", n(r.A) }, { "damageDealt", n(r.Damage) }, { "healingGiven", n(r.Healing) }, { "damageBlocked", n(r.Blocked) } };
        }
        UIElement MyLineCard()
        {
            var s = new StackPanel { Tag = "reader:myline" };
            s.Children.Add(U.Section("Your line"));
            if (curRows == null || curRows.Count == 0) return U.Card(s);
            if (myRowIdx < 0 || myRowIdx >= curRows.Count)
            {
                var t = U.T("Which row is you? Your line becomes your stat line for this game once you confirm it (other players' rows are never used). Pick your name:", 12.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
                var w = U.Wrap(); w.Margin = new Thickness(0, 6, 0, 0);
                for (int i = 0; i < curRows.Count; i++) { int ii = i; var b = RowAct(curRows[i].Name != "" ? curRows[i].Name : "Row " + (i + 1), () => { myRowIdx = ii; myRowConfirmed = false; Show("matchlog"); }); b.Tag = "reader:myline:pick"; b.Margin = new Thickness(0, 0, 4, 4); w.Children.Add(b); }
                s.Children.Add(w);
                return U.Card(s);
            }
            var r = curRows[myRowIdx]; var h = r.HeroId != "" ? Get(r.HeroId) : null;
            Func<long, string> f = v => v < 0 ? "—" : v.ToString("N0", CultureInfo.InvariantCulture);
            var line = U.T((r.Name != "" ? r.Name : "Row " + (myRowIdx + 1)) + " · " + (h != null ? h.Name : "hero?") + " · K/D/A " + (r.K < 0 ? "—" : "" + r.K) + "/" + (r.D < 0 ? "—" : "" + r.D) + "/" + (r.A < 0 ? "—" : "" + r.A)
                + " · damage " + f(r.Damage) + " · healing " + f(r.Healing) + " · blocked " + f(r.Blocked), 13.5, myRowConfirmed ? P.Green : P.Text, FontWeights.SemiBold);
            line.TextWrapping = TextWrapping.Wrap; line.Tag = "reader:myline:text"; s.Children.Add(line);
            var hint = U.T(myRowConfirmed ? "Confirmed: Save this game keeps it as your stat line (healing received, damage boost and abilities stay \"" + LocalTimelineRecord.NotCaptured + "\")."
                : "Wrong number? Fix it in the table below first. Then confirm, and Save this game keeps it as your stat line.", 12, P.Dim2); hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 4, 0, 0); s.Children.Add(hint);
            var bar = U.Wrap(); bar.Margin = new Thickness(0, 8, 0, 0);
            var cb = U.Button(myRowConfirmed ? "✓ Confirmed" : "Confirm my line", () => { myRowConfirmed = !myRowConfirmed; Show("matchlog"); }, !myRowConfirmed); cb.Tag = "reader:myline:confirm"; bar.Children.Add(cb);
            var ch = U.Button("Not me", () => { myRowIdx = -1; myRowConfirmed = false; Show("matchlog"); }); bar.Children.Add(ch);
            s.Children.Add(bar);
            return U.Card(s);
        }

        // ------------------------------------------------------------ self-tests
        void Engine17SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<List<FrameworkElement>> els = () => all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
            step("1.7 RANKED PLAN trend: same window as the rank chart, three states, under-2 and NaN guards, no games estimate", () =>
            {
                Func<double, double[], Dictionary<string, object>> mi = (start, rs) =>
                {
                    var d = new Dictionary<string, object> { { "rankGraph", rs.Select(v => (object)new Dictionary<string, object> { { "rs", v }, { "rd", 0.0 }, { "win", true }, { "t", 0.0 } }).ToArray() } };
                    if (!double.IsNaN(start)) d["rankStart"] = start; return d;
                };
                Func<Dictionary<string, object>, string> tx = m => RankTrendText(RankTrend(m));
                if (tx(mi(double.NaN, new double[0])) != "Not enough ranked games yet") throw new Exception("0 games");
                if (tx(mi(3900, new[] { 3930.0 })) != "Not enough ranked games yet") throw new Exception("1 game");
                if (tx(mi(double.NaN, new[] { 3900.0, double.NaN })) != "Not enough ranked games yet") throw new Exception("NaN end");
                if (tx(mi(3900, new[] { 3910.0, 3920.0 })) != "+20.0 pts over last 2 games · Trending toward goal") throw new Exception("up: " + tx(mi(3900, new[] { 3910.0, 3920.0 })));
                if (tx(mi(3900, new[] { 3880.0, 3915.0 })) != "+15.0 pts over last 2 games · Holding steady") throw new Exception("+15 is steady");
                if (tx(mi(3900, new[] { 3890.0, 3885.0 })) != "−15.0 pts over last 2 games · Holding steady") throw new Exception("−15 is steady");
                if (tx(mi(3900, new[] { 3890.0, 3884.9 })) != "−15.1 pts over last 2 games · Trending away") throw new Exception("down: " + tx(mi(3900, new[] { 3890.0, 3884.9 })));
                if (tx(mi(double.NaN, new[] { 3900.0, 3902.4, 3901.0 })) != "+1.0 pts over last 3 games · Holding steady") throw new Exception("no start point: first game is the start");
                if (RankTrendBrush(RankTrend(mi(3900, new[] { 3950.0, 3960.0 }))) != P.Green || RankTrendBrush(RankTrend(mi(3900, new[] { 3850.0, 3800.0 }))) != P.Red) throw new Exception("colours");
                // on the page: the WINS NEEDED tile shows the trend, and no "games at your … win rate" line anywhere on the card
                if (J.G(D, "player") == null || J.G(J.G(D, "player"), "comp") == null) return;   // no profile (the public copy): RANKED PLAN shows the UID card
                Show("plan");
                var tr = els().OfType<TextBlock>().FirstOrDefault(x => Equals(x.Tag, "plan:trend"));
                var mine = J.G(D, "mine");
                string want = RankTrendText(RankTrend(mine));
                if (tr == null) { var any = els().OfType<TextBlock>().Any(x => x.Text == "goal reached"); if (!any) throw new Exception("no trend line on WINS NEEDED"); }
                else if (tr.Text != want) throw new Exception("tile says \"" + tr.Text + "\", the chart window says \"" + want + "\"");
                var cd = els().FirstOrDefault(x => Equals(x.Tag, "plan:countdown")); if (cd == null) throw new Exception("no Countdown card");
                var texts = all(cd).OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
                if (texts.Any(x => x.Contains(" games at your ") || x.Contains("what an average game gives you"))) throw new Exception("the games estimate is still on the Countdown card");
                if (!texts.Any(x => x.Contains("15 points up"))) throw new Exception("footnote doesn't explain the ±15 band");
            });
            step("1.7 Coach's Read: rules, fresh install, server-only fields, copy summary (text + JSON)", () =>
            {
                // made-up record: deaths spike + losing run + early death; the read is the same every time
                var rec = new LocalTimelineRecord { MatchKey = "x", Mode = "Competitive", Map = "Krakoa", Result = "loss", HeroId = "1036", HeroName = "Spider-Man", Role = "Duelist", DurationSec = 600, Impact = 30 };
                rec.Me["kills"] = 10.0; rec.Me["deaths"] = 9.0; rec.Me["assists"] = 2.0;
                rec.Ctx["usualD10"] = 5.0; rec.Ctx["ieUsual"] = 50; rec.Ctx["lossesBefore"] = 2;
                rec.Events.Add(new TimelineEvent { At = 70, Type = "death", Data = "caught alone" }); rec.Events.Add(new TimelineEvent { At = 300, Type = "death", Data = "caught alone" });
                rec.Events.Add(new TimelineEvent { At = 400, Type = "note", Data = "rotate earlier" });
                var fs = CoachsRead.Findings(rec);
                if (fs.Count != 3 || fs[0].Tag != "DEATHS" || fs.Any(x => x.Next == "" || x.Text == "")) throw new Exception("findings: " + string.Join(" | ", fs.Select(x => x.Tag)));
                var fd = fs.FirstOrDefault(x => x.Tag == "FIRST DEATH"); if (fd != null && fd.At != 70) throw new Exception("first death time");
                if (fs.Any(x => x.Tag == "IMPACT" && !double.IsNaN(x.At))) throw new Exception("a time was made up for a finding without one");
                var l1 = CoachsRead.Lines(rec); var l2 = CoachsRead.Lines(rec);
                if (string.Join("|", l1) != string.Join("|", l2)) throw new Exception("not deterministic");
                if (l1.Count != 5 || !l1[0].StartsWith("Deaths spiked: 9 per 10 min against your usual 5 on Spider-Man") || !l1.Any(x => x.StartsWith("Your note at 6:40: rotate earlier")) || !l1[4].StartsWith("Next game:"))
                    throw new Exception("lines: " + string.Join(" | ", l1));
                if (!l1.Take(3).Any(x => x.StartsWith("Impact 30, 20 under your usual 50"))) throw new Exception("impact rule: " + string.Join(" | ", l1));
                string sum = rec.Summary(l1), js = rec.Json(l1);
                if (!sum.StartsWith("LOSS · Krakoa · Competitive") || !sum.Contains("healing received not recorded") || !sum.Contains("damage boost received not recorded") || sum.Contains("NaN")) throw new Exception("summary: " + sum);
                var parsed = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(js) as Dictionary<string, object>;
                if (parsed == null || J.S(parsed, "schema") != "timestream-summary.v1" || J.A(parsed, "notCapturedLocally").Length != 3 || J.G(J.G(parsed, "me"), "healingReceived") != null || J.A(parsed, "coachRead").Length != 5)
                    throw new Exception("json: " + js);
                // nothing saved: one honest line, no NaN
                var empty = CoachsRead.Lines(BuildTimeline("no-such-game"));
                if (empty.Count != 1 || !empty[0].StartsWith("Not enough saved data")) throw new Exception("empty: " + string.Join(" | ", empty));
                if (BuildTimeline("").Summary(CoachsRead.Lines(BuildTimeline(""))).Contains("NaN")) throw new Exception("NaN in an empty summary");
                // the tab on a real game (when this PC has one) and the copy button
                var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); if (g0 == null) return;
                string id = J.S(g0, "id"); var keepI = inspectId; var keepT = inspectTab; lastCoachCopy = "";
                try
                {
                    inspectId = id; inspectTab = "coach"; Show("match");
                    var tg = els().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (!tg.Contains("inspect:tab:coach") || !tg.Contains("inspect:coach") || !tg.Contains("inspect:coach:copy") || tg.Count(x => x == "coach:server") != 1 || tg.Count(x => x == "coach:line") < 1
                        || !tg.Contains("coach:factors") || !tg.Contains("coach:matchup") || !tg.Contains("coach:replay")) throw new Exception("tab parts missing");
                    if (!els().OfType<TextBlock>().Any(x => Equals(x.Tag, "coach:server") && (x.Text.EndsWith(LocalTimelineRecord.NotCaptured) || x.Text.StartsWith("From your collector file:")) && (x.ToolTip as string ?? "").Contains("replay file"))) throw new Exception("server-only fields don't say Not recorded");
                    var rc206 = CoachRecord(id, null, null, null); int want206 = CoachsRead.Findings(rc206).Count(f => !IsWrong206(id, f)) + Math.Min(5, FightRead206(rc206).Findings.Count(f => !IsWrong206(id, f)));   // 2.0.6: the fight findings are cards too
                    if (tg.Count(x => x == "coach:moment") != want206 || tg.Count(x => x == "coach:next") != tg.Count(x => x == "coach:moment")) throw new Exception("one moment card + one next-game cue per finding");
                    var rs = els().OfType<TextBlock>().FirstOrDefault(x => Equals(x.Tag, "coach:replay:state"));
                    if (rs == null || (VideoOf(id) == "" && !rs.Text.StartsWith("No recording attached"))) throw new Exception("replay slot state");
                    if (els().OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("NaN"))) throw new Exception("NaN on the tab");
                    var cpb = els().FirstOrDefault(x => Equals(x.Tag, "inspect:coach:copy")); if (cpb == null) throw new Exception("no COPY button"); cpb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = cpb });
                    var cpd = els().OfType<TextBlock>().FirstOrDefault(x => Equals(x.Tag, "inspect:coach:copied"));
                    if (cpd == null || cpd.Text != "Copied ✓") throw new Exception("no Copied feedback");
                    var hd = els().OfType<TextBlock>().FirstOrDefault(x => Equals(x.Tag, "coach:match")); var strip = J.S(g0, "mode");
                    if (hd == null || (strip != "" && !hd.Text.Contains(strip))) throw new Exception("coach header mode: " + (hd != null ? hd.Text : "none"));
                    if (!lastCoachCopy.Contains("\r\n\r\nJSON:\r\n{\"schema\":\"timestream-summary.v1\"") || lastCoachCopy.Contains("NaN")) throw new Exception("copy: " + lastCoachCopy.Substring(0, Math.Min(200, lastCoachCopy.Length)));
                }
                finally { inspectId = keepI; inspectTab = keepT; }
            });
            step("1.7 HOME trend, SCOREBOARD your row + bars, ANALYSIS server-only line, one scoreboard for both tabs", () =>
            {
                var mine = J.G(D, "mine"); string want = RankTrendText(RankTrend(mine));
                if (J.G(J.G(D, "player"), "comp") != null)
                {
                    Show("home");
                    var ht = els().OfType<TextBlock>().Where(x => Equals(x.Tag, "home:trend")).ToList();
                    var hTexts = els().OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
                    if (hTexts.Any(x => x.Contains(" games at your ") && x.Contains("win rate"))) throw new Exception("HOME still shows the games estimate");
                    if (ht.Count > 0 && ht.Any(x => x.Text != want)) throw new Exception("HOME trend differs from RANKED PLAN: " + string.Join(" | ", ht.Select(x => x.Text)));
                    if (ht.Count == 0 && !hTexts.Any(x => x.Equals("goal reached", StringComparison.OrdinalIgnoreCase))) throw new Exception("no trend line on HOME");
                }
                var keepI = inspectId; var keepT = inspectTab; object keepUid = J.G(cfg, "player_id");
                try
                {
                    if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";   // the sample's "you" (memory only)
                    string mid = LiveUseSample(); liveOpen = ""; var b = liveBoards[mid];   // only the breakdown's copy of the board
                    string uid0 = J.S(cfg, "player_id");
                    inspectId = mid; inspectTab = "scoreboard"; Show("match");
                    var tg = els().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (uid0 != null && tg.Count(x => x == "board:me") != 1) throw new Exception("your row isn't highlighted once (" + tg.Count(x => x == "board:me") + ")");
                    if (tg.Count(x => x == "board:bar") < 2) throw new Exception("no damage / healing bars on the scoreboard");
                    // COACH'S READ on the same loaded board: your share of the team + their players in your role; the copy never holds them
                    inspectTab = "coach"; Show("match"); tg = els().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (!tg.Contains("coach:duel:me") || tg.Count(x => x == "coach:share") < 2) throw new Exception("matchup not drawn from the loaded scoreboard");
                    lastCoachCopy = ""; CopyCoachSummary(mid, null, null, null);
                    var others = b.Players.Where(x => J.S(x, "uid") != uid0).Select(x => J.S(x, "name")).Where(x => x.Length >= 3).ToList();
                    if (others.Any(x => lastCoachCopy.Contains(x))) throw new Exception("the copied summary holds another player's name");
                    inspectTab = "analysis"; Show("match"); tg = els().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (tg.Contains("inspect:insights:load") || !tg.Contains("inspect:lobbybar")) throw new Exception("ANALYSIS asks to load a scoreboard SCOREBOARD already has");
                    if (tg.Contains("inspect:bar") && (!tg.Contains("inspect:notcaptured") || els().OfType<TextBlock>().Any(x => x.Text == "Healing received" || x.Text == "Damage boost received")))
                        throw new Exception("server-only numbers should be one Not recorded line");
                }
                finally { inspectId = keepI; inspectTab = keepT; if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; LiveClearSample(); Show("home"); }
            });
            step("1.7 YOUR LINE: pick, confirm, save to a temp file, then it becomes the game's stat line", () =>
            {
                var keepRows = curRows; var keepRead = curRead; string keepStamp = curStamp, keepRes = curResult; var keepHist = histPathTest; int keepIdx = myRowIdx; bool keepConf = myRowConfirmed;
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-screen-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                try
                {
                    histPathTest = tmp;
                    var rows = new List<PlayerRow>();
                    for (int i = 0; i < 12; i++) rows.Add(new PlayerRow { Team = i < 6 ? 0 : 1, Name = "Player " + i, HeroId = "1036", K = i, D = 3, A = 2, Damage = 5000 + i, Healing = -1, Blocked = 0 });
                    curRows = rows; curRead = new MatchRead { Rows = rows, ReplayId = "999000111" }; curResult = "Victory"; curStamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    ResetMyRow(); Show("matchlog");
                    var tg = els().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (!tg.Contains("reader:myline") || tg.Count(x => x == "reader:myline:pick") != 12) throw new Exception("pick your row: " + tg.Count(x => x == "reader:myline:pick"));
                    myRowIdx = 4; Show("matchlog");
                    if (!els().Any(x => Equals(x.Tag, "reader:myline:confirm"))) throw new Exception("no CONFIRM MY LINE");
                    // not confirmed: saved as before, no stat line
                    string id0 = SaveCurrentId(); var e0 = LoadHistory().FirstOrDefault(x => J.S(x, "id") == id0);
                    if (e0 == null || J.S(e0, "meConfirmed") == "True" || J.G(e0, "myLine") != null) throw new Exception("an unconfirmed read became a stat line");
                    curRows = rows; curRead = new MatchRead { Rows = rows, ReplayId = "999000112" }; myRowIdx = 4; myRowConfirmed = true;
                    string id1 = SaveCurrentId(); var e1 = LoadHistory().FirstOrDefault(x => J.S(x, "id") == id1);
                    var line = J.G(e1, "myLine");
                    if (e1 == null || J.S(e1, "meConfirmed") != "True" || J.N(line, "kills") != 4 || J.N(line, "damageDealt") != 5004 || J.G(line, "healingGiven") != null || J.S(e1, "name") != "") throw new Exception("confirmed line: " + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(e1));
                    if (myRowIdx != -1 || myRowConfirmed) throw new Exception("YOUR LINE not reset after saving");
                    if (ScreenLineFor("no-such-game", (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds) == null) throw new Exception("a confirmed line saved now isn't found for a game that just ended");
                    if (ScreenLineFor("no-such-game", (DateTime.UtcNow.AddHours(-3) - new DateTime(1970, 1, 1)).TotalSeconds) != null) throw new Exception("a line 3 h away matched");
                }
                finally
                {
                    histPathTest = keepHist; try { File.Delete(tmp); } catch { }
                    curRows = keepRows; curRead = keepRead; curStamp = keepStamp; curResult = keepRes; myRowIdx = keepIdx; myRowConfirmed = keepConf; Show("home");
                }
            });
        }
    }
}
