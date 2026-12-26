// Timestream 3.0.3: what the feature check of 2026-12-24 found missing. Buffs and nerfs per hero (NetEase's balance posts, in our own words), 180 days of
// rates, win rates against every hero, earlier seasons, what to do once an enemy has used their escape, and the hero and map pickers of Matches.
// Every number is public and about heroes, never about a player (build.py reads the pages; see "the site gaps" there).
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
    internal static class Site303
    {
        // one change of a balance post: "Force Physics: push distance 12m → 10m"
        internal static string FactText(object f)
        {
            string a = J.S(f, "a"), w = J.S(f, "w"), u = J.S(f, "u"), t; double up = J.N(f, "up");
            if (J.S(f, "t") != "") t = (w == "" ? "" : w + " ") + J.S(f, "f") + " → " + J.S(f, "t");
            else if (J.S(f, "gone") != "") t = w == "an effect" ? "one effect removed" : "no more " + w;
            else if (J.S(f, "new") != "") t = "new effect added";
            else if (!double.IsNaN(up)) t = w + (up > 0 ? " up" : " down") + (J.S(f, "by") == "" ? "" : " by " + J.S(f, "by"));
            else t = "changed";
            t = (a == "" ? "" : a + ": ") + t; if (a == "" && t.Length > 0) t = t.Substring(0, 1).ToUpperInvariant() + t.Substring(1);
            return t + (u == "" ? "" : " (team-up with " + u + ")");
        }
        internal static int Dir(object f) { double d = J.N(f, "d"); return d > 0 ? 1 : d < 0 ? -1 : 0; }
        // 1 = every clear change helps, -1 = every one hurts, 2 = some of both, 0 = nothing clear
        internal static int Verdict(IEnumerable<object> fs) { var l = fs.Select(Dir).ToList(); bool a = l.Contains(1), b = l.Contains(-1); return a && b ? 2 : a ? 1 : b ? -1 : 0; }
        internal static string VerdictText(int v) { return v == 1 ? "Buffed" : v == -1 ? "Nerfed" : v == 2 ? "Buffed and nerfed" : "Changed"; }
        internal static string Day(string iso, string fmt = "MMM d") { DateTime d; return DateTime.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString(fmt, CultureInfo.InvariantCulture) : ""; }
        internal static string PatchDay(object p) { return J.S(p, "v") != "" ? J.S(p, "v") : J.S(p, "on"); }
        // {hero key in the post, its changes} for one hero; Deadpool has one entry per role he plays
        internal static List<Tuple<string, object[]>> Of(object post, string id)
        {
            return J.A(post, "h").Select(x => J.Arr(x)).Where(a => a.Length == 2 && Convert.ToString(a[0]).StartsWith(id, StringComparison.Ordinal)).Select(a => Tuple.Create(Convert.ToString(a[0]), J.Arr(a[1]))).Where(x => x.Item2.Length > 0).ToList();
        }
        internal static string RoleOfId(string id) { return id == "10571" ? "Vanguard" : id == "10572" ? "Duelist" : id == "10573" ? "Strategist" : ""; }
        internal class VsRow { public string Id; public double Wr, N, Off; }
        // best first. Off = above or below this hero's own average against everyone, because a strong hero beats nearly all of them
        internal static List<VsRow> Vs(object table)
        {
            var d = table as Dictionary<string, object>; if (d == null) return new List<VsRow>();
            var l = d.Select(kv => new { kv.Key, A = J.Arr(kv.Value) }).Where(x => x.A.Length == 2).Select(x => new VsRow { Id = x.Key, Wr = Convert.ToDouble(x.A[0], CultureInfo.InvariantCulture), N = Convert.ToDouble(x.A[1], CultureInfo.InvariantCulture) }).ToList();
            double n = l.Sum(x => x.N), avg = n > 0 ? l.Sum(x => x.Wr * x.N) / n : 50; foreach (var x in l) x.Off = x.Wr - avg; return l.OrderByDescending(x => x.Wr).ToList();
        }
    }

    public partial class MainWindow
    {
        string SiteId303(Hero h) { return h.Id == "1057" ? "10572" : h.Id; }   // the site rates each of his roles; his Duelist is the one the app shows
        string SiteName303(string id) { var h = Get(H4(id)); string r = Site303.RoleOfId(id); return h == null ? "" : h.Name + (r == "" ? "" : " (" + r + ")"); }

        // ------------------------------------------------------------ buffs and nerfs
        UIElement Fact303(object f)
        {
            int d = Site303.Dir(f); var g = U.Cols(-18, 1); g.Margin = new Thickness(0, 2, 0, 2);
            var m = U.T(d > 0 ? "▲" : d < 0 ? "▼" : "•", 11.5, d > 0 ? (Brush)P.Green : d < 0 ? P.Red : P.Dim2); m.Margin = new Thickness(0, 1, 0, 0); m.ToolTip = d > 0 ? "Better for the hero" : d < 0 ? "Worse for the hero" : "Not clearly better or worse";
            g.Children.Add(U.At(m, 0)); g.Children.Add(U.At(Line206(Site303.FactText(f), 12.5, P.Text), 1)); return g;
        }
        FrameworkElement Balance303(Hero h)
        {
            var posts = J.A(D, "balance"); if (posts.Length == 0) return null; var mine = posts.Select(p => new { P = p, L = Site303.Of(p, h.Id) }).Where(x => x.L.Count > 0).ToList();
            var s = new StackPanel(); s.Children.Add(U.Section("Buffs and nerfs")); string newest = Site303.Day(Site303.PatchDay(posts[0]));
            if (mine.Count == 0) { s.Children.Add(U.T("Not changed in the last " + posts.Length + " balance patches.", 12.5, P.Dim)); return BalanceCard303(s); }
            if (!ReferenceEquals(mine[0].P, posts[0])) s.Children.Add(Line206("Not changed in the newest patch (" + newest + ").", 12, P.Dim));
            var older = new StackPanel { Visibility = Visibility.Collapsed, Tag = "balance:older" }; int n = 0;
            foreach (var x in mine)
            {
                var box = new StackPanel { Margin = new Thickness(0, 6, 0, 6) }; string url = J.S(x.P, "u");
                foreach (var part in x.L)
                {
                    int v = Site303.Verdict(part.Item2); string ro = Site303.RoleOfId(part.Item1);
                    box.Children.Add(U.Row(U.T(Site303.Day(Site303.PatchDay(x.P), "MMM d, yyyy"), 12.5, P.Dim, FontWeights.SemiBold), U.T("   " + Site303.VerdictText(v) + (ro == "" ? "" : " as " + ro), 13, v == 1 ? (Brush)P.Green : v == -1 ? P.Red : v == 2 ? P.Yellow : P.Dim, FontWeights.SemiBold)));
                    foreach (var f in part.Item2) box.Children.Add(Fact303(f));
                }
                if (url.StartsWith("https://www.marvelrivals.com/")) { var a = U.T("Official post ↗", 11.5, P.Blue); a.HorizontalAlignment = HorizontalAlignment.Left; a.Margin = new Thickness(18, 2, 0, 0); a.Tag = "balance:post"; U.Click(a, () => { if (!SelfTest) Open(url); }); box.Children.Add(a); }
                (n++ == 0 ? s : older).Children.Add(box);
            }
            if (older.Children.Count > 0)
            {
                string lab = older.Children.Count + (older.Children.Count == 1 ? " earlier patch" : " earlier patches"); var tog = U.T("▸ " + lab, 12.5, P.Orange, FontWeights.Bold); tog.Tag = "balance:more"; tog.HorizontalAlignment = HorizontalAlignment.Left;
                U.Click(tog, () => { bool open = older.Visibility != Visibility.Visible; older.Visibility = open ? Visibility.Visible : Visibility.Collapsed; tog.Text = (open ? "▾ hide " : "▸ ") + lab; }); s.Children.Add(tog); s.Children.Add(older);
            }
            return BalanceCard303(s);
        }
        static FrameworkElement BalanceCard303(StackPanel s) { var c = U.Card(s); c.Tag = "jump:Buffs and nerfs"; return c; }

        int balanceAt303;
        FrameworkElement BalanceList303()
        {
            var posts = J.A(D, "balance"); if (posts.Length == 0) return null; if (balanceAt303 >= posts.Length) balanceAt303 = 0; var post = posts[balanceAt303];
            var s = new StackPanel { Tag = "meta:balance" }; s.Children.Add(U.Section("Buffs and nerfs"));
            s.Children.Add(Line206("What each balance patch did to each hero, from the official posts. Point at a hero for the changes; click to open their page.", 12, P.Dim)); var w = U.Wrap(); w.Margin = new Thickness(0, 8, 0, 6);
            for (int i = 0; i < posts.Length; i++) { int at = i; var b = U.SubTab(Site303.Day(Site303.PatchDay(posts[i])), i == balanceAt303, () => { balanceAt303 = at; Show("meta"); }, 11.5); b.Margin = new Thickness(0, 0, 5, 4); b.Tag = "balance:patch:" + i; w.Children.Add(b); } s.Children.Add(w);
            var rows = J.A(post, "h").Select(x => J.Arr(x)).Where(a => a.Length == 2 && Get(H4(Convert.ToString(a[0]))) != null).Select(a => new { Id = Convert.ToString(a[0]), F = J.Arr(a[1]), V = Site303.Verdict(J.Arr(a[1])) }).ToList();
            foreach (var v in new[] { 1, -1, 2, 0 })
            {
                var l = rows.Where(x => x.V == v).ToList(); if (l.Count == 0) continue; Brush col = v == 1 ? (Brush)P.Green : v == -1 ? P.Red : v == 2 ? P.Yellow : P.Dim;
                var hd = U.T(Site303.VerdictText(v).ToUpperInvariant() + "  " + l.Count, 11.5, col, FontWeights.Bold); hd.Margin = new Thickness(0, 6, 0, 3); s.Children.Add(hd); var hw = U.Wrap();
                foreach (var x in l) { var h = Get(H4(x.Id)); string ro = Site303.RoleOfId(x.Id), id = h.Id; var p = HeroPill(h, ro == "" ? null : ro == "Vanguard" ? " (Van)" : ro == "Duelist" ? " (Duel)" : " (Strat)"); p.ToolTip = string.Join("\n", x.F.Take(9).Select(f => (Site303.Dir(f) > 0 ? "▲ " : Site303.Dir(f) < 0 ? "▼ " : "• ") + Site303.FactText(f))) + (x.F.Length > 9 ? "\n+" + (x.F.Length - 9) + " more" : ""); hw.Children.Add(p); }
                s.Children.Add(hw);
            }
            s.Children.Add(SrcLine("marvelrivals.com balance posts, " + posts.Length + " patches")); var c = U.Card(s); return c;
        }

        // ------------------------------------------------------------ 180 days, and every season before this one
        // one small line; marks = share of the width where a patch changed the hero, with its colour
        FrameworkElement Spark303(string name, List<Tuple<double, double>> pts, Brush col, List<Tuple<double, Brush, string>> marks)
        {
            if (pts.Count < 2) return null; double w = 260, ht = 38, lo = pts.Min(x => x.Item2), hi = pts.Max(x => x.Item2), mid = (lo + hi) / 2, span = Math.Max(2, hi - lo); var c = new Canvas { Width = w, Height = ht, Background = Brushes.Transparent, ToolTip = "Lowest " + Data206.F1(lo) + "%, highest " + Data206.F1(hi) + "%" };
            foreach (var m in marks ?? new List<Tuple<double, Brush, string>>()) c.Children.Add(new Line { X1 = m.Item1 * w, X2 = m.Item1 * w, Y1 = 0, Y2 = ht, Stroke = m.Item2, StrokeThickness = 2, Opacity = 0.55, ToolTip = m.Item3 });
            c.Children.Add(new Polyline { Points = new PointCollection(pts.Select(x => new Point(x.Item1 * w, ht / 2 - (x.Item2 - mid) / span * (ht - 6)))), Stroke = col, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            double diff = pts[pts.Count - 1].Item2 - pts[0].Item2; var r = U.Row(U.T(name, 12.5, P.Dim), c, U.T("   " + Data206.F1(pts[pts.Count - 1].Item2) + "%", 13, P.Text, FontWeights.SemiBold), U.T("  " + (Math.Abs(diff) < 0.05 ? "no change" : Pts(diff)), 12, P.Dim)); ((FrameworkElement)r.Children[0]).Width = 70; r.Margin = new Thickness(0, 3, 0, 3); return r;
        }
        FrameworkElement HeroHist303(Hero h)
        {
            Func<object, DateTime> day = x => DateTime.ParseExact(Convert.ToString(x), "yyyy-MM-dd", CultureInfo.InvariantCulture); var l = J.A(J.G(D, "heroHist"), SiteId303(h)).Select(x => J.Arr(x)).Where(a => a.Length >= 5).ToList(); if (l.Count < 3) return null;
            var d0 = day(l[0][0]); var d1 = day(l[l.Count - 1][0]); double days = Math.Max(1, (d1 - d0).TotalDays); int back = (int)Math.Round(days);
            var s = new StackPanel { Tag = "hero:hist303" }; s.Children.Add(Head206T("LAST " + (back + 3) + " DAYS", "ranked, Celestial and above" + (h.Id == "1057" ? ", as Duelist" : ""))); var marks = new List<Tuple<double, Brush, string>>();
            foreach (var p in J.A(D, "balance"))
            {
                string iso = Site303.PatchDay(p); if (Site303.Day(iso) == "") continue; double at = (day(iso) - d0).TotalDays / days; if (at < 0 || at > 1) continue;
                foreach (var x in Site303.Of(p, h.Id).Where(x => x.Item1 == SiteId303(h) || x.Item1 == h.Id)) { int v = Site303.Verdict(x.Item2); marks.Add(Tuple.Create(at, v == 1 ? (Brush)P.Green : v == -1 ? P.Red : P.Yellow, Site303.Day(iso) + ": " + Site303.VerdictText(v).ToLowerInvariant())); }
            }
            string[] names = { "Win rate", "Pick rate", "Ban rate" }; Brush[] cols = { P.Green, P.Blue, P.Red };
            for (int i = 0; i < 3; i++) { int ii = i; var e = Spark303(names[i], l.Where(a => a[ii + 1] != null).Select(a => Tuple.Create((day(a[0]) - d0).TotalDays / days, Convert.ToDouble(a[ii + 1], CultureInfo.InvariantCulture))).ToList(), cols[i], marks); if (e != null) s.Children.Add(e); }
            s.Children.Add(Line206(d0.ToString("MMM d", CultureInfo.InvariantCulture) + " to " + (d1.AddDays(2) > DateTime.Today ? DateTime.Today : d1.AddDays(2)).ToString("MMM d", CultureInfo.InvariantCulture) + ", three days a point." + (marks.Count > 0 ? " Upright lines are balance patches that changed " + h.Name + ": green a buff, red a nerf, yellow both." : ""), 11.5, P.Dim2, 4)); return s;
        }
        FrameworkElement HeroSeasons303(Hero h)
        {
            var l = J.A(D, "pastSeasons").Reverse().Select(x => new { N = J.S(x, "n"), A = J.A(J.G(x, "h"), H4(h.Id)) }).Where(x => x.A.Length >= 4 && x.A[0] != null && Convert.ToDouble(x.A[3], CultureInfo.InvariantCulture) >= 300).ToList(); if (l.Count < 2) return null;
            Func<object, double> d = v => v == null ? double.NaN : Convert.ToDouble(v, CultureInfo.InvariantCulture); var s = new StackPanel { Tag = "hero:seasons303" }; s.Children.Add(Head206T("EARLIER SEASONS", "every player, ranked, all ranks")); var hd = U.Cols(1, -76, -76, -76); int i = 0; foreach (var t in new[] { "", "Won", "Picked", "Banned" }) { hd.Children.Add(U.At(U.T(t, 11.5, P.Dim), i)); i++; } s.Children.Add(hd);
            l.Reverse(); foreach (var x in l.Take(6)) { var r = U.Cols(1, -76, -76, -76); r.Margin = new Thickness(0, 2, 0, 2); double wr = Math.Round(d(x.A[0]), 1); r.Children.Add(U.At(U.T(x.N, 12.5, P.Dim), 0)); r.Children.Add(U.At(U.T(Pct(wr), 12.5, wr >= 51 ? (Brush)P.Green : wr < 48.5 ? P.Red : P.Text, FontWeights.SemiBold), 1)); r.Children.Add(U.At(U.T(Pct(d(x.A[1])), 12.5, P.Text), 2)); r.Children.Add(U.At(U.T(Pct(d(x.A[2])), 12.5, P.Text), 3)); s.Children.Add(r); }
            var b = l.OrderByDescending(x => d(x.A[0])).First(); s.Children.Add(Line206("Best: " + b.N + " with " + Pct(d(b.A[0])) + "." + (l.Count > 6 ? " All " + l.Count + " are on the tier list, under Season." : ""), 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ win rate against every hero
        bool vsAll303;
        FrameworkElement HeroVsAll303(Hero h)
        {
            var l = Site303.Vs(J.G(J.G(D, "vsReal"), SiteId303(h))).Where(x => Get(H4(x.Id)) != null && H4(x.Id) != h.Id).ToList(); if (l.Count < 12) return null; var s = new StackPanel { Tag = "hero:vsall303" };
            s.Children.Add(Head206T("WIN RATE AGAINST EVERY HERO", "matches with one on each team")); Func<IEnumerable<Site303.VsRow>, UIElement> tiles = rows =>
            {
                var w = U.Wrap(); foreach (var x in rows)
                {
                    var o = Get(H4(x.Id)); string id = o.Id; var av = U.Avatar(o, 32); av.HorizontalAlignment = HorizontalAlignment.Center; var v = U.T(Data206.F1(x.Wr) + "%", 11.5, x.Off >= 2 ? (Brush)P.Green : x.Off <= -2 ? P.Red : P.Text, FontWeights.SemiBold); v.HorizontalAlignment = HorizontalAlignment.Center;
                    var b = new Border { Child = U.Col(av, v), Width = 52, Margin = new Thickness(0, 0, 5, 6), Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = "hero:vsall:tile", ToolTip = SiteName303(x.Id) + ": " + h.Name + " won " + Data206.F1(x.Wr) + "% of " + x.N.ToString("N0", CultureInfo.InvariantCulture) + " matches, " + Pts(x.Off) + " next to their average. Click to open the page." }; U.Click(b, () => SelectHero(id)); w.Children.Add(b);
                }
                return w;
            };
            if (vsAll303) s.Children.Add(tiles(l)); else { var a = U.T("Best", 12, P.Dim); a.Margin = new Thickness(0, 4, 0, 4); s.Children.Add(a); s.Children.Add(tiles(l.Take(6))); var z = U.T("Worst", 12, P.Dim); z.Margin = new Thickness(0, 2, 0, 4); s.Children.Add(z); s.Children.Add(tiles(l.Skip(l.Count - 6).Reverse())); }
            var tog = U.T(vsAll303 ? "▴ show less" : "▾ show all " + l.Count, 12, P.Yellow); tog.Tag = "hero:vsall:more"; tog.HorizontalAlignment = HorizontalAlignment.Left; U.Click(tog, () => { vsAll303 = !vsAll303; double y = detailScroll == null ? 0 : detailScroll.VerticalOffset; if (detailScroll != null) { detailScroll.Content = HeroDetail(h); detailScroll.ScrollToVerticalOffset(y); } }); s.Children.Add(tog);
            s.Children.Add(Line206("Green or red = 2 points or more off " + h.Name + "'s own average. All ranks, from rivalstracker.com.", 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ once they've used it
        FrameworkElement After303(Hero h)
        {
            var l = J.A(h.Raw, "after"); if (l.Length == 0) return null; var s = new StackPanel { Tag = "hero:after303", Margin = new Thickness(0, 12, 0, 0) }; s.Children.Add(U.T("ONCE THEY'VE USED IT", 11.5, P.Dim, FontWeights.Bold));
            var g = narrow ? U.Cols(1) : U.Cols(1, 1); int i = 0; if (!narrow) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            foreach (var x in l)
            {
                string cd = J.S(x, "cd"); var head = U.Wrap(); head.Children.Add(U.Key(J.S(x, "k"))); head.Children.Add(U.T(J.S(x, "n"), 13.5, P.Text, FontWeights.SemiBold)); if (cd != "" && !NoCd303(cd)) head.Children.Add(U.T("   " + cd, 12.5, P.Orange));
                var b = U.Col(head, Line206(J.S(x, "t"), 13, P.Text, 3)); b.Margin = new Thickness(0, 6, narrow ? 0 : 18, 4); if (narrow) { g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.Children.Add(U.At(b, 0, i)); } else g.Children.Add(U.At(b, i % 2, 0)); i++;
            }
            s.Children.Add(g); return s;
        }
        internal static bool NoCd303(string cd) { return cd.Trim() == "" || cd.StartsWith("no cooldown", StringComparison.OrdinalIgnoreCase); }
        // what a team-up does: always, and what the partner adds
        UIElement TeamText303(object t)
        {
            if (J.S(t, "a") == "") return null; var s = new StackPanel { Margin = new Thickness(44, 0, 0, 6), Tag = "teamup:text" }; s.Children.Add(Line206(J.S(t, "a"), 12.5, P.Text)); if (J.S(t, "b") != "") s.Children.Add(Line206("With " + J.S(t, "p") + " on your team: " + J.S(t, "b"), 12.5, P.Yellow, 2)); return s;
        }

        // ------------------------------------------------------------ the tier list in an earlier season
        string metaSeason303 = "";
        object Season303() { return metaSeason303 == "" ? null : J.A(D, "pastSeasons").FirstOrDefault(x => J.S(x, "n") == metaSeason303); }
        // {win, pick, ban, games} of a hero in the season picked, else what the page shows now
        double[] MetaRates303(Hero h)
        {
            var se = Season303(); if (se == null) return new[] { h.Wr, h.Pr, h.Br, h.G }; var a = J.A(J.G(se, "h"), H4(h.Id)); Func<int, double> d = i => a.Length > i && a[i] != null ? Convert.ToDouble(a[i], CultureInfo.InvariantCulture) : double.NaN; return new[] { d(0), d(1), d(2), double.IsNaN(d(3)) ? 0 : d(3) };
        }
        // a dark drop-down: what's picked, and a scrolling list under it
        Border Pick303(string tag, string tip, IEnumerable<string[]> items, string on, Action<string> picked)
        {
            var l = items.ToList(); var cur = l.FirstOrDefault(x => x[0] == on) ?? l.FirstOrDefault() ?? new[] { "", "" }; var name = U.T(cur[1], 12.5, on == "" ? (Brush)P.Text : P.Yellow, FontWeights.SemiBold); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var arrow = U.T("▾", 11, P.Dim); arrow.Margin = new Thickness(8, 0, 0, 0); arrow.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(arrow, Dock.Right); var row = new DockPanel(); row.Children.Add(arrow); row.Children.Add(name);
            var c = new Border { Child = row, Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 4, 9, 4), Margin = new Thickness(0, 0, 6, 4), Cursor = Cursors.Hand, Tag = tag, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(c, tip + ": " + cur[1]);
            Action open = () =>
            {
                if (SelfTest) return; var list = new StackPanel { MinWidth = Math.Max(170, c.ActualWidth - 10) }; var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = c, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 2 };
                foreach (var x in l) { string v = x[0]; bool me = v == cur[0]; var r = new Border { Child = U.T(x[1], 13, me ? (Brush)P.Yellow : P.Text), Padding = new Thickness(12, 6, 12, 6), Background = Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(5) }; r.MouseEnter += (s, e) => r.Background = P.Line; r.MouseLeave += (s, e) => r.Background = Brushes.Transparent; U.Click(r, () => { pop.IsOpen = false; picked(v); }); MakeKeyButton(r, () => { pop.IsOpen = false; picked(v); }); list.Children.Add(r); }
                var sv = U.Scroll(list); sv.MaxHeight = 380; pop.Child = new Border { Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Child = sv }; pop.IsOpen = true;
            };
            U.Click(c, open); MakeKeyButton(c, open); return c;
        }
        FrameworkElement SeasonPick303()
        {
            var l = J.A(D, "pastSeasons").Select(x => J.S(x, "n")).Where(x => x != "").ToList(); if (l.Count == 0) return null; string now = J.S(D, "season") == "" ? "This season" : J.S(D, "season"); if (metaSeason303 != "" && !l.Contains(metaSeason303)) metaSeason303 = "";
            var lab = U.T("SEASON  ", 11.5, P.Dim, FontWeights.Bold); lab.VerticalAlignment = VerticalAlignment.Center; var r = U.Row(lab, Pick303("meta:season", "Season", new[] { new[] { "", now + " (now)" } }.Concat(l.Select(x => new[] { x, x })), metaSeason303, v => { metaSeason303 = v; Show("meta"); })); r.Margin = new Thickness(0, 0, 0, 4); return r;
        }

        // ------------------------------------------------------------ Matches: one hero, one map
        string gamesHero303 = "", gamesMap303 = "";
        List<string> HeroesOf303(object m) { string src; var l = SegsOf(J.S(m, "id"), J.S(m, "h"), out src).Select(x => H4(x.Id)).ToList(); l.Add(H4(J.S(m, "h"))); return l.Where(x => x != "").Distinct().ToList(); }
        List<object> Narrow303(List<object> l) { return l.Where(m => (gamesHero303 == "" || HeroesOf303(m).Contains(gamesHero303)) && (gamesMap303 == "" || CwSlug(J.S(m, "map")) == gamesMap303)).ToList(); }
        FrameworkElement GamePicks303()
        {
            var all = Recent302(); if (all.Count < 2) { gamesHero303 = gamesMap303 = ""; return null; } Func<IEnumerable<string>, Func<string, string>, IEnumerable<string[]>> list = (ks, name) => ks.Where(x => x != "").GroupBy(x => x).OrderByDescending(g => g.Count()).ThenBy(g => name(g.Key)).Select(g => new[] { g.Key, name(g.Key) + " (" + g.Count() + ")" });
            var hs = list(all.SelectMany(HeroesOf303), HeroNameOf).ToList(); var names = all.Select(m => J.S(m, "map")).Where(x => x != "").GroupBy(CwSlug).ToDictionary(g => g.Key, g => MapName(g.First())); var ms = list(all.Select(m => J.S(m, "map")).Where(x => x != "").Select(CwSlug), k => names[k]).ToList();
            if (!hs.Any(x => x[0] == gamesHero303)) gamesHero303 = ""; if (!ms.Any(x => x[0] == gamesMap303)) gamesMap303 = ""; var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0); w.Tag = "games:picks303";
            w.Children.Add(Pick303("games:hero", "Hero", new[] { new[] { "", "Every hero" } }.Concat(hs), gamesHero303, v => { gamesHero303 = v; gamesShown = 40; FillGames(); })); w.Children.Add(Pick303("games:map", "Map", new[] { new[] { "", "Every map" } }.Concat(ms), gamesMap303, v => { gamesMap303 = v; gamesShown = 40; FillGames(); }));
            foreach (Border c in w.Children) c.Width = 146; return w;
        }

        // ------------------------------------------------------------ self-test
        void Site303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); Func<DependencyObject, List<string>> texts = d => all(d).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            Func<string, FrameworkElement> tag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, t));
            step("3.0.3 buffs and nerfs: our own wording, the direction and a hero's list", () =>
            {
                eq("number", Site303.FactText(M206("a", "Force Physics", "w", "damage", "f", "55", "t", "50", "d", -1)), "Force Physics: damage 55 → 50"); eq("removed", Site303.FactText(M206("a", "", "w", "damage falloff", "gone", 1, "d", 1, "u", "Hulk")), "No more damage falloff (team-up with Hulk)"); eq("up", Site303.FactText(M206("a", "Optic Blast", "w", "attack speed", "up", 1, "by", "12%")), "Optic Blast: attack speed up by 12%"); eq("unclear", Site303.FactText(M206("a", "Iron Fist", "w", "")), "Iron Fist: changed");
                eq("verdict", string.Join(",", new[] { L206(M206("d", 1), M206("d", 0)), L206(M206("d", -1)), L206(M206("d", 1), M206("d", -1)), L206(M206("d", 0)) }.Select(x => Site303.Verdict(x.Cast<object>()))), "1,-1,2,0");
                var d = (Dictionary<string, object>)D; object keep; d.TryGetValue("balance", out keep); var h = heroes.First(x => x.Id != "1057");
                try
                {
                    d["balance"] = L206(M206("on", "2026-12-08", "v", "2026-12-11", "u", "https://www.marvelrivals.com/x", "h", new object[] { L206(h.Id, new object[] { M206("a", "Kick", "w", "damage", "f", "5", "t", "4", "d", -1) }) }), M206("on", "2026-11-10", "v", "2026-11-13", "u", "", "h", new object[] { L206(h.Id, new object[] { M206("a", "Punch", "w", "damage", "f", "5", "t", "6", "d", 1) }) }));
                    var t = texts(Balance303(h)); if (!t.Contains("Kick: damage 5 → 4") || !t.Contains("▸ 1 earlier patch") || !t.Any(x => x.Contains("Nerfed"))) throw new Exception(string.Join(" | ", t)); balanceAt303 = 1; t = texts(BalanceList303()); if (!t.Any(x => x.StartsWith("BUFFED  1"))) throw new Exception(string.Join(" | ", t)); balanceAt303 = 0;
                    d["balance"] = L206(M206("on", "2026-12-08", "v", "", "h", L206())); if (!texts(Balance303(h)).Any(x => x.StartsWith("Not changed in the last"))) throw new Exception("a hero without changes");
                }
                finally { balanceAt303 = 0; if (keep != null) d["balance"] = keep; else d.Remove("balance"); }
            });
            step("3.0.3 win rate against every hero: best first, coloured against the hero's own average", () =>
            {
                var l = Site303.Vs(M206("1011", L206(60.0, 100), "1012", L206(50.0, 300))); eq("order", l[0].Id, "1011"); eq("off", l[0].Off, 7.5); eq("off 2", l[1].Off, -2.5); eq("none", Site303.Vs(null).Count, 0);
                int seen = 0; foreach (var h in heroes) foreach (var e in new[] { HeroVsAll303(h), HeroHist303(h), HeroSeasons303(h), After303(h) }) if (e != null) { seen++; if (texts(e).Any(x => x.Contains("NaN"))) throw new Exception(h.Name + ": NaN in " + e.Tag); } if (seen < 100 && J.G(D, "vsReal") is Dictionary<string, object> && ((Dictionary<string, object>)J.G(D, "vsReal")).Count > 40) throw new Exception("only " + seen + " cards");
            });
            step("3.0.3 earlier seasons: the tier list page shows that season's rates and comes back", () =>
            {
                var l = J.A(D, "pastSeasons"); if (l.Length == 0) return; string kp = page; try { Show("meta"); if (tag("meta:season") == null) throw new Exception("no season picker"); metaSeason303 = J.S(l[0], "n"); Show("meta"); var h = heroes.First(x => J.A(J.G(l[0], "h"), H4(x.Id)).Length > 3); eq("rate", MetaRates303(h)[0], J.A(J.G(l[0], "h"), H4(h.Id))[0]); if (tag("meta:ranks") != null) throw new Exception("rank buttons in an earlier season"); } finally { metaSeason303 = ""; Show("meta"); eq("back", MetaRates303(heroes[0])[0], heroes[0].Wr); Show(kp); }
            });
            step("3.0.3 matches: hero and map pickers narrow the list together", () =>
            {
                string kp = page, kf = gamesFilter; try
                {
                    gamesFilter = "All"; Show("match"); var games = Recent302(); if (games.Count < 2) return; if (tag("games:hero") == null || tag("games:map") == null) throw new Exception("no pickers"); var g = games.First(m => J.S(m, "h") != ""); gamesHero303 = H4(J.S(g, "h")); FillGames(); int n = all(gamesList).OfType<FrameworkElement>().Count(x => Equals(x.Tag, "sessions:row"));
                    eq("rows", n, Math.Min(40, games.Count(m => HeroesOf303(m).Contains(gamesHero303)))); gamesMap303 = CwSlug(J.S(g, "map")); if (gamesMap303 != "") { FillGames(); int k = all(gamesList).OfType<FrameworkElement>().Count(x => Equals(x.Tag, "sessions:row")); if (k < 1 || k > n) throw new Exception("map: " + k + " of " + n); }
                }
                finally { gamesHero303 = gamesMap303 = ""; gamesFilter = kf; Show(kp); }
            });
            step("3.0.3 trainer: by hero, by role, and three levels", () =>
            {
                string kk = quizKind206, kh = quizHero303, kr = quizRole303; int kl = quizLevel303; try
                {
                    var f = Facts206(); if (heroes.Count < 40 || f.Count < 100) return; var h = heroes.First(x => x.Id == "1036"); quizKind206 = ""; quizHero303 = h.Id; quizRole303 = ""; var l = QuizPool303(f); if (l.Count < 5 || l.Any(x => x.Hero != h.Id || x.Kind == "Whose" || x.Kind == "Pair")) throw new Exception("hero: " + l.Count);
                    quizHero303 = ""; quizRole303 = "Vanguard"; l = QuizPool303(f); if (l.Count < 20 || l.Any(x => x.Hero == "" || !Get(x.Hero).Is("Vanguard"))) throw new Exception("role: " + l.Count); var rnd = new Random(5); double[] gap = new double[3];
                    for (int lv = 0; lv < 3; lv++) { quizLevel303 = lv; foreach (var q in f.Where(x => x.Kind == "Damage" && x.V >= 20 && x.V <= 80).Take(60)) { var op = FactOptions206(q, f, rnd); if (op.Length != 4 || !op.Contains(q.Answer) || op.Distinct().Count() != 4) throw new Exception("options at level " + lv + ": " + string.Join(",", op)); gap[lv] += op.Select(o => { double v; return double.TryParse(o.Split(' ', '%')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Math.Abs(v - q.V) / q.V : 0; }).Sum(); } }
                    if (!(gap[0] > gap[1] && gap[1] >= gap[2])) throw new Exception("easy isn't easier: " + string.Join(", ", gap.Select(x => x.ToString("0.0", CultureInfo.InvariantCulture)))); if (TrainerCard206() == null) throw new Exception("no card");
                }
                finally { quizKind206 = kk; quizHero303 = kh; quizRole303 = kr; quizLevel303 = kl; }
            });
            step("3.0.3 cooldowns to watch: only abilities that have one", () => { eq("none", NoCd303("No cooldown, 2 drones") + "," + NoCd303("") + "," + NoCd303("8 s"), "True,True,False"); });
        }

        // ------------------------------------------------------------ the trainer's choices
        string quizHero303 = "", quizRole303 = ""; int quizLevel303 = 1;
        // questions that fit the choices. With one hero picked, "whose ability" and "who shares it" would give the answer away
        List<Fact206> QuizPool303(List<Fact206> all)
        {
            return all.Where(f => (quizKind206 == "" || f.Kind == quizKind206) && (quizHero303 == "" || f.Hero == quizHero303 && f.Kind != "Whose" && f.Kind != "Pair") && (quizRole303 == "" || f.Hero != "" && Get(f.Hero) != null && Get(f.Hero).Is(quizRole303))).ToList();
        }
        UIElement QuizPicks303(Action draw)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 0, 0, 6); w.Tag = "trainer:picks303"; Panel into = w; Func<Panel> group = () => { var g = new StackPanel { Orientation = Orientation.Horizontal }; w.Children.Add(g); return g; }; Action<string, bool, string, Action> tab = (t, on, tg, a) => { var b = U.SubTab(t, on, () => { a(); draw(); }, 11); b.Tag = tg; b.Margin = new Thickness(0, 0, 5, 4); into.Children.Add(b); }; Action gap = () => w.Children.Add(new Border { Width = 14 });
            var hc = Pick303("trainer:hero", "Hero", new[] { new[] { "", "Every hero" } }.Concat(heroes.OrderBy(h => h.Name).Select(h => new[] { h.Id, h.Name })), quizHero303, v => { quizHero303 = v; quizRole303 = ""; draw(); }); hc.Width = 150; w.Children.Add(hc); gap(); into = group();   // one group never breaks over two lines
            foreach (var r in new[] { "", "Vanguard", "Duelist", "Strategist" }) { string ro = r; tab(r == "" ? "ALL ROLES" : r.ToUpperInvariant() + "S", quizHero303 == "" && quizRole303 == r, "trainer:role:" + r, () => { quizRole303 = ro; quizHero303 = ""; }); } gap(); into = group();
            for (int i = 0; i < 3; i++) { int lv = i; tab(new[] { "EASY", "NORMAL", "HARD" }[i], quizLevel303 == i, "trainer:level:" + i, () => quizLevel303 = lv); } return w;
        }
    }
}
