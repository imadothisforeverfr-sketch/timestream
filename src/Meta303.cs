// Timestream 3.0.3: NetEase's own hero rates (Hero Hot List) next to ours on the tier list page, and YOU: which heroes you pick lately and your
// record without mirror matches. build.py reads the list (parse_hotlist) and works out the tiers (tier_list); format: docs/META_SNAPSHOT.md.
// The YOU part counts only your own saved games, on this PC. No site is asked and no other player is looked up.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Meta303
    {
        internal const int Span = 20, MinGames = 10, RateGames = 20;   // your last 20 games against the 20 before; shown from 10 games; a win rate from 20
        // the official list has fewer rank groups than ours: Celestial and up are one, and there is no "Diamond and above"
        internal static string OfficialRank(string slug)
        {
            if (slug == null || slug == "") return "all"; if (slug.StartsWith("celestial") || slug.StartsWith("eternity") || slug.StartsWith("one-above")) return "celestial-plus";
            return slug.EndsWith("-plus") ? slug.Substring(0, slug.Length - 5) : slug;
        }
        internal class Pick { public string Hero = ""; public int Now, Before, W, L, CleanW, CleanL, Mirrors; public int N { get { return W + L; } } public int Clean { get { return CleanW + CleanL; } } }
        static string Id4(object h) { var s = Convert.ToString(h, CultureInfo.InvariantCulture) ?? ""; return s.Length >= 4 && s.Take(4).All(char.IsDigit) ? s.Substring(0, 4) : ""; }
        // 1 = the other team had your hero too (at any time), 0 = it did not, -1 = not everyone on their team is known
        internal static int Mirror(One206 g)
        {
            var foes = g.Lobby.Where(p => J.N(p, "s") == 0).Select(p => J.A(p, "h").Select(Id4).Where(h => h != "").ToList()).ToList();
            if (foes.Any(f => f.Contains(g.Hero))) return 1; return foes.Count == 6 && foes.All(f => f.Count > 0) ? 0 : -1;
        }
        internal static List<Pick> Picks(IEnumerable<One206> games, out int now, out int before)
        {
            var l = games.Where(g => g.Hero != "" && !double.IsNaN(g.T)).OrderByDescending(g => g.T).ToList(); now = Math.Min(Span, l.Count); before = Math.Min(Span, l.Count - now); int n = now, all = now + before; var d = new Dictionary<string, Pick>();
            for (int i = 0; i < l.Count; i++)
            {
                var g = l[i]; Pick p; if (!d.TryGetValue(g.Hero, out p)) d[g.Hero] = p = new Pick { Hero = g.Hero }; if (i < n) p.Now++; else if (i < all) p.Before++;
                bool win = g.Out == "win"; if (!win && g.Out != "loss") continue; if (win) p.W++; else p.L++;
                int m = Mirror(g); if (m == 1) p.Mirrors++; else if (m == 0) { if (win) p.CleanW++; else p.CleanL++; }
            }
            return d.Values.OrderByDescending(p => p.Now).ThenByDescending(p => p.Before).ThenByDescending(p => p.N).ThenBy(p => p.Hero, StringComparer.Ordinal).ToList();
        }
        internal static string Day(string iso) { DateTime t; return DateTime.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) : iso; }
    }

    public partial class MainWindow
    {
        bool hotConsole303, hotAll303;
        object HotTable303(string platform, string rank) { return J.G(J.G(J.G(D, "official"), "tables"), platform + "|competitive|" + rank); }
        // "Season 11, before Season 11.5" while NetEase's list is older than the season being played
        string HotAge303() { var o = J.G(D, "official"); string s = J.S(o, "season"), now = J.S(D, "season"); if (s == "") s = Meta303.Day(J.S(o, "from")) + " on"; return J.S(o, "old") == "True" && now != "" ? s + ", before " + now : s; }
        // for the hover on the tier list; "" when the list has no such hero
        string HotRates303(string id)
        {
            var r = J.A(HotTable303("pc", "all"), id); if (r.Length != 3) return ""; double ban = r[2] == null ? double.NaN : Review206.Raw(r[2]); var h = Get(id.Length > 4 ? id.Substring(0, 4) : id);
            string role = id == "10571" ? "Vanguard" : id == "10572" ? "Duelist" : id == "10573" ? "Strategist" : h == null ? "" : h.Role;
            return "NetEase, PC (" + HotAge303() + "): " + Pct(Review206.Raw(r[0])) + " won · " + Pct(Review206.Raw(r[1])) + " of " + (role == "" ? "role" : role) + " picks" + (double.IsNaN(ban) ? "" : " · " + Pct(ban) + " banned");
        }

        // ------------------------------------------------------------ Tier list page: NetEase's own numbers
        FrameworkElement OfficialRates303()
        {
            var o = J.G(D, "official"); string rank = Meta303.OfficialRank(statRank); var tab = J.O(HotTable303(hotConsole303 ? "console" : "pc", rank)); if (o == null || tab == null || tab.Count == 0) return null;
            var s = new StackPanel { Tag = "meta:official", Margin = new Thickness(0, 18, 0, 0) }; s.Children.Add(U.Section("NetEase's own numbers"));
            bool old = J.S(o, "old") == "True"; var age = Line206("Numbers from " + HotAge303() + " (" + Meta303.Day(J.S(o, "from")) + " to " + Meta303.Day(J.S(o, "to")) + ").", 12.5, old ? (Brush)P.Orange : P.Text); age.Tag = "meta:official:age"; s.Children.Add(age);
            s.Children.Add(Line206("Competitive, " + (rank == "celestial-plus" ? "Celestial and above" : RankLabel(rank)) + ". A pick rate here is the hero's share of their role" + (HotOn303 ? ". Right now the tier list and Ranked meta run on the PC numbers." : ", so it doesn't compare with the ones in Ranked meta. The tier list doesn't use these numbers."), 12, P.Dim, 2));
            var pf = U.Row(); pf.Margin = new Thickness(0, 6, 0, 4);
            foreach (bool con in new[] { false, true })
            {
                bool on = hotConsole303 == con, c = con; var b = U.Slant(U.H(con ? "CONSOLE" : "PC", 12.5, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(9, 3, 9, 3), -12); b.Margin = new Thickness(0, 0, 4, 0); U.Click(b, () => { hotConsole303 = c; Show("meta"); }); pf.Children.Add(b);
            }
            s.Children.Add(pf);
            int by = metaSort == "pr" ? 1 : metaSort == "br" ? 2 : 0; Func<object[], int, double> v = (r, i) => r[i] == null ? double.NaN : Review206.Raw(r[i]);
            var rows = tab.Select(k => new { Id = k.Key, R = J.Arr(k.Value) }).Where(x => x.R.Length == 3 && Get(x.Id.Substring(0, 4)) != null).OrderByDescending(x => double.IsNaN(v(x.R, by)) ? -1 : v(x.R, by)).ToList();
            Func<Grid> cols = () => U.Cols(2.4, 0.9, 0.9, 0.9); var hd = cols(); int n = 0; foreach (var t in new[] { "HERO", "WON", "PICKED", "BANNED" }) { hd.Children.Add(CellH206(t, n, n > 0)); n++; } s.Children.Add(HoverRow(hd));
            foreach (var x in hotAll303 ? rows : rows.Take(10))
            {
                string id = x.Id.Substring(0, 4), form = x.Id == "10571" ? " (Vanguard)" : x.Id == "10572" ? " (Duelist)" : x.Id == "10573" ? " (Strategist)" : ""; double w = v(x.R, 0); var r = cols();
                if (form == "") r.Children.Add(HeroCell206(id)); else r.Children.Add(Cell206(HeroNameOf(id) + form, P.Text, 0, false));
                r.Children.Add(Cell206(Pct(w), w >= 51 ? (Brush)P.Green : w <= 48 ? P.Red : P.Text, 1, true, true)); r.Children.Add(Cell206(Pct(v(x.R, 1)), P.Dim, 2)); r.Children.Add(Cell206(Pct(v(x.R, 2)), P.Dim, 3)); var row = HoverRow(r); row.Tag = "meta:hot"; s.Children.Add(row);
            }
            if (rows.Count > 10) { var more = U.T(hotAll303 ? "Show fewer" : "Show all " + rows.Count, 12.5, P.Yellow, FontWeights.SemiBold); more.Margin = new Thickness(0, 6, 0, 0); U.Click(more, () => { hotAll303 = !hotAll303; Show("meta"); }); s.Children.Add(more); }
            s.Children.Add(SrcLine("marvelrivals.com, Hero Hot List. NetEase updates it now and then, and gives no number of games.")); return s;
        }

        // ------------------------------------------------------------ YOU: what you pick lately, and your record without mirrors
        FrameworkElement YouPicks303() { int now, before; var l = Meta303.Picks(AllGames206(), out now, out before); return PicksCard303(l, now, before); }
        FrameworkElement PicksCard303(List<Meta303.Pick> l, int now, int before)
        {
            if (now < Meta303.MinGames) return null; var s = new StackPanel { Tag = "you:picks" }; s.Children.Add(U.Section("Your picks lately")); bool cmp = before >= Meta303.MinGames;
            s.Children.Add(Line206("Personal record, counted on this PC from your own games: your last " + now + (cmp ? " against the " + before + " before" : "") + ".", 12.5, P.Text));
            Func<Grid> cols = () => U.Cols(2.2, 0.9, 0.9, 1, 1.5); var hd = cols(); int i = 0; foreach (var t in new[] { "HERO", "LAST " + now, cmp ? "BEFORE" : "", "RECORD, ALL", "WITHOUT MIRRORS" }) { hd.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(hd));
            foreach (var p in l.Where(p => p.Now > 0 || cmp && p.Before > 0).Take(8))
            {
                var r = cols(); r.Children.Add(HeroCell206(p.Hero)); double a = 100.0 * p.Now / now, b = cmp ? 100.0 * p.Before / before : a;
                r.Children.Add(Cell206(Num(a, "0") + "%", a >= b + 15 ? (Brush)P.Green : a <= b - 15 ? P.Orange : P.Text, 1, true, true)); if (cmp) r.Children.Add(Cell206(Num(b, "0") + "%", P.Dim, 2)); r.Children.Add(Cell206(p.W + "W " + p.L + "L", P.Text, 3));
                r.Children.Add(Cell206(p.Clean == 0 ? "—" : p.CleanW + "W " + p.CleanL + "L" + (p.Clean >= Meta303.RateGames ? " (" + Num(100.0 * p.CleanW / p.Clean, "0") + "%)" : ""), p.Clean == 0 ? P.Dim2 : P.Text, 4)); var row = HoverRow(r); row.Tag = "you:pick";
                row.ToolTip = HeroNameOf(p.Hero) + ": " + GamesN206(p.N) + " with a result. " + (p.Mirrors + p.Clean == 0 ? "No game yet where the whole enemy team is known." : "Enemy team known in " + (p.Mirrors + p.Clean) + ", and " + p.Mirrors + " of those had this hero on both teams."); s.Children.Add(row);
            }
            s.Children.Add(Line206("A mirror is a game where the other team had your hero too. Only games where their whole team was read can count as without. A win rate shows from " + Meta303.RateGames + " of them; before that it is mostly luck.", 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ self-tests
        void Meta303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, got, want) => { if (Convert.ToString(got, CultureInfo.InvariantCulture) != Convert.ToString(want, CultureInfo.InvariantCulture)) throw new Exception(n + ": got " + got + ", want " + want); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => new[] { c }.Concat(all(c))); Func<DependencyObject, string> text = e => string.Join(" | ", all(e).OfType<TextBlock>().Select(t => t.Text));
            step("your picks lately: last 20 against the 20 before, mirrors only from known enemy teams, no win rate before 20 games", () =>
            {
                Func<int, string, string, string, One206> g = (t, hero, o, foes) => new One206 { T = t, Hero = hero, Out = o, Lobby = foes == "" ? new object[0] : foes.Split(' ').Select(h => (object)M206("s", 0, "me", 0, "h", h == "?" ? new object[0] : h.Split('/').Cast<object>().ToArray())).ToArray() };
                const string clean = "1011 1024 1031 1047 1016 1020", mirror = "1011/1036 1024 1031 1047 1016 1020", part = "1011 1024 ? 1031 1047 1016";
                eq("mirror", Meta303.Mirror(g(1, "1036", "win", mirror)) + " " + Meta303.Mirror(g(1, "1036", "win", clean)) + " " + Meta303.Mirror(g(1, "1036", "win", part)) + " " + Meta303.Mirror(g(1, "1036", "win", "")) + " " + Meta303.Mirror(g(1, "1036", "win", "1036 ?")), "1 0 -1 -1 1");
                var l = new List<One206>(); for (int i = 0; i < 45; i++) l.Add(g(i, i >= 34 ? "1036" : "1048", i % 2 == 0 ? "win" : "loss", i == 44 ? mirror : i >= 40 ? clean : i >= 35 ? part : "")); int now, before; var p = Meta303.Picks(l, out now, out before);
                eq("spans", now + " " + before, "20 20"); eq("lately", p[0].Hero + " " + p[0].Now + " " + p[0].Before + ", " + p[1].Hero + " " + p[1].Now + " " + p[1].Before, "1036 11 0, 1048 9 20"); eq("without mirrors", p[0].CleanW + "-" + p[0].CleanL + " of " + p[0].N + ", " + p[0].Mirrors, "2-2 of 11, 1");
                string few = text(PicksCard303(p, now, before)); if (!few.Contains("Personal record") || !few.Contains("2W 2L") || few.Contains("(50%)")) throw new Exception("card: " + few);
                var many = Meta303.Picks(Enumerable.Range(0, 20).Select(i => g(i, "1036", i % 2 == 0 ? "win" : "loss", clean)), out now, out before); string t20 = text(PicksCard303(many, now, before)); if (!t20.Contains("10W 10L (50%)") || t20.Contains("BEFORE")) throw new Exception("20 games: " + t20);
                Meta303.Picks(l.Take(9), out now, out before); if (PicksCard303(new List<Meta303.Pick>(), now, before) != null) throw new Exception("a card from 9 games"); eq("one game", Meta303.Picks(l.Take(1), out now, out before).Count + " " + now + " " + before, "1 1 0");
            });
            step("official numbers: the right rank group, the season they are from, and old ones say so", () =>
            {
                eq("ranks", string.Join(" ", new[] { "", "all", "gold", "diamond-plus", "grandmaster-plus", "celestial", "eternity-plus", "one-above-all" }.Select(Meta303.OfficialRank)), "all all gold diamond grandmaster celestial-plus celestial-plus celestial-plus"); eq("day", Meta303.Day("2026-11-13") + " " + Meta303.Day("x"), "Nov 13, 2026 x");
                if (J.G(D, "official") == null) return; string kr = statRank; bool kc = hotConsole303, ka = hotAll303;
                try
                {
                    foreach (bool con in new[] { false, true }) foreach (var r in RankSlugs) { statRank = r[0]; hotConsole303 = con; hotAll303 = r[0] == "gold"; var c = OfficialRates303(); if (c == null) throw new Exception("nothing at " + r[0]); c.Measure(new Size(420, 9000)); c.Arrange(new Rect(c.DesiredSize)); int n = all(c).OfType<FrameworkElement>().Count(e => Equals(e.Tag, "meta:hot")); if (n < 10 || hotAll303 && n < 40) throw new Exception(n + " rows at " + r[0]); }
                    bool old = J.S(J.G(D, "official"), "old") == "True"; if (old != HotAge303().Contains(", before ")) throw new Exception("age: " + HotAge303()); if (HotRates303("1036").IndexOf("of Duelist picks", StringComparison.Ordinal) < 0 || HotRates303("9999") != "") throw new Exception("hover: " + HotRates303("1036"));
                }
                finally { statRank = kr; hotConsole303 = kc; hotAll303 = ka; }
            });
            step("rank buttons: Bronze says it probably holds unranked players, only at Bronze and only while it holds far too many games", () =>
            {
                var rm = J.G(D, "rankMeta") as Dictionary<string, object>; if (rm == null || !rm.ContainsKey("bronze")) return; string kr = statRank; object keep = rm["bronze"]; double kn = hotNow303;
                Func<int> shown = () => { Show("meta"); return all(content).OfType<FrameworkElement>().Count(e => Equals(e.Tag, "meta:bronze")); };
                try
                {
                    var few = new Dictionary<string, object> { { "h", new Dictionary<string, object> { { "1036", new Dictionary<string, object> { { "g", 1 } } } } } };
                    if (HotOn303) { statRank = "bronze"; ApplyRank(); eq("not over NetEase's numbers", shown(), 0); } hotNow303 = 0;   // the note is about rivalstracker's numbers
                    if (BronzeNote() != "") { statRank = "bronze"; ApplyRank(); eq("at Bronze", shown(), 1); statRank = "silver"; ApplyRank(); eq("at Silver", shown(), 0); }
                    rm["bronze"] = few; eq("a normal share", BronzeNote(), ""); statRank = "bronze"; eq("no note then", shown(), 0);
                }
                finally { rm["bronze"] = keep; hotNow303 = kn; statRank = kr; ApplyRank(); }
            });
            step("tier list: best in slot is one hero per role", () =>
            {
                if (heroes.Count < 40) return; var b = J.SL(J.A(D, "tiers")[0], "h").Select(id => id == "10571" ? "Vanguard" : id == "10572" ? "Duelist" : id == "10573" ? "Strategist" : Get(id).Role).OrderBy(r => r, StringComparer.Ordinal).ToList(); eq("roles", string.Join(" ", b), "Duelist Strategist Vanguard");
            });
        }
    }
}
