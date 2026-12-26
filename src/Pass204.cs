// Timestream 2.0.4 "ahead of the trackers" pass (user GO 2026-12-18). Local only: no memory reading, no injection, no network,
// no collector code. ImpactEngine / RankedImpact math untouched.
// 1. COACH'S READ never says "Nothing stood out": a multi-signal read (deaths, kills + assists, damage, final hits, healing per
//    10 min against your usual / the lobby for your role, SVP / MVP, losing run, last-3 form, the collector's openings, fights
//    and ult value) gives a headline, 2-3 next-game directives for the hero you played and a VOD timestamp checklist.
// 2. 2D MAP REPLAY: PACE bands (the game cut into time slices, coloured by what your markers say happened), a time lane of
//    fight / death / ult rings on the map when no positions were captured, smoother play. MATCH > ANALYSIS fills from your
//    collector file or your confirmed screen read when there is no match page (with its provenance).
// 3. RANKED PLAN headline = your rank from your rank points; the Local SR estimate is a calibration / pace indicator with a
//    confidence weight. PROFICIENCY says which games its counters include; typed levels say MANUAL OVERRIDE. TIER & META
//    checks the tier list against your own pool: comfort swaps, low samples, role and team-up gaps.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RivalsCompanion
{
    public class Read204
    {
        public string Headline = "", Leak = "", Worked = "";   // 2.0.6: the biggest gap each way, for the match list
        public bool Bad, Good;
        public List<string> Signals = new List<string>();
        public List<string> Directives = new List<string>();
        public List<Tuple<double, string>> Checklist = new List<Tuple<double, string>>();
        public bool ChecklistFromMarkers;
    }

    public static class CoachRead204
    {
        static string N1(double v) { return double.IsNaN(v) ? "—" : v >= 1000 ? Math.Round(v).ToString("N0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture); }
        class Sig { public string Key, Name, BaseLabel; public double Mine, Base, Gap; }   // Gap > 0 = better than the baseline

        public static Read204 Build(LocalTimelineRecord rec)
        {
            var r = new Read204();
            if (rec == null) return r;
            bool noData = rec.Me.Count == 0 && double.IsNaN(rec.Impact);
            double dur = rec.DurationSec, p10 = !double.IsNaN(dur) && dur >= 120 ? dur / 600.0 : double.NaN;
            Func<string, double> per10 = k => { double v = rec.MeNum(k); return double.IsNaN(v) || double.IsNaN(p10) ? double.NaN : v / p10; };
            string roleWord = rec.Role != "" ? rec.Role.ToLowerInvariant() + "s" : "players";
            var sig = new List<Sig>();
            Action<string, string, double, double, string, int> add = (key, name, mine, bas, label, better) =>
            {
                if (double.IsNaN(mine) || double.IsNaN(bas) || bas <= 0) return;
                sig.Add(new Sig { Key = key, Name = name, Mine = mine, Base = bas, BaseLabel = label, Gap = better * (mine - bas) / bas });
            };
            // deaths and kills + assists: your usual on this hero first, else the lobby for your role
            double uD = rec.CtxOr("usualD10"); string uLab = "your usual" + (rec.HeroName != "" ? " on " + rec.HeroName : "");
            if (!double.IsNaN(uD)) add("deaths", "Deaths", per10("deaths"), uD, uLab, -1); else add("deaths", "Deaths", per10("deaths"), rec.CtxOr("lobbyD10"), "the lobby's " + roleWord, -1);
            double uKA = rec.CtxOr("usualK10") + rec.CtxOr("usualA10"); double mKA = per10("kills") + per10("assists");
            if (!double.IsNaN(uKA)) add("ka", "Kills + assists", mKA, uKA, uLab, 1); else add("ka", "Kills + assists", mKA, rec.CtxOr("lobbyKA10"), "the lobby's " + roleWord, 1);
            if (rec.Role != "Strategist") add("dmg", "Damage", per10("damageDealt"), rec.CtxOr("lobbyDmg10"), "the lobby's " + roleWord, 1);
            if (rec.Role == "Duelist") add("fh", "Final hits", per10("finalHits"), rec.CtxOr("lobbyFh10"), "the lobby's " + roleWord, 1);
            if (rec.Role == "Strategist") add("heal", "Healing", per10("healingGiven"), rec.CtxOr("lobbyHeal10"), "the lobby's " + roleWord, 1);
            if (rec.Role == "Vanguard") add("tk", "Damage taken", per10("damageTaken"), rec.CtxOr("lobbyTk10"), "the lobby's " + roleWord, 1);
            foreach (var s in sig)
                r.Signals.Add(s.Name + " " + N1(s.Mine) + "/10 min vs " + N1(s.Base) + " (" + s.BaseLabel + ", " + (s.Gap >= 0 ? "+" : "−") + Math.Round(Math.Abs(s.Gap) * 100) + "%)");
            var worst = sig.OrderBy(s => s.Gap).FirstOrDefault(); var best = sig.OrderByDescending(s => s.Gap).FirstOrDefault();
            // the collector's event digest: openings, fights, ult value (no times, counts only)
            var ev = J.G(rec.Inbox, "ev");
            // 3.0.3: the fights' real first kill, both teams (First303). ev.ok / ev.od are your own first event in a fight, which can come after someone else's
            var f3 = First303.Read(new object[] { rec.Inbox }); double ok = f3.Games == 1 ? f3.Kill.N : double.NaN, od = f3.Games == 1 ? f3.Death.N : double.NaN, fr = J.N(ev, "fr"), fw = J.N(ev, "fw"), ultU = J.N(ev, "ultU"), ultHit = J.N(ev, "ultHit");
            bool openLeak = !double.IsNaN(od) && !double.IsNaN(ok) && od >= 2 && od > ok;
            if (!double.IsNaN(od) && !double.IsNaN(ok)) r.Signals.Add("First kill of a fight: yours " + ok + ", you died first " + od + " (collector)");
            if (!double.IsNaN(fr) && fr > 0) r.Signals.Add("Fights won " + fw + " of " + fr + " (collector)");
            if (!double.IsNaN(ultU) && ultU > 0 && !double.IsNaN(ultHit)) r.Signals.Add("Ults with a kill " + ultHit + " of " + ultU + " (collector)");
            double lb = rec.CtxOr("lossesBefore"), l3 = rec.CtxOr("ieLast3"), ieAll = rec.CtxOr("ieAll"), ie = rec.Impact, ieU = rec.CtxOr("ieUsual");
            if (!double.IsNaN(ie) && !double.IsNaN(ieU)) r.Signals.Add("Impact " + Math.Round(ie) + " vs your usual " + Math.Round(ieU));
            if (!double.IsNaN(lb) && lb >= 2) r.Signals.Add("Came after " + lb + " losses in a row (Tilt Guard)");
            bool loss = rec.Result == "loss", svp = rec.Award == "SVP", mvp = rec.Award == "MVP";

            // headline: the biggest gap, said with its numbers
            Func<Sig, string> say = s => s.Name + " " + N1(s.Mine) + " per 10 min vs " + N1(s.Base) + " (" + s.BaseLabel + ")";
            if (worst != null && worst.Gap <= -0.15) r.Leak = "Main leak: " + say(worst);
            if (best != null && best.Gap >= 0.15) r.Worked = "Strongest: " + say(best);
            if (noData) r.Headline = "Not enough saved data yet";
            else if ((svp || mvp) && best != null && best.Gap > 0)
            { r.Headline = (svp ? "SVP in a loss" : "MVP") + ": " + say(best) + (svp ? "; the loss came from the fights, not your line" : ""); r.Good = true; }
            else if (svp) { r.Headline = "SVP in a loss: your line was your team's best; review the fights you lost"; r.Good = true; }
            else if (worst != null && worst.Gap <= -0.15) { r.Headline = "Main leak: " + say(worst); r.Bad = true; }
            else if (openLeak) { r.Headline = "Main leak: you died first in " + od + " fights and got the first kill in " + ok; r.Bad = true; }
            else if (best != null && best.Gap >= 0.15) { r.Headline = "Strongest: " + say(best) + (loss ? "; the loss wasn't on your line" : ""); r.Good = true; }
            else if (sig.Count > 0) r.Headline = "Level game: " + string.Join(", ", sig.Select(s => s.Name.ToLowerInvariant())) + " within 15% of " + sig[0].BaseLabel + (loss ? "; the fights decided it" : "");
            else if (!double.IsNaN(ie) && !double.IsNaN(ieU)) { r.Headline = "Impact " + Math.Round(ie) + " against your usual " + Math.Round(ieU) + (ie < ieU ? ": under it" : ": at or over it"); r.Bad = ie < ieU - 5; r.Good = ie >= ieU + 5; }
            else r.Headline = "K/D/A only for this game: " + N1(rec.MeNum("kills")) + "/" + N1(rec.MeNum("deaths")) + "/" + N1(rec.MeNum("assists"));

            // directives: the leak, the hero, then the run / ults / a second hero tip
            var dir = new List<string>();
            var leak = worst != null && worst.Gap <= -0.08 ? worst.Key : openLeak ? "open" : "";
            string hn = rec.HeroName != "" ? rec.HeroName : "your hero";
            switch (leak)
            {
                case "deaths": dir.Add("Cut deaths: take each fight's first 10 s from cover your healer can see, and back off at half health (" + N1(worst.Mine) + " vs " + N1(worst.Base) + " per 10 min)."); break;
                case "ka": dir.Add("Be in more fights: join when your tank engages, not after; " + N1(worst.Mine) + " kills + assists per 10 min against " + N1(worst.Base) + "."); break;
                case "dmg": dir.Add("More damage: spend a cooldown in every fight and shoot the target your team is already on (" + N1(worst.Mine) + " vs " + N1(worst.Base) + " per 10 min)."); break;
                case "fh": dir.Add("Finish kills: switch to the enemy under 30% health instead of spreading damage (" + N1(worst.Mine) + " final hits vs " + N1(worst.Base) + " per 10 min)."); break;
                case "heal": dir.Add("Heal first: keep healing whoever is taking damage; shoot only when everyone is over 70% (" + N1(worst.Mine) + " vs " + N1(worst.Base) + " per 10 min)."); break;
                case "tk": dir.Add("Take more space as " + hn + ": stand in front so the enemy shoots you, not your backline (" + N1(worst.Mine) + " vs " + N1(worst.Base) + " damage taken per 10 min)."); break;
                case "open": dir.Add("Stop dying first: hold the first duel until a teammate is with you (you were the first to die in " + od + " fights)."); break;
                default:
                    if (best != null && best.Gap > 0) dir.Add("Keep what worked: " + (best.Key == "deaths" ? "you died " + Math.Round(best.Gap * 100) + "% less than " : best.Name.ToLowerInvariant() + " was " + Math.Round(best.Gap * 100) + "% over ") + best.BaseLabel + "; play the next game the same way.");
                    break;
            }
            if (rec.HeroTips.Count > 0) dir.Add("On " + hn + ": " + rec.HeroTips[0]);
            if (rec.HeroDont != "") dir.Add("Avoid on " + hn + ": " + rec.HeroDont);
            if (!double.IsNaN(lb) && lb >= 2) dir.Insert(Math.Min(1, dir.Count), "Take 10 minutes away before the next ranked game (" + lb + " losses in a row before this one).");
            else if (!double.IsNaN(l3) && !double.IsNaN(ieAll) && l3 <= ieAll - 15) dir.Insert(Math.Min(1, dir.Count), "Your last 3 games averaged Impact " + Math.Round(l3) + " (usually " + Math.Round(ieAll) + "): take a short break or swap to your best hero.");
            else if (!double.IsNaN(ultU) && ultU >= 2 && !double.IsNaN(ultHit) && ultHit * 2 < ultU) dir.Add("Ult: only " + ultHit + " of " + ultU + " got a kill; save it for a fight your team commits to.");
            if (rec.HeroTips.Count > 1) dir.Add(hn + " tip: " + rec.HeroTips[1]);
            if (dir.Count == 0) dir.Add(noData ? CoachsRead.NoData : "Next game: mark your deaths and ults (⏱ on this game) so the next read can point at a moment.");
            r.Directives = dir.Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(3).ToList();

            // VOD checklist: your markers first; without them, the windows every review starts with
            var marks = rec.Events.Where(e => e.At >= 0 && (e.Type == "death" || e.Type == "ult" || e.Type == "clip" || e.Type == "fight" || e.Type == "kill")).OrderBy(e => e.At).ToList();
            int nDeath = 0;
            foreach (var e in marks)
            {
                string what;
                if (e.Type == "death") { nDeath++; if (nDeath > 4) continue; what = (nDeath == 1 ? "First death" : "Death " + nDeath) + (e.Data != "" ? " (" + e.Data + ")" : "") + ": what did you see 5 s before? Was a teammate in range?"; }
                else if (e.Type == "ult") what = e.Data.StartsWith("ready") ? "Ult ready: how long until you used it?" : "Ult used: who did it hit, and did your team follow?";
                else if (e.Type == "kill") what = "Kill: who set it up, and did you push after?";
                else if (e.Type == "fight") what = "Fight" + (e.Data != "" ? " (" + e.Data + ")" : "") + ": who took the first duel?";
                else what = "Clip" + (e.Data != "" ? ": " + e.Data : "");
                r.Checklist.Add(Tuple.Create(e.At, what));
                if (r.Checklist.Count >= 6) break;
            }
            r.ChecklistFromMarkers = r.Checklist.Count > 0;
            if (r.Checklist.Count == 0 && !noData)
            {
                double D = !double.IsNaN(dur) && dur > 0 ? dur : 600;
                r.Checklist.Add(Tuple.Create(0.0, "First fight (0:00 to " + CoachsRead.Clock(Math.Min(90, D)) + "): who took the first duel, and where were you?"));
                if (leak == "deaths" || leak == "open") r.Checklist.Add(Tuple.Create(Math.Round(D * 0.33), "Your deaths: pause at each kill-feed line with your name and look 5 s back."));
                r.Checklist.Add(Tuple.Create(Math.Round(D * 0.5), "Middle of the game: were you with your team when the fight started?"));
                r.Checklist.Add(Tuple.Create(Math.Max(0, Math.Round(D - 90)), "Last fight: ult timing and where you stood."));
            }
            return r;
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ 1. COACH'S READ: context, inbox line, hero tips
        void Enrich204(LocalTimelineRecord rec, string id)
        {
            var p = J.G(D, "player");
            var tg = J.A(p, "targets").FirstOrDefault(x => J.S(x, "id") == rec.HeroId);
            if (tg != null) { double k = J.N(tg, "k"), a = J.N(tg, "a"); if (!double.IsNaN(k) && !double.IsNaN(a)) { rec.Ctx["usualK10"] = k; rec.Ctx["usualA10"] = a; } }
            var lob = J.G(J.G(J.G(MatchStats(), id), "lobby"), rec.Role);   // per 10 minutes already (update.py)
            foreach (var kv in new[] { new[] { "dmg", "lobbyDmg10" }, new[] { "fh", "lobbyFh10" }, new[] { "heal", "lobbyHeal10" }, new[] { "tk", "lobbyTk10" } })
            { double v = J.N(lob, kv[0]); if (!double.IsNaN(v) && v > 0) rec.Ctx[kv[1]] = v; }
            var g = J.A(p, "recent").FirstOrDefault(x => J.S(x, "id") == id);
            rec.Award = J.S(g, "aw");
            FillFromInbox204(rec);
            var h = rec.HeroId != "" ? Get(rec.HeroId) : null;
            if (h != null)
            {
                string play = KitExtraS("play_notes", h.Name, "play"); if (play == "") play = FirstSentence204(h.Play);
                if (play != "") rec.HeroTips.Add(play);
                foreach (var t in h.Simple ?? new List<string>()) if (!string.IsNullOrEmpty(t) && rec.HeroTips.Count < 3) rec.HeroTips.Add(t);
                rec.HeroDont = KitExtraS("play_notes", h.Name, "dont");
            }
        }
        static string FirstSentence204(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int i = s.IndexOf(". "); return i > 20 && i < 220 ? s.Substring(0, i + 1) : s.Length <= 220 ? s : s.Substring(0, 217) + "…";
        }
        // the collector's saved line fills what the match page / screen read didn't (never overwrites)
        static readonly string[][] InboxToMe204 = {
            new[] { "dmg", "damageDealt" }, new[] { "heal", "healingGiven" }, new[] { "tk", "damageTaken" },
            new[] { "fh", "finalHits" }, new[] { "acc", "accuracy" }, new[] { "hr", "healingReceived" }, new[] { "br", "damageBoostReceived" } };
        internal static void FillFromInbox204(LocalTimelineRecord rec)
        {
            var e = rec.Inbox; if (e == null) return; int before = rec.Me.Count; bool any = false;
            foreach (var kv in new[] { new[] { "k", "kills" }, new[] { "d", "deaths" }, new[] { "a", "assists" } })
            { double v = J.N(e, kv[0]); if (!double.IsNaN(v) && !rec.Me.ContainsKey(kv[1])) { rec.Me[kv[1]] = v; any = true; } }
            var ln = J.G(e, "ln");
            foreach (var kv in InboxToMe204) { double v = J.N(ln, kv[0]); if (!double.IsNaN(v) && !rec.Me.ContainsKey(kv[1])) { rec.Me[kv[1]] = v; any = true; } }
            if (double.IsNaN(rec.DurationSec)) { double du = J.N(e, "dur"); if (!double.IsNaN(du) && du > 0) rec.DurationSec = du; }
            if (any && !rec.Sources.Contains("your collector file")) rec.Sources.Add("your collector file");
        }

        FrameworkElement CoachNext204(string id, LocalTimelineRecord rec, Read204 rd)
        {
            var s = new StackPanel { Tag = "coach:next204", Margin = new Thickness(0, 8, 0, 2) };
            if (rd.Directives.Count > 0)
            {
                s.Children.Add(U.T("NEXT GAME" + (rec.HeroName != "" ? " · " + rec.HeroName.ToUpperInvariant() : ""), 10.5, P.Dim2, FontWeights.Bold));
                int i = 0;
                foreach (var d in rd.Directives)
                {
                    i++; var t = U.T(i + ". " + d, 12.5, i == 1 && rd.Bad ? (Brush)P.Orange : P.Text); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 0); t.Tag = "coach:directive"; s.Children.Add(t);
                }
            }
            if (rd.Checklist.Count > 0)
            {
                var h = U.T("VOD CHECKLIST" + (rd.ChecklistFromMarkers ? (rec != null && rec.Sources.Contains("your full review") ? " · from this game's full review" : " · from your markers") : " · no markers saved: start with these windows"), 10.5, P.Dim2, FontWeights.Bold); h.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(h);
                foreach (var c in rd.Checklist)
                {
                    string stamp = CoachsRead.Clock(c.Item1); double at = c.Item1;
                    var row = U.Cols(-52, 1); row.Margin = new Thickness(0, 2, 0, 0); row.Tag = "coach:vod"; row.Cursor = System.Windows.Input.Cursors.Hand;
                    row.ToolTip = "Click: " + (VideoOf(id) != "" ? "play your recording from " : "copy ") + stamp;
                    var ts = U.T("☐ " + stamp, 12, P.Yellow, FontWeights.SemiBold); ts.FontFamily = P.Mono; row.Children.Add(U.At(ts, 0));
                    var tx = U.T(c.Item2, 12, P.Text); tx.TextWrapping = TextWrapping.Wrap; row.Children.Add(U.At(tx, 1));
                    U.Click(row, () => { mapScrub = at; ClickStamp(id, stamp); });
                    s.Children.Add(row);
                }
            }
            if (rd.Signals.Count > 0)
            {
                var sg = U.T("Signals: " + string.Join(" · ", rd.Signals), 10.5, P.Dim2); sg.TextWrapping = TextWrapping.Wrap; sg.Margin = new Thickness(0, 6, 0, 0); sg.Tag = "coach:signals"; s.Children.Add(sg);
            }
            return s;
        }

        // ------------------------------------------------------------ 2. MATCH > ANALYSIS without a match page
        // your stat line from the collector file (its own line) or the scoreboard line you confirmed after READ MY SCREEN
        internal object SynthMe204(string id, object inboxEntry, out string prov, out double dur)
        {
            prov = ""; dur = double.NaN;
            var ln = J.G(inboxEntry, "ln");
            if (inboxEntry != null && (!double.IsNaN(J.N(ln, "dmg")) || !double.IsNaN(J.N(ln, "heal"))))
            {
                var me = new Dictionary<string, object>();
                foreach (var k in new[] { "k", "d", "a" }) { double v = J.N(inboxEntry, k); if (!double.IsNaN(v)) me[k] = v; }
                foreach (var k in new[] { "dmg", "heal", "tk", "fh", "acc" }) { double v = J.N(ln, k); if (!double.IsNaN(v)) me[k] = k == "acc" && v > 1 ? v / 100 : v; }
                dur = J.N(inboxEntry, "dur");
                string kind = J.S(inboxEntry, "kind");
                prov = J.S(inboxEntry, "name") == Own303.Source ? "From the scoreboard Timestream read. It doesn't show damage taken or final hits." : "From your collector file" + (kind != "" ? " (" + kind + ")" : "") + ".";
                return me;
            }
            if (string.IsNullOrEmpty(id)) return null;
            var g = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id);
            double end = g != null ? J.N(g, "t") : J.N(J.G(ReplaySaved, id), "t");
            var line = ScreenLineFor(id, end);
            if (line == null) return null;
            var m2 = new Dictionary<string, object>();
            foreach (var kv in new[] { new[] { "kills", "k" }, new[] { "deaths", "d" }, new[] { "assists", "a" }, new[] { "damageDealt", "dmg" }, new[] { "healingGiven", "heal" } })
            { double v = J.N(line, kv[0]); if (!double.IsNaN(v) && v >= 0) m2[kv[1]] = v; }
            if (m2.Count == 0) return null;
            dur = J.N(g, "dur");
            prov = "From the scoreboard line you confirmed. That screen doesn't show damage taken or final hits.";
            return m2;
        }

        // ------------------------------------------------------------ 2. 2D MAP REPLAY: pace bands + a time lane of rings
        internal static int PaceBuckets204(double dur) { return (int)Math.Max(6, Math.Min(20, Math.Round(dur / 45))); }
        FrameworkElement PaceBands204(string id, LocalTimelineRecord rec, double dur)
        {
            var evs = rec.Events.Where(e => e.At >= 0 && e.At <= dur + 5).ToList();
            int n = PaceBuckets204(dur); double w = dur / n;
            var s = new StackPanel { Tag = "coach:map2d:pace", Margin = new Thickness(0, 4, 0, 0) };
            var head = U.Wrap();
            var ht = U.T("PACE", 10.5, P.Dim2, FontWeights.Bold); ht.Margin = new Thickness(0, 0, 8, 0); ht.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ht);
            var lg = U.T(evs.Count > 0 ? "each slice is " + Math.Round(w) + " s; color = what your markers say (red deaths, yellow ults, blue rounds, green kills); click = jump there" : "each slice is " + Math.Round(w) + " s; no markers yet, so slices only step your recording", 10.5, P.Dim2);
            lg.VerticalAlignment = VerticalAlignment.Center; lg.TextWrapping = TextWrapping.Wrap; head.Children.Add(lg);
            s.Children.Add(head);
            var g = new Grid { Height = 22, Margin = new Thickness(0, 3, 0, 0) };
            double maxI = 0; var info = new List<double[]>();
            for (int i = 0; i < n; i++)
            {
                double a = i * w, b = (i + 1) * w;
                var inB = evs.Where(e => e.At >= a && (e.At < b || (i == n - 1 && e.At <= b + 5))).ToList();
                double de = inB.Count(e => e.Type == "death"), ul = inB.Count(e => e.Type == "ult"), ro = inB.Count(e => e.Type == "round"), ki = inB.Count(e => e.Type == "kill" || e.Type == "fight"), ot = inB.Count - de - ul - ro - ki;
                double inten = de * 2 + ki * 1.5 + ul + ro * 0.5 + ot * 0.5; maxI = Math.Max(maxI, inten);
                info.Add(new[] { a, b, de, ul, ro, ki, ot, inten });
            }
            for (int i = 0; i < n; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var x = info[i]; double a = x[0], inten = x[7];
                string col = x[2] > 0 ? "#F2636F" : x[3] > 0 ? "#E9BE62" : x[5] > 0 ? "#3DDC84" : x[4] > 0 ? "#4DA3FF" : "#FFFFFF";
                double op = inten <= 0 ? 0.06 : 0.25 + 0.65 * inten / Math.Max(1, maxI);
                bool cur = mapScrub >= a && mapScrub < x[1];
                var parts = new List<string>();
                if (x[2] > 0) parts.Add(x[2] + (x[2] == 1 ? " death" : " deaths")); if (x[5] > 0) parts.Add(x[5] + " kill / fight"); if (x[3] > 0) parts.Add(x[3] + " ult"); if (x[4] > 0) parts.Add(x[4] + " round"); if (x[6] > 0) parts.Add(x[6] + " other");
                var bd = new Border { Background = P.B(col, op), Margin = new Thickness(0, 0, 2, 0), CornerRadius = new CornerRadius(3), Cursor = System.Windows.Input.Cursors.Hand, Tag = "coach:map2d:band",
                    BorderBrush = cur ? (Brush)P.Yellow : Brushes.Transparent, BorderThickness = new Thickness(cur ? 1.5 : 0),
                    ToolTip = CoachsRead.Clock(a) + " to " + CoachsRead.Clock(x[1]) + (parts.Count > 0 ? " · " + string.Join(", ", parts) : " · nothing marked") + "\nClick: " + (VideoOf(id) != "" ? "play your recording from " : "copy ") + CoachsRead.Clock(a) };
                double at = a; U.Click(bd, () => { mapScrub = at; ClickStamp(id, CoachsRead.Clock(at)); });
                Grid.SetColumn(bd, i); g.Children.Add(bd);
            }
            s.Children.Add(g);
            // with no markers, PREV / NEXT step the slices so the recording can still be walked through
            if (!evs.Any())
            {
                var stp = U.Wrap(); stp.Margin = new Thickness(0, 3, 0, 0);
                Action<int> go = d =>
                {
                    int cur = mapScrub < 0 ? (d > 0 ? -1 : n) : (int)Math.Floor(mapScrub / w);
                    int nx = Math.Max(0, Math.Min(n - 1, cur + d)); mapScrub = nx * w; ClickStamp(id, CoachsRead.Clock(mapScrub));
                };
                var pv = U.SubTab("◀ Prev slice", false, () => go(-1), 10.5); pv.Tag = "coach:map2d:pace:prev"; pv.Margin = new Thickness(0, 0, 6, 0); stp.Children.Add(pv);
                var nx2 = U.SubTab("Next slice ▶", false, () => go(1), 10.5); nx2.Tag = "coach:map2d:pace:next"; stp.Children.Add(nx2);
                s.Children.Add(stp);
            }
            return s;
        }
        // no positions: your markers still go on the map, along a time lane at the bottom (x = when), fights as spans
        internal int TimeLane204(Canvas cv, double W, double H, List<TimelineEvent> evs, List<FightSeg> fights, double dur, string id, List<Tuple<FrameworkElement, double>> dots)
        {
            if (evs.Count == 0 || dur <= 0) return 0;
            double y = H - 46, x0 = 40, x1 = W - 40;
            Func<double, double> X = t => x0 + (x1 - x0) * Math.Max(0, Math.Min(1, t / dur));
            cv.Children.Add(new Rectangle { Width = x1 - x0 + 40, Height = 60, Fill = P.B("#000000", 0.35), RadiusX = 8, RadiusY = 8, Tag = "coach:map2d:lane204" });
            Canvas.SetLeft(cv.Children[cv.Children.Count - 1], x0 - 20); Canvas.SetTop(cv.Children[cv.Children.Count - 1], y - 30);
            cv.Children.Add(new Line { X1 = x0, X2 = x1, Y1 = y, Y2 = y, Stroke = P.B("#FFFFFF", 0.3), StrokeThickness = 2 });
            foreach (var f in fights)
            {
                double a = X(f.Start), b = Math.Max(a + 24, X(f.End));
                var span = new Border { Width = b - a + 24, Height = 34, CornerRadius = new CornerRadius(17), BorderBrush = P.B("#E9BE62", 0.6), BorderThickness = new Thickness(2), Background = P.B("#E9BE62", 0.06), Tag = "coach:map2d:fightring", ToolTip = "Fight " + f.N + " · " + CoachsRead.Clock(f.Start) + " to " + CoachsRead.Clock(f.End) };
                Canvas.SetLeft(span, a - 12); Canvas.SetTop(span, y - 17); cv.Children.Add(span);
                double fs = f.Start; U.Click(span, () => { mapScrub = fs; ClickStamp(id, CoachsRead.Clock(fs)); });
                dots.Add(Tuple.Create((FrameworkElement)span, f.Start));
            }
            int placed = 0;
            foreach (var e in evs)
            {
                string k = EvKind(e), stamp = CoachsRead.Clock(e.At); double at = e.At;
                var ring = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = KindBrush(k), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), Cursor = System.Windows.Input.Cursors.Hand, Tag = "coach:map2d:timering:" + k,
                    ToolTip = stamp + "  " + MarkKindLabel(k) + (e.Data != "" && !e.Data.StartsWith("used") && !e.Data.StartsWith("ready") ? ": " + e.Data : "") + "\nNo position captured: placed by time. Click: " + (VideoOf(id) != "" ? "play from " : "copy ") + stamp,
                    Child = new TextBlock { Text = MarkIcon(k), FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                Canvas.SetLeft(ring, X(e.At) - 12); Canvas.SetTop(ring, y - 12); cv.Children.Add(ring);
                U.Click(ring, () => { mapScrub = at; ClickStamp(id, stamp); });
                dots.Add(Tuple.Create((FrameworkElement)ring, at)); placed++;
            }
            var lab = new TextBlock { Text = "0:00", FontSize = 13, Foreground = P.Dim2 }; Canvas.SetLeft(lab, x0 - 10); Canvas.SetTop(lab, y + 14); cv.Children.Add(lab);
            var lab2 = new TextBlock { Text = CoachsRead.Clock(dur), FontSize = 13, Foreground = P.Dim2 }; Canvas.SetLeft(lab2, x1 - 24); Canvas.SetTop(lab2, y + 14); cv.Children.Add(lab2);
            return placed;
        }

        // ------------------------------------------------------------ 3. RANKED PLAN: your rank first, the estimate as calibration
        internal static string RankFromScore204(double score) { return double.IsNaN(score) || score < 3000 ? "" : RankName(Math.Min(TopLevel - 1, (int)Math.Floor((score - 3000) / 100) + 1)); }
        internal static double SureWeight204(string sure) { return sure == "high" ? 0.75 : sure == "medium" ? 0.5 : sure == "low" ? 0.25 : 0.1; }
        internal static string CalibrationText204(object m)
        {
            if (m == null) return "";
            string sure = J.S(m, "sure"); double est = J.N(m, "est"), sc = J.N(m, "score");
            string dir = double.IsNaN(est) || double.IsNaN(sc) ? "" : est > sc + 25 ? "a little above your rank" : est < sc - 25 ? "a little below your rank" : "at your rank";
            return "Local estimate: " + J.S(m, "estRank") + " (" + J.S(m, "loRank") + " to " + J.S(m, "hiRank") + ", " + (sure == "" ? "rough" : sure) + " estimate)"
                + (dir != "" ? ": your games pace " + dir + "." : ".") + " It never replaces your rank.";
        }
        FrameworkElement RankHeadline204(object mi)
        {
            var p = J.G(D, "player"); var cp = J.G(p, "comp"); double sc = J.N(cp, "score");
            var m = J.G(mi, "mmr"); if (double.IsNaN(sc)) sc = J.N(m, "score");
            string name = RankFromScore204(sc); bool prot206 = RankProtected206(sc, J.S(cp, "name")); if (prot206) name = J.S(cp, "name"); if (name == "") name = J.S(m, "rank");
            if (name == "") return null;
            var s = new StackPanel { Tag = "plan:rank204" };
            var r = U.Wrap();
            var v = U.T(name + (double.IsNaN(sc) ? "" : " · " + Math.Floor(sc).ToString("0", CultureInfo.InvariantCulture)), 16, P.Text, FontWeights.SemiBold); v.Tag = "plan:rank204:value"; v.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(v);
            s.Children.Add(r); string prof = J.S(cp, "name");
            if (prot206) { var pr = U.T("   demotion protection keeps you there", 12.5, P.Dim); pr.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(pr); }
            s.ToolTip = "From your rank points (" + (double.IsNaN(J.N(cp, "score")) ? "your saved ranked games" : "your last profile reading") + ", 100 points a division)" + (prof != "" && prof != name ? "; the profile's division label (" + prof + ") is older" : "") + ".";
            return s;
        }

        // PROFICIENCY counters: which saved games feed them (build.py merges collector games into your history for each build)
        internal string ProfCountSources204()
        {
            int inbox = 0, ocr = 0;
            try { foreach (var e in InboxMatchesRead().Values) { if (J.S(e, "kind") == "ocr") ocr++; else inbox++; } } catch { }
            return inbox + ocr == 0 ? "" : " (incl. " + (inbox > 0 ? inbox + " from the collector" : "") + (inbox > 0 && ocr > 0 ? ", " : "") + (ocr > 0 ? ocr + " screen-read (OCR)" : "") + ")";
        }

        // ------------------------------------------------------------ 3. TIER & META against your own pool
        internal static readonly string[] TierOrder204 = { "BIS", "S", "A", "B", "C", "D", "F", "WIS" };
        internal static int TierRank204(string t) { int i = Array.IndexOf(TierOrder204, (t ?? "").ToUpperInvariant()); return i < 0 ? 9 : i; }
        internal class PoolRow204 { public string Id, Name, Role; public int G, Ranked, Qp, Grind; public bool Pool; }
        internal List<PoolRow204> PoolRows204()
        {
            var o = new Dictionary<string, PoolRow204>();
            var seasons = J.A(J.G(D, "pool"), "seasons"); var se = seasons.FirstOrDefault();
            Action<object, string> take = (x, mode) =>
            {
                string id = J.S(x, "id"); if (id == "") return;
                PoolRow204 r; if (!o.TryGetValue(id, out r)) { r = new PoolRow204 { Id = id, Name = J.S(x, "n"), Role = J.S(x, "role") }; o[id] = r; }
                int g = (int)NZ(J.N(x, "g")); r.G += g; if (mode == "ranked") r.Ranked += g; else if (mode == "qp") r.Qp += g; else r.Grind += g;
                if (J.S(x, "pool") == "True") r.Pool = true;
            };
            foreach (var x in J.A(se, "ranked")) take(x, "ranked");
            foreach (var x in J.A(se, "qp")) take(x, "qp");
            var gh = J.G(J.G(J.G(D, "player"), "grind18"), "heroes") as Dictionary<string, object>;
            if (gh != null) foreach (var kv in gh) { var h = Get(kv.Key); if (h == null) continue; take(new Dictionary<string, object> { { "id", kv.Key }, { "n", h.Name }, { "role", h.Role }, { "g", J.N(kv.Value, "g") } }, "18v18"); }
            // 3.0.3: heroes you pinned, or that another season put in your pool, are in your pool here too
            foreach (var id in pool) { PoolRow204 r; var h = Get(id); if (o.TryGetValue(id, out r)) r.Pool = true; else if (h != null) o[id] = new PoolRow204 { Id = id, Name = h.Name, Role = h.Role, Pool = true }; }
            return o.Values.ToList();
        }
        internal List<string[]> MetaCross204()   // {kind, text}
        {
            var o = new List<string[]>();
            var rows = PoolRows204(); if (rows.Count == 0) return o;
            var mine = rows.Where(r => r.Pool).ToList(); if (mine.Count == 0) mine = rows.OrderByDescending(r => r.G).Take(4).ToList();
            // comfort swaps: a pool hero below A with a same sub-role hero in S / BIS
            foreach (var r in mine.OrderByDescending(x => x.G))
            {
                var h = Get(r.Id); if (h == null || r.G == 0 || TierRank204(h.Tier) <= 2) continue;
                var alt = heroes.Where(x => x.Id != h.Id && x.Role == h.Role && x.Sub != "" && x.Sub == h.Sub && TierRank204(x.Tier) <= 1).OrderBy(x => TierRank204(x.Tier)).ToList();
                if (alt.Count == 0) alt = heroes.Where(x => x.Id != h.Id && x.Role == h.Role && TierRank204(x.Tier) <= 1).OrderBy(x => TierRank204(x.Tier)).Take(2).ToList();
                if (alt.Count == 0) continue;
                var played = alt.FirstOrDefault(x => rows.Any(y => y.Id == x.Id && y.G > 0)); var pick = played ?? alt[0];
                var pr = rows.FirstOrDefault(y => y.Id == pick.Id);
                o.Add(new[] { "swap", h.Name + " (" + h.Tier + ", your " + r.G + " games) → " + pick.Name + " (" + pick.Tier + (pick.Sub == h.Sub && h.Sub != "" ? ", same " + h.Sub.ToLowerInvariant() : ", same role") + ")" + (pr != null ? ": you've played it " + pr.G + (pr.G == 1 ? " game" : " games") + ", a comfortable swap" : ": try it in Quick Play first") + "." });
                if (o.Count(x => x[0] == "swap") >= 3) break;
            }
            // low samples: the tier list's own (under 300 games for a hero) and yours (ranked)
            foreach (var r in mine)
            {
                var h = Get(r.Id); if (h == null) continue; double mg = J.N(J.G(h.Raw, "meta"), "g");
                if (!HotOn303 && !double.IsNaN(mg) && mg < 300) o.Add(new[] { "sample", h.Name + ": the tier list rates it from only " + mg + " games; treat " + h.Tier + " as a guess." });
                if (r.Ranked > 0 && r.Ranked < 5) o.Add(new[] { "sample", h.Name + ": " + r.Ranked + " ranked " + (r.Ranked == 1 ? "game" : "games") + " this season; your ranked win rate on it means little before 5." });
            }
            // role gaps: no pool hero at A or better in a role
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var inRole = mine.Select(r => Get(r.Id)).Where(h => h != null && h.Is(role)).ToList();
                if (inRole.Count == 0) { var top = heroes.Where(h => h.Role == role).OrderBy(h => TierRank204(h.Tier)).FirstOrDefault(); o.Add(new[] { "gap", "No " + role + " in your pool" + (top != null ? ": " + top.Name + " (" + top.Tier + ") covers it if your team needs one" : "") + "." }); }
                else if (inRole.All(h => TierRank204(h.Tier) > 2)) o.Add(new[] { "gap", "Your " + role.ToLowerInvariant() + "s (" + string.Join(", ", inRole.Select(h => h.Name + " " + h.Tier)) + ") are all under A this season." });
            }
            // team-up gaps: an S / BIS team-up where you play one hero and haven't played the partner
            var tu = J.G(J.G(D, "teamUps"), "rows") as Dictionary<string, object>;
            if (tu != null)
                foreach (var kv in tu.Values.Where(x => TierRank204(J.S(x, "tier")) <= 1).OrderByDescending(x => J.N(x, "wr")))
                {
                    var hs = J.A(kv, "heroes").Select(x => Convert.ToString(x)).ToList(); if (hs.Count < 2) continue;
                    var have = hs.Where(id => mine.Any(r => r.Id == id)).ToList(); var miss = hs.Where(id => !rows.Any(r => r.Id == id && r.G > 0)).ToList();
                    if (have.Count == 0 || miss.Count == 0) continue;
                    var hh = Get(have[0]); var mm = Get(miss[0]); if (hh == null || mm == null) continue;
                    o.Add(new[] { "teamup", J.S(kv, "n") + " (" + J.S(kv, "tier") + ", " + J.N(kv, "wr").ToString("0.#", CultureInfo.InvariantCulture) + "% win): you play " + hh.Name + "; ask for " + mm.Name + " or learn it." });
                    if (o.Count(x => x[0] == "teamup") >= 2) break;
                }
            return o;
        }
        FrameworkElement MetaCrossCard204()
        {
            var items = MetaCross204(); if (items.Count == 0) return null;
            var s = new StackPanel { Tag = "meta:cross204" };
            s.Children.Add(U.T("YOUR POOL AGAINST THIS TIER LIST", 11, P.Dim2, FontWeights.Bold));
            var se = J.A(J.G(D, "pool"), "seasons").FirstOrDefault();
            var sub = U.T("Your " + (J.S(se, "name") != "" ? J.S(se, "name") + " " : "") + "ranked + Quick Play games (" + NZ(J.N(se, "rankedGames")) + " ranked, " + NZ(J.N(se, "qpGames")) + " QP) and your 18v18 log, checked against the tier list on this page.", 11, P.Dim2);
            sub.TextWrapping = TextWrapping.Wrap; sub.Margin = new Thickness(0, 0, 0, 4); s.Children.Add(sub);
            var lab = new Dictionary<string, string> { { "swap", "COMFORT SWAP" }, { "sample", "LOW SAMPLE" }, { "gap", "ROLE GAP" }, { "teamup", "TEAM-UP GAP" } };
            foreach (var x in items.Take(10))
            {
                var row = U.Cols(-112, 1); row.Margin = new Thickness(0, 2, 0, 0); row.Tag = "meta:cross204:" + x[0];
                var b = U.T(lab[x[0]], 10, x[0] == "swap" ? (Brush)P.Green : x[0] == "sample" ? P.Yellow : P.Orange, FontWeights.Bold); b.Margin = new Thickness(0, 2, 0, 0); row.Children.Add(U.At(b, 0));
                var t = U.T(x[1], 12, P.Text); t.TextWrapping = TextWrapping.Wrap; row.Children.Add(U.At(t, 1));
                s.Children.Add(row);
            }
            var c = U.Card(s); c.Margin = new Thickness(0, 10, 0, 0); return c;
        }

        // ------------------------------------------------------------ self-tests
        void Pass204SelfTests(Action<string, Action> step)
        {
            step("2.0.4 Coach & map: a loss with no finding still gets a concrete headline, 2-3 directives and a VOD checklist", () =>
            {
                var rec = new LocalTimelineRecord { Result = "loss", DurationSec = 600, Role = "Duelist", HeroName = "Spider-Man" };
                rec.Me["kills"] = 10.0; rec.Me["deaths"] = 7.0; rec.Me["assists"] = 2.0; rec.Me["damageDealt"] = 9000.0; rec.Me["finalHits"] = 3.0;
                rec.Ctx["usualD10"] = 6.0; rec.Ctx["usualK10"] = 12.0; rec.Ctx["usualA10"] = 2.0; rec.Ctx["lobbyDmg10"] = 14000.0; rec.Ctx["lobbyFh10"] = 6.0;
                rec.HeroTips.Add("Swing in, hit, swing out."); rec.HeroDont = "Diving with no web swing left.";
                if (CoachsRead.Findings(rec).Count != 0) throw new Exception("test record has findings");
                var rd = CoachRead204.Build(rec);
                if (rd.Headline.Contains("Nothing stood out") || !rd.Headline.StartsWith("Main leak: Final hits") || !rd.Bad) throw new Exception("headline: " + rd.Headline);
                if (rd.Directives.Count < 2 || rd.Directives.Count > 3 || !rd.Directives[0].StartsWith("Finish kills") || !rd.Directives.Any(d => d.StartsWith("On Spider-Man: Swing in"))) throw new Exception("directives: " + string.Join(" | ", rd.Directives));
                if (rd.Checklist.Count < 3 || rd.ChecklistFromMarkers || rd.Checklist[0].Item1 != 0) throw new Exception("checklist");
                if (CoachsRead.Lines(rec).Any(l => l.Contains("Nothing stood out"))) throw new Exception("Lines still says Nothing stood out");
                rec.Events.Add(new TimelineEvent { At = 40, Type = "death", Data = "dove alone" }); rec.Events.Add(new TimelineEvent { At = 200, Type = "ult", Data = "used" });
                rd = CoachRead204.Build(rec);
                if (!rd.ChecklistFromMarkers || rd.Checklist.Count != 2 || !rd.Checklist[0].Item2.StartsWith("First death (dove alone)")) throw new Exception("marker checklist");
                // SVP in a loss
                var r2 = new LocalTimelineRecord { Result = "loss", DurationSec = 600, Role = "Vanguard", Award = "SVP" };
                r2.Me["kills"] = 20.0; r2.Me["deaths"] = 4.0; r2.Me["assists"] = 6.0; r2.Ctx["usualD10"] = 6.0; r2.Ctx["usualK10"] = 15.0; r2.Ctx["usualA10"] = 5.0;
                var rd2 = CoachRead204.Build(r2); if (!rd2.Headline.StartsWith("SVP in a loss") || !rd2.Good) throw new Exception("svp: " + rd2.Headline);
                // collector openings make the leak when the line is level
                var r3 = new LocalTimelineRecord { Result = "loss", DurationSec = 600, Role = "Duelist" }; r3.Me["kills"] = 12.0; r3.Me["deaths"] = 6.0; r3.Me["assists"] = 2.0;
                r3.Ctx["usualD10"] = 6.0; r3.Ctx["usualK10"] = 12.0; r3.Ctx["usualA10"] = 2.0;
                r3.Inbox = new Dictionary<string, object> { { "k", 12.0 }, { "ev", new Dictionary<string, object> { { "ok", 1.0 }, { "od", 4.0 } } }, { "ln", new Dictionary<string, object> { { "dmg", 15000.0 } } } };
                if (CoachRead204.Build(r3).Headline.Contains("died first")) throw new Exception("your own first death in a fight was called the fight's first");
                r3.Inbox = M206("k", 12.0, "ln", M206("dmg", 15000.0), "lob", L206(M206("s", 1, "me", 1), M206("s", 0)), "kl", L206(L206(10, -1, 1, 0), L206(60, -1, 1, 0), L206(120, -1, 1, 0), L206(200, -1, 1, 0), L206(300, 1, 0, 1), L206(305, -1, 1, 0)), "ft", L206(M206("s", 10, "e", 12, "w", 0), M206("s", 60, "e", 62, "w", 0), M206("s", 120, "e", 122, "w", 0), M206("s", 200, "e", 202, "w", 0), M206("s", 300, "e", 310, "w", 1)));
                FillFromInbox204(r3);
                if (r3.MeNum("damageDealt") != 15000 || r3.MeNum("kills") != 12 || !r3.Sources.Contains("your collector file")) throw new Exception("inbox fill");
                var rd3 = CoachRead204.Build(r3); if (!rd3.Headline.Contains("died first in 4")) throw new Exception("openings: " + rd3.Headline);
                if (CoachRead204.Build(new LocalTimelineRecord()).Headline != "Not enough saved data yet") throw new Exception("no data");
            });
            step("2.0.4 2D MAP REPLAY pace bands, MATCH ANALYSIS from a collector line, rank headline, pool vs meta", () =>
            {
                if (PaceBuckets204(600) != 13 || PaceBuckets204(60) != 6 || PaceBuckets204(3000) != 20) throw new Exception("buckets");
                var rec = new LocalTimelineRecord { DurationSec = 600 }; rec.Events.Add(new TimelineEvent { At = 50, Type = "death" }); rec.Events.Add(new TimelineEvent { At = 300, Type = "ult", Data = "used" });
                var pb = PaceBands204("x", rec, 600) as Panel; int bands = 0; Func<DependencyObject, int> cnt = null;
                cnt = d => (d is FrameworkElement && Equals(((FrameworkElement)d).Tag, "coach:map2d:band") ? 1 : 0) + LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Sum(c => cnt(c));
                bands = cnt(pb); if (bands != 13) throw new Exception("bands " + bands);
                var cv = new Canvas(); var dots = new List<Tuple<FrameworkElement, double>>();
                if (TimeLane204(cv, 1000, 600, rec.Events, MarkerSequence(rec), 600, "x", dots) != 2 || dots.Count < 2) throw new Exception("time lane");
                string prov; double du;
                var me = SynthMe204(null, new Dictionary<string, object> { { "k", 9.0 }, { "d", 3.0 }, { "a", 4.0 }, { "dur", 540.0 }, { "kind", "ocr" }, { "ln", new Dictionary<string, object> { { "dmg", 8000.0 }, { "acc", 41.0 } } } }, out prov, out du);
                if (me == null || J.N(me, "dmg") != 8000 || J.N(me, "k") != 9 || Math.Abs(J.N(me, "acc") - 0.41) > 1e-9 || du != 540 || !prov.StartsWith("From your collector file (ocr)")) throw new Exception("synth me");
                if (SynthMe204(null, new Dictionary<string, object> { { "k", 1.0 } }, out prov, out du) != null) throw new Exception("K/D/A-only entry is not a stat line");
                if (RankFromScore204(3876) != "Gold I" || RankFromScore204(3900) != "Platinum III" || RankFromScore204(double.NaN) != "") throw new Exception("rank from score: " + RankFromScore204(3876));
                var ct = CalibrationText204(new Dictionary<string, object> { { "sure", "low" }, { "est", 3950.0 }, { "score", 3876.0 }, { "estRank", "Platinum III" }, { "loRank", "Gold I" }, { "hiRank", "Platinum II" } });
                if (!ct.StartsWith("Local estimate: Platinum III") || !ct.Contains("low estimate") || !ct.Contains("above your rank")) throw new Exception("calibration: " + ct);
                if (TierRank204("BIS") != 0 || TierRank204("s") != 1 || TierRank204("?") != 9) throw new Exception("tier order");
                if (D != null && J.G(D, "pool") != null) { var mc = MetaCross204(); if (mc.Any(x => x.Length != 2 || string.IsNullOrEmpty(x[1]))) throw new Exception("meta cross rows"); }
            });
        }
    }
}
