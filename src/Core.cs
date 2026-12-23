// Timestream: JSON helpers, the hero model, colors and controls (P, U), counter logic.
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
    // ------------------------------------------------------------------ JSON helpers
    static class J
    {
        public static Dictionary<string, object> O(object o) { return o as Dictionary<string, object>; }
        public static object G(object o, string k)
        {
            var d = O(o); object v;
            return (d != null && d.TryGetValue(k, out v)) ? v : null;
        }
        public static string S(object o, string k)
        {
            var v = G(o, k);
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        public static object[] A(object o, string k) { return Arr(G(o, k)); }
        public static object[] Arr(object v)
        {
            var a = v as object[]; if (a != null) return a;
            var al = v as ArrayList; if (al != null) return al.ToArray();
            return new object[0];
        }
        public static double N(object o, string k)
        {
            var v = G(o, k);
            if (v == null) return double.NaN;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return double.NaN; }
        }
        public static List<string> SL(object o, string k)
        {
            return A(o, k).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToList();
        }
    }

    // ------------------------------------------------------------------ hero model
    class Hero
    {
        public object Raw;
        public string Id, Name, Role, Slug, Hp, Tier, TierRv, Speed;   // 2.1: Tier = our own letter (SetTiers206), TierRv = RivalsVision's
        public List<string> Roles, Stopped, Unreliable, UltStop, Mu;
        // Deadpool: players pick his role each match, so he belongs under every role he can play
        public bool Multi { get { return Roles != null && Roles.Distinct().Count() > 1; } }
        public bool Is(string role) { return Role == role || (Roles != null && Roles.Contains(role)); }
        public string RoleLabel { get { return (Multi ? "Multi-role (" + string.Join(" / ", Roles.Distinct()) + ")" : Role) + (Sub != "" && !Multi ? " · " + Sub : ""); } }
        public double Sens = double.NaN, Wr = double.NaN, Pr = double.NaN, Br = double.NaN; public int G;
        public double Wr0 = double.NaN, Pr0 = double.NaN, Br0 = double.NaN; public int G0; public string DpVer = "";
        public Dictionary<string, List<string>> Provides = new Dictionary<string, List<string>>();
        public string Avatar, Portrait, Card;
        public HashSet<string> Tags = new HashSet<string>();
        // kit-counters.json via build.py: Plain = ability name -> the words players use; Kit = counter hero id -> why it naturally counters this hero
        public Dictionary<string, string> Plain = new Dictionary<string, string>();
        public Dictionary<string, string> Kit = new Dictionary<string, string>();
        public HashSet<string> Top = new HashSet<string>();   // 1.6.0: kit-counters.json "top_counters": the counters that go first against this hero
        // counterwatch.gg counter ratings (build.py "vs"): counter hero id -> how strongly it beats this hero in duels and teamfights
        // (positive = it wins the matchup; general hero strength taken out), and how many players the rating comes from
        public Dictionary<string, double> Vs = new Dictionary<string, double>(); public Dictionary<string, int> VsN = new Dictionary<string, int>();
        // Sub = our sub-role ("Brawl tank", "Hitscan", "Main healer"); Goal / Play / Strong / Weak = how they play, RivalsVision's overview
        public string Sub = "", Goal = "", Play = "", Strong = "", Weak = "";
        public List<string> Simple = new List<string>();   // kit-counters.json "simple_tips": plain tips for playing this hero
        public double Dps;   // primary fire damage per second (kit-counters.json "dps"), 0 = not worked out
        // Tips = playing hero id -> RivalsVision's advice for playing that hero into this one (a tip, not a claim of a counter)
        public Dictionary<string, string> Tips = new Dictionary<string, string>();

        public Hero(object r)
        {
            Raw = r;
            Id = J.S(r, "id"); Name = J.S(r, "name"); Role = J.S(r, "role"); Slug = J.S(r, "slug");
            Hp = J.S(r, "hp"); Tier = TierRv = J.S(r, "tier");
            Roles = J.SL(r, "roles"); Stopped = J.SL(r, "stopped"); Unreliable = J.SL(r, "unreliable");
            UltStop = J.SL(J.G(r, "ult"), "stop"); Mu = J.SL(r, "mu");
            Sens = J.N(r, "sens");
            var m = J.G(r, "meta");
            if (m != null) { Wr0 = Wr = J.N(m, "wr"); Pr0 = Pr = J.N(m, "pr"); Br0 = Br = J.N(m, "br"); double g0 = J.N(m, "g"); G0 = double.IsNaN(g0) ? 0 : (int)g0; }
            // Deadpool: RivalsVision rates each version (Vanguard / Duelist / Strategist) on its own; Wr above is the Duelist one
            var mv = J.G(r, "metaV");
            if (mv != null) DpVer = string.Join(" · ", new[] { "Vanguard", "Duelist", "Strategist" }.Where(v => J.G(mv, v) != null).Select(v => v.Substring(0, v == "Strategist" ? 5 : v == "Vanguard" ? 3 : 4) + " " + J.N(J.G(mv, v), "wr").ToString("0.0", CultureInfo.InvariantCulture) + "%"));
            var off = J.G(r, "off");
            Speed = J.S(off, "speed");
            var p = J.O(J.G(r, "provides"));
            if (p != null) foreach (var kv in p) Provides[kv.Key] = J.Arr(kv.Value).Select(x => x.ToString()).ToList();
            var img = J.G(r, "img");
            Avatar = J.S(img, "avatar"); Portrait = J.S(img, "portrait"); Card = J.S(img, "card");
            foreach (var a in J.A(r, "abil")) foreach (var g in J.SL(a, "g")) Tags.Add(g);
            var pl = J.O(J.G(r, "plain"));
            if (pl != null) foreach (var kv in pl) if (kv.Value is string) Plain[kv.Key] = (string)kv.Value;
            Simple = J.SL(r, "simple"); Sub = J.S(r, "sub"); double.TryParse(J.S(r, "dps"), NumberStyles.Float, CultureInfo.InvariantCulture, out Dps); var ov = J.G(r, "ov");
            Goal = J.S(ov, "goal"); Play = J.S(ov, "play"); Strong = J.S(ov, "strong"); Weak = J.S(ov, "weak");
            var tp = J.O(J.G(r, "tips"));
            if (tp != null) foreach (var kv in tp) if (kv.Value is string) Tips[kv.Key] = (string)kv.Value;
            foreach (var k in J.A(r, "kit")) { string c = J.S(k, "c"), w = J.S(k, "w"); if (c != "" && !Kit.ContainsKey(c)) Kit[c] = w; }
            foreach (var t in J.A(r, "top")) { string c = Convert.ToString(t); if (c != "") Top.Add(c); }
            var vs = J.O(J.G(r, "vs"));
            if (vs != null) foreach (var kv in vs) { var a = J.Arr(kv.Value); if (a.Length == 2) { Vs[kv.Key] = Convert.ToDouble(a[0], CultureInfo.InvariantCulture); VsN[kv.Key] = Convert.ToInt32(a[1], CultureInfo.InvariantCulture); } }
        }
        public IEnumerable<object> Abil { get { return J.A(Raw, "abil"); } }
    }

    // ------------------------------------------------------------------ palette + factory
    static class P
    {
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
        public static SolidColorBrush B(string hex, double a)
        {
            var c = C(hex); c.A = (byte)Math.Round(a * 255); var b = new SolidColorBrush(c); b.Freeze(); return b;
        }
        public static LinearGradientBrush G(double angle, params string[] stops)
        {
            var g = new LinearGradientBrush();
            double rad = angle * Math.PI / 180;
            g.StartPoint = new Point(0.5 - Math.Cos(rad) / 2, 0.5 - Math.Sin(rad) / 2);
            g.EndPoint = new Point(0.5 + Math.Cos(rad) / 2, 0.5 + Math.Sin(rad) / 2);
            for (int i = 0; i < stops.Length; i++) g.GradientStops.Add(new GradientStop(C(stops[i]), stops.Length == 1 ? 0 : (double)i / (stops.Length - 1)));
            g.Freeze(); return g;
        }

        public static readonly SolidColorBrush Bg = B("#08090B"), Panel = B("#0F1114"), Panel2 = B("#15181C"), Line = B("#202328"),
            Text = B("#F3F4F6"), Dim = B("#A0A4AE"), Dim2 = B("#7C818B"),   // 1.3.12: both greys a step lighter, easier to read on the dark cards
            Yellow = B("#E9BE62"), Orange = B("#F0934E"),
            Red = B("#F2636F"), Green = B("#4CCB92"), Blue = B("#6AA8F7"), Purple = B("#9C86F2"), Black = B("#08090B");
        public static readonly SolidColorBrush Sel = B("#FFFFFF", 0.13);   // 2.1: the picked button or row, quiet
        public static readonly LinearGradientBrush Hot = G(0, "#F1D08A", "#E3B252");
        public static readonly LinearGradientBrush HotV = G(90, "#F1D08A", "#D9A441");
        public static readonly FontFamily Head = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Body = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Consolas");

        public static Brush RoleB(string r)
        {
            return r == "Vanguard" ? Blue : r == "Strategist" ? Green : r == "Duelist" ? Red : (Brush)Dim;
        }
        public static string RoleHex(string r)
        {
            return r == "Vanguard" ? "#6AA8F7" : r == "Strategist" ? "#4CCB92" : r == "Duelist" ? "#F2636F" : "#8D929C";
        }
        public static Brush Banner(string r)
        {
            if (r == "Vanguard") return G(20, "#07102A", "#123A86", "#2F7BE8");
            if (r == "Strategist") return G(20, "#041A17", "#0B6150", "#21B987");
            return G(20, "#1A0614", "#7A0E3A", "#E8283C");
        }
        public static Brush TierB(string t)
        {
            switch (t)
            {
                case "S+": case "BIS": return G(0, "#FFE066", "#E9A34E");
                case "S": return G(0, "#E9A34E", "#F2636F");
                case "A": return G(0, "#C86BFF", "#7A5CFF");
                case "B": return G(0, "#6AA8F7", "#2F6BD8");
                case "C": return G(0, "#5C616B", "#3C4048");
                default: return G(0, "#33373E", "#25282E");
            }
        }
        // the letter on a tier badge: dark on the bright tiers, light on the grey ones (C, D, F, WIS)
        public static Brush TierFg(string t) { return t == "S+" || t == "BIS" || t == "S" || t == "A" || t == "B" ? (Brush)Black : Text; }
        public static Brush Halftone(double alpha)
        {
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 9, 9))));
            dg.Children.Add(new GeometryDrawing(B("#FFFFFF", alpha), null, new EllipseGeometry(new Point(4.5, 4.5), 1.4, 1.4)));
            var b = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 9, 9), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            b.Freeze(); return b;
        }
    }

    static class U
    {
        public static string Root;
        // 1.6.0 polish pass (user: "Calmer, more minimal"): flat cards, quiet section titles, no backdrop glows, a short footer.
        // Settings "ui_style": "calm" (default once the user OKs it) or "classic"; the QC shots take both for before / after.
        public static bool Calm;
        static Dictionary<string, BitmapImage> cache = new Dictionary<string, BitmapImage>();

        public static TextBlock T(string s, double size, Brush fg, FontWeight w, bool head = false)
        {
            return new TextBlock
            {
                Text = s ?? "", FontSize = head ? size : Math.Max(11, size), Foreground = fg, FontWeight = w, TextWrapping = TextWrapping.Wrap,   // 1.3.12: no body text under 11
                FontFamily = head ? P.Head : P.Body, VerticalAlignment = VerticalAlignment.Center
            };
        }
        public static TextBlock T(string s, double size, Brush fg) { return T(s, size, fg, FontWeights.Normal); }
        public static TextBlock H(string s, double size, Brush fg)
        {
            return T(s, Math.Max(11, Math.Round(size * 0.86 * 2) / 2), fg, FontWeights.SemiBold, true);   // 2.1: one modern face; 0.86 keeps the width of the old condensed one
        }

        public static BitmapImage Bmp(string rel, int decode)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string key = rel + "|" + decode;
            BitmapImage b;
            if (cache.TryGetValue(key, out b)) return b;
            string path = System.IO.Path.Combine(Root, "data", rel.Replace('/', '\\'));
            if (!File.Exists(path)) return null;
            try
            {
                b = new BitmapImage();
                b.BeginInit();
                b.UriSource = new Uri(path);
                b.CacheOption = BitmapCacheOption.OnLoad;
                if (decode > 0) b.DecodePixelWidth = decode;
                b.EndInit(); b.Freeze();
                cache[key] = b; return b;
            }
            catch { return null; }
        }

        public static FrameworkElement Avatar(Hero h, double size, bool round = true)
        {
            var bmp = U.Bmp(h.Avatar, (int)(size * 2));
            var border = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(round ? size / 2 : 6),
                BorderBrush = P.RoleB(h.Role), BorderThickness = new Thickness(Math.Max(1, size / 34)),
                Background = bmp != null ? (Brush)new ImageBrush(bmp) { Stretch = Stretch.UniformToFill } : P.Panel2
            };
            if (bmp == null) border.Child = new TextBlock { Text = h.Name.Substring(0, 1), Foreground = P.RoleB(h.Role), FontFamily = P.Head, FontWeight = FontWeights.Bold, FontSize = size * 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            border.Uid = "hero:" + h.Id;   // 1.5.0: lets a double-click on a hero card or chip find its hero
            return border;
        }

        public static FrameworkElement Glyph(BitmapImage icon, double size)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 8, 0) };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(size / 4), Background = P.G(90, "#2E2A1E", "#15181C"), BorderBrush = P.B("#E9BE62", 0.35), BorderThickness = new Thickness(1) });
            g.Children.Add(new Rectangle { Margin = new Thickness(size * 0.14), Fill = P.HotV, OpacityMask = new ImageBrush(icon) { Stretch = Stretch.Uniform } });
            return g;
        }

        public static Border Card(UIElement child, double pad = 18)
        {
            // 1.3.12: every card the same: 14 corners, at least 16 padding, a lighter top edge so cards read as raised panels
            // 2.1 (user: "sleek, condensed, modern, premium"): flat graphite, a hairline edge, tight padding
            var b = new Border { Child = child, CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 13, 16, 13), Margin = new Thickness(5), Background = CardBack, BorderBrush = CardEdge, BorderThickness = new Thickness(1) };
            Cards.Add(b, null);
            return b;
        }
        // 1.6.0: every card made here, so the self-test can list the ones that open nothing (user: "i want every card to take me somewhere")
        public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Border, object> Cards = new System.Runtime.CompilerServices.ConditionalWeakTable<Border, object>();

        static readonly Brush CardEdge = P.B("#FFFFFF", 0.055), CardBack = P.B("#0F1114");
        public static FrameworkElement Section(string title, Brush accent = null)
        {
            var cp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 9) };
            var ct = T(title.Length > 1 ? title.Substring(0, 1).ToUpperInvariant() + title.Substring(1) : title, 15, P.Text, FontWeights.SemiBold, true); ct.VerticalAlignment = VerticalAlignment.Center; cp.Children.Add(ct);
            return cp;
        }

        // 1.6.5 CBI 5: ONE rule for the narrow (stacked) layout, used at start-up and on every resize: a tall window, or under
        // 1250 px of content width at the current text scale.
        public static bool NarrowFor(double width, double height, double scale) { return height > width * 1.15 || (width - 40) / Math.Max(0.1, scale) < 1250; }
        // and the tile grids: 2 columns when narrow, else the page's own count
        public static int GridCols(bool narrow, int wide) { return narrow ? 2 : wide; }
        // 1.6.5 CBI 6: ONE look for sub-tabs and filter pills. Calm look: a flat rounded pill; classic look: the slanted pill.
        // The one that is on is yellow; the others are quiet until clicked.
        public static Border SubTab(string text, bool on, Action click, double size = 12)
        {
            // 2.1: a quiet segment; the one that is on is lit, not painted
            var b = new Border { Child = T(text, Math.Max(11, size - 0.5), on ? P.Text : P.Dim, FontWeights.SemiBold), Background = on ? P.B("#FFFFFF", 0.11) : P.B("#FFFFFF", 0.03), BorderBrush = P.B("#FFFFFF", on ? 0.16 : 0.05), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 3, 10, 4) };
            b.Margin = new Thickness(0, 0, 6, 0); b.VerticalAlignment = VerticalAlignment.Center;
            if (click != null && !on) { Click(b, click); b.Cursor = System.Windows.Input.Cursors.Hand; }
            System.Windows.Automation.AutomationProperties.SetName(b, text + (on ? " (selected)" : ""));
            return b;
        }
        public static Border Chip(string text, Brush fg, Brush bg, Brush border = null, double size = 12.5)
        {
            var t = T(text, size, fg, FontWeights.SemiBold);
            t.TextWrapping = TextWrapping.NoWrap;
            return new Border
            {
                Child = t, Background = bg, BorderBrush = border ?? Brushes.Transparent, BorderThickness = new Thickness(border == null ? 0 : 1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 2, 5, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        public static Border Slant(UIElement child, Brush bg, Thickness pad, double skew = -12)
        {
            // 2.1: no slanted shapes any more; the inner border stays because callers reach the text through it
            return new Border { Child = new Border { Child = child }, Background = bg, Padding = pad, CornerRadius = new CornerRadius(7) };
        }

        // Rounded input box that lights up orange while you type in it.
        public static Border Field(TextBox tb)
        {
            tb.BorderThickness = new Thickness(0); tb.Background = Brushes.Transparent; tb.Foreground = P.Text; tb.CaretBrush = P.Text;
            tb.Padding = new Thickness(9, 6, 9, 6); tb.SelectionBrush = P.B("#F0934E");
            var b = new Border { Child = tb, CornerRadius = new CornerRadius(8), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1) };
            tb.GotKeyboardFocus += (s, e) => b.BorderBrush = P.B("#F0934E");
            tb.LostKeyboardFocus += (s, e) => b.BorderBrush = P.Line;
            b.MouseEnter += (s, e) => { if (!tb.IsKeyboardFocused) b.BorderBrush = P.B("#33373E"); };
            b.MouseLeave += (s, e) => { if (!tb.IsKeyboardFocused) b.BorderBrush = P.Line; };
            return b;
        }

        static ControlTemplate toggleT;
        // Checkbox drawn as a toggle switch.
        public static CheckBox Toggle(CheckBox c)
        {
            if (toggleT == null)
                toggleT = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='CheckBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Grid Background='Transparent'>
    <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
    <Border x:Name='track' Width='40' Height='22' CornerRadius='11' Background='#202328' BorderBrush='#33373E' BorderThickness='1' VerticalAlignment='Top' Margin='0,1,12,0'>
      <Ellipse x:Name='knob' Width='14' Height='14' Fill='#9A9EA8' HorizontalAlignment='Left' Margin='4,0,0,0'/>
    </Border>
    <ContentPresenter Grid.Column='1' VerticalAlignment='Center'/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='track' Property='Background' Value='#F0934E'/>
      <Setter TargetName='track' Property='BorderBrush' Value='#F0934E'/>
      <Setter TargetName='knob' Property='Fill' Value='#08090B'/>
      <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
      <Setter TargetName='knob' Property='Margin' Value='0,0,4,0'/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");
            c.Template = toggleT; c.Cursor = Cursors.Hand;
            return c;
        }

        // Turns a pill made with Slant(H(...)) on or off. The text sits inside the inner un-skew border.
        public static void SetPill(Border pill, bool on)
        {
            pill.Background = on ? (Brush)P.Sel : P.Panel2;
            var inner = pill.Child as Border; var t = (inner != null ? inner.Child : pill.Child) as TextBlock;
            if (t != null) t.Foreground = on ? P.Text : P.Dim;
        }

        public static Border Key(string k)
        {
            var t = new TextBlock { Text = string.IsNullOrEmpty(k) ? "-" : k, FontFamily = P.Mono, FontWeight = FontWeights.Bold, FontSize = 12, Foreground = P.Text };
            return new Border
            {
                Child = t, Background = P.G(90, "#25282E", "#1A1D22"), BorderBrush = P.B("#33373E"), BorderThickness = new Thickness(1, 1, 1, 3),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 30
            };
        }

        public static FrameworkElement Bar(double frac, Brush fill, double h = 7)
        {
            h = Math.Min(h, 4);   // 2.1: hairline bars
            frac = Math.Max(0, Math.Min(1, double.IsNaN(frac) ? 0 : frac));
            var g = new Grid { Height = h, Margin = new Thickness(0, 6, 0, 2) };
            g.Children.Add(new Border { Background = P.B("#1E2126"), CornerRadius = new CornerRadius(h / 2) });
            var fillB = new Border { Background = fill, CornerRadius = new CornerRadius(h / 2), HorizontalAlignment = HorizontalAlignment.Left };
            g.Children.Add(fillB);
            g.SizeChanged += (s, e) => { fillB.Width = Math.Max(h, g.ActualWidth * frac); };
            return g;
        }

        // REVIEW-1.6 MNW 3: change a panel's child by position only if it is there and of that type (no InvalidCast / out of range)
        public static void Kid<T>(Panel p, int i, Action<T> a) where T : class { if (p == null || i >= p.Children.Count) return; var x = p.Children[i] as T; if (x != null) a(x); }
        public static void Click(FrameworkElement el, Action a)
        {
            el.Cursor = Cursors.Hand;
            el.MouseEnter += (s, e) => el.Opacity = 0.82;
            el.MouseLeave += (s, e) => el.Opacity = 1;
            // 1.4.2: only a press AND release on this element counts (a scroll or drag between them used to click whatever
            // ended up under the mouse). Synthetic clicks from the self-test have Timestamp 0 and still go through.
            bool down = false;
            el.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) => down = true), true);
            el.MouseLeave += (s, e) => down = false;
            el.MouseLeftButtonUp += (s, e) => { if (!down && e.Timestamp != 0) return; down = false; a(); e.Handled = true; };
        }

        public static Border Button(string text, Action a, bool primary = false)
        {
            var t = T(text, primary ? 13 : 12.5, primary ? P.Black : P.Text, FontWeights.SemiBold, true);
            var b = Slant(t, primary ? (Brush)P.Hot : P.B("#FFFFFF", 0.05), primary ? new Thickness(16, 7, 16, 8) : new Thickness(12, 5, 12, 6), 0);
            if (!primary) { b.BorderBrush = P.B("#FFFFFF", 0.08); b.BorderThickness = new Thickness(1); }
            b.Margin = new Thickness(5, 0, 5, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            Click(b, a);
            return b;
        }

        public static WrapPanel Wrap() { return new WrapPanel { Orientation = Orientation.Horizontal }; }
        public static StackPanel Row(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var i in items) if (i != null) sp.Children.Add(i);
            return sp;
        }
        public static StackPanel Col(params UIElement[] items)
        {
            var sp = new StackPanel();
            foreach (var i in items) if (i != null) sp.Children.Add(i);
            return sp;
        }
        public static ScrollViewer Scroll(UIElement c)
        {
            return new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
        }
        public static Grid Cols(params double[] stars)
        {
            var g = new Grid();
            foreach (var s in stars) g.ColumnDefinitions.Add(new ColumnDefinition { Width = s < 0 ? new GridLength(-s) : new GridLength(s, GridUnitType.Star) });
            return g;
        }
        public static T At<T>(T el, int col, int row = 0) where T : UIElement
        {
            Grid.SetColumn(el, col); Grid.SetRow(el, row); return el;
        }
    }

    // ------------------------------------------------------------------ counter logic
    static class Logic
    {
        public static readonly Dictionary<string, string> Word = new Dictionary<string, string> {
            {"stun","Stuns"},{"sleep","Sleep"},{"freeze","Freezes"},{"hook","Hooks"},{"pull","Pulls"},{"grab","Grabs"},{"root","Roots"},
            {"launch","Knock-ups"},{"knockback","Knockbacks"},{"slow","Slows"},{"anti-heal","Anti-heal"},{"barrier","Barriers"},{"shield","Shields"}};
        public static string W(string c) { string w; return Word.TryGetValue(c, out w) ? w : c; }
        public static readonly Dictionary<string, string> TipOf = new Dictionary<string, string> {
            {"stun", "Stun: they can't move, shoot or use abilities for a moment. Cancels most abilities."},
            {"sleep", "Sleep: like a stun, but any damage wakes them up."},
            {"freeze", "Freeze: like a stun, but taking damage breaks it early."},
            {"hook", "Hook: grabs them from range and drags them to you."},
            {"pull", "Pull: drags them toward you or toward a point."},
            {"grab", "Grab: picks them up and carries or slams them."},
            {"launch", "Knock-up: throws them into the air. They can't act until they land."},
            {"knockback", "Knockback: pushes them away. Great for knocking people off the map."},
            {"root", "Root: they can't move, but can still shoot."},
            {"slow", "Slow: they move slower. Good against heroes who run away."},
            {"anti-heal", "Anti-heal: they get less healing (or none) for a few seconds."},
            {"barrier", "Barrier: a wall that blocks shots."},
            {"shield", "Shield: blocks or soaks damage."},
            {"invisible", "Invisible: they can't be seen for a while."},
            {"dash", "Dash: a fast move used to get in or escape."},
            {"flight", "Flight: they can fly, so ground-only attacks can miss them."},
            {"heal", "Heals themselves or teammates."},
            {"burst", "Burst: lots of damage very quickly."} };
        static readonly string[] Soft = { "shield", "barrier" };

        public static Dictionary<string, List<string>> Answers(Hero me, Hero e)
        {
            var d = new Dictionary<string, List<string>>();
            foreach (var c in e.Stopped) if (me.Provides.ContainsKey(c)) d[c] = me.Provides[c];
            return d;
        }
        // tank / DPS / support / flex counts: a multi-role hero counts once, as flex, not under every role
        public static int[] RoleCounts(IEnumerable<Hero> team)
        {
            var r = new int[4];
            foreach (var e in team)
                if (e.Multi) r[3]++; else if (e.Role == "Vanguard") r[0]++; else if (e.Role == "Duelist") r[1]++; else if (e.Role == "Strategist") r[2]++;
            return r;
        }

        // How good c is into these enemies. With counterwatch.gg counter ratings (duel and teamfight data, user 2026-12-13:
        // "it should be backed by research") the matchup decides: rating / 4 per enemy, a hero "counters" an enemy at +3 or more,
        // and win rate only breaks near-ties. Enemies with no rating fall back
        // to the old rules (crowd-control answers, kit counters, then win rate).
        public static double Score(Hero c, List<Hero> enemies, out int hits)
        {
            double s = 0; hits = 0; bool rated = false;
            foreach (var e in enemies)
            {
                var a = Answers(c, e);
                int hard = a.Keys.Count(k => !Soft.Contains(k));
                bool kit = Kit(c, e) != null;
                double r = Rating(c, e);
                if (!double.IsNaN(r))
                {
                    rated = true; s += r / 4;   // the rating already includes what the kit and crowd control do in real fights
                    if (r >= 3) hits++;
                }
                else if (hard > 0) { s += 1 + 0.25 * (hard - 1) + (kit ? 0.5 : 0); hits++; }
                else if (kit) { s += 1.25; hits++; }
                else if (a.Count > 0) s += 0.4;
            }
            if (!double.IsNaN(c.Wr)) s += (c.Wr - 50) / (rated ? 400 : 4);   // with ratings, win rate only breaks near-ties
            return s;
        }
        // counterwatch.gg counter rating of c against e (NaN when there's none): above 0 c wins the matchup
        public static double Rating(Hero c, Hero e) { double r; return c != null && e != null && e.Vs.TryGetValue(c.Id, out r) ? r : double.NaN; }
        // the sum of c's ratings over the enemies that have one (NaN when none do)
        public static double RatingSum(Hero c, IEnumerable<Hero> en)
        {
            var rs = en.Select(e => Rating(c, e)).Where(r => !double.IsNaN(r)).ToList();
            return rs.Count == 0 ? double.NaN : rs.Sum();
        }
        public static string Signed1(double v) { return (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture); }
        // Natural (kit-based) counter: why c is good into e no matter the win rates ("The Thing has no shield: hitscan always lands"), else null.
        public static bool IsTop(Hero c, Hero e) { return c != null && e != null && e.Top.Contains(c.Id); }
        public static string Kit(Hero c, Hero e) { string w; return c != null && e != null && e.Kit.TryGetValue(c.Id, out w) ? w : null; }
        // The words players use for an ability ("charge" for Yancy Street Charge); an ult keeps its "(ult)" tag. Unknown names stay as they are.
        public static string Plain(Hero h, string ability)
        {
            if (h == null || ability == null) return ability;
            bool ult = ability.Contains("(ult)"); string n = ability.Replace("(ult)", "").Trim(), p;
            if (!h.Plain.TryGetValue(n, out p)) foreach (var kv in h.Plain) if (Norm(kv.Key) == Norm(n)) { p = kv.Value; break; }
            return p == null ? ability : ult ? "ult " + p : p;
        }
        static string Norm(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
        // "charge (knock-ups) · ult ground slam (stuns, knock-ups)"; who = the hero whose abilities these are (for the plain words)
        public static string AbilityText(Dictionary<string, List<string>> a, int max, Hero who = null)
        {
            var by = new Dictionary<string, List<string>>(); var label = new Dictionary<string, string>();
            Func<string, string> norm = n => n.Replace("(ult)", "").Trim().ToLowerInvariant();
            foreach (var kv in a)
            {
                if (kv.Key == "shield" || kv.Key == "barrier") continue;
                foreach (var ab in kv.Value)
                {
                    string k = norm(ab);
                    if (!by.ContainsKey(k)) { by[k] = new List<string>(); label[k] = ab; }
                    else if (ab.Contains("(ult)")) label[k] = ab;
                    string w = W(kv.Key).ToLowerInvariant(); if (!by[k].Contains(w)) by[k].Add(w);
                }
            }
            return string.Join("  ·  ", by.Take(max).Select(kv => Plain(who, label[kv.Key]) + " (" + string.Join(", ", kv.Value) + ")"));
        }

        // Short things to say on comms during the match
        static readonly Dictionary<string, string> Nick = new Dictionary<string, string> {
            {"Captain America","Cap"},{"Doctor Strange","Strange"},{"Adam Warlock","Warlock"},{"Rocket Raccoon","Rocket"},
            {"Jeff the Land Shark","Jeff"},{"Cloak & Dagger","Cloak"},{"Invisible Woman","Sue"},{"Mister Fantastic","Reed"},
            {"Peni Parker","Peni"},{"Squirrel Girl","Squirrel Girl"},{"Scarlet Witch","Wanda"},{"Winter Soldier","Bucky"},
            {"Black Widow","Widow"},{"Black Panther","Panther"},{"Iron Fist","Fist"},{"Human Torch","Torch"},
            {"The Punisher","Punisher"},{"The Thing","Thing"},{"The Hood","Hood"},{"Luna Snow","Luna"},{"Emma Frost","Emma"},
            {"Elsa Bloodstone","Elsa"},{"Devil Dinosaur","Dino"},{"Gorr the God Butcher","Gorr"},{"Spider-Man","Spidey"},
            {"Star-Lord","Star-Lord"},{"Moon Knight","Moon Knight"},{"Iron Man","Iron Man"},{"White Fox","Fox"},{"Black Cat","Cat"} };
        public static string Short(Hero e) { string n; return Nick.TryGetValue(e.Name, out n) ? n : e.Name.Split(' ')[0]; }

        public static List<string[]> CcRows(Hero e)
        {
            var o = new List<string[]>();
            foreach (var x in J.A(J.G(e.Raw, "cc"), "x")) { var a = x as object[]; if (a != null && a.Length >= 4) o.Add(a.Select(v => v as string ?? "").ToArray()); }
            return o;
        }
        public static string UltCc(Hero e)
        {
            var ult = CcRows(e).Where(r => r[0].Contains("(ult)") && r[1] != "?").ToList();
            var open = ult.FirstOrDefault(r => r[1] == "O");
            var hard = ult.FirstOrDefault(r => r[1] == "I" || r[1] == "U");
            if (open != null && hard != null) return "stun or hook it during the " + (open[2] != "" ? open[2] : "cast") + ", after that CC won't work";
            if (open != null) return "CC works on it · stun, hook or kill them" + (open[2] != "" ? " during the " + open[2] : "");
            if (hard != null && hard[1] == "U") return "CC won't stop it · shoot them or back off";
            if (hard != null) return "they can't be hit · back off and wait it out";
            if (J.G(J.G(e.Raw, "cc"), "none") is bool && (bool)J.G(J.G(e.Raw, "cc"), "none")) return "CC works on it · stun or hook to cancel";
            return "back off or break line of sight until it ends";
        }

        // Callouts: { what you say, when / why }. Short, hero name first, said the moment it happens.
        public static List<string[]> Callouts(Hero e)
        {
            var c = new List<string[]>(); var t = e.Tags; string n = Short(e);
            var ult = J.G(e.Raw, "ult"); string un = J.S(ult, "n");
            if (un != "")
            {
                bool save = e.Role == "Strategist" && e.Provides.Any(kv => (kv.Key == "heal" || kv.Key == "bonus HP" || kv.Key == "shield") && kv.Value.Any(a => a.StartsWith(un)));
                c.Add(new[] { n + " ult!", "you hear the voice line · " + UltCc(e) });
                c.Add(new[] { n + " no ult", save ? "their team save is gone · take the fight now" : "it's spent · free window to go in" });
            }
            var used = new HashSet<string>();
            foreach (var im in J.A(e.Raw, "immune"))
            {
                string a = J.S(im, "a").Split(',')[0].Trim(); if (a == "" || (un != "" && a.Contains(un)) || used.Contains(a)) continue;
                used.Add(a); string d = J.S(im, "d");
                bool unst = J.SL(im, "w").Contains("unstoppable");
                c.Add(new[] { n + " used " + Plain(e, a), (unst ? "unstoppable" : "can't be hit") + (d != "" ? " (" + d + ")" : "") + (unst ? " · shoot them, save CC" : " · wait, then punish") });
            }
            var esc = new List<string>();
            foreach (var k in new[] { "dash", "flight" }) if (e.Provides.ContainsKey(k)) esc.AddRange(e.Provides[k]);
            var escs = esc.Where(a => a != un && !a.Contains("(ult)") && !used.Contains(a)).Distinct().ToList();
            var escName = escs.FirstOrDefault(a => System.Text.RegularExpressions.Regex.IsMatch(a, "Dash|Leap|Jump|Teleport|Step|Glide|Flight|Soar|Swing|Blink|Rush|Shift|Kick", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ?? escs.FirstOrDefault();
            if (escName != null && e.Role == "Duelist") c.Add(new[] { n + " no " + Plain(e, escName), "escape is down · collapse on them" });
            if (t.Contains("invisible")) c.Add(new[] { n + " invis, last seen <spot>", "goes invisible · listen for footsteps" });
            if ((t.Contains("dash") || t.Contains("flight")) && e.Role == "Duelist") c.Add(new[] { n + " flanking left / right / high", "the moment they leave the front" });
            if (e.Role == "Strategist") c.Add(new[] { "Focus " + n + " · " + n + " low", "healer is exposed or under half" });
            if (e.Role == "Vanguard") c.Add(new[] { n + " low · " + n + " in", "tank is low, or has dived your backline" });
            if (t.Contains("anti-heal")) c.Add(new[] { "Anti-heal on me", "you're tagged · back off, heals won't save you" });
            return c;
        }

        public static List<string> Notes(Hero e)
        {
            var n = new List<string>(); var t = e.Tags;
            if ((t.Contains("dash") || t.Contains("flight")) && e.Role != "Vanguard") n.Add("They move fast: keep your CC or escape until they commit.");
            if (t.Contains("invisible")) n.Add("Goes invisible: listen for audio, watch for shimmer, stay grouped.");
            if (t.Contains("heal") && e.Role == "Strategist") n.Add("Healer: dive or poke them while their tank is busy.");
            if (t.Contains("unstoppable") || t.Contains("invulnerable")) n.Add("For short moments CC or damage won't work on them. Bait that out before you spend your CC.");
            if ((t.Contains("barrier") || t.Contains("shield")) && e.Role == "Vanguard") n.Add("Shield tank: flank or break it, don't shoot the front.");
            if (t.Contains("anti-heal")) n.Add("Applies anti-heal: back off when tagged instead of waiting for heals.");
            return n;
        }
    }
}
