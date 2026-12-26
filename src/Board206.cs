// Timestream 2.0.6: the whole match from a replay file you imported (Replay206.cs): everyone's impact in that one game, which heroes they
// played, and who was ahead when (user, 2026-12-22: "see everyones impact in that sole game on the scoreboard, as well as who everyone played").
// Other players are a side, hero IDs and numbers of this one game. No names, no player IDs, nothing looked up anywhere.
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
    internal static class Board206
    {
        internal class Row { public bool Mine, Me; public string Hero = "", Role = "", Award = ""; public List<string> Heroes = new List<string>(); public double K, D, A, Fh, Dmg, Heal, Tk, First, FirstDown, Won, Ults, UltKills, Points = double.NaN; public int Place;
            public HashSet<string> No = new HashSet<string>();   // numbers nobody read for this player (a screen can't show them all): shown as a dash, never as 0
            internal bool Has(string keys) { return keys.Split(' ').All(k => !No.Contains(k)); } }
        internal const double Cap = 5;
        static double Z(double v) { return double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1e8 ? 0 : v; }
        // Our own rule, the same for all 12. Per 10 minutes: final hit 1, a kill you helped with 0.5, assist 0.25, final hit in a won fight 0.5 more,
        // a fight's first kill 0.5 more, death -1, first on the team to die in a lost fight -1. Then damage + healing against the others who
        // played the same role in this game: 10% = 1 point, 5 at most.
        internal static List<Row> Read(object raw, double dur, Func<string, string> roleOf)
        {
            var o = new List<Row>(); bool most = Timeline206.Cover(raw) >= Timeline206.Enough;
            foreach (var x in J.A(raw, "lob").Take(24))
            {
                var r = new Row { Award = Timeline206.Aw(J.S(x, "aw")), Mine = J.N(x, "s") == 1, Me = J.N(x, "me") == 1, Heroes = J.A(x, "h").Select(h => Convert.ToString(h, CultureInfo.InvariantCulture)).Where(h => h.Length == 4 && h.All(char.IsDigit)).ToList(), K = Z(J.N(x, "k")), D = Z(J.N(x, "d")), A = Z(J.N(x, "a")), Fh = Z(J.N(x, "fh")), Dmg = Z(J.N(x, "dmg")), Heal = Z(J.N(x, "heal")), Tk = Z(J.N(x, "tk")), First = Z(J.N(x, "fk")), FirstDown = Z(J.N(x, "fd")), Won = Z(J.N(x, "kw")), Ults = Z(J.N(x, "u")), UltKills = Z(J.N(x, "uk")) };
                foreach (var q in new[] { "k", "d", "a", "fh", "dmg", "heal", "tk", "fk", "fd", "kw", "u", "uk" }) if (double.IsNaN(J.N(x, q)) || !most && (q == "fk" || q == "fd" || q == "kw")) r.No.Add(q);
                if (!most) r.First = r.FirstDown = r.Won = 0;
                if (r.Heroes.Count == 0 && J.G(raw, "seen") == null) continue; if (r.Heroes.Count > 0) { r.Hero = r.Heroes[0]; r.Role = roleOf(r.Hero) ?? ""; } o.Add(r);   // read off a screen: a player whose portrait wasn't recognized still counts
            }
            if (!(dur >= 120)) return o; double per = 600 / dur;
            var full = o.Where(r => r.Has("k d a fh dmg heal")).ToList();   // a player with a number missing gets no impact: it would read as playing badly
            foreach (var r in full)
            {
                var same = full.Where(x => !ReferenceEquals(x, r) && x.Role == r.Role && r.Role != "").ToList(); if (same.Count < 2) same = full.Where(x => !ReferenceEquals(x, r)).ToList(); double avg = same.Count == 0 ? 0 : same.Average(x => x.Dmg + x.Heal);
                r.Points = per * (r.Fh + 0.5 * Math.Max(0, r.K - r.Fh) + 0.25 * r.A + 0.5 * r.Won + 0.5 * r.First - r.D - r.FirstDown) + (avg > 0 ? Math.Max(-Cap, Math.Min(Cap, ((r.Dmg + r.Heal) / avg - 1) * 10)) : 0);
            }
            foreach (var r in full) r.Place = 1 + full.Count(x => x.Points > r.Points + 1e-9); return o;
        }
        // {second, your team's lead in kills} after every kill
        internal static List<double[]> Lead(object raw)
        {
            var o = new List<double[]>(); double n = 0; foreach (var x in J.A(raw, "kl").Select(J.Arr).Where(a => a.Length >= 2).Select(a => new[] { Review206.Raw(a[0]), Review206.Raw(a[1]) }).Where(a => a[0] >= 0 && a[0] < 7200 && Math.Abs(a[1]) == 1).OrderBy(a => a[0]).Take(1000)) { n += x[1]; o.Add(new[] { x[0], n }); } return o;
        }
    }

    public partial class MainWindow
    {
        List<Board206.Row> BoardOf206(You206.Game g) { return Board206.Read(g.Raw, g.Dur, h => { var x = Get(h); return x == null ? "" : x.Role; }); }
        string BoardName206(string h) { return h == "" ? "Hero not recognized" : HeroNameOf(h); }
        FrameworkElement OwnBoard206(string id, You206.Game g)
        {
            var all = BoardOf206(g); if (all.Count < 2) return null; var s = new StackPanel { Tag = "review:own:board" }; s.Children.Add(Head206T("SCOREBOARD", all.Any(r => !double.IsNaN(r.Points)) ? "everyone's impact in this one game · heroes in the order of how much they did on them" : ""));
            var me = all.FirstOrDefault(r => r.Me); if (me != null && me.Place > 0 && all.Count(r => r.Place > 0) >= 4)
            {
                var team = all.Where(r => r.Mine).OrderBy(r => r.Place).ToList(); var top = all.Where(r => r.Place > 0).OrderBy(r => r.Place).First(); int placed = all.Count(r => r.Place > 0); int rank = team.Count(r => r.Points > me.Points + 1e-9) + 1;
                s.Children.Add(Line206("You were #" + me.Place + " of " + placed + ", and #" + rank + " on your team." + (top.Me ? " Nobody did more." : " Most impact: " + BoardName206(top.Hero) + (top.Mine ? " on your team." : " on their team.")), 13.5, P.Text, 0));
            }
            Func<Board206.Row, string, double, string> num = (r, k, v) => r.Has(k) ? Num(v, "#,0") : "–"; Func<string, bool> any = k => all.Any(r => r.Has(k));
            // a column nobody has a number for isn't there: a replay file knows ults, a screen doesn't
            var cs = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("K / D / A", 1) }; bool imp = all.Any(r => !double.IsNaN(r.Points)); var vs = new List<Func<Board206.Row, string>> { r => num(r, "k", r.K) + " / " + num(r, "d", r.D) + " / " + num(r, "a", r.A) };
            if (imp) { cs.Insert(0, new KeyValuePair<string, double>("GAME IMPACT", narrow ? 0.8 : 0.7)); vs.Insert(0, r => double.IsNaN(r.Points) ? "–" : Pts206(r.Points)); }
            Action<string, double, Func<Board206.Row, string>> col = (n, w, v) => { cs.Add(new KeyValuePair<string, double>(n, w)); vs.Add(v); };
            if (!narrow && any("fh")) col("FINAL HITS", 0.6, r => num(r, "fh", r.Fh)); col("DAMAGE", narrow ? 0.9 : 0.8, r => num(r, "dmg", r.Dmg)); col("HEALING", narrow ? 0.9 : 0.8, r => num(r, "heal", r.Heal));
            if (!narrow && any("tk")) col("TAKEN", 0.8, r => num(r, "tk", r.Tk)); if (!narrow && any("fk")) col("FIRST KILLS", 0.6, r => num(r, "fk", r.First)); if (!narrow && any("u")) col("ULTS", 0.5, r => num(r, "u", r.Ults));
            Func<Grid> cols = () => U.Cols(new[] { -34.0, narrow ? 1.5 : 1.7 }.Concat(cs.Select(x => x.Value)).ToArray());
            foreach (bool mine in new[] { true, false })
            {
                var rows = all.Where(r => r.Mine == mine).OrderBy(r => r.Place > 0 ? r.Place : 99).ThenByDescending(r => r.Dmg + r.Heal).ToList(); if (rows.Count == 0) continue;
                var h = cols(); h.Children.Add(CellH206("#", 0, false)); var t = U.T(mine ? "YOUR TEAM" : "ENEMY TEAM", 11, mine ? P.Blue : P.Red, FontWeights.Bold); h.Children.Add(U.At(t, 1)); int c = 2; foreach (var n in cs) h.Children.Add(CellH206(n.Key, c++));
                var hb = HoverRow(h); hb.Margin = new Thickness(-6, 8, -6, 1); s.Children.Add(hb);
                foreach (var r in rows)
                {
                    var g1 = cols(); Brush fg = r.Me ? (Brush)P.Yellow : P.Text; g1.Children.Add(Cell206(r.Place > 0 ? r.Place.ToString() : "", r.Place == 1 ? (Brush)P.Yellow : P.Dim, 0, false, r.Place == 1));
                    var nm = U.Row(); foreach (var hid in r.Heroes.Take(narrow ? 3 : 5)) { var he = Get(hid); if (he == null) continue; var av = U.Avatar(he, nm.Children.Count == 0 ? 24 : 18); av.Margin = new Thickness(0, 0, 4, 0); av.VerticalAlignment = VerticalAlignment.Center; av.ToolTip = he.Name; nm.Children.Add(av); }
                    var nt = U.T((r.Me ? "You · " : "") + BoardName206(r.Hero), 12.5, fg, r.Me ? FontWeights.Bold : FontWeights.Normal); nt.VerticalAlignment = VerticalAlignment.Center; nt.Margin = new Thickness(4, 0, 0, 0); nm.Children.Add(nt); if (r.Award != "") { var aw = U.T(r.Award, 11, r.Award == "MVP" ? (Brush)P.Yellow : P.Dim, FontWeights.Bold); aw.VerticalAlignment = VerticalAlignment.Center; aw.Margin = new Thickness(7, 0, 0, 0); aw.Tag = "board206:award"; aw.ToolTip = r.Award == "MVP" ? "Best player of the match" : "Best player of the losing team"; nm.Children.Add(aw); } g1.Children.Add(U.At(nm, 1));
                    var v = vs.Select(q => q(r)).ToList();
                    for (int i = 0; i < v.Count; i++) g1.Children.Add(Cell206(v[i], imp && i == 0 ? (r.Points >= 0 ? (Brush)P.Green : r.Points < 0 ? P.Orange : P.Dim) : fg, i + 2, true, imp && i == 0));
                    var row = HoverRow(g1); row.Tag = r.Me ? "board206:me" : "board206:row"; string hero = r.Hero;
                    row.ToolTip = (r.Heroes.Count == 0 ? BoardName206("") : string.Join(", ", r.Heroes.Select(HeroNameOf))) + (r.Has("fh") ? "\n" + r.Fh + (r.Fh == 1 ? " final hit" : " final hits") + (r.Has("kw") ? ", " + r.Won + " of them in fights their team won" : "") : "") + (r.Has("fk fd") ? "\n" + r.First + (r.First == 1 ? " first kill ·" : " first kills ·") + " first to die in a lost fight: " + r.FirstDown : "") + (r.Has("u tk") ? "\n" + r.Ults + (r.Ults == 1 ? " ult ·" : " ults ·") + " " + Num(r.Tk, "#,0") + " damage taken" : "") + (r.Has("k d a fh dmg heal") ? "" : "\nA number of theirs couldn't be read, so they get no impact") + (r.Mine || hero == "" ? "" : "\nClick: how to beat " + HeroNameOf(hero));
                    if (!r.Mine && Get(hero) != null) U.Click(row, () => { sel = hero; Show("heroes"); }); s.Children.Add(row);
                }
            }
            double left = J.N(g.Raw, "left"); if (imp || left > 0) s.Children.Add(Line206((imp ? "Game impact is Timestream's own count, per 10 minutes and the same for everyone: kills, assists and fights won, minus deaths, plus damage and healing against others in the same role in this game." : "") + (left > 0 ? " " + left + (left == 1 ? " player who left isn't" : " players who left aren't") + " listed." : ""), 11.5, P.Dim2, 6)); return s;
        }
        // SCOREBOARD tab: the replay's board when there is one, else what was there before
        FrameworkElement BoardTab206(string id) { var g = OwnGame206(id); return g == null ? null : Safe("scoreboard", () => OwnBoard206(id, g)) as FrameworkElement; }

        // ------------ HOW THE MATCH WENT: your team's lead in kills, with fights, rounds and your own moments
        FrameworkElement OwnFlow206(string id, You206.Game g)
        {
            var l = Board206.Lead(g.Raw); if (l.Count < 4 || !(g.Dur >= 60)) return null; double w = narrow ? 760 : 1180, h = 170, top = 8, bot = 34, dur = Math.Max(g.Dur, l[l.Count - 1][0]); double hi = Math.Max(1, l.Max(x => x[1])), lo = Math.Min(-1, l.Min(x => x[1]));
            Func<double, double> X = t => 40 + (w - 50) * Math.Max(0, Math.Min(1, t / dur)), Y = v => top + (h - top - bot) * (hi - v) / (hi - lo); var c = new Canvas { Width = w, Height = h, Tag = "review:flow" };
            Action<UIElement, double, double> put = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); };
            var sn = J.G(g.Raw, "seen"); if (sn != null) foreach (var q in new[] { new[] { 0, J.N(sn, "from") }, new[] { J.N(sn, "to"), dur } }) if (q[1] - q[0] > 15) put(new Rectangle { Width = X(q[1]) - X(q[0]), Height = h - top - bot, Fill = P.B("#FFFFFF", 0.05), ToolTip = "Not watched" }, X(q[0]), top);
            foreach (var f in g.Read.Fights.Where(f => f.Timed && f.Won.HasValue)) { string tip = "Fight " + f.N + ", " + Clk206(f.Start) + ": " + (f.Won.Value ? "won" : "lost") + (double.IsNaN(f.For) || double.IsNaN(f.Against) ? "" : " " + f.For + "-" + f.Against); put(new Rectangle { Width = Math.Max(3, X(f.End) - X(f.Start)), Height = h - top - bot, Fill = f.Won.Value ? P.Green : P.Red, Opacity = 0.10, ToolTip = tip }, X(f.Start), top); }
            c.Children.Add(new Line { X1 = X(0), X2 = X(dur), Y1 = Y(0), Y2 = Y(0), Stroke = P.B("#FFFFFF", 0.25), StrokeThickness = 1, IsHitTestVisible = false });
            foreach (var x in J.A(g.Raw, "rounds").Select((x, i) => new { At = J.N(x, "at"), N = i + 1, W = J.N(x, "w") }).Where(x => (x.At > 0 || x.At == 0 && !double.IsNaN(x.W)) && x.At < dur)) { if (x.At > 0) c.Children.Add(new Line { X1 = X(x.At), X2 = X(x.At), Y1 = top, Y2 = h - bot, Stroke = P.B("#FFFFFF", 0.35), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 } }); put(U.T("ROUND " + x.N + (x.W == 1 ? " WON" : x.W == 0 ? " LOST" : ""), 10, x.W == 1 ? (Brush)P.Green : x.W == 0 ? P.Red : P.Dim), X(x.At) + 4, top - 4); }
            var pts = new PointCollection { new Point(X(0), Y(0)) }; double was = 0; foreach (var x in l) { pts.Add(new Point(X(x[0]), Y(was))); pts.Add(new Point(X(x[0]), Y(x[1]))); was = x[1]; } pts.Add(new Point(X(dur), Y(was)));
            c.Children.Add(new Polyline { Points = pts, Stroke = P.Text, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            if (Y(0) - Y(hi) > 14) put(U.T("+" + hi, 11, P.Green), 4, Y(hi) - 6); put(U.T("0", 11, P.Dim), 14, Y(0) - 8); if (Y(lo) - Y(0) > 14) put(U.T("−" + Math.Abs(lo), 11, P.Orange), 4, Y(lo) - 10);
            foreach (var e in g.Ev.Where(e => e.Type == "kill" || e.Type == "death" || e.Type == "ult")) { string what = e.Type == "kill" ? "You killed " : e.Type == "death" ? "Killed by " : "You used your ult"; var m = U.T(e.Type == "kill" ? "●" : e.Type == "death" ? "✕" : "◆", 11, e.Type == "kill" ? (Brush)P.Green : e.Type == "death" ? P.Orange : P.Yellow, FontWeights.Bold); m.ToolTip = Clk206(e.At) + "  " + what + (e.Type == "ult" ? "" : e.Hero != "" ? HeroNameOf(e.Hero) : e.Type == "kill" || !(J.N(g.Raw, "left") > 0) ? "someone" : "someone who left"); put(m, X(e.At) - 5, h - bot + (e.Type == "ult" ? 0 : 1)); }
            for (double t = 0; t <= dur; t += dur > 900 ? 120 : 60) put(U.T(CoachsRead.Clock(t), 10, P.Dim2), X(t) - 9, h - 15);
            var s = new StackPanel { Tag = "review:own:flow" }; s.Children.Add(Head206T("HOW THE MATCH WENT", Timeline206.Cover(g.Raw) < Timeline206.Enough ? "lead in the kills that were seen · grey = not watched · ● your kill  ✕ death  ◆ ult" : narrow ? "lead in kills · green / red = fight won / lost · ● your kill  ✕ death  ◆ ult" : "your team's lead in kills · green / red = fights won / lost · below: ● your kill  ✕ your death  ◆ your ult")); s.Children.Add(new Viewbox { Child = c, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            if (LooksAt206(id)) c.Children.Add(new Line { X1 = X(lookAt206), X2 = X(lookAt206), Y1 = 0, Y2 = h - 18, Stroke = P.Yellow, StrokeThickness = 2, Tag = "look:line" });
            var sw = Swing206(g); if (sw != "") s.Children.Add(Line206(sw, 13, P.Text, 4)); return s;
        }
        // the fight that moved the lead most, and what you did in it
        internal static string Swing206(You206.Game g)
        {
            var f = g.Read.Fights.Where(x => x.Timed && x.Won.HasValue && x.For >= 0 && x.Against >= 0).OrderByDescending(x => Math.Abs(x.For - x.Against)).ThenBy(x => x.Start).FirstOrDefault(); if (f == null || Math.Abs(f.For - f.Against) < 3) return "";
            string you = f.Kills + f.Deaths == 0 ? "you had no kill and didn't die" : (f.Kills > 0 ? "you got " + f.Kills + (f.Kills == 1 ? " kill" : " kills") : "you had no kill") + (f.Deaths == 0 ? "" : f.Deaths == 1 ? " and died" : " and died " + f.Deaths + " times");
            return "Biggest swing: fight " + f.N + " at " + Clk206(f.Start) + ", " + (f.Won.Value ? "won " : "lost ") + f.For + "-" + f.Against + ". In it, " + you + ".";
        }

        void Board206SelfTests(Action<string, Action> step)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<string, string> role = h => { var x = Get(h); return x == null ? "" : x.Role; }; Func<Replay206, object> raw = r => ser.DeserializeObject(ser.Serialize(M206("t", 1, "hero", "1036", "dur", r.Dur, "out", "loss", "name", Replay206.Source, "evs", KeepEvents206(r.Events.ToArray()), "lob", r.Lobby.ToArray(), "kl", r.Lead.ToArray(), "rounds", r.Rounds.ToArray(), "tm", r.Team)));
            string good = ser.Serialize(SampleReplay206());
            step("2.0.6 scoreboard: all players, sides, first kills, won-fight kills and impact are counted right, no names or IDs", () =>
            {
                var r = Replay206.Read(good, "me"); var o = raw(r); string t = ser.Serialize(o); foreach (var s in new[] { "Secret", "\"e1\"", "\"m1\"", "uid" }) if (t.Contains(s)) throw new Exception("has " + s);
                var b = Board206.Read(o, 300, role); eq("players", b.Count + " " + b.Count(x => x.Mine) + " " + b.Count(x => x.Me), "5 3 1"); var me = b.First(x => x.Me); eq("you", me.Hero + " " + me.K + "/" + me.D + "/" + me.A + " fh" + me.Fh + " first" + me.First + " down" + me.FirstDown + " won" + me.Won + " ults" + me.Ults, "1036 3/2/1 fh3 first1 down1 won2 ults1");
                eq("team kills add up", b.Where(x => x.Mine).Sum(x => x.Fh) + "-" + b.Where(x => !x.Mine).Sum(x => x.Fh), "5-5"); eq("places", b.All(x => x.Place >= 1 && x.Place <= 5) && b.Count(x => x.Place == 1) >= 1, true);
                double outp = me.Points - 2 * (3 + 0.25 + 1 + 0.5 - 2 - 1); if (Math.Abs(outp) > 5.0001) throw new Exception("points: " + me.Points); eq("too short, no points", double.IsNaN(Board206.Read(o, 60, role)[0].Points), true);
                var l = Board206.Lead(o); eq("lead", string.Join(" ", l.Select(x => x[0] + ":" + x[1])), "10:1 14:2 20:1 22:2 60:1 65:0 100:-1 133:0 136:1 145:0");
            });
            step("2.0.6 scoreboard and match flow: on screen wide and narrow, fall back without a replay, 200 damaged sets never crash", () =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c))); var r = Replay206.Read(good, "me"); var src = raw(r); bool k = narrow; var rnd = new Random(207);
                Action<object, bool> show = (o, must) => { var g = You206.From("x", o, role, HeroNameOf); if (g == null) return; foreach (var el in new[] { OwnBoard206("x", g), OwnFlow206("x", g), OwnLine206("x", g) }) { if (el == null) { if (must) throw new Exception("a part is missing"); continue; } el.Measure(new Size(narrow ? 700 : 1200, 2000)); el.Arrange(new Rect(0, 0, narrow ? 700 : 1200, 2000)); foreach (var t in tree(el).OfType<TextBlock>().Select(x => x.Text ?? "")) if (t.Contains("NaN") || t.Contains("∞")) throw new Exception("shows " + t); } };
                ((Dictionary<string, object>)J.A(src, "lob")[0])["aw"] = "MVP"; var ob = OwnBoard206("x", You206.From("x", src, role, HeroNameOf)); eq("one MVP on the scoreboard", tree(ob).OfType<TextBlock>().Count(x => x.Tag as string == "board206:award" && x.Text == "MVP"), 1);
                try { foreach (bool nw in new[] { false, true }) { narrow = nw; show(src, true); for (int i = 0; i < 100; i++) try { show(Break206(src, rnd, i % 2 == 0 ? 0.02 : 0.1), false); } catch (Exception ex) { throw new Exception("set " + i + ": " + ex); } } } finally { narrow = k; }
                eq("no replay, no board", BoardTab206("nothing_1") == null, true); eq("scoreboard-only file", OwnBoard206("x", You206.From("x", M206("t", 1, "hero", "1036", "dur", 300), role, HeroNameOf)) == null, true);
            });
        }
    }
}
