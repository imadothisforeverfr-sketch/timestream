// Timestream: HEROES > Tier list.
// Split out of RivalsCompanion.cs in 2.1, code unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ META
        // win rates sit close together, so the bar starts at 50% in the middle: right = wins more, left = wins less
        static FrameworkElement MidBar(double d, double span, Brush fill, double h)
        {
            double f = Math.Min(1, Math.Abs(d) / Math.Max(0.1, span)); var g = new Grid { Height = h, Tag = "meta:midbar" }; bool up = d >= 0;
            g.Children.Add(new Border { Background = P.B("#FFFFFF", 0.05), CornerRadius = new CornerRadius(h / 2) });
            foreach (var w in up ? new[] { 1, f, 1 - f } : new[] { 1 - f, f, 1 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, w), GridUnitType.Star) });
            Grid.SetColumnSpan(g.Children[0], 3); g.Children.Add(U.At(new Border { Background = fill, CornerRadius = up ? new CornerRadius(0, h / 2, h / 2, 0) : new CornerRadius(h / 2, 0, 0, h / 2) }, 1));
            g.Children.Add(U.At(new Border { Width = 2, Background = P.Dim2, HorizontalAlignment = up ? HorizontalAlignment.Left : HorizontalAlignment.Right, Margin = new Thickness(up ? -1 : 0, -2, up ? 0 : -1, -2) }, 1)); return g;
        }
        FrameworkElement MetaPage()
        {
            var g = U.Cols(1, 1);
            var tl = new StackPanel();
            tl.Children.Add(U.Section("Tier list"));
            { var hb = Safe("official banner", () => HotBanner303()); if (hb != null) tl.Children.Add(hb); }   // Hot303.cs
            if (!HotOn303) tl.Children.Add(Line206("Timestream's own list, updated " + J.S(D, "tierUpdated") + ". Half of it is win rate, a quarter picks and a quarter bans, in ranked at Celestial and above (rivalstracker.com). BIS is the best hero of each role. Point at a hero for the overall win, pick and ban rates; click to open it.", 12, P.Dim));
            { var md = Safe("meta diff", () => MetaDiffCard()); if (md != null) { ((FrameworkElement)md).Margin = new Thickness(0, 10, 0, 0); tl.Children.Add(md); } }   // 1.6.5
            { var mx = Safe("pool vs meta", () => MetaCrossCard204()); if (mx != null) tl.Children.Add(mx); }   // 2.0.4 (Pass204.cs)
            foreach (var t in Tiers303())
            {
                var name = J.S(t, "t");
                var row = U.Cols(-70, 1); row.Margin = new Thickness(0, 10, 0, 0);
                var badge = U.Slant(TierLetter(name, name.Length > 2 ? 19 : 26), P.TierB(name), new Thickness(10, 4, 10, 4), -12);
                badge.VerticalAlignment = VerticalAlignment.Top; badge.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(U.At(badge, 0));
                var w = U.Wrap();
                foreach (var id in J.SL(t, "h"))
                {
                    var h = Get(id); if (h == null) continue;
                    string sfx = id.Length > 4 ? (id == "10571" ? " (Van)" : id == "10572" ? " (Duel)" : " (Strat)") : "";
                    var p = HeroPill(h, sfx); { string hot = HotRates303(id); p.ToolTip = hot == "" ? OverallRates(id) : HotOn303 ? hot + "\nrivalstracker. " + OverallRates(id) : OverallRates(id) + "\n" + hot; }
                    if (pool.Contains(h.Id)) p.Background = P.B("#E9BE62", 0.15);
                    w.Children.Add(p);
                }
                row.Children.Add(U.At(w, 1));
                tl.Children.Add(row);
            }
            { var bl = Safe("buffs and nerfs", () => BalanceList303()) as FrameworkElement; if (bl != null) { bl.Margin = new Thickness(0, 10, 0, 0); tl.Children.Add(bl); } }   // 3.0.3 (Site303.cs)
            { var of = Safe("official rates", () => OfficialRates303()); if (of != null) tl.Children.Add(of); }   // Meta303.cs
            { var cp = Safe("line-ups", () => RoleComps303()); if (cp != null) tl.Children.Add(cp); }   // Pairs303.cs
            { var hp = Safe("hero pairs", () => HeroPairsCard303()); if (hp != null) tl.Children.Add(hp); }
            { var tu206 = Safe("team-ups", () => TeamUpLift206()); if (tu206 != null) tl.Children.Add(tu206); }
            g.Children.Add(U.At(narrow ? (UIElement)U.Card(tl) : U.Scroll(U.Card(tl)), 0));

            var mt = new StackPanel();
            var headRow = U.Wrap();
            headRow.Children.Add(U.Section("Ranked meta"));
            var sorts = U.Row(); sorts.Margin = new Thickness(24, 0, 0, 10);
            foreach (var s in new[] { new[] { "wr", "WIN %" }, new[] { "pr", "PICK %" }, new[] { "br", "BAN %" } })
            {
                bool on = metaSort == s[0];
                var b = U.Slant(U.H(s[1], 13, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(12, 4, 12, 4), -12);
                b.Margin = new Thickness(3, 0, 3, 0);
                string k = s[0];
                U.Click(b, () => { metaSort = k; Show("meta"); });
                sorts.Children.Add(b);
            }
            headRow.Children.Add(sorts);
            mt.Children.Add(headRow);
            { var sk = Safe("season", () => SeasonPick303()); if (sk != null) mt.Children.Add(sk); } bool past = Season303() != null;   // 3.0.3 (Site303.cs)
            var rp = U.Wrap(); rp.Margin = new Thickness(0, 0, 0, 6); rp.Tag = "meta:ranks";
            rp.Children.Add(U.T("RANK  ", 11.5, P.Dim, FontWeights.Bold));
            string mine = MyRankSlug();
            foreach (var r in RankSlugs)
            {
                if (r[0] != "all" && J.G(J.G(D, "rankMeta"), r[0]) == null) continue;
                bool on = statRank == r[0];
                var b = U.Slant(U.H(r[1] + (r[0] == mine ? " ★" : ""), 12.5, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(7, 3, 7, 3), -12);
                b.Margin = new Thickness(1, 2, 1, 2);   // 1.6.0 polish: tighter, so the row doesn't leave ETERNITY+ alone on a second line
                string tip = r[0] == "all" ? "Every rank together" : r[1].EndsWith("+") ? TitleCase(r[1].TrimEnd('+').Replace("GM", "Grandmaster")) + " and every rank above it, together" : TitleCase(r[1].Replace("GM", "Grandmaster")) + " only";
                if (r[0] == "bronze" && !HotOn303 && BronzeNote() != "") tip += ". " + BronzeNote();
                b.ToolTip = r[0] == mine ? tip + " · your rank" : tip;
                string sl = r[0];
                U.Click(b, () => { statRank = sl; ApplyRank(); Show("meta"); });
                rp.Children.Add(b);
            }
            if (!past) mt.Children.Add(rp);
            if (!past && !HotOn303 && statRank == "bronze" && BronzeNote() != "") { var bn = Line206(BronzeNote(), 12, P.Orange); bn.Tag = "meta:bronze"; bn.Margin = new Thickness(0, 0, 0, 4); mt.Children.Add(bn); }
            mt.Children.Add(U.T((past ? metaSeason303 + ", every ranked game at all ranks, from rivalstracker.com. Only this list shows it" : StatSource() + ". Win rates are used everywhere in the app") + (HotOn303 && !past ? ". A pick rate is the hero's share of their role." : ". Faded rows have under 300 matches, so treat them as rough.") + (metaSort == "wr" ? " Bars start at 50% in the middle." : ""), 12, P.Dim));
            var rates = heroes.ToDictionary(h => h.Id, h => MetaRates303(h));
            Func<Hero, double> key = h => rates[h.Id][metaSort == "pr" ? 1 : metaSort == "br" ? 2 : 0];
            if (past && !heroes.Any(h => !double.IsNaN(key(h)))) mt.Children.Add(U.T("No ban rates were kept for that season.", 13, P.Dim));
            var list = heroes.Where(h => !double.IsNaN(key(h))).OrderByDescending(key).ToList();
            double max = list.Count > 0 ? list.Max(key) : 1, min = metaSort == "wr" && list.Count > 0 ? Math.Floor(list.Min(key)) - 1 : 0;
            double span = metaSort == "wr" && list.Count > 0 ? Math.Max(2, list.Max(h => Math.Abs(key(h) - 50))) : 1;   // the longest bar = the hero furthest from 50%
            int rank = 0;
            foreach (var h in list)
            {
                rank++;
                var row = U.Cols(-36, -40, -170, 1, -70); row.Margin = new Thickness(0, 4, 0, 4);
                row.Children.Add(U.At(U.H(rank.ToString(), 15, rank <= 3 ? (Brush)P.HotV : P.Dim2), 0));
                row.Children.Add(U.At(U.Avatar(h, 30), 1));
                var nm = U.T(h.Name, 13.5, P.Text, FontWeights.SemiBold); nm.Margin = new Thickness(8, 0, 0, 0); nm.TextWrapping = TextWrapping.NoWrap;
                row.Children.Add(U.At(nm, 2));
                double v = key(h);
                Brush fill = metaSort == "wr" ? (v >= 51 ? (Brush)P.G(0, "#38A877", "#4CCB92") : v < 48.5 ? P.G(0, "#C84A62", "#F2636F") : (Brush)P.B("#C9CDD5")) : P.Hot;
                FrameworkElement bar = metaSort == "wr" ? MidBar(v - 50, span, fill, 9) : U.Bar((v - min) / Math.Max(1, max - min), fill, 9); bar.VerticalAlignment = VerticalAlignment.Center; bar.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(U.At(bar, 3));
                row.Children.Add(U.At(U.H(Pct(v), 15, P.Text), 4));
                double games = rates[h.Id][3]; if (games > 0) nm.ToolTip = games.ToString("N0") + " matches";
                if (!past && h.DpVer != "" && (HotOn303 || J.G(J.G(D, "rankMeta"), statRank) == null)) { nm.Text = h.Name + " (Duel)"; nm.ToolTip = "Each version is rated on its own: " + h.DpVer; }
                var lhc = past ? null : LocalHistChip(h); if (lhc != null) { row.Children.Remove(nm); var nmc = U.Col(nm); lhc.Margin = new Thickness(8, 1, 0, 0); lhc.HorizontalAlignment = HorizontalAlignment.Left; nmc.Children.Add(lhc); nmc.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(nmc, 2)); }
                var rb = new Border { Child = row, Opacity = games > 0 && games < 300 ? 0.55 : 1, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 2, 6, 2), Background = pool.Contains(h.Id) ? P.B("#E9BE62", 0.08) : Brushes.Transparent };
                string id = h.Id;
                U.Click(rb, () => SelectHero(id));
                mt.Children.Add(rb);
            }
            g.Children.Add(U.At(narrow ? (UIElement)U.Card(mt) : U.Scroll(U.Card(mt)), 1));
            return narrow ? (FrameworkElement)U.Scroll(R(g)) : g;
        }

        static string TitleCase(string x) { return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x.ToLowerInvariant()); }

        static readonly string[][] RankSlugs = { new[] {"all","ALL"}, new[] {"bronze","BRONZE"}, new[] {"silver","SILVER"}, new[] {"gold","GOLD"}, new[] {"platinum","PLATINUM"},
            new[] {"diamond","DIAMOND"}, new[] {"diamond-plus","DIAMOND+"}, new[] {"grandmaster","GM"}, new[] {"grandmaster-plus","GM+"}, new[] {"celestial","CELESTIAL"},
            new[] {"celestial-plus","CELESTIAL+"}, new[] {"eternity","ETERNITY"}, new[] {"eternity-plus","ETERNITY+"} };
        const int MinWrGames = 30; // below this a win rate is mostly luck, so it isn't shown or used for sorting

        string MyRankSlug()
        {
            var n = RankNow205().ToLowerInvariant();   // 2.0.5: from your points, like every other rank label
            if (n.StartsWith("one above")) return "eternity-plus";
            var w = n.Split(' ')[0];
            return RankSlugs.Any(r => r[0] == w) ? w : "all";
        }
        string RankLabel(string slug) { var r = RankSlugs.FirstOrDefault(x => x[0] == slug); return r == null ? "All ranks" : (slug == "all" ? "All ranks" : r[1].Substring(0, 1) + r[1].Substring(1).ToLowerInvariant().Replace("gm", "Grandmaster")); }
        // "52.1% won · 14.0% picked · 3.2% banned · 98,000 games" over all ranks (a Deadpool version by its own number)
        string OverallRates(string id)
        {
            var r = J.G(J.G(J.G(J.G(D, "rankMeta"), "all"), "h"), id == "10572" ? "1057" : id); if (r == null) return "No ranked games to go by yet";
            return "All ranks: " + Pct(J.N(r, "wr")) + " won · " + Pct(J.N(r, "pr")) + " picked · " + Pct(J.N(r, "br")) + " banned · " + J.N(r, "g").ToString("N0", CultureInfo.InvariantCulture) + " games";
        }
        void ApplyRank()
        {
            if (statRank == "") statRank = MyRankSlug();
            var rm = J.G(J.G(D, "rankMeta"), statRank);
            var hs = J.G(rm, "h");
            foreach (var h in heroes)
            {
                var x = J.G(hs, h.Id);
                if (x != null) { h.Wr = J.N(x, "wr"); h.Pr = J.N(x, "pr"); h.Br = J.N(x, "br"); h.G = (int)(double.IsNaN(J.N(x, "g")) ? 0 : J.N(x, "g")); }
                else { h.Wr = h.Wr0; h.Pr = h.Pr0; h.Br = h.Br0; h.G = double.IsNaN(h.Wr0) ? 0 : h.G0 > 0 ? h.G0 : MinWrGames; } // all-ranks meta: its real match count (small early in a season)
            }
            ApplyHot303();   // Hot303.cs: the official numbers for 48 hours after a new set
        }
        // a top-5 hero list from an old profile page, with the rest added from saved matches (build.py rankedCover)
        static string RankedCover(object p)
        {
            var c = J.G(p, "rankedCover"); double rv = J.N(c, "rv"), sv = J.N(c, "saved"), of = J.N(c, "of");
            if (double.IsNaN(of) || of <= 0 || double.IsNaN(rv) || rv + (double.IsNaN(sv) ? 0 : sv) >= of) return "";
            return " Your profile lists your top 5 heroes (" + rv + " of " + of + " games)" + (sv > 0 ? "; heroes marked saved come from " + sv + " ranked match" + (sv == 1 ? "" : "es") + " Timestream saved." : ".");
        }
        // rivalstracker's Bronze page holds about half of all ranked games (Silver: 2%), so players without a known rank are probably in it.
        // Said only while that is so: over 30% of all games.
        string BronzeNote()
        {
            Func<string, double> games = slug => { var hs = J.G(J.G(J.G(D, "rankMeta"), slug), "h") as Dictionary<string, object>; return hs == null ? 0 : hs.Values.Sum(x => { double n = J.N(x, "g"); return double.IsNaN(n) ? 0 : n; }); };
            double all = games("all"), bronze = games("bronze"); if (all <= 0 || bronze / all <= 0.3) return "";
            return "Bronze holds " + Math.Round(100 * bronze / all).ToString("0", CultureInfo.InvariantCulture) + "% of all games at this source, so it probably counts players without a known rank too";
        }
        string StatSource()
        {
            if (HotOn303) return HotSource303(); var rm = J.G(J.G(D, "rankMeta"), statRank);
            return rm == null ? "rivalstracker.com · all ranks" : "rivalstracker.com · " + RankLabel(statRank) + " · " + At12(J.S(rm, "at"));
        }
    }
}
