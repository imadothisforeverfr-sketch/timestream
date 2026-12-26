// Timestream - Impact Score (ImpactEngine, match-stats mode), 1.6.0.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// build.py scores every saved Quick Play / Competitive game 0-100 (50 = a typical player of your role in your games) from its
// per-10-minute stats and lists what moved the score most (drivers). Kills, deaths and assists come from every saved game;
// final hits, damage, damage taken and healing from your own games (saved lines, your collector, replay files)
// (data\match-stats.json, your own line plus per-role lobby averages, never names). This file only shows the numbers:
//   STATS: the Impact Score card (average, wins vs losses, last 30 games, per hero, how well it agrees with older saved ratings)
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
            { "k", "Kills" }, { "d", "Deaths" }, { "a", "Assists" }, { "fh", "Final hits" }, { "dmg", "Damage" }, { "tk", "Damage taken" }, { "acc", "Accuracy" },
            { "heal", "Healing" }, { "feed", "Damage without final hits" } };

        static Brush IeBrush(double s) { return double.IsNaN(s) ? (Brush)P.Dim : s >= 60 ? (Brush)P.Green : s < 40 ? (Brush)P.Red : P.Text; }
        static Brush IeBar(double s) { return s >= 50 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"); }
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
            { var pv = U.T("Last " + (double.IsNaN(J.N(ie, "n")) ? 0 : J.N(ie, "n")) + " Quick Play + Ranked games", 12, P.Dim2); pv.Tag = "prov:impact"; pv.ToolTip = "Your games saved on this PC, no 18v18. " + BuiltText(); pv.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(pv); }
            double n = J.N(ie, "n"), avg = J.N(ie, "avg"), sN = J.N(ie, "statsN");
            Func<double, string> sc = v => double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
            // 1.6.0 beta check (user): never NaN / blank / a bare 0; say plainly when there are too few games
            if (double.IsNaN(n) || n < 1)
            {
                var none = U.T("No scored games yet. Play a Quick Play or ranked game, then press Update at the top.", 13.5, P.Dim);
                none.TextWrapping = TextWrapping.Wrap; sp.Children.Add(none);
                var c0 = U.Card(sp); c0.Tag = "impact:card:none"; return c0;
            }
            if (double.IsNaN(sN)) sN = 0;
            bool fewIe = n < 10;
            var tiles = new UniformGrid { Columns = 3 };
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("YOUR IMPACT", sc(avg), IeBrush(avg), (fewIe ? "of 100 · only " + n + (n == 1 ? " game" : " games") + " so far: it settles from 10" : "of 100"), double.IsNaN(avg) ? 0 : avg / 100, IeBar(double.IsNaN(avg) ? 50 : avg))));
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("IN WINS", sc(J.N(ie, "win")), IeBrush(J.N(ie, "win")), double.IsNaN(J.N(ie, "win")) ? "no wins in these games yet" : "", double.NaN, null)));
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("IN LOSSES", sc(J.N(ie, "loss")), IeBrush(J.N(ie, "loss")), double.IsNaN(J.N(ie, "loss")) ? "no losses in these games yet" : "", double.NaN, null)));
            sp.Children.Add(tiles);
            var seq = J.A(ie, "seq");
            if (seq.Length > 0)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2), Tag = "impact:bars" };
                var infos = J.A(ie, "seqInfo"); int bi = 0;   // 2.0.2: what each bar is, same order as seq (oldest first)
                foreach (var o in seq)
                {
                    double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                    var info = infos.Length == seq.Length ? infos[bi] : null; bi++;
                    var cg = new Grid { Width = 12, Height = 60, Margin = new Thickness(1, 0, 1, 0), ToolTip = IeBarTip(info, v), Background = Brushes.Transparent, Tag = "impact:bar" };
                    ToolTipService.SetInitialShowDelay(cg, 80); ToolTipService.SetShowDuration(cg, 30000);
                    cg.MouseEnter += (s0, e0) => cg.Opacity = 0.7; cg.MouseLeave += (s0, e0) => cg.Opacity = 1;
                    cg.RowDefinitions.Add(new RowDefinition()); cg.RowDefinitions.Add(new RowDefinition());
                    var b = new Border { Background = IeBar(v), Height = Math.Max(2, 29 * Math.Min(1, Math.Abs(v - 50) / 50)), CornerRadius = new CornerRadius(2), VerticalAlignment = v >= 50 ? VerticalAlignment.Bottom : VerticalAlignment.Top };
                    Grid.SetRow(b, v >= 50 ? 0 : 1); cg.Children.Add(b); strip.Children.Add(cg);
                }
                sp.Children.Add(strip);
                var lbl = U.T("oldest → newest (middle line = 50)", 11, P.Dim2); lbl.Margin = new Thickness(0, 0, 0, 4); sp.Children.Add(lbl);   // 1.6.3: own line, flush left
            }
            var trendEl = IeTrendLine(J.G(ie, "trend")); if (trendEl != null) sp.Children.Add(trendEl);   // 1.6.2: last 10 vs the 20 before
            var perRole = IeRolesBlock(ie); if (perRole != null) sp.Children.Add(perRole);
            if (J.G(ie, "session") != null) sp.Children.Add(IeSessionBlock(J.G(ie, "session")));   // 1.6.0: game-to-game swings of your latest session
            var hw = U.Wrap(); hw.Margin = new Thickness(0, 2, 0, 4);
            foreach (var e in J.A(ie, "heroes")) { var h = Get(J.S(e, "id")); if (h == null) continue; hw.Children.Add(U.Chip(h.Name + " " + sc(J.N(e, "v")) + " (" + J.N(e, "g") + ")", IeBrush(J.N(e, "v")), P.Panel2, null, 11.5)); }
            sp.Children.Add(hw);
            var bench = IeBenchLine(J.G(ie, "bench")); if (bench != null) sp.Children.Add(bench);   // 1.6.8 Phase 4
            sp.Children.Add(InfoLine("Timestream scores each Quick Play and ranked game itself: your kills, deaths and assists per 10 minutes, and, for the " + sN + " of these games with a full stat line, final hits, damage, damage taken and healing too. "
                + "Each is compared with what players of the same role did in your own games' lobbies; dealing lots of damage with few final hits costs extra. 50 is typical, 75+ is a big game, under 25 a rough one. "
                + "The game has no official formula. Fights, setups and saves show in a game's full review.",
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
            return role + ", " + g + (g == 1 ? " game" : " games") + ": " + string.Join(", ", parts) + " per 10 min";
        }
        // 3.0.3 (user, 2026-12-26: "add impact per role"): your average per role, all three side by side, in wins and in losses
        internal static string IeRoleSub(object r)
        {
            double g = J.N(r, "g"), w = J.N(r, "w"), win = J.N(r, "win"), loss = J.N(r, "loss");
            if (double.IsNaN(g) || g < 1) return "Shows from 3 games";
            var ab = new[] { double.IsNaN(win) ? "" : Math.Round(win) + " in wins", double.IsNaN(loss) ? "" : Math.Round(loss) + " in losses" }.Where(x => x != "").ToArray();
            return g + (g == 1 ? " game" : " games") + (double.IsNaN(w) ? "" : ", " + w + " won") + (ab.Length == 0 ? "" : "\n" + string.Join(", ", ab)) + (g < 10 ? "\nSettles from 10 games" : "");
        }
        UIElement IeRolesBlock(object ie)
        {
            var rows = J.A(ie, "roles"); if (rows.Length == 0) return null;
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 4), Tag = "impact:roles" };
            var head = U.Row(U.T("IMPACT PER ROLE  ", 11.5, P.Dim, FontWeights.Bold), U.T("your last 60 scored games", 11.5, P.Dim2)); head.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(head);
            var tiles = new UniformGrid { Columns = 3 };
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var r = rows.FirstOrDefault(x => J.S(x, "r") == role); double v = J.N(r, "ie");
                var t = Tile(role.ToUpperInvariant(), double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture), IeBrush(v), null, double.IsNaN(v) ? double.NaN : v / 100, IeBar(double.IsNaN(v) ? 50 : v));
                var sub = U.T(IeRoleSub(r), 11.5, P.Dim); sub.TextWrapping = TextWrapping.Wrap; ((StackPanel)t.Child).Children.Add(sub);
                t.Tag = "impact:role:" + role.ToLowerInvariant(); t.ToolTip = "50 is a typical " + role + " in your own games. A game counts for the role you played most in it.";
                tiles.Children.Add(t);
            }
            sp.Children.Add(tiles);
            foreach (var re in rows.Take(3)) { var rl = IeRoleLine(re); if (rl != null) sp.Children.Add(rl); }   // 1.6.2: per 10 min vs typical
            return sp;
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
            string when = !DateOk303(from) ? "" : ep.AddSeconds(from).ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) + (!DateOk303(to) ? "" : "–" + ep.AddSeconds(to).ToLocalTime().ToString("h:mm tt", CultureInfo.InvariantCulture));
            sp.Children.Add(U.Row(U.T("LATEST SESSION  ", 11.5, P.Dim, FontWeights.Bold), U.T(when, 11.5, P.Dim2)));
            double avg = J.N(se, "avg"), us = J.N(se, "usual");
            var tb = U.T(line, 13, double.IsNaN(us) ? P.Text : avg >= us + 3 ? (Brush)P.Green : avg <= us - 3 ? (Brush)P.Red : P.Text); tb.TextWrapping = TextWrapping.Wrap; sp.Children.Add(tb);
            foreach (var e in J.A(se, "stats"))
            {
                string k = J.S(e, "k"), lab; if (!ieLabel.TryGetValue(k, out lab)) lab = k;
                bool good = J.S(e, "good") == "True";
                sp.Children.Add(U.T((good ? "▲ " : "▼ ") + lab + " per 10 min: " + J.N(e, "r").ToString("0.0", CultureInfo.InvariantCulture) + "× what your role usually does, over " + J.N(e, "n") + (J.N(e, "n") == 1 ? " game" : " games"), 12.5, good ? P.Green : P.Red));
            }
            sp.ToolTip = "Games less than 45 minutes apart count as one session. This compares whole games, not rounds.";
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
                var chip = U.Chip((good ? "✓ " : "✗ ") + J.S(p, "t"), good ? (Brush)P.Green : P.Red, P.B(good ? "#4CCB92" : "#F2636F", 0.10), P.B(good ? "#4CCB92" : "#F2636F", 0.35), 12);
                chip.ToolTip = J.S(p, "d") + (J.S(p, "h") != "" ? "\nTry: " + J.S(p, "h") : ""); chip.Cursor = System.Windows.Input.Cursors.Help;
                w.Children.Add(chip);
            }
            return new Border { Child = w, Tag = "impact:pills" };
        }

        // MATCH tab: the last game's score, under LIVE MATCH
        UIElement MatchLastGameCard()
        {
            var mi = J.G(D, "mine"); var r = J.G(mi, "recap"); var g = J.G(r, "ie");
            if (g == null)
            {
                if (!uidOk.IsMatch(J.S(cfg, "player_id"))) return null;
                var e = U.Col(U.Section("Last game"), U.T("No game with an Impact Score saved yet. Your next game shows here once it's in your match list.", 13, P.Dim));
                U.Kid<TextBlock>(e, 1, k => k.TextWrapping = TextWrapping.Wrap);
                var ec = U.Card(e); ec.Tag = "impact:last:none"; return ec;
            }
            var s = new StackPanel();
            string hid = J.S(r, "hero"); var hero = hid.Length >= 4 ? Get(hid.Substring(0, 4)) : null;
            bool won = J.S(r, "win") == "True";
            s.Children.Add(U.Section("Why this Impact Score", won ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F")));
            var top = U.Row();
            if (hero != null) { var av = U.Avatar(hero, 34); av.Margin = new Thickness(0, 0, 10, 0); top.Children.Add(av); }
            top.Children.Add(U.Col(U.H((won ? "WIN" : J.S(r, "out") == "loss" ? "LOSS" : J.S(r, "out").ToUpperInvariant()) + (hero != null ? " · " + hero.Name : "") + "   " + F1(J.N(r, "k")) + "/" + F1(J.N(r, "d")) + "/" + F1(J.N(r, "a")), 17, won ? P.Green : P.Red),
                U.T(ModeName(J.S(r, "mode")) + " · " + MapName(J.S(r, "map")) + " · " + Mins303(r) + " · " + WhenOf(J.N(r, "t")), 12, P.Dim)));
            if (J.S(g, "uid") != "") { var pc = PartyChip(J.S(g, "uid"), J.S(r, "map"), J.N(r, "t"), () => Show("match")); pc.VerticalAlignment = VerticalAlignment.Top; pc.Margin = new Thickness(12, 4, 0, 0); top.Children.Add(pc); }   // 1.6.7
            s.Children.Add(top);
            s.Children.Add(ImpactGameBlock(g, true));
            s.Children.Add(IeTierRow(g));                                   // 1.6.5: which tier and source made this score
            s.Children.Add(LastGamePills(r, g));                            // 1.6.5: quick stat pills
            string uid = J.S(g, "uid");
            var acts = U.Row(); acts.Margin = new Thickness(-5, 8, 0, 0);
            acts.Children.Add(U.Button("Copy recap", () => { try { Clipboard.SetText(LastGameRecapText(r, g, hero)); SetLiveNote("Recap copied.", P.Green); RenderLive(); } catch (Exception ex) { HookError("recap copy", ex); } }));
            if (uid != "") acts.Children.Add(U.Button(momentOpen ? "▾ + Moment" : "+ Moment", () => { momentOpen = !momentOpen; Show("match"); }));
            s.Children.Add(acts);
            if (uid != "") s.Children.Add(MomentsBlock(uid, g));             // 1.6.5 Tier 2
            s.Children.Add(SrcLine("Timestream's Impact Score from your saved match" + (J.S(g, "src") == "stats" ? "" : J.S(g, "src") == "ocr" ? " and your own end-of-match screen" : "") + "; You > Stats has the details"));
            var c = U.Card(s); c.Tag = "impact:last"; return c;
        }

        // ---- 1.6.5 ImpactEngine, two tiers (build.py ocr_lines / moment_adjust) ----
        internal static readonly string[][] MomentKinds = {
            new[] {"pick", "Opening pick", "3"}, new[] {"ult_win", "Ult won the fight", "3"}, new[] {"fight_win", "Fight won", "2"}, new[] {"save", "Saved a teammate", "2"},
            new[] {"fight_loss", "Fight lost", "-1"}, new[] {"ult_waste", "Ult got nothing", "-2"}, new[] {"first_death", "Death: picked first in a fight", "-3"},
            // 1.6.8 Phase 5: your own death causes (same keys and points as build.py MOMENT_W / DEATH_KINDS)
            new[] {"dc_staggered", "Death: staggered (came back alone)", "-2"}, new[] {"dc_traded", "Death: traded (took one with me)", "0"}, new[] {"dc_ult", "Death: forced by an enemy ult", "-1"},
            new[] {"dc_position", "Death: out of position", "-2"}, new[] {"dc_caught", "Death: caught alone / flanked", "-2"}, new[] {"dc_cooldowns", "Death: no escape left", "-1"},
            new[] {"note", "Note only", "0"} };
        internal static readonly string[] DeathKinds = { "first_death", "dc_staggered", "dc_traded", "dc_ult", "dc_position", "dc_caught", "dc_cooldowns" };
        internal static string MomentLabel(string k) { var e = MomentKinds.FirstOrDefault(x => x[0] == k); return e == null ? k : e[1]; }
        static readonly Dictionary<string, string> DeathTips = new Dictionary<string, string> {
            { "first_death", "Let your tank take the first contact; peek only after their cooldowns show." }, { "dc_staggered", "After you die, wait and walk back with the team instead of joining a fight alone." },
            { "dc_traded", "Trades are fine; keep taking them only when your side has the numbers after." }, { "dc_ult", "When their ult charges, hold your escape for it and stand near cover." },
            { "dc_position", "Pick a spot your healer can see and that has cover to back off to." }, { "dc_caught", "Move with a teammate; check the flank route before you rotate." },
            { "dc_cooldowns", "Keep one escape for the way out before you commit." } };
        internal const int MomentCap = 12;
        bool momentOpen;
        internal string momentsPathTest = null;   // self-test only: a temp file (none yet; the self-test then writes nothing)
        string MomentsPath { get { return momentsPathTest ?? System.IO.Path.Combine(root, "data", "moments.json"); } }
        Dictionary<string, object> LoadMoments() { try { return System.IO.File.Exists(MomentsPath) ? (ReadJson(MomentsPath) ?? new Dictionary<string, object>()) : new Dictionary<string, object>(); } catch { return new Dictionary<string, object>(); } }
        internal static int MomentPoints(string k) { var e = MomentKinds.FirstOrDefault(x => x[0] == k); return e == null ? 0 : int.Parse(e[2]); }
        // points your moments add (from moments.json now, so an edit shows at once), capped
        internal static int MomentDelta(IEnumerable<object> mine)
        {
            int d = (mine ?? new object[0]).Sum(x => MomentPoints(J.S(x, "k")));
            return Math.Max(-MomentCap, Math.Min(MomentCap, d));
        }
        // 1.6.8 Phase 4: how far to trust this game's score (build.py ie_conf: data completeness + sample size) and what it was measured against
        internal FrameworkElement IeConfBadge(object g)
        {
            string c = J.S(g, "conf"); if (c != "high" && c != "medium" && c != "low") return null;
            var b = U.Chip("CONFIDENCE · " + c.ToUpperInvariant(), c == "high" ? (Brush)P.Green : c == "medium" ? P.Yellow : P.Dim, P.Panel2, P.Line, 11.5);
            b.Tag = "impact:conf";
            var why = J.A(g, "confWhy").Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).Where(x => x != "").ToList();
            var bm = J.A(g, "bm").ToList(); string mode = J.S(g, "bmMode");
            string vs = (mode == "Competitive" ? "Measured against your ranked games' lobbies (your rank). " : mode == "Quick Play" ? "Measured against your Quick Play lobbies. " : "")
                + (bm.Count > 1 ? "Hero swap: each role counts by its share (" + string.Join(", ", bm.Select(e => J.S(e, "r") + (J.S(e, "sub") != "" ? " " + J.S(e, "sub") : "") + " " + Math.Round(J.N(e, "w") * 100) + "%")) + "). "
                   : bm.Count == 1 && J.S(bm[0], "sub") != "" ? "Sub-role: " + J.S(bm[0], "sub") + ". " : "");
            b.ToolTip = "How much to trust this score: " + (why.Count > 0 ? string.Join("; ", why) : "") + ". " + vs + "A replay file or a read end-of-match screen raises it, and so does confirming the hero with ✎.";
            return b;
        }
        UIElement IeBenchLine(object bench)
        {
            if (bench == null) return null;
            var md = J.G(bench, "modes"); var cf = J.G(bench, "conf");
            Func<string, int> n = k => { double v = 0; foreach (var r in new[] { "Duelist", "Vanguard", "Strategist" }) { double x = J.N(J.G(md, k), r); if (!double.IsNaN(x)) v += x; } return (int)v; };
            
            Func<string, int> c = k => { double x = J.N(cf, k); return double.IsNaN(x) ? 0 : (int)x; };
            var t = U.T("Ranked games are compared with your ranked lobbies (" + n("Competitive") + " players), Quick Play with Quick Play (" + n("Quick Play") + "). How sure each score is: " + c("high") + " high · " + c("medium") + " medium · " + c("low") + " low.", 11.5, P.Dim2);
            t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 4); t.Tag = "impact:bench";
            t.ToolTip = "A hero you played for part of a game counts by its share. Fix a swap with the ✎ on the game.";
            return t;
        }
        UIElement IeTierRow(object g)
        {
            string src = J.S(g, "src");
            var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0); w.Tag = "impact:tier";
            string t1 = src == "stats" ? "FROM THE SCOREBOARD" : src == "ocr" ? "FROM YOUR SCREEN" : "KILLS, DEATHS, ASSISTS ONLY";   // 1.6.8: confidence has its own badge
            var c1 = U.Chip(t1, src == "stats" ? (Brush)P.Green : src == "ocr" ? P.Yellow : P.Dim, P.Panel2, P.Line, 11.5);
            c1.ToolTip = "Your numbers per 10 minutes next to other players of your role in your own games. Fewer deaths means a higher score. " + (src == "kda" ? "Read the end-of-match screen or add a replay file for the full stat line." : "");
            w.Children.Add(c1);
            var cb = IeConfBadge(g); if (cb != null) w.Children.Add(cb);
            var mom = J.G(g, "mom");
            if (mom != null) { var c2 = U.Chip(J.S(mom, "n") + " MOMENTS", P.HotV, P.Panel2, P.Line, 11.5); c2.ToolTip = "Moments you added to this game, worth a few points each (at most ±" + MomentCap + ")."; w.Children.Add(c2); }
            return w;
        }
        UIElement LastGamePills(object r, object g)
        {
            double dur = J.N(r, "dur"), k = J.N(r, "k"), d = J.N(r, "d"), a = J.N(r, "a");
            var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0); w.Tag = "impact:statpills";
            if (double.IsNaN(dur) || dur < 60) return w;
            double t10 = dur / 600;
            Action<string> add = t => w.Children.Add(U.Chip(t, P.Text, P.Panel2, null, 11.5));
            add("K/D " + (d > 0 ? (k / d).ToString("0.0", CultureInfo.InvariantCulture) : F1s(k)));
            add(F1s(Math.Round(k / t10, 1)) + " kills / 10 min");
            add(F1s(Math.Round(d / t10, 1)) + " deaths / 10 min");
            add(F1s(Math.Round(a / t10, 1)) + " assists / 10 min");
            foreach (var dv in J.A(g, "drv").Where(x => J.S(x, "k") == "dmg" || J.S(x, "k") == "heal").Take(2))
                add((J.N(dv, "x") >= 1000 ? (J.N(dv, "x") / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k" : F1s(J.N(dv, "x"))) + (J.S(dv, "k") == "dmg" ? " damage" : " healing") + " / 10 min");
            return w;
        }
        static string DrvWord303(string k) { switch (k) { case "k": return "kills"; case "d": return "deaths"; case "a": return "assists"; case "dmg": return "damage"; case "heal": return "healing"; case "fh": return "final hits"; case "tk": return "damage taken"; default: return k; } }
        internal static string LastGameRecapText(object r, object g, Hero hero)
        {
            string res = J.S(r, "win") == "True" ? "WIN" : J.S(r, "out") == "loss" ? "LOSS" : J.S(r, "out").ToUpperInvariant();
            var drv = J.A(g, "drv").Take(3).Select(x => (J.N(x, "p") >= 0 ? "▲ " : "▼ ") + DrvWord303(J.S(x, "k"))).ToArray();
            return res + (hero != null ? " · " + hero.Name : "") + " · " + F1s(J.N(r, "k")) + "/" + F1s(J.N(r, "d")) + "/" + F1s(J.N(r, "a")) + " · " + MapName(J.S(r, "map")) + " · " + ModeName(J.S(r, "mode"))
                + " · " + Mins303(r) + " · Impact " + J.S(g, "s") + "/100" + (J.G(g, "sm") != null ? " (with moments " + J.S(g, "sm") + ")" : "")
                + (drv.Length > 0 ? " · " + string.Join(", ", drv) : "") + " — Timestream";
        }
        // 1.6.8 Phase 5: HOW YOU DIE, from your own tags only (build.py death_causes: moments + death causes on your replay notes)
        UIElement DeathsCard(object mi)
        {
            var dz = J.G(mi, "deaths");
            var sp = new StackPanel(); sp.Children.Add(U.H("HOW YOU DIE · YOUR OWN TAGS", 15, P.Text));
            int g = (int)Math.Max(0, J.N(dz, "g")), min = (int)Math.Max(3, J.N(dz, "min"));
            var causes = J.A(dz, "causes").ToList();
            if (causes.Count == 0 && !SelfTest) return new Border { Visibility = Visibility.Collapsed };   // 2.1: nothing tagged, nothing shown
            if (causes.Count == 0)
            {
                var t = U.T("Add a note with ⏱ on any game and pick why you died. Causes: picked first, staggered, traded, enemy ult, out of position, caught alone, no escape left. Optional, and nothing is read from the game.", 12.5, P.Dim);
                t.TextWrapping = TextWrapping.Wrap; t.Tag = "deaths:empty"; sp.Children.Add(t);
            }
            else
            {
                foreach (var c in causes.Take(5))
                {
                    double pct = J.N(c, "pct");
                    var row = U.Row(U.T(MomentLabel(J.S(c, "k")).Replace("Death: ", ""), 12.5, P.Text), U.T("   " + J.N(c, "c") + " (" + pct + "%)", 12.5, P.Dim));
                    row.Tag = "deaths:row:" + J.S(c, "k"); sp.Children.Add(row); sp.Children.Add(U.Bar(Math.Max(0, Math.Min(1, pct / 100)), P.Red, 4));
                }
                string top = J.S(dz, "top"), tip;
                var foot = U.T(top != "" && DeathTips.TryGetValue(top, out tip) ? "Most often: " + MomentLabel(top).Replace("Death: ", "") + ". " + tip
                    : g + (g == 1 ? " game" : " games") + " tagged, need " + (min - g) + " more before Timestream names your most common cause.", 12.5, top != "" ? P.Yellow : P.Dim);
                foot.TextWrapping = TextWrapping.Wrap; foot.Margin = new Thickness(0, 6, 0, 0); foot.Tag = "deaths:foot"; sp.Children.Add(foot);
                sp.Children.Add(U.T(J.N(dz, "n") + " deaths tagged in " + g + (g == 1 ? " game" : " games") + ". They count in the Impact Score too.", 11.5, P.Dim2));
            }
            var card = U.Card(sp); card.Tag = "mine:deaths"; return card;
        }
        UIElement MomentsBlock(string uid, object g)
        {
            var box = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Tag = "impact:moments" };
            var mineList = J.A(LoadMoments(), uid).ToList();
            if (mineList.Count > 0)
            {
                int dlt = MomentDelta(mineList); double s0 = J.N(g, "s");
                var head = U.T("With moments: " + Math.Max(0, Math.Min(100, s0 + dlt)) + " / 100 (" + (dlt >= 0 ? "+" : "−") + Math.Abs(dlt) + " from " + mineList.Count + (mineList.Count == 1 ? " moment" : " moments") + ", capped at ±" + MomentCap + ")", 13, dlt >= 0 ? P.Green : P.Red, FontWeights.SemiBold);
                box.Children.Add(head);
                for (int i = 0; i < mineList.Count; i++)
                {
                    var x = mineList[i]; int idx = i; string k = J.S(x, "k"); int pts = MomentPoints(k);
                    var lbl = MomentKinds.FirstOrDefault(e => e[0] == k);
                    var row = U.Row(U.T((J.S(x, "at") != "" ? J.S(x, "at") + "  " : "") + (lbl != null ? lbl[1] : k) + (J.S(x, "n") != "" ? " · " + J.S(x, "n") : "") + "  " + (pts > 0 ? "+" + pts : pts < 0 ? "−" + (-pts) : "0")
                        + (EventSwing.ContainsKey(k) && EventSwing[k] != 0 ? "  · " + SwingText(k) : ""), 12.5, P.Text));   // 1.6.8 Phase 6: estimated win swing
                    var del = U.T("  ✕ remove", 11.5, P.Dim2); Link(del, "Remove this moment", () => SaveMoment(uid, null, idx)); row.Children.Add(del);
                    box.Children.Add(row);
                }
            }
            if (momentOpen)
            {
                var at = new TextBox { Width = 70, FontSize = 13, ToolTip = "When in the match, like 3:40 (optional)" };
                var kind = new ComboBox { Width = 190, FontSize = 13 }; foreach (var e in MomentKinds) kind.Items.Add(e[1] + " (" + (e[2].StartsWith("-") ? "−" + e[2].Substring(1) : e[2] == "0" ? "0" : "+" + e[2]) + ")"); kind.SelectedIndex = 0;
                var note = new TextBox { Width = 260, FontSize = 13, ToolTip = "A short note (optional)" };
                var add = U.Button("ADD", () =>
                {
                    var m = new Dictionary<string, object> { { "at", at.Text.Trim() }, { "k", MomentKinds[Math.Max(0, kind.SelectedIndex)][0] }, { "n", note.Text.Trim() } };
                    SaveMoment(uid, m, -1);
                });
                var form = U.Wrap(); form.Margin = new Thickness(0, 6, 0, 0); form.Tag = "impact:momentform";
                foreach (var el in new UIElement[] { U.Field(at), kind, U.Field(note), add }) { ((FrameworkElement)el).Margin = new Thickness(0, 0, 8, 4); form.Children.Add(el); }
                box.Children.Add(form);
                var help = U.T("You type these from what you remember or saw in the replay; Timestream never reads the game or the replay file. Each adds or takes a few points (shown in brackets), at most ±" + MomentCap + " a game.", 11.5, P.Dim2);
                help.TextWrapping = TextWrapping.Wrap; box.Children.Add(help);
            }
            return box;
        }
        void SaveMoment(string uid, Dictionary<string, object> add, int removeAt)
        {
            try
            {
                var all = LoadMoments();
                var list = J.A(all, uid).ToList();
                if (add != null) list.Add(add); else if (removeAt >= 0 && removeAt < list.Count) list.RemoveAt(removeAt);
                if (list.Count > 0) all[uid] = list.ToArray(); else all.Remove(uid);
                if (SelfTest && momentsPathTest == null) { Show("match"); return; }   // 1.6.8: the self-test never writes your moments
                WriteJsonFile(MomentsPath, all, badFiles.Contains(MomentsPath), true);
                SetLiveNote(add != null ? "Moment saved. The Impact Score with moments updates here now, and under You > Stats after the next refresh." : "Moment removed.", P.Green);
            }
            catch (Exception ex) { HookError("moments.json save", ex); SetLiveNote("Couldn't save the moment: " + ex.Message, P.Red); }
            Show("match");
        }
    }
}
