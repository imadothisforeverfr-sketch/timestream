// Timestream 3.0.3, second part: which team-up partner to pick, final hits and rates by rank on hero pages, tagging a whole sitting
// solo / duo / stack at once, and your ranked record by banned hero.
// The bans come only from the collector ("bn" in data\inbox-matches.json = match.bans, read off the screen AFTER a match; hero IDs only).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class More303
    {
        // ---- team-up partners
        internal const double PartnerGames = 1000, PartnerLead = 1;   // a pick needs this many games, and to win this many points more than the next
        internal class Partner { public string Name = ""; public string[] Others; public double Wr, Games, Share, Gap; }
        // every team-up of a hero: how often it's the one played (of all games with a team-up of this hero), and its win rate against the hero's usual
        internal static List<Partner> Partners(IEnumerable<object> rows, string hero, double usual)
        {
            var l = new List<Partner>();
            foreach (var r in rows ?? new object[0])
            {
                var ids = J.A(r, "heroes").Select(x => MainWindow.H4(Convert.ToString(x, CultureInfo.InvariantCulture))).ToList(); double w = J.N(r, "wr"), m = J.N(r, "m");
                if (!ids.Contains(hero) || ids.Count < 2 || double.IsNaN(w) || !(m >= 300)) continue;
                l.Add(new Partner { Name = J.S(r, "n"), Others = ids.Where(x => x != hero).ToArray(), Wr = w, Games = m, Gap = w - usual });
            }
            double all = l.Sum(x => x.Games); foreach (var x in l) x.Share = 100 * x.Games / all;
            return l.OrderByDescending(x => x.Wr).ToList();
        }
        // the one to pick, or null when it's too close or too few games
        internal static Partner Best(List<Partner> l)
        {
            var f = l.Where(x => x.Games >= PartnerGames).ToList(); return f.Count >= 2 && f[0].Wr - f[1].Wr >= PartnerLead ? f[0] : null;
        }

        // ---- party tags for a whole sitting. Games you confirmed or cleared yourself are never touched.
        internal static bool Untagged(object tag) { string s = J.S(tag, "src"); return tag == null || s == "guess" || s == "session"; }
        internal static int TagSitting(Dictionary<string, object> all, IEnumerable<object> games, string kind)
        {
            int n = 0; if (all == null || !MainWindow.PartyFromSize(kind == "solo" ? 1 : kind == "duo" ? 2 : 3).Equals(kind)) return 0;
            foreach (var g in games)
            {
                string id = J.S(g, "id"); if (id == "" || !Untagged(J.G(all, id))) continue;
                all[id] = new Dictionary<string, object> { { "p", kind }, { "src", "confirmed" }, { "t", J.N(g, "t") } }; n++;
            }
            return n;
        }

        // ---- bans: 4-digit hero IDs, each once, at most 12. Anything else is left out; a wrong list never costs the match.
        internal static object[] Bans(object match)
        {
            return J.A(match, "bans").OfType<string>().Where(x => x.Length == 4 && x.All(char.IsDigit)).Distinct().Take(12).Select(x => (object)x).ToArray();
        }

        // ---- one season's bans from your own RivalsData profile (the collector's state\bans_history.json, read once): totals per hero, no games behind them.
        // Read from there each time and never copied into the app's own data. Kept apart from the games: adding them up would count games twice.
        internal class BanRow { public string Hero = ""; public int Bans, Won, Lost; }
        internal class BanSeason { public string Season = ""; public double At = double.NaN; public int Won, Lost; public List<BanRow> Rows = new List<BanRow>(); }
        internal static BanSeason ReadBans(object o)
        {
            Func<object, string, int> n = (x, k) => { double v = J.N(x, k); return v >= 0 && v <= 5000 && v == Math.Floor(v) ? (int)v : -1; };
            var hs = J.G(o, "heroes") as IDictionary<string, object>; string sn = J.S(o, "season"); double at = J.N(o, "at"); if (hs == null || !(at > 1.6e9 && at < 4e9) || !System.Text.RegularExpressions.Regex.IsMatch(sn, @"^\d{1,2}(\.\d)?$")) return null;
            var r = new BanSeason { Season = sn, At = at, Won = Math.Max(0, n(J.G(o, "ranked"), "win")), Lost = Math.Max(0, n(J.G(o, "ranked"), "loss")) };
            foreach (var kv in hs.Take(200)) { int b = n(kv.Value, "bans"), w = n(kv.Value, "win"), l = n(kv.Value, "loss"); if (kv.Key.Length == 4 && kv.Key.All(char.IsDigit) && b > 0 && w >= 0 && l >= 0 && w + l <= b) r.Rows.Add(new BanRow { Hero = kv.Key, Bans = b, Won = w, Lost = l }); }
            r.Rows = r.Rows.OrderByDescending(x => x.Bans).ThenBy(x => x.Hero, StringComparer.Ordinal).ToList(); return r.Rows.Count == 0 ? null : r;
        }

        // ---- what your saved games hold of the things only a replay file or the collector knows: games with {kills by hero, abilities, healing or boost received}
        internal static int[] Known(IEnumerable<object> entries)
        {
            var n = new int[3];
            foreach (var e in entries ?? new object[0])
            {
                var ev = J.G(e, "ev"); var ln = J.G(e, "ln");
                if (J.A(e, "kl").Length > 0 || J.G(ev, "km") != null || J.G(ev, "dm") != null) n[0]++;
                if (J.A(e, "ab").Any(x => !double.IsNaN(J.N(x, "damage")) || !double.IsNaN(J.N(x, "healing")))) n[1]++;
                if (!double.IsNaN(J.N(ln, "hr")) || !double.IsNaN(J.N(ln, "br"))) n[2]++;
            }
            return n;
        }
    }

    public partial class MainWindow
    {
        More303.BanSeason BanFile303()
        {
            try { if (!CollectorOn205 || CollectorDir206 == "") return null; string f = System.IO.Path.Combine(CollectorDir206, "state", "bans_history.json"); if (!System.IO.File.Exists(f) || new System.IO.FileInfo(f).Length > 200000) return null; return More303.ReadBans(new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(f))); } catch { return null; }
        }
        // its own table under YOUR RECORD BY > BANNED HERO; every hero of yours together, so not while one hero is picked
        FrameworkElement BanSeason303(More303.BanSeason b)
        {
            if (b == null || youHero206 != "") return null; var s = new StackPanel { Tag = "record:bans:season" }; int games = b.Won + b.Lost; s.Children.Add(Head206T("Season " + b.Season + " up to " + UnixToLocal(b.At).ToString("MMM d", CultureInfo.InvariantCulture), "from your own RivalsData profile, read once"));
            Func<Grid> cols = () => U.Cols(1.7, 0.7, 0.8, 0.7); var h = cols(); int i = 0; foreach (var t in new[] { "BANNED", "TIMES", "RECORD", "WON" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var x in b.Rows.Take(40)) { int n = x.Won + x.Lost; double pc = n == 0 ? double.NaN : 100.0 * x.Won / n; var r = cols(); r.Children.Add(HeroCell206(x.Hero)); r.Children.Add(Cell206(x.Bans.ToString(CultureInfo.InvariantCulture), P.Dim, 1)); r.Children.Add(Cell206(x.Won + "-" + x.Lost, P.Text, 2)); r.Children.Add(Cell206(n == 0 ? "–" : Num(pc, "0") + "%", n < 5 ? (Brush)P.Dim : pc >= 55 ? P.Green : pc <= 45 ? P.Orange : P.Text, 3, true, true)); var row = HoverRow(r); row.Tag = "record:bans:row"; s.Children.Add(row); }
            s.Children.Add(Line206((games > 0 ? "You won " + b.Won + " and lost " + b.Lost + " ranked games in that time. " : "") + "Totals only: it doesn't say which game had which bans, so they are never added to the games above. Grey = under 5 games, mostly luck.", 12, P.Dim2, 6)); return s;
        }

        // ------------------------------------------------------------ hero page: which partner to pick
        // a hero's own win rate from the site the team-up rates come from (rivalstracker, all ranks). The other source is up to 4 points off, which made a pair look better or worse than it is
        double UsualWr303(string id) { double w = J.N(J.G(J.G(J.G(J.G(D, "rankMeta"), "all"), "h"), H4(id)), "wr"); if (!double.IsNaN(w)) return w; var h = Get(id); return h == null ? double.NaN : h.Wr0; }
        FrameworkElement Partners303(Hero h)
        {
            var rows = J.G(J.G(D, "teamUps"), "rows") as Dictionary<string, object>; if (rows == null) return null;
            var l = More303.Partners(rows.Values, H4(h.Id), UsualWr303(h.Id)); double uw = UsualWr303(h.Id); if (l.Count < 2) return null; bool usual = !double.IsNaN(uw);
            var s = new StackPanel { Tag = "hero:partners", Margin = new Thickness(0, 14, 0, 0) }; s.Children.Add(Head206T("WHICH PARTNER TO PICK", "ranked, all ranks")); var best = More303.Best(l);
            Func<string[], string> who = o => string.Join(" and ", o.Select(HeroNameOf));
            s.Children.Add(Line206(best != null ? "Pick " + who(best.Others) + ": " + Num(best.Wr, "0.0") + "% won, the most of " + h.Name + "'s team-ups." : "No clear winner: go with the partner your team already plays.", 13, P.Text, 2));
            Func<Grid> cols = () => U.Cols(1.7, 0.7, 0.7, 0.9); var hd = cols(); int i = 0; foreach (var t in new[] { "PARTNER", "PICKED", "WON", "VS USUAL" }) { hd.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(hd));
            foreach (var x in l)
            {
                var r = cols(); var n = new StackPanel { Orientation = Orientation.Horizontal }; n.Children.Add(Faces206(x.Others, 22, 0, false)); var nt = U.T("  " + who(x.Others), 12.5, x == best ? P.Yellow : P.Text, FontWeights.SemiBold); nt.VerticalAlignment = VerticalAlignment.Center; n.Children.Add(nt); r.Children.Add(U.At(n, 0));
                r.Children.Add(Cell206(Num(x.Share, "0") + "%", P.Dim, 1)); r.Children.Add(Cell206(Num(x.Wr, "0.0") + "%", P.Text, 2)); r.Children.Add(Cell206(usual ? Pts(x.Gap) : "—", !usual ? (Brush)P.Dim : x.Gap >= 2 ? P.Green : x.Gap <= -2 ? P.Red : P.Text, 3));
                var row = HoverRow(r); row.Tag = "hero:partner"; row.ToolTip = x.Name + ", " + x.Games.ToString("N0", CultureInfo.InvariantCulture) + " games"; s.Children.Add(row);
            }
            s.Children.Add(Line206("Picked = share of the games with one of " + h.Name + "'s team-ups. Vs usual = against " + h.Name + "'s own win rate" + (usual ? ", " + Num(uw, "0.0") + "%" : "") + ". People who play a pair on purpose also play better together.", 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ hero page: all ranks, your rank and Celestial+ next to each other
        FrameworkElement HeroRanks303(Hero h)
        {
            var rm = J.G(D, "rankMeta"); string mine = MyRankSlug(); var use = new List<string[]> { new[] { "all", "All ranks" } }; if (mine != "all" && mine != "" && mine != "celestial-plus" && J.G(rm, mine) != null) use.Add(new[] { mine, "Your rank" }); use.Add(new[] { "celestial-plus", "Celestial+" });
            var got = use.Select(u => new { L = u[1], R = J.G(J.G(J.G(rm, u[0]), "h"), H4(h.Id)) }).Where(x => J.N(x.R, "g") >= 100).ToList(); if (got.Count < 2 || got[got.Count - 1].L != "Celestial+") return null;
            var s = new StackPanel { Tag = "hero:ranks303" }; s.Children.Add(Head206T("BY RANK", (HotOn303 ? "rivalstracker.com, " : "") + "ranked games, " + J.S(D, "season"))); Func<Grid> cols = () => U.Cols(new[] { 1.0 }.Concat(got.Select(x => -84.0)).ToArray());
            Action<string, Func<object, string>, bool> line = (name, f, head) => { var r = cols(); r.Margin = new Thickness(0, 3, 0, 3); r.Children.Add(U.At(U.T(name, head ? 11.5 : 13, head ? P.Dim : P.Text), 0)); int c = 1; foreach (var x in got) r.Children.Add(U.At(U.T(head ? x.L : f(x.R), head ? 11.5 : 13, head ? P.Dim : P.Text, head ? FontWeights.Normal : FontWeights.SemiBold), c++)); s.Children.Add(r); };
            line("", null, true); foreach (var k in new[] { new[] { "Win rate", "wr" }, new[] { "Pick rate", "pr" }, new[] { "Ban rate", "br" } }) line(k[0], r => double.IsNaN(J.N(r, k[1])) ? "—" : Data206.F1(J.N(r, k[1])) + "%", false);
            line("Games", r => J.N(r, "g").ToString("N0", CultureInfo.InvariantCulture), false);
            double d = J.N(got[got.Count - 1].R, "wr") - J.N(got[0].R, "wr"); if (Math.Abs(d) >= 1.5) s.Children.Add(U.T(d > 0 ? "Wins more in good hands: worth the practice." : "Falls off at the top: good players know how to punish it.", 12, P.Dim)); return s;
        }

        // ------------------------------------------------------------ You > Your record by > party: one click for a whole sitting
        internal List<List<object>> Sittings303()
        {
            var all = PartyTags(); return SessionGroups(J.A(J.G(D, "player"), "recent").Where(m => !IsGrindMode(J.S(m, "mode"))), 45 * 60).Where(g => g.Any(m => More303.Untagged(J.G(all, J.S(m, "id"))))).ToList();
        }
        FrameworkElement PartyBulk303()
        {
            var l = Sittings303(); if (l.Count == 0) return null; var all = PartyTags(); int games = l.Sum(g => g.Count(m => More303.Untagged(J.G(all, J.S(m, "id")))));
            var s = new StackPanel { Tag = "party:bulk", Margin = new Thickness(0, 12, 0, 0) }; s.Children.Add(Head206T("TAG YOUR GAMES", GamesN206(games) + " without a party size"));
            s.Children.Add(Line206("One click tags every untagged game of a sitting. Tags you set yourself stay, and you can still change one game in Matches.", 12, P.Dim));
            foreach (var g in l.Take(6))
            {
                var open = g.Where(m => More303.Untagged(J.G(all, J.S(m, "id")))).ToList(); var newest = UnixToLocal(J.N(g[0], "t")); var r = U.Cols(1.6, 1); r.Margin = new Thickness(0, 3, 0, 3);
                var t = U.T(newest.ToString("ddd, MMM d", CultureInfo.InvariantCulture) + " until " + Clk12(newest) + " · " + GamesN206(open.Count) + ", " + string.Join(", ", open.Select(m => MapName(J.S(m, "map"))).Where(x => x != "").Distinct().Take(3)), 12.5, P.Text); t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(0, 0, 12, 0); t.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(U.At(t, 0));
                var b = U.Row(); foreach (var k in PartyKinds) { string kind = k; var p = U.SubTab(k.ToUpperInvariant(), false, () => { int n = More303.TagSitting(PartyTags(), open, kind); SaveParty(); ScheduleLocalRebuild(); PartyToast("Tagged " + GamesN206(n) + " " + kind.ToUpperInvariant()); YouRedraw("you"); }, 11); p.Tag = "party:bulk:" + k; b.Children.Add(p); }
                r.Children.Add(U.At(b, 1)); s.Children.Add(r);
            }
            if (l.Count > 6) s.Children.Add(Line206((l.Count - 6) + " older sittings follow as you tag these.", 11.5, P.Dim2, 4)); return s;
        }

        void More303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<DependencyObject, List<string>> texts = d => all(d).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            step("3.0.3 banned heroes of a season: its own table with its date, damaged files show nothing, a picked hero hides it", () =>
            {
                Func<int, int, int, object> hr = (b, w, l) => M206("bans", b, "win", w, "loss", l); var o = M206("v", 1, "at", 1797000000, "season", "9.5", "ranked", M206("win", 3, "loss", 4), "heroes", M206("1036", hr(6, 4, 2), "1048", hr(7, 2, 5), "Someone", hr(3, 1, 2), "1047", hr(2, 2, 2), "1071", hr(-1, 0, 0)));
                var b0 = More303.ReadBans(o); if (string.Join(" ", b0.Rows.Select(x => x.Hero + ":" + x.Bans + ":" + x.Won + "-" + x.Lost)) != "1048:7:2-5 1036:6:4-2") throw new Exception("rows " + string.Join(" ", b0.Rows.Select(x => x.Hero)));
                foreach (object bad in new object[] { null, "x", 5, M206("season", "9.5"), M206("at", 1797000000, "season", "Someone", "heroes", M206("1036", hr(1, 1, 0))), M206("at", 5, "season", "9.5", "heroes", M206("1036", hr(1, 1, 0))), M206("at", 1797000000, "season", "9.5", "heroes", M206()) }) if (More303.ReadBans(bad) != null) throw new Exception("took a damaged file");
                bool was = narrow; string hero = youHero206; try { foreach (bool nw in new[] { false, true }) { narrow = nw; youHero206 = ""; var e = BanSeason303(b0); e.Measure(new Size(nw ? 600 : 1200, 4000)); e.Arrange(new Rect(0, 0, nw ? 600 : 1200, 4000)); var f = TextFaults303(e); if (f.Count > 0) throw new Exception(f[0]); youHero206 = "1036"; if (BanSeason303(b0) != null) throw new Exception("shows for one hero"); } if (BanSeason303(null) != null) throw new Exception("shows without a file"); } finally { narrow = was; youHero206 = hero; }
            });
            step("3.0.3 team-up partner: share of the hero's team-ups, gap to the usual win rate, no pick when it's close or thin", () =>
            {
                Func<string, double, double, string[], object> r = (n, w, m, h) => M206("n", n, "wr", w, "m", m, "heroes", h.Cast<object>().ToArray());
                var rows = new[] { r("A", 55, 3000, new[] { "1036", "1047" }), r("B", 52, 1000, new[] { "1048", "1036" }), r("C", 70, 400, new[] { "1036", "1050" }), r("thin", 90, 200, new[] { "1036", "1051" }), r("other", 60, 9000, new[] { "1011", "1012" }) };
                var l = More303.Partners(rows, "1036", 50); eq("order", string.Join(",", l.Select(x => x.Name)), "C,A,B"); eq("share", Math.Round(l[1].Share, 1), 68.2); eq("gap", l[1].Gap, 5); eq("pick", More303.Best(l).Name, "A");
                eq("close", More303.Best(More303.Partners(new[] { rows[0], r("B", 54.5, 2000, new[] { "1036", "1048" }) }, "1036", 50)) == null, true); eq("one", More303.Best(More303.Partners(new[] { rows[0] }, "1036", 50)) == null, true); eq("no data", More303.Partners(null, "1036", 50).Count, 0);
                int seen = 0; foreach (var h in heroes) { var e = Partners303(h); if (e == null) continue; seen++; if (texts(e).Any(x => x.Contains("NaN"))) throw new Exception(h.Name + ": NaN"); } if (seen == 0 && J.G(D, "teamUps") != null && heroes.Count > 40) throw new Exception("nobody has partners");
            });
            step("3.0.3 hero page by rank: Celestial+ next to all ranks, left out without its numbers", () =>
            {
                var d = (Dictionary<string, object>)D; object keep; d.TryGetValue("rankMeta", out keep); var h = heroes[0]; Func<double, double, object> rk = (w, g) => M206("h", M206(H4(h.Id), M206("wr", w, "pr", 5, "br", 1, "g", g)));
                try
                {
                    d["rankMeta"] = M206("all", rk(50, 9000), "celestial-plus", rk(54, 500)); eq("usual win rate from the team-ups' own site", UsualWr303(h.Id), 50); var t = texts(HeroRanks303(h)); if (!t.Contains("Celestial+") || !t.Contains("54.0%") || !t.Any(x => x.StartsWith("Wins more"))) throw new Exception(string.Join(" | ", t));
                    d["rankMeta"] = M206("all", rk(50, 9000), "celestial-plus", rk(54, 20)); eq("too few games", HeroRanks303(h) == null, true); d["rankMeta"] = M206("all", rk(50, 9000)); eq("no page", HeroRanks303(h) == null, true);
                }
                finally { if (keep != null) d["rankMeta"] = keep; else d.Remove("rankMeta"); }
            });
            step("3.0.3 party size: one click tags the untagged games of a sitting and never your own tags", () =>
            {
                var tags = new Dictionary<string, object> { { "b", M206("p", "solo", "src", "confirmed") }, { "c", M206("p", "none", "src", "none") }, { "d", M206("p", "stack", "src", "session") } }; var g = new[] { "a", "b", "c", "d", "" }.Select(x => (object)M206("id", x, "t", 5)).ToArray();
                eq("tagged", More303.TagSitting(tags, g, "duo"), 2); eq("result", string.Join(",", new[] { "a", "b", "c", "d" }.Select(x => J.S(tags[x], "p"))), "duo,solo,none,duo"); eq("again", More303.TagSitting(tags, g, "stack"), 0); eq("nonsense", More303.TagSitting(tags, new object[] { M206("id", "z") }, "six"), 0);
                var e = PartyBulk303(); if (e != null && all(e).OfType<FrameworkElement>().Count(x => Equals(x.Tag, "party:bulk:duo")) != Math.Min(6, Sittings303().Count)) throw new Exception("buttons");
            });
            step("3.0.3 bans: only clean hero IDs are kept, and the record by banned hero counts ranked games", () =>
            {
                eq("clean", string.Join(",", More303.Bans(M206("bans", L206("1036", "1036", "12", 1047, null, "abcd", "1048")))), "1036,1048"); eq("none", More303.Bans(M206()).Length, 0); eq("not a list", More303.Bans(M206("bans", "1036")).Length, 0);
                Func<string, double, string, You206.Game> gm = (id, t, mode) => new You206.Game { Id = id, Hero = "1036", T = t, Dur = 600, Won = true, Mode = mode, Raw = M206("bn", L206("1047", "1048")) };
                var l = MakeGames206(new object[0], null, new List<You206.Game> { gm("a", 1000, "Competitive"), gm("b", 9000, "Quick Play") }); eq("ranked", string.Join(",", BansIn303(l[0])), "1047,1048"); eq("quick play", BansIn303(l[1]).Count(), 0);
                var keep = new Dictionary<string, object> { { "mode", "Competitive" } }; FillMissing(keep, M206("bn", L206("1047"))); eq("filled from the other record", J.A(keep, "bn").Length, 1);
            });
            step("3.0.3 what's still missing: says how many games have it", () =>
            {
                eq("counts", string.Join(",", More303.Known(new object[] { M206("kl", L206(L206(1, 1, 0, 2))), M206("ev", M206("km", M206("1036", 1)), "ln", M206("hr", 5)), M206("ab", L206(M206("n", "x", "damage", 5))), M206("k", 1), null })), "2,1,1"); eq("nothing", string.Join(",", More303.Known(null)), "0,0,0");
            });
        }
        // the heroes banned in a ranked game, when the collector read them
        internal static IEnumerable<string> BansIn303(One206 g) { return g.Mode == "Competitive" ? g.Bans.Select(x => H4(Convert.ToString(x, CultureInfo.InvariantCulture))) : new string[0]; }
    }
}
