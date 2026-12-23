// Timestream: YOU > Stats: one hero, your numbers, matches and proficiency goal; the rank, tilt and recap cards.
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
        // ------------------------------------------------------------ STATS (one hero: your numbers, matches, proficiency goal)
        string statsHero, statsMode, statsSeason;
        double lastProfMinutes = double.NaN; // the last proficiency estimate, for --profcheck
        // 1.5.0 (MY POOL): "LV 20 Lord · ~9 h to Count". The time is worked out by ProfGoal itself (STATS' PROFICIENCY GOAL,
        // with this hero's AUTO/CUSTOM numbers and typed points), aimed at Lord, or from Lord on at the next tier.
        internal string ProfLabel(Hero h)
        {
            var e = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == h.Id); if (e == null) return "";
            double lvD = J.N(e, "lv"); if (double.IsNaN(lvD) || lvD < 1) return "";
            int lv = (int)lvD; string t = J.S(e, "t");
            var ranks = J.A(J.G(D, "profCalc"), "ranks").Select(r => J.Arr(r)).Where(a => a.Length >= 3).Select(a => new { N = Convert.ToString(a[0]), Min = Convert.ToInt32(a[1]) }).OrderBy(r => r.Min).ToList();
            var lord = ranks.FirstOrDefault(r => r.N == "Lord");
            var next = lord != null && lv < lord.Min ? lord : ranks.FirstOrDefault(r => r.Min > lv);
            string head = "LV " + lv + (t != "" ? " " + t : "");
            if (next == null) return head + " · top tier";
            var keep = J.G(state, "profGoals"); double keepMin = lastProfMinutes;
            var goals = new Dictionary<string, object>(); var kd = keep as IDictionary<string, object>; if (kd != null) foreach (var kv in kd) goals[kv.Key] = kv.Value;
            goals[h.Id] = next.Min; state["profGoals"] = goals; lastProfMinutes = double.NaN;
            double m;
            try { ProfGoal(h, lv, t, null); m = lastProfMinutes; } catch { m = double.NaN; }
            finally { if (keep != null) state["profGoals"] = keep; else state.Remove("profGoals"); lastProfMinutes = keepMin; }
            if (double.IsNaN(m) || m <= 0) return head + " · next: " + next.N + " (LV " + next.Min + ")";
            double hrs = m / 60;
            return head + " · ~" + (hrs >= 10 ? Math.Round(hrs).ToString(CultureInfo.InvariantCulture) : hrs.ToString("0.#", CultureInfo.InvariantCulture)) + " h to " + next.N;
        }

        // --profcheck in.json out.json: work out the proficiency time for each case with the given numbers typed into CUSTOM
        // (used to check the calculator against MR Proficiency Calculator's own formula)
        public void ProfCheck(string inFile, string outFile)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var cases = js.DeserializeObject(File.ReadAllText(inFile)) as object[];
            var outp = new List<object>();
            foreach (var c in cases)
            {
                var h = Get(J.S(c, "id")); int lv = (int)J.N(c, "lv"), gl = (int)J.N(c, "goal");
                lastProfMinutes = double.NaN;
                if (h != null)
                {
                    state["profMode"] = new Dictionary<string, object> { { h.Id, "custom" } };
                    state["profCustom"] = new Dictionary<string, object> { { h.Id, J.G(c, "stats") } };
                    state["profGoals"] = new Dictionary<string, object> { { h.Id, gl } };
                    state.Remove("profPts");
                    if (J.N(c, "pts") > 0) state["profPts"] = new Dictionary<string, object> { { h.Id, new Dictionary<string, object> { { "lv", lv }, { "pts", J.N(c, "pts") } } } };
                    try { ProfGoal(h, lv, "", null); } catch (Exception ex) { outp.Add(new { id = J.S(c, "id"), lv = lv, goal = gl, err = ex.Message }); continue; }
                }
                outp.Add(new { id = J.S(c, "id"), lv = lv, goal = gl, min = double.IsNaN(lastProfMinutes) ? -1 : lastProfMinutes });
            }
            File.WriteAllText(outFile, js.Serialize(outp));
        }

        // one part of a page that fails (a bad saved record) shows a short note instead of stopping the whole page
        // Impact (beta): Timestream's own estimate from your saved ranked games, put on RivalsVision's scale and checked against it
        UIElement ImpactCard(object im)
        {
            Func<double, string> sg = v => double.IsNaN(v) ? "—" : (v > 0.004 ? "+" : v < -0.004 ? "−" : "") + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture);
            Func<double, Brush> cl = v => double.IsNaN(v) ? (Brush)P.Dim : v > 0.05 ? (Brush)P.Green : v < -0.05 ? (Brush)P.Red : P.Text;
            Func<double, Brush> bar = v => v >= 0 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F");
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Impact (beta)"));
            double n = J.N(im, "n"), avg = J.N(im, "avg"), rvA = J.N(im, "rvAvg"), off = J.N(im, "off");
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("YOUR IMPACT", sg(avg), cl(avg), n > 0 ? "a game, last " + n + " ranked saved" : "no ranked games saved yet", double.IsNaN(avg) ? 0 : Math.Min(1, Math.Abs(avg) / 1.5), bar(double.IsNaN(avg) ? 0 : avg))));
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("IN WINS", sg(J.N(im, "win")), cl(J.N(im, "win")), "", 0, P.Dim)));
            tiles.Children.Add(LinkTile("Open your last game's Impact in Matches", () => ShowAt("match", "impact:last"), Tile("IN LOSSES", sg(J.N(im, "loss")), cl(J.N(im, "loss")), "", 0, P.Dim)));
            tiles.Children.Add(LinkTile("Open GUIDE: how Impact is worked out and checked", () => Show("guide"), Tile("REPLAY CHECK", sg(rvA), cl(rvA), J.S(im, "rvRating") != "" ? "last " + J.N(im, "rvN") + " from replays · " + J.S(im, "rvRating") + " vs " + J.S(im, "rvGroup") : "no replay scores", 0, P.Dim)));
            sp.Children.Add(tiles);
            var seq = J.A(im, "seq");
            if (seq.Length > 0)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 4) };
                foreach (var o in seq)
                {
                    double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                    var cg = new Grid { Width = 12, Height = 60, Margin = new Thickness(1, 0, 1, 0), ToolTip = sg(v) };
                    cg.RowDefinitions.Add(new RowDefinition()); cg.RowDefinitions.Add(new RowDefinition());
                    var b = new Border { Background = bar(v), Height = Math.Max(2, 29 * Math.Min(1, Math.Abs(v) / 2)), CornerRadius = new CornerRadius(2), VerticalAlignment = v >= 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top };
                    Grid.SetRow(b, v >= 0 ? 0 : 1); cg.Children.Add(b); strip.Children.Add(cg);
                }
                var lbl = U.T("  oldest → newest", 11, P.Dim2); lbl.VerticalAlignment = VerticalAlignment.Center; strip.Children.Add(lbl);
                sp.Children.Add(strip);
            }
            var hw = U.Wrap(); hw.Margin = new Thickness(0, 2, 0, 4);
            foreach (var e in J.A(im, "heroes")) { var h = Get(J.S(e, "id")); if (h == null) continue; hw.Children.Add(U.Chip(h.Name + " " + sg(J.N(e, "v")) + " (" + J.N(e, "g") + ")", cl(J.N(e, "v")), P.Panel2, null, 11.5)); }
            sp.Children.Add(hw);
            var note = InfoLine("Timestream works this out itself from each saved ranked game: (kills + half your assists − deaths) per 10 minutes, put on RivalsVision's scale, where 0 is a typical player of the same job and rank and ±3 is rare. "
                + "It is tuned to RivalsVision's replay scores on games both have (" + J.N(J.G(im, "fit"), "n") + " so far" + (double.IsNaN(off) ? "" : ", off by " + off.ToString("0.00", CultureInfo.InvariantCulture) + " a game on average") + ") and keeps working without them. "
                + "It can't see fights, setups or saves, which only replays show, so treat it as rough.", "ⓘ how Impact is worked out (rough)", new Thickness(0));
            sp.Children.Add(note);
            var c = U.Card(sp); return c;   // default margin: lines up with the other cards
        }

        UIElement Safe(string what, Func<UIElement> make)
        {
            try { return make(); }
            catch (Exception ex)
            {
                ErrLog(page + " / " + what, ex.ToString());
                if (SelfTest) throw;
                return U.Card(U.T("Couldn't show the " + what + " here (the details are in data\\error.log). Everything else on the page still works.", 13, P.Dim));
            }
        }

        // Every season since Season 0 comes from your rivalstracker profile, which only has data once someone pressed Update on it.
        // Until build.py found season data there (player.rtSeasons), this says where to go, what to press and what to look for (user, 2026-12-12).
        UIElement RtSeasonsGuide()
        {
            double n = J.N(J.G(D, "player"), "rtSeasons");
            if (!double.IsNaN(n) && n > 0) return null;
            string uid = J.S(cfg, "player_id"); bool hasUid = Regex.IsMatch(uid, @"^\d{4,12}$");
            string url = hasUid ? "https://rivalstracker.com/profile/" + uid : "https://rivalstracker.com/";
            var c = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            c.Children.Add(U.T("Get every season since Season 0", 14, P.Yellow, FontWeights.Bold));
            Action<int, string> stepT = (i, t) => { var x = U.T(i + ".  " + t, 12.5, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 4, 0, 0); c.Children.Add(x); };
            stepT(1, hasUid ? "Open your rivalstracker profile (button below). It opens in your browser at " + url + "."
                            : "Open rivalstracker.com (button below) and type your Marvel Rivals name or UID in its search box to find your profile.");
            stepT(2, "Press Update next to your name, once. If it says \"never updated\", it has nothing yet: that's what Update fixes.");
            stepT(3, "Wait until it says \"updated just now\" and your rank shows under Current Rank. The S:0 … S:11.5 buttons under your name are your seasons.");
            stepT(4, "Come back here and press the round arrow at the top. The season buttons above light up from S1 on, and All seasons counts every ranked game you played.");
            var b = U.Button(hasUid ? "Open my RivalsTracker ↗" : "Open RivalsTracker ↗", () => Open(url), true);
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); c.Children.Add(b);
            var note = U.T("Timestream only reads that page (your own profile); it never presses anything there for you.", 11, P.Dim2); note.Margin = new Thickness(0, 6, 0, 0); c.Children.Add(note);
            return new Border { Child = c, Background = P.B("#F1D08A", 0.06), BorderBrush = P.B("#F1D08A", 0.35), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10) };
        }

        // a past season or ALL SEASONS: the account's totals for it
        UIElement SeasonCard(object se, bool qpMode)
        {
            var ac = J.G(se, "acct"); var an = J.G(ac, "an");
            bool all = J.S(se, "scope") == "all";
            var sp = new StackPanel(); sp.Children.Add(U.Section(J.S(se, "name") + (qpMode ? " · quick play" : " · ranked")));
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            if (!qpMode)
            {
                double m = J.N(ac, "matches"), w = J.N(ac, "wins"), l = J.N(ac, "losses");
                if (!double.IsNaN(m) && m > 0)
                {
                    tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("RANKED GAMES", m.ToString("N0"), P.Text, w + " won · " + l + " lost", Math.Min(1, m / 100), P.B("#C9CDD5"))));
                    double wr = 100 * w / m;
                    tiles.Children.Add(LinkTile("Open Ranked: what's winning and losing you games", () => Show("plan"), Tile("WIN RATE", Math.Round(wr) + "%", wr >= 50 ? P.Green : P.Red, all ? "every season together" : "all heroes", wr / 100, wr >= 50 ? (Brush)P.Green : P.Red)));
                }
                double wo = J.N(ac, "winsOnly");
                if ((double.IsNaN(m) || m <= 0) && wo > 0) tiles.Children.Add(LinkTile("Open Ranked", () => Show("plan"), Tile("RANKED WINS", wo.ToString("N0"), P.Text, all ? "seasons without a game count" : "no game count kept for this season", double.NaN, null)));
                if (all && J.N(ac, "seasons") > 0) tiles.Children.Add(LinkTile("Open your stats for all seasons", () => Show("stats"), Tile("SEASONS", J.N(ac, "seasons").ToString("N0"), P.Text, "with ranked games counted", double.NaN, null)));
                if (J.S(ac, "rank") != "") tiles.Children.Add(LinkTile("Open Ranked: rank countdown and goal", () => Show("plan"), Tile("RANK", J.S(ac, "rank"), P.Yellow, J.S(ac, "peak") != "" ? "peak " + J.S(ac, "peak") : "end of season", double.NaN, null)));
                if (an != null && J.N(an, "minutes") > 0)
                {
                    double mins = J.N(an, "minutes");
                    tiles.Children.Add(LinkTile("Open your Impact Score: these numbers against your role", () => ShowAt("stats", "impact:card"), Tile("PER 10 MIN", Math.Round(J.N(an, "kills") / mins * 10, 1).ToString(CultureInfo.InvariantCulture) + " KOs", P.Text,
                        Math.Round(J.N(an, "damage") / mins * 10).ToString("N0") + " damage · " + Math.Round(J.N(an, "final_hits") / mins * 10, 1).ToString(CultureInfo.InvariantCulture) + " final hits", double.NaN, null)));
                }
            }
            else
            {
                double g = 0, w = 0; var md = J.G(se, "qp") as IDictionary<string, object>;
                if (md != null) foreach (var v in md.Values) { g += J.N(v, "g"); w += J.N(v, "w"); }
                if (g > 0)
                {
                    tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("QUICK PLAY GAMES", g.ToString("N0"), P.Text, "saved by Timestream", Math.Min(1, g / 100), P.B("#C9CDD5"))));
                    tiles.Children.Add(LinkTile("Open your hero pool: which heroes win you games", () => Show("pool"), Tile("WIN RATE", Math.Round(100 * w / g) + "%", 100 * w / g >= 50 ? P.Green : P.Red, "all heroes", w / g, 100 * w / g >= 50 ? (Brush)P.Green : P.Red)));
                }
            }
            if (!qpMode) { var rg = RtSeasonsGuide(); if (rg != null) sp.Children.Add(rg); }
            if (tiles.Children.Count > 0) sp.Children.Add(tiles);
            else sp.Children.Add(U.T("Nothing saved for " + J.S(se, "name") + (qpMode ? " quick play" : " ranked") + ".", 13, P.Dim2));
            var note = U.T(qpMode
                ? "Quick play numbers are the matches Timestream has saved (every 20 minutes while you play, and when the game closes). Seasons before you installed it only have what was still in your recent matches."
                : "Season totals and ranks come from your rivalstracker profile (every season since Season 0; seasons before 5 only kept wins) and your RivalsVision profile. Hero numbers for older seasons are the ones Timestream saved while that season was current; from now on every season is kept.", 11.5, P.Dim2);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(note);
            return U.Card(sp);
        }

        // ---------- Timestream's own analysis of your saved matches (build.py: data.json "mine") ----------
        static string F1(double v) { return double.IsNaN(v) ? "—" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        static string Signed(double v) { return double.IsNaN(v) ? "—" : (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.#", CultureInfo.InvariantCulture); }
        static string WhenOf(double t) { return double.IsNaN(t) || t <= 0 ? "" : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime().ToString("MMM d HH:mm", CultureInfo.InvariantCulture); }
        // Where a card's numbers come from. Settings > "Show where every number comes from" (show_sources, off by default):
        // off = a small "ⓘ where this comes from" you point at; on = the full line.
        bool ShowSources { get { return J.S(cfg, "show_sources") == "True"; } }
        UIElement SrcLine(string s) { return InfoLine("Source: " + s, "ⓘ where this comes from", new Thickness(0, 8, 0, 0)); }
        TextBlock InfoLine(string full, string shortText, Thickness m)
        {
            var t = U.T(ShowSources ? full : shortText, 11.5, P.Dim2); t.Margin = m; t.TextWrapping = TextWrapping.Wrap;
            if (!ShowSources) { t.ToolTip = new TextBlock { Text = full, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 }; t.Cursor = Cursors.Help; ToolTipService.SetShowDuration(t, 60000); }
            return t;
        }
        string StreakText(object st)
        {
            double n = J.N(st, "n"); if (double.IsNaN(n) || n <= 0) return "—";
            return n + " " + (J.S(st, "win") == "True" ? (n == 1 ? "win" : "wins") : (n == 1 ? "loss" : "losses")) + " in a row";
        }
        // the tilt check: shows on the Ranked Plan and on Stats
        // 1.6.10: rankedOnly (RANKED PLAN) uses ranked games and nothing else: the ranked streak, and build.py's mine.tilt.ranked
        FrameworkElement TiltCard(object mi, bool rankedOnly = false)
        {
            var tl = J.G(mi, "tilt"); var st = J.G(mi, "streak");
            var rs = J.G(mi, "rankedStreak");
            if (rankedOnly)
            {
                var rk = J.G(tl, "ranked") as IDictionary<string, object>;
                var v = rk != null ? new Dictionary<string, object>(rk) : new Dictionary<string, object>();
                v["g"] = J.G(tl, "rg"); v["wr"] = J.G(tl, "rwr"); v["allWr"] = J.G(tl, "rAllWr");
                tl = v; st = rs;
            }
            var s = new StackPanel();
            bool warn = J.S(tl, "warn") == "True", drop = J.S(tl, "ieDrop") == "True";
            s.Children.Add(U.Section((warn || drop ? "Tilt Guard" : "Streak") + (rankedOnly ? " · ranked" : ""), warn || drop ? (Brush)P.G(90, "#E0A046", "#C84A62") : null));
            // 2.0.1 (user, STATS note): Quick Play gets its own column, QUICK PLAY + RANKED in the middle, and the overall Impact Score
            var qs = J.G(mi, "qpStreak");
            var row = rankedOnly ? U.Cols(1, 1) : U.Cols(1, 1, 1, 1);
            Func<string, object, UIElement> stc = (label, sk) => U.Col(U.T(label, 11.5, P.Dim, FontWeights.Bold), U.H(sk == null ? "—" : StreakText(sk), 22, sk == null ? P.Dim : J.S(sk, "win") == "True" ? P.Green : P.Red));
            int col = 0;
            if (!rankedOnly) { row.Children.Add(U.At(stc("QUICK PLAY", qs), col++)); row.Children.Add(U.At(stc("Quick play + ranked", st), col++)); }
            row.Children.Add(U.At(stc("RANKED", rs), col++));
            double ieAll = J.N(tl, "ieAll");
            {   // RANKED PLAN (ranked only, user: no Quick Play there): the ranked Impact Score; the Quick Play link is gone
                var ic = U.Col(U.T(rankedOnly ? "RANKED IMPACT" : "OVERALL IMPACT", 11.5, P.Dim, FontWeights.Bold), U.H(double.IsNaN(ieAll) ? "—" : ieAll.ToString("0", CultureInfo.InvariantCulture), 22, P.HotV));
                ((FrameworkElement)ic).Tag = "tilt:impact"; ((FrameworkElement)ic).ToolTip = "Your average Impact Score over every saved " + (rankedOnly ? "ranked " : "") + "game (Timestream's own score, explained in the guide)"; row.Children.Add(U.At(ic, col++));
            }
            s.Children.Add(row);
            // 1.6.10: the old one-paragraph text as scannable lines: the nudge first (when it applies), then a YOU / USUAL table
            // (win % · Impact Score), then one verdict line each. Same data as before (build.py mine.tilt); rows with no data are left out,
            // rows under 5 games say so instead of drawing a verdict.
            if (warn || drop)
            {
                var nt = U.T((warn ? "You've lost " + J.S(st, "n") + " in a row. " : "") + (drop ? "Your last 3 games averaged an Impact Score of " + J.S(tl, "ieLast3") + " (usually " + J.S(tl, "ieAll") + "). " : "")
                    + (rankedOnly ? "Take 10 minutes away before the next ranked game." : "Take 10 minutes away before the next ranked game, then play one Quick Play game first."), 13, P.Text, FontWeights.SemiBold);
                nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 10, 0, 2); nt.Tag = "tilt:nudge"; s.Children.Add(nt);
            }
            foreach (var el in TiltLines(tl)) s.Children.Add(el);
            s.Children.Add(SrcLine("Timestream, " + J.S(mi, "n") + " saved matches since " + J.S(mi, "since") + "; the Impact Score is Timestream's own"));
            var c = U.Card(s); c.Tag = "mine:tilt";
            if (warn || drop) { c.BorderBrush = P.G(0, "#F1D08A", "#E0A046"); c.BorderThickness = new Thickness(1.5); }
            return c;
        }
        // 1.6.10 Tilt Guard lines: header, rows (label + sample, YOU, USUAL), verdicts. NaN-safe: a missing number shows as —.
        internal List<FrameworkElement> TiltLines(object tl)
        {
            var o = new List<FrameworkElement>();
            Func<double, string> pc = v => double.IsNaN(v) ? "—" : v.ToString("0", CultureInfo.InvariantCulture) + "%";
            Func<double, string> ie = v => double.IsNaN(v) ? "" : " · " + v.ToString("0", CultureInfo.InvariantCulture);
            Func<double, double, Brush> tone = (you, usual) => double.IsNaN(you) || double.IsNaN(usual) ? P.Text : you >= usual + 5 ? (Brush)P.Green : you <= usual - 5 ? (Brush)P.Red : P.Text;
            Func<double, double, double, double, Brush> tone2 = (w, wu, i, iu) => { var a0 = tone(w, wu); var b0 = tone(i, iu); return double.IsNaN(i) || double.IsNaN(iu) ? a0 : a0 == b0 ? a0 : a0 == P.Text ? b0 : b0 == P.Text ? a0 : P.Text; };
            Func<double, double> z = v => double.IsNaN(v) ? 0 : v;
            // one rule for every row (1.6.10): under 3 games no number ("needs 3 games (2/3)"), 3-4 games grey and "too few to judge", 5+ coloured
            var rows = new List<Tuple<string, string, string, string, Brush>>();   // label, sample, you, usual, colour of you
            Action<string, double, string, string, string, Brush> add = (label, n, extra, you, usual, br) =>
            {
                if (n <= 0) return;
                string smp = n < MinRateGames ? RateNeed(n) : n < 5 ? n + " games: too few to judge" : n + " games";
                rows.Add(Tuple.Create(label, smp + extra, n < MinRateGames ? "—" : you, usual, n < 5 ? (Brush)P.Dim : br));
            };
            double g = z(J.N(tl, "g")), rg = z(J.N(tl, "rg")), wr = J.N(tl, "wr"), all = J.N(tl, "allWr"), ia = J.N(tl, "ieAfter"), iall = J.N(tl, "ieAll");
            if (z(J.N(tl, "ieAfterN")) <= 0) ia = double.NaN;
            add("After 2+ losses in a row", g, "", pc(wr) + ie(ia), pc(all) + ie(iall), tone2(wr, all, ia, iall));
            add("Ranked, after 2+ losses", rg, "", pc(J.N(tl, "rwr")), pc(J.N(tl, "rAllWr")), tone(J.N(tl, "rwr"), J.N(tl, "rAllWr")));
            var f = J.G(tl, "fatigue"); double en = z(J.N(f, "earlyN")), ln = z(J.N(f, "lateN")), from = J.N(f, "from"); if (double.IsNaN(from)) from = 4;
            if (f != null && en > 0 && ln > 0)
                add("Game " + from + "+ of a session", Math.Min(en, ln), "; " + ln + " late, " + en + " in games 1-" + (from - 1), pc(J.N(f, "late")) + ie(J.N(f, "ieLate")), pc(J.N(f, "early")) + ie(J.N(f, "ieEarly")), tone(J.N(f, "late"), J.N(f, "early")));
            add("Right after a win", z(J.N(tl, "afterWinN")), "", pc(J.N(tl, "afterWin")), pc(all), tone(J.N(tl, "afterWin"), all));
            add("Right after a loss", z(J.N(tl, "afterLossN")), "", pc(J.N(tl, "afterLoss")), pc(all), tone(J.N(tl, "afterLoss"), all));
            if (g <= 0) { var n0 = U.T("No games yet right after losing 2 or more in a row.", 13, P.Dim); n0.TextWrapping = TextWrapping.Wrap; n0.Margin = new Thickness(0, 8, 0, 0); n0.Tag = "tilt:none"; o.Add(n0); }
            if (rows.Count > 0)
            {
                var hd = U.Cols(1, -92, -92); hd.Margin = new Thickness(0, 10, 0, 2);
                hd.Children.Add(U.At(U.T("WIN % · IMPACT", 10.5, P.Dim2, FontWeights.Bold), 0));
                var hy = U.T("YOU", 10.5, P.Dim2, FontWeights.Bold); hy.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(hy, 1));
                var hu = U.T("USUAL", 10.5, P.Dim2, FontWeights.Bold); hu.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(hu, 2));
                o.Add(hd);
                foreach (var r in rows)
                {
                    var g2 = U.Cols(1, -92, -92); g2.Margin = new Thickness(0, 3, 0, 0); g2.Tag = "tilt:row";
                    var lab = new StackPanel(); lab.Children.Add(U.T(r.Item1, 12.5, P.Text)); var sm = U.T(r.Item2, 11, P.Dim2); sm.TextTrimming = TextTrimming.CharacterEllipsis; lab.Children.Add(sm);
                    g2.Children.Add(U.At(lab, 0));
                    var yv = U.T(r.Item3, 13, r.Item5, FontWeights.Bold); yv.HorizontalAlignment = HorizontalAlignment.Right; yv.VerticalAlignment = VerticalAlignment.Top; g2.Children.Add(U.At(yv, 1));
                    var uv = U.T(r.Item4, 13, P.Dim); uv.HorizontalAlignment = HorizontalAlignment.Right; uv.VerticalAlignment = VerticalAlignment.Top; g2.Children.Add(U.At(uv, 2));
                    o.Add(g2);
                }
            }
            // verdicts: one line each, only with 5+ games behind them
            var vs = new List<string>();
            if (g >= 5 && !double.IsNaN(wr) && !double.IsNaN(all))
            {
                bool wDown = wr < all - 5, wUp = wr > all + 5, iDown = !double.IsNaN(ia) && !double.IsNaN(iall) && ia < iall - 5;
                vs.Add(wDown ? "You do worse after a losing run: after 2 losses in a row, take 10 minutes away."
                    : iDown && wUp ? "After a losing run you still win more, but your Impact Score drops (" + ia + " vs " + iall + "): your team carries those games."
                    : iDown ? "After a losing run your Impact Score drops (" + ia + " vs " + iall + "): after 2 losses in a row, take 10 minutes away."
                    : "Losing runs don't seem to throw you off.");
            }
            if (f != null && en >= 5 && ln >= 5 && !double.IsNaN(J.N(f, "early")) && !double.IsNaN(J.N(f, "late")))
                vs.Add(J.S(f, "tired") == "True" ? "Long sessions cost you: stop after " + (from - 1) + " games, or take a real break first." : "Long sessions don't seem to hurt you.");
            for (int i = 0; i < vs.Count; i++) { var vt = U.T("▸ " + vs[i], 12.5, P.Dim); vt.TextWrapping = TextWrapping.Wrap; vt.Margin = new Thickness(0, i == 0 ? 10 : 3, 0, 0); vt.Tag = "tilt:verdict"; o.Add(vt); }
            return o;
        }
        // 1.6.2: long sessions, from your own saved games: games 1-3 of a session against game 4 onwards (build.py session_fatigue)
        internal static string FatigueText(object f)
        {
            if (f == null) return "";
            double e = J.N(f, "early"), l = J.N(f, "late"), en = J.N(f, "earlyN"), ln = J.N(f, "lateN"), from = J.N(f, "from");
            if (double.IsNaN(e) || double.IsNaN(l) || en < 5 || ln < 5) return "";
            if (double.IsNaN(from)) from = 4;
            string ie = !double.IsNaN(J.N(f, "ieEarly")) && !double.IsNaN(J.N(f, "ieLate")) ? ", Impact Score " + J.S(f, "ieLate") + " (games 1-" + (from - 1) + ": " + J.S(f, "ieEarly") + ")" : "";
            return J.S(f, "tired") == "True"
                ? "Long sessions cost you: from game " + from + " of a session you win " + l + "% (" + ln + " games" + ie + "), against " + e + "% in the first " + (from - 1) + ". Stop after " + (from - 1) + " games, or take a real break first."
                : "From game " + from + " of a session you win " + l + "% (" + ln + " games), against " + e + "% in the first " + (from - 1) + ": long sessions don't seem to hurt you.";
        }
        internal static string ProfDaysText(double minutes, object pace, string name)
        {
            double perDay = J.N(pace, "perDay"), days = J.N(pace, "days"), span = J.N(pace, "span");
            if (double.IsNaN(minutes) || minutes <= 0 || double.IsNaN(perDay) || perDay < 1 || double.IsNaN(days) || days < 2) return "";
            if (double.IsNaN(span)) span = 14;
            double d = Math.Ceiling(minutes / perDay);
            return "At your pace on " + name + " (about " + Math.Round(perDay, MidpointRounding.AwayFromZero) + " min a day over the last " + span + " days, " + days + " days with a game), that's about " + (d > 365 ? "more than a year" : d + (d == 1 ? " day" : " days")) + ".";
        }
        // 1.6.4: hidden MMR estimate (build.py rank_mmr), from your own saved ranked games: points per win against points per loss.
        // The game never shows MMR; when wins pay more than losses cost, it rates you above your rank. Always called an estimate.
        internal static string MmrLeanText(object m)
        {
            if (m == null) return "";
            string lean = J.S(m, "lean"), g = J.S(m, "gain"), l = J.S(m, "loss");
            string head = lean == "above" ? "The game seems to rate you above your rank" : lean == "below" ? "The game seems to rate you below your rank" : "The game seems to rate you about where your rank is";
            return head + ": your wins give +" + g + " points and your losses cost −" + l + " on average (" + J.S(m, "w") + " wins, " + J.S(m, "l") + " losses)."
                + (lean == "above" ? " Keep playing: your rank tends to catch up with your local SR estimate." : lean == "below" ? " Losses cost more than wins pay, so a win streak matters more than usual: play your best heroes, and stop after 2 losses." : "");
        }
        internal static string MmrEstText(object m)
        {
            if (m == null) return "";
            string sure = J.S(m, "sure");
            return "Your rank: " + J.S(m, "rank") + " (" + J.S(m, "score") + "). Estimated rating: about " + J.S(m, "estRank") + " (" + J.S(m, "est") + " points; range " + J.S(m, "loRank") + " to " + J.S(m, "hiRank") + "). How sure: " + sure
                + (sure == "rough" || sure == "low" ? ", from only " + J.S(m, "n") + " ranked games; it firms up from 20." : ".");
        }
        internal static string MmrForecastText(object m)
        {
            if (m == null) return "";
            double ppg = J.N(m, "ppg"), games = J.N(m, "games");
            string s = "At your ranked win rate (" + J.S(m, "wr") + "%) a game is worth " + (ppg >= 0 ? "+" : "−") + Math.Abs(ppg).ToString("0.#", CultureInfo.InvariantCulture) + " points on average";
            return s + (!double.IsNaN(games) && games > 0 ? ": about " + games + (games == 1 ? " game" : " games") + " to " + J.S(m, "next") + " (" + J.S(m, "toNext") + " points)." : ppg <= 0 ? ", so you're not climbing yet: raise the win rate before playing more." : ".");
        }
        internal static string MmrStreakText(object m)
        {
            var st = J.G(m, "streak"); if (st == null) return "";
            double n = J.N(st, "n"), inW = J.N(st, "inW"), outW = J.N(st, "outW");
            string s = (n > 0 ? "Now " + n + (J.S(st, "win") == "True" ? (n == 1 ? " win" : " wins") : (n == 1 ? " loss" : " losses")) + " in a row. " : "") + "Longest run: " + J.S(st, "bestW") + " wins, " + J.S(st, "bestL") + " losses.";
            if (!double.IsNaN(inW) && !double.IsNaN(outW)) s += " Wins inside a win streak gave " + inW.ToString("0.#", CultureInfo.InvariantCulture) + " points, other wins " + outW.ToString("0.#", CultureInfo.InvariantCulture) + ".";
            var tr = J.G(m, "trend");
            if (tr != null) s += J.S(tr, "dir") == "up" ? " Lately your wins pay more, compared with what losses cost." : J.S(tr, "dir") == "down" ? " Lately your losses cost more, compared with what wins pay." : " What a win pays and a loss costs has stayed about the same.";
            return s;
        }
        // 1.6.5 fresh-download readiness: the threshold with where you are on it
        internal static string MmrNeedText(int w, int l)
        {
            string rule = "Needs 3 ranked wins + 3 ranked losses this season, saved with their rank points";
            if (w < 0 || l < 0) return rule + ". It fills in as you play Competitive.";
            return rule + ": you have " + Math.Min(w, 3) + " of 3 wins and " + Math.Min(l, 3) + " of 3 losses" + (w >= 3 && l >= 3 ? "." : ". It fills in as you play Competitive.");
        }
        FrameworkElement MmrCard(object mi)
        {
            var m = J.G(mi, "mmr");
            var s = new StackPanel();
            s.Children.Add(U.Section("Estimated rating"));
            if (m == null)
            {
                var nd = J.G(mi, "mmrNeed");
                var none = U.T(MmrNeedText(nd == null ? -1 : (int)J.N(nd, "w"), nd == null ? -1 : (int)J.N(nd, "l")), 13, P.Dim); none.TextWrapping = TextWrapping.Wrap; none.Tag = "mine:mmr:need"; s.Children.Add(none);
                var c0 = U.Card(s); c0.Tag = "mine:mmr"; return c0;
            }
            string lean = J.S(m, "lean");
            { var c1 = U.T(CalibrationText204(m), 12.5, P.Dim); c1.TextWrapping = TextWrapping.Wrap; c1.Margin = new Thickness(0, 0, 0, 8); c1.Tag = "plan:rank204:calib"; s.Children.Add(c1); }
            var tiles = new UniformGrid { Columns = 3 };
            tiles.Children.Add(LinkTile("Your rank over the season (chart above)", () => ShowAt("plan", "mine:rank"), Tile("ESTIMATED RATING", J.S(m, "estRank"), P.Dim, J.S(m, "loRank") + " to " + J.S(m, "hiRank") + " · " + J.S(m, "sure"), double.NaN, null)));
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("PER WIN / LOSS", "+" + J.S(m, "gain") + " / −" + J.S(m, "loss"), lean == "above" ? P.Green : lean == "below" ? P.Red : P.Text, "ratio " + J.S(m, "ratio") + " (1.0 = level)", double.NaN, null)));
            double games = J.N(m, "games");
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("TO " + J.S(m, "next").ToUpperInvariant(), !double.IsNaN(games) && games > 0 ? "≈ " + games + " games" : J.S(m, "toNext") + " points", P.Yellow, !double.IsNaN(games) && games > 0 ? J.S(m, "toNext") + " points · " + J.S(m, "ppg") + " a game" : "at " + J.S(m, "ppg") + " points a game you aren't climbing yet", double.NaN, null)));
            s.Children.Add(tiles);
            foreach (var line in new[] { MmrLeanTextFor(m, mi), Regex.Replace(MmrEstText(m), @"^Your rank: [^.]*\. ", ""), MmrStreakText(m), MmrForecastText(m) })   // 2.0: lean reconciled with the trend and streak
            {
                if (line == "") continue;
                var tb = U.T(line, 13, P.Dim); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(tb);
            }
            s.Children.Add(SrcLine("Timestream's own estimate from your " + J.S(m, "n") + " saved ranked games still counting toward your rank (points after each game). Marvel Rivals never shows its matchmaking rating; this is worked out only from your own rank-score changes, nothing is looked up, and Timestream reads nothing from the game"));
            var c = U.Card(s); c.Tag = "mine:mmr"; return c;
        }
        bool goalsAll;
        FrameworkElement RankGraphCard(object mi)
        {
            var pts = J.A(mi, "rankGraph");
            var s = new StackPanel();
            s.Children.Add(U.Section("Rank score · " + (J.S(mi, "rankScope") != "" ? J.S(mi, "rankScope") : "ranked")));
            if (pts.Length == 0) { s.Children.Add(U.T("No saved ranked games with a rank change yet. Each ranked game Timestream saves adds a point.", 13, P.Dim)); }
            else
            {
                var vals = new List<double>(); var wins = new List<bool>();
                double st0 = J.N(mi, "rankStart"); if (!double.IsNaN(st0)) { vals.Add(st0); wins.Add(true); }
                foreach (var x in pts) { vals.Add(J.N(x, "rs")); wins.Add(J.S(x, "win") == "True"); }
                double lo = vals.Min(), hi = vals.Max(); if (hi - lo < 20) { lo -= 10; hi += 10; }
                double first = vals[0], lastV = vals[vals.Count - 1];
                s.Children.Add(U.Row(U.H(F1(lastV), 30, P.Text), U.T("   " + Signed(lastV - first) + " over " + pts.Length + " ranked games", 13.5, lastV >= first ? P.Green : P.Red)));
                var cv = new Canvas { Height = narrow ? 130 : 262, Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true, Background = Brushes.Transparent };
                cv.SizeChanged += (o, e) =>
                {
                    cv.Children.Clear(); double w = cv.ActualWidth, h = cv.ActualHeight; if (w < 20) return;
                    Func<int, Point> at = i => new Point(48 + (vals.Count == 1 ? 0 : i * (w - 58) / (vals.Count - 1)), 10 + (hi - vals[i]) / (hi - lo) * (h - 20));
                    foreach (var y in new[] { hi, lo })
                    {
                        var lb = U.T(F1(y), 10.5, P.Dim2); Canvas.SetLeft(lb, 0); Canvas.SetTop(lb, y == hi ? 0 : h - 15); cv.Children.Add(lb);
                    }
                    var pl = new Polyline { Stroke = P.Hot, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
                    for (int i = 0; i < vals.Count; i++) pl.Points.Add(at(i));
                    cv.Children.Add(pl);
                    for (int i = 0; i < vals.Count; i++)
                    {
                        var d = new Ellipse { Width = 9, Height = 9, Fill = i == 0 && !double.IsNaN(st0) ? (Brush)P.Dim : wins[i] ? P.Green : P.Red };
                        var pp = at(i); Canvas.SetLeft(d, pp.X - 4.5); Canvas.SetTop(d, pp.Y - 4.5);
                        d.ToolTip = i == 0 && !double.IsNaN(st0) ? "before your first saved game: " + F1(vals[i]) : F1(vals[i]) + " (" + Signed(J.N(pts[i - (double.IsNaN(st0) ? 0 : 1)], "rd")) + ") " + WhenOf(J.N(pts[i - (double.IsNaN(st0) ? 0 : 1)], "t"));
                        cv.Children.Add(d);
                    }
                };
                s.Children.Add(cv);
            }
            s.Children.Add(SrcLine("rank score after each ranked game and its change, as RivalsVision's match list shows them, saved by Timestream"));
            var c = U.Card(s); c.Tag = "mine:rank"; return c;
        }
        FrameworkElement RecapCard(object mi)
        {
            var r = J.G(mi, "recap"); var s = new StackPanel();
            string hid = J.S(r, "hero"); var hero = heroes.FirstOrDefault(x => hid.Length >= 4 && x.Id == hid.Substring(0, 4));
            bool won = J.S(r, "win") == "True";
            s.Children.Add(U.Section("Last game", won ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F")));
            var top = U.Cols(-52, 1, -140);
            if (hero != null) top.Children.Add(U.At(U.Avatar(hero, 44), 0));
            string sub = J.S(r, "mode") + " · " + J.S(r, "map") + (J.S(r, "mm") != "" ? " (" + J.S(r, "mm") + ")" : "") + " · " + Math.Round(J.N(r, "dur") / 60) + " min · " + WhenOf(J.N(r, "t"));
            top.Children.Add(U.At(U.Col(U.H((won ? "WIN" : J.S(r, "out") == "loss" ? "LOSS" : J.S(r, "out").ToUpperInvariant()) + (hero != null ? " · " + hero.Name : hid != "" && hid != "None" && hid != "null" ? " · " + hid : "") + (J.S(r, "role") != "" && hero != null && J.S(r, "role") != hero.Role ? " (" + J.S(r, "role") + ")" : ""), 22, won ? P.Green : P.Red), U.T(sub, 12.5, P.Dim)), 1));
            var ts = J.A(r, "ts");
            if (ts.Length == 2 && ts[0] != null) top.Children.Add(U.At(U.H(ts[0] + " – " + ts[1], 26, P.Text), 2));
            s.Children.Add(top);
            var us = J.G(r, "usual");
            var kda = U.Cols(1, 1, 1, 1);
            string[] ks = { "k", "d", "a" }; string[] ls = { "KILLS", "DEATHS", "ASSISTS" };
            for (int i = 0; i < 3; i++)
            {
                double v = J.N(r, ks[i]), u0 = J.N(us, ks[i]);
                bool better = !double.IsNaN(u0) && (i == 1 ? v < u0 : v > u0);
                kda.Children.Add(U.At(U.Col(U.T(ls[i], 11.5, P.Dim, FontWeights.Bold), U.H(F1(v), 26, P.Text), U.T(double.IsNaN(u0) ? "" : "usual " + F1(u0), 12, better ? P.Green : P.Red)), i));
            }
            var extra = new List<string>();
            if (J.S(r, "pl") != "") extra.Add(F1(J.N(r, "pl")) + OrdinalSuffix(J.N(r, "pl")) + " on the scoreboard");
            if (J.S(r, "aw") != "") extra.Add(J.S(r, "aw"));
            if (J.S(r, "sw") == "True") extra.Add("you switched heroes");
            if (J.S(r, "rd") != "") extra.Add("rank points " + Signed(J.N(r, "rd")) + " (now " + F1(J.N(r, "rs")) + ")");
            if (J.S(r, "est") != "" && J.G(r, "ie") == null) extra.Add("Impact " + Signed(J.N(r, "est")) + " (0 = break-even)");
            if (extra.Count > 0) kda.Children.Add(U.At(U.Col(U.T("GAME", 11.5, P.Dim, FontWeights.Bold), U.T(string.Join(" · ", extra), 13, P.Text)), 3));   // nothing extra known: no empty column
            bool empty = hero == null && J.N(r, "k") == 0 && J.N(r, "d") == 0 && J.N(r, "a") == 0;   // no hero and 0/0/0: the site has no stats for this game
            if (empty) { var nt = U.T("RivalsVision has no hero or kills for this game (it may have ended early).", 13, P.Dim); nt.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(nt); }
            else { kda.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(kda); }
            if (J.G(r, "ie") != null) s.Children.Add(ImpactGameBlock(J.G(r, "ie"), false));   // 1.6.0 Impact Score + drivers
            object an = null;   // 2.0: RivalsVision's replay score for a game is no longer shown (local first)
            if (an != null)
            {
                // 1.4.2: say what the score is and what to make of it
                double ov = J.N(an, "ov"), vsT = J.N(an, "vs"); int mis = (int)J.N(an, "mis");
                var rv = U.T("RivalsVision's replay score for you as " + J.S(an, "job") + ": " + F1(ov) + (J.S(an, "vs") != "" ? ", where a typical player at your rank scores " + F1(vsT) + (ov >= vsT ? " (above typical)" : " (below typical)") : "") + ". " + (mis == 0 ? "No deaths marked as mistakes." : mis + (mis == 1 ? " death" : " deaths") + " marked as a mistake (avoidable)."), 13, P.Text);
                rv.TextWrapping = TextWrapping.Wrap; s.Children.Add(rv);
                foreach (var nt in J.A(an, "notes").Take(4)) s.Children.Add(U.T((J.S(nt, "k") == "good" ? "✓ " : "• ") + J.S(nt, "t"), 12.5, J.S(nt, "k") == "good" ? P.Green : P.Orange));
            }
            s.Children.Add(SrcLine(J.S(r, "src") + (J.S(r, "usualN") != "0" ? "; usual = your average over " + J.S(r, "usualN") + " saved " + J.S(r, "mode") + " games on this hero" : "")));
            var c = U.Card(s); c.Tag = "mine:recap"; return c;
        }
        FrameworkElement WinRateList(string title, object[] rows, int take)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 0, 12) }; s.Children.Add(U.Section(title));
            if (rows.Length == 0) s.Children.Add(U.T("Not enough saved games yet.", 13, P.Dim));
            foreach (var x in rows.Take(take))
            {
                double wr = J.N(x, "wr");
                var row = U.Cols(1, -60, -54); row.Margin = new Thickness(0, 2, 0, 2);
                row.Children.Add(U.At(U.Col(U.T(J.S(x, "n"), 13, P.Text), U.Bar(wr / 100, wr >= 50 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), 5)), 0));
                row.Children.Add(U.At(U.T(J.S(x, "g") + (J.N(x, "g") == 1 ? " game" : " games"), 12, P.Dim), 1));
                row.Children.Add(U.At(U.H(J.S(x, "wr") + "%", 16, wr >= 50 ? P.Green : P.Red), 2));
                if (J.N(x, "rg") > 0) row.ToolTip = "ranked " + J.S(x, "rw") + "-" + (J.N(x, "rg") - J.N(x, "rw"));
                s.Children.Add(row);
            }
            return s;
        }
        FrameworkElement MyGamesBlock()
        {
            var mi = J.G(D, "mine"); var sp = new StackPanel();
            if (mi == null) return sp;
            var two = U.Cols(1, 1);   // 2.1: the last game is on HOME and MATCHES
            two.Children.Add(U.At(TiltCard(mi), 0));
            two.Children.Add(U.At(PartyCard(mi), 1));   // 1.6.7 solo / duo / stack
            sp.Children.Add(R(two));
            sp.Children.Add(DeathsCard(mi));   // 1.6.8 Phase 5 how you die (your own tags)
            var three = U.Cols(1, 1, 1);
            three.Children.Add(U.At(U.Card(U.Col(WinRateList("Win rate by map", J.A(mi, "maps"), 8), SrcLine("saved matches with a map name"))), 0));
            three.Children.Add(U.At(U.Card(U.Col(WinRateList("By mode", J.A(mi, "mapModes"), 5), WinRateList("By queue", J.A(mi, "queues"), 3), SrcLine("map mode is only saved for games since this update; older ones are left out"))), 1));
            var rl = new StackPanel(); rl.Children.Add(U.Section("Role profile · last " + J.S(mi, "rolesN") + " games"));
            foreach (var x in J.A(mi, "roles"))
            {
                rl.Children.Add(U.Row(U.H(J.S(x, "pct") + "%", 17, P.Text), U.T("   " + J.S(x, "r") + " · " + F1(J.N(x, "min")) + " min", 13.5, P.Dim)));
                rl.Children.Add(U.Bar(J.N(x, "pct") / 100, P.B("#C9CDD5"), 5));
            }
            rl.Children.Add(SrcLine("time played per role in your last saved games; Deadpool counts as the role of the version played"));
            var rc = U.Card(rl); rc.Tag = "mine:roles";
            three.Children.Add(U.At(rc, 2));
            sp.Children.Add(R(three));
            // 2.0.1: the "RivalsVision pages last read" line is gone from STATS (where each page came from is in ⟳ UPDATES)
            return sp;
        }
        bool statsDataOpen;
        FrameworkElement StatsPage()
        {
            var sp = new StackPanel();
            var p = J.G(D, "player");
            if (statsMode == null) { string sm0 = J.S(state, "statsMode"); statsMode = sm0 == "qp" || sm0 == "all" || sm0 == "g18" || sm0 == "every" ? sm0 : "ranked"; }
            bool qpMode = statsMode == "qp", allMode = statsMode == "all" || statsMode == "every", g18Mode = statsMode == "g18";   // 2.0.1: + ALL MODES (every) and 18v18 (g18)   // 1.6.10: three scopes, QUICK PLAY / QP + RANKED / RANKED
            var hsR = J.G(p, "heroStats") as IDictionary<string, object>;
            var hsQ = J.G(p, "heroStatsQp") as IDictionary<string, object>;
            var hs = allMode ? MergeHeroStats(hsQ, hsR) : qpMode ? hsQ : hsR;
            string scopeName = J.S(p, qpMode ? "qpScope" : "statsScope");
            // season picker: the latest season has the full numbers; older seasons and ALL SEASONS use what was saved for them
            var seasonList = J.A(p, "seasonList");
            string defScope = seasonList.Where(x => J.S(x, "name") == scopeName).Select(x => J.S(x, "scope")).FirstOrDefault() ?? "";
            if (statsSeason == null) statsSeason = J.S(state, "statsSeason");
            string selScope = statsSeason != "" && seasonList.Any(x => J.S(x, "scope") == statsSeason) ? statsSeason : defScope;
            var selSeason = seasonList.FirstOrDefault(x => J.S(x, "scope") == selScope);
            bool pastSeason = selSeason != null && selScope != defScope;
            // heroStats are RivalsVision's totals for its latest *ranked* season, which stays the old season until you play
            // ranked in the new one: then the season being played has only the ranked matches Timestream saved (maybe none)
            string rankedScope = J.S(p, "rankedScope");
            bool rankedBehind = rankedScope != "" && rankedScope != J.S(p, "statsScope");
            if (rankedBehind)
            {
                var liveSe = seasonList.FirstOrDefault(x => J.S(x, "scope") == defScope);
                hsR = (liveSe != null ? J.G(liveSe, "ranked") as IDictionary<string, object> : null) ?? new Dictionary<string, object>();
                if (allMode) hs = MergeHeroStats(hsQ, hsR); else if (!qpMode) hs = hsR;
            }
            if (pastSeason)
            {
                hs = allMode ? MergeHeroStats(J.G(selSeason, "qp") as IDictionary<string, object>, J.G(selSeason, "ranked") as IDictionary<string, object>) : J.G(selSeason, qpMode ? "qp" : "ranked") as IDictionary<string, object>;
                scopeName = J.S(selSeason, "name");
            }
            if (g18Mode) hs = GrindHeroStats();                                                         // 2.0.1: 18v18 only, never mixed into the others
            else if (statsMode == "every" && !pastSeason) hs = MergeHeroStats(hs, GrindHeroStats());     // ALL MODES = QP + ranked + 18v18
            var prof = J.A(p, "prof");
            if (p == null || (hsR == null && hsQ == null && prof.Length == 0))
            {
                sp.Children.Add(NoProfileCard("No stats yet. Press Update at the top after your next game."));
                return U.Scroll(sp);
            }
            // heroes you have numbers for: played this season first, then by proficiency level
            var ids = new List<string>();
            if (hs != null) ids.AddRange(hs.Keys.OrderByDescending(k => J.N(hs[k], "g")));
            var other = allMode || g18Mode ? null : qpMode ? hsR : hsQ;
            if (other != null) foreach (var k in other.Keys.OrderByDescending(k => J.N(other[k], "g"))) if (!ids.Contains(k)) ids.Add(k);
            foreach (var x in prof.OrderByDescending(x => J.N(x, "lv"))) { var id0 = J.S(x, "id"); if (!ids.Contains(id0)) ids.Add(id0); }
            ids = ids.Where(i => Get(i) != null).ToList();
            {   // 2.0.1: one clear order you pick (MOST PLAYED / HIGHEST IMPACT / PROFICIENCY LEVEL / WIN RATE), names break ties
                if (statsSort == null) { string s0 = J.S(state, "statsSort"); statsSort = HeroSorts.Any(x => x[0] == s0) ? s0 : "played"; }
                var hs0 = hs; var prof0 = prof;
                ids = SortHeroIds(ids, statsSort, i => hs0 != null && hs0.ContainsKey(i) ? J.N(hs0[i], "g") : 0, HeroImpact,
                    i => { var x = prof0.FirstOrDefault(e => J.S(e, "id") == i); return x == null ? double.NaN : J.N(x, "lv"); },
                    i => { if (hs0 == null || !hs0.ContainsKey(i)) return double.NaN; double gg = J.N(hs0[i], "g"); return gg > 0 ? 100 * J.N(hs0[i], "w") / gg : double.NaN; },
                    i => { var hh = Get(i); return hh != null ? hh.Name : i; });
            }
            if (statsHero == null || !ids.Contains(statsHero)) statsHero = ids.FirstOrDefault(); // most played this season
            // RANKED / QUICK PLAY tabs
            var modeRow = U.Wrap(); modeRow.Margin = new Thickness(6, 2, 0, 4); modeRow.Tag = "stats:modes";
            foreach (var m in new[] { "qp", "all", "ranked", "every", "g18" })
            {
                bool on = statsMode == m; string mm = m;
                string sc = m == "g18" ? "Lord grind" : J.S(p, m == "qp" ? "qpScope" : "statsScope");
                var tb = U.SubTab(m == "qp" ? "Quick Play" : m == "all" ? "Quick Play + Ranked" : m == "every" ? "All modes" : m == "g18" ? "18v18" : "Ranked", on, () => { statsMode = mm; state["statsMode"] = mm; SaveState(); YouRedraw("stats"); }, 13);
                tb.Margin = new Thickness(0, 0, 6, 4); tb.ToolTip = sc != "" ? sc : "this season";
                modeRow.Children.Add(tb);
            }
            var modeNote = U.T(g18Mode ? "18v18 games and the sessions you log: for proficiency only. They never go into Tilt Guard, Ranked Read, Impact or your Quick Play and ranked numbers." : statsMode == "every" ? "Every mode together: Quick Play, ranked and 18v18. Tilt Guard, Ranked Read and Impact still use Quick Play and ranked only." : allMode ? "Quick Play and ranked together: games, wins and time added up, per-game numbers weighted by games. Rank and ranked Impact stay under Ranked." : qpMode ? "Quick Play numbers come from the matches Timestream has saved this season. Keep Timestream open while you play: it saves your games every 20 minutes and when the game closes." : !rankedBehind ? "Ranked numbers are your profile's totals for your latest ranked season, saved on this PC."
                : hsR.Count == 0 ? "No ranked games yet in " + J.S(p, "statsScope") + ". Your " + rankedScope + " ranked numbers are under its season button below."
                : "Ranked numbers for " + J.S(p, "statsScope") + " come from the ranked matches saved on this PC.", 12, P.Dim2);
            if (!qpMode && !allMode && (pastSeason ? J.S(selSeason, "name") == rankedScope : !rankedBehind)) modeNote.Text += RankedCover(p);
            modeNote.VerticalAlignment = VerticalAlignment.Center; modeNote.TextWrapping = TextWrapping.Wrap; modeNote.MaxWidth = 620; modeNote.Margin = new Thickness(6, 0, 0, 4); modeRow.Children.Add(modeNote);
            sp.Children.Add(modeRow);
            var dataSp = new StackPanel { Tag = "stats:data", Visibility = statsDataOpen ? Visibility.Visible : Visibility.Collapsed };   // 2.1: where the numbers come from sits folded at the bottom
            if (J.S(cfg, "player_id") != "" && WebOn) { var sync = SourceAge(true); ((FrameworkElement)sync).Margin = new Thickness(0, 4, 0, 8); dataSp.Children.Add(sync); }   // 1.6.0 sync line (2.0.2: only when web pages are read)
            {   // 2.0.2: where the numbers come from + FORCE UPDATE + the collector inbox, in one row
                var fr = U.Wrap(); fr.Margin = new Thickness(0, 0, 0, 8); fr.Tag = "stats:force";
                var fb = U.Button("⟳ Force update", ForceUpdate); fb.Tag = "stats:forcebtn"; fb.Margin = new Thickness(0, 0, 8, 4);
                fb.ToolTip = "Works every number out again from what's saved on this PC (Ctrl+F5). Downloads nothing.";
                fr.Children.Add(fb);
                fr.Children.Add(ProvChip("Stats " + BuiltText() + (lastForce > DateTime.MinValue ? " · forced " + lastForce.ToString("HH:mm", CultureInfo.InvariantCulture) : ""), "prov:stats"));
                dataSp.Children.Add(fr);
                var ib = U.T(InboxStatus() + (lastForceInbox.Contains(",") ? " · last recalculation: " + lastForceInbox : ""), 11.5, P.Dim2); ib.TextWrapping = TextWrapping.Wrap; ib.Margin = new Thickness(0, 0, 0, 8); ib.Tag = "stats:inbox"; dataSp.Children.Add(ib); ib.ToolTip = "Collector files are read when they land and re-checked every " + (ExternalIngestSource.PollMs / 1000) + " s."; 
                if (J.S(cfg, "external_ingest") == "True") { var cpc = Safe("capture paths", () => CapturePathsCard()); if (cpc != null) dataSp.Children.Add(cpc); }   // 2.0.2 (Capture202.cs)
            }
            if (seasonList.Length > 0)
            {
                var sr = U.Wrap(); sr.Margin = new Thickness(6, 0, 0, 8);
                foreach (var se in seasonList)
                {
                    string sc0 = J.S(se, "scope"); bool on = sc0 == selScope;
                    var md = allMode ? MergeHeroStats(J.G(se, "qp") as IDictionary<string, object>, J.G(se, "ranked") as IDictionary<string, object>) : J.G(se, qpMode ? "qp" : "ranked") as IDictionary<string, object>;
                    double ag = J.N(J.G(se, "acct"), "matches");
                    bool has = (md != null && md.Count > 0) || (!qpMode && !allMode && (ag > 0 || J.N(J.G(se, "acct"), "winsOnly") > 0));
                    string nm0 = J.S(se, "name").Replace("Season ", "S");
                    if (sc0 == "all") nm0 = "All seasons"; else if (sc0 == defScope) nm0 += " · latest";
                    var pb = U.SubTab(nm0, on, null, 11.5); if (!has && !on) pb.Opacity = 0.55;
                    pb.Margin = new Thickness(0, 0, 4, 4);
                    pb.ToolTip = has ? J.S(se, "name") : J.S(se, "name") + ": nothing saved for " + (allMode ? "quick play or ranked" : qpMode ? "quick play" : "ranked") + " in this season";
                    string set = sc0 == defScope ? "" : sc0;
                    U.Click(pb, () => { statsSeason = set; state["statsSeason"] = set; SaveState(); YouRedraw("stats"); });
                    sr.Children.Add(pb);
                }
                sp.Children.Add(sr);
            }
            // 2.0 (local first): RivalsVision's replay review card (RankedImpactCard) is no longer shown on STATS
            if (g18Mode) sp.Children.Add(Safe("18v18", () => GrindCard(true)));   // 2.0.1: no Impact or Wrapped for 18v18 (they never count it)
            // 2.1: the Impact Score card leads the page now (YouPage)
            else if (J.G(p, "ie") == null && !qpMode && !allMode && J.G(p, "impact") != null) sp.Children.Add(Safe("impact", () => ImpactCard(J.G(p, "impact"))));
            UIElement wrappedEl = null; if (!g18Mode && J.G(p, "wrapped") != null) wrappedEl = Safe("season wrapped", () => SeasonWrappedCard(J.G(p, "wrapped")) ?? new StackPanel());   // 1.6.0 (src\Wrapped.cs)
            var g = U.Cols(-300, 1);

            // left: hero list
            var left = new StackPanel();
            left.Children.Add(U.Section("Your heroes")); left.Tag = "stats:heroes";
            left.Children.Add(HeroSortRow());   // 2.0.1
            foreach (var id in ids)
            {
                var h = Get(id); var st = hs != null && hs.ContainsKey(id) ? hs[id] : null; var pr = prof.FirstOrDefault(x => J.S(x, "id") == id);
                bool on = id == statsHero;
                var row = U.Cols(-40, 1, -60);
                row.Children.Add(U.At(U.Avatar(h, 32), 0));
                var nm = U.Col(U.H(h.Name, 14, on ? P.Text : P.Text), U.T(st != null ? J.N(st, "g") + (statsMode == "every" ? " game?, all modes" : g18Mode ? " 18v18 game?" : allMode ? " game?" : qpMode ? " Quick Play game?" : " ranked game?").Replace("?", J.N(st, "g") == 1 ? "" : "s") + (J.S(st, "src") == "saved" ? " · saved" : "") : "", 11, on ? P.Text : P.Dim));   // no games this queue: just the name (it said "no ranked games" on almost every row)
                nm.Margin = new Thickness(8, 0, 4, 0); row.Children.Add(U.At(nm, 1));
                if (pr != null) { var lv = U.H("LV " + J.S(pr, "lv"), 13, on ? P.Text : ProfColor(J.S(pr, "t"))); lv.HorizontalAlignment = HorizontalAlignment.Right; lv.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(lv, 2)); }
                var b = new Border { Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 4, 8, 4), Margin = new Thickness(0, 1, 0, 1), Background = on ? (Brush)P.Sel : P.B("#181B20", 0.5) };
                string sid = id; U.Click(b, () => OpenStatsHero(sid)); b.Tag = "stats:herorow:" + id;   // 2.0.1: stays in place and glides to the hero
                left.Children.Add(b);
            }
            g.Children.Add(U.At(narrow ? (UIElement)U.Card(left) : U.Scroll(U.Card(left)), 0));

            // right: the selected hero
            var right = new StackPanel { Margin = new Thickness(narrow ? 0 : 14, 0, 0, 0) };
            var hero = Get(statsHero);
            if (hero != null)
            {
                var stt = hs != null && hs.ContainsKey(statsHero) ? hs[statsHero] : null;
                var prr = prof.FirstOrDefault(x => J.S(x, "id") == statsHero);
                double level = prr != null ? J.N(prr, "lv") : double.NaN; string tierName = prr != null ? J.S(prr, "t") : "";
                // header
                var hd = U.Cols(-80, 1, -150);
                hd.Children.Add(U.At(U.Avatar(hero, 68), 0));
                var tl = U.Col(U.H(hero.Name, 27, P.Text), U.T(hero.Role + "  ·  " + (statsMode == "every" ? "All modes" : g18Mode ? "18v18" : allMode ? "Quick Play + Ranked" : qpMode ? "Quick Play" : "Ranked") + (scopeName != "" ? "  ·  " + scopeName : ""), 13, P.RoleB(hero.Role)));
                tl.Margin = new Thickness(14, 0, 0, 0); tl.VerticalAlignment = VerticalAlignment.Center; hd.Children.Add(U.At(tl, 1));
                if (!double.IsNaN(level)) { var pb = U.Col(U.H("LV " + level, 30, ProfColor(tierName)), U.T(tierName.ToUpperInvariant() + " PROFICIENCY", 11, ProfColor(tierName), FontWeights.Bold)); pb.VerticalAlignment = VerticalAlignment.Center; pb.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(pb, 2)); }
                var openHero = U.Button("Hero guide ↗", () => SelectHero(hero.Id)); openHero.Margin = new Thickness(0, 10, 0, 0); openHero.HorizontalAlignment = HorizontalAlignment.Left;
                var srow = U.Row(openHero); srow.Margin = new Thickness(-5, 10, 0, 0); openHero.Margin = new Thickness(5, 0, 5, 0);   // 1.6.3: with the row's -5 the box lands on the text edge (was 5 px left of it)
                { var hc0 = U.Card(U.Col(hd, srow, SourceAge(true))); hc0.Tag = "stats:hero"; right.Children.Add(hc0); }
                if ((pastSeason || selScope == "all") && !allMode) right.Children.Add(Safe("season summary", () => SeasonCard(selSeason, qpMode)));

                // numbers
                if (stt != null)
                {
                    double gms = J.N(stt, "g"), w = J.N(stt, "w"), l = J.N(stt, "l"), wr = gms > 0 ? 100 * w / gms : 0, pt = J.N(stt, "pt"), top = J.N(stt, "top");
                    var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
                    tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("GAMES", gms.ToString(), P.Text, w + " won · " + l + " lost", Math.Min(1, gms / 50), P.B("#C9CDD5"))));
                    tiles.Children.Add(LinkTile("Open the tier list: how this hero does for everyone", () => Show("meta"), Tile("WIN RATE", Math.Round(wr) + "%", wr >= 50 ? P.Green : P.Red, (allMode ? "quick play + ranked, " : qpMode ? "quick play, " : "ranked, ") + (scopeName != "" ? scopeName : "this season"), wr / 100, wr >= 50 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"))));
                    tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("KDA", J.N(stt, "kda").ToString("0.0", CultureInfo.InvariantCulture), P.Yellow, double.IsNaN(J.N(stt, "k")) ? "(kills + assists) ÷ deaths" : J.S(stt, "k") + " kills · " + J.S(stt, "d") + " deaths · " + J.S(stt, "a") + " assists a game", Math.Min(1, J.N(stt, "kda") / 6), P.HotV)));
                    var ptAll = selScope == "all" ? J.G(J.G(D, "player"), "playTime") as Dictionary<string, object> : null;
                    if (ptAll != null) tiles.Children.Add(TotalTimeTile(ptAll, statsHero)); else
                    if (double.IsNaN(pt)) tiles.Children.Add(LinkTile("Open Proficiency: hours and levels per hero", () => Show("prof"), Tile("TIME PLAYED", "—", P.Dim, "not saved for this season", 0, P.Dim))); else
                    tiles.Children.Add(LinkTile("Open Proficiency: hours and levels per hero", () => Show("prof"), Tile("TIME PLAYED", (int)(pt / 3600) + "h " + (int)(pt % 3600 / 60) + "m", P.Text, double.IsNaN(top) ? (selScope == "all" ? "every season saved" : "this season") : "top half of the scoreboard in " + top + "% of games", double.IsNaN(top) ? 0 : top / 100, P.G(0, "#F1D08A", "#F0934E"))));
                    right.Children.Add(tiles);
                }
                else
                {
                    var ot = other != null && other.ContainsKey(statsHero) ? other[statsHero] : null;
                    var nb = new StackPanel();
                    nb.Children.Add(U.T(allMode ? "No quick play or ranked games on " + hero.Name + " in " + (scopeName != "" ? scopeName : "this season") + " yet." : qpMode ? "No quick play games on " + hero.Name + " saved for " + (scopeName != "" ? scopeName : "this season") + " yet." : "No ranked games on " + hero.Name + " in " + (scopeName != "" ? scopeName : "your latest ranked season") + ".", 13.5, P.Dim));
                    if (ot != null)
                    {
                        string om = qpMode ? "ranked" : "qp";
                        var sw = U.Button("SEE " + (qpMode ? "RANKED" : "QUICK PLAY") + " · " + J.S(ot, "g") + " GAMES", () => { statsMode = om; state["statsMode"] = om; SaveState(); YouRedraw("stats"); }, true);
                        sw.HorizontalAlignment = HorizontalAlignment.Left; sw.Margin = new Thickness(0, 10, 0, 0); nb.Children.Add(sw);
                    }
                    right.Children.Add(U.Card(nb));
                }

                // proficiency goal
                if (!double.IsNaN(level)) right.Children.Add(Safe("proficiency goal", () => U.Card(ProfGoal(hero, (int)level, tierName, J.G(J.G(p, "profPace"), hero.Id)))));
                right.Children.Add(Safe("recent matches", () => {

                // recent matches on this hero
                var rec = J.A(p, "recent").Where(m => J.S(m, "h") == hero.Id.Substring(0, 4) && (allMode ? J.S(m, "mode") == "Competitive" || J.S(m, "mode") == "Quick Play" : (J.S(m, "mode") == "Competitive") != qpMode)
                    && (selScope == "all" || J.S(m, "sc") == "" || J.S(m, "sc") == selScope)).Take(12).ToList();
                var rm = new StackPanel(); rm.Children.Add(U.Section(allMode ? "Recent quick play + ranked matches" : qpMode ? "Recent quick play matches" : "Recent ranked matches"));
                if (rec.Count == 0) rm.Children.Add(U.T("No recent " + (allMode ? "quick play or ranked" : qpMode ? "quick play" : "ranked") + " matches on " + hero.Name + " yet. Matches show up here as you play (Timestream keeps the ones it has seen since you installed it).", 13, P.Dim2));
                foreach (var m in rec)
                {
                    bool win = J.S(m, "out") == "win"; bool draw = J.S(m, "out") == "draw";
                    var r = U.Cols(-70, 1, -130, -70);
                    var res = U.T(win ? "Win" : draw ? "Draw" : "Loss", 13, win ? (Brush)P.Green : draw ? P.Dim : P.Red, FontWeights.SemiBold); res.HorizontalAlignment = HorizontalAlignment.Left;
                    r.Children.Add(U.At(res, 0));
                    double tsec = J.N(m, "t"), dsec = J.N(m, "dur");
                    string whenS = double.IsNaN(tsec) || tsec <= 0 ? "" : " · " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(tsec).ToLocalTime().ToString("MMM d, h:mm tt");
                    string durS = double.IsNaN(dsec) || dsec <= 0 ? "" : " · " + Math.Round(dsec / 60) + " min";
                    r.Children.Add(U.At(U.Col(U.T(J.S(m, "map") != "" ? J.S(m, "map") : "Match", 13, P.Text, FontWeights.SemiBold), U.T(J.S(m, "mode") + whenS + durS, 11, P.Dim)), 1));
                    r.Children.Add(U.At(U.H(J.S(m, "k") + " / " + J.S(m, "d") + " / " + J.S(m, "a"), 15, P.Text), 2));
                    if (J.S(m, "aw") != "") r.Children.Add(U.At(U.Slant(U.H(J.S(m, "aw"), 11, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12), 3));
                    rm.Children.Add(new Border { Child = r, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 1, 0, 1), CornerRadius = new CornerRadius(8), Background = P.B("#181B20", 0.5) });
                }
                if (rec.Count > 0) { var kh = U.T("K / D / A", 10.5, P.Dim2); kh.HorizontalAlignment = HorizontalAlignment.Right; kh.Margin = new Thickness(0, 4, 80, 0); rm.Children.Add(kh); }
                return U.Card(rm); }));

                // seasons
                right.Children.Add(Safe("season list", () => {
                var ss = new StackPanel(); ss.Children.Add(U.Section("By season"));
                int rows = 0;
                foreach (var sn in J.A(J.G(D, "pool"), "seasons"))
                    foreach (var mode in allMode ? new[] { "qp", "ranked" } : new[] { qpMode ? "qp" : "ranked" })
                        foreach (var e in J.A(sn, mode).Where(e => J.S(e, "id") == hero.Id))
                        {
                            var r = U.Cols(1, -110, -90, -90);
                            r.Children.Add(U.At(U.T(J.S(sn, "name") + (mode == "ranked" ? " · ranked" : " · quick play"), 13, P.Text), 0));
                            r.Children.Add(U.At(U.T(J.S(e, "g") + (J.N(e, "g") == 1 ? " game" : " games"), 13, P.Dim), 1));
                            r.Children.Add(U.At(U.T(J.S(e, "wr") + "% WR", 13, J.N(e, "wr") >= 50 ? P.Green : P.Red, FontWeights.SemiBold), 2));
                            r.Children.Add(U.At(U.T("KDA " + J.N(e, "kda").ToString("0.0", CultureInfo.InvariantCulture), 13, P.Dim), 3));
                            r.Margin = new Thickness(0, 3, 0, 3); ss.Children.Add(r); rows++;
                        }
                if (rows == 0) ss.Children.Add(U.T("No season records on " + hero.Name + " yet.", 13, P.Dim2));
                return U.Card(ss); }));
                { var hn = Safe("your notes", () => HeroNotesCard(hero.Id)); if (hn != null) right.Children.Add(hn); }   // 1.6.9: your notes on this hero
            }
            g.Children.Add(U.At(right, 1));
            int statsAfter = sp.Children.Add(R(g));
            if (wrappedEl != null) sp.Children.Add(wrappedEl);
            { var dh = U.T((statsDataOpen ? "▾ " : "▸ ") + "Where these numbers come from", 12.5, P.Dim2, FontWeights.SemiBold); dh.Tag = "stats:datahead"; U.Click(dh, () => { statsDataOpen = !statsDataOpen; dataSp.Visibility = statsDataOpen ? Visibility.Visible : Visibility.Collapsed; dh.Text = (statsDataOpen ? "▾ " : "▸ ") + "Where these numbers come from"; }); var dc = U.Card(U.Col(dh, dataSp)); sp.Children.Add(dc); }
            if (!g18Mode) sp.Children.Insert(statsAfter + 1, MyGamesBlock());   // 2.0.1: recap + Tilt Guard aren't about 18v18
            return narrow ? (FrameworkElement)U.Scroll(sp) : U.Scroll(sp);
        }

        // Proficiency goal: points each level needs, and the points this player earns per 10 minutes on the hero from
        // the game's repeatable missions (time played + two stat missions), using their own KOs / final hits / assists
        // where RivalsVision has them and the average player's damage / healing / blocked otherwise.
        static readonly Dictionary<string, string> MissionLabel = new Dictionary<string, string> {
            { "play", "time played" }, { "damage", "damage" }, { "heal", "healing" }, { "damage_heal", "damage + healing" },
            { "take_damage", "damage blocked" }, { "finals", "final hits" }, { "kos", "KOs" }, { "kos_assists", "KOs + assists" } };

        UIElement ProfGoal(Hero hero, int level, string tierName, object pace)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Proficiency goal"));
            var pc = J.G(D, "profCalc");
            var ranks = J.A(pc, "ranks").Select(t => { var a = (t as IEnumerable).Cast<object>().ToList(); return new { N = Convert.ToString(a[0]), Min = Convert.ToInt32(a[1]), Max = Convert.ToInt32(a[2]), Xp = Convert.ToDouble(a[3]) }; }).ToList();
            if (ranks.Count == 0) { sp.Children.Add(U.T("Proficiency data isn't downloaded yet. Press Update at the top.", 13.5, P.Dim)); return sp; }
            int maxLv = ranks.Max(r => r.Max);
            var ahead = new List<int>(); for (int gl = (level / 5 + 1) * 5; gl <= maxLv; gl += 5) ahead.Add(gl);
            if (ahead.Count == 0) { sp.Children.Add(U.T(hero.Name + " is at the max proficiency level (" + maxLv + "). Nothing left to unlock.", 13.5, P.Dim)); return sp; }
            var goals = J.G(state, "profGoals") as IDictionary<string, object>;
            int goalLv = ahead[0];
            if (goals != null && goals.ContainsKey(hero.Id))
            {
                var gv = Convert.ToString(goals[hero.Id], CultureInfo.InvariantCulture); int gi;
                if (int.TryParse(gv, out gi)) goalLv = gi;
                else { var byName = ranks.FirstOrDefault(r => r.N == gv); if (byName != null) goalLv = byName.Min; } // saved by tier name before 1.0.6
                if (!ahead.Contains(goalLv)) goalLv = ahead.FirstOrDefault(x => x >= goalLv); if (goalLv == 0) goalLv = ahead[0];
            }
            Func<int, string> goalTier = lv => { var r = ranks.FirstOrDefault(x => lv >= x.Min && lv <= x.Max); return r == null ? "" : r.N; };
            var goal = new { N = goalTier(goalLv) + (ranks.Any(r => r.Min == goalLv) ? "" : " " + goalLv), Min = goalLv };
            // goal pills
            var pills = U.Wrap(); pills.Margin = new Thickness(0, 0, 0, 10);
            var pl = U.T("GOAL", 11.5, P.Dim, FontWeights.Bold); pl.VerticalAlignment = VerticalAlignment.Center; pl.Margin = new Thickness(0, 0, 8, 0); pills.Children.Add(pl);
            var near = goalsAll ? ahead.ToList() : ahead.Where((x, i) => i < 5 || x == goalLv).ToList();   // the next five and yours; the rest on a click
            foreach (var gl in near)
            {
                bool on = gl == goalLv; int gsel = gl;
                var b = U.Slant(U.H(goalTier(gl).ToUpperInvariant() + " · " + gl, 12, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(9, 3, 9, 3), -12);
                b.Margin = new Thickness(0, 2, 5, 2);
                U.Click(b, () => { var gd = J.G(state, "profGoals") as IDictionary<string, object>; if (gd == null) { gd = new Dictionary<string, object>(); state["profGoals"] = gd; } gd[hero.Id] = gsel; SaveState(); YouRedraw("stats"); });
                pills.Children.Add(b);
            }
            if (ahead.Count() > near.Count || goalsAll) { var mt = U.T(goalsAll ? "fewer" : "+" + (ahead.Count() - near.Count) + " more", 12, P.Yellow); mt.Tag = "goals:more"; mt.VerticalAlignment = VerticalAlignment.Center; mt.Margin = new Thickness(4, 0, 0, 0); U.Click(mt, () => { goalsAll = !goalsAll; YouRedraw("stats"); }); pills.Children.Add(mt); }
            sp.Children.Add(pills);
            // points already into the current level (the game shows "153 / 240"); RivalsVision only has the level
            var ptsD = J.G(state, "profPts") as IDictionary<string, object>;
            double ptsNow = 0;
            if (ptsD != null && ptsD.ContainsKey(hero.Id))
            {
                var pv = ptsD[hero.Id] as IDictionary<string, object>;
                if (pv != null) { if (J.N(pv, "lv") == level) ptsNow = J.N(pv, "pts"); } // only counts for the level it was typed at
                else try { ptsNow = Convert.ToDouble(ptsD[hero.Id], CultureInfo.InvariantCulture); } catch { }
                if (double.IsNaN(ptsNow)) ptsNow = 0;
            }
            var cur = ranks.FirstOrDefault(r => level >= r.Min && level <= r.Max) ?? ranks[0];
            ptsNow = Math.Max(0, Math.Min(ptsNow, cur.Xp - 1));
            var ptsBox = new TextBox { Text = ptsNow > 0 ? ptsNow.ToString(CultureInfo.InvariantCulture) : "", Width = 70, FontSize = 13 };
            double typed = ptsNow; string pid = hero.Id;
            // saved on every keystroke (kept in this PC's data\state.json, which updates never replace)
            ptsBox.TextChanged += (o, e) =>
            {
                double v; if (!double.TryParse(ptsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0) v = 0;
                v = Math.Min(v, cur.Xp - 1); typed = v;
                var pd = J.G(state, "profPts") as IDictionary<string, object>; if (pd == null) { pd = new Dictionary<string, object>(); state["profPts"] = pd; }
                pd[pid] = new Dictionary<string, object> { { "lv", level }, { "pts", v } }; SaveState();
            };
            // redraw the estimate with the new points: Enter, or leaving the box while still on this hero's stats
            // 1.6.0: each new number is also a points reading, so Timestream learns this hero's real pace (ProfTrack.cs)
            Action redraw = () => { if (Math.Abs(typed - ptsNow) >= 0.5 && OnYou && statsHero == pid) { if (typed > 0) AddProfReading(pid, level, typed); YouRedraw("stats"); } };
            ptsBox.KeyDown += (o, e) => { if (e.Key == Key.Enter) { redraw(); e.Handled = true; } };
            ptsBox.LostFocus += (o, e) => Dispatcher.BeginInvoke(redraw, DispatcherPriority.Background);
            var ptsRow = U.Row(U.T("POINTS INTO LV " + level + "  ", 11.5, P.Dim, FontWeights.Bold), U.Field(ptsBox), U.T("  / " + cur.Xp + "   (optional, from the game's Proficiency tab)", 12, P.Dim2));
            ptsRow.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(ptsRow);
            // 1.6.0: or read the points off a screenshot of the game's proficiency screen (a picture the player picks)
            var ocrMsg = U.T("", 12, P.Dim); ocrMsg.Tag = "prof:ocr"; ocrMsg.TextWrapping = TextWrapping.Wrap; ocrMsg.Visibility = Visibility.Collapsed;
            var xps = ranks.Select(r => r.Xp).Distinct().ToList();
            var ocrBtn = U.Button("Read points from a screenshot", () => ReadProfScreenshot(r =>
            {
                // a level read off the picture must be this hero's (from its profile level up to 3 above, since the profile can lag);
                // with no level read, the points must fit this level
                bool noLv = double.IsNaN(r[2]); int rl = noLv ? level : (int)r[2];
                if ((noLv && r[1] != cur.Xp) || rl < level || rl > level + 3)
                {
                    ocrMsg.Text = "That picture doesn't look like " + hero.Name + " at LV " + level + (noLv ? "" : " (it reads LV " + rl + ")") + ", so nothing was saved. Take the screenshot on " + hero.Name + "'s Proficiency tab, or type the points.";
                    ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; return;
                }
                if (rl == level && r[1] == cur.Xp) { ptsBox.Text = r[0].ToString(CultureInfo.InvariantCulture); AddProfReading(pid, level, r[0]); YouRedraw("stats"); return; }
                AddProfReading(pid, rl, r[0]);
                ocrMsg.Text = "Read LV " + (double.IsNaN(r[2]) ? "?" : rl.ToString()) + " · " + r[0] + " / " + r[1] + ". Your profile still says LV " + level + ": the goal catches up with the next update. The reading is saved."; ocrMsg.Foreground = P.Dim; ocrMsg.Visibility = Visibility.Visible;
            }, m => { ocrMsg.Text = m; ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; }, xps));
            ocrBtn.HorizontalAlignment = HorizontalAlignment.Left; ocrBtn.Margin = new Thickness(0, -4, 0, 6);
            ocrBtn.ToolTip = "Pick a screenshot of " + hero.Name + "'s Proficiency tab in the game. Windows reads the points on this PC; nothing is uploaded and no game files are touched.";
            sp.Children.Add(ocrBtn); ocrMsg.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(ocrMsg);
            if (profSaveError != null) { ocrMsg.Text = profSaveError; ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; }

            // points per 10 minutes for each rank on the way
            var hp = J.G(J.G(pc, "heroes"), hero.Id.Substring(0, 4));
            var avg = J.G(hp, "avg");
            var st = J.G(J.G(J.G(D, "player"), "profRates"), hero.Id.Substring(0, 4)); // ranked + quick play together
            var gst = J.G(J.G(J.G(D, "player"), "heroStats"), hero.Id.Substring(0, 4)) ?? J.G(J.G(J.G(D, "player"), "heroStatsQp"), hero.Id.Substring(0, 4));
            Func<string, double> mine = ty =>
            {
                double k = J.N(st, "kos10"), a = J.N(st, "ast10"), f = J.N(st, "fin10");
                if (ty == "kos") return k; if (ty == "finals") return f; if (ty == "kos_assists") return double.IsNaN(k) || double.IsNaN(a) ? double.NaN : k + a;
                return double.NaN;
            };
            // AUTO = Timestream's numbers; CUSTOM = numbers the player typed for this hero (saved per hero on this PC)
            var modes = J.G(state, "profMode") as IDictionary<string, object>;
            bool custom = modes != null && modes.ContainsKey(hero.Id) && Convert.ToString(modes[hero.Id]) == "custom";
            var cust = J.G(J.G(state, "profCustom"), hero.Id) as IDictionary<string, object>;
            Func<string, Tuple<double, string>> autoVal = ty =>
            {
                double v = mine(ty); if (!double.IsNaN(v)) return Tuple.Create(v, "yours");
                v = J.N(avg, ty); if (!double.IsNaN(v)) return Tuple.Create(v, "average player");
                var same = (J.G(pc, "heroes") as IDictionary<string, object> ?? new Dictionary<string, object>())
                    .Where(kv => { var hh = Get(kv.Key); return hh != null && hh.Role == hero.Role && !double.IsNaN(J.N(J.G(kv.Value, "avg"), ty)); })
                    .Select(kv => J.N(J.G(kv.Value, "avg"), ty)).ToList();
                return same.Count > 0 ? Tuple.Create(same.Average(), "average " + hero.Role) : Tuple.Create(double.NaN, "");
            };
            Func<string, Tuple<double, string>> valOf = ty =>
            {
                if (custom && cust != null && cust.ContainsKey(ty)) { double cv = J.N(cust, ty); if (!double.IsNaN(cv) && cv >= 0) return Tuple.Create(cv, "your custom number"); }
                return autoVal(ty);
            };
            var used = new List<string>(); bool anyGeneric = false, anyMissing = false;
            Func<string, double> rate = rn =>
            {
                var chs = J.A(J.G(hp, "ranks"), rn).ToList();
                if (chs.Count == 0) { var known = ranks.Where(r => J.A(J.G(hp, "ranks"), r.N).Length > 0 && ranks.IndexOf(r) < ranks.FindIndex(x => x.N == rn)).LastOrDefault(); if (known != null) chs = J.A(J.G(hp, "ranks"), known.N).ToList(); }
                double sum = 0;
                foreach (var c in chs)
                {
                    var a = (c as IEnumerable).Cast<object>().ToList(); string ty = Convert.ToString(a[0]); double need = Convert.ToDouble(a[1]), rew = Convert.ToDouble(a[2]);
                    if (need <= 0) continue;
                    if (ty == "play") { sum += 10 * rew / need; continue; }
                    var vw = valOf(ty); double v = vw.Item1; string who = vw.Item2;
                    if (double.IsNaN(v)) { anyMissing = true; continue; }
                    if (who.StartsWith("average")) anyGeneric = true;
                    sum += v * rew / need;
                    string lab = (MissionLabel.ContainsKey(ty) ? MissionLabel[ty] : ty) + " (" + who + ": " + (v >= 100 ? Math.Round(v).ToString("N0") : v.ToString("0.#", CultureInfo.InvariantCulture)) + " per 10 min)";
                    if (!used.Contains(lab)) used.Add(lab);
                }
                return sum;
            };
            double needTotal = 0, minutes = 0; bool ok = hp != null;
            for (int lv = level; lv < goal.Min && ok; lv++)
            {
                var r = ranks.First(x => lv >= x.Min && lv <= x.Max);
                double need = r.Xp - (lv == level ? ptsNow : 0);
                double pp10 = rate(r.N);
                if (pp10 <= 0) { ok = false; break; }
                needTotal += need; minutes += need / pp10 * 10;
            }
            // 1.6.0: this player's own pace (build.py profLearn), once it is at least "medium" sure. With mission data it scales the
            // mission estimate by how you compare to it at the tier you were measured in; without, it is the whole estimate.
            var lp = J.G(J.G(J.G(D, "player"), "profLearn"), hero.Id.Length >= 4 ? hero.Id.Substring(0, 4) : hero.Id);
            double lpp = J.N(lp, "pp10"), lpLo = J.N(lp, "lo"), lpHi = J.N(lp, "hi"); string lpSure = J.S(lp, "sure");
            bool useLearn = !custom && lp != null && lpp > 0 && (lpSure == "medium" || lpSure == "high");
            double spreadLo = 0.9, spreadHi = 1.1;
            if (useLearn)
            {
                double atLv = J.N(lp, "lv"); var atR = ranks.FirstOrDefault(x => atLv >= x.Min && atLv <= x.Max);
                double mis = atR != null && hp != null && ok ? rate(atR.N) : 0;
                if (mis > 0) minutes /= Math.Max(0.33, Math.Min(3, lpp / mis));
                else
                {
                    needTotal = 0; minutes = 0; ok = true;
                    for (int lv = level; lv < goal.Min; lv++) { var r = ranks.First(x => lv >= x.Min && lv <= x.Max); double need = r.Xp - (lv == level ? ptsNow : 0); needTotal += need; minutes += need / lpp * 10; }
                }
                if (lpLo > 0 && lpHi >= lpLo) { spreadLo = Math.Min(0.9, lpp / lpHi); spreadHi = Math.Max(1.1, lpp / lpLo); }
            }
            int togo = goal.Min - level;
            double gameMinAuto = !double.IsNaN(J.N(gst, "g")) && J.N(gst, "g") > 0 && J.N(gst, "pt") > 0 ? J.N(gst, "pt") / 60 / J.N(gst, "g") : 10;
            double gameMin = gameMinAuto;
            if (custom && cust != null && cust.ContainsKey("gameMin")) { double gm = J.N(cust, "gameMin"); if (!double.IsNaN(gm) && gm >= 1) gameMin = gm; }
            // AUTO / CUSTOM tabs
            var mrow = U.Row(); mrow.Margin = new Thickness(0, 0, 0, 10);
            foreach (var m in new[] { "auto", "custom" })
            {
                bool on = (m == "custom") == custom; string mm = m;
                var tb = U.Slant(U.H(m == "auto" ? "AUTO" : "CUSTOM", 13, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(12, 3, 12, 3), -12);
                tb.Margin = new Thickness(0, 0, 6, 0);
                tb.ToolTip = m == "auto" ? "Timestream works it out from your games and the averages" : "Type your own numbers and the calculator does the rest";
                U.Click(tb, () => { var md = J.G(state, "profMode") as IDictionary<string, object>; if (md == null) { md = new Dictionary<string, object>(); state["profMode"] = md; } md[hero.Id] = mm; SaveState(); YouRedraw("stats"); });
                mrow.Children.Add(tb);
            }
            var mnote = U.T(custom ? "Your numbers per 10 minutes on " + hero.Name + ". Change any box, press Enter, and the time updates." : "Uses your own KOs, final hits and assists, and averages for the rest.", 12, P.Dim2);
            mnote.VerticalAlignment = VerticalAlignment.Center; mnote.Margin = new Thickness(6, 0, 0, 0); mrow.Children.Add(mnote);
            sp.Children.Add(mrow);
            if (custom && hp != null)
            {
                var types = new List<string>();
                foreach (var r in ranks) foreach (var c in J.A(J.G(hp, "ranks"), r.N)) { var ty0 = Convert.ToString(((c as IEnumerable).Cast<object>().First())); if (ty0 != "play" && !types.Contains(ty0)) types.Add(ty0); }
                types.Add("gameMin");
                var grid = U.Wrap(); grid.Margin = new Thickness(0, 0, 0, 10);
                string hidc = hero.Id;
                foreach (var ty in types)
                {
                    double autoV = ty == "gameMin" ? gameMinAuto : autoVal(ty).Item1;
                    double curV = cust != null && cust.ContainsKey(ty) && !double.IsNaN(J.N(cust, ty)) ? J.N(cust, ty) : autoV;
                    var box = new TextBox { Text = double.IsNaN(curV) ? "" : (curV >= 100 ? Math.Round(curV).ToString(CultureInfo.InvariantCulture) : Math.Round(curV, 1).ToString(CultureInfo.InvariantCulture)), Width = 90, FontSize = 13, Tag = "custom:" + ty };
                    string key = ty;
                    box.TextChanged += (o, e) =>
                    {
                        var cd = J.G(state, "profCustom") as IDictionary<string, object>; if (cd == null) { cd = new Dictionary<string, object>(); state["profCustom"] = cd; }
                        var hd0 = J.G(cd, hidc) as IDictionary<string, object>; if (hd0 == null) { hd0 = new Dictionary<string, object>(); cd[hidc] = hd0; }
                        double v; if (double.TryParse(box.Text.Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0) hd0[key] = v; else hd0.Remove(key);
                        SaveState();
                    };
                    Action redrawC = () => { if (OnYou && statsHero == hidc) YouRedraw("stats"); };
                    box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { redrawC(); e.Handled = true; } };
                    box.LostFocus += (o, e) => Dispatcher.BeginInvoke(redrawC, DispatcherPriority.Background);
                    string label = ty == "gameMin" ? "MINUTES A GAME" : (MissionLabel.ContainsKey(ty) ? MissionLabel[ty] : ty).ToUpperInvariant() + " / 10 MIN";
                    var cell = U.Col(U.T(label, 10.5, P.Dim, FontWeights.Bold), U.Field(box), U.T(double.IsNaN(autoV) ? "auto: no data" : "auto: " + (autoV >= 100 ? Math.Round(autoV).ToString("N0") : autoV.ToString("0.#", CultureInfo.InvariantCulture)), 10.5, P.Dim2));
                    cell.Margin = new Thickness(0, 0, 14, 6);
                    grid.Children.Add(cell);
                }
                var reset = U.Button("Back to auto numbers", () => { var cd = J.G(state, "profCustom") as IDictionary<string, object>; if (cd != null) cd.Remove(hidc); SaveState(); YouRedraw("stats"); });
                reset.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(reset);
                sp.Children.Add(grid);
            }
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 3) };
            tiles.Children.Add(LinkTile("Open this hero's page", () => SelectHero(hero.Id), Tile("NOW", "LV " + level, ProfColor(tierName), tierName + (ptsNow > 0 ? " · " + ptsNow + " / " + cur.Xp : ""), (double)level / 70, P.G(0, "#E9BE62", "#C9973F"))));
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("TO " + goal.N.ToUpperInvariant(), needTotal.ToString("N0"), P.Yellow, togo + " level" + (togo == 1 ? "" : "s") + " · points needed", 0, P.HotV)));
            if (ok && minutes > 0)
            {
                double h = minutes / 60, games = Math.Ceiling(minutes / gameMin); lastProfMinutes = minutes;
                string hs = h >= 10 ? Math.Round(h).ToString() : h.ToString("0.#", CultureInfo.InvariantCulture);
                double hLo = h * spreadLo, hHi = h * spreadHi;
                string range = (hLo >= 10 ? Math.Round(hLo).ToString() : hLo.ToString("0.#", CultureInfo.InvariantCulture)) + "–" + (hHi >= 10 ? Math.Round(hHi).ToString() : hHi.ToString("0.#", CultureInfo.InvariantCulture)) + " h";
                tiles.Children.Add(LinkTile("Open this hero's page", () => SelectHero(hero.Id), Tile("TIME ON " + hero.Name.ToUpperInvariant(), "≈ " + hs + " h", P.Green, "about " + games.ToString("N0") + " games (" + range + ")", 0, P.Green)));
            }
            else tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("TIME", "—", P.Dim, "no mission data for this hero yet", 0, P.Dim)));
            sp.Children.Add(tiles);
            if (ok && minutes > 0)   // 1.6.2: the same time in days, at how much you've played this hero lately (build.py hero_pace)
            {
                string eta = ProfDaysText(minutes, J.G(J.G(J.G(D, "player"), "heroPace"), hero.Id.Length >= 4 ? hero.Id.Substring(0, 4) : hero.Id), hero.Name);
                if (eta != "") { var et = U.T(eta, 12, P.Text); et.Tag = "prof:eta"; et.TextWrapping = TextWrapping.Wrap; et.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(et); }
            }
            // how it was worked out
            if (ok && hp != null)
            {
                var how = "Points come from the game's repeatable proficiency missions in Quick Play and Competitive: time played" + (used.Count > 0 ? ", " + string.Join(", ", used) : "") + ". "
                    + (st == null ? "You haven't played enough " + hero.Name + " yet (20+ minutes) for your own KOs and assists to count, so this uses the average player. " : "Your numbers are from your ranked and quick play games together. ")
                    + (anyGeneric ? "RivalsVision doesn't split damage, healing or blocked damage by hero, so those use the average player's numbers. " : "")
                    + (anyMissing ? "A mission for this hero has no numbers yet, so the time is on the long side. " : "")
                    + "Arcade's daily missions aren't counted.";
                var ht = U.T(how, 12, P.Dim); ht.TextWrapping = TextWrapping.Wrap; ht.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(ht);
            }
            if (!custom)
            {
                var sure = U.T(ProfSureText(lp, hero.Name, useLearn), 12, useLearn ? P.Text : P.Dim); sure.Tag = "prof:sure";
                sure.TextWrapping = TextWrapping.Wrap; sure.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(sure);
            }
            double gpl = J.N(pace, "gpl");
            if (lp == null && !double.IsNaN(gpl) && gpl > 0)
            {
                var pt = U.T("Check: since " + J.S(pace, "since") + " Timestream has seen you gain " + J.S(pace, "levels") + " level(s) on " + hero.Name + " at about " + gpl.ToString("0.#", CultureInfo.InvariantCulture) + " games a level.", 12, P.Dim);
                pt.TextWrapping = TextWrapping.Wrap; pt.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(pt);
            }
            var cr = U.Row(U.T("Mission data: MR Proficiency Calculator (open source)  ", 11, P.Dim2), U.Button("MR-Calculator ↗", () => Open("https://mr-calculator.github.io/heroes/")));
            cr.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(cr);
            return sp;
        }

        static Brush ProfColor(string t)
        {
            switch (t)
            {
                case "Champion": case "Guardian": case "Elite": return P.B("#F2636F");
                case "Warrior": case "Colonel": return P.B("#F0934E");
                case "Count": return P.B("#F1D08A");
                case "Lord": return P.B("#E9A34E");
                case "Centurion": return P.B("#C9A65A");
                case "Captain": return P.B("#4CCB92");
                case "Knight": return P.B("#6AA8F7");
                default: return P.B("#9A9EA8");
            }
        }
    }
}
