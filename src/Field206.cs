// Timestream 2.1: the rest of the match page. The objective over time, damage and healing of both teams, everyone's ults, and where you went.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// All of it comes from a replay file you exported (Replay206.cs): other players are only a side and a hero. The track is in metres, seen from
// above; the file has no link between those metres and the map picture, so it is drawn on its own and not over the picture.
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
    internal static class Field206
    {
        // rows of n numbers with a sane time first; anything else in a damaged file is left out
        internal static List<double[]> Rows(object raw, string key, int n)
        {
            return J.A(raw, key).Select(J.Arr).Where(a => a.Length >= n).Select(a => a.Take(n).Select(v => Review206.Raw(v)).ToArray())
                .Where(a => a.All(v => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) < 1e8) && a[0] >= 0 && a[0] < 7200).OrderBy(a => a[0]).Take(3000).ToList();
        }
        internal static List<double> RoundStarts(object raw) { var l = J.A(raw, "rounds").Select(x => J.N(x, "at")).Where(v => v >= 0 && v < 7200).OrderBy(v => v).ToList(); if (l.Count == 0 || l[0] > 1) l.Insert(0, 0); return l; }
        internal static int RoundAt(List<double> starts, double t) { return Math.Max(0, starts.FindLastIndex(s => t >= s - 0.05)); }
        // damage in each stretch between two readings, per minute: {from, to, us, them}
        internal static List<double[]> Steps(List<double[]> total, int us, int them)
        {
            var l = new List<double[]>(); for (int i = 1; i < total.Count; i++) { double d = total[i][0] - total[i - 1][0]; if (d < 1) continue; l.Add(new[] { total[i - 1][0], total[i][0], Math.Max(0, total[i][us] - total[i - 1][us]) * 60 / d, Math.Max(0, total[i][them] - total[i - 1][them]) * 60 / d }); } return l;
        }
        // where you were at a moment: the last reading before it, at most 11 s old (one every 5 s, none while dead)
        internal static double[] At(List<double[]> track, double t) { var p = track.LastOrDefault(x => x[0] <= t + 0.5); return p == null || t - p[0] > 11 ? null : new[] { p[1], p[2] }; }
        // the track of each round, cut where you died or were moved (a gap in time, or further than anyone walks in 5 s)
        internal static List<List<double[]>> Pieces(List<double[]> track)
        {
            var l = new List<List<double[]>>(); foreach (var p in track) { var last = l.Count == 0 ? null : l[l.Count - 1][l[l.Count - 1].Count - 1]; if (last == null || p[0] - last[0] > 7 || Math.Abs(p[1] - last[1]) + Math.Abs(p[2] - last[2]) > 120) l.Add(new List<double[]>()); l[l.Count - 1].Add(p); } return l;
        }
        // the places of one map: rounds played far from each other (the three points of a Domination map) are places of their own
        internal class Area { public double X, Y; public int N; public readonly List<double[]> Track = new List<double[]>(), Deaths = new List<double[]>(); public readonly HashSet<string> Games = new HashSet<string>(); }
        internal static List<Area> Areas(IEnumerable<You206.Game> games)
        {
            var l = new List<Area>();
            foreach (var g in games)
            {
                var tr = Rows(g.Raw, "pos", 3); if (tr.Count < 5) continue; var st = RoundStarts(g.Raw);
                foreach (var q in tr.GroupBy(p => RoundAt(st, p[0])))
                {
                    double x = q.Average(p => p[1]), y = q.Average(p => p[2]); var a = l.FirstOrDefault(z => Math.Abs(z.X - x) + Math.Abs(z.Y - y) < 120); if (a == null) l.Add(a = new Area { X = x, Y = y });
                    a.X = (a.X * a.N + x) / (a.N + 1); a.Y = (a.Y * a.N + y) / (a.N + 1); a.N++; a.Games.Add(g.Id); a.Track.AddRange(q); int r = q.Key;
                    foreach (var d in g.Ev.Where(e => e.Type == "death" && RoundAt(st, e.At) == r)) { var p = At(tr, d.At); if (p != null) a.Deaths.Add(p); }
                }
            }
            return l.OrderByDescending(a => a.Track.Count).ToList();
        }
        // the spot where most of your deaths are within 10 m of each other: {x, y, how many}
        internal static double[] Worst(List<double[]> d) { return d.Select(p => new[] { p[0], p[1], d.Count(q => Math.Sqrt((q[0] - p[0]) * (q[0] - p[0]) + (q[1] - p[1]) * (q[1] - p[1])) <= 10) }).OrderByDescending(p => p[2]).FirstOrDefault(); }
    }

    public partial class MainWindow
    {
        string lookId206 = ""; double lookAt206 = double.NaN; readonly Dictionary<string, int> trackRound206 = new Dictionary<string, int>();
        bool LooksAt206(string id) { return id == lookId206 && !double.IsNaN(lookAt206); }
        // a moment that was clicked: the match flow and your track show it
        void LookAt206(string id, double at)
        {
            if (double.IsNaN(at) || at < 0) return; lookId206 = id; lookAt206 = at; inspectTab = "review"; var g = OwnGame206(id); if (g != null) trackRound206[id] = Field206.RoundAt(Field206.RoundStarts(g.Raw), at);
            RenderLive(); Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => { var el = FindTag206(liveInspectHost, "review:own:flow"); if (el != null) el.BringIntoView(); }));
        }
        static FrameworkElement FindTag206(DependencyObject d, string tag)
        {
            var f = d as FrameworkElement; if (f != null && Equals(f.Tag, tag)) return f; if (d == null) return null;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { var x = FindTag206(c, tag); if (x != null) return x; } return null;
        }
        void Lookable206(FrameworkElement el, string id, double at) { if (double.IsNaN(at) || at < 0) return; el.Cursor = System.Windows.Input.Cursors.Hand; el.ToolTip = "Show this moment in the match flow and on your track"; U.Click(el, () => LookAt206(id, at)); }

        // the frame all time charts share: rounds, minutes, a line for the clicked moment
        Canvas TimeChart206(string id, You206.Game g, double h, out Func<double, double> X, out Action<UIElement, double, double> put)
        {
            double w = narrow ? 760 : 1180, dur = g.Dur >= 60 && g.Dur < 7200 ? g.Dur : 60; var c = new Canvas { Width = w, Height = h }; Func<double, double> fx = t => 40 + (w - 50) * Math.Max(0, Math.Min(1, t / dur)); Action<UIElement, double, double> p = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }; X = fx; put = p;
            foreach (double r in Field206.RoundStarts(g.Raw).Where(r => r > 0 && r < dur)) c.Children.Add(new Line { X1 = fx(r), X2 = fx(r), Y1 = 4, Y2 = h - 20, Stroke = P.B("#FFFFFF", 0.35), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 } });
            for (double t = 0; t <= dur; t += dur > 900 ? 120 : 60) p(U.T(CoachsRead.Clock(t), 10, P.Dim2), fx(t) - 9, h - 15);
            if (LooksAt206(id)) c.Children.Add(new Line { X1 = fx(lookAt206), X2 = fx(lookAt206), Y1 = 0, Y2 = h - 18, Stroke = P.Yellow, StrokeThickness = 2, Tag = "look:line" });
            return c;
        }
        static FrameworkElement ChartBox206(Canvas c) { return new Viewbox { Child = c, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }; }

        // ------------------------------------------------------------ the objective
        FrameworkElement FullObjective206(string id, You206.Game g)
        {
            string kind = J.S(g.Raw, "obk"); var l = Field206.Rows(g.Raw, "ob", kind == "hold" ? 4 : 3); if (l.Count < 5) return null; double top = kind == "push2" ? 200 : 100, h = 150; Func<double, double> X; Action<UIElement, double, double> put; var c = TimeChart206(id, g, h, out X, out put); Func<double, double> Y = v => 8 + (h - 34) * (1 - Math.Max(0, Math.Min(top, v)) / top);
            foreach (double v in kind == "push2" ? new[] { 0.0, 100, 200 } : new[] { 0.0, 50, 100 }) { c.Children.Add(new Line { X1 = 40, X2 = c.Width - 10, Y1 = Y(v), Y2 = Y(v), Stroke = P.B("#FFFFFF", 0.12), StrokeThickness = 1 }); put(U.T(kind == "push2" ? v == 0 ? "start" : v == 100 ? "cart" : "end" : v + "%", 10, P.Dim2), 4, Y(v) - 7); }
            var st = Field206.RoundStarts(g.Raw); var s = new StackPanel { Tag = "review:full:objective" }; var says = new List<string>();
            Action<IEnumerable<Point>, Brush> line = (pts, b) => { var pc = new PointCollection(pts); if (pc.Count > 1) c.Children.Add(new Polyline { Points = pc, Stroke = b, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false }); };
            foreach (var q in l.GroupBy(x => Field206.RoundAt(st, x[0])))
            {
                var r = q.ToList();
                if (kind == "hold") { line(r.Select(x => new Point(X(x[0]), Y(x[1]))), P.Green); line(r.Select(x => new Point(X(x[0]), Y(x[2]))), P.Orange); int own = r.Count(x => x[3] == 1), foe = r.Count(x => x[3] == 0); if (own + foe > 0) says.Add("round " + (q.Key + 1) + ": you held it " + Math.Round(100.0 * own / (own + foe)) + "% of the time it was taken"); }
                else { bool us = r[r.Count - 1][2] == 1; line(r.Select(x => new Point(X(x[0]), Y(x[1]))), us ? P.Green : P.Orange); double best = r.Max(x => x[1]); says.Add((us ? "your attack" : "their attack") + " got to " + (kind != "push2" ? Math.Round(best) + "% of the way" : best > 100 ? "the cart, " + Math.Round(best - 100) + "% of the way" : Math.Round(best) + "% of the point")); }
            }
            s.Children.Add(Head206T("THE OBJECTIVE", (kind == "hold" ? "progress on the point" : kind == "push2" ? "bottom half = the point, top half = the cart" : "how far the cart got") + " · green = your team, orange = theirs")); s.Children.Add(ChartBox206(c)); if (says.Count > 0) s.Children.Add(Line206(Cap206(string.Join(", ", says)) + ".", 13, P.Text, 4)); return s;
        }
        static string Cap206(string t) { return t == "" ? t : t.Substring(0, 1).ToUpperInvariant() + t.Substring(1); }

        // ------------------------------------------------------------ damage and healing of both teams
        FrameworkElement FullOutput206(string id, You206.Game g)
        {
            var l = Field206.Rows(g.Raw, "ot", 7); if (l.Count < 5) return null; var dm = Field206.Steps(l, 1, 2); if (dm.Count < 4) return null; double h = 150, max = Math.Max(1, dm.Max(x => Math.Max(x[2], x[3]))); Func<double, double> X; Action<UIElement, double, double> put; var c = TimeChart206(id, g, h, out X, out put); Func<double, double> Y = v => 8 + (h - 34) * (1 - v / max);
            foreach (double v in new[] { 0, max }) { c.Children.Add(new Line { X1 = 40, X2 = c.Width - 10, Y1 = Y(v), Y2 = Y(v), Stroke = P.B("#FFFFFF", 0.12), StrokeThickness = 1 }); put(U.T(v >= 1000 ? Num(v / 1000, "0") + "k" : Num(v, "0"), 10, P.Dim2), 4, Y(v) - 7); }
            foreach (int k in new[] { 3, 2 }) c.Children.Add(new Polyline { Points = new PointCollection(dm.Select(x => new Point(X((x[0] + x[1]) / 2), Y(x[k])))), Stroke = k == 2 ? P.Green : P.Orange, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            var e = l[l.Count - 1]; var s = new StackPanel { Tag = "review:full:output" }; s.Children.Add(Head206T("DAMAGE OVER TIME", "each team's damage per minute · green = your team, orange = theirs")); s.Children.Add(ChartBox206(c));
            int more = dm.Count(x => x[2] > x[3]); s.Children.Add(Line206("Your team dealt " + Num(e[1], "#,0") + " damage to their " + Num(e[2], "#,0") + " and healed " + Num(e[3], "#,0") + " to their " + Num(e[4], "#,0") + ". You were ahead in damage " + Math.Round(100.0 * more / dm.Count) + "% of the match.", 13, P.Text, 4)); return s;
        }

        // ------------------------------------------------------------ everyone's ults and what they got
        FrameworkElement FullPayoff206(string id, You206.Game g)
        {
            var l = J.A(g.Raw, "ul").Select(J.Arr).Where(a => a.Length >= 5).Select(a => new { At = Review206.Raw(a[0]), Us = Review206.Raw(a[1]) == 1, Hero = Convert.ToString(a[2], CultureInfo.InvariantCulture), Kills = Review206.Raw(a[3]), Me = Review206.Raw(a[4]) == 1 }).Where(a => a.At >= 0 && a.At < 7200 && a.Kills >= 0 && a.Kills < 100 && Get(a.Hero) != null).OrderBy(a => a.At).Take(300).ToList(); if (l.Count < 3) return null;
            double h = 104; Func<double, double> X; Action<UIElement, double, double> put; var c = TimeChart206(id, g, h, out X, out put); put(U.T("you", 10, P.Green), 4, 18); put(U.T("them", 10, P.Orange), 4, 58); double lu = -99, lt = -99; int ru = 0, rt = 0;
            foreach (var u in l)
            {   // ults close together go on a second line of their lane
                double x = X(u.At) - 9; if (u.Us) { ru = x - lu < 20 ? 1 - ru : 0; lu = x; } else { rt = x - lt < 20 ? 1 - rt : 0; lt = x; } var hero = Get(u.Hero); var av = U.Avatar(hero, 18); av.Opacity = u.Kills > 0 ? 1 : 0.35; av.ToolTip = Clk206(u.At) + "  " + (u.Me ? "Your " : "") + hero.Name + (u.Me ? " ult: " : ": ") + Num(u.Kills, "0") + (u.Kills == 1 ? " kill" : " kills") + " for the team while it ran"; put(av, x, (u.Us ? 4 : 46) + (u.Us ? ru : rt) * 20);
            }
            var s = new StackPanel { Tag = "review:full:payoff" }; s.Children.Add(Head206T("EVERY ULT IN THE MATCH", "faded = no kill for that team while it ran · point at one for the number")); s.Children.Add(ChartBox206(c));
            Func<bool, string> side = us => { var q = l.Where(u => u.Us == us).ToList(); return q.Count + (q.Count == 1 ? " ult, " : " ults, ") + q.Count(u => u.Kills > 0) + " with a kill"; }; string t = "Your team: " + side(true) + ". Theirs: " + side(false) + ".";
            var best = l.Where(u => u.Us && u.Kills > 0).GroupBy(u => u.Hero).Select(q => new { H = q.Key, K = q.Average(u => u.Kills), N = q.Count() }).Where(q => q.N > 1).OrderByDescending(q => q.K).FirstOrDefault(); if (best != null) t += " On your side " + HeroNameOf(best.H) + " ults got the most, " + Num(best.K, "0.0") + " kills each."; s.Children.Add(Line206(t, 13, P.Text, 4)); return s;
        }

        // ------------------------------------------------------------ where you went, from above
        // x and y in metres onto a canvas of at most w by h; scale = pixels per metre
        static Func<double[], Point> Fit206(IEnumerable<double[]> pts, double w, double h, out double scale, out Size size)
        {
            var l = pts.ToList(); double x0 = l.Min(p => p[0]), x1 = l.Max(p => p[0]), y0 = l.Min(p => p[1]), y1 = l.Max(p => p[1]); bool turn = y1 - y0 > x1 - x0;   // the long side lies flat
            double a = Math.Max(20, turn ? y1 - y0 : x1 - x0), b = Math.Max(20, turn ? x1 - x0 : y1 - y0); double k = Math.Min((w - 40) / a, (h - 60) / b); scale = k; size = new Size(a * k + 40, b * k + 60);
            return p => new Point(20 + (turn ? p[1] - y0 : p[0] - x0) * k, 20 + (turn ? x1 - p[0] : p[1] - y0) * k);
        }
        static void ScaleBar206(Canvas c, double scale) { double m = new[] { 5.0, 10, 20, 50, 100 }.FirstOrDefault(v => v * scale >= 50); if (m == 0) m = 100; double y = c.Height - 14; c.Children.Add(new Line { X1 = 20, X2 = 20 + m * scale, Y1 = y, Y2 = y, Stroke = P.Dim, StrokeThickness = 2 }); var t = U.T(m + " m", 10, P.Dim); Canvas.SetLeft(t, 26 + m * scale); Canvas.SetTop(t, y - 8); c.Children.Add(t); }
        FrameworkElement FullTrack206(string id, You206.Game g)
        {
            var tr = Field206.Rows(g.Raw, "pos", 3); if (tr.Count < 10) return null; var st = Field206.RoundStarts(g.Raw); var rounds = tr.GroupBy(p => Field206.RoundAt(st, p[0])).OrderBy(q => q.Key).ToList(); int pick; if (!trackRound206.TryGetValue(id, out pick) || !rounds.Any(q => q.Key == pick)) pick = rounds[0].Key;
            var now = rounds.First(q => q.Key == pick).ToList(); double k; Size size; var at = Fit206(now.Select(p => new[] { p[1], p[2] }), narrow ? 760 : 1000, 380, out k, out size); var c = new Canvas { Width = size.Width, Height = size.Height, Background = P.B("#FFFFFF", 0.03) };
            foreach (var piece in Field206.Pieces(now)) if (piece.Count > 1) c.Children.Add(new Polyline { Points = new PointCollection(piece.Select(p => at(new[] { p[1], p[2] }))), Stroke = P.B("#C9CDD5", 0.55), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false }); else { var q = at(new[] { piece[0][1], piece[0][2] }); var dot = new Ellipse { Width = 4, Height = 4, Fill = P.B("#C9CDD5", 0.55) }; Canvas.SetLeft(dot, q.X - 2); Canvas.SetTop(dot, q.Y - 2); c.Children.Add(dot); }
            foreach (var e in g.Ev.Where(e => (e.Type == "kill" || e.Type == "death" || e.Type == "ult") && Field206.RoundAt(st, e.At) == pick)) { var p = Field206.At(now, e.At); if (p == null) continue; var q = at(p); var m = U.T(e.Type == "kill" ? "●" : e.Type == "death" ? "✕" : "◆", 14, e.Type == "kill" ? (Brush)P.Green : e.Type == "death" ? P.Orange : P.Yellow, FontWeights.Bold); m.ToolTip = Clk206(e.At) + "  " + (e.Type == "kill" ? "You killed " : e.Type == "death" ? "Killed by " : "You used your ult") + (e.Type == "ult" ? "" : e.Hero == "" ? "someone" : HeroNameOf(e.Hero)); Canvas.SetLeft(m, q.X - 6); Canvas.SetTop(m, q.Y - 10); c.Children.Add(m); }
            if (LooksAt206(id) && Field206.RoundAt(st, lookAt206) == pick) { var p = Field206.At(now, lookAt206); if (p != null) { var q = at(p); var ring = new Ellipse { Width = 28, Height = 28, Stroke = P.Yellow, StrokeThickness = 2.5, Tag = "look:ring" }; Canvas.SetLeft(ring, q.X - 14); Canvas.SetTop(ring, q.Y - 14); c.Children.Add(ring); } }
            ScaleBar206(c, k); var s = new StackPanel { Tag = "review:full:track" }; s.Children.Add(Head206T("WHERE YOU WENT", "from above, read every 5 s · ● your kill  ✕ death  ◆ ult"));
            if (rounds.Count > 1) { var w = U.Wrap(); w.Margin = new Thickness(0, 0, 0, 6); foreach (var q in rounds) { int n = q.Key; var b = U.SubTab("ROUND " + (n + 1), n == pick, () => { trackRound206[id] = n; InspectGame(id, "review"); }, 11); b.Tag = "track:round:" + n; w.Children.Add(b); } s.Children.Add(w); }
            double walked = Field206.Pieces(now).Sum(q => q.Skip(1).Select((p, i) => Math.Sqrt((p[1] - q[i][1]) * (p[1] - q[i][1]) + (p[2] - q[i][2]) * (p[2] - q[i][2]))).Sum()); s.Children.Add(ChartBox206(c)); s.Children.Add(Line206("At least " + Num(walked, "#,0") + " m covered in this " + (rounds.Count > 1 ? "round" : "match") + ". The replay file doesn't say where on the map picture this is, so it stands on its own.", 12, P.Dim, 4)); return s;
        }

        // ------------------------------------------------------------ MAPS: where you die, over every game that has a track
        FrameworkElement DeathMap206(string map)
        {
            var gs = OwnGames206().Where(g => g.Map != "" && MapSlug(g.Map) == MapSlug(map)).ToList(); var areas = Field206.Areas(gs).Where(a => a.Track.Count >= 10).Take(6).ToList(); if (areas.Count == 0) return null; int all = areas.Sum(a => a.Deaths.Count), n = areas.SelectMany(a => a.Games).Distinct().Count();
            var s = new StackPanel { Tag = "maps:deaths" }; s.Children.Add(Head206T("WHERE YOU DIE HERE", GamesN206(n) + " with a replay file · grey = where you walked · redder = more deaths")); int i = 0;
            foreach (var a in areas)
            {
                i++; double k; Size size; var at = Fit206(a.Track.Select(p => new[] { p[1], p[2] }), 640, 300, out k, out size); var c = new Canvas { Width = size.Width, Height = size.Height, Background = P.B("#FFFFFF", 0.03) }; Action<Point, double, Brush> dot = (q, r, b) => { var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = b, IsHitTestVisible = false }; Canvas.SetLeft(e, q.X - r); Canvas.SetTop(e, q.Y - r); c.Children.Add(e); };
                foreach (var p in a.Track.Take(3000)) dot(at(new[] { p[1], p[2] }), Math.Max(2.5, 2 * k), P.B("#C9CDD5", 0.10)); foreach (var p in a.Deaths) { var q = at(p); foreach (double m in new[] { 8.0, 5, 2.5 }) dot(q, m * k, P.B("#F2636F", 0.16)); }
                foreach (var p in a.Deaths) dot(at(p), 2, P.Text); ScaleBar206(c, k); if (areas.Count > 1) s.Children.Add(Line206("Area " + i + " · " + (a.Deaths.Count == 1 ? "1 death" : a.Deaths.Count + " deaths"), 12.5, P.Text, i == 1 ? 0 : 8)); s.Children.Add(ChartBox206(c));
                var w = Field206.Worst(a.Deaths); if (w != null && w[2] >= 3) s.Children.Add(Line206((int)w[2] + " of " + a.Deaths.Count + " deaths here are within 10 m of each other.", 12.5, P.Orange, 3));
            }
            if (n < 5) s.Children.Add(Line206("Only " + GamesN206(n) + " and " + (all == 1 ? "1 death" : all + " deaths") + " so far, so this isn't a pattern yet.", 12, P.Yellow, 4)); return s;
        }

        void Field206SelfTests(Action<string, Action> step)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<string, string> role = h => { var x = Get(h); return x == null ? "" : x.Role; };
            Func<string, object> raw = kind =>
            {
                var f = SampleReplay206(); var ob = new List<object>(); for (int t = 0; t <= 500; t += 5) ob.Add(kind == "hold" ? M206("time", t, "owner_team", t < 150 ? (object)null : 1, "teams", M206("1", M206("progress_percent", t / 10.0), "2", M206("progress_percent", t / 20.0)))
                    : M206("time", t, "attacking_team", t < 250 ? 1 : 2, "phase", "capture", "capture_percent", kind == "push" ? null : (object)(t < 150 ? 50 : 100), "teams", M206("1", M206("score", 0), "2", M206("score", 0)), "payload", M206("progress_percent", kind == "push" ? t / 5 : t < 180 ? 0 : 40)));
                f["objectives"] = ob.ToArray(); var r = Replay206.Read(ser.Serialize(f), "me"); if (!r.Ok) throw new Exception(r.Why); var d = M206("t", 1, "hero", "1036", "dur", r.Dur, "out", "loss", "map", "Test Map", "name", Replay206.Source, "evs", KeepEvents206(r.Events.ToArray())); foreach (var kv in r.Parts()) d[kv.Key] = kv.Value; return ser.DeserializeObject(ser.Serialize(d));
            };
            step("2.1 match page: objective, damage over time, every ult and your track are read right from a replay file", () =>
            {
                var o = raw("hold"); eq("kind", J.S(o, "obk"), "hold"); var ob = Field206.Rows(o, "ob", 4); eq("first point", string.Join(" ", ob[0]), "0 10 5 -1"); eq("owner", ob[ob.Count - 1][3], 1); var ot = Field206.Rows(o, "ot", 7); eq("damage only goes up", ot.Zip(ot.Skip(1), (a, b) => b[1] >= a[1] && b[2] >= a[2]).All(x => x), true); eq("damage first", ot[0][1] + " " + ot[0][5], "2000 1000");
                eq("push", J.S(raw("push"), "obk"), "push"); var p2 = Field206.Rows(raw("push2"), "ob", 3); eq("cart after the point", p2.Max(x => x[1]) + " " + p2[0][1], "140 50"); var ul = J.A(o, "ul").Select(J.Arr).ToList(); eq("ults", ul.Count + " " + ul[0][2] + " " + ul[0][3], "1 1036 2");
                eq("pieces", Field206.Pieces(new List<double[]> { new[] { 0.0, 0, 0 }, new[] { 5.0, 3, 0 }, new[] { 30.0, 3, 0 }, new[] { 35.0, 300, 0 } }).Count, 3); eq("no place while dead", Field206.At(new List<double[]> { new[] { 0.0, 1, 2 } }, 20) == null, true); eq("worst spot", Field206.Worst(new List<double[]> { new[] { 0.0, 0 }, new[] { 4.0, 0 }, new[] { 90.0, 0 } })[2], 2); eq("damaged rows left out", Field206.Rows(M206("ob", new object[] { new object[] { "x", 1, 2 }, 5, null, new object[] { 3, 1, 2 } }), "ob", 3).Count, 1);
                var a1 = You206.From("a", o, role, HeroNameOf); eq("areas", Field206.Areas(new[] { a1, a1 }).Sum(x => x.Deaths.Count), 2 * a1.Ev.Count(e => e.Type == "death"));
            });
            step("2.1 many replay files: a folder is opened, other files are left out, one line sums it up", () =>
            {
                eq("sum", ManyText206(6, new List<string> { "saved", "dup", "", "filled", "" }, 1, "a: ok\nb: dup\nc: too short\nd: ok\ne: damaged"), "6 replay files: 2 added, 1 already here, 1 to place by hand, 2 not saved.\nc: too short\ne: damaged"); string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-drop-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(dir);
                try { foreach (var f in new[] { "a.json", "b.JSON", "c.txt" }) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, f), "{}"); eq("files", DroppedReplays206(new[] { dir, System.IO.Path.Combine(dir, "a.json"), "x.png" }).Length, 2); eq("nothing", DroppedReplays206(null).Length, 0); } finally { System.IO.Directory.Delete(dir, true); }
            });
            step("2.1 match page: the new parts draw wide and narrow, a clicked moment marks the flow and the track, damaged records never crash", () =>
            {
                bool kn = narrow; string kl = lookId206; double ka = lookAt206; var rnd = new Random(21); try
                {
                    foreach (bool nw in new[] { false, true }) foreach (string kind in new[] { "hold", "push", "push2" })
                    {
                        narrow = nw; var o = raw(kind); var g = You206.From("x21", o, role, HeroNameOf); lookId206 = "x21"; lookAt206 = g.Ev.First(e => e.Type == "death").At; trackRound206["x21"] = Field206.RoundAt(Field206.RoundStarts(o), lookAt206); var parts = new[] { FullObjective206("x21", g), FullOutput206("x21", g), FullTrack206("x21", g), OwnFlow206("x21", g) }; if (parts.Any(p => p == null)) throw new Exception("missing part " + Array.IndexOf(parts, null)); if (FindTag206(parts[2], "look:ring") == null) throw new Exception("the clicked moment isn't on the track");
                        foreach (var p in parts) { p.Measure(new Size(nw ? 700 : 1200, 4000)); p.Arrange(new Rect(0, 0, nw ? 700 : 1200, 4000)); }
                        for (int i = 0; i < 30; i++) { var b = Break206(o, rnd, i % 2 == 0 ? 0.03 : 0.15); var bg = You206.From("x21", b, role, HeroNameOf); if (bg == null) continue; FullObjective206("x21", bg); FullOutput206("x21", bg); FullPayoff206("x21", bg); FullTrack206("x21", bg); }
                    }
                } finally { narrow = kn; lookId206 = kl; lookAt206 = ka; trackRound206.Remove("x21"); }
            });
        }
    }
}
