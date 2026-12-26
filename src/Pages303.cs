// Developer check (--shots <dir> --only pages303): every hero page, Home with all skins, the tier list and the guide as one long
// picture each, and pages.txt with text that is cut off, clipped or lying on other text. Reads only what the app already shows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RivalsCompanion
{
    partial class MainWindow
    {
        static IEnumerable<DependencyObject> Seen303(DependencyObject d)
        {
            var u = d as UIElement; if (u != null && u.Visibility != Visibility.Visible) yield break;
            yield return d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) foreach (var c in Seen303(VisualTreeHelper.GetChild(d, i))) yield return c;
        }

        static string Words303(TextBlock t) { return string.IsNullOrEmpty(t.Text) ? new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text : t.Text; }

        // What is wrong with the texts under this element: "cut", "clipped", "outside", "overlap"
        internal static List<string> TextFaults303(FrameworkElement root)
        {
            var bad = new List<string>(); var boxes = new List<KeyValuePair<Rect, string>>();
            foreach (var t in Seen303(root).OfType<TextBlock>())
            {
                string s = Words303(t).Trim(); if (s == "" || t.ActualWidth <= 0) continue;
                string q = s.Length > 70 ? s.Substring(0, 70) + "…" : s;
                Rect b; try { b = t.TransformToAncestor(root).TransformBounds(new Rect(t.RenderSize)); } catch { continue; }
                if (t.TextWrapping == TextWrapping.NoWrap)
                {
#pragma warning disable 618
                    var ft = new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.White);
#pragma warning restore 618
                    if (t.Inlines.Count <= 1 && ft.WidthIncludingTrailingWhitespace > t.ActualWidth + 4) bad.Add("cut " + (int)(ft.WidthIncludingTrailingWhitespace - t.ActualWidth) + " px: " + q);
                }
                if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(t) != null && t.TextTrimming == TextTrimming.None) bad.Add("clipped: " + q);
                if (b.Right > root.ActualWidth + 1 || b.Left < -1) bad.Add("outside: " + q);
                boxes.Add(new KeyValuePair<Rect, string>(b, q));
            }
            var o = boxes.OrderBy(x => x.Key.Top).ToList();
            for (int i = 0; i < o.Count; i++) for (int j = i + 1; j < o.Count && o[j].Key.Top < o[i].Key.Bottom - 3; j++)
            {
                var r = Rect.Intersect(o[i].Key, o[j].Key); if (r.IsEmpty || r.Width < 3 || r.Height < 4) continue;
                bad.Add("overlap: " + o[i].Value + " | " + o[j].Value);
            }
            return bad;
        }

        void Pages303(string dir)
        {
            var sb = new System.Text.StringBuilder();
            Action<string, Action> page1 = (name, a) =>
            {
                try
                {
                    a(); UpdateLayout(); var sv = name.StartsWith("window-") ? null : PageScroll(content); var el = sv == null ? (FrameworkElement)Content : (FrameworkElement)sv.Content; UpdateLayout();
                    if (!name.StartsWith("window-")) foreach (var f in TextFaults303(el).Distinct()) sb.AppendLine(name + "\t" + f);
                    int w = (int)Math.Ceiling(el.ActualWidth), h = Math.Min(16000, (int)Math.Ceiling(el.ActualHeight)); if (w < 1 || h < 1) return;
                    var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(P.Bg, null, new Rect(0, 0, w, h)); dc.DrawRectangle(new VisualBrush(el) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h)); }
                    var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(v);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var f = File.Create(System.IO.Path.Combine(dir, "page-" + name + ".png"))) enc.Save(f);
                }
                catch (Exception ex) { sb.AppendLine(name + "\terror: " + ex.Message); }
            };
            bool sk0 = skinsAll; skinsAll = true; page1("home", () => Show("home")); skinsAll = sk0;
            foreach (var h in heroes) { var hh = h; page1("hero-" + NoteSlug(h.Name), () => { SelectHero(hh.Id); Show("heroes"); }); }
            string ms = metaSeason303; page1("meta", () => { metaSeason303 = ""; Show("meta"); }); page1("meta-old", () => { metaSeason303 = "Season 9"; Show("meta"); }); metaSeason303 = ms;
            if (HotOn303) page1("window-hot-note", () => { Show("meta"); HotNotice303(); }); CloseHotToast303(false);   // the whole window with the note about a new official set (Hot303.cs)
            page1("match", () => Show("match")); page1("you", () => Show("you")); page1("plan", () => Show("plan"));
            foreach (var gp in GuideParts303) { string k = gp[0]; page1("guide-" + k, () => { guidePart303 = k; Show("guide"); }); }
            File.WriteAllText(System.IO.Path.Combine(dir, "pages.txt"), sb.ToString());
        }
    }
}
