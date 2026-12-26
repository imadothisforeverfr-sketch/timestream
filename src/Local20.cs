// Timestream 2.0 local-first overhaul (user GO 2026-12-18). Local data only: no scraping, no unofficial NetEase endpoints, no Overwolf;
// ImpactEngine, RankedImpact and subroles.json are only read.
// - RANKED PLAN without the old profile page's replay review: no area rating, no RV +/- rows. Tiles, WHY YOU DIED, STRENGTHS, the briefing
//   come from your local grades (build.py local_grades: your role in your own lobbies + your own usual), Tilt Guard and the death causes
//   you tagged; what has no local source says "Not captured locally".
// - RANKED READ: one line the RANK SCORE trend, the streak / Tilt Guard banner and the Hidden MMR card all agree with.
// - COACH'S READ as a 2-zone board (verdict, copy, timeline, 2D map on top; balanced cards below).
// - 2D MAP REPLAY: your map's layout (normalized 0..1), your map markers, your timed markers; a dot only where YOU pinned a marker on
//   the map or a collector file gave your own position. Otherwise "Position tracks: Not captured locally". Never other players.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Line = System.Windows.Shapes.Line;
using Polyline = System.Windows.Shapes.Polyline;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal const string NeedsCapture = "Not captured locally";   // 2.0.1: no nudge toward an outside collector
        internal const string NoTracks = "Where you were: not captured locally";
        static double NZ(double v) { return double.IsNaN(v) ? 0 : v; }

        // ------------------------------------------------------------ RANKED READ (trend + streak + tilt + MMR in one voice)
        internal class RankedRead { public string Head = "", Why = "", Tilt = ""; public bool Down, Losing, Warn; }
        internal static RankedRead BuildRankedRead(object mi)
        {
            var r = new RankedRead(); if (mi == null) return r;
            var tr = RankTrend(mi); var m = J.G(mi, "mmr"); var st = J.G(mi, "rankedStreak"); var tl = J.G(J.G(mi, "tilt"), "ranked");
            int sn = (int)NZ(J.N(st, "n")); bool sw = J.S(st, "win") == "True";
            r.Down = tr.State == "down"; r.Losing = !sw && sn >= 2; r.Warn = J.S(tl, "warn") == "True";
            var parts = new List<string>();
            parts.Add(tr.State == "few" ? "Not enough ranked games for a trend yet" : RankTrendText(tr));
            if (sn >= 2) parts.Add((sw ? "won " : "lost ") + sn + " in a row");
            // 2.0.4: the local SR estimate is calibration only; it sits under YOUR RANK, not in this headline
            r.Head = string.Join(" · ", parts);
            string lean = J.S(m, "lean");
            if (m == null) r.Why = "";
            else if (lean == "above" && (r.Down || r.Losing))
                r.Why = "Your wins still pay more than your losses cost, so the estimate leans above your rank, but " + (r.Down && r.Losing ? "your trend is down and you've lost " + sn + " in a row" : r.Down ? "your trend is down" : "you've lost " + sn + " in a row") + ": treat that lean as weak until that turns.";
            else if (lean == "below" && tr.State == "up") r.Why = "Your trend is up, but losses still cost more than wins pay: the estimate stays below your rank until wins pay more.";
            else r.Why = "The trend, the streak and the local rating estimate point the same way.";
            if (r.Warn || r.Losing) r.Tilt = "Tilt Guard: after 2 ranked losses in a row, take 10 minutes before the next ranked game.";
            return r;
        }
        // the MMR card's lean line with the same rule: never "keep playing" during a slide
        internal static string MmrLeanTextFor(object m, object mi)
        {
            string t = MmrLeanText(m); var rr = BuildRankedRead(mi);
            if (J.S(m, "lean") == "above" && (rr.Down || rr.Losing)) t = t.Replace(" Keep playing: your rank tends to catch up with your local SR estimate.", " " + rr.Why);
            return t;
        }
        FrameworkElement RankedReadCard(object mi)
        {
            var rr = BuildRankedRead(mi); var s = new StackPanel();
            s.Children.Add(U.Section("Ranked read"));   // 2.1: your rank itself is in the page header, once
            var h = U.T(rr.Head, 15, rr.Down || rr.Losing ? (Brush)P.Orange : P.Text, FontWeights.SemiBold); h.TextWrapping = TextWrapping.Wrap; h.Tag = "plan:ranked-read:head"; s.Children.Add(h);
            if (rr.Why != "") { var w = U.T(rr.Why, 12.5, P.Dim); w.TextWrapping = TextWrapping.Wrap; w.Margin = new Thickness(0, 3, 0, 0); w.Tag = "plan:ranked-read:why"; s.Children.Add(w); }
            if (rr.Tilt != "") { var t = U.T(rr.Tilt, 12.5, P.Yellow, FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); t.Tag = "plan:ranked-read:tilt"; s.Children.Add(t); }
            s.Children.Add(SrcLine("the trend covers the same games as the rank score chart (" + (J.S(mi, "rankScope") != "" ? J.S(mi, "rankScope") : "ranked") + "); the streak and Tilt Guard count ranked games only; the local rating estimate uses the saved ranked games that still count toward your rank"));
            var c = U.Card(s); c.Tag = "plan:ranked-read"; return c;
        }

        // ------------------------------------------------------------ RANKED PLAN body, local only
        static readonly Dictionary<string, string> AreaDirective = new Dictionary<string, string> {
            { "aim", "Aim: fight at the range your hero hits best; skip long-range shots that rarely land." },
            { "target", "Target priority: hit the player your team is already on, and the squishies before the tank in front." },
            { "fights", "Fight contribution: be in range when your team engages; arrive with them, not after." },
            { "utility", "Abilities and utility: spend a cooldown in every fight, and keep one escape for the way out." },
            { "pos", "Positioning: stand where your healer can see you, with cover to back off to." },
            { "surv", "Survival: back off at half health and let your tank take the first contact." } };
        int localUltMarks, localDeathMarks;
        void CountLocalMarks()
        {
            localUltMarks = 0; localDeathMarks = 0;
            var all = ReplaySaved as IDictionary<string, object>; if (all == null) return;
            foreach (var e in all.Values) foreach (var m in J.A(e, "marks")) { string k = MarkKindOf(m); if (k == "ult") localUltMarks++; if (k == "death") localDeathMarks++; }
        }
        internal static List<object> LocalAreas(object p)
        {
            return J.A(J.G(p, "grades"), "areas").Where(a => J.S(a, "k") != "ults" && J.S(a, "src") == "local" &&   // Ultimates has its own rule, so it can't be ranked against the rest
                !double.IsNaN(J.N(a, "score"))).ToList();
        }
        void LocalPlanBody(StackPanel sp, object p, object mi)
        {
            var dt = J.G(mi, "deaths"); double tagged = NZ(J.N(dt, "n"));
            var causes = J.A(dt, "causes");
            double traded = causes.Where(c => J.S(c, "k") == "dc_traded").Sum(c => NZ(J.N(c, "c")));
            CountLocalMarks();
            var tl = J.G(J.G(mi, "tilt"), "ranked"); var st = J.G(mi, "rankedStreak"); bool warn = J.S(tl, "warn") == "True";
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) }; tiles.Tag = "plan:tiles:local";
            Action<string, Border, string> tile = (tip, b, tag) => { var lt = LinkTile(tip, () => Show("match"), b); lt.Tag = tag; tiles.Children.Add(lt); };
            FirstTiles303(tile);   // 3.0.3: the real first kill of each fight, Competitive only
            if (tagged > 0) tile("From the death causes you tagged (traded deaths don't count as avoidable)", tagged > 0 ? Tile("AVOIDABLE DEATHS", (tagged - traded).ToString(CultureInfo.InvariantCulture), P.Red, "of " + tagged + " deaths you tagged", (tagged - traded) / tagged, P.G(0, "#C84A62", "#F2636F"))
                : Tile("AVOIDABLE DEATHS", "—", P.Dim2, NeedsCapture, double.NaN, null), "plan:tile:avoidable");
            UltTile303(tile);
            int sn = (int)NZ(J.N(st, "n")); bool sw = J.S(st, "win") == "True";
            tile("Tilt Guard on your ranked games", Tile("TILT GUARD", warn || (!sw && sn >= 2) ? "PAUSE" : "OK", warn || (!sw && sn >= 2) ? (Brush)P.Orange : P.Green, sn >= 2 ? (sw ? "won " : "lost ") + sn + " ranked in a row" : "no ranked streak", double.NaN, null), "plan:tile:tilt");
            if (!narrow) tiles.Columns = Math.Max(1, tiles.Children.Count);   // 2.1: a tile with nothing in it isn't drawn
            sp.Children.Add(tiles);

            // briefing (local) + why you died (your tags) + ranked heroes
            var areas = LocalAreas(p);
            // 3.0.3: two columns that each fill up on their own: a short card no longer leaves a hole next to a long one
            var two = U.Cols(3, 2); var lc303 = new StackPanel(); var rc303 = new StackPanel(); two.Children.Add(U.At(lc303, 0)); two.Children.Add(U.At(rc303, 1));
            var cl = new StackPanel(); cl.Tag = "plan:briefing:local";
            cl.Children.Add(U.Section("Gameplay briefing"));
            cl.Children.Add(InfoLine("From your own saved games: how you compare with your role in your own lobbies and with your own usual, losing runs, and the death causes you tagged.", "ⓘ where this comes from · weakest first", new Thickness(0, 0, 0, 8)));
            int n = 0;
            Action<string, string, Brush> directive = (badge, text, b) =>
            {
                n++;
                var row = U.Cols(-30, 1); row.Margin = new Thickness(0, 3, 0, 5); row.Tag = "plan:directive";
                row.Children.Add(U.At(U.H(n + ".", 16, b), 0));
                var col = new StackPanel();
                if (badge != "") { var bd = U.T(badge, 10.5, b, FontWeights.Bold); col.Children.Add(bd); }
                var tx = U.T(text, 13.5, P.Text); tx.TextWrapping = TextWrapping.Wrap; col.Children.Add(tx);
                row.Children.Add(U.At(col, 1)); cl.Children.Add(row);
            };
            if (warn || (!sw && sn >= 2)) directive("TILT GUARD", "After 2 ranked losses in a row, take 10 minutes before the next ranked game.", P.Orange);
            foreach (var a in areas.OrderBy(a => J.N(a, "score")).Where(a => J.N(a, "score") < 55).Take(3))
            {
                string dtx; if (!AreaDirective.TryGetValue(J.S(a, "k"), out dtx)) dtx = J.S(a, "l") + ": your weakest area right now.";
                directive((n == 0 || (n == 1 && (warn || (!sw && sn >= 2))) ? "FIX FIRST · " : "") + J.S(a, "l").ToUpperInvariant() + " · " + J.S(a, "grade") + " (" + J.S(a, "score") + "/100 · " + SampleLabel(J.N(a, "n")) + ")", dtx, J.N(a, "score") < 35 ? (Brush)P.Red : P.Yellow);
            }
            string top = J.S(dt, "top"); string dtip;
            if (top != "" && DeathTips.TryGetValue(top, out dtip)) directive("YOUR MOST COMMON TAGGED DEATH · " + MomentLabel(top).Replace("Death: ", "").ToUpperInvariant(), dtip, P.Red);
            if (n == 0)
            {
                var none = U.T(areas.Count == 0 ? "This needs 5 saved games with damage and healing. Add a replay file, or read the scoreboard after a game." : "Nothing stands out as weak, and no losing run. Keep doing what you do.", 13, areas.Count == 0 ? P.Yellow : P.Green);
                none.TextWrapping = TextWrapping.Wrap; none.Tag = "plan:briefing:none"; cl.Children.Add(none);
            }
            lc303.Children.Add(U.Card(cl));

            var dc = new StackPanel(); dc.Tag = "plan:why";
            dc.Children.Add(U.Section("Why you died", P.G(90, "#E0A046", "#C84A62")));
            if (causes.Length == 0)
            {
                var e = U.T("No death causes yet. Add a note with ⏱ on a game and pick why you died: the causes show here.", 13, P.Dim);
                e.TextWrapping = TextWrapping.Wrap; e.Tag = "plan:why:empty"; dc.Children.Add(e);
            }
            else
            {
                double mx = causes.Max(c => NZ(J.N(c, "c"))); if (mx <= 0) mx = 1;
                foreach (var c in causes.Take(6))
                {
                    dc.Children.Add(U.Row(U.H(J.S(c, "c"), 20, P.Red), U.T("   " + MomentLabel(J.S(c, "k")).Replace("Death: ", ""), 13.5, P.Text), U.T("  " + J.S(c, "pct") + "%", 12, P.Dim)));
                    dc.Children.Add(U.Bar(NZ(J.N(c, "c")) / mx, P.G(0, "#C84A62", "#F2636F"), 6));
                }
                var src0 = U.T("From " + J.S(dt, "n") + " deaths you tagged in " + J.S(dt, "g") + " games.", 11.5, P.Dim2); src0.Margin = new Thickness(0, 4, 0, 0); dc.Children.Add(src0);
            }
            var hs = U.Section("Ranked heroes"); ((FrameworkElement)hs).Margin = new Thickness(0, 18, 0, 8); dc.Children.Add(hs);
            foreach (var h in J.A(p, "heroes").Where(x => J.N(x, "g") > 0).Take(8))
            {
                double gms = J.N(h, "g"), w = J.N(h, "w"); double wr = gms > 0 ? 100 * w / gms : 0;
                var hero = heroes.FirstOrDefault(x => string.Equals(x.Name, J.S(h, "n"), StringComparison.OrdinalIgnoreCase));
                var row = U.Cols(-36, 1, -170);
                if (hero != null) row.Children.Add(U.At(U.Avatar(hero, 28), 0));
                bool few = gms < 3;
                var nm = U.Col(U.T(hero != null ? hero.Name : J.S(h, "n"), 13.5, few ? P.Dim : P.Text, FontWeights.SemiBold), U.Bar(few ? 0 : wr / 100, wr >= 52 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), 5));
                nm.Margin = new Thickness(8, 0, 10, 0); row.Children.Add(U.At(nm, 1));
                var wt = U.T(gms + (gms == 1 ? " game  " : " games  ") + (few ? "too few to say" : Math.Round(wr) + "% won"), 12.5, few ? P.Dim2 : wr >= 52 ? P.Green : wr < 48 ? P.Red : P.Dim, FontWeights.SemiBold);
                if (few) { wt.ToolTip = "Win rate shows from 3 ranked games on this hero."; wt.Tag = "plan:hero-few"; }
                row.Children.Add(U.At(wt, 2)); row.Margin = new Thickness(0, 3, 0, 3); dc.Children.Add(row);
            }
            rc303.Children.Add(U.Card(dc));

            // strengths / what's losing games from your local areas; one card for what has no local source
            var sw3 = U.Cols(1, 1);
            Func<string, IEnumerable<object>, bool, string, FrameworkElement> areaCard = (title, list, good, empty) =>
            {
                var s = new StackPanel(); s.Tag = good ? "plan:strengths" : "plan:losing";
                s.Children.Add(U.Section(title, good ? P.G(90, "#4CCB92", "#38A877") : P.G(90, "#E0A046", "#C84A62")));
                var l = list.ToList();
                if (l.Count == 0) { var e = U.T(areas.Count == 0 ? NeedsCapture + ": needs 5 saved games with a full stat line." : empty, 13, P.Dim); e.TextWrapping = TextWrapping.Wrap; s.Children.Add(e); }
                foreach (var a in l)
                {
                    double sc = J.N(a, "score");
                    s.Children.Add(U.Row(U.H(J.S(a, "grade"), 18, good ? P.Green : P.Red), U.T("   " + J.S(a, "l"), 13.5, P.Text, FontWeights.SemiBold), U.T("   " + sc + "/100 · " + SampleLabel(J.N(a, "n")), 12, P.Dim)));
                    s.Children.Add(U.Bar(sc / 100, good ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), 5));
                    s.Children.Add(new Border { Height = 6 });
                }
                return U.Card(s);
            };
            sw3.Children.Add(U.At(areaCard("Strengths", areas.Where(a => J.N(a, "score") >= 60).OrderByDescending(a => J.N(a, "score")).Take(3), true, "No area at B or better yet."), 0));
            sw3.Children.Add(U.At(areaCard("What's losing games", areas.Where(a => J.N(a, "score") < 45).OrderBy(a => J.N(a, "score")).Take(3), false, "No area under C: nothing is clearly losing games."), 1));
            var nc = NotOnThisPcCard(tagged);
            lc303.Children.Add(R(sw3)); rc303.Children.Add(nc);
            var gc = Safe("grades", () => GradesCard()); var dc2 = Safe("drill", () => DrillCard());
            if (gc != null) lc303.Children.Add(gc); if (dc2 != null) rc303.Children.Add(dc2);
            FoldSections(lc303, "plan", 0); FoldSections(rc303, "plan", 0); var cols303 = R(two); cols303.Tag = "plan:cols"; sp.Children.Add(cols303);
        }

        // ------------------------------------------------------------ COACH'S READ, 2-zone board
        Border Zone(FrameworkElement child, string tag)
        {
            return new Border { Child = child, Background = P.B("#FFFFFF", 0.03), BorderBrush = P.B("#FFFFFF", 0.07), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 0, 0, 8), Tag = tag };
        }

        // ------------------------------------------------------------ 2D MAP REPLAY
        internal int mapFight;            // 0 = all fights
        internal double mapScrub = -1;    // seconds; -1 = whole game
        internal string mapPinFor = "";   // "<game id>|<mark index>" waiting for a click on the map
        System.Windows.Threading.DispatcherTimer mapPlay;

        // a map's layout in normalized space: lanes / routes (polylines) and points, from map-markers.json and your my-markers.json
        internal class MapLayout
        {
            public string Slug = "", Name = "", Source = "", Space = "picture", Note = "", Mode = ""; public double Aspect = 0.6; public string Picture; public int Unplaced;
            public double[] FromPicture, Minimap;   // pack calibration: picture → layout [sx, sy, ox, oy]; minimap crop [x0, y0, x1, y1] in the layout
            public List<double[]> Lines = new List<double[]>(); public List<string> LineKinds = new List<string>(); public List<Tuple<string, double, double>> Points = new List<Tuple<string, double, double>>();
        }
        static Brush LineBrush(string k) { return k == "m" ? P.B("#E9BE62", 0.55) : k == "f" ? P.B("#A0A4AE", 0.45) : k == "o" ? P.B("#4CCB92", 0.6) : k == "r" ? P.B("#F2636F", 0.5) : k == "b" ? P.B("#6AA8F7", 0.5) : P.B("#FFFFFF", 0.3); }

        FrameworkElement MapReplay(string id, LocalTimelineRecord rec)
        {
            var s = new StackPanel { Tag = "coach:map2d", Margin = new Thickness(0, 8, 0, 0) };
            D_ = D; var rounds = MapRounds(rec.Map).Select(x => x.Item1.Replace(" (arcade layout)", "")).ToList(); string rd303 = RoundShown303(id, rec, rounds); var L = rd303 == "" ? ResolveMapLayout(rec.Map) : RoundLayout303(rd303);
            var evs = rec.Events.Where(e => e.At >= 0).OrderBy(e => e.At).ToList();
            var fights = MarkerSequence(rec);
            if (mapFight > fights.Count) mapFight = 0;
            double dur = !double.IsNaN(rec.DurationSec) && rec.DurationSec > 0 ? rec.DurationSec : evs.Count > 0 ? evs.Last().At + 30 : 600;
            // header: title, fight filter
            var head = U.Wrap();
            var ht = U.T("2D MAP REPLAY" + (L.Name != "" ? " · " + L.Name : ""), 11, P.Dim2, FontWeights.Bold); ht.VerticalAlignment = VerticalAlignment.Center; ht.Margin = new Thickness(0, 0, 10, 0); head.Children.Add(ht);
            Action<int, string> fchip = (n, label) =>
            {
                var c = U.SubTab(label, mapFight == n, () => { mapFight = n; mapScrub = n == 0 ? -1 : fights[n - 1].End; RenderLive(); }, 10.5);
                c.Tag = "coach:map2d:fight:" + n; c.Margin = new Thickness(0, 0, 4, 2); head.Children.Add(c);
            };
            fchip(0, "ALL");
            for (int i = 0; i < fights.Count && i < 10; i++) fchip(i + 1, "F" + (i + 1));
            s.Children.Add(head);
            if (rounds.Count > 0)
            {   // 3.0.3: a Domination map has a picture for each round
                var rw = U.Wrap(); rw.Tag = "coach:map2d:rounds"; foreach (var r in new[] { "" }.Concat(rounds)) { string rr = r; var c = U.SubTab(r == "" ? "Whole match" : r, rd303 == r, () => { mapRound303 = id + "|" + rr; RenderLive(); }, 10.5); c.Tag = "coach:map2d:round:" + r; c.Margin = new Thickness(0, 2, 4, 2); rw.Children.Add(c); } s.Children.Add(rw);
            }

            // the canvas: 1000 wide, height by the layout's aspect; a Viewbox scales it to any width
            double W = 1000, H = Math.Round(1000 * L.Aspect);
            var cv = new Canvas { Width = W, Height = H, Background = P.B("#0E1020"), ClipToBounds = true, Tag = "coach:map2d:canvas" };
            BitmapSourceSafe(cv, L.Picture, W, H);
            if (L.Picture == null)
            {   // schematic: a quiet grid so an unmapped map still reads as a map
                for (int i = 1; i < 10; i++)
                {
                    cv.Children.Add(new Line { X1 = W * i / 10, X2 = W * i / 10, Y1 = 0, Y2 = H, Stroke = P.B("#FFFFFF", 0.04), StrokeThickness = 1 });
                    cv.Children.Add(new Line { X1 = 0, X2 = W, Y1 = H * i / 10, Y2 = H * i / 10, Stroke = P.B("#FFFFFF", 0.04), StrokeThickness = 1 });
                }
            }
            for (int i = 0; i < L.Lines.Count; i++)
            {
                var pl = new Polyline { Stroke = LineBrush(L.LineKinds[i]), StrokeThickness = L.LineKinds[i] == "m" ? 6 : 4, StrokeLineJoin = PenLineJoin.Round, Tag = "coach:map2d:lane" };
                var a = L.Lines[i]; for (int j = 0; j + 1 < a.Length; j += 2) pl.Points.Add(new Point(a[j] * W, a[j + 1] * H));
                cv.Children.Add(pl);
            }
            foreach (var pt in L.Points)
            {
                var d = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = P.B("#181B20", 0.9), BorderBrush = P.B("#FFFFFF", 0.35), BorderThickness = new Thickness(1.5), Tag = "coach:map2d:point",
                    Child = new TextBlock { Text = pt.Item1.Length > 2 ? pt.Item1.Substring(0, 2) : pt.Item1, FontSize = 10, Foreground = P.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                Canvas.SetLeft(d, pt.Item2 * W - 11); Canvas.SetTop(d, pt.Item3 * H - 11); cv.Children.Add(d);
            }
            // your markers with a position (pinned by you or from a collector file): dots, numbered in time order
            var inFight = mapFight > 0 ? fights[mapFight - 1] : null;
            // auto-projection: each position is in its own space (a pin on the layout picture, a collector's minimap); it's drawn only when it maps onto this layout
            var withPos = evs.Where(e => !double.IsNaN(e.X) && !double.IsNaN(e.Y)).ToList();
            var proj = new Dictionary<TimelineEvent, double[]>(); foreach (var e in withPos) { var pp = ProjectTo(L, e.X, e.Y, e.Space); if (pp != null) proj[e] = pp; }
            int offMap = withPos.Count - proj.Count;
            var placed = withPos.Where(e => proj.ContainsKey(e) && (inFight == null || (e.At >= inFight.Start && e.At <= inFight.End))).ToList();
            var dots = new List<Tuple<FrameworkElement, double>>();
            Point? prev = null;
            foreach (var e in placed)
            {
                string k = EvKind(e), stamp = Clock(e.At); double at = e.At;
                var p = new Point(proj[e][0] * W, proj[e][1] * H);
                if (prev.HasValue) { var ln = new Line { X1 = prev.Value.X, Y1 = prev.Value.Y, X2 = p.X, Y2 = p.Y, Stroke = P.B("#FFFFFF", 0.25), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 3 }, Tag = "coach:map2d:trail" }; cv.Children.Add(ln); dots.Add(Tuple.Create((FrameworkElement)ln, at)); }
                prev = p;
                var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = KindBrush(k), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), Cursor = System.Windows.Input.Cursors.Hand, Tag = "coach:map2d:dot:" + k,
                    ToolTip = stamp + "  " + MarkKindLabel(k) + (e.Data != "" && !e.Data.StartsWith("used") && !e.Data.StartsWith("ready") ? ": " + e.Data : "") + "\nClick: " + (VideoOf(id) != "" ? "play your video from " : "copy ") + stamp,
                    Child = new TextBlock { Text = MarkIcon(k), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                Canvas.SetLeft(dot, p.X - 13); Canvas.SetTop(dot, p.Y - 13); cv.Children.Add(dot);
                U.Click(dot, () => { mapScrub = at; ClickStamp(id, stamp); });
                dots.Add(Tuple.Create((FrameworkElement)dot, at));
            }
            // 2.0.1: one ring per fight where your placed markers cluster (centre of that fight's dots); click = that fight only
            for (int fi = 0; fi < fights.Count; fi++)
            {
                var fseg = fights[fi]; var pts = withPos.Where(e => proj.ContainsKey(e) && e.At >= fseg.Start && e.At <= fseg.End).Select(e => proj[e]).ToList();
                if (pts.Count == 0 || (inFight != null && inFight != fseg)) continue;
                double cx = pts.Average(q => q[0]) * W, cy = pts.Average(q => q[1]) * H, rad = Math.Max(34, pts.Max(q => Math.Sqrt(Math.Pow(q[0] * W - cx, 2) + Math.Pow(q[1] * H - cy, 2))) + 22);
                int fn = fi + 1;
                var ring = new Border { Width = rad * 2, Height = rad * 2, CornerRadius = new CornerRadius(rad), BorderBrush = P.B("#E9BE62", 0.55), BorderThickness = new Thickness(2), Background = P.B("#E9BE62", 0.05), Tag = "coach:map2d:fightring", Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "Fight " + fn + " · " + FightLine(fseg) + "\nClick: this fight only" };
                var lbl = new TextBlock { Text = "F" + fn, FontSize = 14, FontWeight = FontWeights.Bold, Foreground = P.Yellow };
                Canvas.SetLeft(ring, cx - rad); Canvas.SetTop(ring, cy - rad); cv.Children.Insert(Math.Min(cv.Children.Count, 1 + (L.Picture != null ? 1 : 0)), ring);
                Canvas.SetLeft(lbl, cx + rad * 0.7); Canvas.SetTop(lbl, cy - rad * 0.95); cv.Children.Add(lbl);
                U.Click(ring, () => { mapFight = fn; mapScrub = fights[fn - 1].End; RenderLive(); });
            }
            // 2.0.4: no positions captured: your markers still go on the map, on a time lane (fights as spans)
            int laneN = 0;
            if (placed.Count == 0) laneN = TimeLane204(cv, W, H, evs.Where(e => inFight == null || (e.At >= inFight.Start && e.At <= inFight.End)).ToList(), inFight == null ? fights : new List<FightSeg> { inFight }, dur, id, dots);
            // pin mode: the next click on the map stores that marker's position (normalized) in replays.json
            cv.MouseLeftButtonUp += (o0, e0) =>
            {
                if (mapPinFor == "" || !mapPinFor.StartsWith(id + "|")) return;
                var pos = e0.GetPosition(cv); int idx; if (!int.TryParse(mapPinFor.Substring(id.Length + 1), out idx)) return;
                string why = PinMarker(id, idx, pos.X / W, pos.Y / H, L.Space); mapPinFor = "";
                if (why != "") SetLiveNote(why, P.Orange); RenderLive();
            };
            var vb = new Viewbox { Child = cv, Stretch = Stretch.Uniform, MaxHeight = narrow ? 240 : 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            s.Children.Add(vb);
            // play / scrub (time); dots after the scrub time fade out
            Action<double> showAt = t => { foreach (var d in dots) d.Item1.Opacity = t < 0 || d.Item2 <= t ? 1 : 0.15; };
            var bar = U.Cols(-70, 1, -60); bar.Margin = new Thickness(0, 4, 0, 0); bar.Tag = "coach:map2d:scrub";
            var clock = U.T(mapScrub < 0 ? "all" : Clock(mapScrub), 11.5, P.Dim); clock.HorizontalAlignment = HorizontalAlignment.Right; clock.VerticalAlignment = VerticalAlignment.Center;
            var sl = new Slider { Minimum = 0, Maximum = Math.Max(1, dur), Value = mapScrub < 0 ? dur : Math.Min(dur, mapScrub), VerticalAlignment = VerticalAlignment.Center, Tag = "coach:map2d:slider" };
            sl.ValueChanged += (o0, e0) => { mapScrub = e0.NewValue; clock.Text = Clock(e0.NewValue); showAt(e0.NewValue); };
            var play = U.Button("▶ Play", () =>
            {
                if (mapPlay != null) { mapPlay.Stop(); mapPlay = null; return; }
                if (SelfTest) { sl.Value = Math.Min(sl.Maximum, (mapScrub < 0 || mapScrub >= dur ? 0 : mapScrub) + 30); return; }
                if (mapScrub < 0 || mapScrub >= dur) sl.Value = inFight != null ? inFight.Start : 0;
                mapPlay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };   // 2.0.4: smoother (same 20x speed)
                mapPlay.Tick += (o1, e1) => { double nv = sl.Value + 1; if (nv >= sl.Maximum || (inFight != null && nv > inFight.End + 5)) { mapPlay.Stop(); mapPlay = null; } else sl.Value = nv; };
                mapPlay.Start();
            });
            play.Tag = "coach:map2d:play"; play.Margin = new Thickness(-5, 0, 6, 0); play.ToolTip = "Play your markers on the map (20× speed); click again to stop";
            bar.Children.Add(U.At(play, 0)); bar.Children.Add(U.At(sl, 1)); bar.Children.Add(U.At(clock, 2));
            s.Children.Add(bar);
            { var pace = Safe("pace bands", () => PaceBands204(id, rec, dur)); if (pace != null) s.Children.Add((UIElement)pace); }   // 2.0.4 (Pass204.cs)
            // 2.0.1: step through your markers one at a time (the map, the timeline and your video move together)
            var stepEv = evs.Where(e => inFight == null || (e.At >= inFight.Start && e.At <= inFight.End)).ToList();
            if (stepEv.Count > 0)
            {
                var stp = U.Wrap(); stp.Margin = new Thickness(0, 2, 0, 0); stp.Tag = "coach:map2d:step";
                Action<int> go = dir =>
                {
                    double cur = mapScrub < 0 ? (dir > 0 ? -1 : double.MaxValue) : mapScrub;
                    var tgt = dir > 0 ? stepEv.FirstOrDefault(e => e.At > cur + 0.01) : stepEv.LastOrDefault(e => e.At < cur - 0.01);
                    if (tgt == null) return;
                    mapScrub = tgt.At; ClickStamp(id, Clock(tgt.At));
                };
                var pv = U.SubTab("◀ Prev", false, () => go(-1), 10.5); pv.Tag = "coach:map2d:prev"; pv.Margin = new Thickness(0, 0, 6, 2); pv.ToolTip = "The marker before this time (moves the map, the timeline and your video)";
                var nx = U.SubTab("Next ▶", false, () => go(1), 10.5); nx.Tag = "coach:map2d:next"; nx.Margin = new Thickness(0, 0, 6, 2); nx.ToolTip = "The next marker";
                stp.Children.Add(pv); stp.Children.Add(nx);
                var cur0 = mapScrub < 0 ? null : stepEv.LastOrDefault(e => e.At <= mapScrub + 0.01);
                var at0 = U.T(cur0 != null ? "  " + Clock(cur0.At) + " " + MarkKindLabel(EvKind(cur0)) + (cur0.Data != "" && !cur0.Data.StartsWith("used") && !cur0.Data.StartsWith("ready") ? ": " + cur0.Data : "") : "  step through " + stepEv.Count + (stepEv.Count == 1 ? " marker" : " markers"), 11.5, P.Dim);
                at0.VerticalAlignment = VerticalAlignment.Center; at0.Tag = "coach:map2d:stepat"; stp.Children.Add(at0);
                s.Children.Add(stp);
            }
            // 2.0.1: the fights, one line each: when, round, what you marked; click = that fight on the map and your video at its start
            if (fights.Count > 0)
            {
                var fl = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Tag = "coach:map2d:fights" };
                foreach (var fseg in fights.Take(8))
                {
                    int fn = fseg.N; double st0 = fseg.Start;
                    var t = U.T((mapFight == fn ? "● " : "· ") + FightLine(fseg), 11.5, mapFight == fn ? P.Yellow : P.Dim);
                    t.TextWrapping = TextWrapping.Wrap; t.Cursor = System.Windows.Input.Cursors.Hand; t.Tag = "coach:map2d:fightrow"; t.ToolTip = "Show fight " + fn + " on the map and play your video from " + Clock(st0);
                    U.Click(t, () => { mapFight = fn; mapScrub = fights[fn - 1].End; ClickStamp(id, Clock(st0)); });
                    fl.Children.Add(t);
                }
                if (fights.Count > 8) fl.Children.Add(U.T("+ " + (fights.Count - 8) + " more fights (F chips above)", 11, P.Dim2));
                s.Children.Add(fl);
            }
            showAt(mapScrub);
            // pin a marker, and the honest notes
            var saved = J.A(J.G(ReplaySaved, id), "marks").Select((m, i) => new { m, i }).OrderBy(x => StampSec(J.S(x.m, "at"))).ToList();
            if (saved.Count > 0)
            {
                var pr = U.Wrap(); pr.Margin = new Thickness(-3, 4, 0, 0);
                var pt0 = U.T("Move it on the map (optional):", 10.5, P.Dim2, FontWeights.Bold); pt0.VerticalAlignment = VerticalAlignment.Center; pt0.Margin = new Thickness(3, 0, 6, 0); pr.Children.Add(pt0);
                foreach (var x in saved.Take(12))
                {
                    var mm = x.m; int idx = x.i; bool has = !double.IsNaN(J.N(mm, "x")); bool waiting = mapPinFor == id + "|" + idx;
                    var c = U.Chip((waiting ? "◎ click the map · " : has ? "✓ " : "") + NormalizeStamp(J.S(mm, "at")) + " " + MarkIcon(MarkKindOf(mm)), waiting ? (Brush)P.Black : has ? P.Green : P.Text, waiting ? (Brush)P.Yellow : P.B("#181B20", 0.7), P.B("#FFFFFF", 0.1), 10.5);
                    c.Tag = "coach:map2d:pin"; c.Cursor = System.Windows.Input.Cursors.Hand; c.Margin = new Thickness(3, 0, 3, 3);
                    c.ToolTip = waiting ? "Click where it happened on the map (click this again to cancel)" : (has ? "Pinned. Click to move it." : "Click, then click the map where it happened. Saved on this PC (replays.json), normalized to the map.");
                    U.Click(c, () => { mapPinFor = waiting ? "" : id + "|" + idx; RenderLive(); });
                    pr.Children.Add(c);
                }
                s.Children.Add(pr);
            }
            var notes = new List<string>();
            if (placed.Count == 0 && laneN > 0) notes.Add(NoTracks + ": your " + laneN + (laneN == 1 ? " marker sits" : " markers sit") + " on the time lane at the bottom of the map (placed by when, not where).");
            if (placed.Count == 0) notes.Add((laneN > 0 ? "Real positions come" : NoTracks + ". Markers fill in by themselves") + " from the screen reader or the collector" + (saved.Count > 0 ? "; pinning one by hand below is optional." : "."));
            if (CombinedMaps.ContainsKey(L.Slug)) notes.Add(L.Name + " has its own layout each round: pick one above. Here the lanes stand in for the picture.");
            if (L.Source == "schematic") notes.Add(L.Name == "" ? "No map saved for this game: a plain grid stands in." : "Built-in " + (L.Mode != "" ? L.Mode.ToLowerInvariant() + " " : "") + "layout for " + L.Name + " (from its mode, not to scale). Nothing to set up.");
            else if (L.Source == "pack" || L.Source == "blueprint") notes.Add("Layout: your " + (L.Source == "pack" ? "map pack" : "blueprint") + " in assets\\maps.");
            int other = rounds.Count == 0 ? 0 : withPos.Count(e => !proj.ContainsKey(e) && rounds.Any(r => RoundSpaces303(r).Contains(e.Space))); offMap -= other; if (other > 0) notes.Add(other + (other == 1 ? " position is" : " positions are") + " on another round's picture.");
            if (offMap > 0) notes.Add(offMap + (offMap == 1 ? " position is" : " positions are") + " in another map space and can't be placed here. Pin again to fix it.");
            if (L.Unplaced > 0) notes.Add(L.Unplaced + " of your map markers can't be placed on this map picture.");
            if (L.Note != "") notes.Add(L.Note + ".");
            notes.Add("Only your own markers and position; other players are never placed.");
            var nt = U.T(string.Join(" ", notes), 11, P.Dim2); nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 4, 0, 0); nt.Tag = placed.Count == 0 ? "coach:map2d:none" : "coach:map2d:note"; s.Children.Add(nt);
            return s;
        }
        // a round of a Domination map: its pack, or its picture. A spot on it belongs to that round only
        string mapRound303 = "";   // "<game id>|<round>"
        internal static string[] RoundSpaces303(string round) { string g = MapSlug(round); return new[] { "pack:" + g, "picture:" + g }; }
        internal static MapLayout RoundLayout303(string round) { var L = ResolveMapLayout(round); if (L.Space == "picture") L.Space = "picture:" + MapSlug(round); return L; }
        // the round you picked, else the one with most of this game's spots, else the whole match
        string RoundShown303(string id, LocalTimelineRecord rec, List<string> rounds)
        {
            if (mapRound303.StartsWith(id + "|", StringComparison.Ordinal)) { string r = mapRound303.Substring(id.Length + 1); if (r == "" || rounds.Contains(r)) return r; }
            var best = rounds.Select(r => new { r, n = rec.Events.Count(e => !double.IsNaN(e.X) && RoundSpaces303(r).Contains(e.Space)) }).OrderByDescending(x => x.n).FirstOrDefault(); return best != null && best.n > 0 ? best.r : "";
        }
        static void BitmapSourceSafe(Canvas cv, string path, double W, double H)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.UriSource = new Uri(path); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.DecodePixelWidth = 1000; b.EndInit(); b.Freeze();
                var img = new Image { Source = b, Width = W, Height = H, Stretch = Stretch.Uniform, Opacity = 0.85, Tag = "coach:map2d:picture" };
                cv.Children.Insert(0, img);
            }
            catch { }
        }
        // stores a marker's position on the map (0..1 both ways) in replays.json; "" = ok
        internal string PinMarker(string id, int index, double x, double y, string space = "picture")
        {
            if (double.IsNaN(x) || double.IsNaN(y) || x < 0 || x > 1 || y < 0 || y > 1) return "That spot is outside the map.";
            var e = SavedEntry(id); if (e == null) return "That game isn't in your list.";
            var l = J.A(e, "marks").ToList(); if (index < 0 || index >= l.Count) return "That marker is gone.";
            var m = l[index] as Dictionary<string, object>; if (m == null) return "That marker can't be pinned.";
            m["x"] = Math.Round(x, 4); m["y"] = Math.Round(y, 4);
            if (!string.IsNullOrEmpty(space) && space != "picture") m["sp"] = space; else m.Remove("sp");   // the map space it was pinned in (a pack or schematic)
            e["marks"] = l.ToArray();
            return SaveReplays() ? "" : "Couldn't save replays.json.";
        }


        // 2.0.1: NOT ON THIS PC, split in two, each gap with the local way to fill it
        //   ESTIMATED (markers / OCR): fight windows, opening deaths, ult-marker outcomes, death causes
        //   NEEDS A REPLAY FILE OR THE COLLECTOR: server-only kill matrices, per-ability damage, healing / damage boost received (unless an approved collector sends them)
        // one sample label for every local grade (BRIEFING, STRENGTHS, WHAT'S LOSING GAMES, YOUR 7 AREAS)
        internal static string SampleLabel(double n)
        {
            if (double.IsNaN(n) || n <= 0) return NeedsCapture;
            int k = (int)n; return k <= 10 ? (k == 1 ? "1 game" : k + " games") : "last 10 of " + k + " games";
        }
        internal int localMarkedGames, localFightWindows;
        void CountMarkedGames()
        {
            localMarkedGames = 0; localFightWindows = 0;
            var all = ReplaySaved as IDictionary<string, object>; if (all == null) return;
            foreach (var kv in all)
            {
                var ms = J.A(kv.Value, "marks"); if (ms.Length == 0) continue;
                localMarkedGames++;
                var ts = ms.Select(m => StampSec(J.S(m, "at"))).Where(t => t >= 0).OrderBy(t => t).ToList();
                for (int i = 0; i < ts.Count; i++) if (i == 0 || ts[i] - ts[i - 1] > FightGap) localFightWindows++;
            }
        }
        UIElement NotOnThisPcCard(double taggedDeaths)
        {
            CountLocalMarks(); CountMarkedGames();
            var nc = new StackPanel(); nc.Tag = "plan:notcaptured";
            nc.Children.Add(U.Section("What's still missing"));
            Action<string, string> head = (t, tag) => { var h = U.T(t, 10.5, P.Dim2, FontWeights.Bold); h.Margin = new Thickness(0, 6, 0, 2); h.Tag = tag; nc.Children.Add(h); };
            Action<string, string, Brush, string> line = (what, state0, br, tag) =>
            {
                var t = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1), Tag = tag };
                t.Inlines.Add(new System.Windows.Documents.Run("• " + what + ": ") { Foreground = P.Text });
                t.Inlines.Add(new System.Windows.Documents.Run(state0) { Foreground = br });
                nc.Children.Add(t);
            };
            head("FROM YOUR OWN MARKERS", "plan:nopc:estimated");
            line("Fights", localFightWindows > 0 ? localFightWindows + " from markers in " + localMarkedGames + (localMarkedGames == 1 ? " game" : " games") : "add markers", localFightWindows > 0 ? (Brush)P.Green : P.Orange, "plan:nopc:est");
            line("Deaths", localDeathMarks > 0 ? localDeathMarks + " death markers" : "add Death markers", localDeathMarks > 0 ? (Brush)P.Green : P.Orange, "plan:nopc:est");
            line("Ults", localUltMarks > 0 ? localUltMarks + " ult markers" : "add Ult markers", localUltMarks > 0 ? (Brush)P.Green : P.Orange, "plan:nopc:est");
            line("Death causes", taggedDeaths > 0 ? taggedDeaths + " tagged" : "tag a cause on a death", taggedDeaths > 0 ? (Brush)P.Green : P.Orange, "plan:nopc:est");
            head("NEEDS A REPLAY FILE OR THE COLLECTOR", "plan:nopc:unavailable");
            var kn3 = More303.Known(InboxMatchesRead().Values); int ki = 0;   // 3.0.3: said "not yet" even when it was saved
            foreach (var x in new[] { "Who killed whom", "Damage per ability", "Healing received, damage boost received" })
            { int n3 = kn3[ki++]; line(x, n3 > 0 ? "saved for " + GamesN206(n3) : ki == 1 ? "not in your saved games yet" : NeedsCapture, n3 > 0 ? (Brush)P.Green : P.Dim2, "plan:nopc:na"); }
            line("Damage per enemy, healing per teammate", NeedsCapture, P.Dim2, "plan:nopc:na");   // no screen, file or export has them (docs/GAP_LIST.md)
            var w = U.Wrap(); w.Margin = new Thickness(0, 6, 0, 0);
            Action<string, string, Action> btn = (label, tip, go) => { var b = U.Button(label, go); b.ToolTip = tip; b.Margin = new Thickness(0, 0, 6, 4); b.Tag = "plan:resolve"; w.Children.Add(b); };
            btn("+ Markers on last game", "Open your last game's Coach & map tab to add your deaths and ults", () => OpenLastCoach());
            btn("▶ Attach my video", "Attach your own recording of the last game; its markers play it from that time", () => OpenLastCoach());
            btn("Open inbox folder", "Where the collector saves its files (" + ExternalIngestSource.DefaultInbox.Replace(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "%AppData%") + ")", () =>
            {
                lastResolver = "inbox";
                if (SelfTest) return;
                try { Directory.CreateDirectory(ExternalIngestSource.DefaultInbox); System.Diagnostics.Process.Start("explorer.exe", "\"" + ExternalIngestSource.DefaultInbox + "\""); } catch { }
            });
            btn("File format", "For developers: what a collector file may hold", () =>
            {
                lastResolver = "contract";
                if (SelfTest) return;
                string f = Path.Combine(root, "docs", "INGEST_CONTRACT.md");
                if (File.Exists(f)) { try { System.Diagnostics.Process.Start(f); } catch { } }
                else Open("https://github.com/imadothisforeverfr-sketch/timestream/blob/main/docs/INGEST_CONTRACT.md");
            });
            nc.Children.Add(w);
            var how = U.T("All of this comes from your own games.", 11.5, P.Dim2); how.Margin = new Thickness(0, 4, 0, 0); nc.Children.Add(how);
            return U.Card(nc);
        }
        internal string lastResolver = "";
        void OpenLastCoach()
        {
            lastResolver = "coach";
            var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault();
            if (g0 == null) { Show("match"); return; }
            inspectId = J.S(g0, "id"); inspectTab = "coach"; ShowAt("match", "match:inspectcard");
        }

        // ------------------------------------------------------------ self-tests (2.0)
        void Local20SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<List<FrameworkElement>> els = () => all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
            Func<List<string>> tags = () => els().Select(x => x.Tag as string).Where(x => x != null).ToList();
            Func<List<string>> texts = () => els().OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
            step("2.0 RANKED PLAN local only: no RivalsVision area rating or RV rows; local tiles, briefing, why, strengths; ranked read reconciles", () =>
            {
                var pl = J.G(D, "player") as Dictionary<string, object>;
                object ka = null, ks = null; bool hadA = false, hadS = false;
                if (pl != null) { hadA = pl.TryGetValue("areas", out ka); hadS = pl.TryGetValue("areasSrc", out ks); pl["areas"] = new object[] { new Dictionary<string, object> { { "l", "Aim" }, { "v", "+1.9" } } }; pl["areasSrc"] = new Dictionary<string, object> { { "src", "rv" }, { "grp", "Platinum" } }; }
                try
                {
                    Show("plan"); var tg = tags(); var tx = texts();
                    if (tg.Any(x => x.StartsWith("plan:areas-src") || x == "plan:vs-row")) throw new Exception("RivalsVision area rating still on RANKED PLAN");
                    if (tx.Any(x => x.Contains("RIVALSVISION AREA RATING") || x.StartsWith("RV ") || x.StartsWith("RV:") || x.Contains("replay review"))) throw new Exception("RivalsVision wording on RANKED PLAN: " + tx.First(x => x.Contains("RIVALSVISION AREA RATING") || x.StartsWith("RV ") || x.StartsWith("RV:") || x.Contains("replay review")));
                    if (pl != null && J.G(D, "mine") != null)
                        foreach (var need in new[] { "plan:ranked-read", "plan:tiles:local", "plan:tile:tilt", "plan:briefing:local", "plan:why", "plan:notcaptured", "plan:strengths", "plan:losing" })
                            if (!tg.Contains(need)) throw new Exception("RANKED PLAN lacks " + need);
                    if (pl != null && J.G(D, "mine") != null)
                    {   // a row is two runs, so its text is read from the content
                        var miss = els().OfType<TextBlock>().Where(x => Equals(x.Tag, "plan:nopc:na")).Select(x => new System.Windows.Documents.TextRange(x.ContentStart, x.ContentEnd).Text).ToList();
                        foreach (var w in new[] { "Damage per enemy, healing per teammate: " + NeedsCapture, "Damage per ability: " }) if (!miss.Any(x => x.Contains(w))) throw new Exception("What's still missing lacks \"" + w + "\": " + string.Join(" | ", miss));
                    }
                    Show("mystats"); tg = tags(); if (tg.Contains("rvr:card")) throw new Exception("STATS still shows RivalsVision's replay review card");
                }
                finally { if (pl != null) { if (hadA) pl["areas"] = ka; else pl.Remove("areas"); if (hadS) pl["areasSrc"] = ks; else pl.Remove("areasSrc"); } Show("home"); }
                // one voice: a lean above during a losing streak never says "keep playing"
                var mi = new Dictionary<string, object> {
                    { "rankGraph", new object[] { new Dictionary<string, object> { { "rs", 4000.0 } }, new Dictionary<string, object> { { "rs", 3970.0 } }, new Dictionary<string, object> { { "rs", 3940.0 } } } },
                    { "rankedStreak", new Dictionary<string, object> { { "n", 3.0 }, { "win", false } } },
                    { "mmr", new Dictionary<string, object> { { "lean", "above" }, { "gain", 28.0 }, { "loss", 20.0 }, { "w", 5.0 }, { "l", 8.0 }, { "estRank", "Platinum III" }, { "sure", "low" } } } };
                var rr = BuildRankedRead(mi);
                if (!rr.Down || !rr.Losing || !rr.Why.Contains("treat that lean as weak") || !rr.Why.Contains("your trend is down and you've lost 3 in a row") || rr.Tilt == "" || !rr.Head.Contains("lost 3 in a row")) throw new Exception("ranked read: " + rr.Head + " | " + rr.Why);
                if (MmrLeanTextFor(J.G(mi, "mmr"), mi).Contains("Keep playing")) throw new Exception("MMR card says keep playing during a slide");
                if (BuildRankedRead(null).Head != "" || BuildRankedRead(new Dictionary<string, object>()).Head.Contains("NaN")) throw new Exception("ranked read with no data");
            });
            step("2.0 2D map replay: layouts normalized, schematic fallback, pins saved and drawn, fight filter, timeline sync, collector positions", () =>
            {
                var none = ResolveMapLayout(null); if (none.Source != "none" || none.Lines.Count != 0) throw new Exception("no map");
                var nowhere = ResolveMapLayout("Nowhere Land 9"); if (nowhere.Source != "schematic" || nowhere.Picture != null) throw new Exception("unknown map isn't a schematic: " + nowhere.Source);
                foreach (var k in OwnMarks().Keys.Where(x => !x.StartsWith("_")).Take(40))
                {
                    var L = ResolveMapLayout(k.Replace('-', ' '));
                    if (L.Lines.Any(a => a.Any(v => v < 0 || v > 1)) || L.Points.Any(pt => pt.Item2 < 0 || pt.Item2 > 1 || pt.Item3 < 0 || pt.Item3 > 1)) throw new Exception(k + ": not normalized");
                }
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-replays-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                var keep = replays; var keepP = replaysPathTest; var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    replaysPathTest = tmp; replays = null;
                    var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); string id = g0 != null ? J.S(g0, "id") : LiveUseSample();
                    foreach (var m in new[] { new[] { "0:40", "death" }, new[] { "1:00", "round" }, new[] { "2:10", "ult" }, new[] { "6:00", "clip" } }) { string why = AddMarker(id, m[0], m[1], "", ""); if (why != "") throw new Exception(why); }
                    mapFight = 0; mapScrub = -1; mapPinFor = ""; inspectId = id; inspectTab = "coach"; Show("match");
                    var tg = tags();
                    if (!tg.Contains("coach:map2d") || !tg.Contains("coach:map2d:canvas") || !tg.Contains("coach:map2d:none") || tg.Any(x => x.StartsWith("coach:map2d:dot:"))) throw new Exception("unpinned map: no canvas / no honest note / a made-up dot");
                    if (!texts().Any(x => x.Contains(NoTracks))) throw new Exception("no \"" + NoTracks + "\"");
                    if (PinMarker(id, 0, 1.5, 0.2) == "") throw new Exception("a pin outside the map was saved");
                    string psp = g0 != null ? ResolveMapLayout(J.S(g0, "map")).Space : "picture";   // 2.0.3: pin in the game's own map space, as the PIN button does (a pack map has its own)
                    if (PinMarker(id, 0, 0.25, 0.5, psp) != "" || PinMarker(id, 2, 0.5, 0.4, psp) != "" || PinMarker(id, 3, 0.8, 0.3, psp) != "") throw new Exception("pin not saved");
                    replays = null;   // reload from the temp file
                    var rec = BuildTimeline(id);
                    var d0 = rec.Events.First(e => e.Type == "death"); if (Math.Abs(d0.X - 0.25) > 1e-6 || Math.Abs(d0.Y - 0.5) > 1e-6) throw new Exception("pin not in the timeline");
                    Show("match"); tg = tags();
                    if (tg.Count(x => x.StartsWith("coach:map2d:dot:")) != 3 || tg.Contains("coach:map2d:none")) throw new Exception("pinned dots: " + tg.Count(x => x.StartsWith("coach:map2d:dot:")));
                    // 2.0.1: step buttons, fight rings where pins cluster, a line per fight
                    if (!tg.Contains("coach:map2d:prev") || !tg.Contains("coach:map2d:next") || tg.Count(x => x == "coach:map2d:fightring") < 2 || tg.Count(x => x == "coach:map2d:fightrow") != MarkerSequence(rec).Count) throw new Exception("map step / fight rings / fight list");
                    { mapScrub = -1; var nb = els().First(x => Equals(x.Tag, "coach:map2d:next")); nb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = nb });
                      if (Math.Abs(mapScrub - 40) > 0.5) throw new Exception("NEXT didn't go to the first marker: " + mapScrub); mapScrub = -1; Show("match"); }
                    // fight filter: fight 1 = the 0:40 death only
                    var seq = MarkerSequence(rec); mapFight = 1; Show("match"); tg = tags();
                    if (tg.Count(x => x.StartsWith("coach:map2d:dot:")) != 1 || !tg.Contains("coach:map2d:dot:death")) throw new Exception("fight filter");
                    mapFight = 0; Show("match");
                    // timeline tick → the map's scrub time
                    var tick = els().FirstOrDefault(x => Equals(x.Tag, "coach:tick:ult")); mapScrub = -1;
                    tick.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = tick });
                    if (Math.Abs(mapScrub - 130) > 0.5) throw new Exception("timeline click didn't move the map to 2:10: " + mapScrub);
                    var faded = els().Where(x => x.Tag is string && ((string)x.Tag).StartsWith("coach:map2d:dot:")).Count(x => x.Opacity < 0.5);
                    if (faded != 1) throw new Exception("after 2:10 only the 6:00 clip should be faded: " + faded);
                    var pb = els().FirstOrDefault(x => Equals(x.Tag, "coach:map2d:play")); if (pb == null) throw new Exception("no play button");
                    // nothing other players: the VOD prompt still has no names / ids with pins in place
                    string pr = CoachVodPrompt(id, null, null, null); if (System.Text.RegularExpressions.Regex.IsMatch(pr, @"\d{7,}")) throw new Exception("a long id in the prompt");
                }
                finally { replaysPathTest = keepP; replays = keep; inspectId = keepI; inspectTab = keepT; mapFight = 0; mapScrub = -1; mapPinFor = ""; try { File.Delete(tmp); } catch { } LiveClearSample(); Show("home"); }
                // 3.0.3: a Domination map: whole match or one round; a spot stays on its own round, and the round with your spots opens first
                {
                    var rr = MapRounds("Celestial Husk"); if (rr.Count == 3)
                    {
                        var r0 = new LocalTimelineRecord { Map = "Celestial Husk", DurationSec = 300 }; string sp = RoundLayout303(rr[1].Item1).Space; if (sp == "picture" || RoundLayout303(rr[0].Item1).Space == sp) throw new Exception("rounds share a space: " + sp);
                        r0.Events.Add(new TimelineEvent { At = 50, Type = "death", X = 0.5, Y = 0.5, Space = sp }); var e0 = MapReplay("round-test", r0); Func<int> dots0 = () => all(e0).OfType<FrameworkElement>().Count(x => Equals(x.Tag, "coach:map2d:dot:death")); if (dots0() != 1) throw new Exception("spot not on its round");
                        mapRound303 = "round-test|" + rr[0].Item1; e0 = MapReplay("round-test", r0); if (dots0() != 0 || !all(e0).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("another round's picture"))) throw new Exception("spot on the wrong round"); mapRound303 = "round-test|"; e0 = MapReplay("round-test", r0); if (all(e0).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "coach:map2d:picture"))) throw new Exception("whole match has a picture"); mapRound303 = "";
                    }
                }
                // a record with no map and no events never throws
                var empty = new LocalTimelineRecord(); var el = MapReplay("no-such-game", empty) as StackPanel;
                if (el == null || !all(el).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains(NoTracks))) throw new Exception("empty map replay");
                // collector positions: own position 0..1 accepted and kept; anything else refused
                string endIso = DateTimeOffset.Now.AddMinutes(-5).ToString("o");
                string ok = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"selftest\",\"kind\":\"manual\"},\"match\":{\"endedAt\":\"" + endIso + "\",\"mode\":\"Quick Play\",\"result\":\"win\",\"durationSec\":600},"
                    + "\"me\":{\"heroIds\":[\"1036\"]},\"events\":[{\"at\":61,\"type\":\"death\",\"pos\":{\"x\":0.4,\"y\":0.6}}]}";
                var vr = ExternalIngestSource.Validate(ok); if (!vr.Ok) throw new Exception("pos refused: " + vr.Why);
                var ir = LocalTimelineRecord.FromIngest(vr); if (ir.Events.Count != 1 || Math.Abs(ir.Events[0].X - 0.4) > 1e-9 || ir.DurationSec != 600) throw new Exception("pos not kept");
                if (ExternalIngestSource.Validate(ok.Replace("\"x\":0.4", "\"x\":1.4")).Ok || ExternalIngestSource.Validate(ok.Replace("{\"x\":0.4,\"y\":0.6}", "[1,2]")).Ok) throw new Exception("a bad pos was accepted");
                var mr = MapReplay("collector", ir) as StackPanel; if (!all(mr).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "coach:map2d:dot:death"))) throw new Exception("collector position not drawn");
            });
            step("2.0 MATCH copy and layout: HOW TO local only, ATTACH without …, 2-zone Coach & map, nav on one row", () =>
            {
                var keepH = howOpen;
                try
                {
                    howOpen = true; Show("matchlog"); var tx = texts();
                    if (!tx.Contains("1. LOCAL FIRST (on this PC, nothing sent anywhere)") || tx.Any(x => x.Contains("FALLBACK"))) throw new Exception("HOW TO: a RivalsVision way is still there");
                }
                finally { howOpen = keepH; }
                if (els().OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("Attach my video…"))) throw new Exception("ATTACH label still has …");
                var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault();
                if (g0 != null)
                {
                    var keepI = inspectId; var keepT = inspectTab;
                    try
                    {
                        inspectId = J.S(g0, "id"); inspectTab = "coach"; Show("match"); var tg = tags();
                        int top = tg.IndexOf("coach:top"), bar = tg.IndexOf("coach:scrub"), map = tg.IndexOf("coach:map2d"), an = tg.IndexOf("coach:card:analytics"), im = tg.IndexOf("coach:card:impact"), rp = tg.IndexOf("coach:card:replay");
                        if (top < 0 || bar < top || map < bar || an < map || im < an || rp < im || tg.Count(x => x == "coach:server") != 1) throw new Exception("board order: " + string.Join(",", new[] { top, bar, map, an, im, rp }));
                    }
                    finally { inspectId = keepI; inspectTab = keepT; Show("home"); }
                }
                // the tab row at a standard desktop width: one row (GUIDE never wraps)
                if (!narrow && ActualWidth >= 1400)
                {
                    UpdateLayout(); var tabs = nav.Children.OfType<FrameworkElement>().Where(x => x.IsVisible).ToList();
                    if (tabs.Count > 1) { double y0 = tabs[0].TranslatePoint(new Point(0, 0), nav).Y; var off = tabs.FirstOrDefault(x => Math.Abs(x.TranslatePoint(new Point(0, 0), nav).Y - y0) > 4); if (off != null) throw new Exception("the tab row wraps at " + ActualWidth + " px"); }
                }
            });
        }
    }
}
