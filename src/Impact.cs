// Timestream - Impact Score (ImpactEngine, match-stats mode), 1.6.0.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// build.py scores every saved Quick Play / Competitive game 0-100 (50 = a typical player of your role in your games) from its
// per-10-minute stats and lists what moved the score most (drivers). Kills, deaths and assists come from every saved game;
// final hits, damage, damage taken and healing only from games whose public RivalsVision match page update.py has read
// (data\match-stats.json, your own line plus per-role lobby averages, never names). This file only shows the numbers:
//   STATS: the Impact Score card (average, wins vs losses, last 30 games, per hero, how well it agrees with RivalsVision)
//   STATS last game recap + MATCH tab "Last game" card: the game's score and its drivers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        static readonly Dictionary<string, string> ieLabel = new Dictionary<string, string> {
            { "k", "Kills" }, { "d", "Deaths" }, { "a", "Assists" }, { "fh", "Final hits" }, { "dmg", "Damage" }, { "tk", "Damage taken" },
            { "heal", "Healing" }, { "feed", "Damage without final hits" } };

        static Brush IeBrush(double s) { return double.IsNaN(s) ? (Brush)P.Dim : s >= 60 ? (Brush)P.Green : s < 40 ? (Brush)P.Red : P.Text; }
        static Brush IeBar(double s) { return s >= 50 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E"); }
        static string IeNum(string k, double v)
        {
            if (double.IsNaN(v)) return "—";
            if (k == "dmg" || k == "tk" || k == "heal") return v >= 1000 ? (v / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }
        // one driver in words: "Final hits 17.1 per 10 min (typical 8.8)"
        static string IeDriverText(object d)
        {
            string k = J.S(d, "k"), lab; if (!ieLabel.TryGetValue(k, out lab)) lab = k;
            double x = J.N(d, "x"), b = J.N(d, "b");
            if (k == "feed") return lab + ": " + IeNum(k, x) + " final hits per 10k damage (typical " + IeNum(k, b) + ")";
            return lab + " " + IeNum(k, x) + " per 10 min (typical " + IeNum(k, b) + ")";
        }

        // STATS: the Impact Score card
        UIElement ImpactScoreCard(object ie)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Impact Score"));
            double n = J.N(ie, "n"), avg = J.N(ie, "avg"), sN = J.N(ie, "statsN");
            var ck = J.G(ie, "check"); double rvR = J.N(ck, "rvR"), pfR = J.N(ck, "perfR");
            Func<double, string> sc = v => double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
            // 1.6.0 beta check (user): never NaN / blank / a bare 0; say plainly when there are too few games
            if (double.IsNaN(n) || n < 1)
            {
                var none = U.T("No scored games yet. The Impact Score needs your saved Quick Play or Competitive games: it fills in after the next refresh (UPDATE).", 13.5, P.Dim);
                none.TextWrapping = TextWrapping.Wrap; sp.Children.Add(none);
                var c0 = U.Card(sp); c0.Tag = "impact:card:none"; return c0;
            }
            if (double.IsNaN(sN)) sN = 0;
            bool fewIe = n < 10;
            var tiles = new UniformGrid { Columns = narrow ? 2 : 4 };
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("YOUR IMPACT", sc(avg), IeBrush(avg), (fewIe ? "of 100 · only " + n + (n == 1 ? " game" : " games") + " so far: it settles from 10" : "of 100 · your last " + n + " games, Quick Play + Competitive, any season"), double.IsNaN(avg) ? 0 : avg / 100, IeBar(double.IsNaN(avg) ? 50 : avg))));
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("IN WINS", sc(J.N(ie, "win")), IeBrush(J.N(ie, "win")), double.IsNaN(J.N(ie, "win")) ? "no wins in these games yet" : "", double.NaN, null)));
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("IN LOSSES", sc(J.N(ie, "loss")), IeBrush(J.N(ie, "loss")), double.IsNaN(J.N(ie, "loss")) ? "no losses in these games yet" : "", double.NaN, null)));
            string agree = !double.IsNaN(rvR) ? "agrees " + rvR.ToString("0.00", CultureInfo.InvariantCulture) + " with RivalsVision's replay impact (" + J.N(ck, "rvN") + " games)"
                : !double.IsNaN(pfR) ? "agrees " + pfR.ToString("0.00", CultureInfo.InvariantCulture) + " with RivalsVision's scoreboard score (" + J.N(ck, "perfN") + " games)" : "not enough games to compare yet";
            double best = !double.IsNaN(rvR) ? rvR : pfR;
            tiles.Children.Add(LinkTile("Open GUIDE: how Impact is worked out and checked", () => Show("guide"), Tile("CHECK", double.IsNaN(best) ? "—" : best.ToString("0.00", CultureInfo.InvariantCulture), double.IsNaN(best) ? (Brush)P.Dim : best >= 0.6 ? (Brush)P.Green : best >= 0.3 ? (Brush)P.Yellow : P.Red, agree, double.NaN, null)));
            sp.Children.Add(tiles);
            var seq = J.A(ie, "seq");
            if (seq.Length > 0)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2) };
                foreach (var o in seq)
                {
                    double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                    var cg = new Grid { Width = 12, Height = 60, Margin = new Thickness(1, 0, 1, 0), ToolTip = sc(v) + " / 100" };
                    cg.RowDefinitions.Add(new RowDefinition()); cg.RowDefinitions.Add(new RowDefinition());
                    var b = new Border { Background = IeBar(v), Height = Math.Max(2, 29 * Math.Min(1, Math.Abs(v - 50) / 50)), CornerRadius = new CornerRadius(2), VerticalAlignment = v >= 50 ? VerticalAlignment.Bottom : VerticalAlignment.Top };
                    Grid.SetRow(b, v >= 50 ? 0 : 1); cg.Children.Add(b); strip.Children.Add(cg);
                }
                sp.Children.Add(strip);
                var lbl = U.T("oldest → newest (middle line = 50)", 11, P.Dim2); lbl.Margin = new Thickness(0, 0, 0, 4); sp.Children.Add(lbl);   // 1.6.3: own line, flush left
            }
            var trendEl = IeTrendLine(J.G(ie, "trend")); if (trendEl != null) sp.Children.Add(trendEl);   // 1.6.2: last 10 vs the 20 before
            foreach (var re in J.A(ie, "roles").Take(3)) { var rl = IeRoleLine(re); if (rl != null) sp.Children.Add(rl); }   // 1.6.2: per role, per 10 min vs typical
            if (J.G(ie, "session") != null) sp.Children.Add(IeSessionBlock(J.G(ie, "session")));   // 1.6.0: game-to-game swings of your latest session
            var hw = U.Wrap(); hw.Margin = new Thickness(0, 2, 0, 4);
            foreach (var e in J.A(ie, "heroes")) { var h = Get(J.S(e, "id")); if (h == null) continue; hw.Children.Add(U.Chip(h.Name + " " + sc(J.N(e, "v")) + " (" + J.N(e, "g") + ")", IeBrush(J.N(e, "v")), P.Panel2, null, 11.5)); }
            sp.Children.Add(hw);
            sp.Children.Add(InfoLine("Timestream scores each Quick Play and Competitive game itself: your kills, deaths and assists per 10 minutes, and, for the " + sN + " of these games whose public match page it has read, final hits, damage, damage taken and healing too. "
                + "Each is compared with what players of the same role did in your own games' lobbies; dealing lots of damage with few final hits costs extra. 50 is typical, 75+ is a big game, under 25 a rough one. "
                + "The game has no official formula, so the score is checked against RivalsVision's own numbers (CHECK: 1.00 = always agrees, 0 = unrelated). Fights, setups and saves only show in replays, which Timestream doesn't read: it stays on public pages and your own synced stats.",
                "ⓘ how the Impact Score works", new Thickness(0)));
            var c = U.Card(sp); c.Tag = "impact:card"; return c;
        }

        // 1.6.2 local analytics (build.py ie_trend / role_form): from your own saved games only, no replay or other site needed.
        internal static string IeTrendText(object t)
        {
            if (t == null) return "";
            double now = J.N(t, "now"), before = J.N(t, "before"), d = J.N(t, "d");
            if (double.IsNaN(now) || double.IsNaN(before) || double.IsNaN(d)) return "";
            string dir = J.S(t, "dir");
            return "Trend: your last " + J.S(t, "n") + " games average " + now + ", " + (dir == "up" ? "up " + d : dir == "down" ? "down " + (-d) : "about the same as") + (dir == "flat" ? "" : " on") + " the " + J.S(t, "pn") + " before them (" + before + ")."
                + (dir == "down" ? " Look at the ▼ lines of your last games: one stat is usually behind it." : dir == "up" ? " Keep doing what you changed." : "");
        }
        UIElement IeTrendLine(object t)
        {
            string s = IeTrendText(t); if (s == "") return null;
            string dir = J.S(t, "dir");
            var tb = U.T(s, 12.5, dir == "up" ? P.Green : dir == "down" ? P.Red : P.Dim); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 4, 0, 4); tb.Tag = "impact:trend";
            return tb;
        }
        internal static string IeRoleText(object r)
        {
            string role = J.S(r, "r"); double g = J.N(r, "g");
            if (role == "" || double.IsNaN(g) || g < 1) return "";
            var you = J.G(r, "you"); var typ = J.G(r, "typ");
            Func<string, string, string> one = (k, lab) => { double y = J.N(you, k), b = J.N(typ, k); return double.IsNaN(y) ? "" : F1s(y) + " " + lab + (double.IsNaN(b) ? "" : " (typical " + F1s(b) + ")"); };
            var parts = new[] { one("k", "kills"), one("d", "deaths"), one("a", "assists") }.Where(x => x != "").ToArray();
            if (parts.Length == 0) return "";
            return role + ", " + g + (g == 1 ? " game" : " games") + ": " + string.Join(", ", parts) + " per 10 min · Impact Score " + J.S(r, "ie");
        }
        UIElement IeRoleLine(object r)
        {
            string s = IeRoleText(r); if (s == "") return null;
            var tb = U.T(s, 12, P.Dim); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 0, 0, 2); tb.Tag = "impact:role";
            tb.ToolTip = "Your last 60 scored games on this role. Typical = what players of the same role did in your own games' lobbies (from match pages Timestream read), else starting values.";
            return tb;
        }

        // Latest session (1.6.0, user): games under 45 minutes apart, from the live tracker's snapshots. The 60-second polls only say
        // online / in a match; stats come per finished game, so these are game-to-game swings, not rounds or moments.
        static string IeSessionLine(object se)
        {
            if (se == null) return "";
            double g = J.N(se, "g"), w = J.N(se, "w"), avg = J.N(se, "avg"), us = J.N(se, "usual"), last = J.N(se, "last"), prev = J.N(se, "prev"), rk = J.N(se, "rank");
            if (double.IsNaN(g) || g < 1) return "";
            if (double.IsNaN(w)) w = 0;
            string t = (g == 1 ? "1 game" : g + " games") + " (" + w + " won)" + (double.IsNaN(avg) ? "" : " · Impact " + Math.Round(avg)) + (double.IsNaN(us) ? "" : " (your usual " + Math.Round(us) + ")");
            if (!double.IsNaN(prev)) { double d = last - prev; t += " · last game " + (d >= 0 ? "+" : "−") + Math.Abs(Math.Round(d)) + " on the one before"; }
            if (!double.IsNaN(rk)) t += " · rank " + (rk >= 0 ? "+" : "−") + Math.Abs(rk).ToString("0.#", CultureInfo.InvariantCulture) + " points";
            return t;
        }
        UIElement IeSessionBlock(object se)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 4) };
            string line = IeSessionLine(se); if (line == "") return sp;
            double from = J.N(se, "from"), to = J.N(se, "to");
            var ep = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            string when = double.IsNaN(from) ? "" : ep.AddSeconds(from).ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture) + (double.IsNaN(to) ? "" : "–" + ep.AddSeconds(to).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture));
            sp.Children.Add(U.Row(U.T("LATEST SESSION  ", 11.5, P.Dim, FontWeights.Bold), U.T(when, 11.5, P.Dim2)));
            double avg = J.N(se, "avg"), us = J.N(se, "usual");
            var tb = U.T(line, 13, double.IsNaN(us) ? P.Text : avg >= us + 3 ? (Brush)P.Green : avg <= us - 3 ? (Brush)P.Red : P.Text); tb.TextWrapping = TextWrapping.Wrap; sp.Children.Add(tb);
            foreach (var e in J.A(se, "stats"))
            {
                string k = J.S(e, "k"), lab; if (!ieLabel.TryGetValue(k, out lab)) lab = k;
                bool good = J.S(e, "good") == "True";
                sp.Children.Add(U.T((good ? "▲ " : "▼ ") + lab + " per 10 min: " + J.N(e, "r").ToString("0.0#", CultureInfo.InvariantCulture) + "× what your role usually does, over " + J.N(e, "n") + " games", 12.5, good ? P.Green : P.Red));
            }
            sp.ToolTip = "Games less than 45 minutes apart count as one session. The live tracker only learns that you're in a match; each game's stats arrive once it's finished, so these are game-to-game swings, not round-by-round ones.";
            return new Border { Child = sp, Tag = "impact:session" };
        }

        // the score of one game and its drivers (STATS recap, MATCH "Last game")
        UIElement ImpactGameBlock(object g, bool compact)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (g == null) return sp;
            double s = J.N(g, "s"), us = J.N(g, "usual");
            var head = U.Row(U.T("IMPACT  ", 11.5, P.Dim, FontWeights.Bold), U.H(Math.Round(s).ToString(CultureInfo.InvariantCulture), compact ? 22 : 26, IeBrush(s)), U.T(" / 100", 12, P.Dim));
            if (!double.IsNaN(us)) head.Children.Add(U.T("   your usual on this hero " + Math.Round(us), 12, s >= us ? P.Green : P.Red));
            if (J.S(g, "src") == "kda") head.Children.Add(U.T("   (from kills, deaths, assists only: match page not read yet)", 11.5, P.Dim2));
            foreach (UIElement el in head.Children) if (el is FrameworkElement) ((FrameworkElement)el).VerticalAlignment = VerticalAlignment.Bottom;
            sp.Children.Add(head);
            sp.Children.Add(U.Bar(Math.Max(0, Math.Min(1, s / 100)), IeBar(s), 5));
            var pills = InsightPills(J.A(g, "pills")); if (pills != null) sp.Children.Add(pills);
            // a stat a pill already names isn't repeated as a ▲/▼ line (the pill's tooltip has its numbers): calmer, less crowded (QC 1.6.0)
            var covered = new HashSet<string>(J.A(g, "pills").Select(p => J.S(p, "k")).Where(k => k != ""));
            if (covered.Contains("fh")) covered.Add("feed");
            var drv = J.A(g, "drv").Where(d => !covered.Contains(J.S(d, "k"))).ToArray();
            var plus = drv.Where(d => J.N(d, "p") >= 1).Take(2).ToList(); var minus = drv.Where(d => J.N(d, "p") <= -1).Take(2).ToList();
            foreach (var d in plus) sp.Children.Add(U.T("▲ " + IeDriverText(d) + "   +" + Math.Round(J.N(d, "p")), 12.5, P.Green));
            foreach (var d in minus) sp.Children.Add(U.T("▼ " + IeDriverText(d) + "   −" + Math.Round(Math.Abs(J.N(d, "p"))), 12.5, P.Red));
            if (plus.Count + minus.Count == 0 && pills == null) sp.Children.Add(U.T("Right on typical for your role in every stat.", 12.5, P.Dim));
            return sp;
        }

        // Insight pills (roadmap 2): green = clearly better than typical for your role, red = clearly worse. Their own slot (Tag
        // "impact:pills") right under the score bar, so later layout work only has to tidy one place. Point at a pill for the numbers.
        UIElement InsightPills(object[] pills)
        {
            if (pills == null || pills.Length == 0) return null;
            var w = U.Wrap(); w.Margin = new Thickness(0, 6, 0, 2);
            foreach (var p in pills)
            {
                bool good = J.S(p, "good") == "True";
                var chip = U.Chip((good ? "✓ " : "✗ ") + J.S(p, "t"), good ? (Brush)P.Green : P.Red, P.B(good ? "#3DDC97" : "#FF4D5E", 0.10), P.B(good ? "#3DDC97" : "#FF4D5E", 0.35), 12);
                chip.ToolTip = J.S(p, "d") + (J.S(p, "h") != "" ? "\nTry: " + J.S(p, "h") : ""); chip.Cursor = System.Windows.Input.Cursors.Help;
                w.Children.Add(chip);
            }
            return new Border { Child = w, Tag = "impact:pills" };
        }

        // MATCH tab: the last game's score, under LIVE MATCH
        UIElement MatchLastGameCard()
        {
            var mi = J.G(D, "mine"); var r = J.G(mi, "recap"); var g = J.G(r, "ie");
            bool wait = LivePostPending;
            if (g == null)
            {
                if (!wait && !uidOk.IsMatch(J.S(cfg, "player_id"))) return null;
                var e = U.Col(U.Section("Last game"), U.T(wait ? LivePostWaitText() : "No game with an Impact Score saved yet. Your next game shows here once RivalsVision lists it (UPDATE refreshes now).", 13, wait ? P.Yellow : P.Dim));
                U.Kid<TextBlock>(e, 1, k => k.TextWrapping = TextWrapping.Wrap);
                var ec = U.Card(e); ec.Tag = wait ? "impact:last:waiting" : "impact:last:none"; return ec;
            }
            var s = new StackPanel();
            if (wait)
            {
                var wt = U.T(LivePostWaitText() + " Below: the game before it.", 13, P.Yellow, FontWeights.SemiBold); wt.TextWrapping = TextWrapping.Wrap;
                wt.Margin = new Thickness(0, 0, 0, 8); wt.Tag = "impact:last:waiting"; s.Children.Add(wt);
            }
            string hid = J.S(r, "hero"); var hero = hid.Length >= 4 ? Get(hid.Substring(0, 4)) : null;
            bool won = J.S(r, "win") == "True";
            s.Children.Add(U.Section("Last game", won ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E")));
            var top = U.Row();
            if (hero != null) { var av = U.Avatar(hero, 34); av.Margin = new Thickness(0, 0, 10, 0); top.Children.Add(av); }
            top.Children.Add(U.Col(U.H((won ? "WIN" : J.S(r, "out") == "loss" ? "LOSS" : J.S(r, "out").ToUpperInvariant()) + (hero != null ? " · " + hero.Name : "") + "   " + F1(J.N(r, "k")) + "/" + F1(J.N(r, "d")) + "/" + F1(J.N(r, "a")), 17, won ? P.Green : P.Red),
                U.T(J.S(r, "mode") + " · " + J.S(r, "map") + " · " + Math.Round(J.N(r, "dur") / 60) + " min · " + WhenOf(J.N(r, "t")), 12, P.Dim)));
            s.Children.Add(top);
            s.Children.Add(ImpactGameBlock(g, true));
            s.Children.Add(SrcLine("Timestream's Impact Score from your saved match" + (J.S(g, "src") == "stats" ? " and its public RivalsVision match page" : "") + "; STATS has the details"));
            var c = U.Card(s); c.Tag = "impact:last"; return c;
        }
    }
}
