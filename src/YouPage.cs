// Timestream 2.1: YOU is one page (docs/OVERHAUL_PLAN.md). Overview, Stats, Hero pool and Proficiency stand under each other in one
// scroll; the bar on top jumps between them and follows where you are. The four old page names stay valid: they are the parts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        const string YouKey = "mystats:";       // one scroll memory for the whole page
        StackPanel youHost, youBar; ScrollViewer youScroll;
        bool youReturn;                         // the next Show came from the tab: go back to where you were
        string youJumped = ""; double youJumpY = -1;
        internal static bool IsYou(string p) { return p == "you" || p == "stats" || p == "pool" || p == "prof"; }
        internal bool OnYou { get { return IsYou(page); } }

        FrameworkElement YouAll()
        {
            var host = new StackPanel { Tag = "you:all" };
            foreach (var t in TabGroups["mystats"]) { var part = new StackPanel { Tag = "you:part:" + t[0], Margin = new Thickness(0, t[0] == "you" ? 0 : 14, 0, 0) }; FillYouPart(part, t[0], t[1]); host.Children.Add(part); }
            {   // last on the page: where the numbers come from, and the import button
                var og = OwnGames206(); var win = og.Skip(Math.Max(0, og.Count - You206.Window)).ToList(); var src = Safe("you source", () => YouSource206(win, win.Where(g => g.Live).ToList())); if (src != null) host.Children.Add(U.Card(src));
            }
            youHost = host; youScroll = U.Scroll(host); return youScroll;
        }
        void FillYouPart(StackPanel part, string k, string title)
        {
                FrameworkElement el;
                try { el = k == "you" ? YouPage() : k == "stats" ? StatsPage() : k == "pool" ? PoolPage() : ProfPage(); }
                catch (Exception ex) { if (SelfTest) throw; HookError("you " + k, ex); el = U.Card(U.T(title + " couldn't be drawn. Press Update at the top.", 13, P.Dim)); }
                var sv = el as ScrollViewer; if (sv != null) { el = sv.Content as FrameworkElement; sv.Content = null; }
                try { LinkCards(el, k); } catch (Exception ex) { HookError("LinkCards " + k, ex); }
                part.Children.Clear();
                if (k == "stats") { var h = U.T(title, 20, P.Text, FontWeights.SemiBold, true); h.Margin = new Thickness(7, 0, 0, 6); part.Children.Add(h); }
                part.Children.Add(el);
        }
        // a click inside YOU (a filter, a sort, a goal): draw only that part again, the page stays where it is. New data, a resize or a
        // settings change goes through Show, which draws everything.
        void YouRedraw(string k)
        {
            var part = YouPart(k) as StackPanel; DependencyObject up = youScroll; while (up != null && up != content) up = LogicalTreeHelper.GetParent(up);
            if (!OnYou || part == null || up == null) { Show(k); return; }
            FillYouPart(part, k, TabGroups["mystats"].First(t => t[0] == k)[1]);
            if (youScroll.IsLoaded && !YouVisible(k)) YouGo(youScroll, k);
        }
        void FillYouBar()
        {
            if (youBar == null) return; youBar.Children.Clear();
            foreach (var t in TabGroups["mystats"]) { string k = t[0]; youBar.Children.Add(U.SubTab(t[1], k == page, () => YouJump(k), 13)); }
        }
        FrameworkElement YouPart(string k) { return youHost == null ? null : youHost.Children.OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, "you:part:" + k)); }
        static double YouTop(ScrollViewer sv, FrameworkElement el) { return sv.VerticalOffset + el.TransformToAncestor(sv).Transform(new Point(0, 0)).Y; }
        // is part k on the screen right now? A click inside it then only redraws, the page stays where it is
        bool YouVisible(string k)
        {
            var el = YouPart(k); if (el == null || youScroll == null || !youScroll.IsLoaded) return false;
            double y = YouTop(youScroll, el) - youScroll.VerticalOffset; return y < youScroll.ViewportHeight && y + el.ActualHeight > 0;
        }
        void YouJump(string k)
        {
            if (youScroll == null || !OnYou) { Show(k); return; }
            PushBack(); YouGo(youScroll, k);
        }
        void YouGo(ScrollViewer sv, string k)
        {
            if (sv != youScroll) return; var el = YouPart(k); if (el == null) return; sv.UpdateLayout();
            double y = k == "you" ? 0 : Math.Min(sv.ScrollableHeight, Math.Max(0, YouTop(sv, el) - 2)); youJumped = k; youJumpY = y; sv.ScrollToVerticalOffset(y); YouAt(k);
        }
        void YouAt(string k) { if (page == k || !OnYou) return; page = k; lastInGroup["mystats"] = k; FillYouBar(); }
        // after the new page is in: stay (y >= 0), or go to part `jump`; from then on the bar follows the scroll
        void YouAfter(string jump, double y)
        {
            var sv = youScroll; shownKey = YouKey; youJumped = ""; youJumpY = -1; bool ready = false;
            Action place = () => { if (sv != youScroll) return; if (jump != "") YouGo(sv, jump); else if (y >= 0) { sv.ScrollToVerticalOffset(y); lastRestore = y; } };
            RoutedEventHandler h = null;
            h = (s, e) =>
            {
                sv.Loaded -= h;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => { place(); ready = true; }));
                // again once pictures and late layout have settled, unless you already scrolled
                double at = -1;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => at = sv.VerticalOffset));
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => { if (jump != "" ? Math.Abs(sv.VerticalOffset - youJumpY) < 1 : y >= 0 && Math.Abs(sv.VerticalOffset - y) > 1 && Math.Abs(sv.VerticalOffset - at) < 1) place(); }));
            };
            if (sv.IsLoaded) h(null, null); else sv.Loaded += h;
            sv.ScrollChanged += (s, e) =>
            {
                if (!ready || sv != youScroll || !OnYou || e.OriginalSource != sv) return; scrollMem[YouKey] = sv.VerticalOffset;
                if (youJumped != "" && Math.Abs(sv.VerticalOffset - youJumpY) < 2) { YouAt(youJumped); return; }   // a short last part can't reach the top: the one you picked stays lit
                youJumped = ""; string cur = "you";
                foreach (var t in TabGroups["mystats"]) { var el = YouPart(t[0]); if (el != null && YouTop(sv, el) - sv.VerticalOffset <= 90) cur = t[0]; }
                YouAt(cur);
            };
        }

        void YouPageSelfTests(Action<string, Action> step)
        {
            step("2.1 YOU: four parts on one page, links land on their part, a click inside a part stays put, the bar follows, BACK returns", () =>
            {
                Action flush = () => { for (int i = 0; i < 3; i++) { Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout(); } };
                try
                {
                    if (recentListTest) throw new Exception("the old list switch is on"); Show("matchlog"); if (liveRecentHost != null) throw new Exception("READ & SAVED still lists your games");
                    Show("home"); scrollMem.Remove(YouKey); Show("you"); flush();
                    foreach (var k in new[] { "you", "stats", "pool", "prof" }) if (YouPart(k) == null) throw new Exception("no part " + k);
                    if (youScroll.VerticalOffset > 1 || youBar.Children.Count != 4) throw new Exception("doesn't start at the top");
                    if (youScroll.ScrollableHeight < 300) return;   // nothing to scroll (no games)
                    foreach (var k in new[] { "stats", "pool", "prof" })
                    {
                        Show("home"); flush(); Show(k); flush(); double y = YouTop(youScroll, YouPart(k)) - youScroll.VerticalOffset;
                        if (page != k || y < -3 || (y > 40 && youScroll.VerticalOffset < youScroll.ScrollableHeight - 2)) throw new Exception(k + " landed at " + y.ToString("0") + ", page " + page);
                    }
                    YouJump("stats"); flush(); double at = youScroll.VerticalOffset; Show("stats"); flush(); if (Math.Abs(youScroll.VerticalOffset - at) > 2) throw new Exception("a redraw moved the page");
                    youScroll.ScrollToVerticalOffset(at + 60); flush(); at = youScroll.VerticalOffset; Show("stats"); flush(); if (Math.Abs(youScroll.VerticalOffset - at) > 2) throw new Exception("a redraw moved the page by hand-scroll");
                    youScroll.ScrollToVerticalOffset(0); flush(); if (page != "you") throw new Exception("the bar doesn't follow: " + page);
                    YouJump("prof"); flush(); at = youScroll.VerticalOffset; YouRedraw("prof"); flush(); if (Math.Abs(youScroll.VerticalOffset - at) > 2) throw new Exception("a part redraw moved the page"); GoBack(); flush(); if (!OnYou || youScroll.VerticalOffset > 2) throw new Exception("BACK: " + page + " " + youScroll.VerticalOffset);
                    youScroll.ScrollToVerticalOffset(200); flush(); Show("home"); flush(); youReturn = true; Show("you"); flush(); if (Math.Abs(youScroll.VerticalOffset - 200) > 2) throw new Exception("the tab doesn't return to your place: " + youScroll.VerticalOffset);
                }
                finally { youReturn = false; Show("home"); }
            });
            step("2.1 YOU: time to draw (written to data\\you-times.txt)", () =>
            {
                Show("home"); UpdateLayout(); var w = System.Diagnostics.Stopwatch.StartNew(); Show("you"); double b = w.ElapsedMilliseconds; UpdateLayout(); double l = w.ElapsedMilliseconds; string o = "build " + b + " ms, with layout " + l + " ms";
                foreach (var k in new[] { "you", "stats", "pool", "prof" }) { w.Restart(); YouRedraw(k); double x = w.ElapsedMilliseconds; UpdateLayout(); o += "\r\n" + k + " " + x + " ms, with layout " + w.ElapsedMilliseconds; }
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "data", "you-times.txt"), o); Show("home");
            });
        }
    }
}
