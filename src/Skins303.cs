// 3.0.3 Skins: the look of the Skins card (Home) and of a hero's skins (hero page). User, 2026-12-23: "this is very unprofessional".
// Tall tiles, because every official costume picture is a standing figure; nothing lies on top of the art: name, dates and
// the two actions sit under it. The list itself (SkinRows), the paste and the reminders are in HomePage.cs.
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
    // Equal columns that fill the width, at least MinW each; every row is as tall as its tallest tile.
    class TileGrid : Panel
    {
        public double MinW = 172, Gap = 12;
        public int Cols(double w) { return double.IsInfinity(w) || w <= 0 ? 1 : Math.Max(2, (int)Math.Floor((w + Gap) / (MinW + Gap))); }
        List<UIElement> Shown() { return InternalChildren.OfType<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList(); }
        double ColW(double w) { int n = Cols(w); return Math.Max(1, Math.Floor((w - Gap * (n - 1)) / n)); }
        protected override Size MeasureOverride(Size a)
        {
            double w = double.IsInfinity(a.Width) ? MinW * 4 + Gap * 3 : a.Width, cw = ColW(w), y = 0; int n = Cols(w); var kids = Shown();
            foreach (var k in kids) k.Measure(new Size(cw, double.PositiveInfinity));
            for (int i = 0; i < kids.Count; i += n) y += (i > 0 ? Gap : 0) + kids.Skip(i).Take(n).Max(k => k.DesiredSize.Height);
            return new Size(w, y);
        }
        protected override Size ArrangeOverride(Size f)
        {
            double cw = ColW(f.Width), y = 0; int n = Cols(f.Width); var kids = Shown();
            for (int i = 0; i < kids.Count; i += n)
            {
                var row = kids.Skip(i).Take(n).ToList(); double h = row.Max(k => k.DesiredSize.Height);
                for (int j = 0; j < row.Count; j++) row[j].Arrange(new Rect(j * (cw + Gap), y, cw, h));
                y += h + Gap;
            }
            return f;
        }
    }
    // A box that is always 4 wide by 5 tall
    class Portrait : Decorator
    {
        protected override Size MeasureOverride(Size a) { double w = double.IsInfinity(a.Width) ? 172 : a.Width; var s = new Size(w, Math.Round(w * 1.25)); if (Child != null) Child.Measure(s); return s; }
        protected override Size ArrangeOverride(Size f) { if (Child != null) Child.Arrange(new Rect(f)); return f; }
    }

    partial class MainWindow
    {
        // What a tile without its costume's picture says. Another picture is never shown in its place.
        internal static string SkinPicTag(bool pending) { return pending ? "Picture not loaded yet" : "No official picture yet"; }

        // "In store until Jan 8", "Until 9:00 PM today" (short: it has to fit the narrowest tile), "Fri Jan 1, in 8 days", and the colour of its dot
        static string SkinWhen(SkinRow r, DateTime nowUtc, out Brush dot)
        {
            Func<DateTime, string> day = t => t.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture);
            dot = P.Yellow;
            if (r.From == null) return "Date not announced";
            if (r.From.Value > nowUtc) { int d = Math.Max(1, (int)Math.Ceiling((r.From.Value - nowUtc).TotalDays)); return day(r.From.Value) + (d == 1 ? ", in 1 day" : ", in " + d + " days"); }
            dot = r.Until != null && (r.Until.Value - nowUtc).TotalDays <= 3 ? P.Red : P.Green;
            string how = r.How == "store" ? "In store" : r.How == "event" ? "Event" : r.How == "rank reward" ? "Rank reward" : r.Drop ? "Drops" : string.IsNullOrEmpty(r.How) || r.How == "revealed" ? "Out" : r.How;
            return r.Until != null ? r.Until.Value.ToLocalTime().Date == nowUtc.ToLocalTime().Date ? "Until " + r.Until.Value.ToLocalTime().ToString("h:mm tt", CultureInfo.InvariantCulture) + " today" : how + " until " + r.Until.Value.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture) : r.How == "rank reward" ? how : how + " now";
        }

        // Tiles for a list; rows > 0 shows only that many rows and puts the rest behind a button
        void SkinTiles(Panel into, string label, List<SkinRow> list, int rows, DateTime nowUtc, Func<SkinRow, bool> own)
        {
            if (list.Count == 0) return;
            var lh = U.Row(U.T(label, 13, P.Dim, FontWeights.SemiBold, true), U.T(list.Count.ToString(), 12, P.Dim2)); ((FrameworkElement)lh.Children[1]).Margin = new Thickness(8, 0, 0, 0);
            lh.Margin = new Thickness(0, 12, 0, 8); into.Children.Add(lh);
            var grid = new TileGrid { Tag = "skins:grid" };
            foreach (var r in list) grid.Children.Add(SkinTile(r, nowUtc, own(r)));
            into.Children.Add(grid);
            if (rows <= 0) return;
            var more = U.Button("Show all " + list.Count, () => { skinsAll = true; Show(page); }); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 12, 0, 0); more.Visibility = Visibility.Collapsed;
            into.Children.Add(more);
            Action<double> cut = w =>
            {
                int max = grid.Cols(w) * rows;
                for (int i = 0; i < grid.Children.Count; i++) grid.Children[i].Visibility = i < max ? Visibility.Visible : Visibility.Collapsed;
                more.Visibility = list.Count > max ? Visibility.Visible : Visibility.Collapsed;
            };
            cut(narrow ? 780 : 1200);   // a first guess; the real width follows with the layout
            grid.SizeChanged += (s, e) => { if (e.WidthChanged) cut(e.NewSize.Width); };
        }

        // One skin: its official picture, hero, costume, dates, and under a hairline "watch" and "mine"
        FrameworkElement SkinTile(SkinRow r, DateTime nowUtc, bool owned = false)
        {
            var h = heroes.FirstOrDefault(y => y.Name.Equals(r.Hero, StringComparison.OrdinalIgnoreCase));
            var pic0 = J.G(SkinPics(), r.Hero + "|" + r.Name); string post = J.S(pic0, "post");
            bool usePic = r.Video != "" && !r.NoVideoPic;   // 1.6.6: a trailer's thumbnail can be another hero: never used as the costume's picture
            System.Windows.Media.Imaging.BitmapSource img = usePic && J.S(pic0, "interim") == "True" ? ShortPic(r.Video) : null;   // a roadmap sketch makes way for the reveal video's picture
            if (img == null && r.Name != "") img = SkinPic(r.Hero, r.Name);   // chosen by hand (skin-pictures.json) first
            if (img == null && usePic) img = ShortPic(r.Video);
            if (img == null && usePic) img = SeasonArt(new Dictionary<string, object> { { "art", "https://i.ytimg.com/vi/" + r.Video + "/mqdefault.jpg" } });
            var top = new CornerRadius(9, 9, 0, 0);
            FrameworkElement face;
            if (img != null) face = new Border { CornerRadius = top, Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top } };
            else
            {
                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                if (h != null) { var av = U.Avatar(h, 56); av.HorizontalAlignment = HorizontalAlignment.Center; av.Opacity = 0.75; mid.Children.Add(av); }
                var nt = U.T(SkinPicTag(usePic || pic0 != null), 11.5, P.Dim2); nt.TextAlignment = TextAlignment.Center; nt.Margin = new Thickness(12, 12, 12, 0); mid.Children.Add(nt);
                face = new Border { CornerRadius = top, Background = P.B("#FFFFFF", 0.025), Child = mid, Tag = "skin:nopic" };
            }

            var txt = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
            Action<TextBlock> one = t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.HorizontalAlignment = HorizontalAlignment.Left; };
            var hn = U.T(r.Hero, 11.5, h != null ? (Brush)P.RoleB(h.Role) : P.Dim, FontWeights.SemiBold); one(hn); txt.Children.Add(hn);
            var nm = U.T(r.Name != "" ? r.Name : "Name not announced", 14.5, r.Name != "" ? P.Text : P.Dim, FontWeights.SemiBold, true); one(nm); nm.Margin = new Thickness(0, 1, 0, 5); txt.Children.Add(nm);
            Brush dot; string when = SkinWhen(r, nowUtc, out dot);
            var wt = U.T(when, 11.5, P.Dim); one(wt);
            var wr = new DockPanel(); var dt = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = dot, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dt, Dock.Left); wr.Children.Add(dt); wr.Children.Add(wt); txt.Children.Add(wr);
            // click: the official reveal video; no video: the official post its picture is from; neither: a search on Marvel Rivals' own
            // YouTube channel. Right-click: the patch notes it came from.
            string q = Uri.EscapeDataString((r.Hero + " " + r.Name + " costume").Replace("  ", " "));
            bool postOk = post.StartsWith("https://www.youtube.com/post/", StringComparison.OrdinalIgnoreCase) || post.StartsWith("https://www.marvelrivals.com/", StringComparison.OrdinalIgnoreCase);
            string link = r.Video != "" ? "https://www.youtube.com/watch?v=" + r.Video : postOk ? post : "https://www.youtube.com/@MarvelRivals/search?query=" + q;
            string notes = r.Link.StartsWith("https://www.marvelrivals.com/", StringComparison.OrdinalIgnoreCase) || r.Link.StartsWith("https://store.steampowered.com/news/app/2767030/", StringComparison.OrdinalIgnoreCase) ? r.Link : "";

            var foot = new DockPanel { LastChildFill = false };
            if (r.Drop)
            {
                // 2.0.1 (user, HOME note): a drop skin links to the streams that give it. Channels named in season.json "channels" first;
                // otherwise Twitch's own list of Marvel Rivals streams with drops turned on.
                var dl = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Tag = "skin:drops" };
                Action<string, string> add = (label, url) =>
                {
                    if (dl.Inlines.Count > 0) dl.Inlines.Add(new System.Windows.Documents.Run("   "));
                    var hl = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(label)) { Foreground = P.Purple, TextDecorations = null }; string u0 = url;
                    hl.PreviewMouseLeftButtonUp += (s, e) => { Open(u0); e.Handled = true; };
                    dl.Inlines.Add(hl);
                };
                foreach (var ch in r.Channels.Take(3)) add(ch.TrimEnd('/').Split('/').Last(), ch);
                add(r.Channels.Count > 0 ? "All streams" : "Find a stream", "https://www.twitch.tv/directory/category/marvel-rivals?filter=drops");
                if (r.Channels.Count == 0) foot.Children.Add(dl); else { dl.TextWrapping = TextWrapping.Wrap; dl.Margin = new Thickness(0, 5, 0, 0); txt.Children.Add(dl); }   // names need a line of their own
            }
            if (!r.Drop || r.Channels.Count > 0) foot.Children.Add(U.T(r.Video != "" ? "Watch video" : postOk ? "See the post" : "Search video", 11.5, P.Dim, FontWeights.SemiBold));
            if (r.Name != "")
            {
                var mark = new Border { Background = Brushes.Transparent, Padding = new Thickness(8, 7, 12, 8), Tag = "skin:mine", Child = U.T(owned ? "✓ Owned" : "+ Mine", 11.5, owned ? (Brush)P.Green : P.Dim, FontWeights.SemiBold),
                    ToolTip = owned ? "You own this. Click to unmark." : "Own it? Click to mark it as yours (it then drops off the coming-soon list and the skin reminders)." };
                var rr = r; U.Click(mark, () => { SetSkinsOwned(new[] { rr }, !owned); Show(page); });
                mark.MouseLeftButtonDown += (s, e) => e.Handled = true;
                mark.Margin = new Thickness(0, 0, -12, 0); DockPanel.SetDock(mark, Dock.Right); foot.Children.Add(mark);
            }
            var fb = new Border { Child = foot, BorderBrush = P.B("#FFFFFF", 0.06), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(12, 0, 12, 0), MinHeight = 32 };

            var body = new DockPanel(); var pf = new Portrait { Child = face };
            DockPanel.SetDock(pf, Dock.Top); body.Children.Add(pf); DockPanel.SetDock(fb, Dock.Bottom); body.Children.Add(fb); body.Children.Add(txt); txt.VerticalAlignment = VerticalAlignment.Top;
            var edge = P.B("#FFFFFF", 0.07);
            var tile = new Border { CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = edge, BorderThickness = new Thickness(1), Child = body, Cursor = Cursors.Hand };
            tile.ToolTip = r.Hero + (r.Name != "" ? ": " + r.Name : "") + "\n" + when + (r.VideoTitle != "" && r.VideoTitle != null ? "\n" + r.VideoTitle : "")
                + "\n" + (r.Video != "" ? "Click to watch it on Marvel Rivals' YouTube channel." : postOk ? "Click to open Marvel Rivals' own post." : "Click to look for it on Marvel Rivals' YouTube channel.")
                + (notes != "" ? "\nRight-click for the patch notes." : "") + "\nSource: " + r.Source;
            tile.MouseEnter += (s, e) => tile.BorderBrush = P.B("#FFFFFF", 0.28); tile.MouseLeave += (s, e) => tile.BorderBrush = edge;
            tile.MouseLeftButtonUp += (s, e) => { Open(link); e.Handled = true; };
            if (notes != "") tile.MouseRightButtonUp += (s, e) => { Open(notes); e.Handled = true; };
            return tile;
        }
    }
}
