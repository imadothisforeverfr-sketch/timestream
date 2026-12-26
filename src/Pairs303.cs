// Timestream 3.0.3, gap list: role line-ups per rank (rivalstracker.com/team-comps) next to your own record, and hero pairs that win together
// (counterwatch.gg, best duos). build.py reads both (parse_comps, parse_pairs); without that data nothing here shows.
// YOU: your own hero trios. Only your games, counted here; no site is asked and it is never called a win rate for everyone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Pairs303
    {
        internal const double CompGames = 300, Enough = 2000;      // a line-up needs this many games to be listed; a pair this many to be a pick for everyone
        internal class Comp { public string K = ""; public double N, W, Share; public double Wr { get { return 100 * W / N; } } }
        internal class Pair { public string A = "", B = ""; public double Wr, N; internal string Other(string h) { return h == A ? B : A; } }
        // "2-2-2" = vanguards, duelists, strategists
        internal static string Words(string k)
        {
            var q = k.Split('-'); if (q.Length != 3) return k; var o = new List<string>(); var n = new[] { "Vanguard", "Duelist", "Strategist" };
            for (int i = 0; i < 3; i++) if (q[i] != "0") o.Add(q[i] + " " + n[i] + (q[i] == "1" ? "" : "s")); return string.Join(", ", o);
        }
        internal static List<Comp> Comps(object[] rows, out double all)
        {
            var l = new List<Comp>(); foreach (var r in rows.Select(J.Arr).Where(r => r.Length == 3)) { double n = Review206.Raw(r[1]), w = Review206.Raw(r[2]); string k = r[0] as string ?? ""; if (k != "" && n > 0 && w >= 0 && w <= n) l.Add(new Comp { K = k, N = n, W = w }); }
            all = l.Sum(x => x.N); foreach (var x in l) x.Share = 100 * x.N / all; return l.Where(x => x.N >= CompGames).OrderByDescending(x => x.N).ToList();
        }
        internal static List<Pair> Pairs(object[] rows)
        {
            var l = new List<Pair>(); foreach (var r in rows.Select(J.Arr).Where(r => r.Length == 4)) { double w = Review206.Raw(r[2]), n = Review206.Raw(r[3]); string a = r[0] as string ?? "", b = r[1] as string ?? ""; if (a.Length == 4 && b.Length == 4 && a != b && w > 0 && w < 100 && n > 0) l.Add(new Pair { A = a, B = b, Wr = w, N = n }); } return l;
        }
        internal const int TrioShow = 2, TrioRate = 20;      // your trios: played this often to be listed, and this often before a win rate is shown (under 20 games it is mostly luck)
        internal class Trio { public string[] H = new string[0]; public int W, L; public bool You; public int N { get { return W + L; } } }
        // every three heroes that were on your team together, from games with a result where your whole team's heroes are known.
        // Everyone counts with the hero they played first, so a swap doesn't add a player.
        internal static List<Trio> Trios(IEnumerable<One206> games, string mine, out int read)
        {
            var d = new Dictionary<string, Trio>(); read = 0;
            foreach (var g in games.Where(g => g.Out == "win" || g.Out == "loss"))
            {
                Func<object, string> first = p => { var h = Convert.ToString(J.A(p, "h").FirstOrDefault(), CultureInfo.InvariantCulture) ?? ""; return h.Length >= 4 && h.Take(4).All(char.IsDigit) ? h.Substring(0, 4) : ""; };
                var team = g.Lobby.Where(p => J.N(p, "s") == 1).ToList(); var hs = team.Select(first).ToList(); if (team.Count != 6 || hs.Any(h => h == "") || hs.Distinct().Count() != 6) continue;
                string me = team.Where(p => J.N(p, "me") == 1).Select(first).FirstOrDefault() ?? ""; if (mine != "" && me != mine) continue; read++; hs.Sort(StringComparer.Ordinal);
                for (int a = 0; a < 6; a++) for (int b = a + 1; b < 6; b++) for (int c = b + 1; c < 6; c++)
                {
                    var h = new[] { hs[a], hs[b], hs[c] }; string k = string.Join("-", h); Trio t; if (!d.TryGetValue(k, out t)) d[k] = t = new Trio { H = h };
                    if (g.Out == "win") t.W++; else t.L++; if (h.Contains(me)) t.You = true;
                }
            }
            return d.Values.OrderByDescending(t => t.N).ThenByDescending(t => t.You).ThenByDescending(t => t.W).ThenBy(t => string.Join("-", t.H), StringComparer.Ordinal).ToList();
        }
        // one hero's partners, best first, or worst first
        internal static List<Pair> Of(List<Pair> l, string hero, bool good) { var q = l.Where(x => x.A == hero || x.B == hero); return good ? q.Where(x => x.Wr >= 51).OrderByDescending(x => x.Wr).ToList() : q.Where(x => x.Wr <= 49).OrderBy(x => x.Wr).ToList(); }
    }

    public partial class MainWindow
    {
        object pairsFor303; List<Pairs303.Pair> pairs303;
        List<Pairs303.Pair> HeroPairs303 { get { if (pairs303 == null || !ReferenceEquals(pairsFor303, D)) { pairs303 = Pairs303.Pairs(J.A(J.G(D, "pairs"), "l")); pairsFor303 = D; } return pairs303; } }
        static string Games303(double n) { return n.ToString("N0", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------ Tier list page: role line-ups at the rank picked there
        FrameworkElement RoleComps303()
        {
            var ranks = J.G(J.G(D, "comps"), "ranks"); double all; string rank = J.A(ranks, statRank).Length > 0 ? statRank : "all"; var l = Pairs303.Comps(J.A(ranks, rank), out all); if (l.Count == 0) return null;
            var s = new StackPanel { Tag = "meta:comps", Margin = new Thickness(0, 18, 0, 0) }; s.Children.Add(U.Section("Role line-ups")); s.Children.Add(Line206("Ranked games, " + RankLabel(rank).Replace("All ranks", "all ranks together") + ". Pick another rank next to the ranked meta.", 12, P.Dim));
            Func<string, string> role = hid => { var x = Get(hid); return x == null ? "" : x.Role; };
            var mine = AllGames206().Where(g => g.Mode == "Competitive" && (g.Out == "win" || g.Out == "loss")).Select(g => new { K = One206.LineUp(g.Lobby, 1, role), g.Out }).Where(x => x.K != "").GroupBy(x => x.K).ToDictionary(q => q.Key, q => new[] { q.Count(x => x.Out == "win"), q.Count(x => x.Out == "loss") });
            Func<Grid> cols = () => U.Cols(2.4, 0.8, 0.8, 1, 0.8); var hd = cols(); int i = 0; foreach (var t in new[] { "LINE-UP", "PLAYED", "WON", "GAMES", "YOU" }) { hd.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(hd));
            foreach (var x in l.Take(8))
            {
                var r = cols(); int[] me; r.Children.Add(Cell206(Pairs303.Words(x.K), P.Text, 0, false)); r.Children.Add(Cell206(Num(x.Share, x.Share < 1 ? "0.0" : "0") + "%", P.Dim, 1)); r.Children.Add(Cell206(Num(x.Wr, "0.0") + "%", x.Wr >= 51 ? (Brush)P.Green : x.Wr <= 48 ? P.Red : P.Text, 2, true, true));
                r.Children.Add(Cell206(Games303(x.N), P.Dim, 3)); r.Children.Add(Cell206(mine.TryGetValue(x.K, out me) ? Data206.RecText(me) : "—", P.Text, 4)); var row = HoverRow(r); row.Tag = "meta:comp"; s.Children.Add(row);
            }
            s.Children.Add(Line206("A team that is losing may change its line-up, which can make the rare ones look worse here than they are. You = your own ranked games where everyone's hero is known.", 11.5, P.Dim2, 4));
            s.Children.Add(SrcLine("rivalstracker.com, team compositions, read " + J.S(J.G(D, "comps"), "fetched") + ". Line-ups under " + Pairs303.CompGames + " games are left out.")); return s;
        }

        // ------------------------------------------------------------ Tier list page: pairs that win together
        FrameworkElement HeroPairsCard303()
        {
            var l = HeroPairs303.Where(x => x.N >= Pairs303.Enough && Get(x.A) != null && Get(x.B) != null).OrderByDescending(x => x.Wr).ToList(); if (l.Count < 10) return null;
            var s = new StackPanel { Tag = "meta:pairs", Margin = new Thickness(0, 18, 0, 0) }; s.Children.Add(U.Section("Hero pairs")); s.Children.Add(Line206("How often a team with both heroes wins, team-up or not. All modes and ranks; 50% is average.", 12, P.Dim));
            Action<string, List<Pairs303.Pair>> part = (t, q) =>
            {
                if (q.Count == 0) return; var h = Head206T(t); h.Margin = new Thickness(0, 8, 0, 4); s.Children.Add(h);
                foreach (var x in q) { var r = U.Cols(-64, 2, 0.8, 1); r.Children.Add(Faces206(new[] { x.A, x.B }, 24, 0, false)); r.Children.Add(Cell206(HeroNameOf(x.A) + " and " + HeroNameOf(x.B), P.Text, 1, false)); r.Children.Add(Cell206(Num(x.Wr, "0.0") + "%", x.Wr >= 51 ? (Brush)P.Green : P.Text, 2, true, true)); r.Children.Add(Cell206(Games303(x.N) + " games", P.Dim, 3)); var row = HoverRow(r); row.Tag = "meta:pair"; s.Children.Add(row); }
            };
            part("WIN MOST TOGETHER", l.Take(6).ToList()); part("FOR YOUR POOL", l.Where(x => (pool.Contains(x.A) || pool.Contains(x.B)) && x.Wr >= 51).Take(6).ToList());
            s.Children.Add(SrcLine("counterwatch.gg, best duos, read " + J.S(J.G(D, "pairs"), "fetched") + ". Pairs under " + Games303(Pairs303.Enough) + " games are left out.")); return s;
        }

        // ------------------------------------------------------------ YOU: your own hero trios
        FrameworkElement YouTrios303() { int read; var l = Pairs303.Trios(AllGames206(), H4(youHero206), out read); return TrioCard303(l, read); }
        FrameworkElement TrioCard303(List<Pairs303.Trio> l, int read)
        {
            if (read == 0) return null; var s = new StackPanel { Tag = "you:trios" }; s.Children.Add(U.Section("Your hero trios"));
            s.Children.Add(Line206("Personal record: three heroes on your own team, in your own games. Not a community win rate.", 12.5, P.Text));
            var show = l.Where(t => t.N >= Pairs303.TrioShow && t.H.All(h => Get(h) != null)).Take(8).ToList(); string from = "From " + GamesN206(read) + " where your whole team's heroes were read";
            if (show.Count == 0) { s.Children.Add(Line206("No trio has come up twice yet. " + from + ".", 12.5, P.Dim, 6)); return s; }
            Func<Grid> cols = () => U.Cols(-92, 2.6, 0.9, 0.9, 1.1); var hd = cols(); int i = 1; foreach (var t in new[] { "TRIO", "PLAYED", "RECORD", "WIN RATE" }) { hd.Children.Add(CellH206(t, i, i > 1)); i++; } s.Children.Add(HoverRow(hd));
            foreach (var t in show)
            {
                var r = cols(); bool rate = t.N >= Pairs303.TrioRate; r.Children.Add(Faces206(t.H, 24, 0, false)); var nm = Cell206(string.Join(", ", t.H.Select(HeroNameOf)), P.Text, 1, false); if (narrow) ((TextBlock)nm).TextWrapping = TextWrapping.Wrap; r.Children.Add(nm); r.Children.Add(Cell206(GamesN206(t.N), P.Text, 2)); r.Children.Add(Cell206(t.W + "W " + t.L + "L", P.Text, 3));
                r.Children.Add(Cell206(rate ? Num(100.0 * t.W / t.N, "0") + "%" : "too few games", rate ? (Brush)P.Text : P.Dim2, 4)); var row = HoverRow(r); row.Tag = "you:trio"; row.ToolTip = string.Join(", ", t.H.Select(HeroNameOf)) + ": " + GamesN206(t.N) + " of yours, " + t.W + " won"; s.Children.Add(row);
            }
            s.Children.Add(Line206(from + ". A win rate shows from " + Pairs303.TrioRate + " games with the same three; before that it is mostly luck.", 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ hero page: who they win with
        FrameworkElement HeroWith303(Hero h)
        {
            string me = H4(h.Id); var known = HeroPairs303.Where(x => (x.A == me || x.B == me) && Get(x.Other(me)) != null).ToList(); if (known.Count < 10) return null; var good = Pairs303.Of(known, me, true).Take(5).ToList(); var bad = Pairs303.Of(known, me, false).Take(5).ToList();
            var s = new StackPanel { Tag = "hero:with303" }; s.Children.Add(Head206T("BEST AND WORST NEXT TO", "win rate with both on one team, 50% is average"));
            Action<string, List<Pairs303.Pair>, Brush, string> line = (lab, l, col, none) =>
            {
                if (l.Count == 0) { s.Children.Add(U.T(none, 12.5, P.Dim)); return; } var t = U.T(lab, 12, P.Dim); t.Margin = new Thickness(0, 4, 0, 4); s.Children.Add(t); var w = U.Wrap();
                foreach (var x in l)
                {
                    var o = Get(x.Other(me)); string id = o.Id; var av = U.Avatar(o, 38); av.HorizontalAlignment = HorizontalAlignment.Center; var v = U.T(Num(x.Wr, "0.0") + "%", 12, col, FontWeights.SemiBold); v.HorizontalAlignment = HorizontalAlignment.Center;
                    var b = new Border { Child = U.Col(av, v), Width = 56, Margin = new Thickness(0, 0, 6, 6), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = o.Name + ", from " + Games303(x.N) + " games. Click to open their page.", Tag = "hero:with" }; U.Click(b, () => SelectHero(id)); w.Children.Add(b);
                }
                s.Children.Add(w);
            };
            line("They win with", good, P.Green, "No partner stands out."); line("They lose with", bad, P.Red, "No partner holds them back."); return s;
        }

        // ------------------------------------------------------------ self-tests
        void Pairs303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, got, want) => { if (Convert.ToString(got, CultureInfo.InvariantCulture) != Convert.ToString(want, CultureInfo.InvariantCulture)) throw new Exception(n + ": got " + got + ", want " + want); };
            Func<object[], object> a = x => x;
            step("gap list: role line-ups and pairs are read, sorted, and damaged rows left out", () =>
            {
                double all; var l = Pairs303.Comps(new[] { a(new object[] { "1-3-2", 1000, 400 }), a(new object[] { "2-2-2", 3000, 1600 }), a(new object[] { "3-3-0", 100, 90 }), a(new object[] { "bad", 5, 9 }), a(new object[] { "x" }), null }, out all);
                eq("order", string.Join(" ", l.Select(x => x.K)), "2-2-2 1-3-2"); eq("all", all, 4100); eq("won", l[1].Wr, 40); eq("words", Pairs303.Words("1-3-2"), "1 Vanguard, 3 Duelists, 2 Strategists"); eq("none", Pairs303.Words("3-0-3"), "3 Vanguards, 3 Strategists");
                var p = Pairs303.Pairs(new[] { a(new object[] { "1036", "1011", 52.5, 3000 }), a(new object[] { "1011", "1024", 47.0, 3000 }), a(new object[] { "1011", "1011", 60, 9 }), a(new object[] { "1011", "1026", 0, 10 }), null });
                eq("pairs", p.Count, 2); eq("good", string.Join(" ", Pairs303.Of(p, "1011", true).Select(x => x.Other("1011"))), "1036"); eq("bad", string.Join(" ", Pairs303.Of(p, "1011", false).Select(x => x.Other("1011"))), "1024"); eq("other", Pairs303.Of(p, "1024", true).Count, 0);
            });
            step("your hero trios: your own games only, no win rate before enough of them", () =>
            {
                Func<string, string, int, One206> g = (o, team, me) => new One206 { Out = o, Lobby = team.Split(' ').Select((h, n) => (object)M206("s", 1, "me", n == me ? 1 : 0, "h", h == "?" ? new object[0] : h.Split('/').Cast<object>().ToArray())).Concat(new object[] { M206("s", 0, "me", 0, "h", new object[] { "1011" }) }).ToArray() };
                const string six = "1036 1011 1024 1031 1047 1016"; int read; var l = Pairs303.Trios(new[] { g("win", six, 0), g("loss", "1036/1048 1011 1024 1050 1020 1023", 0), g("", six, 0), g("win", "1036 1011 ? 1031 1047 1016", 0), g("win", "1036 1011 1024", 0) }, "", out read);
                eq("games read", read, 2); eq("different trios", l.Count, 39); eq("top", string.Join(" ", l[0].H) + " " + l[0].W + "-" + l[0].L + " " + l[0].You, "1011 1024 1036 1-1 True"); eq("the rest once", l.Count(t => t.N > 1), 1); Pairs303.Trios(new[] { g("win", six, 0) }, "1048", out read); eq("another hero of yours", read, 0);
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => new[] { c }.Concat(all(c)));
                Func<int, string> card = n => string.Join(" | ", all(TrioCard303(Pairs303.Trios(Enumerable.Range(0, n).Select(x => g(x % 2 == 0 ? "win" : "loss", six, 0)), "", out read), read)).OfType<TextBlock>().Select(t => t.Text));
                string few = card(19), many = card(20), one = card(1); if (few.Contains("%") || !few.Contains("too few games") || !few.Contains("10W 9L")) throw new Exception("19 games: " + few); if (!many.Contains("50%") || !many.Contains("10W 10L")) throw new Exception("20 games: " + many);
                foreach (var t in new[] { few, many, one }) if (!t.Contains("Personal record") || !t.Contains("Not a community win rate")) throw new Exception("not labelled as yours: " + t); if (!one.Contains("No trio has come up twice yet")) throw new Exception("one game: " + one); if (TrioCard303(new List<Pairs303.Trio>(), 0) != null) throw new Exception("a card without games");
            });
            step("gap list: the nearest healer at a death, from the saved positions", () =>
            {
                double no = double.NaN; Func<int, bool, bool, string, double[], Moves303.Man> man = (row, ours, me, hero, x) => { var m = new Moves303.Man { Row = row, Ours = ours, Me = me, X = x, Y = x.Select(v => double.IsNaN(v) ? no : 0.0).ToArray(), U = x }; m.Hero.Add(new KeyValuePair<double, string>(0, hero)); return m; };
                var t = new Moves303 { T = new double[] { 0, 5, 10, 15, 20, 25 } }; t.Men.Add(man(0, true, true, "1036", new[] { 0, 0, 0, no, no, 0 })); t.Men.Add(man(1, true, false, "1031", new[] { 10, 50, no, 5, 5, 5.0 })); t.Men.Add(man(2, true, false, "1011", new[] { 1.0, 1, 1, 1, 1, 1 })); t.Men.Add(man(3, false, false, "1031", new[] { 2.0, 2, 2, 2, 2, 2 }));
                Func<string, bool> heals = h => h == "1031"; int up; eq("near", t.Healer(1, heals, out up), 10); eq("far", t.Healer(6, heals, out up), 50); eq("none up", double.IsNaN(t.Healer(11, heals, out up)) && up == 0, true); eq("last place before the death", double.IsNaN(t.Healer(16, heals, out up)) && up == 0, true); eq("too long ago", double.IsNaN(t.Healer(21, heals, out up)) && up == -1, true); eq("no healer in the team", double.IsNaN(t.Healer(1, h => false, out up)) && up == -1, true);
            });
            step("gap list: the line-ups follow the rank, and every hero page has its partners", () =>
            {
                if (J.G(D, "comps") == null || J.G(D, "pairs") == null) return; string keep = statRank; var ranks = J.G(J.G(D, "comps"), "ranks"); double all;
                try { var seen = new HashSet<string>(); foreach (string r in new[] { "all", "platinum", "celestial-plus" }) { statRank = r; var c = RoleComps303(); if (c == null) throw new Exception("no line-ups at " + r); c.Measure(new Size(520, 5000)); c.Arrange(new Rect(c.DesiredSize)); var top = Pairs303.Comps(J.A(ranks, r), out all)[0]; eq("most played at " + r, top.K, "2-2-2"); seen.Add(Games303(top.N)); } eq("each rank its own", seen.Count, 3); }
                finally { statRank = keep; }
                if (HeroPairsCard303() == null) throw new Exception("no pairs"); foreach (var h in heroes) if (HeroWith303(h) == null) throw new Exception("no partners for " + h.Name);
            });
        }
    }
}
