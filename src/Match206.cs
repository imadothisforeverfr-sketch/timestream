// Timestream 2.0.6: the full match page for a game with a replay file (user, 2026-12-22: "keep going until the full page is done").
// Coach's read first, then how the match went, the scoreboard, where you stood, every death, every ult, every fight, and who killed whom.
// All from the record Replay206.cs saved on this PC: heroes and numbers of this one game, no names.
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
    internal static class Match206
    {
        internal class KillRow { public double At; public bool Ours; public int By = -1, Of = -1; public string ByHero = "", OfHero = ""; }
        internal class FightRow { public double Start, End, Us, Them, DmgUs, DmgThem, HealUs, HealThem, MyDmg; public int W; public KillRow First; public bool HasDmg, HasUlts; public List<string> UltsUs = new List<string>(), UltsThem = new List<string>(); }
        internal class Stand { public string Name = "", Value = "", Best = ""; public int Place, Of; }
        static string H(object v) { string s = Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""; return s.Length == 4 && s.All(char.IsDigit) ? s : ""; }
        static double Z(double v) { return double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1e8 ? 0 : v; }
        static int I(object v) { double d = Review206.Raw(v); return d >= 0 && d < 24 ? (int)d : -1; }
        internal static List<KillRow> Kills(object raw)
        {
            return J.A(raw, "kl").Select(J.Arr).Where(a => a.Length >= 6 && Review206.Raw(a[0]) >= 0 && Review206.Raw(a[0]) < 7200 && Math.Abs(Review206.Raw(a[1])) == 1).Take(1000)
                .Select(a => new KillRow { At = Review206.Raw(a[0]), Ours = Review206.Raw(a[1]) > 0, By = I(a[2]), Of = I(a[3]), ByHero = H(a[4]), OfHero = H(a[5]) }).OrderBy(k => k.At).ToList();
        }
        internal static List<FightRow> Fights(object raw)
        {
            var kills = Kills(raw); var o = new List<FightRow>();
            foreach (var x in J.A(raw, "ft").Take(200))
            {
                double s = J.N(x, "s"), e = J.N(x, "e"), w = J.N(x, "w"); if (!(s >= 0 && e >= s && e < 7200)) continue; var f = new FightRow { Start = s, End = e, W = w == 1 ? 1 : w == 0 ? 0 : -1, Us = Z(J.N(x, "us")), Them = Z(J.N(x, "th")), DmgUs = Z(J.N(x, "du")), DmgThem = Z(J.N(x, "dt")), HealUs = Z(J.N(x, "hu")), HealThem = Z(J.N(x, "ht")), MyDmg = Z(J.N(x, "me")), HasDmg = J.G(x, "du") != null && J.G(x, "dt") != null, HasUlts = J.G(x, "uu") != null || J.G(x, "ut") != null };
                f.UltsUs = J.A(x, "uu").Select(H).Where(h => h != "").Take(12).ToList(); f.UltsThem = J.A(x, "ut").Select(H).Where(h => h != "").Take(12).ToList(); f.First = kills.FirstOrDefault(k => k.At >= s - 0.05 && k.At <= e + 0.05); o.Add(f);
            }
            return o.OrderBy(f => f.Start).ToList();
        }
        // your place among everyone in this match, one thing at a time. Ties share a place.
        internal static List<Stand> Standing(List<Board206.Row> all, Func<string, string> name, object raw = null)
        {
            var me = all.FirstOrDefault(r => r.Me); var o = new List<Stand>(); if (me == null || all.Count < 4) return o; double tu = all.Where(r => r.Mine).Sum(r => r.Fh), tt = all.Where(r => !r.Mine).Sum(r => r.Fh); double ku = J.N(J.G(raw, "tm"), "us"), kt = J.N(J.G(raw, "tm"), "them"); if (ku > 0) tu = ku; if (kt > 0) tt = kt; bool sums = ku > 0 && kt > 0 || all.All(r => r.Has("fh"));   // the team's real kill count, the same one YOUR NUMBERS uses
            Action<string, string, List<Board206.Row>, Func<Board206.Row, double>, bool, string> add = (n, keys, l, v, more, fmt) =>
            {
                if (!me.Has(keys)) return; l = l.Where(r => r.Has(keys)).ToList(); if (l.Count < 3 || l.All(r => v(r) == v(me))) return; Func<double, string> f = d => d.ToString(fmt, CultureInfo.InvariantCulture); var best = more ? l.OrderByDescending(v).First() : l.OrderBy(v).First(); double mv = v(me);
                o.Add(new Stand { Name = n, Value = f(mv), Of = l.Count, Place = 1 + l.Count(r => more ? v(r) > mv : v(r) < mv), Best = v(best) == mv ? "best in the match" : "best: " + f(v(best)) + " (" + name(best.Hero) + ")" });
            };
            if (sums) add("KILLS YOU HAD A PART IN", "k a", all, r => (r.Mine ? tu : tt) > 0 ? Math.Min(100, Math.Round(100 * (r.K + r.A) / (r.Mine ? tu : tt))) : 0, true, "0'%'"); add("FINAL HITS", "fh", all, r => r.Fh, true, "0"); add("FIRST KILLS OF A FIGHT", "fk", all, r => r.First, true, "0"); add("FEWEST DEATHS", "d", all, r => r.D, false, "0");
            var role = all.Where(r => r.Role == me.Role).ToList(); string rn = me.Role == "" ? "" : ", " + me.Role.ToUpperInvariant() + "S"; if (me.Role == "Strategist") add("HEALING" + rn, "heal", role, r => r.Heal, true, "#,0"); add("DAMAGE" + (role.Count >= 3 ? rn : ""), "dmg", role.Count >= 3 ? role : all, r => r.Dmg, true, "#,0"); add("KILLS DURING ULTS", "uk", all, r => r.UltKills, true, "0"); return o;
        }
        // what stands out about one death, worst first
        internal static List<KeyValuePair<string, bool>> DeathNotes(You206.Game g, FightEvent206 d)
        {
            var o = new List<KeyValuePair<string, bool>>(); Action<string, bool> add = (t, good) => o.Add(new KeyValuePair<string, bool>(t, good)); var kills = g.Ev.Where(e => e.Type == "kill").ToList();
            if (d.Them - d.Us >= FightEngine206.Down) add("fight was already going wrong", false); var f = g.Read.Fights.FirstOrDefault(x => d.At >= x.Start - 1 && d.At <= x.End + 1); if (f != null && f.Open == -1 && !g.Ev.Any(e => e.Type == "death" && e.At < d.At && e.At >= f.Start - 1)) add("first on your team", false);
            if (d.Life >= 0 && d.Life <= 15) add("just back from respawn", false); if (d.Near >= FightEngine206.Far) add("far from your team", false);
            var ready = g.Ev.Where(e => (e.Type == "ready" || e.Type == "ult") && e.At <= d.At).OrderBy(e => e.At).LastOrDefault(); if (ready != null && ready.Type == "ready" && d.At - ready.At >= FightEngine206.Idle && !FightEngine206.Pressed(g.Ev, d.At)) add("ult unused", false);
            if (kills.Any(k => Math.Abs(k.At - d.At) <= FightEngine206.Trade)) add("got a kill back", true); return o;
        }
    }

    public partial class MainWindow
    {
        internal static bool HasFull206(You206.Game g) { return J.A(g.Raw, "ft").Length > 0 && J.A(g.Raw, "lob").Length > 1; }
        readonly HashSet<string> matchOpen206 = new HashSet<string>();   // opened fights and "show all", for this visit
        // the whole page, in reading order
        IEnumerable<Func<string, You206.Game, FrameworkElement>> FullParts206() { return new Func<string, You206.Game, FrameworkElement>[] { Turn303, FullCoach206, FullTeam303, FullViewer303, FightPlayer303, Clips303, OwnFlow206, FullObjective206, FullOutput206, OwnBoard206, OwnScore206, FullStand206, OwnShare303, OwnWays303, OwnLine206, FullDeaths206, FullTrack206, FullUlts206, FullPayoff206, FullFights206, FullMatrix206, OwnAbilities206 }; }
        static readonly string[][] FullJumps206 = { new[] { "review:full:coach", "COACH'S READ" }, new[] { "review:full:team", "YOUR TEAM" }, new[] { "review:full:viewer", "REPLAY VIEWER" }, new[] { "review:full:fight", "FIGHT PLAYER" }, new[] { "review:own:flow", "MATCH FLOW" }, new[] { "review:full:objective", "OBJECTIVE" }, new[] { "review:full:output", "DAMAGE" }, new[] { "review:own:board", "SCOREBOARD" }, new[] { "review:own:score", "MATCH SCORE" }, new[] { "review:own:share", "TEAM SHARE" }, new[] { "review:own:ways", "ABILITIES" }, new[] { "review:own:line", "NUMBERS" }, new[] { "review:full:deaths", "DEATHS" }, new[] { "review:full:track", "YOUR TRACK" }, new[] { "review:full:ults", "ULTS" }, new[] { "review:full:fights", "FIGHTS" }, new[] { "review:full:matrix", "WHO KILLED WHOM" } };
        FrameworkElement JumpBar206(Panel page)
        {
            var w = U.Wrap(); w.Tag = "review:jump"; w.Margin = new Thickness(0, 2, 0, 2);
            foreach (var j in FullJumps206) { string tag = j[0]; if (!page.Children.OfType<FrameworkElement>().Any(x => Equals(x.Tag, tag))) continue; var c = U.Chip(Sentence(j[1]), P.Dim, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.12), 11); c.Margin = new Thickness(0, 0, 6, 4); c.Tag = "review:jump:" + tag; c.ToolTip = "Go to this part"; U.Click(c, () => { var el = page.Children.OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, tag)); if (el != null) el.BringIntoView(new Rect(0, 0, Math.Max(1, el.ActualWidth), Math.Max(1, content.ActualHeight - 40))); }); w.Children.Add(c); }
            return w.Children.Count > 2 ? w : null;
        }
        FrameworkElement FullCoach206(string id, You206.Game g)
        {
            var all = g.Read.Findings.Where(f => !IsWrong206(id, f)).ToList(); var wrong = WrongLine206(id); if (all.Count == 0 && wrong == null) return null; var s = new StackPanel { Tag = "review:full:coach" }; bool open = matchOpen206.Contains(id + ":coach");
            // what to fix first, and at least one thing that worked
            var bad = all.Where(f => !f.Good).GroupBy(f => f.Tag).Select(q => q.First()).ToList(); var good = all.Where(f => f.Good).GroupBy(f => f.Tag).Select(q => q.First()).ToList(); var pick = bad.Take(good.Count > 0 ? 2 : 3).Concat(good).Take(3).ToList();
            s.Children.Add(Head206T("COACH'S READ", all.Count == 0 ? "nothing stands out" : bad.Count > 0 ? "what to fix first, and what worked" : "nothing big to fix in this one")); foreach (var f in open ? all : pick) s.Children.Add(FindingCard206(id, f));
            if (all.Count > pick.Count) { var b = U.T(open ? "▴ show less" : "▾ show all " + all.Count, 12, P.Yellow); b.Margin = new Thickness(0, 4, 0, 0); b.Tag = "review:full:all"; b.HorizontalAlignment = HorizontalAlignment.Left; U.Click(b, () => { if (!matchOpen206.Remove(id + ":coach")) matchOpen206.Add(id + ":coach"); InspectGame(id, "review"); }); s.Children.Add(b); }
            if (wrong != null) s.Children.Add(wrong); return s;
        }
        FrameworkElement FullStand206(string id, You206.Game g)
        {
            var l = Match206.Standing(BoardOf206(g), h => h == "" ? "hero not recognized" : HeroNameOf(h), g.Raw); if (l.Count == 0) return null; var s = new StackPanel { Tag = "review:full:stand" }; s.Children.Add(Head206T("WHERE YOU STOOD", "your place among the players in this match"));
            foreach (var x in l)
            {
                var c = narrow ? U.Cols(1.7, 0.7, 0.7, 1.4) : U.Cols(1.3, 0.5, 0.5, 1.5, 1.3); double q = x.Of < 2 ? 1 : 1 - (x.Place - 1.0) / (x.Of - 1); Brush b = q >= 0.7 ? (Brush)P.Green : q <= 0.3 ? P.Orange : P.Dim; c.Children.Add(Cell206(Sentence(x.Name), P.Text, 0, false)); c.Children.Add(Cell206(x.Value, P.Text, 1, true, true)); c.Children.Add(Cell206("#" + x.Place + " of " + x.Of, b, 2, true, true)); int k = 3;
                if (!narrow) { var bar = new Grid { Height = 8, Margin = new Thickness(18, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center }; bar.Children.Add(new Border { Background = P.B("#FFFFFF", 0.06), CornerRadius = new CornerRadius(3) }); var f = new Grid(); double fill = Math.Max(0.02, q); f.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fill, GridUnitType.Star) }); f.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - fill), GridUnitType.Star) }); f.Children.Add(U.At(new Border { Background = b, CornerRadius = new CornerRadius(3) }, 0)); bar.Children.Add(f); c.Children.Add(U.At(bar, 3)); k = 4; }
                c.Children.Add(Cell206(x.Best, P.Dim, k, narrow)); s.Children.Add(HoverRow(c));
            }
            return s;
        }
        FrameworkElement FullDeaths206(string id, You206.Game g)
        {
            var ds = g.Ev.Where(e => e.Type == "death").OrderBy(e => e.At).ToList(); var s = new StackPanel { Tag = "review:full:deaths" }; s.Children.Add(Head206T("YOUR DEATHS", ds.Count == 0 ? "" : "alive = players up on your team against theirs, you included")); double said = g.Num("d"); if (FromReplay206(g.Raw)) said = double.NaN; if (said > ds.Count) s.Children.Add(Line206("The scoreboard says " + said + (said == 1 ? " death" : " deaths") + (ds.Count == 0 ? ", but none was seen." : ", " + ds.Count + (ds.Count == 1 ? " was seen." : " were seen.")), 12.5, P.Dim)); if (ds.Count == 0 && said > 0) return s; if (ds.Count == 0) { s.Children.Add(Line206("You didn't die once.", 13.5, P.Green)); return s; }
            bool near = ds.Any(d => !double.IsNaN(d.Near));   // only a replay file knows where your team was
            int down = ds.Count(d => d.Them - d.Us >= FightEngine206.Down), back = ds.Count(d => Match206.DeathNotes(g, d).Any(n => n.Value)); s.Children.Add(Line206((ds.Count == 1 ? "1 death" : ds.Count + " deaths") + (down > 0 ? ", " + down + " with your team already " + FightEngine206.Down + " or more players down" : "") + (back > 0 ? ", " + back + " got a kill back" : "") + ".", 13, P.Text));
            var mv = MovesOf303(g); var heal = new Dictionary<FightEvent206, KeyValuePair<int, double>>(); if (mv != null) foreach (var d in ds) { int up; double m = mv.Healer(d.At, x => { var q = Get(x); return q != null && q.Role == "Strategist"; }, out up); if (up >= 0) heal[d] = new KeyValuePair<int, double>(up, m); }
            if (heal.Count > 0) { int gone = heal.Count(x => x.Value.Key == 0), far = heal.Count(x => x.Value.Value >= Moves303.HealFar); var hl = Line206("Healers: " + (gone == 0 && far == 0 ? "one was up and within " + Moves303.HealFar + " m each time" : string.Join(", ", new[] { gone > 0 ? gone + (gone == 1 ? " death" : " deaths") + " with none of them up" : "", far > 0 ? far + (far == 1 ? " death" : " deaths") + " with the nearest one " + Moves303.HealFar + " m or more away" : "" }.Where(x => x != ""))) + ". From a position about every 5 s; walls aren't in the file.", 12.5, P.Dim); hl.Tag = "full206:healers"; s.Children.Add(hl); }
            Func<Grid> cols = () => U.Cols((narrow ? new[] { -52, 1.7, 0.6 } : new[] { -60, 1.2, 0.6 }).Concat(near ? new[] { 0.8 } : new double[0]).Concat(heal.Count > 0 ? new[] { 0.8 } : new double[0]).Concat(narrow ? new[] { 2.3 } : new[] { 0.6, 3 }).ToArray()); var h = cols(); int i = 0; foreach (var t in new[] { "TIME", "KILLED BY", "ALIVE", near ? narrow ? "TEAMMATE" : "NEAREST TEAMMATE" : "", heal.Count > 0 ? narrow ? "HEALER" : "NEAREST HEALER" : "", narrow ? "" : "LIFE", "WHAT STANDS OUT" }.Where(t => t != "")) { h.Children.Add(CellH206(t, i, i > 1 && t != "WHAT STANDS OUT")); if (t == "WHAT STANDS OUT") ((FrameworkElement)h.Children[i]).Margin = new Thickness(18, 0, 0, 0); i++; } s.Children.Add(HoverRow(h));
            foreach (var d in ds)
            {
                var r = cols(); r.Children.Add(Cell206(Clk206(d.At), P.Text, 0, false)); if (d.Hero != "") { var hc = HeroCell206(d.Hero); Grid.SetColumn(hc, 1); r.Children.Add(hc); } else r.Children.Add(Cell206(J.N(g.Raw, "left") > 0 ? "someone who left" : FromReplay206(g.Raw) ? "not in the file" : "not clear", P.Dim, 1, false)); bool known = d.Us >= 0 && d.Them >= 0;
                r.Children.Add(Cell206(known ? d.Us + " v " + d.Them : "–", !known || d.Us >= d.Them ? (Brush)P.Text : d.Them - d.Us >= FightEngine206.Down ? P.Red : P.Orange, 2, true, true)); if (near) r.Children.Add(Cell206(double.IsNaN(d.Near) ? "–" : Num(d.Near, "0") + " m", d.Near >= FightEngine206.Far ? (Brush)P.Orange : P.Text, 3)); int k = near ? 4 : 3; if (heal.Count > 0) { KeyValuePair<int, double> hv; bool kn = heal.TryGetValue(d, out hv); r.Children.Add(Cell206(!kn ? "–" : hv.Key == 0 ? "none up" : Num(hv.Value, "0") + " m", kn && (hv.Key == 0 || hv.Value >= Moves303.HealFar) ? (Brush)P.Orange : P.Text, k++)); } if (!narrow) r.Children.Add(Cell206(double.IsNaN(d.Life) ? "–" : Dur206(d.Life), P.Text, k++));
                var w = U.Wrap(); w.Margin = new Thickness(18, 0, 0, 0); w.VerticalAlignment = VerticalAlignment.Center; foreach (var n in Match206.DeathNotes(g, d)) { var c = U.Chip(n.Key, n.Value ? P.Green : P.Orange, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.10), 11); c.Margin = new Thickness(0, 1, 5, 1); w.Children.Add(c); } r.Children.Add(U.At(w, k)); var row = HoverRow(r); row.Tag = "full206:death"; Lookable206(row, id, d.At); s.Children.Add(row);
            }
            return s;
        }
        FrameworkElement FullUlts206(string id, You206.Game g)
        {
            var us = g.Ev.Where(e => e.Type == "ult").OrderBy(e => e.At).ToList(); var ch = J.A(g.Raw, "uc").Select(J.Arr).Where(a => a.Length == 2).Select(a => new[] { Review206.Raw(a[0]), Review206.Raw(a[1]) }).Where(a => a[0] >= 0 && a[0] < 7200 && a[1] >= 0 && a[1] <= 200).OrderBy(a => a[0]).Take(1500).ToList(); if (us.Count == 0 && ch.Count < 5) return null;
            var s = new StackPanel { Tag = "review:full:ults" }; s.Children.Add(Head206T("YOUR ULTS", "team kills = while it ran, 8 s at least · alive = when you pressed it")); if (us.Count == 0) s.Children.Add(FromReplay206(g.Raw) ? Line206("You didn't use an ult.", 13, P.Orange) : Line206("No ult of yours was seen.", 13, P.Dim));
            var chg = Five303.Charges(g); if (chg.Count > 0) { var cl = Line206("Time to charge: " + Dur206(chg.Average(c => c.Took)) + (chg.Count == 1 ? ", seen once" : " on average, seen " + chg.Count + " times") + ". From using it until it was ready again, without 10 s for each respawn.", 12.5, P.Dim); cl.Tag = "full206:chargetime"; s.Children.Add(cl); }
            Func<Grid> cols = () => U.Cols(-52, 0.8, 0.8, 0.8, 0.8, 0.7, 0.9); if (us.Count > 0) { var h = cols(); int i = 0; foreach (var t in new[] { "TIME", "CHARGED IN", "READY FOR", "TEAM KILLS", "YOUR KILLS", "ALIVE", "FIGHT" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h)); }
            foreach (var u in us)
            {
                var prev = g.Ev.Where(e => (e.Type == "ready" || e.Type == "ult") && !ReferenceEquals(e, u) && e.At <= u.At).OrderBy(e => e.At).LastOrDefault(); double held = prev != null && prev.Type == "ready" ? u.At - prev.At : double.NaN; int mine = g.Ev.Count(k => k.Type == "kill" && k.At > u.At && k.At <= u.At + FightEngine206.UltWin); var f = g.Read.Fights.FirstOrDefault(x => u.At >= x.Start - FightEngine206.UltWin && u.At <= x.End + 1);
                var r = cols(); r.Children.Add(Cell206(Clk206(u.At), P.Text, 0, false)); var ct = chg.FirstOrDefault(c => c.Used == u.At); r.Children.Add(Cell206(ct == null ? "–" : Dur206(ct.Took), P.Text, 1)); r.Children.Add(Cell206(double.IsNaN(held) ? FromReplay206(g.Raw) ? "used at once" : "–" : Dur206(held), held > FightEngine206.Held ? (Brush)P.Orange : P.Text, 2)); r.Children.Add(Cell206(double.IsNaN(u.Team) ? "–" : Num(u.Team, "0"), u.Team > 0 ? (Brush)P.Green : u.Team == 0 && g.Role != "Strategist" ? P.Orange : P.Text, 3, true, true)); r.Children.Add(Cell206(mine.ToString(CultureInfo.InvariantCulture), P.Text, 4));
                r.Children.Add(Cell206(u.Us >= 0 && u.Them >= 0 ? u.Us + " v " + u.Them : "–", u.Them - u.Us >= FightEngine206.Down ? (Brush)P.Red : P.Text, 5)); r.Children.Add(Cell206(f == null ? "outside a fight" : f.Won.HasValue ? f.Won.Value ? "won" : "lost" : "even", f == null || !f.Won.HasValue ? (Brush)P.Dim : f.Won.Value ? P.Green : P.Red, 6)); var row = HoverRow(r); row.Tag = "full206:ult"; s.Children.Add(row);
            }
            if (ch.Count >= 5 && g.Dur >= 60)
            {
                double w = narrow ? 760 : 1180, ht = 74, dur = Math.Max(g.Dur, ch[ch.Count - 1][0]); Func<double, double> X = t => 40 + (w - 50) * Math.Max(0, Math.Min(1, t / dur)), Y = p => 6 + 50 * (1 - Math.Min(100, p) / 100); var c = new Canvas { Width = w, Height = ht }; Action<UIElement, double, double> put = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); };
                foreach (double p in new[] { 0.0, 100 }) { c.Children.Add(new Line { X1 = 40, X2 = w - 10, Y1 = Y(p), Y2 = Y(p), Stroke = P.B("#FFFFFF", 0.14), StrokeThickness = 1 }); put(U.T(p + "%", 10, P.Dim2), 4, Y(p) - 7); }
                var pts = new PointCollection(ch.Select(a => new Point(X(a[0]), Y(a[1])))); c.Children.Add(new Polyline { Points = pts, Stroke = P.Yellow, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false }); foreach (var d in g.Ev.Where(e => e.Type == "death")) { var m = U.T("✕", 11, P.Orange, FontWeights.Bold); m.ToolTip = "You died at " + Clk206(d.At); put(m, X(d.At) - 5, 58); } foreach (var u in us) { var m = U.T("◆", 11, P.Yellow, FontWeights.Bold); m.ToolTip = "Ult used at " + Clk206(u.At); put(m, X(u.At) - 5, 58); }
                var hd = Line206("Ult charge over the match  (✕ your deaths, ◆ ult used)", 11.5, P.Dim, 6); s.Children.Add(hd); s.Children.Add(new Viewbox { Child = c, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Tag = "full206:charge" });
            }
            return s;
        }
        UIElement Faces206(IEnumerable<string> hs, double size, int col, bool right)
        {
            var w = U.Row(); w.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left; w.VerticalAlignment = VerticalAlignment.Center; foreach (var h in hs.Take(7)) { var he = Get(h); if (he == null) continue; var a = U.Avatar(he, size); a.Margin = new Thickness(right ? 3 : 0, 0, right ? 0 : 3, 0); a.ToolTip = he.Name; w.Children.Add(a); } return U.At(w, col);
        }
        FrameworkElement KillPair206(Match206.KillRow k, double size)
        {
            var w = U.Row(); w.VerticalAlignment = VerticalAlignment.Center; var a = Get(k.ByHero); var b = Get(k.OfHero); if (a != null) { var x = U.Avatar(a, size); x.ToolTip = a.Name; w.Children.Add(x); } else { var q = U.T("?", 12, P.Dim); q.ToolTip = "It isn't known who got this kill"; w.Children.Add(q); } var ar = U.T("→", 12, k.Ours ? P.Green : P.Red, FontWeights.Bold); ar.Margin = new Thickness(4, 0, 4, 0); ar.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(ar); if (b != null) { var y = U.Avatar(b, size); y.ToolTip = b.Name; w.Children.Add(y); } else w.Children.Add(U.T("?", 12, P.Dim)); return w;
        }
        FrameworkElement FullFights206(string id, You206.Game g)
        {
            var fs = Match206.Fights(g.Raw); if (fs.Count == 0) return null; var s = new StackPanel { Tag = "review:full:fights" }; s.Children.Add(Head206T("FIGHT BY FIGHT", "won = 2 or more kills up · click a fight for every kill in it")); int first = fs.Count(f => f.First != null && f.First.Ours), fw = fs.Count(f => f.First != null && f.First.Ours && f.W == 1), tf = fs.Count(f => f.First != null && !f.First.Ours), tw = fs.Count(f => f.First != null && !f.First.Ours && f.W == 1);
            s.Children.Add(Line206("Your team won " + fs.Count(f => f.W == 1) + ", lost " + fs.Count(f => f.W == 0) + (fs.Any(f => f.W < 0) ? " and " + fs.Count(f => f.W < 0) + (fs.Count(f => f.W < 0) == 1 ? " was" : " were") + " even" : "") + "." + (first > 0 ? " With the first kill: won " + fw + " of " + first + "." : "") + (tf > 0 ? " When they got it: won " + tw + " of " + tf + "." : ""), 13, P.Text));
            bool ul = fs.Any(f => f.HasUlts), dm = fs.Any(f => f.HasDmg) && !narrow;   // both teams' ults and damage: only from a replay file
            var heads = new List<KeyValuePair<string, double>>(); Action<string, double, bool> hc = (t, w, on) => { if (on) heads.Add(new KeyValuePair<string, double>(t, w)); }; hc("TIME", narrow ? -46 : -60, true); hc("RESULT", narrow ? 1 : 0.9, true); hc("FIRST KILL", narrow ? 1 : 0.9, true); hc("ULTS, YOURS / THEIRS", 1.2, ul && narrow); hc("YOUR TEAM'S ULTS", 1.2, ul && !narrow); hc("THEIR ULTS", 1.2, ul && !narrow); hc("TEAM DAMAGE", 1.3, dm); hc("YOU", narrow ? 0.9 : 1, true);
            Func<Grid> cols = () => U.Cols(heads.Select(x => x.Value).ToArray()); var hd = cols(); int i = 0; foreach (var t in heads.Select(x => x.Key)) { hd.Children.Add(CellH206(t, i, t == "TEAM DAMAGE" || t == "YOU")); i++; } s.Children.Add(HoverRow(hd)); var kills = Match206.Kills(g.Raw);
            foreach (var f in fs)
            {
                string key = id + ":f" + f.Start.ToString("0.0", CultureInfo.InvariantCulture); var r = cols(); int mk = g.Ev.Count(e => e.Type == "kill" && e.At >= f.Start - 0.05 && e.At <= f.End + 0.05), md = g.Ev.Count(e => e.Type == "death" && e.At >= f.Start - 0.05 && e.At <= f.End + 0.05); r.Children.Add(Cell206(Clk206(f.Start), P.Text, 0, false)); r.Children.Add(Cell206((f.W == 1 ? "WON " : f.W == 0 ? "LOST " : "EVEN ") + f.Us + "-" + f.Them, f.W == 1 ? (Brush)P.Green : f.W == 0 ? P.Red : P.Text, 1, false, true)); if (f.First != null) { var fk = U.Row(); fk.Children.Add(KillPair206(f.First, 22)); var side = U.T(f.First.Ours ? "yours" : "theirs", 11.5, f.First.Ours ? P.Green : P.Red); side.Margin = new Thickness(7, 0, 0, 0); side.VerticalAlignment = VerticalAlignment.Center; fk.Children.Add(side); r.Children.Add(U.At(fk, 2)); }
                string you = mk + "K " + md + "D" + (narrow || f.MyDmg <= 0 ? "" : " · " + Num(f.MyDmg, "#,0")); int uc = g.Ev.Count(e => e.Type == "ult" && e.At >= f.Start - FightEngine206.UltWin && e.At <= f.End + 1); if (!ul && uc > 0) you += " · ult"; int cc = 3; if (narrow) { if (ul) { var both = U.Row(); both.VerticalAlignment = VerticalAlignment.Center; both.Children.Add(Faces206(f.UltsUs, 20, 0, false)); both.Children.Add(U.T(" / ", 12, P.Dim)); both.Children.Add(Faces206(f.UltsThem, 20, 0, false)); r.Children.Add(U.At(both, cc++)); } r.Children.Add(Cell206(you, P.Text, cc)); }
                else { if (ul) { r.Children.Add(Faces206(f.UltsUs, 20, cc++, false)); r.Children.Add(Faces206(f.UltsThem, 20, cc++, false)); } if (dm) r.Children.Add(Cell206(!f.HasDmg ? "–" : Num(f.DmgUs, "#,0") + " v " + Num(f.DmgThem, "#,0"), f.DmgUs > f.DmgThem * 1.1 ? (Brush)P.Green : f.DmgThem > f.DmgUs * 1.1 ? P.Orange : P.Text, cc++)); r.Children.Add(Cell206(you, P.Text, cc)); }
                var row = HoverRow(r); row.Tag = "full206:fight"; row.ToolTip = (f.HasDmg ? "Team healing " + Num(f.HealUs, "#,0") + " v " + Num(f.HealThem, "#,0") + "\n" : "") + "Click for every kill in this fight"; s.Children.Add(row); var box = U.Wrap(); box.Margin = new Thickness(narrow ? 46 : 60, 2, 0, 8); box.Visibility = matchOpen206.Contains(key) ? Visibility.Visible : Visibility.Collapsed; box.Tag = "full206:kills";
                foreach (var k in kills.Where(k => k.At >= f.Start - 0.05 && k.At <= f.End + 0.05)) { var c = U.Row(); c.Margin = new Thickness(0, 0, 16, 5); var t = U.T(Clk206(k.At) + " ", 11, P.Dim); t.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(t); c.Children.Add(KillPair206(k, 20)); box.Children.Add(c); } s.Children.Add(box); U.Click(row, () => { if (!matchOpen206.Remove(key)) matchOpen206.Add(key); box.Visibility = matchOpen206.Contains(key) ? Visibility.Visible : Visibility.Collapsed; });
            }
            return s;
        }
        // rows = enemies, columns = your team: kills on them - kills by them
        FrameworkElement FullMatrix206(string id, You206.Game g)
        {
            var lob = J.A(g.Raw, "lob").Take(24).ToList(); var ks = Match206.Kills(g.Raw).Where(k => k.By >= 0 && k.Of >= 0 && k.By < lob.Count && k.Of < lob.Count).ToList(); if (ks.Count < 3) return null; Func<int, string> hero = n => J.A(lob[n], "h").Select(q => Convert.ToString(q, CultureInfo.InvariantCulture)).FirstOrDefault() ?? ""; var us = Enumerable.Range(0, lob.Count).Where(n => J.N(lob[n], "s") == 1 && (hero(n) != "" || J.G(g.Raw, "seen") != null)).OrderByDescending(n => J.N(lob[n], "me") == 1).Take(6).ToList(); var them = Enumerable.Range(0, lob.Count).Where(n => J.N(lob[n], "s") == 0 && (hero(n) != "" || J.G(g.Raw, "seen") != null)).Take(6).ToList(); if (us.Count == 0 || them.Count == 0) return null;
            var s = new StackPanel { Tag = "review:full:matrix" }; s.Children.Add(Head206T("WHO KILLED WHOM", narrow ? "your team's kills - theirs · click an enemy to beat them" : "kills your team made on them - kills they made on your team · click an enemy for how to beat them")); Func<int, int, int> n2 = (a, b) => ks.Count(k => k.By == a && k.Of == b); var worst = (from e in them from u in us select new { E = e, U = u, N = n2(e, u) }).OrderByDescending(x => x.N).ThenByDescending(x => J.N(lob[x.U], "me") == 1).First();
            if (worst.N >= 3) s.Children.Add(Line206((hero(worst.E) == "" ? "A hero that wasn't recognized" : HeroNameOf(hero(worst.E))) + " killed " + (J.N(lob[worst.U], "me") == 1 ? "you " : "your " + (hero(worst.U) == "" ? "teammate" : HeroNameOf(hero(worst.U))) + " ") + worst.N + " times, the most of any pair.", 13, P.Text)); Func<Grid> cols = () => U.Cols(new[] { narrow ? 2.6 : 2.0 }.Concat(us.Select(x => 1.0)).Concat(new[] { 1.0 }).ToArray());
            var h = cols(); int c = 1; foreach (int u in us) { var st = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right }; var he = Get(hero(u)); if (he != null) { var av = U.Avatar(he, 26); av.ToolTip = he.Name; st.Children.Add(av); } else { var q = U.T("?", 14, P.Dim); q.ToolTip = BoardName206(""); st.Children.Add(q); } if (J.N(lob[u], "me") == 1) st.Children.Add(U.T("YOU", 9.5, P.Yellow, FontWeights.Bold)); h.Children.Add(U.At(st, c++)); } var tt = CellH206("TOTAL", c); ((FrameworkElement)tt).VerticalAlignment = VerticalAlignment.Center; h.Children.Add(tt); s.Children.Add(HoverRow(h));
            foreach (int e in them) { string eh = hero(e); var r = cols(); r.Children.Add(eh == "" ? Cell206(BoardName206(""), P.Dim, 0, false) : HeroCell206(eh)); c = 1; int ta = 0, tb = 0; foreach (int u in us) { int a = n2(u, e), b = n2(e, u); ta += a; tb += b; r.Children.Add(Cell206(a + b == 0 ? "·" : a + "-" + b, a + b == 0 ? (Brush)P.Dim2 : a > b ? P.Green : b > a ? P.Orange : P.Text, c++, true, J.N(lob[u], "me") == 1)); } r.Children.Add(Cell206(ta + "-" + tb, ta > tb ? (Brush)P.Green : tb > ta ? P.Orange : P.Text, c, true, true)); var row = HoverRow(r); row.Tag = "full206:enemy"; if (Get(eh) != null) { row.ToolTip = "How to beat " + HeroNameOf(eh); U.Click(row, () => { sel = eh; Show("heroes"); }); } s.Children.Add(row); }
            return s;
        }

        void Match206SelfTests(Action<string, Action> step)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); }; string good = ser.Serialize(SampleReplay206()); Func<string, string> role = h => { var x = Get(h); return x == null ? "" : x.Role; };
            Func<object> raw = () => { var r = Replay206.Read(good, "me"); var d = M206("t", 1, "hero", "1036", "dur", r.Dur, "out", "loss", "name", Replay206.Source, "evs", KeepEvents206(r.Events.ToArray())); foreach (var kv in r.Parts()) d[kv.Key] = kv.Value; return ser.DeserializeObject(ser.Serialize(d)); };
            step("2.0.6 match page: deaths (players alive, life, notes), fights (first kill, damage, ults), places and kill pairs are right", () =>
            {
                var o = raw(); var g = You206.From("x", o, role, HeroNameOf); var d = g.Ev.Where(e => e.Type == "death").OrderBy(e => e.At).ToList(); eq("alive at each death", string.Join(" ", d.Select(x => x.Us + "v" + x.Them)), "6v6 6v5"); eq("life", string.Join(" ", d.Select(x => x.Life)), "60 45"); eq("notes", string.Join(";", Match206.DeathNotes(g, d[0]).Select(x => x.Key)), "first on your team;far from your team");
                var f = Match206.Fights(o); eq("fights", string.Join(" ", f.Select(x => x.Us + "-" + x.Them + ":" + x.W + (x.First.Ours ? "us" : "them") + x.First.ByHero + ">" + x.First.OfHero)), "3-1:1us1036>1026 0-2:0them1030>1036 2-1:-1us1047>1030"); eq("ults in the last fight", string.Join(",", f[2].UltsUs), "1036"); eq("damage counted", f[0].MyDmg > 0 && f[0].DmgUs >= f[0].MyDmg && f[0].DmgThem > 0, true);
                var ks = Match206.Kills(o); eq("kills", ks.Count + " " + ks.Count(k => k.Ours), "10 5"); var st = Match206.Standing(Board206.Read(o, 300, role), h => h); eq("standing", st.First(x => x.Name == "FINAL HITS").Place + "/" + st.First(x => x.Name == "FINAL HITS").Of, "1/5"); eq("part in kills matches YOUR NUMBERS", Match206.Standing(Board206.Read(o, 300, role), h => h, o).First(x => x.Name == "KILLS YOU HAD A PART IN").Value, J.S(J.G(o, "tm"), "kp") + "%"); eq("ult kills", Board206.Read(o, 300, role).First(x => x.Me).UltKills, 2);
                var ev = new[] { new FightEvent206 { At = 50, Type = "death", Us = 3, Them = 5 }, new FightEvent206 { At = 150, Type = "death", Us = 2, Them = 6 }, new FightEvent206 { At = 250, Type = "ult", Us = 3, Them = 6 } }; var tg = FightEngine206.Build(ev, "Duelist", 400, h => h).Findings.Select(x => x.Tag).ToList(); if (!tg.Contains("STAYED TOO LONG") || !tg.Contains("ULT TOO LATE")) throw new Exception("missing a finding: " + string.Join(",", tg)); ev[0].Us = 5; if (FightEngine206.Build(ev, "Duelist", 400, h => h).Findings.Any(x => x.Tag == "STAYED TOO LONG")) throw new Exception("one death is no pattern");
            });
            step("2.0.6 match page: every part on screen wide and narrow, opens and closes, 200 damaged records never crash or show NaN", () =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c))); var src = raw(); bool kn = narrow; var rnd = new Random(208);
                Action<object, bool> show = (o, must) => { var g = You206.From("x206", o, role, HeroNameOf); if (g == null) return; if (must && !HasFull206(g)) throw new Exception("not seen as a full record"); if (!HasFull206(g)) return; var pg = (StackPanel)OwnTab206("x206", g); pg.Measure(new Size(narrow ? 700 : 1200, 4000)); pg.Arrange(new Rect(0, 0, narrow ? 700 : 1200, 4000)); foreach (var t in tree(pg).OfType<TextBlock>().Select(x => x.Text ?? "")) if (t.Contains("NaN") || t.Contains("∞") || t.StartsWith("Couldn't", StringComparison.OrdinalIgnoreCase)) throw new Exception("shows " + t); if (must) { var tags = tree(pg).OfType<FrameworkElement>().Select(x => x.Tag as string ?? "").ToList(); Func<string, bool> has = k => J.A(o, k).Length > 0; foreach (var j in FullJumps206.Where(j => j[0] != "review:full:viewer" && j[0] != "review:full:team" && j[0] != "review:own:ways" && (j[0] != "review:own:share" || Five303.Shares(BoardOf206(g)).Count > 0) && (j[0] != "review:full:objective" || has("ob")) && (j[0] != "review:full:output" || has("ot")) && (j[0] != "review:full:track" || has("pos")))) if (!tags.Contains(j[0]) || !tags.Contains("review:jump:" + j[0])) throw new Exception("missing " + j[1]); if (!tags.Contains("full206:charge")) throw new Exception("no charge line"); if (tags.Contains("coach:fights206")) throw new Exception("the old fight list shows too"); } };
                try { foreach (bool nw in new[] { false, true }) { narrow = nw; matchOpen206.Clear(); show(src, true); matchOpen206.Add("x206:coach"); show(src, true); for (int i = 0; i < 100; i++) try { show(Break206(src, rnd, i % 2 == 0 ? 0.02 : 0.1), false); } catch (Exception ex) { throw new Exception("set " + i + ": " + ex); } } } finally { narrow = kn; matchOpen206.Clear(); }
            });
        }
    }
}
