// Timestream - 1.6.5 coaching pieces (user's 1.6.5 plan, items 6 and 7).
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   RANKED PLAN   local 7-area grader (build.py local_grades): seven areas, graded from YOUR saved
//                 games against your role in your own lobbies blended with your own rolling baseline; an outside rating
//                 alongside as a cross-check. 1-game habit / drill tracker (data\drills.json).
//   MY POOL / COUNTERS / MAPS   your personal ledger (build.py ledger): per hero, per enemy hero faced (from your own saved
//                 end-of-match screens only), per map and hero-on-map. Rows under the minimum games show numbers, no verdict.
//   TIER & META   what changed since the last good copy (build.py meta_diff): tier moves, win-rate moves, maps in and out.
//   COUNTERS MY TEAM   team-ups one hero away, utility the team lacks, ban suggestions.
//   MATCH saved replays   timestamped notes on each saved replay (data\replays.json "marks").
//   Settings > MORE   back up / restore your own files (data\ and notes\) as a zip on this PC. Nothing is uploaded, and
//                 release.py's publish rules are untouched (data\backups is on its list of files that must never ship).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ---------------------------------------------------------------- 7-area grader
        internal static string GradeLine(object a)
        {
            string l = J.S(a, "l"); double sc = J.N(a, "score"), n = J.N(a, "n");
            if (double.IsNaN(sc) && J.S(a, "k") != "ults") return l + ": not graded yet (" + (double.IsNaN(n) ? 0 : n) + " of " + 5 + " games with a full stat line)";
            if (J.S(a, "k") == "ults" && J.S(a, "src") == "local") return UltGrade303(a);
            return l + ": " + J.S(a, "grade") + " (" + sc + "/100, last 10 of " + n + " games)";
        }
        UIElement GradesCard()
        {
            var g = J.G(J.G(D, "player"), "grades"); if (g == null) return null;
            var s = new StackPanel(); s.Tag = "plan:grades";
            s.Children.Add(U.Section("Your 7 areas"));
            var basis = U.T("From your own saved games: each game's per-10-minute line against your role in your own lobbies (60%) and your own usual on that role (40%). Deaths and damage taken count against you. Grade = your last 10 games. Ultimates is simpler: the share of your ults that got a kill within 8 s (50 = half of them), not a comparison with other players.", 12, P.Dim);
            basis.TextWrapping = TextWrapping.Wrap; basis.Margin = new Thickness(0, 0, 0, 8); s.Children.Add(basis);
            int minG = (int)J.N(g, "min"); double games = J.N(g, "games");
            if (!double.IsNaN(games) && games < minG)
            {
                var few = U.T("Needs " + minG + " games with a full stat line (you have " + games + "). The collector adds them as you play; a replay file or a read of the end screen counts too.", 13, P.Yellow);
                few.TextWrapping = TextWrapping.Wrap; few.Tag = "plan:grades:few"; s.Children.Add(few);
            }
            foreach (var a in J.A(g, "areas"))
            {
                var row = U.Cols(-46, 1, -150); row.Margin = new Thickness(0, 3, 0, 3);
                double sc = J.N(a, "score"); string gr = J.S(a, "grade");
                Brush col = double.IsNaN(sc) ? P.Dim2 : sc >= 60 ? (Brush)P.Green : sc >= 45 ? P.Yellow : P.Red;
                var badge = U.Slant(U.H(double.IsNaN(sc) ? "–" : gr, 15, P.Black), double.IsNaN(sc) ? (Brush)P.Panel2 : col, new Thickness(8, 1, 8, 1), -12);
                badge.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(U.At(badge, 0));
                var nm = U.Col(U.T(J.S(a, "l"), 13.5, P.Text, FontWeights.SemiBold), U.Bar(double.IsNaN(sc) ? 0 : sc / 100, col, 5));
                if (J.S(a, "k") == "ults" && J.S(a, "src") == "local" && J.N(a, "u") > 0) { var ut = U.T(J.N(a, "hit") + " of " + J.N(a, "u") + " ults got a kill within 8 s", 11.5, P.Dim); ut.TextWrapping = TextWrapping.Wrap; ut.Tag = "plan:grades:ults"; nm.Children.Add(ut); }
                nm.Margin = new Thickness(6, 0, 10, 0); nm.ToolTip = GradeLine(a); row.Children.Add(U.At(nm, 1));
                double gn = J.N(a, "n");
                string rt = double.IsNaN(sc) ? "not graded yet" : (double.IsNaN(gn) ? "" : SampleLabel(gn));   // 2.0.1: the same sample label as STRENGTHS / BRIEFING
                var rtb = U.T(rt, 11.5, double.IsNaN(sc) ? P.Dim2 : P.Dim, FontWeights.SemiBold); rtb.VerticalAlignment = VerticalAlignment.Center; rtb.TextWrapping = TextWrapping.Wrap; rtb.Tag = "plan:grades:n";
                rtb.ToolTip = GradeLine(a);
                row.Children.Add(U.At(rtb, 2));
                s.Children.Add(row);
            }
            s.Children.Add(SrcLine("Timestream's own grade from your saved scoreboards (your role in your own lobbies and your own usual)"));
            return U.Card(s);
        }

        // ---------------------------------------------------------------- personal ledger
        internal static string LedgerVerdict(object r, int min)
        {
            double g = J.N(r, "g"); string v = J.S(r, "v");
            if (double.IsNaN(g) || g < min) return "needs " + min + " games";
            return v == "strong" ? "STRONG" : v == "weak" ? "WEAK" : "EVEN";
        }
        // 1.6.9: hide ledger rows under the verdict gate (config "ledger_hide_few"; the self-test never writes config.json)
        bool ledgerHideTest; bool ledgerHideSet;
        bool LedgerHideFew
        {
            get { return SelfTest && ledgerHideSet ? ledgerHideTest : J.G(cfg, "ledger_hide_few") as bool? == true; }
            set { if (SelfTest) { ledgerHideTest = value; ledgerHideSet = true; return; } cfg["ledger_hide_few"] = value; try { WriteCfg(); } catch { } }
        }
        UIElement LedgerCard(string kind)   // heroes | maps | enemies
        {
            var L = J.G(J.G(D, "player"), "ledger"); if (L == null) return null;
            int min = (int)J.N(L, "min"); if (min <= 0) min = 3; if (kind == "enemies") min = EnemyMin303(L);
            var rows = J.A(L, kind);
            var s = new StackPanel(); s.Tag = "ledger:" + kind;
            string title = kind == "heroes" ? "Your results by hero" : kind == "maps" ? "Your results by map" : "Enemy heroes you faced";
            s.Children.Add(U.Section(title));
            string how = kind == "enemies"
                ? "How your games went when the other team had each hero, from " + EnemyFrom303(L) + ". Every mode except 18v18. A hero nobody could recognize is left out. Only heroes are counted, never names. A verdict shows from " + min + " games."
                : "Your Quick Play and ranked games saved on this PC: games, win rate and average Impact Score. A verdict shows from " + min + " games.";
            var ht = U.T(how, 12, P.Dim); ht.TextWrapping = TextWrapping.Wrap; ht.Margin = new Thickness(0, 0, 0, 8); s.Children.Add(ht);
            if (rows.Length == 0)
            {
                s.Children.Add(U.T(kind == "enemies" ? "Fills in once a game has a scoreboard with both teams. The collector saves one after each match, and a replay file has one too." : "No saved games yet.", 13, P.Dim));
                return U.Card(s);
            }
            var hm = J.A(L, "heroMaps");
            // 1.6.9: games / win rate / Impact in their own right-aligned columns under a header, the verdict as a badge, a hover
            // highlight, and a toggle that hides the rows still under the games needed for a verdict
            var few = rows.Where(r => LedgerVerdict(r, min).StartsWith("needs")).ToList();
            if (few.Count > 0)
            {
                var tg = U.SubTab(LedgerHideFew ? "✓ Hiding few-game rows" : "Hide few-game rows", LedgerHideFew, null, 11);
                tg.Tag = "ledger:hidefew"; tg.Cursor = System.Windows.Input.Cursors.Hand; tg.HorizontalAlignment = HorizontalAlignment.Left; tg.Margin = new Thickness(0, 0, 0, 8);
                tg.ToolTip = "Hide the rows with fewer than " + min + " games (they show \"needs " + min + " games\"). Click again to show them.";
                U.Click(tg, () => { LedgerHideFew = !LedgerHideFew; Show(page); });
                s.Children.Add(tg);
            }
            bool hasIe = kind != "enemies" || rows.Any(r => !double.IsNaN(J.N(r, "ie")));   // 3.0.3: no Impact column when no row has a number
            Func<Grid> newRow = () => U.Cols(-34, 1, -62, -62, hasIe ? -66 : -1, -128);
            var hg = newRow(); int hi = 2;
            foreach (var x in new[] { "GAMES", "WIN %", "IMPACT", "VERDICT" })
            {
                if (x == "IMPACT" && !hasIe) { hi++; continue; }
                var t = U.T(x, 10, P.Dim2, FontWeights.Bold); t.HorizontalAlignment = HorizontalAlignment.Right; hg.Children.Add(U.At(t, hi++)); }
            hg.Margin = new Thickness(0, 0, 0, 2); s.Children.Add(hg);
            int shown = 0;
            foreach (var r in rows)
            {
                if (shown >= (kind == "maps" ? 18 : 12)) break;
                string vd = LedgerVerdict(r, min); bool isFew = vd.StartsWith("needs");
                if (isFew && LedgerHideFew) continue;
                shown++;
                var row = newRow();
                Hero h = kind != "maps" ? Get(J.S(r, "h")) : null;
                if (h != null) row.Children.Add(U.At(U.Avatar(h, 26), 0));
                string name = kind == "maps" ? MapName(J.S(r, "m")) : h != null ? h.Name : J.S(r, "h");
                var nm = U.T(name, 13, P.Text, FontWeights.SemiBold); nm.Margin = new Thickness(kind == "maps" ? 0 : 6, 0, 8, 0); nm.VerticalAlignment = VerticalAlignment.Center; nm.TextTrimming = TextTrimming.CharacterEllipsis;
                if (kind == "maps")
                {   // best and worst hero on this map, gated
                    var on = hm.Where(x => J.S(x, "m") == J.S(r, "m") && J.N(x, "g") >= min).OrderByDescending(x => J.N(x, "wr")).ToList();
                    if (on.Count > 0) { var hb = Get(J.S(on[0], "h")); if (hb != null) nm.ToolTip = "Best here: " + hb.Name + " (" + J.S(on[0], "g") + (J.S(on[0], "g") == "1" ? " game, " : " games, ") + J.S(on[0], "wr") + "% won)"; }
                }
                row.Children.Add(U.At(nm, 1));
                double ie = J.N(r, "ie"), wr = J.N(r, "wr");
                Func<string, Brush, int, TextBlock> cell = (t, fg, c) => { var tb = U.T(t, 12.5, fg, FontWeights.SemiBold); tb.HorizontalAlignment = HorizontalAlignment.Right; tb.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(tb, c)); return tb; };
                cell(J.S(r, "g"), P.Text, 2);
                cell(double.IsNaN(wr) ? "—" : wr + "%", isFew ? P.Dim : wr >= 50 ? (Brush)P.Green : P.Red, 3);
                if (hasIe) cell(double.IsNaN(ie) ? "—" : ie.ToString(CultureInfo.InvariantCulture), isFew ? P.Dim : IeBrush(ie), 4);
                row.ToolTip = J.S(r, "g") + (J.S(r, "g") == "1" ? " game, " : " games, ") + J.S(r, "w") + " won" + (double.IsNaN(ie) ? "" : ", average Impact Score " + ie);
                FrameworkElement vb;
                if (isFew) { var t = U.T(vd, 11, P.Dim2, FontWeights.SemiBold); t.FontStyle = FontStyles.Italic; vb = t; }
                else vb = U.Chip(vd, vd == "EVEN" ? P.Text : P.Black, vd == "STRONG" ? (Brush)P.Green : vd == "WEAK" ? (Brush)P.Red : P.Panel2, vd == "EVEN" ? P.Line : null, 11);
                vb.HorizontalAlignment = HorizontalAlignment.Right; vb.VerticalAlignment = VerticalAlignment.Center; vb.Margin = new Thickness(0);
                row.Children.Add(U.At(vb, 5));
                var hr = HoverRow(row); hr.Tag = isFew ? "ledger:few" : "ledger:row";
                if (h != null && kind == "heroes") { string hid = h.Id; hr.ToolTip = row.ToolTip + ". Click for your " + h.Name + " stats."; U.Click(hr, () => { statsHero = hid; Show("stats"); }); }
                s.Children.Add(hr);
            }
            int hidden = LedgerHideFew ? few.Count : 0;
            if (hidden > 0) { var hn = U.T(hidden + (hidden == 1 ? " row" : " rows") + " with fewer than " + min + " games hidden.", 11.5, P.Dim2); hn.Margin = new Thickness(0, 6, 0, 0); hn.Tag = "ledger:hiddennote"; s.Children.Add(hn); }
            return U.Card(s);
        }

        // ---------------------------------------------------------------- patch / meta diff
        UIElement MetaDiffCard()
        {
            var d = J.G(D, "diff"); if (d == null) return null;
            var tiers = J.A(d, "tiers"); var rates = J.A(d, "rates"); var mi = J.A(d, "mapsIn"); var mo = J.A(d, "mapsOut");
            if (tiers.Length + rates.Length + mi.Length + mo.Length == 0) return null;
            var s = new StackPanel(); s.Tag = "meta:diff";
            s.Children.Add(U.Section("What changed"));
            var since = U.T("Since the copy from " + (J.S(d, "since") != "" ? At12(J.S(d, "since")) : "the last update") + " (spotted " + At12(J.S(d, "at")) + ")." + (HotOn303 ? " These are the usual numbers from rivalstracker.com, not NetEase's." : ""), 12, P.Dim); since.Margin = new Thickness(0, 0, 0, 6); s.Children.Add(since);
            var w = U.Wrap();
            foreach (var t in tiers.Take(12))
            {
                var h = Get(J.S(t, "h")); if (h == null) continue;
                bool up = J.S(t, "up") == "True";
                var c = U.Chip((up ? "▲ " : "▼ ") + h.Name + "  " + J.S(t, "from") + " → " + J.S(t, "to"), up ? (Brush)P.Green : P.Red, P.Panel2, null, 12);
                c.Margin = new Thickness(0, 0, 6, 4); string id = h.Id; c.Cursor = System.Windows.Input.Cursors.Hand; U.Click(c, () => SelectHero(id)); w.Children.Add(c);
            }
            foreach (var r in rates.Take(10))
            {
                var h = Get(J.S(r, "h")); if (h == null) continue;
                double w0 = J.N(r, "wr0"), w1 = J.N(r, "wr1"); bool up = w1 >= w0;
                var c = U.Chip(h.Name + "  " + w0.ToString("0.0", CultureInfo.InvariantCulture) + "% → " + w1.ToString("0.0", CultureInfo.InvariantCulture) + "% won", up ? (Brush)P.Green : P.Red, P.Panel2, null, 12);
                c.ToolTip = "Pick rate " + J.S(r, "pr0") + "% → " + J.S(r, "pr1") + "%"; c.Margin = new Thickness(0, 0, 6, 4); w.Children.Add(c);
            }
            s.Children.Add(w);
            if (mi.Length + mo.Length > 0)
                s.Children.Add(U.T((mi.Length > 0 ? "Into ranked: " + string.Join(", ", mi.Select(x => Convert.ToString(x))) : "") + (mi.Length > 0 && mo.Length > 0 ? "   ·   " : "") + (mo.Length > 0 ? "Out of ranked: " + string.Join(", ", mo.Select(x => Convert.ToString(x))) : ""), 13, P.Yellow));
            return U.Card(s);
        }

        // ---------------------------------------------------------------- 1-game habit / drill tracker
        string DrillsPath { get { return System.IO.Path.Combine(root, "data", "drills.json"); } }
        Dictionary<string, object> LoadDrills() { try { return System.IO.File.Exists(DrillsPath) ? (ReadJson(DrillsPath) ?? new Dictionary<string, object>()) : new Dictionary<string, object>(); } catch { return new Dictionary<string, object>(); } }
        void SaveDrills(Dictionary<string, object> d) { try { WriteJsonFile(DrillsPath, d, badFiles.Contains(DrillsPath), true); } catch (Exception ex) { HookError("drills.json save", ex); } }
        internal static string DrillStatsText(IEnumerable<object> log)
        {
            var l = (log ?? new object[0]).ToList(); if (l.Count == 0) return "No games checked yet.";
            int done = l.Count(x => J.S(x, "done") == "True"), run = 0;
            foreach (var x in l) { if (J.S(x, "done") == "True") run++; else break; }   // newest first
            return "Done in " + done + " of " + l.Count + (l.Count == 1 ? " game" : " games") + (run >= 2 ? " · " + run + " in a row" : "");
        }
        UIElement DrillCard()
        {
            var d = LoadDrills(); var act = J.G(d, "active");
            var s = new StackPanel(); s.Tag = "plan:drill";
            s.Children.Add(U.Section("One-game habit"));
            if (act == null)
            {
                string sugg = J.S(cfg, "focus_directive");
                var t = U.T("Pick one thing to do every game and tick it off after each one. " + (sugg != "" ? "Your pinned focus is a good start." : "Pin as focus on a tip above, or type your own."), 12.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
                var tb = new TextBox { Text = sugg, FontSize = 13, Width = 380, MaxLength = 120 };
                var row = U.Wrap(); row.Margin = new Thickness(0, 6, 0, 0);
                var f = U.Field(tb); f.Margin = new Thickness(0, 0, 8, 4); row.Children.Add(f);
                row.Children.Add(U.Button("START", () =>
                {
                    string txt = (tb.Text ?? "").Trim(); if (txt == "") return;
                    d["active"] = new Dictionary<string, object> { { "t", txt }, { "since", UnixNow() } }; d["log"] = new object[0]; SaveDrills(d); Show("plan");
                }));
                s.Children.Add(row);
                return U.Card(s);
            }
            var log = J.A(d, "log").ToList();
            s.Children.Add(U.T("🎯 " + J.S(act, "t"), 15, P.Text, FontWeights.SemiBold));
            var st = U.T(DrillStatsText(log), 12.5, P.Dim); st.Margin = new Thickness(0, 2, 0, 6); st.Tag = "plan:drill:stats"; s.Children.Add(st);
            // the newest saved game since the habit started that isn't checked yet
            var recap = J.G(J.G(D, "mine"), "recap"); string lastUid = J.S(J.G(recap, "ie"), "uid"); double lastT = J.N(recap, "t");
            bool pending = lastUid != "" && !double.IsNaN(lastT) && lastT >= J.N(act, "since") && !log.Any(x => J.S(x, "uid") == lastUid);
            var acts = U.Row(); acts.Margin = new Thickness(-5, 0, 0, 0);
            Action<bool> mark = done => { log.Insert(0, new Dictionary<string, object> { { "uid", lastUid }, { "t", lastT }, { "done", done } }); d["log"] = log.Take(200).ToArray(); SaveDrills(d); Show("plan"); };
            if (pending)
            {
                var q = U.T("Last game (" + WhenOf(lastT) + "): did you do it?", 13, P.Yellow, FontWeights.SemiBold); q.Margin = new Thickness(0, 0, 0, 4); s.Children.Add(q);
                acts.Children.Add(U.Button("✓ Yes", () => mark(true))); acts.Children.Add(U.Button("✗ Not yet", () => mark(false)));
            }
            else s.Children.Add(U.T("Play a game; it asks after the game shows up here.", 12, P.Dim2));
            acts.Children.Add(U.Button("New habit", () => { d.Remove("active"); SaveDrills(d); Show("plan"); }));
            s.Children.Add(acts);
            return U.Card(s);
        }

        // ---------------------------------------------------------------- draft / team helper (COUNTERS > MY TEAM)
        internal static readonly string[][] UtilityNeeds = {
            new[] { "hard crowd control", "stun", "sleep", "freeze", "root" }, new[] { "shields or barriers", "shield", "barrier" },
            new[] { "burst damage", "burst" }, new[] { "anti-heal", "anti-heal" }, new[] { "a cleanse", "cleanse" } };
        internal static List<string> UtilityGaps(IEnumerable<string[]> teamProvides)
        {
            var have = new HashSet<string>((teamProvides ?? new string[0][]).SelectMany(x => x ?? new string[0]), StringComparer.OrdinalIgnoreCase);
            return UtilityNeeds.Where(n => !n.Skip(1).Any(have.Contains)).Select(n => n[0]).ToList();
        }
        internal static List<Tuple<string, double, double>> BanPicks(object rankHeroes, ICollection<string> team, int n)
        {
            var d = rankHeroes as Dictionary<string, object>; var out_ = new List<Tuple<string, double, double>>();
            if (d == null) return out_;
            foreach (var kv in d)
            {
                double wr = J.N(kv.Value, "wr"), pr = J.N(kv.Value, "pr");
                if (double.IsNaN(wr) || double.IsNaN(pr) || pr < 3 || wr < 52 || team.Contains(kv.Key)) continue;
                out_.Add(Tuple.Create(kv.Key, wr, pr));
            }
            return out_.OrderByDescending(x => (x.Item2 - 50) * Math.Sqrt(x.Item3)).Take(n).ToList();
        }
        void AddDraftHelper(StackPanel s, List<Hero> team)
        {
            var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Tag = "counter:draft" };
            // team-ups one hero away
            var near = new List<string>();
            foreach (var a in team) foreach (var u in TeamUpsOf(a, heroes).Where(u => !team.Any(x => x.Id == u.Other.Id)).OrderByDescending(u => u.Rec).Take(2))
                if (!near.Any(x => x.StartsWith(u.Name + " "))) near.Add(u.Name + " (add " + u.Other.Name + ")");
            if (near.Count > 0) { box.Children.Add(U.H("TEAM-UPS ONE HERO AWAY", 12, P.Yellow)); var t = U.T(string.Join("  ·  ", near.Take(4)), 13, P.Text); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 8); box.Children.Add(t); }
            // utility gaps
            if (team.Count >= 3)
            {
                var gaps = UtilityGaps(team.Select(h => h.Provides.Keys.ToArray()));
                box.Children.Add(U.H("UTILITY", 12, P.Yellow));
                var t = U.T(gaps.Count == 0 ? "Your team has crowd control, shields, burst, anti-heal and a cleanse." : "Missing: " + string.Join(", ", gaps) + ".", 13, gaps.Count == 0 ? P.Green : P.Orange);
                t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 8); t.Tag = "counter:gaps"; box.Children.Add(t);
            }
            // bans
            string rk = MyRankSlug(); if (J.G(J.G(D, "rankMeta"), rk) == null) rk = "all";
            var bans = BanPicks(J.G(J.G(J.G(D, "rankMeta"), rk), "h"), new HashSet<string>(team.Select(h => h.Id)), 3);
            var L = J.G(J.G(D, "player"), "ledger"); int min = EnemyMin303(L);
            var bad = J.A(L, "enemies").Where(x => J.N(x, "g") >= min && J.S(x, "v") == "weak").Select(x => Get(J.S(x, "h"))).Where(x => x != null && !team.Contains(x)).Take(2).ToList();
            if (bans.Count + bad.Count > 0)
            {
                box.Children.Add(U.H("BAN IDEAS", 12, P.Yellow));
                var w = U.Wrap(); w.Tag = "counter:bans";
                foreach (var b in bans) { var h = Get(b.Item1); if (h == null) continue; var c = U.Chip(h.Name + "  " + b.Item2.ToString("0.0", CultureInfo.InvariantCulture) + "% won", P.Text, P.Panel2, null, 12); c.ToolTip = "Win rate " + b.Item2.ToString("0.0", CultureInfo.InvariantCulture) + "%, picked in " + b.Item3.ToString("0.0", CultureInfo.InvariantCulture) + "% of games at " + RankLabel(rk) + " (rivalstracker.com)."; c.Margin = new Thickness(0, 2, 6, 4); w.Children.Add(c); }
                foreach (var h in bad) { var c = U.Chip(h.Name + "  (you lose to it)", P.Red, P.Panel2, null, 12); c.ToolTip = "From your own saved scoreboards: you lost most of your games against this hero."; c.Margin = new Thickness(0, 2, 6, 4); w.Children.Add(c); }
                box.Children.Add(w);
            }
            if (box.Children.Count > 0) s.Children.Add(box);
        }

        // ---------------------------------------------------------------- replay vault: timestamped notes
        internal static string NormalizeStamp(string t)
        {
            t = (t ?? "").Trim();
            var h3 = System.Text.RegularExpressions.Regex.Match(t, @"^(\d{1,2}):(\d{1,2}):(\d{1,2})$");   // 1.6.8: H:MM:SS for long recordings
            if (h3.Success) { int hh = int.Parse(h3.Groups[1].Value), m3 = int.Parse(h3.Groups[2].Value), s3 = int.Parse(h3.Groups[3].Value); if (m3 < 60 && s3 < 60) return hh == 0 ? m3 + ":" + s3.ToString("00") : hh + ":" + m3.ToString("00") + ":" + s3.ToString("00"); return ""; }
            var m = System.Text.RegularExpressions.Regex.Match(t, @"^(\d{1,2})[:.](\d{1,2})$");
            if (m.Success) { int mm = int.Parse(m.Groups[1].Value), ss = int.Parse(m.Groups[2].Value); if (ss < 60) return mm + ":" + ss.ToString("00"); }
            int sec; if (int.TryParse(t, out sec) && sec >= 0 && sec < 3600) return sec / 60 + ":" + (sec % 60).ToString("00");
            return "";
        }
        static int StampSec(string t)
        {
            var p = (t ?? "").Split(':'); int a, b, c;
            if (p.Length == 3 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b) && int.TryParse(p[2], out c)) return a * 3600 + b * 60 + c;
            return p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b) ? a * 60 + b : 99999;
        }
        void VaultMarksInto(StackPanel into, string id, bool editing)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            var marks = J.A(v, "marks").Where(x => editing || !AutoMark206(x)).OrderBy(x => StampSec(J.S(x, "at"))).ToList();
            if (marks.Count == 0 && !editing) return;
            var box = new StackPanel { Margin = new Thickness(34, 0, 0, 6), Tag = "replays:marks" };
            for (int i = 0; i < marks.Count; i++)
            {
                var x = marks[i]; var row = U.Row(StampChip(id, J.S(x, "at")), DeathChip(J.S(x, "dc")), StampText("  " + J.S(x, "n"), id, 12, P.Text));   // 1.6.8: times are links (ReplayCompanion.cs)
                row.Margin = new Thickness(-3, 0, 0, 1);
                if (editing) { var del = U.T("   ✕", 11.5, P.Dim2); var xx = x; Link(del, "Remove", () => { var l = J.A(v, "marks").ToList(); l.Remove(xx); v["marks"] = l.ToArray(); SaveReplays(); RenderLive(); }); row.Children.Add(del); }
                box.Children.Add(row);
            }
            if (editing)
            {
                var vl = (FrameworkElement)VideoLine(id); box.Children.Add(vl);   // 1.6.8: your own recording of this game
                var at = new TextBox { Width = 72, FontSize = 13, ToolTip = "Time in the replay, like 3:40 or 1:02:03" };
                var nt = new TextBox { Width = 330, FontSize = 13, MaxLength = 160 };
                Action add = () =>
                {
                    string st = NormalizeStamp(at.Text), n = (nt.Text ?? "").Trim();
                    if (st == "" || n == "") { SetLiveNote("Type a time like 3:40 and a note.", P.Orange); return; }
                    var l = J.A(v, "marks").ToList(); l.Add(new Dictionary<string, object> { { "at", st }, { "n", n } }); v["marks"] = l.Take(50).ToArray(); SaveReplays(); RenderLive();
                };
                var row = U.Wrap(); row.Margin = new Thickness(0, 4, 0, 0);
                foreach (var el in new FrameworkElement[] { U.Field(at), U.Field(nt), U.Button("+ Add", add) }) { el.Margin = new Thickness(0, 0, 6, 4); row.Children.Add(el); }
                box.Children.Add(U.T("Timestamped notes (time in the replay + what happened)", 11.5, P.Dim2)); box.Children.Add(row);
            }
            into.Children.Add(box);
        }

        // ---------------------------------------------------------------- backup / restore (local only)
        internal static readonly string[] BackupFiles = { "config.json", "data/history.json", "data/match-stats.json", "data/read-feedback.json", "data/match-reviews.json", "data/screen-matches.json", "data/prof-readings.json", "data/manual-proficiency.json", "data/grind-18v18.json", "data/inbox-matches.json",
            "data/replays.json", "data/state.json", "data/state.b.json", "data/my-markers.json", "data/my-combos.json", "data/moments.json", "data/drills.json", "data/party.json", "data/my-matches.json", "data/hero-rates.json", "data/map-lineup.json" };
        internal static bool BackupAllowed(string entry)
        {
            string e = (entry ?? "").Replace('\\', '/');
            if (e.Contains("..") || e.StartsWith("/") || e.Contains(":")) return false;
            return BackupFiles.Contains(e, StringComparer.OrdinalIgnoreCase) || System.Text.RegularExpressions.Regex.IsMatch(e, @"\Adata/tracks/\d{1,24}\.json\z") || (e.StartsWith("notes/", StringComparison.OrdinalIgnoreCase) && !e.EndsWith("/"));
        }
        string MakeBackup(string zipPath)
        {
            if (System.IO.File.Exists(zipPath)) System.IO.File.Delete(zipPath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(zipPath));
            int n = 0;
            using (var z = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (var f in BackupFiles) { var p = System.IO.Path.Combine(root, f.Replace('/', '\\')); if (System.IO.File.Exists(p)) { System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, p, f); n++; } }
                var td = System.IO.Path.Combine(root, "data", "tracks"); if (System.IO.Directory.Exists(td)) foreach (var p in System.IO.Directory.GetFiles(td, "*.json")) { string e = "data/tracks/" + System.IO.Path.GetFileName(p); if (BackupAllowed(e)) { System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, p, e); n++; } }   // 3.0.3: replay viewer
                var nd = System.IO.Path.Combine(root, "notes");
                if (System.IO.Directory.Exists(nd))
                    foreach (var p in System.IO.Directory.GetFiles(nd, "*", System.IO.SearchOption.AllDirectories))
                    { System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, p, "notes/" + p.Substring(nd.Length + 1).Replace('\\', '/')); n++; }
            }
            return n + " files";
        }
        void ExportBackup()
        {
            if (SelfTest) return;   // the self-test clicks every Settings button: never open a file dialog then
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Zip (*.zip)|*.zip", FileName = "Timestream-backup-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip",
                InitialDirectory = System.IO.Path.Combine(root, "data", "backups") };
            System.IO.Directory.CreateDirectory(dlg.InitialDirectory);
            if (dlg.ShowDialog(this) != true) return;
            try { string n = MakeBackup(dlg.FileName); Notice("Backup saved", n + " saved to " + dlg.FileName + ". It stays on this PC unless you move it.", "OK", null); }
            catch (Exception ex) { HookError("backup", ex); Notice("Backup failed", ex.Message, "OK", null); }
        }
        void ImportBackup()
        {
            if (SelfTest) return;   // the self-test clicks every Settings button: never open a file dialog then
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Timestream backup (*.zip)|*.zip", InitialDirectory = System.IO.Path.Combine(root, "data", "backups") };
            if (!System.IO.Directory.Exists(dlg.InitialDirectory)) dlg.InitialDirectory = root;
            if (dlg.ShowDialog(this) != true) return;
            if (!Notice("Restore backup", "Replace your saved games, settings, markers, notes and replays with the ones in " + System.IO.Path.GetFileName(dlg.FileName) + "? A backup of what you have now is saved first (data\\backups), then " + AppName() + " restarts.", "Restore", "Cancel")) return;
            try
            {
                MakeBackup(System.IO.Path.Combine(root, "data", "backups", "before-restore-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".zip"));
                int n = 0;
                using (var z = System.IO.Compression.ZipFile.OpenRead(dlg.FileName))
                    foreach (var e in z.Entries)
                    {
                        if (!BackupAllowed(e.FullName)) continue;   // only Timestream's own personal files: nothing outside data\ and notes\
                        var dest = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, e.FullName.Replace('/', '\\')));
                        if (!dest.StartsWith(System.IO.Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) continue;
                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest));
                        System.IO.Compression.ZipFileExtensions.ExtractToFile(e, dest, true); n++;
                    }
                Notice("Restored", n + " files restored. " + AppName() + " restarts now.", "OK", null);
                System.Diagnostics.Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location, "--multi");
                Application.Current.Shutdown();
            }
            catch (Exception ex) { HookError("restore", ex); Notice("Restore failed", ex.Message, "OK", null); }
        }

        // ------------------------------------------------------------ 1.6.6 BEST SWAP by role (COUNTERS > COUNTER PICK)
        // Per role: your own heroes that counter this lineup first (your pool, or a hero your ledger rates STRONG), then the best
        // other answers. "Counters" = beats at least one enemy, or a counter rating above 0. Numbers only: counter rating (sum over
        // the enemies that have one), how many enemies it beats, and the hero's win rate at the rank picked on TIER & META.
        internal class SwapPick { public Hero H; public double Score, Rating; public int Beats; public bool Mine; }
        internal static List<SwapPick> RoleSwaps(IEnumerable<Hero> all, List<Hero> en, string role, ICollection<string> mine, int n)
        {
            var rs = new List<SwapPick>();
            if (en == null || en.Count == 0) return rs;
            foreach (var c in all.Where(c => c.Is(role) && !en.Any(e => e.Id == c.Id)))
            {
                int hits; double sc = Logic.Score(c, en, out hits);
                rs.Add(new SwapPick { H = c, Score = sc, Beats = hits, Rating = Logic.RatingSum(c, en), Mine = mine != null && mine.Contains(c.Id) });
            }
            Func<SwapPick, bool> counters = x => x.Beats > 0 || (!double.IsNaN(x.Rating) && x.Rating > 0);
            var yours = rs.Where(x => x.Mine && counters(x)).OrderByDescending(x => x.Score).Take(n).ToList();
            var others = rs.Where(x => !yours.Contains(x)).OrderByDescending(x => x.Score).Take(Math.Max(1, n - yours.Count)).ToList();
            return yours.Concat(others).Take(Math.Max(n, yours.Count + 1)).ToList();
        }
        internal static string SwapStatText(SwapPick x, int enemies, string rankLabel)
        {
            var parts = new List<string>();
            if (!double.IsNaN(x.Rating)) parts.Add("counter " + Logic.Signed1(x.Rating));
            parts.Add("beats " + x.Beats + "/" + enemies);
            if (!double.IsNaN(x.H.Wr)) parts.Add(x.H.Wr.ToString("0.#", CultureInfo.InvariantCulture) + "% win · " + rankLabel);
            return string.Join("  ·  ", parts);
        }
        // your heroes for the swap list: the pool, plus heroes your ledger calls STRONG
        HashSet<string> MySwapHeroes()
        {
            var m = new HashSet<string>(pool);
            foreach (var x in J.A(J.G(J.G(D, "player"), "ledger"), "heroes")) if (J.S(x, "v") == "strong" && J.S(x, "h") != "") m.Add(J.S(x, "h"));
            return m;
        }
        UIElement BestSwapByRole(List<Hero> en)
        {
            var mine = MySwapHeroes(); string rl = RankLabel(statRank);
            var box = new StackPanel();
            var hd = U.Row(U.T("BEST SWAP", 11.5, P.Dim, FontWeights.Bold), U.T("   by role · yours first, then the best other answers · tap a hero for its page", 11.5, P.Dim));
            box.Children.Add(hd);
            var g = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            int cols = narrow ? 1 : 3;
            for (int i = 0; i < cols; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            int k = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel { Margin = new Thickness(0, 0, 14, narrow ? 10 : 0), Tag = "counter:swap:" + role.ToLowerInvariant() };
                col.Children.Add(U.H(role.ToUpperInvariant(), 13.5, P.RoleB(role)));
                var picks = RoleSwaps(heroes, en, role, mine, 3);
                if (picks.Count == 0) col.Children.Add(U.T("no hero of this role rated yet", 12, P.Dim));
                foreach (var x in picks)
                {
                    var nm = U.Row(U.Avatar(x.H, 30), U.T("  " + x.H.Name, 14.5, x.Mine ? P.Yellow : P.Text, FontWeights.SemiBold));
                    if (x.Mine) { var b = U.Chip("YOURS", P.Black, P.Yellow, P.Yellow, 10); b.Margin = new Thickness(8, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; nm.Children.Add(b); }
                    var st = U.T(SwapStatText(x, en.Count, rl), 11.5, x.Beats > 0 ? P.Green : P.Dim); st.TextWrapping = TextWrapping.Wrap; st.Margin = new Thickness(38, 0, 0, 0);
                    var row = new StackPanel { Margin = new Thickness(0, 5, 0, 0), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
                    row.Children.Add(nm); row.Children.Add(st);
                    string id = x.H.Id; U.Click(row, () => SelectHero(id)); row.ToolTip = x.H.Name + (x.Mine ? " (yours)" : "") + "\n" + RatingTip(x.H, en);
                    col.Children.Add(row);
                }
                Grid.SetColumn(col, narrow ? 0 : k); Grid.SetRow(col, narrow ? k : 0);
                if (narrow) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                g.Children.Add(col); k++;
            }
            box.Children.Add(g);
            var c = U.Card(box, 14); ((FrameworkElement)c).Tag = "counter:bestswap"; return c;
        }
    }
}
