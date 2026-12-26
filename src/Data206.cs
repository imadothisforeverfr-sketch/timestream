// Timestream - hero and map numbers (2.0.6): "Maps & matchups" on a hero page (best and worst maps, who they beat and lose to, how you
// compare with the average player, and the daily rate lines) and "Your heroes here" on a map page.
// Sources: counterwatch.gg (maps, matchups, averages per 10 minutes: all modes, all ranks), rivalstracker.com (daily ranked rates, saved
// by build.py in data\hero-rates.json), and your own saved games. A matchup number is a rating, never called a win rate.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RivalsCompanion
{
    internal static class Data206
    {
        internal const int MinPlayers = 100;      // a matchup rating from fewer players is left out
        internal const double Heals = 500;        // healing per 10 minutes under this isn't worth a line
        internal const double MinRating = 2.0;    // smaller than this is close to even
        internal class Pair { public string Id; public double V; public int N; }
        // good = enemies this hero beats, bad = enemies that beat them. Vs[c] on a hero = how strongly c beats that hero.
        internal static List<Pair> Matchups(Hero h, IEnumerable<Hero> all, bool good)
        {
            var l = new List<Pair>();
            foreach (var o in all.Where(x => x.Id != h.Id))
            {
                var from = good ? o : h; string by = good ? h.Id : o.Id; double v; int n;
                if (!from.Vs.TryGetValue(by, out v) || !from.VsN.TryGetValue(by, out n) || n < MinPlayers || v < MinRating) continue;
                l.Add(new Pair { Id = o.Id, V = v, N = n });
            }
            return l.OrderByDescending(x => x.V).ToList();
        }
        // your wins and losses out of saved games that pass the test; draws and unknown results don't count
        internal static int[] Record(IEnumerable<object> games)
        {
            int w = 0, l = 0; foreach (var g in games) { string o = J.S(g, "out"); if (o == "win") w++; else if (o == "loss") l++; } return new[] { w, l };
        }
        internal static string RecText(int[] r) { return r[0] + r[1] == 0 ? "" : r[0] + "-" + r[1]; }
        // kills, deaths, assists per 10 minutes over games on one hero; null under 3 games or 20 minutes
        internal static double[] Per10(IEnumerable<object> games)
        {
            double k = 0, d = 0, a = 0, t = 0; int n = 0;
            foreach (var g in games)
            {
                double s = J.N(g, "dur"), k1 = J.N(g, "k"), d1 = J.N(g, "d"), a1 = J.N(g, "a");
                if (!(s >= 60) || double.IsNaN(k1) || double.IsNaN(d1) || double.IsNaN(a1)) continue;
                k += k1; d += d1; a += a1; t += s; n++;
            }
            return n < 3 || t < 1200 ? null : new[] { k * 600 / t, d * 600 / t, a * 600 / t, n };
        }
        // {damage, healing, final hits, damage taken} per 10 minutes on one hero, each over the games that have it; NaN under 3 games or 20 minutes. Not read is never 0.
        internal static double[] Output(IEnumerable<object> games)
        {
            var l = games.ToList(); return new[] { "dmg", "heal", "fh", "tk" }.Select(k => { var g = l.Where(x => J.N(x, "dur") >= 60 && J.N(x, k) >= 0).ToList(); double t = g.Sum(x => J.N(x, "dur")); return g.Count < 3 || t < 1200 ? double.NaN : g.Sum(x => J.N(x, k)) * 600 / t; }).ToArray();
        }
        // one number over every map that has it, a map with more games counting more; NaN with fewer than 3 maps
        internal static double Weighted(IEnumerable<object> rows, string k)
        {
            var l = rows.Where(x => J.N(x, k) >= 0).Select(x => new { V = J.N(x, k), W = J.N(x, "pm") > 0 ? J.N(x, "pm") : 1 }).ToList(); return l.Count < 3 ? double.NaN : l.Sum(x => x.V * x.W) / l.Sum(x => x.W);
        }
        // the hero's own average and the role's, over every map that has numbers. null when there are too few maps.
        internal static double[] Average(IEnumerable<object> rows)
        {
            var l = rows.Where(x => !double.IsNaN(J.N(x, "k")) && !double.IsNaN(J.N(x, "d")) && !double.IsNaN(J.N(x, "a"))).ToList();
            return l.Count < 3 ? null : new[] { Weighted(l, "k"), Weighted(l, "d"), Weighted(l, "a") };
        }
        internal static string F1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
    }

    public partial class MainWindow
    {
        string TitleName(string n) { Hero h = heroes.FirstOrDefault(x => HKey(x.Name) == HKey(n)); return h == null ? n : h.Name; }
        List<object> GamesOn206(string hero, string map)
        {
            return J.A(J.G(D, "player"), "recent").Where(m => (hero == "" || H4(J.S(m, "h")) == H4(hero)) && (map == "" || CwSlug(J.S(m, "map")) == CwSlug(map))).ToList();
        }
        // your games on this hero that count for "per 10 minutes": no swap, no 18v18. The chart and the table use the same ones.
        List<object> OwnFull206(Hero h) { return GamesOn206(h.Id, "").Where(m => J.S(m, "sw") != "True" && !J.S(m, "mode").Contains("18")).ToList(); }
        void OpenMap206(string name) { mapSel = name; Show("maps"); }

        // ------------------------------------------------------------ HEROES: maps, matchups, averages and the rate lines
        FrameworkElement HeroData206(Hero h)
        {
            var s = new StackPanel { Tag = "hero:data206" }; s.Children.Add(U.Section("Maps & matchups"));
            var g = narrow ? U.Cols(1) : U.Cols(1, 1); int cell = 0;
            Action<FrameworkElement> add = e =>
            {
                if (e == null) return; e.Margin = new Thickness(0, 0, narrow ? 0 : 28, 14);
                int row = narrow ? cell : cell / 2; while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                g.Children.Add(U.At(e, narrow ? 0 : cell % 2, row)); cell++;
            };
            add(HeroMaps206(h)); add(HeroVs206(h)); add(Safe("against every hero", () => HeroVsAll303(h)) as FrameworkElement); add(HeroWith303(h)); add(HeroAvg206(h)); add(Safe("180 days", () => HeroHist303(h)) as FrameworkElement ?? HeroTrend206(h)); add(HeroRanks303(h)); add(Safe("earlier seasons", () => HeroSeasons303(h)) as FrameworkElement);
            if (cell == 0) return null;
            s.Children.Add(g);
            s.Children.Add(SrcLine("maps, matchups, partners and averages from counterwatch.gg (all modes and ranks), daily rates from rivalstracker.com (ranked), your numbers from your saved games."));
            var c = U.Card(s); c.Tag = "jump:Maps & matchups"; return c;
        }

        FrameworkElement HeroMaps206(Hero h)
        {
            var ms = J.G(D, "mapStats") as Dictionary<string, object>; if (ms == null) return null;
            var l = MapLifts().SelectMany(kv => kv.Value.Where(x => x.H != null && x.H.Id == h.Id).Select(x => new { Key = kv.Key, x.Wr, x.Lift })).OrderByDescending(x => x.Lift).ToList();
            if (l.Count < 6) return null;
            var s = new StackPanel { Tag = "hero:maps206" }; s.Children.Add(Head206T("BEST AND WORST MAPS", "against their own average"));
            var pool = J.A(D, "maps").GroupBy(m => CwSlug(J.S(m, "n"))).ToDictionary(x => x.Key, x => J.S(x.First(), "n"));
            Action<string, double, double> row = (key, wr, lift) =>
            {
                string n; if (!pool.TryGetValue(key, out n)) return;
                var r = Data206.Record(GamesOn206(h.Id, n)); var c = U.Cols(1, -62, -52, -80);
                c.Children.Add(U.At(U.T(MapName(n), 13, P.Text), 0)); c.Children.Add(U.At(U.T(Data206.F1(wr) + "%", 13, P.Text, FontWeights.SemiBold), 1));
                c.Children.Add(U.At(U.T(Pts(lift), 12.5, lift >= 1 ? P.Green : lift <= -1 ? P.Red : P.Dim), 2));
                c.Children.Add(U.At(U.T(r[0] + r[1] == 0 ? "" : "you " + Data206.RecText(r), 12, P.Dim), 3));
                var b = new Border { Child = c, Padding = new Thickness(0, 3, 0, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Open " + MapName(n), Tag = "hero:map" }; U.Click(b, () => OpenMap206(n)); s.Children.Add(b);
            };
            foreach (var x in l.Take(3)) row(x.Key, x.Wr, x.Lift);
            s.Children.Add(new Border { Height = 1, Background = P.Line, Margin = new Thickness(0, 4, 0, 4) });
            foreach (var x in l.Skip(l.Count - 3)) row(x.Key, x.Wr, x.Lift);
            if (l.First().Lift - l.Last().Lift < 3) s.Children.Add(U.T("Small gaps: the map hardly matters for this hero.", 12, P.Dim2));
            return s;
        }

        FrameworkElement HeroVs206(Hero h)
        {
            var good = Data206.Matchups(h, heroes, true).Take(5).ToList(); var bad = Data206.Matchups(h, heroes, false).Take(5).ToList(); if (good.Count + bad.Count == 0) return null;
            var s = new StackPanel { Tag = "hero:vs206" }; s.Children.Add(Head206T("STRONG AND WEAK AGAINST", "a rating from duels and team fights, not a win rate"));
            Action<string, List<Data206.Pair>, Brush, string> line = (lab, l, col, sign) =>
            {
                if (l.Count == 0) { s.Children.Add(U.T(lab + ": nobody stands out", 12.5, P.Dim)); return; }
                var t = U.T(lab, 12, P.Dim); t.Margin = new Thickness(0, 4, 0, 4); s.Children.Add(t); var w = U.Wrap();
                foreach (var x in l)
                {
                    var o = Get(x.Id); if (o == null) continue; var id = o.Id; var av = U.Avatar(o, 38); av.HorizontalAlignment = HorizontalAlignment.Center;
                    var v = U.T(sign + Data206.F1(x.V), 12, col, FontWeights.SemiBold); v.HorizontalAlignment = HorizontalAlignment.Center;
                    var b = new Border { Child = U.Col(av, v), Width = 56, Margin = new Thickness(0, 0, 6, 6), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = o.Name + ", from " + x.N.ToString("N0", CultureInfo.InvariantCulture) + " players. Click to open their page.", Tag = "hero:vs" };
                    U.Click(b, () => SelectHero(id)); w.Children.Add(b);
                }
                s.Children.Add(w);
            };
            line("They beat", good, P.Green, "+"); line("They lose to", bad, P.Red, "−"); return s;
        }

        FrameworkElement HeroAvg206(Hero h)
        {
            var ms = J.G(D, "mapStats") as Dictionary<string, object>; if (ms == null) return null;
            var rows = ms.Values.SelectMany(m => J.A(m, "heroes")).Where(x => J.S(x, "conf") != "Low").ToList(); string k = HKey(h.Name);
            var hr = rows.Where(x => J.S(x, "id") == h.Id || HKey(J.S(x, "n")) == k).ToList(); var own = Data206.Average(hr); if (own == null) return null;
            var rr = rows.Where(x => J.S(x, "role") == h.Role).ToList(); var role = Data206.Average(rr); var mine = OwnFull206(h); var you = Data206.Per10(mine);
            var s = new StackPanel { Tag = "hero:avg206" }; s.Children.Add(Head206T("PER 10 MINUTES", you != null ? "you: " + you[3] + " games without a swap" : "yours shows after 3 games on this hero"));
            Action<string, string, string, string, Brush, bool> line = (a, b, c, d, col, head) =>
            {
                var r = U.Cols(1, -84, -84, -84); r.Margin = new Thickness(0, 3, 0, 3); int i = 0; foreach (var t in new[] { a, b, c, d }) { r.Children.Add(U.At(U.T(t, head ? 11.5 : 13, head ? P.Dim : i == 1 ? col : i == 0 ? P.Text : P.Dim, i == 1 && !head ? FontWeights.SemiBold : FontWeights.Normal), i)); i++; } s.Children.Add(r);
            };
            line("", "You", "Average", h.Role + "s", P.Dim, true); var names = new[] { "Kills", "Deaths", "Assists" };
            for (int i = 0; i < 3; i++)
            {   // green / red only when you are 15% or more off the average player on this hero
                double q = you == null || own[i] <= 0 ? 1 : you[i] / own[i]; bool better = i == 1 ? q <= 0.85 : q >= 1.15, worse = i == 1 ? q >= 1.15 : q <= 0.85;
                line(names[i], you == null ? "—" : Data206.F1(you[i]), Data206.F1(own[i]), role == null ? "—" : Data206.F1(role[i]), better ? P.Green : worse ? P.Red : P.Text, false);
            }
            // damage, and healing on heroes that heal. No line when the page has no number for the hero.
            var op = Data206.Output(mine); Func<double, string> big = v => double.IsNaN(v) ? "—" : Num(v, "#,0");
            // 3.0.3: no site we may use publishes final hits, so the only number to hold yours against is the players of that role in your own lobbies
            var fb = J.G(J.G(J.G(J.G(D, "player"), "ie"), "base"), h.Role); double fr = J.N(fb, "n") >= 30 ? J.N(fb, "fh") : double.NaN; if (!double.IsNaN(op[2])) line("Final hits", Data206.F1(op[2]), "—", double.IsNaN(fr) ? "—" : Data206.F1(fr) + "*", !double.IsNaN(fr) && op[2] >= fr * 1.15 ? P.Green : !double.IsNaN(fr) && op[2] <= fr * 0.85 ? P.Red : P.Text, false);
            for (int i = 0; i < 2; i++)
            {
                string key = i == 0 ? "dmg" : "heal"; double avg = Data206.Weighted(hr, key), ra = Data206.Weighted(rr, key); if (double.IsNaN(avg) || i == 1 && avg < Data206.Heals) continue;
                double q = double.IsNaN(op[i]) || avg <= 0 ? 1 : op[i] / avg; line(i == 0 ? "Damage" : "Healing", big(op[i]), big(avg), big(ra), q >= 1.15 ? P.Green : q <= 0.85 ? P.Red : P.Text, false);
            }
            // block D: no green or red, more isn't better or worse (a tank should take a lot)
            double ta = Data206.Weighted(hr, "tk"); if (!double.IsNaN(ta)) line("Damage taken", big(op[3]), big(ta), big(Data206.Weighted(rr, "tk")), P.Text, false);
            if (!double.IsNaN(op[2]) && !double.IsNaN(fr)) s.Children.Add(U.T("* the " + h.Role.ToLowerInvariant() + "s in your own lobbies. No public average for final hits.", 11.5, P.Dim2));
            return s;
        }

        // win, pick and ban rate, one small line each, from the days Timestream saved. Nothing is filled in for days it missed.
        FrameworkElement HeroTrend206(Hero h)
        {
            var l = J.A(J.G(D, "heroTrend"), h.Id).Select(x => J.Arr(x)).Where(a => a.Length >= 4).ToList(); if (l.Count == 0) return null;
            var s = new StackPanel { Tag = "hero:trend206" }; Func<object, string> day = x => { DateTime d; return DateTime.TryParseExact(Convert.ToString(x), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("MMM d", CultureInfo.InvariantCulture) : ""; };
            s.Children.Add(Head206T("DAY BY DAY", l.Count < 2 ? "" : "ranked, all ranks, " + day(l[0][0]) + " to " + day(l[l.Count - 1][0])));
            if (l.Count < 2) { s.Children.Add(U.T("Timestream saves the ranked rates (all ranks) once a day, starting " + day(l[0][0]) + ". The lines show from the second day on.", 12.5, P.Dim)); return s; }
            string[] names = { "Win rate", "Pick rate", "Ban rate" }; Brush[] cols = { P.Green, P.Blue, P.Red };
            for (int i = 0; i < 3; i++)
            {
                int ii = i; var pts = l.Where(a => a[ii + 1] != null).Select(a => new { D = DateTime.ParseExact(Convert.ToString(a[0]), "yyyy-MM-dd", CultureInfo.InvariantCulture), V = Convert.ToDouble(a[ii + 1], CultureInfo.InvariantCulture) }).ToList(); if (pts.Count < 2) continue;
                double w = 260, ht = 34, lo = pts.Min(x => x.V), hi = pts.Max(x => x.V), mid = (lo + hi) / 2, span = Math.Max(2, hi - lo), days = Math.Max(1, (pts.Last().D - pts[0].D).TotalDays);   // at least 2 points high, so noise doesn't look like a swing
                var c = new Canvas { Width = w, Height = ht, ToolTip = "Lowest " + Data206.F1(lo) + "%, highest " + Data206.F1(hi) + "%" };
                c.Children.Add(new Polyline { Points = new PointCollection(pts.Select(x => new Point((x.D - pts[0].D).TotalDays / days * w, ht / 2 - (x.V - mid) / span * (ht - 6)))), Stroke = cols[i], StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
                double diff = pts.Last().V - pts[0].V; var r = U.Row(U.T(names[i], 12.5, P.Dim), c, U.T("   " + Data206.F1(pts.Last().V) + "%", 13, P.Text, FontWeights.SemiBold), U.T("  " + (Math.Abs(diff) < 0.05 ? "no change" : Pts(diff)), 12, P.Dim)); ((FrameworkElement)r.Children[0]).Width = 70; r.Margin = new Thickness(0, 3, 0, 3); s.Children.Add(r);
            }
            return s;
        }

        // ------------------------------------------------------------ MAPS: your heroes on this map, public number next to your own record
        FrameworkElement MapYours206(string map, List<MapLift> lifts)
        {
            var games = GamesOn206("", map); var ids = games.GroupBy(m => H4(J.S(m, "h"))).OrderByDescending(x => x.Count()).Select(x => x.Key).Concat(pool.Select(H4)).Where(x => x != "" && Get(x) != null).Distinct().ToList(); if (ids.Count == 0) return null;
            var rows = ids.Select(id => { var h = Get(id); var ml = lifts == null ? null : lifts.FirstOrDefault(x => x.H != null && x.H.Id == h.Id); return new { H = h, L = ml, R = Data206.Record(games.Where(m => H4(J.S(m, "h")) == id)) }; })
                .Where(x => x.L != null || x.R[0] + x.R[1] > 0).OrderByDescending(x => pool.Contains(x.H.Id)).ThenByDescending(x => x.L == null ? -99 : x.L.Wr).Take(8).ToList(); if (rows.Count == 0) return null;
            var s = new StackPanel { Tag = "maps:yours206", Margin = new Thickness(0, 0, 0, 14) }; s.Children.Add(Head206T("YOUR HEROES HERE", "your pool first"));
            var hd = U.Cols(1, -72, -56, -76); int hi = 0; foreach (var t in new[] { "", "Win rate", "+/−", "Your games" }) hd.Children.Add(U.At(U.T(t, 11.5, P.Dim), hi++)); s.Children.Add(hd);
            foreach (var x in rows)
            {
                var hh = x.H; var c = U.Cols(1, -72, -56, -76); var av = U.Avatar(hh, 26); av.Margin = new Thickness(0, 0, 8, 0); var nm = U.T(hh.Name, 13, P.Text); nm.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(U.At(U.Row(av, nm), 0));
                Action<string, Brush, int> put = (t, b, col) => { var e = U.T(t, 13, b); e.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(U.At(e, col)); };
                put(x.L == null ? "—" : Data206.F1(x.L.Wr) + "%", x.L == null ? P.Dim2 : P.Text, 1); put(x.L == null ? "" : Pts(x.L.Lift), x.L == null ? P.Dim2 : x.L.Lift >= 1 ? P.Green : x.L.Lift <= -1 ? P.Red : P.Dim, 2);
                string rec = Data206.RecText(x.R); put(rec == "" ? "—" : rec, rec == "" ? P.Dim2 : x.R[0] > x.R[1] ? P.Green : x.R[0] < x.R[1] ? P.Red : P.Text, 3);
                var b0 = new Border { Child = c, Padding = new Thickness(0, 3, 0, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Open " + hh.Name + "'s page", Tag = "maps:hero" }; U.Click(b0, () => { sel = hh.Id; Show("heroes"); }); s.Children.Add(b0);
            }
            return s;
        }
        // every ranked map as a small button, so changing map doesn't need the list further down
        FrameworkElement MapPicker206(List<object> maps, string on, Action<string> select)
        {
            var w = U.Wrap(); w.Tag = "maps:picker206"; w.Margin = new Thickness(0, 0, 0, 14);
            foreach (var m in maps.OrderBy(x => MapName(J.S(x, "n")))) { string n = J.S(m, "n"); var b = U.SubTab(MapName(n), n.Equals(on, StringComparison.OrdinalIgnoreCase), () => select(n), 12); b.Margin = new Thickness(0, 0, 5, 5); b.ToolTip = J.S(m, "mode"); w.Children.Add(b); }
            return w;
        }

        // ------------------------------------------------------------ GUIDE: type a word, see every entry that has it
        internal static readonly List<string[]> GuideIndex206 = new List<string[]>();   // card, term, text, part: filled while the guide is drawn
        internal static List<string[]> GuideFind206(string q)
        {
            var words = (q ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (words.Length == 0) return new List<string[]>();
            Func<string[], bool> has = e => { var t = (e[0] + " " + e[1] + " " + e[2]).ToLowerInvariant(); return words.All(t.Contains); };
            return GuideIndex206.Where(has).OrderByDescending(e => words.All(e[1].ToLowerInvariant().Contains)).ToList();   // a match in the name goes first
        }
        Tuple<FrameworkElement, FrameworkElement> GuideSearch206(FrameworkElement pageBody, Action<string> open, out TextBox box)   // the search with its results, then the page
        {
            var tb = new TextBox { Width = narrow ? 300 : 420, FontSize = 13.5, Tag = "guide:search" }; var hits = new StackPanel { Visibility = Visibility.Collapsed, Tag = "guide:hits" }; box = tb;
            var row = U.Row(U.T("Search the guide", 13, P.Dim), U.Field(tb)); ((FrameworkElement)row.Children[0]).Margin = new Thickness(8, 0, 12, 0); ((FrameworkElement)row.Children[0]).VerticalAlignment = VerticalAlignment.Center; row.Margin = new Thickness(0, 4, 0, 10);
            tb.TextChanged += (o, e) =>
            {
                string q = tb.Text.Trim(); hits.Children.Clear(); bool on = q.Length >= 2; hits.Visibility = on ? Visibility.Visible : Visibility.Collapsed; pageBody.Visibility = on ? Visibility.Collapsed : Visibility.Visible; if (!on) return;
                var l = GuideFind206(q); var c = new StackPanel(); c.Children.Add(U.Section(l.Count == 0 ? "Nothing about \"" + q + "\"" : l.Count + (l.Count == 1 ? " entry" : " entries")));
                if (l.Count == 0) c.Children.Add(U.T("Try a shorter word. The search at the top of the window finds heroes and pages.", 13, P.Dim));
                foreach (var x in l) { var h = U.Row(U.T(x[1], 14.5, P.Yellow, FontWeights.SemiBold), U.T("   " + GuidePartName303(x[3]) + ", " + x[0], 12, P.Dim)); h.Margin = new Thickness(0, 8, 0, 1); h.Background = Brushes.Transparent; h.Cursor = System.Windows.Input.Cursors.Hand; h.ToolTip = "Open this part of the guide"; h.Tag = "guide:hit:" + x[3]; string pt = x[3]; U.Click(h, () => open(pt)); c.Children.Add(h); var t = U.T(x[2], 13, P.Text); t.TextWrapping = TextWrapping.Wrap; c.Children.Add(t); }
                hits.Children.Add(U.Card(c));
            };
            return Tuple.Create((FrameworkElement)U.Col(row, hits), pageBody);
        }

        // ------------------------------------------------------------ self-test
        void Data206SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (!Equals(a, b)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<string, double, double, double, double, string, object> game = (h, k, d, a, dur, o) => new Dictionary<string, object> { { "h", h }, { "k", k }, { "d", d }, { "a", a }, { "dur", dur }, { "out", o } };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<string, FrameworkElement> tag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
            step("2.0.6 hero numbers: record, per 10 minutes, matchup direction and limits", () =>
            {
                var gs = new[] { game("1", 10, 5, 2, 600, "win"), game("1", 20, 5, 2, 600, "loss"), game("1", 30, 5, 2, 600, "draw") };
                eq("record", Data206.RecText(Data206.Record(gs)), "1-1"); var p = Data206.Per10(gs); eq("kills per 10", p[0], 20.0); eq("deaths per 10", p[1], 5.0); if (Data206.Per10(gs.Take(2)) != null) throw new Exception("2 games are enough for a per-10 line");
                var a = heroes[0]; var b = heroes[1]; var ka = new Dictionary<string, double>(a.Vs); var kn = new Dictionary<string, int>(a.VsN);
                try
                {   // b beats a by 9
                    a.Vs.Clear(); a.VsN.Clear(); a.Vs[b.Id] = 9; a.VsN[b.Id] = 500; eq("a is weak to b", Data206.Matchups(a, new[] { a, b }, false).Count, 1);
                    eq("b is strong into a", Data206.Matchups(b, new[] { a, b }, true).Single().V, 9.0); a.VsN[b.Id] = 99; eq("too few players", Data206.Matchups(a, new[] { a, b }, false).Count, 0);
                }
                finally { a.Vs.Clear(); a.VsN.Clear(); foreach (var x in ka) a.Vs[x.Key] = x.Value; foreach (var x in kn) a.VsN[x.Key] = x.Value; }
            });
            step("2.0.6 hero page: Maps & matchups shows, the trend needs two days", () =>
            {
                var h = heroes.First(x => x.Name == "Spider-Man"); var d = (Dictionary<string, object>)D; object keep; d.TryGetValue("heroTrend", out keep);
                try
                {
                    d["heroTrend"] = new Dictionary<string, object> { { h.Id, new object[] { new object[] { "2026-12-20", 50.0, 10.0, 5.0 } } } }; var t1 = HeroTrend206(h); if (all(t1).OfType<Polyline>().Any() || !all(t1).OfType<TextBlock>().Any(x => x.Text.Contains("starting Dec 20"))) throw new Exception("one day should say when it started, with no line");
                    d["heroTrend"] = new Dictionary<string, object> { { h.Id, new object[] { new object[] { "2026-12-20", 50.0, 10.0, null }, new object[] { "2026-12-22", 52.0, 9.0, 5.0 } } } }; eq("lines (ban rate has one day only)", all(HeroTrend206(h)).OfType<Polyline>().Count(), 2);
                    d["heroTrend"] = new Dictionary<string, object>(); if (HeroTrend206(h) != null) throw new Exception("a trend without data");
                }
                finally { if (keep != null) d["heroTrend"] = keep; else d.Remove("heroTrend"); }
                SelectHero(h.Id); Show("heroes"); content.UpdateLayout();
                if (J.G(D, "mapStats") != null && h.Vs.Count > 10) foreach (var t in new[] { "jump:Maps & matchups", "hero:maps206", "hero:vs206", "hero:avg206" }) if (tag(t) == null) throw new Exception("missing on the hero page: " + t);
            });
            step("2.0.6 maps page: map buttons switch the map, your heroes show", () =>
            {
                var l = J.A(D, "maps").ToList(); if (l.Count < 2) return; string n = J.S(l[1], "n"); mapSel = J.S(l[0], "n"); Show("maps"); content.UpdateLayout(); var pk = tag("maps:picker206"); if (pk == null) throw new Exception("no map buttons"); eq("map buttons", ((WrapPanel)pk).Children.Count, l.Count);
                OpenMap206(n); eq("open map", mapSel, n); if (!all((DependencyObject)Content).OfType<TextBlock>().Any(x => x.Text == MapName(n) && x.FontSize > 20)) throw new Exception("the page doesn't show " + n);
                if (pool.Count > 0 && J.G(D, "mapStats") != null && tag("maps:yours206") == null) throw new Exception("no list of your heroes");
            });
            step("2.0.6 guide: search finds entries, by name first, and clears", () =>
            {
                Show("guide"); content.UpdateLayout(); if (GuideIndex206.Count < 70) throw new Exception("only " + GuideIndex206.Count + " entries in the search"); int n0 = GuideIndex206.Count; Show("guide"); eq("entries after a second visit", GuideIndex206.Count, n0);
                foreach (var t in new[] { "Tanks: main tank and off-tank", "Duelists: who does what", "Strategists: main healer and flex healer", "Team styles", "Playing dive", "Stopping a dive", "What really threatens you", "Ranked" }) if (!GuideIndex206.Any(x => x[0] == t)) throw new Exception("guide part missing: " + t);   // 3.0.3
                foreach (var h in heroes.Where(x => x.Sub != "" && !x.Multi)) if (!GuideIndex206.Any(x => x[2].Contains("\nHeroes: ") && x[2].Contains(h.Name))) throw new Exception(h.Name + " (" + h.Sub + ") is in no job list of the guide");
                eq("first hit", GuideFind206("peel")[0][1], "Peel"); eq("nothing", GuideFind206("zzzz").Count, 0); eq("empty", GuideFind206("  ").Count, 0);
                var tb = (TextBox)tag("guide:search"); tb.Text = "collector"; var hits = tag("guide:hits"); if (hits.Visibility != Visibility.Visible || !all(hits).OfType<TextBlock>().Any(x => x.Text == "The collector")) throw new Exception("typing doesn't show the entry"); tb.Text = ""; if (hits.Visibility == Visibility.Visible) throw new Exception("clearing keeps the results");
            });
        }
    }
}
