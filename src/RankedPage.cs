// Timestream: RANKED: the guide page's frame, the road to your goal, rank maths and the countdown.
// Split out of RivalsCompanion.cs in 2.1, code unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ GUIDE (for new players)
        FrameworkElement GuidePage()
        {
            var sp = new StackPanel(); GuideIndex206.Clear();
            Func<string, string, UIElement> term = (t, d) =>
            {
                var r = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
                r.Children.Add(U.T(t, 14.5, P.Yellow, FontWeights.SemiBold));
                var x = U.T(d, 13, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                return r;
            };
            Func<string, string[][], Border> card = (title, items) =>
            {
                var c = new StackPanel(); c.Children.Add(U.Section(title));
                foreach (var it in items) { c.Children.Add(term(it[0], it[1])); GuideIndex206.Add(new[] { title, it[0], it[1] }); }
                return U.Card(c);
            };
            var g = U.Cols(1, 1);
            var left = new StackPanel(); var right = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
            left.Children.Add(card("New to Rivals? Start here", new[] {
                new[] {"Three roles", "Vanguards are tanks: they take space and protect the team. Duelists do the damage and get kills. Strategists heal and support. A normal team is 2 of each."},
                new[] {"The ult (Q)", "Every hero has a big ability that charges as you fight. Every ult has a voice line, and the enemy hears it too, so learn the lines."},
                new[] {"Team-ups", "Some heroes get a bonus ability when a certain teammate is on the team. Each hero's page lists theirs, with a win rate once a team-up has 300 ranked games this season (from rivalstracker.com)."},
                new[] {"Play together", "Most fights are won by the team that arrives together. Walking in alone, even on a strong hero, usually means dying first."} }));
            left.Children.Add(GuideTabsCard()); left.Children.Add(GuideSafeCard());
            { var tr206 = Safe("ability trainer", () => TrainerCard206()); if (tr206 != null) left.Children.Add(tr206); }   // 2.0.6 (Pass206.cs)
            foreach (var f in new[] { GuideGamesFold(), GuideMatchFold(), GuideScoresFold() }) left.Children.Add(f);
            right.Children.Add(card("Words you'll hear", new[] {
                new[] {"CC (crowd control)", "Anything that stops an enemy from acting: stuns, hooks, knock-ups, freezes, sleeps, pulls, roots, slows."},
                new[] {"Unstoppable", "CC doesn't work on them for a moment. You can still shoot them, so save your stun."},
                new[] {"Invulnerable / untouchable", "Nothing hurts them and CC doesn't work either. Don't waste damage or ults on it. Wait it out."},
                new[] {"Unyielding", "Can't be knocked around (no knock-ups, knockbacks or pulls), but stuns still work. The Thing and Devil Dinosaur always have it."},
                new[] {"Anti-heal", "Healing on them is cut or blocked for a few seconds. Back off when you get hit by it."},
                new[] {"Chain-CC Protection", "If someone gets CC'd for about 5.5 s total (or hit by 6 CC) within 7 s, the game clears it and makes them harder to CC for a few seconds. Don't stack every stun on one person."},
                new[] {"Dive", "Jumping onto the enemy's back line (usually the healers) to kill them fast."},
                new[] {"Peel", "Turning around to protect your own healers from divers."},
                new[] {"Flank", "Going around the side to attack from an angle the enemy isn't watching."},
                new[] {"Focus", "Everyone shoots the same target. Calls like \"focus Luna\" win fights."},
                new[] {"Ult tracking", "Remembering which enemy ults were just used. Right after a big enemy ult is the best time to fight."},
                new[] {"Stagger", "Teammates arriving one at a time after a lost fight. Wait and group up instead of walking in alone."} }));
            foreach (var f in new[] { GuideReviewWordsFold(), GuideNumbersFold(), GuideProfFold(), GuideShareFold(), GuideProblemsFold() }) right.Children.Add(f);
            g.Children.Add(U.At(left, 0)); g.Children.Add(U.At(right, 1));
            var body206 = R(g); sp.Children.Add(GuideSearch206(body206)); sp.Children.Add(body206);   // 2.0.6: search (Data206.cs)
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ PLAN
        FrameworkElement PlanPage()
        {
            var sp = new StackPanel();
            var p = J.G(D, "player");
            // 2.1: one slim header instead of the banner
            string crestNow = p != null ? RankNow205() : null;   // 2.0.5: from your points
            bool atTop = CurLevel() >= TopLevel; var crestRow = CrestPair(crestNow, atTop ? null : GoalName());
            string sub; FrameworkElement rankLine = null;
            if (p == null) sub = J.S(cfg, "player_id") == "" ? "Add your UID with the player icon at the top to get your own plan" : "Getting your profile… press Update at the top if this stays empty";
            else
            {
                var cp = J.G(p, "comp"); double pk = J.N(cp, "peak");
                string now = J.S(cp, "name") != "" ? J.S(cp, "name") : J.S(p, "rank");
                { double sc0 = J.N(cp, "score"); string byPts = RankFromScore204(sc0); if (byPts != "") now = RankNow205() + " · " + Math.Floor(sc0).ToString("0", CultureInfo.InvariantCulture); }   // 2.0.4: your points decide the division
                rankLine = RankHeadline204(J.G(D, "mine")); 
                sub = (rankLine != null ? "" : now != "" ? "Now " + now : "Unranked this season") +
                      (!double.IsNaN(pk) && pk >= 3000 ? "  ·  season best " + RankName((int)Math.Floor((pk - 3000) / 100) + 1) : "") +
                      (J.S(J.G(D, "mine"), "n") != "" ? "  ·  from " + J.S(J.G(D, "mine"), "n") + " games saved on this PC" : "");
            }
            var hd = new DockPanel();
            if (crestRow != null && !narrow) { crestRow.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(crestRow, Dock.Right); hd.Children.Add(crestRow); }
            var ht = U.Col(U.T(atTop ? "You are at the top" : "Road to " + GoalName(), 24, P.Text, FontWeights.SemiBold, true)); if (rankLine != null) ht.Children.Add(rankLine); if (sub.Trim(' ', '·') != "") ht.Children.Add(U.T(sub.TrimStart(' ', '·'), 12.5, P.Dim)); ht.VerticalAlignment = VerticalAlignment.Center; hd.Children.Add(ht); sp.Children.Add(U.Card(hd));
            if (p == null) { sp.Children.Add(NoProfileCard("No profile data yet. Press Update at the top to read your public profile.")); return U.Scroll(sp); }

            var f = J.G(p, "fights"); var u = J.G(p, "ults"); var dt = J.G(p, "deaths");
            double ok = J.N(f, "openingKills"), okw = J.N(f, "openingKillsWon"), played = J.N(f, "played"), fd = J.N(f, "firstDeaths"), after = J.N(f, "afterDecided");
            double used = J.N(u, "used"), nothing = J.N(u, "nothing"), full = J.N(u, "diedWithFull");
            double total = J.N(dt, "total"), mistake = J.N(dt, "mistake");
            sp.Children.Add(Countdown(p));
            var mi0 = J.G(D, "mine");
            if (mi0 != null) { sp.Children.Add(RankedReadCard(mi0));   /* 2.0: trend + streak + tilt + MMR in one voice */ var rg2 = U.Cols(3, 2); rg2.Children.Add(U.At(RankGraphCard(mi0), 0)); rg2.Children.Add(U.At(TiltCard(mi0, true), 1));   /* 1.6.10: RANKED PLAN is ranked only */ sp.Children.Add(R(rg2)); sp.Children.Add(MmrCard(mi0));   /* 1.6.4: hidden MMR estimate */ }
            LocalPlanBody(sp, p, mi0 ?? new Dictionary<string, object>());   // 2.0: local only (src/Local20.cs); no RivalsVision area rating, review tiles or RV rows
            FoldSections(sp, "plan", 1);   // 2.0.1 (user, PLAN note): every section can be collapsed and expanded
            return U.Scroll(sp);
        }

        // 2.0.1: HIDE ▲ / SHOW ▼ on each section of a page (from child index `from` on). A hidden section shrinks to a one-line bar
        // with its title; the choice is kept while the app runs (same set as the Counter Pick folds).
        void FoldSections(StackPanel sp, string pageKey, int from)
        {
            var kids = sp.Children.OfType<FrameworkElement>().ToList();
            for (int i = from; i < kids.Count; i++)
            {
                var el = kids[i];
                string title = FirstText(el); if (title == "") continue;
                string key = pageKey + ":" + title.ToLowerInvariant();
                int at = sp.Children.IndexOf(el); sp.Children.Remove(el);
                var host = new Grid { Tag = "fold:" + key };
                var bar = U.Card(U.Row(U.H(title.ToUpperInvariant(), 13, P.Dim), U.T("   hidden", 11.5, P.Dim2)));
                bool hidden = cpFolded.Contains(key);
                el.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible; bar.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
                var tog = U.H(hidden ? "Show ▼" : "Hide ▲", 11.5, P.Dim); tog.Cursor = Cursors.Hand; tog.ToolTip = "Hide or show this section";
                tog.HorizontalAlignment = HorizontalAlignment.Right; tog.VerticalAlignment = VerticalAlignment.Top; tog.Margin = new Thickness(0, 18, 24, 0); tog.Tag = "fold:toggle";
                tog.MouseLeftButtonUp += (s, e) =>
                {
                    bool hide = el.Visibility == Visibility.Visible;
                    el.Visibility = hide ? Visibility.Collapsed : Visibility.Visible; bar.Visibility = hide ? Visibility.Visible : Visibility.Collapsed;
                    tog.Text = hide ? "Show ▼" : "Hide ▲"; if (hide) cpFolded.Add(key); else cpFolded.Remove(key); e.Handled = true;
                };
                tog.MouseEnter += (s, e) => tog.Foreground = P.Text; tog.MouseLeave += (s, e) => tog.Foreground = P.Dim;
                host.Children.Add(el); host.Children.Add(bar); host.Children.Add(tog);
                sp.Children.Insert(at, host);
            }
        }
        static string FirstText(DependencyObject d)
        {
            var tb = d as TextBlock; if (tb != null && !string.IsNullOrWhiteSpace(tb.Text)) return tb.Text.Trim();
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { var s = FirstText(c); if (s != "") return s; }
            return "";
        }

        FrameworkElement Compare(string title, object[] items, bool good)
        {
            var s = new StackPanel();
            s.Children.Add(U.Section(title, good ? P.G(90, "#4CCB92", "#38A877") : P.G(90, "#E0A046", "#C84A62")));
            foreach (var b in items)
            {
                s.Children.Add(U.T(J.S(b, "l"), 13.5, P.Text, FontWeights.SemiBold));
                string[] pl; StatPlain.TryGetValue(J.S(b, "stat"), out pl);
                if (pl != null) { var pt = U.T(char.ToUpper(pl[0][0]) + pl[0].Substring(1) + (pl[1] == "low" ? " · lower is better" : " · higher is better"), 11.5, P.Dim); pt.TextWrapping = TextWrapping.Wrap; s.Children.Add(pt); }
                s.Children.Add(U.Row(U.H(J.S(b, "you"), 18, good ? P.Green : P.Red), U.T("   you  ·  typical at your rank " + J.S(b, "typ"), 12.5, P.Dim)));
                double you = ParseNum(J.S(b, "you")), typ = ParseNum(J.S(b, "typ"));
                if (!double.IsNaN(you) && !double.IsNaN(typ) && J.S(b, "you").Contains("%"))
                {
                    s.Children.Add(U.Bar(you / 100, good ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), 5));
                    var tb = U.Bar(typ / 100, P.B("#5C616B"), 3); tb.Margin = new Thickness(0, 1, 0, 8);
                    s.Children.Add(tb);
                }
                else s.Children.Add(new Border { Height = 8 });
            }
            return s;
        }
        static double ParseNum(string s)
        {
            var m = Regex.Match(s ?? "", @"-?\d+(\.\d+)?");
            return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : double.NaN;
        }

        // ------------------------------------------------------------ rank countdown
        // Bronze..Eternity have divisions III, II, I (levels 1-24); One Above All is a single rank on top (level 25).
        const int TopLevel = 25;
        static string[] GoalsAhead(int cur)
        {
            var l = new List<string>();
            for (int i = Math.Max(1, cur + 1); i <= TopLevel; i++) l.Add(RankName(i));
            return l.ToArray();
        }
        // The player's current rank level: from the ranked score when known, else from the rank name; 0 = unranked/unknown.
        int CurLevel()
        {
            var p = J.G(D, "player"); if (p == null) return 0;
            var c = J.G(p, "comp"); double s = J.N(c, "score");
            if (RankProtected206(s, J.S(c, "name"))) return RankLevel(J.S(c, "name"));   // 2.0.6: demotion protection (Pass206.cs)
            if (!double.IsNaN(s) && s >= 3000) return Math.Min(TopLevel, (int)Math.Floor((s - 3000) / 100) + 1);
            int lv = RankLevel(J.S(c, "name") != "" ? J.S(c, "name") : J.S(p, "rank"));
            return lv > 0 ? lv : 0;
        }
        // A goal always lies ahead of the current rank: one already reached (or an old saved one) moves up to the next rank.
        string ResolveGoal(string cand)
        {
            int cur = CurLevel(), g = RankLevel(cand);
            if (g < 1) g = RankLevel("Celestial III");
            if (g <= cur) g = Math.Min(TopLevel, cur + 1);
            return RankName(g);
        }
        static readonly string[] RankTiers = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Grandmaster", "Celestial", "Eternity" };
        static string RankName(int level)
        {
            if (level < 1) return "?";
            int t = (level - 1) / 3; if (t >= RankTiers.Length) return "One Above All";
            return RankTiers[t] + " " + new[] { "III", "II", "I" }[(level - 1) % 3];
        }
        // Rank crest cached in data\assets\rank by update.py; null (text only) when the picture is missing or can't be read.
        static FrameworkElement Crest(string rank, double size, string caption)
        {
            int lv = RankLevel(rank);
            if (lv < 1) return null;
            var bmp = U.Bmp("assets/rank/" + (lv >= TopLevel ? "one-above-all" : RankTiers[(lv - 1) / 3].ToLowerInvariant()) + "-88.webp", (int)(size * 2));
            if (bmp == null) return null;
            var col = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
            col.Children.Add(new Image { Source = bmp, Width = size, Height = size, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center });
            var cap = U.H(caption, 13, Brushes.White); cap.HorizontalAlignment = HorizontalAlignment.Center; cap.TextAlignment = TextAlignment.Center; col.Children.Add(cap);
            return col;
        }

        static FrameworkElement CrestPair(string now, string goal)
        {
            var a = Crest(now, 64, now == null ? "" : now.ToUpperInvariant());
            var b = goal == null ? null : Crest(goal, 88, goal.ToUpperInvariant());
            if (a == null && b == null) return null;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (a != null) { row.Children.Add(a); if (b != null) { var ar = U.H("➜", 26, P.B("#FFFFFF", 0.8)); ar.VerticalAlignment = VerticalAlignment.Top; ar.Margin = new Thickness(0, 22, 0, 0); row.Children.Add(ar); } }
            if (b != null) row.Children.Add(b);
            return row;
        }

        static int RankLevel(string name)
        {
            if ((name ?? "").Trim().StartsWith("One Above", StringComparison.OrdinalIgnoreCase)) return TopLevel;
            var parts = (name ?? "").Trim().Split(' ');
            int t = Array.FindIndex(RankTiers, x => x.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
            if (t < 0) return -1;
            int d = parts.Length > 1 ? Array.IndexOf(new[] { "III", "II", "I" }, parts[1].ToUpperInvariant()) : 0;
            return t * 3 + Math.Max(0, d) + 1;
        }

        string GoalName()
        {
            return ResolveGoal(RankLevel(rankGoal) > 0 ? rankGoal : J.S(cfg, "rank_goal"));
        }

        // 1.5.0 (numbers check, user: "make sure it uses the right sums"). Rank score: Bronze III starts at 3000 and each
        // division is 100 (level L starts at 3000 + (L - 1) × 100; checked: saved games at Platinum III, level 10, sit at 3900-3960).
        // Points per win / per loss = your average rank change over your last 20 ranked wins / losses this season
        // (mine.rankGraph, the rank changes RivalsVision lists per match). Settings' "points per win" (default 30), and a loss
        // costing the same as a win, only stand in until there are 3 of each. Before 1.5.0 HOME and RANKED PLAN used 30 a win
        // and ignored losses: this PC's games give +28 a win and −20 a loss.
        //   wins to go  = ceil(to go ÷ points per win)                     (if every game from now is a win)
        //   games to go = ceil(to go ÷ (wr × win − (1 − wr) × loss))      (at your win rate over the same last 20 games; none if ≤ 0)
        //   a day       = games to go ÷ whole days left in the season
        internal class RankRoad { public double Score, Goal, ToGo, W, L, Wr = double.NaN, PerGame = double.NaN; public int NW, NL, NG, WinsToGo, GamesToGo = -1; public bool OwnW, OwnL; }
        internal RankRoad Road(double score, int goalLevel)
        {
            var r = new RankRoad { Score = score, Goal = 3000 + (goalLevel - 1) * 100 };
            r.ToGo = Math.Max(0, r.Goal - score);
            double ppw = J.N(cfg, "points_per_win"); if (double.IsNaN(ppw) || ppw <= 0) ppw = 30;
            var g = J.A(J.G(D, "mine"), "rankGraph").Where(x => !double.IsNaN(J.N(x, "rd")) && J.N(x, "rd") != 0).OrderByDescending(x => J.N(x, "t")).ToList();
            var ws = g.Where(x => J.S(x, "win") == "True" && J.N(x, "rd") > 0).Take(20).Select(x => J.N(x, "rd")).ToList();
            var ls = g.Where(x => J.S(x, "win") != "True" && J.N(x, "rd") < 0).Take(20).Select(x => -J.N(x, "rd")).ToList();
            r.NW = ws.Count; r.NL = ls.Count; r.OwnW = ws.Count >= 3; r.OwnL = ls.Count >= 3;
            r.W = r.OwnW ? ws.Average() : ppw; r.L = r.OwnL ? ls.Average() : r.W;
            var last = g.Take(20).ToList(); r.NG = last.Count;
            if (last.Count >= 5) r.Wr = (double)last.Count(x => J.S(x, "win") == "True") / last.Count;
            r.WinsToGo = r.ToGo <= 0 ? 0 : (int)Math.Ceiling(r.ToGo / r.W);
            if (!double.IsNaN(r.Wr)) { r.PerGame = r.Wr * r.W - (1 - r.Wr) * r.L; if (r.PerGame > 0.05) r.GamesToGo = r.ToGo <= 0 ? 0 : (int)Math.Ceiling(r.ToGo / r.PerGame); }
            return r;
        }
        internal static string RoadPts(RankRoad r) { return "+" + Math.Round(r.W) + " a win, −" + Math.Round(r.L) + " a loss" + (r.OwnW && r.OwnL ? "" : " (estimate until you have 3 ranked wins and 3 losses this season)"); }
        internal static string RoadGames(RankRoad r, TimeSpan? left)
        {
            if (r.ToGo <= 0 || double.IsNaN(r.Wr)) return "";
            string wr = Math.Round(r.Wr * 100) + "%";
            if (r.GamesToGo < 0) return "at your " + wr + " win rate you're not gaining points yet";
            string perDay = left.HasValue && left.Value.TotalDays >= 1 ? ", " + ((double)r.GamesToGo / Math.Ceiling(left.Value.TotalDays)).ToString("0.0", CultureInfo.InvariantCulture) + " a day" : "";
            return "≈ " + r.GamesToGo + " games at your " + wr + " win rate" + perDay;
        }

        UIElement Countdown(object p)
        {
            var c = J.G(p, "comp");
            double score = J.N(c, "score");
            string goalName = GoalName();
            int goal = RankLevel(goalName);
            var sp = new StackPanel();
            var hdr = new StackPanel();
            if (CurLevel() >= TopLevel)
            {
                hdr.Children.Add(U.Section("Countdown"));
                hdr.Children.Add(U.T("You are at the top rank, One Above All. There is no rank ahead to count down to.", 14, P.Dim));
                return U.Card(hdr);
            }
            hdr.Children.Add(U.Section("Countdown to " + goalName));
            var goals = U.Wrap();
            goals.Margin = new Thickness(0, 0, 0, 8);
            foreach (var gname in GoalsAhead(CurLevel()))
            {
                bool on = gname == goalName; string gg = gname;
                var b = U.SubTab(gname, on, () => { rankGoal = gg; Show("plan"); }, 11.5);
                b.Margin = new Thickness(0, 0, 4, 4);
                goals.Children.Add(b);
            }
            hdr.Children.Add(goals);
            sp.Children.Add(hdr);
            if (double.IsNaN(score) || goal < 0) { sp.Children.Add(U.T("No ranked score yet. Play a ranked game and press Update at the top.", 14, P.Dim)); return U.Card(sp); }
            // Rank score: Bronze III starts at 3000 and every division is 100 points.
            int level = CurLevel();
            double goalScore = 3000 + (goal - 1) * 100;
            double left = Math.Max(0, goalScore - score);
            var road = Road(score, goal);
            double nextAt = 3000 + level * 100;
            var tiles = new UniformGrid { Columns = 3 };
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("POINTS TO GO", left <= 0 ? "DONE" : Math.Ceiling(left).ToString(), left <= 0 ? (Brush)P.Green : P.HotV, (goal - level) + " divisions to " + goalName, double.NaN, null)));
            // v1.7 (user, 2026-12-18): no games estimate here; the line under WINS NEEDED is the trend over the RANK SCORE chart's games
            var trend = RankTrend(J.G(D, "mine"));
            var wt = Tile("WINS NEEDED", left <= 0 ? "0" : "≈ " + road.WinsToGo, P.Yellow, left <= 0 ? "goal reached" : RankTrendText(trend), double.NaN, null);
            if (left > 0) StyleTrendSub(wt, trend, "plan:trend");
            tiles.Children.Add(LinkTile("Your rank over the season (chart below)", () => ShowAt("plan", "mine:rank"), wt));
            tiles.Children.Add(LinkTile("Your rank over the season (chart below)", () => ShowAt("plan", "mine:rank"), Tile("NEXT DIVISION", RankName(level + 1), P.Text, Math.Ceiling(nextAt - score) + " points away", double.NaN, null)));
            sp.Children.Add(tiles);
            var bar = U.Bar(Math.Min(1, Math.Max(0, (score - 3000) / (goalScore - 3000))), P.G(0, "#E9BE62", "#C9973F", "#F1D08A"), 10);
            bar.Margin = new Thickness(0, 10, 0, 2);
            sp.Children.Add(bar);
            if (left > 0)
            {
                // 2.0.1 (user, PLAN note: "where is my estimated time to get to goal?"): days at your recent pace, from the rank score
                // change per day over the RANK SCORE chart's last 14 days (ranked only). No pace, or going down: said plainly.
                var pts = J.A(J.G(D, "mine"), "rankGraph").Select(g => new { t = J.N(g, "t"), rs = J.N(g, "rs") }).Where(g => !double.IsNaN(g.t) && !double.IsNaN(g.rs)).OrderBy(g => g.t).ToList();
                string eta;
                if (pts.Count < 2) eta = "Not enough ranked games saved yet to estimate.";
                else
                {
                    double end = pts.Last().t; var win = pts.Where(g => g.t >= end - 14 * 86400).ToList(); if (win.Count < 2) win = pts.Skip(Math.Max(0, pts.Count - 10)).ToList();
                    double days = Math.Max(1, (DateTime.UtcNow - DateTimeOffset.FromUnixTimeSeconds((long)win.First().t).UtcDateTime).TotalDays);
                    double perDay = (win.Last().rs - win.First().rs) / days;
                    eta = perDay <= 0.5 ? "Not moving toward " + goalName + " at your recent pace (" + (perDay >= 0 ? "+" : "") + perDay.ToString("0.0", CultureInfo.InvariantCulture) + " points a day over the last " + Math.Round(days) + " days)."
                        : "About " + Math.Ceiling(left / perDay) + " days to " + goalName + " at your recent pace (+" + perDay.ToString("0.0", CultureInfo.InvariantCulture) + " points a day over the last " + Math.Round(days) + " days).";
                }
                var et = U.T("ESTIMATED TIME  ·  " + eta, 12.5, P.Yellow, FontWeights.SemiBold); et.TextWrapping = TextWrapping.Wrap; et.Margin = new Thickness(0, 6, 0, 0); et.Tag = "plan:eta"; sp.Children.Add(et);
            }
            var how = U.T("Your rank points: " + RoadPts(road) + ", the average of your last " + Math.Max(road.NW, road.NL) + " ranked wins and losses this season. Wins needed = points to go ÷ points per win. The trend under it is your rank score change over the ranked games in the chart below: more than 15 points up is getting closer to your goal, more than 15 down is moving away.", 11.5, P.Dim2);
            sp.Children.Add(InfoLine(how.Text, "ⓘ how this is worked out", new Thickness(0, 6, 0, 0)));
            var cdc = U.Card(sp); cdc.Tag = "plan:countdown"; return cdc;
        }
    }
}
