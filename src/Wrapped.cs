// Timestream - Season Wrapped (roadmap step 7), 1.6.0.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// The season being played, told from the games Timestream saved (build.py season_wrapped -> player.wrapped): games and wins,
// time played, best streak, MVP/SVP, top heroes, best hero by Impact Score, Impact by week, the best game, the best and hardest
// map, and the replay codes you saved this season (data\replays.json). Shown on STATS, under the Impact Score card; foldable.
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
        static string WrDate(double t)
        {
            if (double.IsNaN(t) || t <= 0) return "";
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture);
        }

        UIElement SeasonWrappedCard(object w)
        {
            if (w == null) return null;
            var sp = new StackPanel();
            double g = J.N(w, "g"), wins = J.N(w, "w"), losses = J.N(w, "l"), wr = J.N(w, "wr"), hrs = J.N(w, "h");
            Func<double, string> n0 = v => double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
            Func<double, string> games = v => n0(v) + (Math.Round(v) == 1 ? " game" : " games");
            var intro = U.T(WrDate(J.N(w, "from")) + " to " + WrDate(J.N(w, "to")) + " · Quick Play + Competitive games Timestream saved", 12, P.Dim);
            intro.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(intro);
            { var cb = U.Button("Show it as cards", () => OpenSeasonCards206(w)); cb.Tag = "wrapped:cards"; cb.HorizontalAlignment = HorizontalAlignment.Left; cb.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(cb); }

            // headline numbers
            var md = J.G(w, "modes");
            string modes = "Quick Play " + n0(J.N(J.G(md, "Quick Play"), "g")) + " · Competitive " + n0(J.N(J.G(md, "Competitive"), "g"));
            var st = J.G(w, "streak");
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("GAMES", n0(g), P.Text, n0(wins) + " won · " + n0(losses) + " lost · " + (double.IsNaN(wr) ? "—" : wr.ToString("0.#", CultureInfo.InvariantCulture) + "%"), double.IsNaN(wr) ? 0 : wr / 100, wr >= 50 ? (Brush)P.Green : P.Red)));
            tiles.Children.Add(LinkTile("Open Proficiency: hours per hero", () => Show("prof"), Tile("TIME PLAYED", hrs.ToString("0.#", CultureInfo.InvariantCulture) + " h", P.Text, modes, double.NaN, null)));
            tiles.Children.Add(LinkTile("Open Ranked: streaks and how you play after a losing run", () => ShowAt("plan", "mine:tilt"), Tile("BEST STREAK", n0(J.N(st, "w")) + " wins", P.Green, J.N(st, "w") > 0 ? "in a row, ended " + WrDate(J.N(st, "wAt")) + " · worst: " + n0(J.N(st, "l")) + " losses" : "", double.NaN, null)));
            tiles.Children.Add(LinkTile("Open Matches: your games one by one", () => Show("match"), Tile("MVP / SVP", n0(J.N(w, "mvp")), P.Text, "games you were voted best on your team", double.NaN, null)));
            sp.Children.Add(tiles);

            var cols = U.Cols(1, 1); cols.Margin = new Thickness(0, 12, 0, 0);
            // left: heroes
            var left = new StackPanel { Margin = new Thickness(0, 0, 18, 0) };
            left.Children.Add(U.H("YOUR TOP HEROES", 12, P.Dim));
            foreach (var e in J.A(w, "heroes"))
            {
                var h = Get(J.S(e, "id")); if (h == null) continue;
                double ie = J.N(e, "ie");
                double eq = J.N(e, "q"), er = J.N(e, "r");
                var line = U.T(games(J.N(e, "g")) + (double.IsNaN(eq) || double.IsNaN(er) ? "" : " (" + n0(eq) + " QP + " + n0(er) + " ranked)") + " · " + J.N(e, "h").ToString("0.#", CultureInfo.InvariantCulture) + " h · " + n0(J.N(e, "wr")) + "% won" + (double.IsNaN(ie) ? "" : " · Impact " + n0(ie)), 12, P.Dim);
                var row = U.Row(U.Avatar(h, 30), U.Col(U.T(h.Name, 14, P.Text, FontWeights.SemiBold), line));
                U.Kid<FrameworkElement>(row, 1, k => k.Margin = new Thickness(8, 0, 0, 0)); row.Margin = new Thickness(0, 6, 0, 0);
                left.Children.Add(row);
            }
            var best = J.G(w, "best"); var bh = best == null ? null : Get(J.S(best, "id"));
            if (bh != null)
            {
                var bt = U.T("Best by Impact Score: " + bh.Name + ", " + n0(J.N(best, "ie")) + " on average over " + games(J.N(best, "ieN")) + ".", 12.5, IeBrush(J.N(best, "ie")));
                bt.TextWrapping = TextWrapping.Wrap; bt.Margin = new Thickness(0, 10, 0, 0); left.Children.Add(bt);
            }
            var top = J.G(w, "top"); var th = top == null ? null : Get(J.S(top, "h"));
            if (th != null)
            {
                var tt = U.T("Best game: " + n0(J.N(top, "s")) + " Impact on " + th.Name + (J.S(top, "map") != "" ? " at " + J.S(top, "map") : "") + ", " + n0(J.N(top, "k")) + " / " + n0(J.N(top, "d")) + " / " + n0(J.N(top, "a")) + ", " + J.S(top, "mode") + ", " + WrDate(J.N(top, "t")) + (J.S(top, "win") == "True" ? " (won)" : "") + ".", 12.5, P.Text);
                tt.TextWrapping = TextWrapping.Wrap; tt.Margin = new Thickness(0, 4, 0, 0); left.Children.Add(tt);
                // REVIEW-1.6 CBI 7: with a replay code saved, the best game opens on MATCH (its scoreboard and code)
                string bid = J.S(top, "id");
                if (bid != "" && CodeFor(bid) != "") { tt.Tag = "wrapped:best-open"; Link(tt, "Open this game in Matches (replay code " + CodeFor(bid) + ")", () => { Show("match"); LoadBoard(bid, true); }); }
                else tt.ToolTip = "Save this game's replay code in Matches and this line opens it.";
            }
            cols.Children.Add(U.At(left, 0));

            // right: impact by week, maps, bookmarks
            var right = new StackPanel();
            var weeks = J.A(w, "weeks");
            if (weeks.Length > 0)
            {
                var wh = U.H("IMPACT SCORE BY WEEK", 12, P.Dim); wh.Margin = new Thickness(0, narrow ? 14 : 0, 0, 0); right.Children.Add(wh);   // stacked at 860: space it from the heroes above
                foreach (var wk in weeks)
                {
                    double s = J.N(wk, "s");
                    var lab = U.T("Week of " + J.S(wk, "wk"), 12, P.Dim); lab.Width = 110;
                    var bar = U.Bar(double.IsNaN(s) ? 0 : Math.Max(0, Math.Min(1, s / 100)), IeBar(double.IsNaN(s) ? 50 : s), 6); bar.Width = narrow ? 120 : 200; bar.VerticalAlignment = VerticalAlignment.Center;
                    var val = U.T("  " + n0(s) + "  (" + games(J.N(wk, "g")) + ")", 12, IeBrush(s));
                    var r = U.Row(lab, bar, val); r.Margin = new Thickness(0, 5, 0, 0); right.Children.Add(r);
                }
            }
            var mb = J.G(w, "mapBest"); var mw = J.G(w, "mapWorst");
            if (mb != null || mw != null)
            {
                var mh = U.H("MAPS", 12, P.Dim); mh.Margin = new Thickness(0, 12, 0, 0); right.Children.Add(mh);
                if (mb != null) right.Children.Add(U.T("Best: " + J.S(mb, "n") + ", " + n0(J.N(mb, "wr")) + "% won (" + games(J.N(mb, "g")) + ")", 12.5, P.Green));
                if (mw != null) right.Children.Add(U.T("Hardest: " + J.S(mw, "n") + ", " + n0(J.N(mw, "wr")) + "% won (" + games(J.N(mw, "g")) + ")", 12.5, P.Red));
            }
            // replay codes you saved this season, by tag
            double from = J.N(w, "from");
            var saved = ReplaySaved.Values.Where(v => J.N(v, "t") >= from).ToList();
            var bk = U.H("SAVED REPLAYS", 12, P.Dim); bk.Margin = new Thickness(0, 12, 0, 0); right.Children.Add(bk);
            if (saved.Count == 0) right.Children.Add(U.T("None this season. Press ☆ Save on a game in Matches to keep it here.", 12.5, P.Dim));
            else
            {
                var tags = saved.SelectMany(v => J.A(v, "tags").Select(o => Convert.ToString(o))).GroupBy(x => x).OrderByDescending(x => x.Count()).Take(4).Select(x => x.Key + " " + x.Count()).ToList();
                var bt = U.T(saved.Count + " saved" + (tags.Count > 0 ? " · " + string.Join(" · ", tags) : ""), 12.5, P.Text); bt.TextWrapping = TextWrapping.Wrap; right.Children.Add(bt);
            }
            cols.Children.Add(U.At(right, 1));
            sp.Children.Add(R(cols));
            sp.Children.Add(SrcLine("Timestream, from your saved games this season; Impact Scores are Timestream's own (see the Impact Score card)"));
            var card = FoldCard("wrapped", "Season Wrapped · " + J.S(w, "season"), P.G(90, "#4CCB92", "#4CCB92"), sp);
            card.Tag = "wrapped:card";
            return card;
        }
    }
}
