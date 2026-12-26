// Timestream: HEROES: the hero list, a hero's page, and the helpers for hero cards.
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
        // ------------------------------------------------------------ HEROES
        Panel heroList; ScrollViewer detailScroll;

        FrameworkElement HeroesPage()
        {
            var g = U.Cols(-300, 1);
            if (narrow) { g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition()); }
            var left = new DockPanel();
            var pills = U.Wrap(); pills.Margin = new Thickness(0, 0, 0, 10);
            foreach (var r in new[] { "All", "Fav", "Pool", "Vanguard", "Duelist", "Strategist" })
            {
                bool on = r == roleFilter;
                var c = U.Chip(r == "Pool" ? "★ My pool" : r == "Fav" ? "♥ Favorites" : r, on ? P.Text : (r == "All" || r == "Pool" ? P.Text : r == "Fav" ? P.B("#FF5C8A") : P.RoleB(r)),
                               on ? (Brush)P.Sel : P.Panel2, on ? null : P.Line, 12.5);
                string rr = r;
                U.Click(c, () => { roleFilter = rr; Show("heroes"); });
                pills.Children.Add(c);
            }
            DockPanel.SetDock(pills, Dock.Top);
            left.Children.Add(pills);
            heroList = narrow ? (Panel)new WrapPanel() : new StackPanel();
            var ls = U.Scroll(heroList);
            if (narrow) ls.MaxHeight = 250;
            left.Children.Add(ls);
            FillHeroList();
            var lc = U.Card(left, 12);
            g.Children.Add(U.At(lc, 0));
            var host = new Grid();
            detailScroll = U.Scroll(HeroDetail(Get(sel)));
            host.Children.Add(detailScroll);
            g.Children.Add(narrow ? U.At(host, 0, 1) : U.At(host, 1));
            return g;
        }

        // ---- favorites: starred on the Heroes tab only (the heart on each hero in the list), saved per PC in state
        List<string> Favs() { var l = J.SL(state, "favorites"); return l; }
        bool IsFav(string id) { return Favs().Contains(id); }
        void ToggleFav(string id)
        {
            var l = Favs(); if (l.Contains(id)) l.Remove(id); else l.Add(id);
            state["favorites"] = l.ToArray(); SaveState();
        }

        void FillHeroList()
        {
            heroList.Children.Clear();
            var list = Filtered();
            var favs = Favs();
            bool split = roleFilter == "All" && list.Any(h => favs.Contains(h.Id));
            if (split)
            {
                AddListHeader("♥ My favorites", P.B("#FF5C8A"));
                foreach (var h in list.Where(h => favs.Contains(h.Id))) AddHeroRow(h);
                AddListHeader("ALL HEROES", P.Dim);
                list = list.Where(h => !favs.Contains(h.Id)).ToList();
            }
            if (roleFilter == "Fav" && list.Count == 0)
            {
                var t = U.T("No favorites yet. Click the ♡ next to any hero (in All) to add it here.", 13, P.Dim);
                t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(6, 6, 6, 6); heroList.Children.Add(t);
            }
            foreach (var h in list) AddHeroRow(h);
        }

        void AddListHeader(string text, Brush b)
        {
            var t = U.T(text, 11.5, b, FontWeights.Bold); t.Margin = new Thickness(8, heroList.Children.Count == 0 ? 2 : 10, 0, 4);
            if (narrow) { t.Width = 9999; t.MaxWidth = 2000; }
            heroList.Children.Add(t);
        }

        static TextBlock TierLetter(string t, double size) { var x = U.H(t, size, P.TierFg(t)); x.TextWrapping = TextWrapping.NoWrap; return x; }
        void AddHeroRow(Hero h)
        {
            {
                bool on = h.Id == sel;
                var row = U.Cols(-44, 1, -32, -24);
                row.Children.Add(U.At(U.Avatar(h, 38), 0));
                var name = U.H(h.Name, 16, on ? P.Text : P.B("#D6D9E6"));
                name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
                var sub = U.T((pool.Contains(h.Id) ? "★ " : "") + (h.Multi ? "Multi-role" : h.Role + (h.Sub != "" && !narrow ? " · " + h.Sub.Split(' ')[0] : "")) + (double.IsNaN(h.Sens) ? "" : "  ·  sens " + h.Sens.ToString("0.00", CultureInfo.InvariantCulture)), 11.5, pool.Contains(h.Id) ? P.Yellow : P.Dim);
                sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
                var nm = U.Col(name, sub); nm.Margin = new Thickness(8, 0, 2, 0); nm.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(U.At(nm, 1));
                if (h.Tier != "")
                {
                    var tb = U.Slant(TierLetter(h.Tier.Split('/')[0], h.Tier.Split('/')[0].Length > 2 ? 10 : 13), P.TierB(h.Tier.Split('/')[0]), new Thickness(h.Tier.Split('/')[0].Length > 2 ? 5 : 7, 1, h.Tier.Split('/')[0].Length > 2 ? 5 : 7, 1), -12);
                    tb.HorizontalAlignment = HorizontalAlignment.Right; tb.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(U.At(tb, 2));
                }
                bool fav = IsFav(h.Id);
                var heart = new TextBlock { Text = fav ? "♥" : "♡", FontSize = 19, Foreground = fav ? P.B("#FF5C8A") : P.Dim2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand, ToolTip = fav ? "Remove from favorites" : "Add to favorites", Background = Brushes.Transparent, Padding = new Thickness(2, 0, 0, 2) };
                string hid = h.Id;
                heart.MouseLeftButtonDown += (s0, e0) => e0.Handled = true;
                heart.MouseLeftButtonUp += (s0, e0) => { e0.Handled = true; ToggleFav(hid); FillHeroList(); };
                row.Children.Add(U.At(heart, 3));
                var b = new Border
                {
                    Child = row, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 1, 4, 1), CornerRadius = new CornerRadius(10),
                    Background = on ? (Brush)P.G(0, P.RoleHex(h.Role).Replace("#", "#55"), "#00000000") : Brushes.Transparent,
                    BorderBrush = on ? P.RoleB(h.Role) : Brushes.Transparent, BorderThickness = new Thickness(on ? 1 : 0)
                };
                string id = h.Id;
                b.MouseEnter += (s, e) => { if (id != sel) b.Background = P.B("#1D2033"); };
                b.MouseLeave += (s, e) => { if (id != sel) b.Background = Brushes.Transparent; };
                b.Cursor = Cursors.Hand;
                if (narrow) b.Width = 235;
                b.Tag = id;
                // 1.4.2: select the row that is really under the pointer (hit test at the click point), and only when the
                // button went down and up on that same row, so a scroll between press and release can't pick another hero
                b.MouseLeftButtonDown += (s, e) => heroPress = RowUnder(e);
                b.MouseLeftButtonUp += (s, e) => { if (e.Timestamp == 0) { SelectHero(id); return; } var at = RowUnder(e); bool ok = at != null && at == heroPress; heroPress = null; if (ok) SelectHero(at); };
                heroList.Children.Add(b);
            }
        }

        string heroPress;
        // the hero row (Tag = hero id) at the mouse position in the hero list, or null
        string RowUnder(MouseEventArgs e)
        {
            if (heroList == null) return null;
            var hit = heroList.InputHitTest(e.GetPosition(heroList)) as DependencyObject;
            while (hit != null && hit != heroList)
            {
                var fe = hit as FrameworkElement;
                if (fe != null && fe.Parent == heroList && fe.Tag is string) return (string)fe.Tag;
                hit = VisualTreeHelper.GetParent(hit) ?? LogicalTreeHelper.GetParent(hit);
            }
            return null;
        }

        // 1.5.0: double-click a hero (card, chip or avatar) on COUNTER PICK or WHO COUNTERS ME: their hero page, scrolled to
        // the combos. The first click still does what a single click does; BACK returns to the counters page.
        void OnCountersDoubleClick(object s, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || (page != "counter" && page != "threats")) return;
            var id = HeroUnder(e.OriginalSource as DependencyObject); if (id == null || Get(id) == null) return;
            e.Handled = true; OpenHeroAt(id, "Combos");
        }
        internal void OpenHeroAt(string id, string card) { pendingJump = card; SelectHero(id); }
        // the one hero whose avatar sits in the smallest box around the clicked spot; null when that box holds several heroes
        internal static string HeroUnder(DependencyObject d)
        {
            for (int up = 0; d != null && up < 8; up++)
            {
                var ids = new HashSet<string>(); CollectHeroUids(d, ids, 0);
                if (ids.Count == 1) return ids.First();
                if (ids.Count > 1) return null;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
        static IEnumerable<DependencyObject> AllVisuals(DependencyObject d)
        {
            yield return d;
            if (!(d is Visual)) yield break;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) foreach (var c in AllVisuals(VisualTreeHelper.GetChild(d, i))) yield return c;
        }
        static void CollectHeroUids(DependencyObject d, HashSet<string> ids, int depth)
        {
            var u = d as UIElement; if (u != null && u.Uid != null && u.Uid.StartsWith("hero:")) ids.Add(u.Uid.Substring(5));
            if (depth > 7 || ids.Count > 1 || !(d is Visual)) return;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) CollectHeroUids(VisualTreeHelper.GetChild(d, i), ids, depth + 1);
        }
        // 1.6.0 (user: "i want every card to take me somewhere"): a card with nothing clickable in it opens the page that goes deeper
        // on it, matched by its title. A card with nowhere sensible to go (patch notes, guide text, a hero's own kit) is left alone (3.0.3: no hover text that only says there is nothing to open).
        static readonly string[][] CardLinks = {
            new[] { "LAST GAME RECAP", "match", "impact:last", "Open this game in Matches" },
            new[] { "RECENT RANKED MATCHES", "match", "", "Open Matches: each game in full" },
            new[] { "RECENT QUICK PLAY MATCHES", "match", "", "Open Matches: each game in full" },
            new[] { "WIN RATE BY MAP", "maps", "", "Open the maps: layouts and what each map asks of you" },
            new[] { "ROLE PROFILE", "pool", "", "Open your hero pool: your heroes by role" },
            new[] { "BY MODE", "stats", "", "Open your stats: every number by mode and season" },
            new[] { "YOUR RECORD BY MODE", "stats", "", "Open your stats: every number by mode and season" },
            new[] { "BY SEASON", "stats", "", "Open your stats: every number by mode and season" },
            new[] { "STREAK", "plan", "mine:tilt", "Open Ranked: streaks and how you play after a losing run" },
            new[] { "RANK SCORE", "match", "", "Open Matches: the games behind each rise and drop" },
            new[] { "STRENGTHS", "match", "", "Open Matches: the games these come from" },
            new[] { "WHAT'S LOSING GAMES", "match", "", "Open Matches: the games these come from" },
            new[] { "WHY YOU DIED", "match", "", "Open Matches: the games these come from" },
            new[] { "VS PLAYERS AT YOUR RANK", "meta", "", "Open the tier list: what's strong at your rank" },
            new[] { "GAMEPLAY BRIEFING", "match", "", "Open Matches: check the briefing against your last game" },
            new[] { "WHAT THE NUMBERS SAY ABOUT MAPS", "maps", "", "Open the maps" },
            new[] { "YOUR SAVED SCOREBOARDS", "stats", "", "Open your stats: the numbers these scoreboards add up to" },
        };
        void LinkCards(FrameworkElement el, string pg)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            foreach (var b in all(el).OfType<Border>().ToList())
            {
                object o; if (!U.Cards.TryGetValue(b, out o)) continue;
                // v1.7: never on the MATCH BREAKDOWN card (it's filled after this runs, and the tooltip covered the STAT BREAKDOWN rows)
                if (all(b).OfType<FrameworkElement>().Any(x => x.Cursor == Cursors.Hand || x is ButtonBase || x is TextBox || x is Selector || Equals(x.Tag, "match:inspectcard"))) continue;
                var title = (all(b).OfType<TextBlock>().Select(x => (x.Text ?? "").Trim()).FirstOrDefault(x => x.Length > 0) ?? "").ToUpperInvariant();
                var m = CardLinks.FirstOrDefault(x => title.StartsWith(x[0]));
                if (m != null && !(m[1] == pg && (m[2] == "" || Equals(b.Tag, m[2]))))
                {
                    string to = m[1], tag = m[2];
                    U.Click(b, () => ShowAt(to, tag == "" ? null : tag));
                    b.ToolTip = b.ToolTip != null ? b.ToolTip + "\n\nClick: " + m[3] : (object)m[3];
                    var edge = b.BorderBrush; b.MouseEnter += (s0, e0) => b.BorderBrush = P.B("#FFFFFF", 0.22); b.MouseLeave += (s0, e0) => b.BorderBrush = edge;
                }
            }
        }

        // 1.6.2 (user): YOU MAY LIKE. Ways compared: (a) sub-role + the kinds of tools in the kit (dash, flight, heal, shield…), both
        // already in the hero data; (b) role + range + mobility (no range field we trust); (c) what players of this hero also play
        // (no public source allows it); (d) your own pool. Picked: (a), with your pool and proficiency as a small tiebreak so a hero you
        // already play doesn't crowd out new ones. Each pick says why. Wrong picks can be reported: feedback starts on "· You may like".
        internal List<Tuple<Hero, string>> YouMayLike(Hero h)
        {
            if (h == null) return new List<Tuple<Hero, string>>();
            var mine = new HashSet<string>(J.A(J.G(D, "player"), "prof").Select(e => J.S(e, "id")));
            Func<Hero, Tuple<double, string>> score = o =>
            {
                double sc = 0; var why = new List<string>();
                bool sameRole = o.Role == h.Role || (o.Roles != null && h.Roles != null && o.Roles.Intersect(h.Roles).Any());
                if (sameRole) sc += 3;
                if (h.Sub != "" && o.Sub == h.Sub) { sc += 4; why.Add("also a " + h.Sub.ToLowerInvariant()); }
                var share = h.Provides.Keys.Intersect(o.Provides.Keys).Where(k => k != "heal" || h.Role != "Strategist").ToList();
                var uni = h.Provides.Keys.Union(o.Provides.Keys).Count();
                if (uni > 0) sc += 4.0 * share.Count / uni;
                if (share.Count > 0) why.Add("has " + string.Join(" and ", share.Take(2)) + " like " + h.Name);
                if (!sameRole) sc -= 2;
                if (mine.Contains(o.Id)) sc -= 0.5;   // new heroes first
                if (why.Count == 0) why.Add(sameRole ? "same role, a different take on it" : "a similar kit in another role");
                return Tuple.Create(sc, char.ToUpper(why[0][0]) + string.Join(", ", why).Substring(1));
            };
            return heroes.Where(o => o.Id != h.Id).Select(o => new { o, s = score(o) }).Where(x => x.s.Item1 >= 4).OrderByDescending(x => x.s.Item1).ThenBy(x => x.o.Name)
                         .Take(3).Select(x => Tuple.Create(x.o, x.s.Item2)).ToList();
        }
        // 2.0.1 (user, Groot tab note): also suggest heroes from OTHER roles, so a one-role player can branch out. Same idea as
        // above: the same play style (dive, brawl, flyer, anti-dive…) and the same kinds of tools, in a role you don't play here.
        static readonly string[] StyleWords = { "anti-dive", "dive", "brawl", "flyer", "hitscan", "projectile", "shield", "zone", "flex" };
        static string StyleOf(Hero x) { var s = (x.Sub ?? "").ToLowerInvariant(); var w = StyleWords.FirstOrDefault(s.Contains); return w ?? ""; }
        internal List<Tuple<Hero, string>> YouMayLikeOther(Hero h)
        {
            if (h == null) return new List<Tuple<Hero, string>>();
            var myRoles = new HashSet<string>(h.Roles ?? new List<string> { h.Role }) { h.Role };
            string st = StyleOf(h);
            return heroes.Where(o => o.Id != h.Id && !o.Multi && !myRoles.Contains(o.Role)).Select(o =>
            {
                double sc = 0; var why = new List<string>();
                if (st != "" && StyleOf(o) == st) { sc += 4; why.Add("also plays " + (st == "anti-dive" ? "anti-dive" : st == "flex" ? "flexibly" : st == "shield" ? "around shields" : "as " + (st == "brawl" ? "a brawler" : st == "flyer" ? "a flyer" : st == "zone" ? "zone control" : st))); }
                var share = h.Provides.Keys.Intersect(o.Provides.Keys).Where(k => k != "heal").ToList();
                var uni = h.Provides.Keys.Union(o.Provides.Keys).Count();
                if (uni > 0) sc += 4.0 * share.Count / uni;
                if (share.Count > 0) why.Add("has " + string.Join(" and ", share.Take(2)) + " like " + h.Name);
                if (why.Count == 0) why.Add("a similar kit");
                return new { o, sc, why = o.Role + ": " + string.Join(", ", why) };
            }).Where(x => x.sc >= 3).OrderByDescending(x => x.sc).ThenBy(x => x.o.Name)
              .GroupBy(x => x.o.Role).SelectMany(g => g.Take(2)).OrderByDescending(x => x.sc).Take(3)
              .Select(x => Tuple.Create(x.o, x.why)).ToList();
        }
        FrameworkElement YouMayLikeCard(Hero h)
        {
            var picks = YouMayLike(h); var other = YouMayLikeOther(h); if (picks.Count == 0 && other.Count == 0) return null;
            var s = new StackPanel(); s.Children.Add(U.Section("You may like"));
            var hint = U.T("If you like " + h.Name + ", try these. Picked from sub-role and the kinds of tools in each kit.", 12, P.Dim); hint.TextWrapping = TextWrapping.Wrap; s.Children.Add(hint);
            foreach (var set in new[] { Tuple.Create("", picks), Tuple.Create("IN ANOTHER ROLE", other) })
            {
            if (set.Item2.Count == 0) continue;
            if (set.Item1 != "") { var ol = U.T(set.Item1, 11.5, P.Dim, FontWeights.Bold); ol.Margin = new Thickness(0, 8, 0, 0); ol.Tag = "maylike:other"; s.Children.Add(ol); }
            var g = new UniformGrid { Columns = narrow ? 1 : 3, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var p0 in set.Item2)
            {
                var o = p0.Item1; string id = o.Id;
                var why = U.T(p0.Item2, 12, P.Dim); why.TextWrapping = TextWrapping.Wrap;
                var row = U.Cols(-44, 1); row.Children.Add(U.At(U.Avatar(o, 36), 0));
                var col = U.Col(U.T(o.Name, 14, P.Text, FontWeights.SemiBold), why); col.Margin = new Thickness(8, 0, 6, 0); row.Children.Add(U.At(col, 1));
                var b = new Border { Child = row, Background = P.Panel2, CornerRadius = new CornerRadius(8), Padding = new Thickness(8), Margin = new Thickness(0, 0, 8, 6), BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1) };
                b.Tag = "maylike:" + id; Link(b, "Open " + o.Name, () => SelectHero(id));
                g.Children.Add(b);
            }
            s.Children.Add(g);
            }
            var wrong = U.T("A pick that makes no sense? Tell us", 11.5, P.Dim2); wrong.Tag = "maylike:report";
            Link(wrong, "Opens feedback about " + h.Name + " · You may like", () => ShowFeedback(h.Name + " · You may like")); s.Children.Add(wrong);
            var c = U.Card(s); c.Tag = "jump:You may like"; return c;
        }

        void SelectHero(string id)
        {
            if (page == "heroes" && id != sel) PushBack();
            sel = id;
            if (page != "heroes") { Show("heroes"); return; }
            FillHeroList();
            detailScroll.Content = HeroDetail(Get(id));
            detailScroll.ScrollToTop();
        }

        UIElement HeroDetail(Hero h)
        {
            var sp = new StackPanel();
            if (h == null) return sp;
            var r = h.Raw; var off = J.G(r, "off");

            // ---- banner
            var banner = new Grid { Height = 176, ClipToBounds = true };
            // 1.6.0 polish (calm): a dark panel with a soft role tint, no dot pattern, no big slanted name
            var bannerB = new Border { CornerRadius = new CornerRadius(12), Background = U.Calm ? P.G(0, "#0F1114", "#0F1114", "#40" + P.RoleHex(h.Role).Substring(1)) : P.Banner(h.Role), Margin = new Thickness(7), ClipToBounds = true, Child = banner };
            if (!U.Calm) banner.Children.Add(new Rectangle { Fill = P.Halftone(0.10) });
            var portrait = U.Bmp(h.Portrait, 900) ?? U.Bmp(h.Card, 900);
            if (portrait != null)
            {
                var img = new Image { Source = portrait, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Width = narrow ? 330 : 420, Margin = new Thickness(0, -6, 0, 0) };
                var mask = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 0)); mask.GradientStops.Add(new GradientStop(Colors.Black, 0.35));
                img.OpacityMask = mask;
                banner.Children.Add(img);
            }
            var bleft = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            bleft.Children.Add(U.Row(
                U.T(h.Role, 12.5, P.RoleB(h.Role), FontWeights.SemiBold),
                h.Roles.Count > 1 ? (UIElement)U.T("   also " + string.Join(", ", h.Roles.Where(x => x != h.Role)), 12.5, P.B("#FFFFFF", 0.7)) : null,
                SubFor(h) != "" ? U.T("   " + SubFor(h), 12.5, P.Dim) : null,
                pool.Contains(h.Id) ? U.T("   ★ your pool", 12.5, P.Yellow, FontWeights.SemiBold) : null));
            var nameT = U.T(h.Name, 34, Brushes.White, FontWeights.SemiBold, true);
            nameT.TextWrapping = TextWrapping.NoWrap; nameT.Margin = new Thickness(0, 0, 0, 6);
            bleft.Children.Add(nameT);
            var chips = U.Wrap(); chips.MaxWidth = 640;
            if (h.Hp != "") chips.Children.Add(U.Chip("♥ " + h.Hp, Brushes.White, P.B("#000000", 0.35)));
            if (h.Speed != "") chips.Children.Add(U.Chip("➜ " + h.Speed, Brushes.White, P.B("#000000", 0.35)));
            bleft.Children.Add(chips);
            var links = U.Row(U.Button("Counter this hero", () => { pickAllies = false; if (!enemies.Contains(h.Id) && enemies.Count < 6) enemies.Add(h.Id); Show("counter"); }));
            links.Margin = new Thickness(-5, 12, 0, 0);
            bleft.Children.Add(links);
            banner.Children.Add(bleft);
            sp.Children.Add(bannerB);
            string rv = HeroRoleView(h);
            if (rv != "")
            {
                // 2.0.1 (user): one role at a time, each with its own playstyle, combos, abilities and upgrades
                var sw = U.Wrap(); sw.Margin = new Thickness(6, 0, 0, 10);
                sw.Children.Add(U.T("PLAY " + h.Name.ToUpperInvariant() + " AS  ", 12, P.Dim, FontWeights.Bold));
                foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" }.Where(x => h.Roles.Contains(x)))
                {
                    string ro = role; bool on = ro == rv;
                    var lab = KitExtraS("role_play", h.Name, ro, "sub");
                    var b = U.Chip(ro.ToUpperInvariant() + (lab != "" ? "  ·  " + lab.ToLowerInvariant() : ""), on ? P.Black : P.RoleB(ro), on ? P.RoleB(ro) : P.B("#FFFFFF", 0.05), P.RoleB(ro), 12.5);
                    b.Margin = new Thickness(0, 0, 8, 4); b.Tag = "dprole:" + ro; b.Cursor = Cursors.Hand;
                    U.Click(b, () => { if (dpRole == ro) return; dpRole = ro; var y = detailScroll.VerticalOffset; detailScroll.Content = HeroDetail(h); detailScroll.ScrollToVerticalOffset(y); });
                    sw.Children.Add(b);
                }
                sp.Children.Add(sw);
            }
            var lhd = LocalHistChip(h); if (lhd != null && !J.A(J.G(D, "player"), "recent").Any(m => H4(J.S(m, "h")) == H4(h.Id)))   /* 2.1: the card below says it */ { var lr = U.Row(U.T("Your games on " + h.Name + ":", 12, P.Dim), lhd); lr.Margin = new Thickness(4, 0, 0, 8); sp.Children.Add(lr); }   // v1.7

            // ---- stat tiles
            var tiles = new UniformGrid { Columns = narrow ? 3 : 5 };
            tiles.Children.Add(LinkTile("Open the tier list: every hero's win, pick and ban rate", () => Show("meta"), Tile("WIN RATE", Pct(h.Wr), h.Wr >= 51 ? P.Green : h.Wr < 48.5 ? P.Red : P.Text, (HotOn303 ? "NetEase, " + (h.DpVer != "" ? "Duelist" : RateRank303()) : h.DpVer != "" && J.G(J.G(D, "rankMeta"), statRank) == null ? h.DpVer + " (Duelist shown)" : h.G > 0 ? RankLabel(statRank) + " · " + h.G.ToString("N0") + " matches" : "all ranks"), (h.Wr - 40) / 20, h.Wr >= 51 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.Hot)));
            tiles.Children.Add(LinkTile("Open the tier list: every hero's win, pick and ban rate", () => Show("meta"), Tile("PICK RATE", Pct(h.Pr), P.Text, HotOn303 ? "of " + (h.DpVer != "" ? "Duelist" : h.Role) + " picks" : "of ranked games", h.Pr / 40, P.B("#C9CDD5"))));
            tiles.Children.Add(LinkTile("Open the tier list: every hero's win, pick and ban rate", () => Show("meta"), Tile("BAN RATE", Pct(h.Br), h.Br > 15 ? P.Red : P.Text, h.Br > 15 ? "often banned, have a backup" : "", h.Br / 60, P.G(0, "#F0934E", "#E0A046"))));
            var tt = h.Tier == "" ? "—" : h.Tier;
            tiles.Children.Add(LinkTile("Open the tier list: the full tier list", () => Show("meta"), Tile("TIER", tt, P.TierFg(tt.Split('/')[0]) == (Brush)P.Text ? (Brush)P.Text : P.TierB(tt.Split('/')[0]), h.Tier == "" ? "no ranked games to go by" : HotOn303 ? "from NetEase, high ranks" : "Timestream's list, high ranks", double.NaN, null)));
            tiles.Children.Add(LinkTile("Your sens for this hero, next to the pros' (below)", () => ShowAt("heroes", "sens:card"), Tile("YOUR SENS", double.IsNaN(h.Sens) ? "—" : h.Sens.ToString("0.00", CultureInfo.InvariantCulture), P.HotV, SensNote(h), double.NaN, null, true)));
            { var yg = Safe("your games", () => HeroGamesCard(h)); if (yg != null) sp.Children.Add(yg); }   // 2.1 (Matches.cs)
            // ---- two columns
            var two = U.Cols(1, 1);
            var lcol = new StackPanel(); var rcol = new StackPanel();
            two.Children.Add(U.At(lcol, 0)); two.Children.Add(U.At(rcol, 1));

            var tools = new StackPanel();
            tools.Children.Add(U.Section("Your tools"));
            var prov = h.Provides.Where(kv => Logic.Word.ContainsKey(kv.Key)).ToList();
            if (prov.Count == 0) tools.Children.Add(U.T("No hard crowd control. Win with damage, angles and timing.", 13.5, P.Dim));
            foreach (var kv in prov)
            {
                var row = U.Cols(-120, 1);
                var lab = U.Chip(Logic.W(kv.Key), P.Black, CcBrush(kv.Key)); lab.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(U.At(lab, 0));
                row.Children.Add(U.At(U.T(string.Join("  ·  ", kv.Value), 13.5, P.Text), 1));
                row.Margin = new Thickness(0, 1, 0, 1);
                tools.Children.Add(row);
            }
            var toolsCard = U.Card(tools);

            var combos = J.A(r, "combos");
            var ccs = CreatorCombosFor(h.Name);
            string rview = HeroRoleView(h);
            if (rview != "")
            {
                // a combo titled "Vanguard …" / "Duelist …" / "Strategist …" belongs to that role only
                Func<object, bool> mine = c => { var t0 = J.S(c, "t"); var own = h.Roles.FirstOrDefault(x => t0.StartsWith(x, StringComparison.OrdinalIgnoreCase)); return own == null || own == rview; };
                combos = combos.Where(mine).ToArray(); ccs = ccs.Where(mine).ToArray();
            }
            {
                // 1.5.0: ONE combo list (user). Our own first (hero-text.json), then creators' (creator-combos.json, credited); one of ours
                // with exactly the same moves in the same order as a creator's is dropped. 4 shown, the rest behind "N more".
                // "Submit a combo" sends a player's combo for review. 3.0.3: the look is ComboBlock (user: "sleeker and premium").
                var cs = new StackPanel();
                var chead = new DockPanel();
                var sub = U.Button("Submit a combo", () => ShowSubmitCombo(h)); sub.Tag = "combos:submit"; sub.ToolTip = "Send us a combo for " + h.Name + ": we check it against the kit and add the good ones, credited, in an update";
                DockPanel.SetDock(sub, Dock.Right); chead.Children.Add(sub); chead.Children.Add(U.Section("Combos"));
                chead.Margin = new Thickness(0, 0, 0, 9);   // the first combo's top line stays clear of the button
                cs.Children.Add(chead);
                var ccMoves = new HashSet<string>(ccs.Select(c => ComboMoves(J.S(c, "c"))));
                var list = combos.Where(c => !ccMoves.Contains(ComboMoves(J.S(c, "c")))).Select(c => Tuple.Create(c, false)).Concat(ccs.Select(c => Tuple.Create(c, true))).ToList();
                if (list.Count == 0) { var none = U.T("No combo worth learning yet. Know one that works? Send it in.", 12.5, P.Dim); none.Margin = new Thickness(0, 2, 0, 4); cs.Children.Add(none); }
                else
                {
                    var more = new StackPanel { Visibility = Visibility.Collapsed };
                    int i = 0;
                    foreach (var c in list) (i++ < 4 ? cs : more).Children.Add(ComboBlock(h, c.Item1, c.Item2));
                    if (more.Children.Count > 0)
                    {
                        int n = more.Children.Count;
                        var tog = U.T("▸ " + n + " more", 12.5, P.Orange, FontWeights.Bold); tog.Margin = new Thickness(0, 2, 0, 4); tog.Tag = "combos:more";
                        U.Click(tog, () => { bool open = more.Visibility != Visibility.Visible; more.Visibility = open ? Visibility.Visible : Visibility.Collapsed; tog.Text = open ? "▾ show fewer" : "▸ " + n + " more"; });
                        cs.Children.Add(more); cs.Children.Add(tog);
                    }
                }
                var comboCard = U.Card(cs); comboCard.Tag = "jump:Combos";
                lcol.Children.Add(comboCard);
            }
            // 1.5.0: movement tricks (movement-tech.json, hand-checked like creator combos, creator credited)
            var mts = MovementFor(h.Name);
            if (mts.Length > 0)
            {
                var ms = new StackPanel(); ms.Children.Add(U.Section("Movement"));
                var mn = U.T("Ways to move faster or harder to hit, from content creators, each step checked against " + h.Name + "'s current abilities and keys.", 11.5, P.Dim); mn.TextWrapping = TextWrapping.Wrap; mn.Margin = new Thickness(0, 0, 0, 4); ms.Children.Add(mn);
                foreach (var m in mts)
                {
                    var box = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
                    box.Children.Add(U.T(J.S(m, "t"), 14, P.Text, FontWeights.SemiBold));
                    var by = new TextBlock { FontSize = 11.5, Foreground = P.Orange, Margin = new Thickness(0, 1, 0, 0) }; by.Inlines.Add(new System.Windows.Documents.Run("by " + J.S(m, "by")));
                    if (J.S(m, "link").StartsWith("https://")) { by.Inlines.Add(new System.Windows.Documents.Run("  ·  ")); var url = J.S(m, "link"); var hl = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("watch ↗")) { Foreground = P.Blue }; hl.Click += (o, e) => Open(url); by.Inlines.Add(hl); }
                    box.Children.Add(by);
                    if (J.S(m, "c") != "") box.Children.Add(ComboRail(J.S(m, "c"), r));
                    if (J.S(m, "d") != "") { var d1 = U.T(J.S(m, "d"), 12, P.Dim); d1.TextWrapping = TextWrapping.Wrap; d1.Margin = new Thickness(0, 4, 0, 0); box.Children.Add(d1); }
                    ms.Children.Add(box);
                }
                var mc = U.Card(ms); mc.Tag = "jump:Movement"; lcol.Children.Add(mc);
            }

            var ab = new StackPanel();
            ab.Children.Add(U.Section("Abilities"));
            string sec303 = "";   // 3.0.3: a heading for each form or stance: the same move has other numbers there (Hero Hulk, Monster Hulk)
            foreach (var a in J.A(r, "abil").Where(a0 => rview == "" || J.S(a0, "sec") == "" || J.S(a0, "sec").StartsWith("As " + rview)).GroupBy(a0 => J.S(a0, "sec")).OrderBy(g => g.Key != "").SelectMany(g => g))
            {
                if (J.S(a, "sec") != sec303) { sec303 = J.S(a, "sec"); var sh = U.T(sec303.ToUpperInvariant(), 11, P.Yellow, FontWeights.Bold); sh.Margin = new Thickness(0, 10, 0, 2); sh.Tag = "hero:form"; ab.Children.Add(sh); }
                var row = U.Cols(-46, 1);
                var icon = U.Bmp(J.S(a, "ic"), 80);
                if (icon != null)
                    row.Children.Add(U.At(U.Glyph(icon, 38), 0));
                var line1 = U.Wrap(); foreach (var w1 in new FrameworkElement[] { U.Key(J.S(a, "k")), U.T(J.S(a, "n"), 14.5, P.Text, FontWeights.SemiBold) }) { w1.VerticalAlignment = VerticalAlignment.Center; line1.Children.Add(w1); }   // wraps: a long key, name and cooldown don't fit half a page
                if (J.S(a, "cd") != "") { var cdc = U.Chip("⏱ " + J.S(a, "cd"), P.Orange, P.B("#F0934E", 0.12), null, 11.5); cdc.Margin = new Thickness(10, 0, 0, 0); line1.Children.Add(cdc); }
                var colA = U.Col(line1);
                var nums = J.SL(a, "x"); var tags = J.SL(a, "g");
                if (nums.Count > 0) { var n = U.T(string.Join("  ·  ", nums), 12.5, P.Dim); n.Margin = new Thickness(0, 3, 0, 0); colA.Children.Add(n); }
                if (tags.Count > 0) { var tw = U.Wrap(); foreach (var t in tags) tw.Children.Add(U.Chip(t, P.Dim, P.Panel2, null, 10.5)); colA.Children.Add(tw); }
                if (icon == null) row.Children.Add(U.At(new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), Background = P.Panel2, VerticalAlignment = VerticalAlignment.Top }, 0));
                row.Children.Add(U.At(colA, 1));
                row.Margin = new Thickness(0, 5, 0, 5);
                ab.Children.Add(row);
            }
            var abCard = U.Card(ab); abCard.Tag = "jump:Abilities"; rcol.Children.Add(abCard);

            var ult = J.G(r, "ult");
            if (J.S(ult, "n") != "")
            {
                var us = new StackPanel();
                us.Children.Add(U.Section("Ultimate"));
                us.Children.Add(U.H(J.S(ult, "n").ToUpperInvariant(), 26, P.HotV));
                var fw = U.Wrap(); foreach (var f in J.SL(ult, "f")) fw.Children.Add(U.Chip(f, P.Text, P.B("#E9BE62", 0.12), P.B("#E9BE62", 0.4)));
                us.Children.Add(fw);
                var uc = U.Card(us); uc.BorderBrush = P.G(0, "#F1D08A", "#E0A046"); uc.BorderThickness = new Thickness(1.5);
                // left column is usually shorter (combos), so the ult goes there to avoid a big empty gap
                (lcol.Children.Count > 0 ? lcol : rcol).Children.Add(uc);
            }
            if (lcol.Children.Count > 0 && J.A(r, "abil").Length >= 6) lcol.Children.Add(toolsCard);
            // 1.4.2 order (hero page tidy-up): numbers, how they play, combos + abilities, enemy team, team-ups, then skins,
            // creators and the official stat sheet (folded) at the bottom
            sp.Children.Add(tiles);
            var howCard = HowTheyPlay(h) as FrameworkElement; if (howCard != null) { howCard.Tag = "jump:How they play"; sp.Children.Add(howCard); }
            { var hy206 = Safe("you on this hero", () => HeroYou206(h)); if (hy206 != null) sp.Children.Add(hy206); }   // 2.1 (Bests206.cs)
            { var dc206 = Safe("maps and matchups", () => HeroData206(h)); if (dc206 != null) sp.Children.Add(dc206); }   // 2.0.6 (Data206.cs)
            { var bn = Safe("buffs and nerfs", () => Balance303(h)); if (bn != null) sp.Children.Add(bn); }   // 3.0.3 (Site303.cs)
            var notesBox = YourNotes("heroes-" + NoteSlug(h.Name)); if (notesBox != null) { var nc = U.Card(notesBox); nc.Tag = "jump:Your notes"; sp.Children.Add(nc); }
            sp.Children.Add(R(two));
            if (toolsCard.Parent == null) sp.Children.Add(toolsCard);
            var sensCard = SensCard(h); sensCard.Tag = "sens:card"; sp.Children.Add(sensCard); { var ch206 = Safe("crosshairs", () => CrosshairCard206(h)); if (ch206 != null) sp.Children.Add(ch206); }   // 1.6.1: SENS lives on each hero; 2.1: after how to play, combos and abilities
            var mayLike = YouMayLikeCard(h); if (mayLike != null) sp.Children.Add(mayLike);
            var skinCard = SkinsCard(DateTime.UtcNow, h.Name) as FrameworkElement;
            var learnCard = LearnCard(h);

            // ---- enemy section
            var es = new StackPanel();
            es.Children.Add(U.Section("When they're on the enemy team", P.G(90, "#E0A046", "#C84A62")));
            var eg = U.Cols(1, 1);
            var e1 = new StackPanel(); var e2 = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
            eg.Children.Add(U.At(e1, 0)); eg.Children.Add(U.At(e2, 1));
            if (h.Stopped.Count > 0) e1.Children.Add(LabeledChips("WHAT STOPS THEM", h.Stopped, true));
            if (h.Unreliable.Count > 0) e1.Children.Add(LabeledChips("ONLY SOMETIMES", h.Unreliable, false));
            e1.Children.Add(CcBlock(h, false));
            var uline = U.T("THEIR ULT:  " + Logic.UltCc(h), 12.5, P.Yellow); uline.TextWrapping = TextWrapping.Wrap; uline.Margin = new Thickness(0, 4, 0, 6);
            e1.Children.Add(uline);
            foreach (var n in Logic.Notes(h)) e1.Children.Add(Bullet(n));
            var keys = J.A(r, "keys").Where(k => !NoCd303(J.S(k, "cd"))).ToArray();   // 3.0.3: only what has a cooldown to watch
            if (keys.Length > 0)
            {
                e2.Children.Add(U.T("WATCH THESE COOLDOWNS", 11.5, P.Dim, FontWeights.Bold));
                foreach (var k in keys)
                {
                    var kr = U.Row(U.Key(J.S(k, "k")), U.T(J.S(k, "n"), 13.5, P.Text, FontWeights.SemiBold), U.T("   " + J.S(k, "cd"), 12.5, P.Orange));
                    kr.Margin = new Thickness(0, 4, 0, 4);
                    e2.Children.Add(kr);
                }
            }
            var counters = heroes.Where(c => c.Id != h.Id && (Logic.Answers(c, h).Keys.Any(k => k != "shield" && k != "barrier") || Logic.Kit(c, h) != null))
                .Select(c => { int x; return new { c, s = Logic.Score(c, new List<Hero> { h }, out x) }; }).OrderByDescending(x => Logic.IsTop(x.c, h)).ThenByDescending(x => x.s).Take(10).ToList();
            if (counters.Count > 0)
            {
                var cl = U.T("HEROES WHOSE KIT ANSWERS THEM", 11.5, P.Dim, FontWeights.Bold); cl.Margin = new Thickness(0, 12, 0, 4);
                e2.Children.Add(cl);
                var cw = U.Wrap();
                foreach (var c in counters) cw.Children.Add(HeroPill(c.c));
                e2.Children.Add(cw);
            }
            es.Children.Add(R(eg));
            { var af = Safe("once they've used it", () => After303(h)); if (af != null) es.Children.Add(af); }   // 3.0.3 (Site303.cs)
            var ec = U.Card(es); ec.Background = P.G(90, "#1E1220", "#121320"); ec.Tag = "jump:On the enemy team";
            sp.Children.Add(ec);

            // ---- team-ups + techniques
            var team = J.A(r, "team"); var tech = J.SL(r, "tech");
            if (team.Length > 0 || tech.Count > 0)
            {
                var tg = U.Cols(1, 1);
                var t1 = new StackPanel(); var t2 = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
                if (team.Length > 0)
                {
                    t1.Children.Add(U.Section("Team-ups"));
                    foreach (var t in team)
                    {
                        var ic = U.Bmp(J.S(t, "ic"), 80);
                        var row = U.Row(
                            ic != null ? (UIElement)new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = new ImageBrush(ic) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(0, 0, 10, 0) } : null,
                            U.Col(U.T((J.S(t, "rec") == "True" ? "★ " : "") + J.S(t, "n"), 14, J.S(t, "rec") == "True" ? P.Yellow : P.Text, FontWeights.SemiBold), U.T("with " + J.S(t, "p") + (TuWrText(J.S(t, "n")) != "" ? "  ·  " + TuWrText(J.S(t, "n")) + " (" + J.S(TuStat(J.S(t, "n")), "tier") + " tier)" : ""), 12, P.Dim)));
                        row.Margin = new Thickness(0, 4, 0, 4);
                        t1.Children.Add(row); { var tx303 = TeamText303(t); if (tx303 != null) t1.Children.Add(tx303); }   // 3.0.3 (Site303.cs)
                    }
                    if (TuSource() != "" && team.Any(t => TuWrText(J.S(t, "n")) != "")) t1.Children.Add(SrcLine(TuSource().TrimEnd('.')));
                    { var p303 = Safe("team-up partner", () => Partners303(h)); if (p303 != null) t1.Children.Add(p303); }   // 3.0.3 (More303.cs)
                }
                var techs = J.A(r, "techs");
                if (techs.Length > 0)
                {
                    // how to do it + what it gets you; payoffs nobody has confirmed are said so, not stated as fact
                    t2.Children.Add(U.Section("Techniques to practice"));
                    var more = new StackPanel { Visibility = Visibility.Collapsed };
                    int ti = 0;
                    foreach (var t in techs)
                    {
                        var box = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
                        var head = U.Row(U.T("▸ " + J.S(t, "t"), 13.5, P.Text, FontWeights.SemiBold));
                        if (J.S(t, "bug") == "True") { var bg = U.T("   bug: may get patched", 11.5, P.Orange); bg.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(bg); }
                        box.Children.Add(head);
                        if (J.S(t, "how") != "") { var h1 = U.T(J.S(t, "how"), 12.5, P.Dim); h1.TextWrapping = TextWrapping.Wrap; h1.Margin = new Thickness(14, 1, 0, 0); box.Children.Add(h1); }
                        if (J.S(t, "why") != "") { var w1 = U.T("Why: " + J.S(t, "why"), 12.5, P.Green); w1.TextWrapping = TextWrapping.Wrap; w1.Margin = new Thickness(14, 1, 0, 0); box.Children.Add(w1); }
                        if (J.S(t, "src").EndsWith(" guide")) { var s1 = U.T("From the " + J.S(t, "src"), 11.5, P.Dim2); s1.Margin = new Thickness(14, 1, 0, 0); box.Children.Add(s1); }
                        if (J.S(t, "why") == "" && J.S(t, "u") == "True") { var w2 = U.T("Payoff not confirmed yet", 11.5, P.Dim2); w2.Margin = new Thickness(14, 1, 0, 0); box.Children.Add(w2); }
                        (ti++ < 5 ? t2 : more).Children.Add(box);
                    }
                    if (more.Children.Count > 0)
                    {
                        int n = more.Children.Count;
                        var tog = U.T("▸ " + n + " more", 12.5, P.Orange, FontWeights.Bold); tog.Cursor = Cursors.Hand; tog.Margin = new Thickness(0, 2, 0, 0);
                        U.Click(tog, () => { bool open = more.Visibility != Visibility.Visible; more.Visibility = open ? Visibility.Visible : Visibility.Collapsed; tog.Text = open ? "▾ show fewer" : "▸ " + n + " more"; });
                        t2.Children.Add(more); t2.Children.Add(tog);
                    }
                }
                else if (tech.Count > 0)
                {
                    t2.Children.Add(U.Section("Techniques to practice"));
                    foreach (var t in tech) t2.Children.Add(Bullet(t));
                }
                tg.Children.Add(U.At(t1, 0)); tg.Children.Add(U.At(t2, 1));
                var tc = U.Card(R(tg)); tc.Tag = "jump:Team-ups"; sp.Children.Add(tc);
            }
            if (skinCard != null) { skinCard.Tag = "jump:Skins"; sp.Children.Add(skinCard); }
            if (learnCard != null) sp.Children.Add(learnCard);

            // ---- official stat sheet
            var skills = J.A(off, "skills");
            if (skills.Length > 0)
            {
                var ss = new StackPanel();
                ss.Children.Add(U.Section("Official stat sheet  ·  marvelrivals.com"));
                var wp = U.Wrap(); wp.Visibility = Visibility.Collapsed;   // 1.4.2: long, so folded until asked for
                var stog = U.T("▸ show every number (" + skills.Length + " abilities)", 12.5, P.Orange, FontWeights.Bold); stog.Margin = new Thickness(0, 0, 0, 4);
                U.Click(stog, () => { bool open = wp.Visibility != Visibility.Visible; wp.Visibility = open ? Visibility.Visible : Visibility.Collapsed; stog.Text = open ? "▾ hide the numbers" : "▸ show every number (" + skills.Length + " abilities)"; });
                ss.Children.Add(stog);
                foreach (var s in skills)
                {
                    var mc = new StackPanel { Width = 330 };
                    var ic = U.Bmp(J.S(s, "ic"), 64);
                    mc.Children.Add(U.Row(ic != null ? (UIElement)U.Glyph(ic, 28) : null,
                        U.Key(J.S(s, "k")), U.T(J.S(s, "n"), 14, P.Text, FontWeights.SemiBold), J.S(s, "team") == "True" ? U.T("  team-up", 11.5, P.Dim) : J.S(s, "f") != "" ? U.T("  " + J.S(s, "f"), 11.5, P.Dim) : null));
                    foreach (var row in J.A(s, "st"))
                    {
                        var pr = J.Arr(row);
                        if (pr.Length < 2) continue;
                        var rg = U.Cols(-120, 1); rg.Margin = new Thickness(0, 3, 0, 0);
                        rg.Children.Add(U.At(U.T(pr[0].ToString(), 12, P.Dim), 0));
                        rg.Children.Add(U.At(U.T(pr[1].ToString(), 12.5, P.Text), 1));
                        mc.Children.Add(rg);
                    }
                    wp.Children.Add(new Border { Child = mc, Background = P.B("#181B20", 0.7), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) });
                }
                ss.Children.Add(wp);
                var ssc = U.Card(ss); ssc.Tag = "jump:Stat sheet"; sp.Children.Add(ssc);
            }
            if (h.Mu.Count > 0)
            {
                var mu = U.T("Matchup write-ups online for: " + string.Join(", ", h.Mu.Select(i => Get(i) == null ? i : Get(i).Name)), 12, P.Dim);
                mu.Margin = new Thickness(12, 4, 12, 16);
                sp.Children.Add(mu);
            }
            // 1.4.2: a row of "jump to" links under the banner, one per tagged card (anywhere on the page)
            var targets = new List<FrameworkElement>();
            Action<DependencyObject> scan = null;
            scan = d => { var fe = d as FrameworkElement; if (fe != null && fe.Tag is string && ((string)fe.Tag).StartsWith("jump:")) targets.Add(fe); foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) scan(c); };
            scan(sp);
            var order = new[] { "How they play", "Maps & matchups", "Buffs and nerfs", "Your notes", "Combos", "Movement", "Abilities", "On the enemy team", "Team-ups", "Skins", "Stat sheet" };
            targets = targets.OrderBy(t => Array.IndexOf(order, ((string)t.Tag).Substring(5))).ToList();
            if (targets.Count >= 3)
            {
                var jr = U.Wrap(); jr.Margin = new Thickness(10, 0, 10, 4);
                jr.Children.Add(new TextBlock { Text = "Jump to", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = P.Dim2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                foreach (var t in targets)
                {
                    var tt0 = t; var chip = U.Chip(((string)t.Tag).Substring(5), P.Text, P.Panel2, P.Line, 12);
                    chip.Margin = new Thickness(0, 2, 6, 2); System.Windows.Automation.AutomationProperties.SetName(chip, "Jump to " + ((string)t.Tag).Substring(5));
                    U.Click(chip, () => { if (detailScroll == null) { tt0.BringIntoView(); return; } var pt = tt0.TransformToAncestor(detailScroll).Transform(new Point(0, 0)); detailScroll.ScrollToVerticalOffset(detailScroll.VerticalOffset + pt.Y - 8); });
                    jr.Children.Add(chip);
                }
                sp.Children.Insert(Math.Min(1, sp.Children.Count), jr);
            }
            // 1.5.0: opened by a double-click in COUNTER PICK / WHO COUNTERS ME: scroll to that card once the page is laid out
            if (pendingJump != null)
            {
                var tgt = targets.FirstOrDefault(t => (string)t.Tag == "jump:" + pendingJump); pendingJump = null;
                if (tgt != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
                {
                    try { if (detailScroll == null || !tgt.IsVisible) { tgt.BringIntoView(); return; } var pt = tgt.TransformToAncestor(detailScroll).Transform(new Point(0, 0)); detailScroll.ScrollToVerticalOffset(detailScroll.VerticalOffset + pt.Y - 8); jumpedTo = (string)tgt.Tag; } catch { }
                }));
            }
            return sp;
        }
        string pendingJump; internal string jumpedTo;   // self-test reads jumpedTo

        static string Pct(double v) { return double.IsNaN(v) ? "—" : v.ToString("0.0", CultureInfo.InvariantCulture) + "%"; }

        static string HoursText(double sec) { return (int)(sec / 3600) + "h " + (int)(sec % 3600 / 60) + "m"; }

        // STATS, ALL SEASONS: ranked + quick play time on one hero. Ranked comes from the seasons whose hero time Timestream kept
        // (the old profile page showed only the current season's), quick play only from saved games, so both say what they cover.
        // The game's own career screen is the only place with true lifetime totals: no public source has them.
        Border TotalTimeTile(Dictionary<string, object> pt, string heroId)
        {
            var hh = J.G(pt, "heroes") as Dictionary<string, object>; var e = hh != null && hh.ContainsKey(heroId) ? hh[heroId] as Dictionary<string, object> : null;
            double r = e != null && !double.IsNaN(J.N(e, "r")) ? J.N(e, "r") : 0, q = e != null && !double.IsNaN(J.N(e, "q")) ? J.N(e, "q") : 0;
            var seas = (J.G(pt, "rankedSeasons") as object[] ?? new object[0]).Select(x => x.ToString().Replace("Season ", "S")).ToList();
            var miss = (J.G(pt, "rankedMissing") as object[] ?? new object[0]).Select(x => x.ToString()).ToList();
            string since = J.S(pt, "qpSince"); DateTime sd; string sinceTxt = DateTime.TryParse(since, CultureInfo.InvariantCulture, DateTimeStyles.None, out sd) ? sd.ToString("MMM d", CultureInfo.InvariantCulture) : since;
            var t = Tile("TOTAL TIME", r + q > 0 ? HoursText(r + q) : "—", r + q > 0 ? P.Text : P.Dim,
                "ranked " + HoursText(r) + (seas.Count > 0 ? " (" + string.Join(", ", seas.AsEnumerable().Reverse()) + ")" : "") + " · quick play " + HoursText(q) + (sinceTxt != "" ? " since " + sinceTxt : ""),
                Math.Min(1, (r + q) / 3600 / 50), P.G(0, "#F1D08A", "#F0934E"));
            t.Tag = "stats:totaltime"; U.Click(t, () => Show("prof"));
            t.ToolTip = "Ranked: hero time from " + (seas.Count > 0 ? string.Join(", ", seas.AsEnumerable().Reverse()) : "no season yet") + " (the seasons Timestream kept)."
                + (miss.Count > 0 ? "\nNo hero time for " + string.Join(", ", miss) + ": a season counts here from the time Timestream was running in it." : "")
                + "\nQuick play: the games Timestream saved" + (sinceTxt != "" ? ", since " + sinceTxt : "") + "."
                + "\nTrue all-time totals (every mode, every season) are only on the game's own career screen.";
            return t;
        }

        Border Tile(string label, string value, Brush valueB, string sub, double frac, Brush barB, bool hot = false)
        {
            var s = new StackPanel();
            s.Children.Add(U.T(label, 10.5, P.Dim2, FontWeights.SemiBold));
            var v = U.T(value, 21, valueB, FontWeights.SemiBold, true); v.Margin = new Thickness(0, 1, 0, 1);
            s.Children.Add(v);
            if (!double.IsNaN(frac) && barB != null) s.Children.Add(U.Bar(frac, barB));
            if (!string.IsNullOrEmpty(sub)) s.Children.Add(U.T(sub, 11.5, P.Dim));
            var c = U.Card(s); c.Padding = new Thickness(16, 9, 14, 10); c.Margin = new Thickness(0, 0, 6, 6);
            c.Background = P.B("#FFFFFF", 0.03); c.BorderBrush = Brushes.Transparent;   // 2.1: flat tiles
            // 1.6.0 (user): a tile only lights up under the mouse once it opens something (Link / LinkTile add the outline with the click)
            return c;
        }

        // ---- creator combos (creator-combos.json next to the exe, hand-checked, 1.4.2) ----
        static Dictionary<string, object> creatorCombos;
        // a combo's moves without keys, counts or notes, to spot the same combo written two ways ("RMB Web-Cluster" = "Web-Cluster")
        static string ComboMoves(string chain)
        {
            return string.Join(">", (chain ?? "").Split('→').Select(x => { var t = x.Trim(); var m = StepKey.Match(t); if (m.Success) t = m.Groups[3].Value; return Regex.Replace(Regex.Replace(t, @"\(.*?\)|\bx\d+\b", ""), "[^A-Za-z0-9]", "").ToLowerInvariant(); }).Where(x => x != ""));
        }
        // 1.5.0: movement tricks per hero (movement-tech.json next to the exe; shipped like creator-combos.json)
        Dictionary<string, object> movementTech;
        object[] MovementFor(string hero)
        {
            if (movementTech == null)
            {
                movementTech = new Dictionary<string, object>();
                try { var f = System.IO.Path.Combine(U.Root, "movement-tech.json"); if (File.Exists(f)) movementTech = (js.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>) ?? movementTech; } catch (Exception ex_) { HookError("movement-tech.json read", ex_); }
            }
            object v; return movementTech.TryGetValue(hero ?? "", out v) ? J.Arr(v) : new object[0];
        }
        // 2.0.1 (user tab notes): hand-written extras read straight from kit-counters.json (shipped next to the exe):
        // play_notes (extra HOW TO PLAY / WHAT NOT TO DO), tank_types (main vs off-tank) and role_play (Deadpool's per-role pages).
        Dictionary<string, object> kitExtras;
        object KitExtra(params string[] path)
        {
            if (kitExtras == null)
            {
                kitExtras = new Dictionary<string, object>();
                try { var f = System.IO.Path.Combine(U.Root, "kit-counters.json"); if (File.Exists(f)) kitExtras = (js.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>) ?? kitExtras; } catch (Exception ex_) { HookError("kit-counters.json read", ex_); }
            }
            object cur = kitExtras;
            foreach (var p in path) { var d = cur as Dictionary<string, object>; object v; if (d == null || !d.TryGetValue(p, out v)) return null; cur = v; }
            return cur;
        }
        string KitExtraS(params string[] path) { var v = KitExtra(path); return v is string ? (string)v : ""; }
        // Deadpool's page shows one role at a time (user: "switch between his roles on his page exclusively")
        string dpRole = "Duelist";
        string HeroRoleView(Hero h) { return h != null && h.Multi && h.Roles.Contains(dpRole) ? dpRole : ""; }
        object[] CreatorCombosFor(string hero)
        {
            if (creatorCombos == null)
            {
                creatorCombos = new Dictionary<string, object>();
                try { var f = System.IO.Path.Combine(U.Root, "creator-combos.json"); if (File.Exists(f)) creatorCombos = (js.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>) ?? creatorCombos; } catch (Exception ex_) { HookError("creator-combos.json read", ex_); }
            }
            object v; return creatorCombos.TryGetValue(hero ?? "", out v) ? J.Arr(v) : new object[0];
        }
        // a step starts with its key
        static readonly Regex StepKey = new Regex(@"^(tap |hold )?(LMB|RMB|SHIFT|Space|Passive|Swap|1 / 2|[EFQVC])\b\s*(.*)$");
        UIElement ComboBlock(Hero h, object c, bool creator)
        {
            // kind: kill, ult (only during the ult), burst or tech. Only a kill, or an ult combo that kills, shows a total.
            string kind = creator ? "" : J.S(c, "kind"); var dmg = creator ? new int[0] : ComboDmg(c); int total = dmg.Sum();
            bool counts = kind == "kill" || (kind == "ult" && total >= 240);
            var box = new StackPanel(); var head = new DockPanel();
            Func<string, string, double, FrameworkElement> right = (big, small, size) =>
            {
                var tb = new TextBlock { FontFamily = P.Head, FontSize = 11.5, Foreground = P.Dim2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, size > 20 ? -4 : 1, 0, 0) };
                tb.Inlines.Add(new System.Windows.Documents.Run(big) { FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = size > 20 ? P.Yellow : P.Dim });
                tb.Inlines.Add(new System.Windows.Documents.Run("  " + small)); return tb;
            };
            FrameworkElement tail = null;
            if (creator && J.S(c, "dmg") != "") { tail = right(J.S(c, "dmg"), "by their count", 12.5); tail.ToolTip = "The creator's own damage figure, not measured by Timestream."; }
            else if (counts && total > 0)
            {
                int hp = new[] { 250, 275, 300, 350 }.Where(x => x <= total).DefaultIfEmpty(0).Max();
                tail = right(total.ToString(), "damage" + (J.S(c, "per") != "" ? " " + J.S(c, "per") : "") + (hp > 0 ? ", kills " + hp + " HP" : ""), 23);
                tail.ToolTip = "The official ability numbers added up, if every hit lands. Not measured in a match.";
            }
            if (tail != null) { DockPanel.SetDock(tail, Dock.Right); head.Children.Add(tail); }
            var by = new TextBlock { FontFamily = P.Body, FontSize = 11.5, Foreground = P.Dim2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            string word = kind == "tech" ? "Tech" : kind == "ult" ? "In the ult" : kind == "burst" ? "Burst" : "";
            if (word != "") by.Inlines.Add(new System.Windows.Documents.Run(word + "   ") { FontWeight = FontWeights.SemiBold, Foreground = P.Dim });
            by.Inlines.Add(new System.Windows.Documents.Run(creator ? "by " + J.S(c, "by") : "From the " + J.S(c, "src")));
            head.Children.Add(U.Col(U.T(J.S(c, "t"), 14.5, P.Text, FontWeights.SemiBold), by)); box.Children.Add(head);
            box.Children.Add(ComboRail(J.S(c, "c"), h.Raw, kind == "tech" ? null : dmg));
            if (J.S(c, "d") != "") { var note = U.T(J.S(c, "d"), 12, P.Dim); note.LineHeight = 17.5; note.MaxWidth = 560; note.HorizontalAlignment = HorizontalAlignment.Left; note.Margin = new Thickness(0, -3, 0, 0); box.Children.Add(note); }
            return new Border { Child = box, BorderBrush = P.B("#1A1D21"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 14, 0, 13), Tag = "combo:block" };
        }
        static int[] ComboDmg(object c) { return J.A(c, "dmg").Select(x => (int)Math.Round(Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture))).ToArray(); }

        // one combo step taken apart: "tap SHIFT Web-Swing x2 (left)" = Shift, Web-Swing, "tap, x2, left"
        static string[] ComboStep(string step)
        {
            var m = StepKey.Match(step.Trim()); if (!m.Success) return new[] { "", step.Trim(), "" };
            string key = m.Groups[2].Value, name = m.Groups[3].Value.Trim(); var extra = new List<string>();
            if (m.Groups[1].Value != "") extra.Add(m.Groups[1].Value.Trim());
            var p = Regex.Match(name, @"^(.*?)\s*\((.*)\)$"); string inside = ""; if (p.Success) { name = p.Groups[1].Value; inside = p.Groups[2].Value; }
            var n = Regex.Match(name, @"^(.*?)\s+(x\d+)$"); if (n.Success) { name = n.Groups[1].Value; extra.Add(n.Groups[2].Value); }
            if (inside != "") extra.Add(inside);
            return new[] { key == "SHIFT" ? "Shift" : key, name, string.Join(", ", extra) };
        }
        // the picture of the move: by name, else the ability on the same key (a follow-up such as Devil's Chain has none of its own)
        static BitmapImage ComboIcon(object hero, string key, string name)
        {
            var skills = J.A(J.G(hero, "off"), "skills").Where(s => J.S(s, "ic") != "").ToList();
            Func<object, string> own = s => Regex.Replace(J.S(s, "n"), @" - (Vanguard|Duelist|Strategist|Upgraded)( Upgraded)?$", "");   // Deadpool's are listed per role: "Kick@$$ Katana - Duelist"
            var hit = name == "" ? null : skills.Where(s => own(s) != "" && name.StartsWith(own(s), StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => own(s).Length).FirstOrDefault();
            if (hit == null && new[] { "LMB", "RMB", "Shift", "E", "F", "Q" }.Contains(key)) hit = skills.FirstOrDefault(s => J.S(s, "k") == key);
            return hit == null ? null : U.Bmp(J.S(hit, "ic"), 72);
        }
        // "RMB Web-Cluster → tap SHIFT Web-Swing → ..." as a row of ability icons with the key on each, the last one edged in gold
        UIElement ComboRail(string chain, object hero, int[] dmg = null)
        {
            var rail = U.Wrap(); rail.Margin = new Thickness(0, 13, 0, 0); rail.ClipToBounds = true;   // the clip hides the line in front of a step that starts a new row
            var parts = chain.Split('→').Select(x => x.Trim()).Where(x => x != "").ToArray();
            for (int i = 0; i < parts.Length; i++)
            {
                var st = ComboStep(parts[i]); var cell = new Grid { Width = 92, Margin = new Thickness(0, 0, 0, 12) };
                if (i > 0) cell.Children.Add(new Border { Width = 32, Height = 1, Background = P.G(0, "#33373E", "#5A4D2F"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-38, 23, 0, 0) });
                var tile = new Grid { Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Left };
                tile.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = P.G(90, "#1A1D22", "#131519"), BorderBrush = P.B(i == parts.Length - 1 ? "#C99E45" : "#2A2E34"), BorderThickness = new Thickness(1) });
                var ic = ComboIcon(hero, st[0], st[1]);
                if (ic != null) tile.Children.Add(new Rectangle { Width = 34, Height = 34, Margin = new Thickness(0, 0, 0, 5), Fill = P.B("#DBDBDB"), OpacityMask = new ImageBrush(ic) { Stretch = Stretch.Uniform } });
                else tile.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 0, 6), Fill = P.B("#33373E") });
                if (st[0] != "") tile.Children.Add(new Border { Child = new TextBlock { Text = st[0], FontFamily = P.Mono, FontWeight = FontWeights.Bold, FontSize = 11, Foreground = P.Text, TextAlignment = TextAlignment.Center }, MinWidth = 24, Padding = new Thickness(5, 0, 5, 1), Background = P.G(90, "#25282E", "#1A1D22"), BorderBrush = P.B("#33373E"), BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-14, 0, -14, -9) });
                var words = new StackPanel { Margin = new Thickness(0, 14, 8, 0) };
                if (st[1] != "") words.Children.Add(U.T(st[1], 11.5, P.B("#D5D8DE")));
                if (st[2] != "") words.Children.Add(U.T(st[2], 11, P.Dim2));
                if (dmg != null && i < dmg.Length && dmg[i] > 0) { var v = U.T(dmg[i].ToString(), 11.5, P.B("#C9A65A")); v.Margin = new Thickness(0, 2, 0, 0); words.Children.Add(v); }
                cell.Children.Add(U.Col(tile, words)); rail.Children.Add(cell);
            }
            return rail;
        }

        static Brush CcBrush(string c)
        {
            switch (c)
            {
                case "stun": case "sleep": case "freeze": return P.G(0, "#F1D08A", "#E9A34E");
                case "hook": case "pull": case "grab": case "root": return P.G(0, "#F0934E", "#E0A046");
                case "launch": case "knockback": return P.G(0, "#C86BFF", "#7A5CFF");
                case "slow": return P.G(0, "#6AA8F7", "#2F6BD8");
                case "anti-heal": return P.G(0, "#E0A046", "#C84A62");
                default: return P.G(0, "#4CCB92", "#38A877");
            }
        }

        FrameworkElement LabeledChips(string label, List<string> items, bool good)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 2, 0, 6);
            var l = U.T(label + "  ", 11.5, P.Dim, FontWeights.Bold); l.Width = 150;
            w.Children.Add(l);
            foreach (var c in items)
            {
                var ch = U.Chip(Logic.W(c), good ? P.Green : P.Red, good ? P.B("#4CCB92", 0.12) : P.B("#F2636F", 0.12), good ? P.B("#4CCB92", 0.45) : P.B("#F2636F", 0.45));
                string tip; if (Logic.TipOf.TryGetValue(c, out tip)) ((FrameworkElement)ch).ToolTip = tip;
                w.Children.Add(ch);
            }
            return w;
        }

        static FrameworkElement Bullet(string text)
        {
            var g = U.Cols(-18, 1); g.Margin = new Thickness(0, 3, 0, 3);
            g.Children.Add(U.At(new Border { Width = 7, Height = 7, Background = P.Hot, RenderTransform = new RotateTransform(45), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 0, 0) }, 0));
            g.Children.Add(U.At(U.T(text, 13.5, P.Text), 1));
            return g;
        }

        Border HeroPill(Hero h, string extra = null)
        {
            var row = U.Row(U.Avatar(h, 26), U.T("  " + h.Name + (extra ?? ""), 13, P.Text, FontWeights.SemiBold));
            var b = new Border { Child = row, Background = P.Panel2, BorderBrush = P.RoleB(h.Role), BorderThickness = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(12), Padding = new Thickness(3, 3, 12, 3), Margin = new Thickness(0, 3, 6, 3) };
            string id = h.Id;
            U.Click(b, () => SelectHero(id));
            b.ToolTip = h.RoleLabel + (h.Tier != "" ? " · tier " + h.Tier : "") + (double.IsNaN(h.Wr) ? "" : " · " + Pct(h.Wr) + " WR");
            return b;
        }

        // ------------------------------------------------------------ hero helpers
        string SensNote(Hero h)
        {
            double d = MyDpi();
            return double.IsNaN(h.Sens) ? "" : double.IsNaN(d) ? "add your DPI below" : Cm360(d * h.Sens).ToString("0.0", CultureInfo.InvariantCulture) + " cm/360";
        }

        // ---- 1.6.1 SENS on each hero (user): your sens + DPI, typed in (never read from the game's files), and the pros' numbers
        // from pro-sens.json next to the exe (a hand-curated list, user-supplied 2026-12-16; append pros there). Compared in eDPI
        // (DPI x sens) and cm per 360 = 52,251 / eDPI: Marvel Rivals turns 0.0175 degrees per count at sens 1 (2.54 x 360 / 0.0175 = 52,251.4; pro-sens.json may override it with cm360_per_edpi).
        static Dictionary<string, object> proSens;
        Dictionary<string, object> ProSens()
        {
            if (proSens == null)
            {
                try { var f = System.IO.Path.Combine(U.Root, "pro-sens.json"); if (File.Exists(f)) proSens = js.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>; }
                catch (Exception ex_) { HookError("pro-sens.json read", ex_); }
                if (proSens == null) proSens = new Dictionary<string, object>();
            }
            return proSens;
        }
        double Cm360(double edpi) { double k = J.N(ProSens(), "cm360_per_edpi"); if (double.IsNaN(k) || k < 40000 || k > 60000) k = 52251; return edpi > 0 ? k / edpi : double.NaN; }
        double MyDpi()
        {
            double d = J.N(cfg, "dpi"); if (!double.IsNaN(d) && d > 0) return d;
            var m = Regex.Match(J.S(cfg, "sens_note"), @"(\d{3,5})\s*(CPI|DPI)", RegexOptions.IgnoreCase);
            return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : double.NaN;
        }
        static string SensStyle(Hero h)
        {
            string sub = (h.Sub ?? "").ToLowerInvariant();
            if (sub.Contains("hitscan") || sub.Contains("sniper")) return "hitscan";
            if (sub.Contains("anti-dive")) return "flex";
            if (sub.Contains("dive") || sub.Contains("brawl") || sub.Contains("flyer")) return "dive";
            return "flex";
        }
        static string N0(double v) { return Math.Round(v).ToString("N0", CultureInfo.InvariantCulture); }
        static string F1c(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        void SaveMySens(Hero h, double sens, double dpi)
        {
            string id4 = h.Id.Substring(0, Math.Min(4, h.Id.Length));
            var map = new Dictionary<string, object>();
            var old = J.G(cfg, "sens") as IDictionary<string, object>;
            if (old != null) foreach (var kv in old) { var ids = J.SL(old, kv.Key).Where(x => x != id4).ToList(); if (ids.Count > 0) map[kv.Key] = ids.Cast<object>().ToArray(); }
            if (!double.IsNaN(sens))
            {
                string k = sens.ToString("0.00", CultureInfo.InvariantCulture); var ids = J.SL(map, k).ToList(); ids.Add(id4);
                map[k] = ids.Distinct().Cast<object>().ToArray();
            }
            cfg["sens"] = map; if (!double.IsNaN(dpi)) cfg["dpi"] = dpi;
            h.Sens = sens;
            if (!SelfTest) WriteCfg();
        }
        internal Tuple<TextBox, TextBox, Border> sensEdit;   // self-test
        Border SensCard(Hero h)
        {
            var s = new StackPanel(); s.Children.Add(U.Section("Sens"));
            double dpi = MyDpi(), edpi = !double.IsNaN(h.Sens) && !double.IsNaN(dpi) ? h.Sens * dpi : double.NaN;
            string style = SensStyle(h);
            string styleName = style == "hitscan" ? "hitscan / precision" : style == "dive" ? "dive / mobility" : "flex";
            if (!double.IsNaN(edpi))
            {
                var you = U.Row(U.H(h.Sens.ToString("0.00", CultureInfo.InvariantCulture), 34, P.HotV),
                    U.T("   × " + dpi + " DPI = " + N0(edpi) + " eDPI  ·  " + F1c(Cm360(edpi)) + " cm per 360°", 14, P.Text, FontWeights.SemiBold));
                you.Tag = "sens:you"; s.Children.Add(you);
            }
            else s.Children.Add(U.T(double.IsNaN(h.Sens) ? "Type your " + h.Name + " sens and your mouse DPI below to compare with the pros."
                : "Add your mouse DPI below to compare " + h.Sens.ToString("0.00", CultureInfo.InvariantCulture) + " with the pros.", 13.5, P.Dim));
            var pros = J.A(ProSens(), "pros").Where(x => J.N(x, "edpi") > 0).ToList();
            var mine = pros.Where(x => J.S(x, "playstyle") == style).OrderBy(x => J.N(x, "edpi")).ToList();
            if (mine.Count > 0)
            {
                double lo = J.N(mine.First(), "edpi"), hi = J.N(mine.Last(), "edpi");
                string range = mine.Count == 1 ? N0(lo) + " eDPI, " + F1c(Cm360(lo)) + " cm per 360°" : N0(lo) + "–" + N0(hi) + " eDPI (" + F1c(Cm360(hi)) + "–" + F1c(Cm360(lo)) + " cm per 360°)";
                var pl = U.T("Pros who play " + styleName + " (" + h.Name + " is " + (h.Sub != "" ? h.Sub.ToLowerInvariant() : h.Role.ToLowerInvariant()) + "): " + range
                    + " · " + string.Join(", ", mine.Select(x => J.S(x, "name") + " " + N0(J.N(x, "edpi")))), 12.5, P.Text);
                pl.TextWrapping = TextWrapping.Wrap; pl.Margin = new Thickness(0, 8, 0, 0); pl.Tag = "sens:pros"; s.Children.Add(pl);
                if (!double.IsNaN(edpi))
                {
                    bool low = edpi < lo * 0.95, high = edpi > hi * 1.05;
                    string where = low ? "lower (slower) than these pros: more arm, steadier aim" : high ? "higher (faster) than these pros: quicker turns, harder to hold small targets" : "inside these pros' range";
                    var wt = U.T("You: " + where + ".", 12.5, low || high ? P.Yellow : P.Green, FontWeights.SemiBold); wt.Tag = "sens:verdict:" + (low ? "low" : high ? "high" : "in"); s.Children.Add(wt);
                }
            }
            var med = J.G(ProSens(), "median");
            if (med != null)
            {
                var iq = J.A(med, "iqr_edpi");
                s.Children.Add(U.T("All pros: median " + N0(J.N(med, "edpi")) + " eDPI (" + F1c(Cm360(J.N(med, "edpi"))) + " cm)"
                    + (iq.Length == 2 ? ", middle half " + N0(Convert.ToDouble(iq[0], CultureInfo.InvariantCulture)) + "–" + N0(Convert.ToDouble(iq[1], CultureInfo.InvariantCulture)) + " eDPI" : "") + ".", 12, P.Dim));
            }
            Func<string, TextBox> tb = t => new TextBox { Width = 70, Text = t, Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(6, 3, 6, 3), FontSize = 13 };
            var sb = tb(double.IsNaN(h.Sens) ? "" : h.Sens.ToString("0.00", CultureInfo.InvariantCulture));
            var db = tb(double.IsNaN(dpi) ? "" : dpi.ToString(CultureInfo.InvariantCulture));
            var msg = U.T("", 12, P.Yellow); msg.VerticalAlignment = VerticalAlignment.Center;
            var save = U.Button("Save", () =>
            {
                double sv, dv;
                bool okS = double.TryParse(sb.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sv) && sv > 0.01 && sv < 100;
                bool okD = double.TryParse(db.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dv) && dv >= 100 && dv <= 32000;
                if (sb.Text.Trim() != "" && !okS) { msg.Text = "  Sens: a number like 0.87"; return; }
                if (db.Text.Trim() != "" && !okD) { msg.Text = "  DPI: a number like 800 or 1600"; return; }
                SaveMySens(h, okS ? sv : double.NaN, okD ? dv : double.NaN);
                Show("heroes");
            });
            var l1 = U.T("YOUR SENS  ", 11.5, P.Dim, FontWeights.Bold); l1.VerticalAlignment = VerticalAlignment.Center;
            var l2 = U.T("   DPI  ", 11.5, P.Dim, FontWeights.Bold); l2.VerticalAlignment = VerticalAlignment.Center;
            save.Margin = new Thickness(10, 0, 0, 0);
            var row = U.Row(l1, sb, l2, db, save, msg); row.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(row);
            sensEdit = Tuple.Create(sb, db, save);
            bool done = sensDone.Contains(h.Id);
            var tick = U.T(done ? "✔ set in-game" : "○ not set in-game yet (click once you have)", 12, done ? P.Green : P.Dim); tick.Margin = new Thickness(0, 6, 0, 0);
            string hid = h.Id; Link(tick, "Tick it once this sens is set in Marvel Rivals for " + h.Name + " (saved on this PC)", () => { if (!sensDone.Remove(hid)) sensDone.Add(hid); SaveState(); Show("heroes"); });
            s.Children.Add(tick);
            string psrc = J.S(J.G(ProSens(), "median"), "source");
s.Children.Add(InfoLine("Your sens and DPI: typed in by you (Timestream never reads the game's files). Pro numbers: pro-sens.json" + (psrc != "" ? " (" + psrc + ")" : "") + ", not checked by us. cm per 360° = 52,251 ÷ eDPI (Marvel Rivals turns 0.0175° per mouse count at sens 1), assuming raw input on and mouse smoothing and acceleration off.", "ⓘ where this comes from", new Thickness(0, 6, 0, 0)));
            return U.Card(s);
        }

        // "Can you CC it?" from the hand-checked table
        static readonly Dictionary<string, string[]> CcKind = new Dictionary<string, string[]> {
            {"U", new[] {"UNSTOPPABLE", "#FF9F1A", "stuns, hooks and knock-ups fail · you can still shoot them"}},
            {"I", new[] {"UNTOUCHABLE", "#F2636F", "no damage and no CC · don't waste anything on it"}},
            {"D", new[] {"DAMAGE-IMMUNE", "#B37BFF", "shots do nothing during it"}},
            {"P", new[] {"PARTLY", "#F1D08A", ""}},
            {"O", new[] {"CC WORKS", "#4CCB92", "you can stun, hook or knock them here"}},
            {"?", new[] {"SOURCES DISAGREE", "#9AA0B4", "two sources say different things; test it in game"}} };
        FrameworkElement CcBlock(Hero h, bool compact)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
            var cc = J.G(h.Raw, "cc");
            var t = U.T("CAN YOU CC THEM?", 11.5, P.Dim, FontWeights.Bold);
            t.ToolTip = "CC = crowd control: stuns, hooks, freezes, sleeps, knock-ups, pulls. It stops what an enemy is doing.";
            sp.Children.Add(t);
            var none = J.G(cc, "none") is bool && (bool)J.G(cc, "none");
            if (none) { var y = U.T("Yes, almost always. Nothing in their kit blocks CC.", 13.5, P.Green, FontWeights.SemiBold); y.Margin = new Thickness(0, 3, 0, 3); sp.Children.Add(y); }
            foreach (var r in Logic.CcRows(h))
            {
                if (none && r[1] == "O" && compact) continue;
                string[] k; if (!CcKind.TryGetValue(r[1], out k)) continue;
                var badge = U.Chip(k[0], P.B(k[1]), P.B(k[1], 0.14), null, 10.5);
                var name = U.T("  " + r[0], 13.5, P.Text, FontWeights.SemiBold);
                var row = U.Row(badge, name, r[2] != "" ? U.T("   " + r[2], 12, P.Orange) : null);
                row.Margin = new Thickness(0, 5, 0, 0);
                ((FrameworkElement)badge).ToolTip = k[2];
                sp.Children.Add(row);
                var note = r[3] != "" ? r[3] : (compact ? "" : k[2]);
                if (note != "") { var nt = U.T(note, 12, P.Dim); nt.Margin = new Thickness(0, 1, 0, 0); nt.TextWrapping = TextWrapping.Wrap; sp.Children.Add(nt); }
            }
            if (J.S(cc, "n") != "") sp.Children.Add(Bullet(J.S(cc, "n")));
            if (J.G(cc, "stale") is bool && (bool)J.G(cc, "stale"))
            {
                var w = U.T("⚠ This hero changed since this was checked. Look at these abilities before you trust it:", 12, P.Yellow, FontWeights.SemiBold); w.Margin = new Thickness(0, 6, 0, 2); w.TextWrapping = TextWrapping.Wrap;
                sp.Children.Add(w);
                foreach (var line in J.SL(cc, "src")) { var l = U.T("•  " + line, 12, P.Dim); l.TextWrapping = TextWrapping.Wrap; sp.Children.Add(l); }
            }
            return sp;
        }

        // Twitch creators per hero: data\creators.json is built into the exe (src\build-exe.cmd), so every update carries the latest list.
        Dictionary<string, object> creatorsCache;
        Dictionary<string, object> Creators()
        {
            if (creatorsCache == null)
            {
                try
                {
                    using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("creators.json"))
                    using (var rd = new StreamReader(st)) creatorsCache = js.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object>;
                }
                catch { }
                if (creatorsCache == null) creatorsCache = new Dictionary<string, object>();
            }
            return creatorsCache;
        }

        // the name of the site a creator link goes to; "" = not a page we open
        internal static string CreatorLink206(string u)
        {
            Uri x; if (!Uri.TryCreate(u ?? "", UriKind.Absolute, out x) || x.Scheme != "https") return ""; string s = x.Host.ToLowerInvariant(); if (s.StartsWith("www.")) s = s.Substring(4);
            return s == "youtube.com" ? "YouTube" : s == "twitch.tv" ? "Twitch" : "";
        }
        UIElement LearnCard(Hero h)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Learn advanced tech"));
            var q = Uri.EscapeDataString(h.Name + " marvel rivals advanced tech");
            var row = U.Wrap();
            string hn = h.Name; string term = Uri.EscapeDataString("marvel rivals " + h.Name);
            row.Children.Add(U.Button(hn + " tech on YouTube ↗", () => Open("https://www.youtube.com/results?search_query=" + q)));
            row.Children.Add(U.Button("Newest " + hn + " videos on YouTube ↗", () => Open("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(h.Name + " marvel rivals gameplay") + "&sp=CAISAhAB")));
            row.Children.Add(U.Button(hn + " videos on Twitch ↗", () => Open("https://www.twitch.tv/search?type=videos&term=" + term)));
            row.Children.Add(U.Button("Twitch: live Rivals, most watched ↗", () => Open("https://www.twitch.tv/directory/category/marvel-rivals?sort=VIEWER_COUNT")));
            row.Children.Add(U.Button("Twitch: top clips this week ↗", () => Open("https://www.twitch.tv/directory/category/marvel-rivals/clips?range=7d")));
            sp.Children.Add(row);
            // 2.1: players to watch, each with their YouTube and Twitch page and why they are here (data\creators.json: "u" = one page, "yt" / "tw" = both)
            var seen = new HashSet<string>(); var list = new StackPanel { Tag = "hero:creators", Margin = new Thickness(0, 10, 0, 0) };
            foreach (var cr in J.A(Creators(), h.Id).Concat(J.A(J.G(cfg, "creators"), h.Id)))
            {
                string n = J.S(cr, "n"), why = J.S(cr, "s"); var links = new[] { J.S(cr, "u"), J.S(cr, "yt"), J.S(cr, "tw") }.Where(u => CreatorLink206(u) != "" && seen.Add(u.ToLowerInvariant())).ToList(); if (n == "" || links.Count == 0) continue;
                var r = U.Wrap(); r.Margin = new Thickness(0, 0, 0, 4); var nt = U.T(n, 13.5, P.Text, FontWeights.SemiBold); nt.Width = 170; nt.TextTrimming = TextTrimming.CharacterEllipsis; nt.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(nt);
                foreach (string u0 in links) { string u = u0; var b = U.Button("▶ " + CreatorLink206(u), () => Open(u), true); b.ToolTip = u; r.Children.Add(b); }
                if (why != "") { var wt = U.T(why, 12, P.Dim); wt.VerticalAlignment = VerticalAlignment.Center; wt.Margin = new Thickness(8, 0, 0, 0); r.Children.Add(wt); }
                list.Children.Add(r);
            }
            if (list.Children.Count > 0)
            {
                list.Children.Insert(0, Head206T("PLAYERS TO WATCH", "they play " + h.Name + " a lot")); sp.Children.Add(list);
                sp.Children.Add(Line206("Checked " + J.S(Creators(), "checked") + ". The videos and streams are theirs; Timestream only links to them.", 11.5, P.Dim2, 2));
            }
            return U.Card(sp);
        }
    }
}
