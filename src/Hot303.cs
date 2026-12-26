// Timestream 3.0.3: "Double G's numbers are in". When NetEase puts a new two-week set on its Hero Hot List, its win, pick and ban rates and a tier
// list made from them take over for 48 hours, then the app goes back to rivalstracker's by itself, also offline (user, 2026-12-24).
// update.py notes when the set came out, build.py works out its tiers (`official`: release, until, tiers). Nothing saved is changed: daily rates,
// "What changed" and the tier formula's cutoffs keep running on rivalstracker's numbers, because NetEase's pick rates are shares of a role.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Hot303
    {
        internal static double Now { get { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; } }
        internal static bool On(object official, double now) { double a = J.N(official, "release"), b = J.N(official, "until"); return a > 0 && b > a && now >= a && now < b && J.A(official, "tiers").Length > 0; }
        internal static string Until(double t) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime().ToString("dddd, MMM d, h:mm tt", CultureInfo.InvariantCulture); }
    }

    public partial class MainWindow
    {
        bool hotApplied303; Border hotToast303; double hotNow303 = double.NaN;   // hotNow303: the self-test's clock
        bool HotOn303 { get { return Hot303.On(J.G(D, "official"), double.IsNaN(hotNow303) ? Hot303.Now : hotNow303); } }
        object[] Tiers303() { return HotOn303 ? J.A(J.G(D, "official"), "tiers") : J.A(D, "tiers"); }
        string HotPeriod303() { var o = J.G(D, "official"); return Meta303.Day(J.S(o, "from")) + " to " + Meta303.Day(J.S(o, "to")); }
        // the end of ApplyRank (MetaPage.cs): the official numbers go over ours, or our tiers come back
        void ApplyHot303()
        {
            bool on = hotApplied303 = HotOn303; var tier = new Dictionary<string, string>(); if (on) foreach (var t in Tiers303()) foreach (var id in J.SL(t, "h")) tier[id] = J.S(t, "t");
            var tab = on ? HotTable303("pc", Meta303.OfficialRank(statRank)) : null; Func<string, string> tierOf = id => { string t; return tier.TryGetValue(id, out t) ? t : "?"; };
            foreach (var h in heroes)
            {
                h.Tier = !on ? J.S(h.Raw, "tier") : h.Id == "1057" ? tierOf("10571") + "/" + tierOf("10572") + "/" + tierOf("10573") : tier.ContainsKey(h.Id) ? tier[h.Id] : "";
                if (!on) continue; var r = J.A(tab, h.Id == "1057" ? "10572" : h.Id); if (r.Length != 3) { h.Wr = h.Pr = h.Br = double.NaN; h.G = 0; continue; }   // not on NetEase's list: no number, never another site's under its name
                h.Wr = Review206.Raw(r[0]); h.Pr = Review206.Raw(r[1]); h.Br = r[2] == null ? double.NaN : Review206.Raw(r[2]); h.G = 0;   // NetEase gives no number of games
            }
        }
        // every 5 minutes (RefreshIfDue): the 48 hours end by themselves, also without a refresh
        void HotTick303() { if (HotOn303 == hotApplied303) return; ApplyRank(); if (!HotOn303) CloseHotToast303(false); if (!(search.IsKeyboardFocused && search.Text.Length > 0)) Show(page); }
        string RateRank303() { if (!HotOn303) return RankLabel(statRank); string g = Meta303.OfficialRank(statRank); return g == "celestial-plus" ? "Celestial and above" : RankLabel(g); }
        string HotSource303() { return "NetEase's official numbers · PC, " + RateRank303() + " · " + HotPeriod303(); }
        // a win rate worth showing: enough games, or NetEase's, which come without a number of games
        bool RateOk303(Hero h) { return !double.IsNaN(h.Wr) && (HotOn303 || h.G >= MinWrGames); }
        // over the tier list while the official numbers are on
        FrameworkElement HotBanner303()
        {
            if (!HotOn303) return null; var a = U.H("DOUBLE G'S NUMBERS ARE IN", 17, P.Yellow); var s = new StackPanel(); s.Children.Add(a);
            s.Children.Add(Line206("This tier list and the win, pick and ban rates in the app now come from NetEase's own list, " + HotPeriod303() + ". The usual numbers come back on " + Hot303.Until(J.N(J.G(D, "official"), "until")) + ".", 12.5, P.Text));
            s.Children.Add(Line206("Same scoring as always: half win rate, a quarter picks, a quarter bans, on PC at Celestial and above. BIS is the best hero of each role. A pick rate is the hero's share of their role, and NetEase gives no number of games.", 12, P.Dim, 2));
            return new Border { Tag = "hot:banner", Child = s, BorderBrush = P.Yellow, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 8, 0, 4) };
        }
        // once per set, bottom left, until it is opened or closed; the saved-match note uses the right corner
        string HotKey303() { return J.S(J.G(D, "official"), "from"); }
        void HotNotice303()
        {
            if (shell == null || !HotOn303 || hotToast303 != null && shell.Children.Contains(hotToast303) || J.S(state, "hotSeen") == HotKey303()) return;
            var top = U.Wrap(); var t = U.H("DOUBLE G'S NUMBERS ARE IN", 15, P.Yellow); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 10, 0); top.Children.Add(t);
            top.Children.Add(U.Button("Open the tier list", () => { CloseHotToast303(true); Show("meta"); }));
            var x = U.T("✕", 14, P.Dim); x.Cursor = Cursors.Hand; x.Margin = new Thickness(8, 0, 0, 0); x.VerticalAlignment = VerticalAlignment.Center; x.MouseLeftButtonUp += (s, e) => CloseHotToast303(true); top.Children.Add(x);
            var note = U.T("NetEase's official rates, " + HotPeriod303() + ". They run the tier list until " + Hot303.Until(J.N(J.G(D, "official"), "until")) + ".", 12, P.Dim); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
            hotToast303 = new Border { Tag = "hot:toast", Child = U.Col(top, note), Background = P.Panel, BorderBrush = P.Yellow, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Width = 420, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 0, 24) };
            Grid.SetRow(hotToast303, 1); shell.Children.Add(hotToast303);
        }
        void CloseHotToast303(bool seen) { if (hotToast303 != null && shell != null) shell.Children.Remove(hotToast303); hotToast303 = null; if (seen && !SelfTest) { state["hotSeen"] = HotKey303(); SaveState(); } }

        void Hot303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, got, want) => { if (Convert.ToString(got, CultureInfo.InvariantCulture) != Convert.ToString(want, CultureInfo.InvariantCulture)) throw new Exception(n + ": got " + got + ", want " + want); };
            step("official numbers take over for 48 hours, then ours come back unchanged", () =>
            {
                var o = J.O(J.G(D, "official")); if (o == null || heroes.Count < 40 || J.A(o, "tiers").Length == 0) return; double kn = hotNow303; string kr = statRank; object ka, kb; o.TryGetValue("release", out ka); o.TryGetValue("until", out kb); object seen; bool had = state.TryGetValue("hotSeen", out seen);
                Func<string> all = () => string.Join(",", heroes.Select(h => h.Id + ":" + h.Tier + ":" + h.Wr.ToString("R", CultureInfo.InvariantCulture) + ":" + h.Pr.ToString("R", CultureInfo.InvariantCulture) + ":" + h.Br.ToString("R", CultureInfo.InvariantCulture) + ":" + h.G));
                try
                {
                    CloseHotToast303(false); state.Remove("hotSeen"); o["release"] = 1000000.0; o["until"] = 1172800.0; statRank = "all";
                    hotNow303 = 999999; ApplyRank(); string ours = all(); eq("before", HotOn303, false); if (HotBanner303() != null) throw new Exception("a banner before the set is out");
                    hotNow303 = 1172799; ApplyRank(); eq("on", HotOn303, true); if (all() == ours) throw new Exception("nothing changed"); var r = J.A(HotTable303("pc", "all"), "1036"); var sp = Get("1036"); eq("win rate", sp.Wr, Review206.Raw(r[0])); eq("ban rate", sp.Br, Review206.Raw(r[2]));
                    eq("tier", sp.Tier, J.S(J.A(o, "tiers").First(t => J.SL(t, "h").Contains("1036")), "t")); eq("best in slot", J.SL(J.A(o, "tiers")[0], "h").Count, 3);
                    foreach (var k in RankSlugs) { statRank = k[0]; ApplyRank(); if (heroes.Count(h => !double.IsNaN(h.Wr)) < 40) throw new Exception("few rates at " + k[0]); }
                    statRank = "all"; ApplyRank(); Show("meta"); if (HotBanner303() == null) throw new Exception("no banner"); HotNotice303(); HotNotice303(); eq("one notice", shell.Children.OfType<Border>().Count(b => Equals(b.Tag, "hot:toast")), 1);
                    Func<object, string> text = null; text = x => { var d = x as DependencyObject; if (d == null) return ""; var tb = d as TextBlock; return (tb == null ? "" : tb.Text + "\n") + string.Concat(LogicalTreeHelper.GetChildren(d).Cast<object>().Select(text)); };
                    Action<bool> words = now => { string t = text(OfficialRates303()); eq("official card " + now, t.Contains("run on the PC numbers") + " " + t.Contains("doesn't use these"), now + " " + !now); eq("source " + now, StatSource().StartsWith("NetEase"), now); eq("a rate without a number of games", RateOk303(sp), true); };
                    words(true); if (text(content).Contains("under 300 matches")) throw new Exception("game counts named with NetEase's numbers");
                    hotNow303 = 1172800; HotTick303(); words(false); eq("over", HotOn303, false); if (all() != ours) throw new Exception("our numbers did not come back"); eq("notice gone", shell.Children.OfType<Border>().Count(b => Equals(b.Tag, "hot:toast")), 0);
                    hotNow303 = 1100000; state["hotSeen"] = HotKey303(); HotNotice303(); eq("seen once", hotToast303 == null, true);
                }
                finally { hotNow303 = kn; statRank = kr; if (ka == null) o.Remove("release"); else o["release"] = ka; if (kb == null) o.Remove("until"); else o["until"] = kb; if (had) state["hotSeen"] = seen; else state.Remove("hotSeen"); CloseHotToast303(false); ApplyRank(); }
            });
        }
    }
}
