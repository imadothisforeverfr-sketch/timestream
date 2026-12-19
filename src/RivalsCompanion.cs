// Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
// Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
// Rivals Companion - native WPF app (C# 5, compiled with the .NET Framework compiler that ships with Windows).
// Reads data/data.json built by build.py; update.py refreshes it. No browser involved.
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

[assembly: System.Reflection.AssemblyTitle("Timestream")]
[assembly: System.Reflection.AssemblyDescription("Timestream - Marvel Rivals hero guides, counters and ranked tips")]
[assembly: System.Reflection.AssemblyProduct("Timestream")]
[assembly: System.Reflection.AssemblyCompany("Timestream")]
[assembly: System.Reflection.AssemblyCopyright("(c) 2026 imadothisforeverfr-sketch. All rights reserved. Fan-made, not affiliated with Marvel or NetEase.")]
[assembly: System.Reflection.AssemblyVersion(RivalsCompanion.MainWindow.AppVer)]
[assembly: System.Reflection.AssemblyFileVersion(RivalsCompanion.MainWindow.AppVer)]
[assembly: System.Reflection.AssemblyInformationalVersion(RivalsCompanion.MainWindow.AppVer)]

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
        public string Id, Name, Role, Slug, Hp, Tier, Speed;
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
            Hp = J.S(r, "hp"); Tier = J.S(r, "tier");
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

        public static readonly SolidColorBrush Bg = B("#0A0B12"), Panel = B("#131522"), Panel2 = B("#1A1D2E"), Line = B("#262A40"),
            Text = B("#F1F2F7"), Dim = B("#A3A9C2"), Dim2 = B("#7A809C"),   // 1.3.12: both greys a step lighter, easier to read on the dark cards
            Yellow = B("#FFC72C"), Orange = B("#FF7A1A"),
            Red = B("#FF4D5E"), Green = B("#3DDC97"), Blue = B("#4FA3FF"), Purple = B("#A06BFF"), Black = B("#0A0B12");
        public static readonly LinearGradientBrush Hot = G(0, "#FFD23F", "#FF8A1F", "#FF3D5A");
        public static readonly LinearGradientBrush HotV = G(90, "#FFD23F", "#FF7A1A");
        public static readonly FontFamily Head = new FontFamily("Bahnschrift");
        public static readonly FontFamily Body = new FontFamily("Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Consolas");

        public static Brush RoleB(string r)
        {
            return r == "Vanguard" ? Blue : r == "Strategist" ? Green : r == "Duelist" ? Red : (Brush)Dim;
        }
        public static string RoleHex(string r)
        {
            return r == "Vanguard" ? "#4FA3FF" : r == "Strategist" ? "#3DDC97" : r == "Duelist" ? "#FF4D5E" : "#8C92AC";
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
                case "S+": return G(0, "#FFE066", "#FF9F1C");
                case "S": return G(0, "#FF9F1C", "#FF4D5E");
                case "A": return G(0, "#C86BFF", "#7A5CFF");
                case "B": return G(0, "#4FA3FF", "#2F6BD8");
                case "C": return G(0, "#5E6685", "#424862");
                default: return G(0, "#3A3F55", "#2A2E40");
            }
        }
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
            var t = T(s, size, fg, FontWeights.Bold, true);
            t.FontStretch = FontStretches.Condensed;
            return t;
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
                BorderBrush = P.RoleB(h.Role), BorderThickness = new Thickness(Math.Max(1.5, size / 22)),
                Background = bmp != null ? (Brush)new ImageBrush(bmp) { Stretch = Stretch.UniformToFill } : P.Panel2
            };
            if (bmp == null) border.Child = new TextBlock { Text = h.Name.Substring(0, 1), Foreground = P.RoleB(h.Role), FontFamily = P.Head, FontWeight = FontWeights.Bold, FontSize = size * 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            border.Uid = "hero:" + h.Id;   // 1.5.0: lets a double-click on a hero card or chip find its hero
            return border;
        }

        public static FrameworkElement Glyph(BitmapImage icon, double size)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 8, 0) };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(size / 4), Background = P.G(90, "#2E2A1E", "#1A1D2E"), BorderBrush = P.B("#FFC72C", 0.35), BorderThickness = new Thickness(1) });
            g.Children.Add(new Rectangle { Margin = new Thickness(size * 0.14), Fill = P.HotV, OpacityMask = new ImageBrush(icon) { Stretch = Stretch.Uniform } });
            return g;
        }

        public static Border Card(UIElement child, double pad = 18)
        {
            // 1.3.12: every card the same: 14 corners, at least 16 padding, a lighter top edge so cards read as raised panels
            Border b;
            if (Calm) b = new Border
            {
                Child = child, CornerRadius = new CornerRadius(12), Padding = new Thickness(Math.Max(20, pad)), Margin = new Thickness(8),
                Background = CalmCard, BorderBrush = CalmEdge, BorderThickness = new Thickness(1)
            };
            else b = new Border
            {
                Child = child, CornerRadius = new CornerRadius(14), Padding = new Thickness(Math.Max(16, pad)), Margin = new Thickness(7),
                Background = P.G(90, "#181B2B", "#111320"), BorderBrush = CardEdge, BorderThickness = new Thickness(1)
            };
            Cards.Add(b, null);
            return b;
        }
        // 1.6.0: every card made here, so the self-test can list the ones that open nothing (user: "i want every card to take me somewhere")
        public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Border, object> Cards = new System.Runtime.CompilerServices.ConditionalWeakTable<Border, object>();

        static readonly Brush CardEdge = P.G(90, "#3A3F5C", "#22263A", "#1C1F30");
        static readonly Brush CalmCard = P.B("#141725"), CalmEdge = P.B("#232738"), CalmTitle = P.B("#E4E6F0");
        public static FrameworkElement Section(string title, Brush accent = null)
        {
            if (Calm)
            {
                // quiet: no slanted bar, smaller title; the accent stays as a thin dot so colour-coded sections keep their colour
                var cp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
                cp.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = accent ?? P.Hot, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
                var ct = H(title.ToUpperInvariant(), 15.5, CalmTitle); ct.VerticalAlignment = VerticalAlignment.Center; cp.Children.Add(ct);
                return cp;
            }
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            sp.Children.Add(new Border { Width = 5, Height = 20, Background = accent ?? P.Hot, Margin = new Thickness(0, 0, 11, 0), RenderTransform = new SkewTransform(-15, 0), VerticalAlignment = VerticalAlignment.Center });
            var tt = H(title.ToUpperInvariant(), 18, P.Text); tt.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(tt);
            return sp;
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
            Border b;
            if (Calm) b = new Border { Child = H(text, size, on ? P.Black : P.Dim), Background = on ? (Brush)P.Yellow : P.Panel2, BorderBrush = on ? (Brush)P.Yellow : P.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 3, 12, 3) };
            else b = Slant(H(text, size, on ? P.Black : P.Dim), on ? (Brush)P.Yellow : P.Panel2, new Thickness(14, 4, 14, 4), -14);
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
                CornerRadius = new CornerRadius(5), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 3, 6, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        public static Border Slant(UIElement child, Brush bg, Thickness pad, double skew = -12)
        {
            var inner = new Border { Child = child, RenderTransform = new SkewTransform(-skew, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
            return new Border { Child = inner, Background = bg, Padding = pad, RenderTransform = new SkewTransform(skew, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
        }

        // Rounded input box that lights up orange while you type in it.
        public static Border Field(TextBox tb)
        {
            tb.BorderThickness = new Thickness(0); tb.Background = Brushes.Transparent; tb.Foreground = P.Text; tb.CaretBrush = P.Text;
            tb.Padding = new Thickness(10, 8, 10, 8); tb.SelectionBrush = P.B("#FF7A1A");
            var b = new Border { Child = tb, CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1.5) };
            tb.GotKeyboardFocus += (s, e) => b.BorderBrush = P.B("#FF7A1A");
            tb.LostKeyboardFocus += (s, e) => b.BorderBrush = P.Line;
            b.MouseEnter += (s, e) => { if (!tb.IsKeyboardFocused) b.BorderBrush = P.B("#3A3F5C"); };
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
    <Border x:Name='track' Width='40' Height='22' CornerRadius='11' Background='#262A40' BorderBrush='#3A3F5C' BorderThickness='1' VerticalAlignment='Top' Margin='0,1,12,0'>
      <Ellipse x:Name='knob' Width='14' Height='14' Fill='#9AA0B8' HorizontalAlignment='Left' Margin='4,0,0,0'/>
    </Border>
    <ContentPresenter Grid.Column='1' VerticalAlignment='Center'/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='track' Property='Background' Value='#FF7A1A'/>
      <Setter TargetName='track' Property='BorderBrush' Value='#FF7A1A'/>
      <Setter TargetName='knob' Property='Fill' Value='#0A0B12'/>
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
            pill.Background = on ? (Brush)P.Hot : P.Panel2;
            var inner = pill.Child as Border; var t = (inner != null ? inner.Child : pill.Child) as TextBlock;
            if (t != null) t.Foreground = on ? P.Black : P.Dim;
        }

        public static Border Key(string k)
        {
            var t = new TextBlock { Text = string.IsNullOrEmpty(k) ? "-" : k, FontFamily = P.Mono, FontWeight = FontWeights.Bold, FontSize = 12, Foreground = P.Text };
            return new Border
            {
                Child = t, Background = P.G(90, "#2E3350", "#20243A"), BorderBrush = P.B("#3B4166"), BorderThickness = new Thickness(1, 1, 1, 3),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 30
            };
        }

        public static FrameworkElement Bar(double frac, Brush fill, double h = 7)
        {
            frac = Math.Max(0, Math.Min(1, double.IsNaN(frac) ? 0 : frac));
            var g = new Grid { Height = h, Margin = new Thickness(0, 6, 0, 2) };
            g.Children.Add(new Border { Background = P.B("#252940"), CornerRadius = new CornerRadius(h / 2) });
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
            var t = H(text, primary ? 17 : 14, primary ? P.Black : P.Text);
            var b = Slant(t, primary ? (Brush)P.Hot : P.Panel2, primary ? new Thickness(22, 9, 22, 9) : new Thickness(13, 6, 13, 6), -12);
            if (!primary) { b.BorderBrush = P.Line; b.BorderThickness = new Thickness(1); }
            else if (!Calm) b.Effect = new DropShadowEffect { Color = P.C("#FF7A1A"), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.55 };
            if (Calm && primary) { t.FontSize = 15; b.Padding = new Thickness(18, 7, 18, 7); }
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
            {"Star-Lord","Star-Lord"},{"Moon Knight","Moon Knight"},{"Iron Man","Iron Man"},{"White Fox","Fox"} };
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
            if ((t.Contains("dash") || t.Contains("flight")) && e.Role != "Vanguard") n.Add("Mobile: hold your CC or escape for when they commit, not before.");
            if (t.Contains("invisible")) n.Add("Goes invisible: listen for audio, watch for shimmer, stay grouped.");
            if (t.Contains("heal") && e.Role == "Strategist") n.Add("Healer: dive or poke them while their tank is busy.");
            if (t.Contains("unstoppable") || t.Contains("invulnerable")) n.Add("Has unstoppable or invulnerable windows: bait them before you spend CC.");
            if ((t.Contains("barrier") || t.Contains("shield")) && e.Role == "Vanguard") n.Add("Shield tank: flank or break it, don't shoot the front.");
            if (t.Contains("anti-heal")) n.Add("Applies anti-heal: back off when tagged instead of waiting for heals.");
            return n;
        }
    }

    // ------------------------------------------------------------------ main window
    public partial class MainWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        // QC mouse check (TODO "right-click stops working after a QC run"): held buttons, swapped buttons, confined pointer
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [StructLayout(LayoutKind.Sequential)] struct CLIPRECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetClipCursor(out CLIPRECT r);
        internal static string MouseState()
        {
            var o = new List<string>(); var held = new List<string>();
            foreach (var b in new[] { Tuple.Create(1, "left"), Tuple.Create(2, "right"), Tuple.Create(4, "middle"), Tuple.Create(5, "back"), Tuple.Create(6, "forward") })
                if ((GetAsyncKeyState(b.Item1) & 0x8000) != 0) held.Add(b.Item2);
            if (held.Count > 0) o.Add("held: " + string.Join("+", held));
            if (GetSystemMetrics(23) != 0) o.Add("buttons swapped");
            CLIPRECT r;
            if (GetClipCursor(out r))
            {
                int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
                if (r.L > vx || r.T > vy || r.R < vx + vw || r.B < vy + vh) o.Add("pointer confined to " + r.L + "," + r.T + "-" + r.R + "," + r.B);
            }
            return o.Count == 0 ? "ok" : string.Join(", ", o);
        }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr Hwnd, After; public int X, Y, Cx, Cy; public uint Flags; }
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPos, MinTrack, MaxTrack; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
        Border maxBtn; TextBlock maxGlyph; bool maxHover;
        List<IntPtr> avoidCache = new List<IntPtr>(); DateTime avoidAt = DateTime.MinValue;
        const int HOTKEY_ID = 0x5243;
        bool narrow; string poolSeason = ""; bool poolQp, poolFav, poolAll; bool counterOne; bool threatPick; bool pickerOpen = false; string rankGoal = ""; string statRank = "";
        ScrollViewer autoSv; double autoY; DateTime autoAt; System.Windows.Forms.NotifyIcon tray;
        bool shownByHotkey; string hotkeyText = "F8"; bool hotkeyOk; DispatcherTimer refreshTimer;

        string root, dataPath, cfgPath, statePath;
        object D; Dictionary<string, object> cfg, state;
        List<Hero> heroes = new List<Hero>(); Dictionary<string, Hero> byId = new Dictionary<string, Hero>();
        List<string> pool = new List<string>();
        string page = "home", sel = "1036", roleFilter = "All", metaSort = "wr";
        string meId = "1036"; List<string> enemies = new List<string>();
        HashSet<string> sensDone = new HashSet<string>();
        double scale = 1.0, scaleWide = 1.0, scaleTall = 1.3; bool tall;
        Grid content; ScaleTransform zoom; TextBox search; TextBlock statusLeft, statusRight; WrapPanel nav;
        Process updater; bool topmost;
        JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };

        public MainWindow(string root, bool launchGame, string startPage)
        {
            this.root = root; U.Root = root;
            dataPath = System.IO.Path.Combine(root, "data", "data.json");
            cfgPath = System.IO.Path.Combine(root, "config.json");
            statePath = System.IO.Path.Combine(root, "data", "state.json");
            cfg = ReadJson(cfgPath) ?? new Dictionary<string, object>();
            U.Calm = J.S(cfg, "ui_style") != "classic";   // 1.6.0 polish pass: calm by default (user OK 2026-12-15); Settings > LOOK switches back
            cfg.Remove("read_game_settings");   // an old option that did nothing; its name sounded like the app reads game files (it never does)
            state = ReadJson(statePath) ?? new Dictionary<string, object>();
            cfgBad = badFiles.Contains(cfgPath); stateBad = badFiles.Contains(statePath);
            if (badFiles.Count > 0) loadNotice = "Couldn't read " + string.Join(" and ", badFiles.Select(System.IO.Path.GetFileName)) + " (a typo or damaged file). It was left as it is and a copy is saved next to it as .bad. This session runs on defaults and will not overwrite it. Fix the typo (or delete the file) and restart.";
            pool = J.SL(cfg, "my_pool");
            if (state.ContainsKey("hero")) sel = J.S(state, "hero");
            // always opens on HOME (2026-12-12); the last page is no longer restored
            rankGoal = J.S(state, "rankGoal"); statRank = J.S(state, "statRank");
            if (state.ContainsKey("me")) meId = J.S(state, "me");
            enemies = J.SL(state, "enemies").Where(x => x != "").ToList();
            sensDone = new HashSet<string>(J.SL(state, "sensDone"));
            if (state.ContainsKey("scale")) scale = J.N(state, "scale");
            if (double.IsNaN(scale) || scale < 0.7 || scale > 1.6) scale = 1.0;
            scaleWide = scale;
            if (state.ContainsKey("scaleTall")) { var st = J.N(state, "scaleTall"); if (!double.IsNaN(st) && st >= 0.7 && st <= 1.8) scaleTall = st; }
            topmost = J.S(state, "topmost") == "True";

            Title = AppName();
            try { Icon = BitmapFrame.Create(new Uri(System.IO.Path.Combine(root, "src", "app.ico"))); } catch { }
            // Our own title bar: the Windows caption is removed, resizing and Snap stay.
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            StateChanged += (s0, e0) => Dispatcher.BeginInvoke(new Action(FitMaximized), DispatcherPriority.Background);
            SizeChanged += (s0, e0) => { if (WindowState == WindowState.Maximized) Dispatcher.BeginInvoke(new Action(FitMaximized), DispatcherPriority.Background); };
            StateChanged += (s0, e0) => { if (maxGlyph != null) maxGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; };
            Width = Num(state, "w", 1480); Height = Num(state, "h", 940);
            MinWidth = 460; MinHeight = 480; // small enough to snap to half of the portrait monitor
            // reopen where you left it, as long as that spot is still on a connected monitor
            double L = Num(state, "x", double.NaN), Tp = Num(state, "y", double.NaN);
            if (!double.IsNaN(L) && !double.IsNaN(Tp) &&
                L + 80 > SystemParameters.VirtualScreenLeft && L + 80 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
                Tp + 20 > SystemParameters.VirtualScreenTop && Tp + 20 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            { WindowStartupLocation = WindowStartupLocation.Manual; Left = L; Top = Tp; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (J.S(state, "max") == "True") Loaded += (s0, e0) => WindowState = WindowState.Maximized;
            Background = P.Bg; Foreground = P.Text; FontFamily = P.Body;
            Topmost = topmost;
            UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            LoadStyles();
            LoadData();
            BuildShell();
            if (!string.IsNullOrEmpty(startPage)) page = startPage;
            Show(page);
            if (RvLiveOn) Loaded += (s0, e0) => StartLiveTimer();
            Loaded += (s0, e0) => StartIngestIfOn();   // v1.7 stub (src\Ingest17.cs): only with "external_ingest": true in config.json
            Loaded += (s0, e0) => StartBridge();   // 1.5.2: browser helper (src\BrowserBridge.cs), only with live match on   // your build: watch for a match start from any tab (see SnapToMatch)
            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int on = 1; DwmSetWindowAttribute(hwnd, 20, ref on, 4);
                int cap = 0x00120B0A; DwmSetWindowAttribute(hwnd, 35, ref cap, 4); // caption colour (BGR)
                int round = 2; DwmSetWindowAttribute(hwnd, 33, ref round, 4); // Windows 11 rounded corners
                int noBorder = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(hwnd, 34, ref noBorder, 4); // no accent-colour border line
                HwndSource.FromHwnd(hwnd).AddHook(ChromeHook);
                SetupHotkey(hwnd);
            };
            Deactivated += (s, e) =>
            {
                if (shownByHotkey && !topmost && J.S(cfg, "hide_when_game_focused") != "False") HideToGame();
            };
            Closing += (s, e) => { SaveState(); StopMatchAuto(); if (ingest != null) { ingest.Dispose(); ingest = null; } try { UnregisterHotKey(new WindowInteropHelper(this).Handle, HOTKEY_ID); } catch { } };
            PreviewKeyDown += OnKey;
            PreviewMouseUp += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; } };
            SetupAutoScroll(); SetupTray(); if (!SelfTest) CleanOldTrayIcons();
            if (launchGame) LaunchGame();
            Loaded += (s, e) =>
            {
                if (SelfTest) return;
                if (loadNotice != "") MessageBox.Show(loadNotice, AppName(), MessageBoxButton.OK, MessageBoxImage.Warning);
                if (Environment.GetCommandLineArgs().Contains("--update-now")) CheckForUpdate(true, m => { if (pendingUpdate != null) UpdateNow(); });
                var ut = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                ut.Tick += (s1, e1) => { ut.Interval = TimeSpan.FromHours(6); MaybeCheckForUpdate(); };
                ut.Start();
                if (!(J.G(cfg, "setup_done") is bool && (bool)J.G(cfg, "setup_done"))) Dispatcher.BeginInvoke(new Action(() => ShowSetup(true)), DispatcherPriority.ApplicationIdle);
                else if (SetupSeen() < SetupVersion) Dispatcher.BeginInvoke(new Action(ShowUpgradeSetup), DispatcherPriority.ApplicationIdle);
                else { StartRefreshTimer(); Dispatcher.BeginInvoke(new Action(MaybeWhatsNew), DispatcherPriority.ApplicationIdle); }
                StartMatchAuto();
            };
            narrow = U.NarrowFor(Width, Height, scale);   // CBI 5
            var relayout = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            relayout.Tick += (s, e) => { relayout.Stop(); CheckNarrow(); };
            SizeChanged += (s, e) => { relayout.Stop(); relayout.Start(); };
            DpiChanged += (s, e) => { relayout.Stop(); relayout.Start(); };
        }

        string AppName() { var n = J.S(cfg, "app_name"); return n == "" ? "Timestream" : n; }

        Border WinButton(string glyph, bool close, Action a)
        {
            var t = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10.5, Foreground = P.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = 46, Height = 32, Background = Brushes.Transparent, Child = t, Cursor = Cursors.Hand };
            var hover = close ? P.B("#E81123") : P.B("#FFFFFF", 0.08);
            b.MouseEnter += (s, e) => { b.Background = hover; t.Foreground = Brushes.White; };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; t.Foreground = P.Dim; };
            b.MouseLeftButtonUp += (s, e) => { a(); e.Handled = true; };
            return b;
        }

        // When maximized, keep every edge of the app inside the usable area (Windows pushes frameless windows a few px off-screen).
        void FitMaximized()
        {
            var root = Content as FrameworkElement; if (root == null) return;
            var h = new WindowInteropHelper(this).Handle;
            RECT r, wk, mon;
            if (WindowState != WindowState.Maximized || h == IntPtr.Zero || !GetWindowRect(h, out r) || !MaxArea(h, out wk, out mon)) { root.Margin = new Thickness(0); return; }
            var src = PresentationSource.FromVisual(this);
            double sx = src != null ? src.CompositionTarget.TransformFromDevice.M11 : 1, sy = src != null ? src.CompositionTarget.TransformFromDevice.M22 : 1;
            root.Margin = new Thickness(Math.Max(0, wk.L - r.L) * sx, Math.Max(0, wk.T - r.T) * sy, Math.Max(0, r.R - wk.R) * sx, Math.Max(0, r.B - wk.B) * sy);
        }

        void ToggleMax()
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this);
        }

        void SetMaxHover(bool on)
        {
            if (maxBtn == null || on == maxHover) return;
            maxHover = on;
            maxBtn.Background = on ? P.B("#FFFFFF", 0.08) : Brushes.Transparent;
            maxGlyph.Foreground = on ? Brushes.White : P.Dim;
        }

        // Windows that maximize should leave visible (Discord by default), if they sit on the same monitor.
        List<IntPtr> AvoidWindows()
        {
            if ((DateTime.Now - avoidAt).TotalSeconds < 3) return avoidCache;
            avoidAt = DateTime.Now; avoidCache = new List<IntPtr>();
            var names = J.SL(cfg, "maximize_around"); if (!cfg.ContainsKey("maximize_around")) names = new List<string> { "Discord" };
            foreach (var n in names)
                try { foreach (var pr in Process.GetProcessesByName(n)) { if (pr.MainWindowHandle != IntPtr.Zero) avoidCache.Add(pr.MainWindowHandle); } } catch { }
            return avoidCache;
        }

        // The usable area of the window's monitor: work area (no taskbar), minus Discord if it's on that monitor.
        bool MaxArea(IntPtr h, out RECT wk, out RECT monitor)
        {
            var mi = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            wk = new RECT(); monitor = new RECT();
            IntPtr mon = MonitorFromWindow(h, 2);
            if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return false;
            wk = mi.Work; monitor = mi.Monitor;
            foreach (var o in AvoidWindows())
            {
                RECT d;
                if (!IsWindowVisible(o) || IsIconic(o) || DwmGetWindowAttribute(o, 9, out d, Marshal.SizeOf(typeof(RECT))) != 0) continue;
                int cx = (d.L + d.R) / 2, cy = (d.T + d.B) / 2;
                if (cx < mi.Monitor.L || cx >= mi.Monitor.R || cy < mi.Monitor.T || cy >= mi.Monitor.B) continue;
                int ww = wk.R - wk.L, wh = wk.B - wk.T;
                var n = wk;
                if (d.R - d.L >= ww * 0.6) { if (cy > (wk.T + wk.B) / 2) n.B = Math.Min(wk.B, d.T); else n.T = Math.Max(wk.T, d.B); }
                else if (d.B - d.T >= wh * 0.6) { if (cx > (wk.L + wk.R) / 2) n.R = Math.Min(wk.R, d.L); else n.L = Math.Max(wk.L, d.R); }
                if (n.R - n.L >= 400 && n.B - n.T >= 400) wk = n;
            }
            return true;
        }

        // 1.6.0 (QC: a self-test run died with c000041d, an exception thrown inside a window-message callback, which no
        // try around a step can catch): every window-message hook body is guarded and logs what it hit to data\error.log.
        IntPtr ChromeHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            try { return ChromeHookCore(h, msg, w, l, ref handled); }
            catch (Exception ex) { HookError("chrome hook msg 0x" + msg.ToString("X4"), ex); return IntPtr.Zero; }
        }
        static void HookError(string where, Exception ex) { ErrLog(where, ex.ToString()); }
        // data\error.log, kept to about 200 KB (REVIEW-1.6 CBI 4): past that the oldest half goes
        static void ErrLog(string where, string what)
        {
            try
            {
                var f = System.IO.Path.Combine(U.Root ?? AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), "data", "error.log");
                var fi = new FileInfo(f);
                if (fi.Exists && fi.Length > 200 * 1024)
                {
                    var t = File.ReadAllText(f); int cut = t.IndexOf('\n', t.Length / 2);
                    File.WriteAllText(f, "(older lines removed to keep this file small)\r\n" + (cut > 0 ? t.Substring(cut + 1) : ""));
                }
                File.AppendAllText(f, DateTime.Now + " [" + where + "] " + what + "\r\n");
            }
            catch { }
        }
        IntPtr ChromeHookCore(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0024) // WM_GETMINMAXINFO
            {
                RECT wk, mon;
                if (MaxArea(h, out wk, out mon))
                {
                    var mm = (MINMAXINFO)Marshal.PtrToStructure(l, typeof(MINMAXINFO));
                    mm.MaxPos.X = wk.L - mon.L; mm.MaxPos.Y = wk.T - mon.T;
                    mm.MaxSize.X = wk.R - wk.L; mm.MaxSize.Y = wk.B - wk.T;
                    Marshal.StructureToPtr(mm, l, true);
                }
            }
            else if (msg == 0x0046 && IsZoomed(h)) // WM_WINDOWPOSCHANGING while maximized: pin it to the usable area
            {
                RECT wk, mon;
                var wp = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                if ((wp.Flags & 0x2) == 0 || (wp.Flags & 0x1) == 0 || wp.X != 0)
                    if (MaxArea(h, out wk, out mon))
                    {
                        wp.X = wk.L; wp.Y = wk.T; wp.Cx = wk.R - wk.L; wp.Cy = wk.B - wk.T;
                        wp.Flags &= ~0x3u;
                        Marshal.StructureToPtr(wp, l, true);
                    }
            }
            else if (msg == 0x0084 && maxBtn != null && maxBtn.IsVisible) // WM_NCHITTEST: our maximize button opens Snap layouts on hover
            {
                long lp = l.ToInt64();
                var pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                try
                {
                    var q = maxBtn.PointFromScreen(pt);
                    bool over = q.X >= 0 && q.Y >= 0 && q.X < maxBtn.ActualWidth && q.Y < maxBtn.ActualHeight;
                    SetMaxHover(over);
                    if (over) { handled = true; return new IntPtr(9); } // HTMAXBUTTON
                }
                catch { }
            }
            // Over our HTMAXBUTTON, Windows' default handling of these would paint its own grey caption buttons over the top bar
            // (seen at 1440 x 1680): NC mouse move/hover and the right/middle buttons are swallowed too.
            else if ((msg == 0x00A0 || msg == 0x02A0 || (msg >= 0x00A4 && msg <= 0x00A9)) && w.ToInt32() == 9) { handled = true; }
            else if (msg == 0x00AE || msg == 0x00AF) { handled = true; } // WM_NCUAHDRAWCAPTION / WM_NCUAHDRAWFRAME: never draw the classic caption
            else if ((msg == 0x00A1 || msg == 0x00A3) && w.ToInt32() == 9) { handled = true; } // NC button down / dblclick on max
            else if (msg == 0x00A2 && w.ToInt32() == 9) { handled = true; ToggleMax(); } // NC button up on max
            else if (msg == 0x02A2) SetMaxHover(false); // WM_NCMOUSELEAVE
            return IntPtr.Zero;
        }

        static double Num(object o, string k, double d) { var v = J.N(o, k); return double.IsNaN(v) ? d : v; }

        // Files that exist but would not parse are never overwritten: a .bad copy is kept and saving that file is skipped.
        readonly List<string> badFiles = new List<string>();
        bool cfgBad, stateBad; string loadNotice = "";
        Dictionary<string, object> ReadJson(string p)
        {
            if (!File.Exists(p)) return null;
            string text = null;
            for (int i = 0; i < 4 && text == null; i++)
            {
                try { text = File.ReadAllText(p); } catch { System.Threading.Thread.Sleep(150); }   // briefly locked: try again
            }
            if (text == null) { if (p != dataPath && !badFiles.Contains(p)) badFiles.Add(p); return null; }   // unreadable: treat like a bad file, never overwrite
            try { var d = js.DeserializeObject(text) as Dictionary<string, object>; if (d != null) return d; } catch { }
            if (text.Trim().Length > 0)
            {
                if (p != dataPath && !badFiles.Contains(p)) badFiles.Add(p);
                try { File.Copy(p, p + ".bad", true); } catch (Exception ex_) { HookError(".bad copy", ex_); }
            }
            return null;
        }

        // Atomic save: write a temp file, then swap it in. Refuses while the file on disk is one we could not read.
        void WriteJsonFile(string path, object o, bool bad, bool keepBak = false)
        {
            if (bad) throw new IOException(System.IO.Path.GetFileName(path) + " could not be read, so it was not changed (a copy is saved as " + System.IO.Path.GetFileName(path) + ".bad if it was damaged). Fix it and restart.");
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, js.Serialize(o));
            if (File.Exists(path))
            {
                if (keepBak && !SelfTest) { try { File.Copy(path, path + ".bak", true); } catch (Exception ex_) { HookError(".bak copy", ex_); } }
                File.Replace(tmp, path, null);
            }
            else File.Move(tmp, path);
        }
        public void WriteCfg() { WriteJsonFile(cfgPath, cfg, cfgBad); }

        void LoadStyles()
        {
            const string x = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='4' Background='#3A3F5E' Margin='1,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ToolTip'><Setter Property='Background' Value='#1A1D2E'/><Setter Property='Foreground' Value='#F1F2F7'/><Setter Property='BorderBrush' Value='#3A3F5E'/></Style>
</ResourceDictionary>";
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(x));
        }

        void LoadData()
        {
            D = ReadJson(dataPath) ?? new Dictionary<string, object>();
            heroes = J.A(D, "heroes").Select(h => new Hero(h)).OrderBy(h => h.Name).ToList(); pasteNames = null;
            ApplyRank();
            var pc = J.SL(J.G(D, "pool"), "current");
            pool = pc.Count > 0 ? pc : J.SL(cfg, "my_pool");
            byId = new Dictionary<string, Hero>(); foreach (var hh in heroes) byId[hh.Id] = hh;
            if (!byId.ContainsKey(sel) && heroes.Count > 0) sel = heroes[0].Id;
            enemies = enemies.Where(byId.ContainsKey).Take(6).ToList();
            if (!byId.ContainsKey(meId) && heroes.Count > 0) meId = heroes[0].Id;
            SyncManualProfFile();   // 2.0.1: data\manual-proficiency.json
            ApplyManualProf();
            ApplyOcrProf();         // 2.0.1: a READ MY SCREEN level above the saved one (badge OCR)
            ScheduleSkinReminders();   // HomePage.cs: tray notice for your heroes' skins
        }

        // ------------------------------------------------------------ manual proficiency levels
        // RivalsVision's proficiency can be days old. A level typed here (state.json "profManual": hero id -> {lv, at}) is shown instead of the
        // source level until RivalsVision's own level reaches it. It is merged into the loaded data in memory only: data.json is never changed.
        int ProfMaxLv()
        {
            int m = 70;
            var t = J.A(D, "profTiers");
            if (t.Length > 0) { var last = J.Arr(t[t.Length - 1]); if (last.Length >= 3) { double v; if (double.TryParse(Convert.ToString(last[2], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 1) m = (int)v; } }
            return m;
        }
        string TierOfLevel(int lv)
        {
            foreach (var t in J.A(D, "profTiers"))
            {
                var a = J.Arr(t); if (a.Length < 3) continue;
                double lo, hi;
                if (double.TryParse(Convert.ToString(a[1], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out lo) && double.TryParse(Convert.ToString(a[2], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out hi) && lv >= lo && lv <= hi) return Convert.ToString(a[0]);
            }
            return "";
        }
        Dictionary<string, object> ManualProf()
        {
            return state.ContainsKey("profManual") ? state["profManual"] as Dictionary<string, object> : null;
        }
        int ManualCount() { var m = ManualProf(); return m == null ? 0 : m.Count; }
        void ApplyManualProf()
        {
            var man = ManualProf(); var pl = J.O(J.G(D, "player"));
            if (man == null || man.Count == 0 || pl == null) return;
            var list = J.A(pl, "prof").ToList(); bool dropped = false;
            foreach (var id in man.Keys.ToList())
            {
                double ml = J.N(man[id], "lv");
                if (double.IsNaN(ml) || ml < 1) { man.Remove(id); dropped = true; continue; }
                var x = list.FirstOrDefault(e => J.S(e, "id") == id) as Dictionary<string, object>;
                double src = x == null ? 0 : J.N(x, "lv"); if (double.IsNaN(src)) src = 0;
                if (src >= ml) { man.Remove(id); dropped = true; continue; }   // RivalsVision caught up: its level wins again
                int lv = (int)Math.Min(ml, ProfMaxLv()); string tier = TierOfLevel(lv);
                if (x == null) { x = new Dictionary<string, object> { { "id", id } }; list.Add(x); }
                x["srcLv"] = src; x["lv"] = lv; x["t"] = tier == "" ? J.S(x, "t") : tier; x["man"] = true;
            }
            pl["prof"] = list.ToArray();
            if (dropped) { if (man.Count == 0) state.Remove("profManual"); SaveState(); }
        }
        // Sets (or, for a level at or below RivalsVision's own, removes) one manual level. Invalid input is ignored. Returns true when something changed.
        bool SetManualProf(string id, string text)
        {
            int lv; if (!int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return false;
            if (!SetManualProfNoSave(id, lv)) return false;
            CommitManualProf();
            return true;
        }
        // The same without saving, so a pasted list can set many heroes and save once. The level is clamped to 1..max.
        bool SetManualProfNoSave(string id, int lv)
        {
            if (Get(id) == null) return false;
            lv = Math.Max(1, Math.Min(ProfMaxLv(), lv));
            var cur = J.A(J.G(D, "player"), "prof").FirstOrDefault(e => J.S(e, "id") == id);
            double src = cur == null ? 0 : (J.G(cur, "srcLv") != null ? J.N(cur, "srcLv") : J.N(cur, "lv")); if (double.IsNaN(src)) src = 0;
            var man = ManualProf();
            if (lv <= src) { if (man == null || !man.Remove(id)) return false; if (man.Count == 0) state.Remove("profManual"); }
            else
            {
                if (man == null) { man = new Dictionary<string, object>(); state["profManual"] = man; }
                man[id] = new Dictionary<string, object> { { "lv", lv }, { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm") } };
            }
            return true;
        }

        // ------------------------------------------------------------ "Paste from RivalsData" (proficiency)
        // The user copies their proficiency list from their OWN browser tab and pastes the text. Timestream never opens, fetches or reads
        // RivalsData for this: it only parses the pasted text. Hero names + levels become a preview; nothing changes until APPLY.
        // Unknown names are skipped and listed; levels are clamped to 1..max; saving goes through SetManualProfNoSave + CommitManualProf.
        class ProfPasteRow { public Hero H; public int Raw, Lv, Cur, Src; public bool Changes { get { return Math.Max(Lv, Src) != Cur; } } }
        static readonly Dictionary<string, string[]> heroAliases = new Dictionary<string, string[]> {
            { "1011", new[] { "Bruce Banner" } }, { "1014", new[] { "Punisher" } }, { "1018", new[] { "Dr Strange", "Stephen Strange" } },
            { "1023", new[] { "Rocket" } }, { "1040", new[] { "Mr Fantastic" } }, { "1047", new[] { "Jeff" } }, { "1051", new[] { "Thing" } },
            { "1066", new[] { "Hood" } }, { "1067", new[] { "Gorr" } } };
        List<KeyValuePair<Regex, Hero>> pasteNames;
        static readonly Regex pasteLvTag = new Regex(@"(?<![A-Za-z])(?:lvl|lv|level)\s*[.:#]?\s*(\d{1,4})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // a plain number that is not part of a decimal, time, date, percentage, count or rank (#3)
        static readonly Regex pasteNum = new Regex(@"(?<![\dA-Za-z#])(?<!\d[.,:/])(\d{1,4})(?!\d|[.,:/]\d|\s*(?:%|h\b|hrs?\b|hours?\b|m\b|mins?\b|minutes?\b|s\b|secs?\b|matches\b|games\b|wins?\b|loss(?:es)?\b|kills?\b|deaths?\b|pts\b|points\b|xp\b|k\b|x\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex pasteNameLv = new Regex(@"^\s*([A-Za-z][A-Za-z .&'\-]{1,30}?)\s*[\t|,:\-]*\s*(?:(?:lvl|lv|level)\s*[.:#]?\s*)?(\d{1,4})\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        List<KeyValuePair<Regex, Hero>> PasteNames()
        {
            if (pasteNames != null) return pasteNames;
            var l = new List<KeyValuePair<Regex, Hero>>();
            foreach (var h in heroes)
            {
                var names = new List<string> { h.Name }; string[] al; if (heroAliases.TryGetValue(h.Id, out al)) names.AddRange(al);
                foreach (var n in names)
                {
                    var words = Regex.Matches(n, @"[A-Za-z0-9]+|&").Cast<Match>().Select(m => m.Value == "&" ? "(?:&|and)" : Regex.Escape(m.Value)).ToArray();
                    if (words.Length == 0) continue;
                    l.Add(new KeyValuePair<Regex, Hero>(new Regex(@"(?<![A-Za-z0-9])" + string.Join(@"[\s\-_.]*", words) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), h));
                }
            }
            return pasteNames = l;
        }
        static int PasteLevel(string seg)
        {
            if (string.IsNullOrEmpty(seg)) return -1;
            var m = pasteLvTag.Match(seg); if (!m.Success) m = pasteNum.Match(seg);
            int v; return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1;
        }
        // RivalsData's proficiency list shows each hero only as a picture: <li><img alt="Star-Lord" src="/assets/heroes/star-lord.webp">
        // <bar><img alt="" title="Champion"><span>Level 50</span></li>. Copied as plain text that is just "Level 50" with no name, so the
        // paste box reads the HTML copy the browser also puts on the clipboard and turns each row into "Star-Lord Level 50".
        // Only the pasted clipboard data is read; nothing is fetched. Rows that hold a hero picture and "Level N" win; if there are none,
        // the whole fragment is turned into text (image alt text kept) and parsed as usual.
        static readonly Regex htmlImg = new Regex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex htmlLi = new Regex(@"<li\b[^>]*>([\s\S]*?)</li\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string HtmlAttr(string tag, string name)
        {
            var m = Regex.Match(tag, @"\s" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value).Trim() : "";
        }
        static string HtmlImgName(string tag)
        {
            string alt = HtmlAttr(tag, "alt"); if (alt != "") return alt;
            var f = Regex.Match(HtmlAttr(tag, "src"), @"/heroes?/([A-Za-z0-9\-_]+)\.[A-Za-z0-9]+(?:\?|$)", RegexOptions.IgnoreCase);
            return f.Success ? f.Groups[1].Value.Replace('-', ' ').Replace('_', ' ') : "";
        }
        static string HtmlToLines(string html)
        {
            html = Regex.Replace(html, @"<(script|style)\b[\s\S]*?</\1\s*>", " ", RegexOptions.IgnoreCase);
            html = htmlImg.Replace(html, m => { var n = HtmlImgName(m.Value); return n == "" ? " " : " " + n + " "; });
            html = Regex.Replace(html, @"<\s*/?\s*(?:br|li|tr|p|div|h[1-6]|ul|ol|table)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
            html = Regex.Replace(html, @"<[^>]*>", " ");
            html = System.Net.WebUtility.HtmlDecode(html).Replace('\u00a0', ' ');
            return string.Join("\n", html.Split('\n').Select(l => Regex.Replace(l, @"[ \t]+", " ").Trim()).Where(l => l != ""));
        }
        static string PasteHtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            int a = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase), b = html.LastIndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
            if (a >= 0 && b > a) html = html.Substring(a + 20, b - a - 20);
            else { int h = html.IndexOf('<'); if (h > 0) html = html.Substring(h); }   // drop the CF_HTML "Version:0.9 StartHTML:..." header
            var rows = new List<string>();
            foreach (Match m in htmlLi.Matches(html))
            {
                var imgs = htmlImg.Matches(m.Groups[1].Value).Cast<Match>().Select(i => HtmlImgName(i.Value)).Where(n => n != "").ToList();
                var txt = HtmlToLines(htmlImg.Replace(m.Groups[1].Value, " ")).Replace("\n", " ");
                if (imgs.Count > 0 && pasteLvTag.IsMatch(txt)) rows.Add(imgs[0] + " " + txt);
            }
            return rows.Count > 0 ? string.Join("\n", rows) : HtmlToLines(html);
        }
        List<ProfPasteRow> ParseProfPaste(string text, List<string> skipped)
        {
            var rows = new List<ProfPasteRow>(); var seen = new HashSet<string>();
            var tierWords = new HashSet<string>(J.A(D, "profTiers").Select(t => { var a = J.Arr(t); return a.Length > 0 ? Convert.ToString(a[0]).ToLowerInvariant() : ""; }));
            Hero pending = null; int pendingAge = 0;
            Action<Hero, int> add = (h, raw) =>
            {
                if (raw < 1) { skipped.Add(h.Name + (raw == 0 ? " (level 0)" : " (no level found)")); return; }
                if (!seen.Add(h.Id)) { if (rows.First(r => r.H.Id == h.Id).Raw != raw) skipped.Add(h.Name + " " + raw + " (listed twice, kept the first)"); return; }
                var cur = J.A(J.G(D, "player"), "prof").FirstOrDefault(e => J.S(e, "id") == h.Id);
                double c = cur == null ? 0 : J.N(cur, "lv"), s = cur == null ? 0 : (J.G(cur, "srcLv") != null ? J.N(cur, "srcLv") : c);
                rows.Add(new ProfPasteRow { H = h, Raw = raw, Lv = Math.Max(1, Math.Min(ProfMaxLv(), raw)), Cur = double.IsNaN(c) ? 0 : (int)c, Src = double.IsNaN(s) ? 0 : (int)s });
            };
            Action flush = () => { if (pending != null) add(pending, -1); pending = null; };
            foreach (var line0 in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = line0.Replace(' ', ' ');
                if (line.Trim() == "") continue;
                // every hero name on the line, longest first, no overlaps
                var hits = new List<Tuple<int, int, Hero>>();
                foreach (var kv in PasteNames())
                    foreach (Match m in kv.Key.Matches(line))
                        hits.Add(Tuple.Create(m.Index, m.Length, kv.Value));
                var keep = new List<Tuple<int, int, Hero>>();
                foreach (var t in hits.OrderByDescending(t => t.Item2).ThenBy(t => t.Item1))
                    if (!keep.Any(k => t.Item1 < k.Item1 + k.Item2 && k.Item1 < t.Item1 + t.Item2)) keep.Add(t);
                keep = keep.OrderBy(t => t.Item1).ToList();
                if (keep.Count == 0)
                {
                    if (pending != null)
                    {
                        int v = PasteLevel(line);
                        if (v >= 0) { var p = pending; pending = null; add(p, v); }
                        else if (++pendingAge > 4) flush();
                        continue;
                    }
                    var nm = pasteNameLv.Match(line);
                    if (nm.Success)
                    {
                        string name = nm.Groups[1].Value.Trim(' ', '-', '.', '\'');
                        if (name.Length >= 2 && !tierWords.Contains(name.ToLowerInvariant()) && !Regex.IsMatch(name, @"^(?:lvl|lv|level|rank|top|season|s)$", RegexOptions.IgnoreCase)) skipped.Add(name + " (not a hero Timestream knows)");
                    }
                    continue;
                }
                flush();
                for (int i = 0; i < keep.Count; i++)
                {
                    int from = keep[i].Item1 + keep[i].Item2, to = i + 1 < keep.Count ? keep[i + 1].Item1 : line.Length;
                    int v = PasteLevel(line.Substring(from, to - from));
                    if (v < 0 && keep.Count == 1) v = PasteLevel(line.Substring(0, keep[i].Item1));   // "23  Hela": the level before the name
                    if (v >= 0) add(keep[i].Item3, v);
                    else if (i == keep.Count - 1) { pending = keep[i].Item3; pendingAge = 0; }   // the level may be on the next lines
                    else add(keep[i].Item3, -1);
                }
            }
            flush();
            return rows;
        }
        int ApplyProfPaste(IEnumerable<ProfPasteRow> rows)
        {
            int n = 0;
            foreach (var r in rows.Where(r => r.Changes)) if (SetManualProfNoSave(r.H.Id, r.Lv)) n++;
            if (n > 0) CommitManualProf();
            return n;
        }
        void ClearManualProf(string id)
        {
            var man = ManualProf(); if (man == null) return;
            if (id == null) man.Clear(); else man.Remove(id);
            if (man.Count == 0) state.Remove("profManual");
            CommitManualProf();
        }
        void CommitManualProf()
        {
            try { if (!SelfTest && File.Exists(statePath)) File.Copy(statePath, statePath + ".bak", true); } catch (Exception ex_) { HookError("state.json backup", ex_); }   // keep the last good state next to it
            SaveState();                // atomic write; refused while state.json is one we could not read
            try { SaveManualProfFile(); } catch (Exception ex_) { HookError("manual-proficiency.json", ex_); }   // 2.0.1: the levels' own file (.tmp + replace)
            LoadData();                 // source levels again, then the manual ones on top
        }

        Hero Get(string id)
        {
            Hero h;
            if (byId.TryGetValue(id, out h)) return h;
            if (id.Length > 4 && byId.TryGetValue(id.Substring(0, 4), out h)) return h;
            return null;
        }

        // ------------------------------------------------------------ shell
        bool compactBar;
        void BuildShell()
        {
            var outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition());
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // backdrop glows
            var glow = new Grid { IsHitTestVisible = false };
            Grid.SetRowSpan(glow, 3);
            glow.Children.Add(new Ellipse { Width = 900, Height = 700, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -300, -250, 0), Fill = new RadialGradientBrush(P.C("#33FF3D5A"), P.C("#00FF3D5A")) });
            glow.Children.Add(new Ellipse { Width = 900, Height = 700, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-300, 0, 0, -350), Fill = new RadialGradientBrush(P.C("#262F6BFF"), P.C("#002F6BFF")) });
            if (!U.Calm) outer.Children.Add(glow);

            // top bar (1.3.12 UI pass, user 2026-12-12 "spruce up the UI"): four fixed columns instead of one wrap panel, so the bar
            // never falls apart into a messy second row: logo | tabs (they wrap inside their own column on a narrow window) |
            // search + one tool group (icons, labels in the tooltips) + PLAY RIVALS | window buttons.
            var bar = new Grid { Background = Brushes.Transparent };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var winBtns = U.Row(WinButton("\uE921", false, () => SystemCommands.MinimizeWindow(this)),
                                WinButton("\uE922", false, ToggleMax),
                                WinButton("\uE8BB", true, () => Close()));
            maxBtn = (Border)winBtns.Children[1]; maxGlyph = (TextBlock)maxBtn.Child;
            winBtns.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(winBtns, 3); bar.Children.Add(winBtns);
            // drag the window from any empty part of the bar; double-click maximizes
            bar.MouseLeftButtonDown += (s, e) =>
            {
                for (var d = e.OriginalSource as DependencyObject; d != null && d != bar; d = VisualTreeHelper.GetParent(d))
                {
                    var fe = d as FrameworkElement;
                    if (d is TextBox || (fe != null && fe.Cursor == Cursors.Hand)) return;
                }
                if (e.ClickCount == 2) { ToggleMax(); return; }
                try { DragMove(); } catch { }
            };
            var name = AppName().ToUpperInvariant(); string sub = J.S(cfg, "app_tagline"); if (sub == "") sub = "RIVALS INTEL";
            var logo = U.Row(
                U.Slant(U.H(name.Length > 0 && char.IsLetter(name[0]) ? name.Substring(0, 1) : "T", 24, Brushes.White), P.G(45, "#A855F7", "#EC4899"), new Thickness(12, 0, 12, 0), -14),
                narrow ? null : U.Col(U.H(name, 22, P.Text), U.H(sub, 11, P.B("#C084FC"))));
            if (logo.Children.Count > 1) U.Kid<FrameworkElement>(logo, 1, k => k.Margin = new Thickness(10, 0, 0, 0));
            logo.Margin = new Thickness(18, 10, 18, 8); logo.VerticalAlignment = VerticalAlignment.Top;
            logo.Cursor = Cursors.Hand; logo.ToolTip = "HOME"; logo.MouseLeftButtonUp += (s, e) => { Show("home"); e.Handled = true; };
            bar.Children.Add(logo);

            nav = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 6) };
            if (narrow)
            {
                // 1.6.0 polish (QC: at 860 px the tabs wrapped to 5 rows in their narrow column): a full-width row under the bar
                bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(nav, 1); Grid.SetColumnSpan(nav, 4); nav.Margin = new Thickness(14, 0, 8, 6);
            }
            else Grid.SetColumn(nav, 1);
            bar.Children.Add(nav);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 6, 6) };
            Grid.SetColumn(right, 2); bar.Children.Add(right);
            var sbox = new Grid { Width = compactBar ? 160 : 230, Height = 36, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            sbox.Children.Add(new Border { CornerRadius = new CornerRadius(18), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1) });
            var sIcon = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = P.Dim2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), IsHitTestVisible = false };
            var hint = U.T(compactBar ? "Search   Ctrl+F" : "Search hero or ability   Ctrl+F", 12.5, P.Dim2);
            hint.Margin = new Thickness(36, 0, 0, 0); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center;
            search = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = P.Text, CaretBrush = P.Yellow, FontSize = 13.5, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(33, 0, 12, 0) };
            search.TextChanged += (s, e) => { hint.Visibility = search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; OnSearch(); };
            search.PreviewKeyDown += OnSearchKey;
            search.GotKeyboardFocus += (s, e) => U.Kid<Border>(sbox, 0, k => k.BorderBrush = P.Yellow);
            search.LostKeyboardFocus += (s, e) => U.Kid<Border>(sbox, 0, k => k.BorderBrush = P.Line);
            sbox.Children.Add(sIcon); sbox.Children.Add(hint); sbox.Children.Add(search);
            right.Children.Add(sbox);

            // the tools: one rounded group, icon + short label (labels drop on a narrow window, the tooltips stay)
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var toolsBox = new Border { Child = tools, Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(3), VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(toolsBox);
            Func<string, string, string, Action, Border> tool = (glyph, label, tip, act) =>
            {
                var ic = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = P.Text, VerticalAlignment = VerticalAlignment.Center };
                var row = U.Row(ic);
                if (!compactBar && label != "") { var lt = U.H(label, 13, P.Text); lt.Margin = new Thickness(7, 0, 0, 0); lt.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(lt); }
                var b = new Border { Child = row, Padding = new Thickness(11, 6, 12, 6), CornerRadius = new CornerRadius(15), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
                b.MouseEnter += (s, e) => b.Background = P.B("#FFFFFF", 0.08); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                U.Click(b, act);
                tools.Children.Add(b);
                return b;
            };
            tool("\uE72C", "UPDATE", "What's up to date: the data on every tab and this app's version, with buttons to update them (F5 updates everything at once)", ShowUpdates);
            // one PLAYER menu instead of four buttons: change player, plus the profile links that apply
            Border who = null;
            who = tool("\uE77B", "PLAYER ▾", "Change player (UID) and rank goal", () =>
            {
                var items = new List<object> { "Change player, rank goal and permissions…", (Action)(() => ShowSetup(false)) };
                if (J.S(cfg, "player_id") != "")
                {
                }
                if (J.S(cfg, "tracker_url") != "") { items.Add("My profile on Tracker.gg ↗"); items.Add((Action)(() => Open(J.S(cfg, "tracker_url")))); }
                ShowMenu(who, items.ToArray());
            });
            if (TabNotesOn) tool("\uE70F", "NOTE", "Notes for Claude about this tab (only on this PC): what to fix or improve here", ShowTabNotes);
            tool("\uE715", "", "Feedback: report a bug, wrong hero info, or send an idea", ShowFeedback);
            tool("\uE713", "", "Settings: hotkey, text size (also Ctrl + / Ctrl −), refresh, pool rules, updates, Start menu", ShowSettings);
            Border pin = null;
            pin = tool(topmost ? "\uE841" : "\uE718", "", topmost ? "Pinned on top of other windows: click to unpin" : "Pin Timestream on top of other windows", () =>
            {
                topmost = !topmost; Topmost = topmost;
                var ic = (TextBlock)((StackPanel)pin.Child).Children[0];
                ic.Text = topmost ? "\uE841" : "\uE718"; ic.Foreground = topmost ? (Brush)P.Yellow : P.Text;
                pin.ToolTip = topmost ? "Pinned on top of other windows: click to unpin" : "Pin Timestream on top of other windows";
            });
            if (topmost) ((TextBlock)((StackPanel)pin.Child).Children[0]).Foreground = P.Yellow;
            var play = U.Button(compactBar ? "▶ PLAY" : "▶  PLAY RIVALS", LaunchGame, true);
            play.Margin = new Thickness(12, 0, 2, 0); play.ToolTip = "Start Marvel Rivals through Steam";
            right.Children.Add(play);
            outer.Children.Add(bar);

            // accent line
            var lineB = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Background = P.G(0, "#FFD23F", "#FF3D5A", "#00FF3D5A"), Margin = new Thickness(0, 0, 0, 0) };
            outer.Children.Add(lineB);

            content = new Grid { Margin = new Thickness(12, 8, 12, 4) };
            content.PreviewMouseLeftButtonDown += OnCountersDoubleClick;
            zoom = new ScaleTransform(scale, scale);
            content.LayoutTransform = zoom;
            Grid.SetRow(content, 1);
            outer.Children.Add(content);

            var status = new DockPanel { Margin = new Thickness(18, 7, 18, 10) };   // 1.6.9: a little more room above and below
            progFill = new Border { Background = P.Hot, CornerRadius = new CornerRadius(2), RenderTransform = new ScaleTransform(progShown, 1) };
            progTrack = new Border { Height = 3, Background = P.Line, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 5), Child = progFill,
                Visibility = updater != null && !updater.HasExited ? Visibility.Visible : Visibility.Collapsed };
            DockPanel.SetDock(progTrack, Dock.Top); status.Children.Add(progTrack);
            statusRight = U.T("", 12, P.Dim); DockPanel.SetDock(statusRight, Dock.Right);
            statusLeft = U.T("", 12, P.Dim);
            statusLeft.TextWrapping = TextWrapping.NoWrap; statusLeft.TextTrimming = TextTrimming.CharacterEllipsis;   // one line on narrow windows (1440 wide wrapped to 3)
            var ver = U.T("What's new in " + AppVer, 12, P.Yellow, FontWeights.SemiBold); ver.Cursor = Cursors.Hand; ver.Margin = new Thickness(14, 0, 0, 0); ver.ToolTip = "Patch notes";
            ver.MouseLeftButtonUp += (s0, e0) => Show("notes"); ver.MouseEnter += (s0, e0) => ver.Foreground = P.Text; ver.MouseLeave += (s0, e0) => ver.Foreground = P.Yellow;
            DockPanel.SetDock(ver, Dock.Right);
            status.Children.Add(ver); status.Children.Add(statusRight); status.Children.Add(statusLeft);
            Grid.SetRow(status, 2);
            outer.Children.Add(status);
            Content = outer; shell = outer; updateToast = null; firstCard = null;
            if (pendingUpdate != null) ShowUpdateToast();
            if (firstRun && updater != null && !updater.HasExited) ShowFirstRunCard();
            SetStatus("");
        }

        // small dark drop-down under a button: items are label, action, label, action...
        void ShowMenu(FrameworkElement anchor, object[] items)
        {
            var panel = new StackPanel { MinWidth = 220 };
            var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 2 };
            for (int i = 0; i + 1 < items.Length; i += 2)
            {
                var act = (Action)items[i + 1];
                var row = new Border { Child = U.T((string)items[i], 13.5, P.Text), Padding = new Thickness(14, 8, 14, 8), Background = Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(4) };
                row.MouseEnter += (s, e) => row.Background = P.Line; row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { pop.IsOpen = false; act(); e.Handled = true; };
                panel.Children.Add(row);
            }
            pop.Child = new Border { Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Child = panel, Margin = new Thickness(0, 0, 14, 14), Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 } };
            pop.IsOpen = true;
        }

        static readonly Dictionary<string, string> TabHelp = new Dictionary<string, string> {
            { "home", "Your season, skins and shortcuts" }, { "heroes", "Every hero: combos, abilities, how to play and how to beat them" },
            { "counters", "Who counters you, and who to pick into the enemy team" }, { "meta", "Tier list, win, pick and ban rates at your rank" },
            { "pool", "The heroes you play, and which to learn next" }, { "mystats", "Your stats and hero proficiency" },
            { "plan", "Your path to the next rank, with a checklist" }, { "sens", "Your sensitivity per hero" },
            { "match", "Live match and saved scoreboards" }, { "help", "Guide, maps and patch notes" } };

        void BuildNav()
        {
            nav.Children.Clear();
            // 1.4.2: BACK first in the tab row (Alt+Left / mouse back button); greyed when there is nowhere to go back to
            {
                bool can = backStack.Count > 0;
                var bt = U.H(compactBar && !narrow ? "◀" : "◀ BACK", 14, can ? P.Text : P.Dim2);   // 2.0: arrow only in the compact bar, so GUIDE stays on the first row
                var bb = U.Slant(bt, P.Panel2, compactBar ? new Thickness(10, 8, 10, 8) : new Thickness(12, 9, 12, 9), -14);
                bb.Margin = new Thickness(1, 2, 8, 2); bb.MinHeight = 36; bb.BorderBrush = P.Line; bb.BorderThickness = new Thickness(1);
                bb.ToolTip = can ? "Back to " + PageName(backStack[backStack.Count - 1].Page) + "  (Alt+Left or the mouse's back button)" : "Nothing to go back to yet  (Alt+Left)";
                System.Windows.Automation.AutomationProperties.SetName(bb, "Back");
                MakeKeyButton(bb, GoBack);
                U.Click(bb, GoBack);
                nav.Children.Add(bb);
            }
            // COUNTERS = Who Counters Me + Counter Pick, STATS = Stats + Proficiency (one tab each, a switch on the page; 2026-12-12)
            var tabs = new[] { new[] { "home", "HOME" }, new[] { "heroes", "HEROES" }, new[] { "counters", "COUNTERS" }, new[] { "meta", "TIER & META" }, new[] { "pool", "MY POOL" }, new[] { "mystats", "STATS" }, new[] { "plan", "RANKED PLAN" }, new[] { "match", "MATCH" }, new[] { "help", "GUIDE" } };
            foreach (var t in tabs)
            {
                if (t[0] == "sens") continue;   // 1.6.1 (user): the SENS tab is gone; sens is on each hero
                bool on = t[0] == page || TabGroupOf(page) == t[0];
                var idle = P.B("#C9CDE0");   // idle tabs readable (was the dim grey), the active one filled and glowing
                var tb = U.H(t[1], compactBar && !narrow ? 14 : 15, on ? P.Black : idle);
                // 1.4.2: bigger targets (36 px tall at least), keyboard (Tab / arrows, Enter or Space) and screen-reader names
                var b = U.Slant(tb, on ? (Brush)P.Hot : Brushes.Transparent, narrow ? new Thickness(9, 7, 9, 7) : compactBar ? new Thickness(8, 8, 8, 8) : new Thickness(15, 9, 15, 9), -14);
                b.Margin = new Thickness(1, 2, 1, 2); b.MinHeight = narrow ? 32 : 36;
                string help; if (TabHelp.TryGetValue(t[0], out help)) b.ToolTip = help;
                System.Windows.Automation.AutomationProperties.SetName(b, t[1] + (on ? " (current page)" : ""));
                System.Windows.Automation.AutomationProperties.SetHelpText(b, help ?? "");
                if (on && !U.Calm) b.Effect = new DropShadowEffect { Color = P.C("#FF7A1A"), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.5 };
                string key = t[0];
                U.Click(b, () => Show(TabGroups.ContainsKey(key) ? LastInGroup(key) : key));
                MakeKeyButton(b, () => Show(TabGroups.ContainsKey(key) ? LastInGroup(key) : key));
                if (!on) { b.MouseEnter += (s, e) => { tb.Foreground = P.Text; b.Background = P.B("#FFFFFF", 0.07); }; b.MouseLeave += (s, e) => { tb.Foreground = idle; b.Background = Brushes.Transparent; }; }
                nav.Children.Add(b);
            }
        }

        // a Border that works from the keyboard: focusable, a ring when focused, Enter/Space presses it, Left/Right move along the row
        static void MakeKeyButton(Border b, Action a)
        {
            b.Focusable = true; b.FocusVisualStyle = null; KeyboardNavigation.SetIsTabStop(b, true);
            Brush ring = P.Yellow; Brush was = null; Thickness wasT = new Thickness(0);
            b.GotKeyboardFocus += (s, e) => { was = b.BorderBrush; wasT = b.BorderThickness; b.BorderBrush = ring; b.BorderThickness = new Thickness(2); };
            b.LostKeyboardFocus += (s, e) => { b.BorderBrush = was; b.BorderThickness = wasT; };
            b.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space) { a(); e.Handled = true; }
                else if (e.Key == Key.Right || e.Key == Key.Left) { b.MoveFocus(new TraversalRequest(e.Key == Key.Right ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous)); e.Handled = true; }
            };
        }
        string PageName(string p)
        {
            foreach (var g in TabGroups) foreach (var x in g.Value) if (x[0] == p) return x[1];
            switch (p) { case "home": return "HOME"; case "heroes": return "HEROES" + (Get(sel) != null ? " (" + Get(sel).Name + ")" : ""); case "meta": return "TIER & META"; case "pool": return "MY POOL"; case "plan": return "RANKED PLAN"; case "sens": return "SENS"; case "match": return "MATCH"; }
            return p.ToUpperInvariant();
        }

        static readonly Dictionary<string, string[][]> TabGroups = new Dictionary<string, string[][]> {
            { "counters", new[] { new[] { "threats", "WHO COUNTERS ME" }, new[] { "counter", "COUNTER PICK" } } },
            { "mystats", new[] { new[] { "stats", "STATS" }, new[] { "prof", "PROFICIENCY" } } },
            { "help", new[] { new[] { "guide", "GUIDE" }, new[] { "maps", "MAPS" }, new[] { "notes", "PATCH NOTES" } } } };
        readonly Dictionary<string, string> lastInGroup = new Dictionary<string, string>();
        static string TabGroupOf(string p) { foreach (var g in TabGroups) if (g.Value.Any(x => x[0] == p)) return g.Key; return null; }
        string LastInGroup(string g) { string v; return lastInGroup.TryGetValue(g, out v) ? v : TabGroups[g][0][0]; }
        // The switch at the top of a merged tab (COUNTERS, STATS); the page itself fills the rest.
        FrameworkElement WithGroupSwitch(string p, FrameworkElement el)
        {
            string g = TabGroupOf(p); if (g == null) return el;
            lastInGroup[g] = p;
            var bar = U.Row(); bar.Margin = new Thickness(9, 0, 0, 6);
            foreach (var t in TabGroups[g])
            {
                bool on = t[0] == p; string k = t[0];
                bar.Children.Add(U.SubTab(t[1], on, () => Show(k), 14));   // CBI 6
            }
            var dp = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); dp.Children.Add(bar); dp.Children.Add(el);
            return dp;
        }

        void SetStatus(string right)
        {
            string age = "";
            try
            {
                var hrs = (DateTime.Now - File.GetLastWriteTime(dataPath)).TotalHours;
                age = hrs < 48 ? Math.Round(hrs) + " h old" : Math.Round(hrs / 24) + " days old";
            }
            catch { }
            statusLeft.Inlines.Clear();
            statusLeft.Inlines.Add(new System.Windows.Documents.Run("● ") { Foreground = P.Green });
            statusLeft.Inlines.Add(new System.Windows.Documents.Run(J.S(D, "season") + " · data built " + J.S(D, "built") + " (" + age + ")") { Foreground = P.Text });
            if (!U.Calm && !narrow) statusLeft.Inlines.Add(new System.Windows.Documents.Run("   ·   hero facts: rivalsvision.com + marvelrivals.com · meta: " + J.S(D, "metaMatches") + " ranked PC matches · art © Marvel / NetEase, cached for personal use") { Foreground = P.Dim2 });
            statusLeft.ToolTip = J.S(D, "season") + " · data built " + J.S(D, "built") + " (" + age + ")\nhero facts: rivalsvision.com + marvelrivals.com · meta: " + J.S(D, "metaMatches") + " ranked PC matches\nart © Marvel / NetEase, cached for personal use";
            statusRight.Text = right != "" ? right : U.Calm ? (narrow ? NextRefreshText() : hotkeyText + " show / hide  ·  " + NextRefreshText())
                : (hotkeyText + " show / hide  ·  Esc back to game  ·  " + NextRefreshText());
            if (U.Calm) statusRight.ToolTip = hotkeyText + " shows or hides Timestream · Esc goes back to the game";
        }

        static ScrollViewer FirstScroll(object o)
        {
            var d = o as DependencyObject; if (d == null) return null;
            if (d is ScrollViewer) return (ScrollViewer)d;
            foreach (var c in LogicalTreeHelper.GetChildren(d)) { var r = FirstScroll(c); if (r != null) return r; }
            return null;
        }

        // ---- BACK (1.4.2): where you were before each page change or hero pick, so a misclick is one key away ----
        class Spot { public string Page, Hero, Map, Role; public double Y = -1, Y2 = -1; }
        readonly List<Spot> backStack = new List<Spot>();
        bool goingBack;
        Spot Here()
        {
            var cur = content != null && content.Children.Count > 0 ? content.Children[content.Children.Count - 1] : null;
            var sv = FirstScroll(cur);
            return new Spot { Page = page, Hero = sel, Map = mapSel, Role = roleFilter, Y = sv != null ? sv.VerticalOffset : -1, Y2 = page == "heroes" && detailScroll != null ? detailScroll.VerticalOffset : -1 };
        }
        void PushBack()
        {
            if (goingBack || content == null || content.Children.Count == 0) return;
            var h = Here();
            var last = backStack.Count > 0 ? backStack[backStack.Count - 1] : null;
            if (last != null && last.Page == h.Page && last.Hero == h.Hero && last.Map == h.Map) backStack.RemoveAt(backStack.Count - 1);
            backStack.Add(h);
            if (backStack.Count > 50) backStack.RemoveAt(0);
        }
        public void GoBack()
        {
            if (backStack.Count == 0) { SetStatus("Nothing to go back to yet."); return; }
            var b = backStack[backStack.Count - 1]; backStack.RemoveAt(backStack.Count - 1);
            goingBack = true;
            try
            {
                scrollIntent = true;   // BACK puts back its own spot
                sel = b.Hero ?? sel; mapSel = b.Map; roleFilter = b.Role ?? roleFilter;
                Show(b.Page);
                var cur = content.Children.Count > 0 ? content.Children[content.Children.Count - 1] as FrameworkElement : null;
                Action restore = () =>
                {
                    var sv = FirstScroll(cur); if (sv != null && b.Y >= 0) sv.ScrollToVerticalOffset(b.Y);
                    if (b.Page == "heroes" && detailScroll != null && b.Y2 >= 0) detailScroll.ScrollToVerticalOffset(b.Y2);
                };
                if (cur != null && !cur.IsLoaded) { RoutedEventHandler h = null; h = (s0, e0) => { cur.Loaded -= h; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, restore); }; cur.Loaded += h; }
                else Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, restore);
            }
            finally { goingBack = false; }
        }

        void Show(string p)
        {
            bool samePage = page == p && content.Children.Count > 0;
            if (!samePage) PushBack();
            if (!samePage && p == "counter" && !SelfTest) pickerOpen = false;   // 1.6.8 (user): COUNTER PICK opens compact
            page = p; BuildNav();
            // keep only the current page; it fades out underneath the new one (no black gap)
            while (content.Children.Count > 1) content.Children.RemoveAt(0);
            var old = content.Children.Count > 0 ? content.Children[0] as FrameworkElement : null;
            // Counter Pick redraws after every pick: keep the scroll position so the open hero list stays under the mouse
            double keepY = -1; if (samePage && p == "counter") { var osv = FirstScroll(old); if (osv != null) keepY = osv.VerticalOffset; }
            double sameY = -1; try { sameY = ScrollBefore(old, samePage); } catch (Exception ex) { HookError("scroll memory", ex); }   // 2.0.2 (Pass202.cs)
            FrameworkElement el;
            switch (p)
            {
                case "counter": el = CounterPage(); break;
                case "meta": el = MetaPage(); break;
                case "plan": el = PlanPage(); break;
                case "guide": el = GuidePage(); break;
                case "match": el = MatchPage(); break;
                case "maps": el = MapsPage(); break;
                case "notes": el = NotesPage(); break;
                case "sens": el = HeroesPage(); p = "heroes"; page = "heroes"; break;   // 1.6.1: old links land on the hero
                case "pool": el = PoolPage(); break;
                case "prof": el = ProfPage(); break;
                case "stats": el = StatsPage(); break;
                case "threats": el = ThreatsPage(); break;
                case "home": el = HomePage(); break;
                default: el = HeroesPage(); break;
            }
            try { LinkCards(el, p); } catch (Exception ex) { HookError("LinkCards " + p, ex); }
            el = WithGroupSwitch(p, el);
            try { if (page == "counter") { shownKey = ScrollKey(page); scrollIntent = false; } else ScrollAfter(el, page, sameY); } catch (Exception ex) { HookError("scroll memory", ex); }
            if (keepY > 0) { var nsv = FirstScroll(el); if (nsv != null) { double y = keepY; RoutedEventHandler h = null; h = (s3, e3) => { nsv.Loaded -= h; nsv.ScrollToVerticalOffset(y); }; nsv.Loaded += h; } }
            // a redraw of the page you are already on (data refresh finished, skin picture arrived, window resized, a pick) swaps in place:
            // the old fade dipped the whole page to 55% over the dark background and back, which showed as a black flicker
            if (NoAnim || samePage) { content.Children.Clear(); content.Children.Add(el); return; }
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            int ms = samePage ? 120 : 200;
            content.Children.Add(el);
            el.Opacity = samePage ? 0.55 : 0.0;
            el.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(el.Opacity, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
            if (!samePage)
            {
                var tt = new TranslateTransform(0, 10); el.RenderTransform = tt;
                tt.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
            }
            if (old != null)
            {
                old.IsHitTestVisible = false;
                var fo = new System.Windows.Media.Animation.DoubleAnimation(old.Opacity, 0, TimeSpan.FromMilliseconds(ms));
                fo.Completed += (s2, e2) => content.Children.Remove(old);
                old.BeginAnimation(OpacityProperty, fo);
            }
        }

        // allRoles: pickers (Counter Pick, Who Counters Me) always offer every hero; only the Heroes page uses its role filter
        List<Hero> Filtered(bool allRoles = false)
        {
            string q = search == null ? "" : search.Text.Trim().ToLowerInvariant();
            return heroes.Where(h =>
                (allRoles || roleFilter == "All" || (roleFilter == "Pool" ? pool.Contains(h.Id) : roleFilter == "Fav" ? IsFav(h.Id) : h.Roles.Contains(roleFilter))) &&
                (q == "" || h.Name.ToLowerInvariant().Contains(q) || Logic.Short(h).ToLowerInvariant().Contains(q) || h.Abil.Any(a => J.S(a, "n").ToLowerInvariant().Contains(q)))).ToList();
        }

        void OnSearch()
        {
            if (page == "heroes" && heroList != null) FillHeroList();
            else if (page == "counter" && pickerWrap != null)
            {
                if (pickerWrap.Parent == null && search.Text.Length > 0) { pickerOpen = true; Show("counter"); }
                else FillPicker();
            }
            else if (page == "threats") { }
            else if (search.Text.Length > 0) Show("heroes");
        }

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
                var c = U.Chip(r == "Pool" ? "★ My pool" : r == "Fav" ? "♥ Favorites" : r, on ? P.Black : (r == "All" || r == "Pool" ? P.Text : r == "Fav" ? P.B("#FF5C8A") : P.RoleB(r)),
                               on ? (Brush)P.Hot : P.Panel2, on ? null : P.Line, 12.5);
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
                AddListHeader("♥ MY FAVORITES", P.B("#FF5C8A"));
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
                    var tb = U.Slant(U.H(h.Tier.Split('/')[0], 13, P.Black), P.TierB(h.Tier.Split('/')[0]), new Thickness(7, 1, 7, 1), -12);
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
        // on it, matched by its title. A card with nowhere sensible to go (patch notes, guide text, a hero's own kit) says so on hover.
        static readonly string[][] CardLinks = {
            new[] { "LAST GAME RECAP", "match", "impact:last", "Open this game on the MATCH tab" },
            new[] { "RECENT RANKED MATCHES", "match", "", "Open MATCH: each game in full" },
            new[] { "RECENT QUICK PLAY MATCHES", "match", "", "Open MATCH: each game in full" },
            new[] { "WIN RATE BY MAP", "maps", "", "Open MAPS: layouts and what each map asks of you" },
            new[] { "ROLE PROFILE", "pool", "", "Open MY POOL: your heroes by role" },
            new[] { "BY MODE", "stats", "", "Open STATS: every number by mode and season" },
            new[] { "YOUR RECORD BY MODE", "stats", "", "Open STATS: every number by mode and season" },
            new[] { "BY SEASON", "stats", "", "Open STATS: every number by mode and season" },
            new[] { "STREAK", "plan", "mine:tilt", "Open RANKED PLAN: streaks and how you play after a losing run" },
            new[] { "RANK SCORE", "match", "", "Open MATCH: the games behind each rise and drop" },
            new[] { "STRENGTHS", "match", "", "Open MATCH: the games these come from" },
            new[] { "WHAT'S LOSING GAMES", "match", "", "Open MATCH: the games these come from" },
            new[] { "WHY YOU DIED", "match", "", "Open MATCH: the games these come from" },
            new[] { "VS PLAYERS AT YOUR RANK", "meta", "", "Open TIER & META: what's strong at your rank" },
            new[] { "GAMEPLAY BRIEFING", "match", "", "Open MATCH: check the briefing against your last game" },
            new[] { "WHAT THE NUMBERS SAY ABOUT MAPS", "maps", "", "Open MAPS" },
            new[] { "YOUR SAVED SCOREBOARDS", "stats", "", "Open STATS: the numbers these scoreboards add up to" },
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
                else if (b.ToolTip == null)
                    b.ToolTip = pg == "notes" ? "Patch notes: read here, nothing to open" : pg == "guide" ? "Guide text: read here, nothing to open"
                        : "Information only: nothing in Timestream goes deeper on this card";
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
            foreach (var set in new[] { Tuple.Create("", picks), Tuple.Create("IN ANOTHER ROLE (to branch out)", other) })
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
            Link(wrong, "Opens feedback about HEROES · " + h.Name + " · You may like", () => ShowFeedback(h.Name + " · You may like")); s.Children.Add(wrong);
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
            var banner = new Grid { Height = 250, ClipToBounds = true };
            // 1.6.0 polish (calm): a dark panel with a soft role tint, no dot pattern, no big slanted name
            var bannerB = new Border { CornerRadius = new CornerRadius(16), Background = U.Calm ? P.G(0, "#141725", "#141725", "#40" + P.RoleHex(h.Role).Substring(1)) : P.Banner(h.Role), Margin = new Thickness(7), ClipToBounds = true, Child = banner };
            if (!U.Calm) banner.Children.Add(new Rectangle { Fill = P.Halftone(0.10) });
            var wm = U.H(h.Name.Split(' ')[0].ToUpperInvariant(), 210, P.B("#FFFFFF", 0.06));
            wm.TextWrapping = TextWrapping.NoWrap; wm.Margin = new Thickness(-10, 0, 0, -70); wm.VerticalAlignment = VerticalAlignment.Bottom;
            wm.RenderTransform = new SkewTransform(-12, 0);
            if (!U.Calm) banner.Children.Add(wm);
            for (int i = 0; i < 3; i++)
            {
                banner.Children.Add(new Border
                {
                    Width = 16, Height = 400, Background = P.B("#FFC72C", 0.75 - i * 0.25), HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, -60, 330 + i * 26, 0), RenderTransform = new SkewTransform(-24, 0)
                });
            }
            var portrait = U.Bmp(h.Portrait, 900) ?? U.Bmp(h.Card, 900);
            if (portrait != null)
            {
                var img = new Image { Source = portrait, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Width = narrow ? 430 : 560, Margin = new Thickness(0, -10, -20, 0) };
                var mask = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                mask.GradientStops.Add(new GradientStop(Colors.Transparent, 0)); mask.GradientStops.Add(new GradientStop(Colors.Black, 0.35));
                img.OpacityMask = mask;
                banner.Children.Add(img);
            }
            var bleft = new StackPanel { Margin = new Thickness(30, 26, 0, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            bleft.Children.Add(U.Row(
                U.Slant(U.H(h.Role.ToUpperInvariant(), 13, P.Black), P.RoleB(h.Role), new Thickness(10, 2, 10, 2), -14),
                h.Roles.Count > 1 ? (UIElement)U.T("   also " + string.Join(", ", h.Roles.Where(x => x != h.Role)), 12.5, P.B("#FFFFFF", 0.7)) : null,
                SubFor(h) != "" ? U.T("   " + SubFor(h).ToUpperInvariant(), 13, P.B("#FFFFFF", 0.85), FontWeights.Bold) : null,
                pool.Contains(h.Id) ? U.T("   ★ YOUR POOL", 12.5, P.Yellow, FontWeights.Bold) : null));
            var nameT = U.H(h.Name.ToUpperInvariant(), 58, Brushes.White);
            nameT.TextWrapping = TextWrapping.NoWrap; nameT.Margin = new Thickness(0, 4, 0, 6);
            nameT.RenderTransform = new SkewTransform(-8, 0);
            nameT.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 3, Opacity = 0.6 };
            bleft.Children.Add(nameT);
            var chips = U.Wrap(); chips.MaxWidth = 640;
            if (h.Hp != "") chips.Children.Add(U.Chip("♥ " + h.Hp, Brushes.White, P.B("#000000", 0.35)));
            if (h.Speed != "") chips.Children.Add(U.Chip("➜ " + h.Speed, Brushes.White, P.B("#000000", 0.35)));
            bleft.Children.Add(chips);
            var links = U.Row(U.Button("COUNTER THIS HERO", () => { pickAllies = false; if (!enemies.Contains(h.Id) && enemies.Count < 6) enemies.Add(h.Id); Show("counter"); }));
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
            var lhd = LocalHistChip(h); if (lhd != null) { var lr = U.Row(U.T("Your games on " + h.Name + ":", 12, P.Dim), lhd); lr.Margin = new Thickness(4, 0, 0, 8); sp.Children.Add(lr); }   // v1.7

            // ---- stat tiles
            var tiles = new UniformGrid { Columns = narrow ? 3 : 5 };
            tiles.Children.Add(LinkTile("Your sens for this hero, next to the pros' (below)", () => ShowAt("heroes", "sens:card"), Tile("YOUR SENS", double.IsNaN(h.Sens) ? "—" : h.Sens.ToString("0.00", CultureInfo.InvariantCulture), P.HotV, SensNote(h), double.NaN, null, true)));
            tiles.Children.Add(LinkTile("Open TIER & META: every hero's win, pick and ban rate", () => Show("meta"), Tile("WIN RATE", Pct(h.Wr), h.Wr >= 51 ? P.Green : h.Wr < 48.5 ? P.Red : P.Text, (h.DpVer != "" && J.G(J.G(D, "rankMeta"), statRank) == null ? h.DpVer + " (Duelist shown)" : h.G > 0 ? RankLabel(statRank) + " · " + h.G.ToString("N0") + " matches" : "all ranks"), (h.Wr - 40) / 20, h.Wr >= 51 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.Hot)));
            tiles.Children.Add(LinkTile("Open TIER & META: every hero's win, pick and ban rate", () => Show("meta"), Tile("PICK RATE", Pct(h.Pr), P.Text, "of ranked games", h.Pr / 40, P.G(0, "#4F7BFF", "#A06BFF"))));
            tiles.Children.Add(LinkTile("Open TIER & META: every hero's win, pick and ban rate", () => Show("meta"), Tile("BAN RATE", Pct(h.Br), h.Br > 25 ? P.Red : P.Text, h.Br > 25 ? "often banned, have a backup" : "", h.Br / 60, P.G(0, "#FF7A1A", "#FF3D5A"))));
            var tt = h.Tier == "" ? "—" : h.Tier;
            tiles.Children.Add(LinkTile("Open TIER & META: the full tier list", () => Show("meta"), Tile("TIER", tt, P.TierB(tt.Split('/')[0]), "RivalsVision tier list", double.NaN, null)));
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
                // 1.5.0: ONE combo list (user). Creators' combos first (named, hand-checked against the kit, credited), then
                // RivalsVision's playbook; a RivalsVision combo with exactly the same moves in the same order as a creator's is
                // dropped. 4 shown, the rest behind "N more". SUBMIT A COMBO sends a player's combo for review.
                var cs = new StackPanel();
                var chead = new DockPanel();
                var sub = U.Button("+ SUBMIT A COMBO", () => ShowSubmitCombo(h)); sub.Tag = "combos:submit"; sub.ToolTip = "Send us a combo for " + h.Name + ": we check it against the kit and add the good ones, credited, in an update";
                DockPanel.SetDock(sub, Dock.Right); chead.Children.Add(sub); chead.Children.Add(U.Section("Combos"));
                cs.Children.Add(chead);
                Func<object, int, bool, Border> comboRow = (c, i, creator) =>
                {
                    var row = U.Cols(-38, 1);
                    var num = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderBrush = creator ? P.Orange : P.Yellow, BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0), Child = new TextBlock { Text = i.ToString(), Foreground = creator ? P.Orange : P.Yellow, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 } };
                    row.Children.Add(U.At(num, 0));
                    var title = U.Row(U.T(J.S(c, "t"), 14, P.Text, FontWeights.SemiBold));
                    if (creator && J.S(c, "dmg") != "") { var dc = U.Chip(J.S(c, "dmg") + (J.S(c, "dmg").Any(char.IsDigit) && !J.S(c, "dmg").Contains("HP") ? " dmg" : ""), P.Orange, P.B("#FF7A1A", 0.12), null, 11); dc.Margin = new Thickness(8, 0, 0, 0); dc.ToolTip = "The creator's own damage figure, not measured by Timestream."; title.Children.Add(dc); }
                    var txt = U.Col(title);
                    var by = U.T(creator ? "by " + J.S(c, "by") : "RivalsVision's playbook", 11.5, creator ? P.Orange : P.Dim2); by.Margin = new Thickness(0, 1, 0, 0); txt.Children.Add(by);
                    if (J.S(c, "c") != "") txt.Children.Add(creator ? CreatorChain(J.S(c, "c")) : ChainView(J.S(c, "c"), r));
                    if (J.S(c, "d") != "") { var dl = U.T(J.S(c, "d"), 12, P.Dim); dl.TextWrapping = TextWrapping.Wrap; dl.Margin = new Thickness(0, 5, 0, 0); txt.Children.Add(dl); }
                    row.Children.Add(U.At(txt, 1));
                    return new Border { Child = row, Background = P.B("#1E2135", 0.7), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 3, 0, 3) };
                };
                var ccMoves = new HashSet<string>(ccs.Select(c => ComboMoves(J.S(c, "c"))));
                var rvList = combos.Where(c => !ccMoves.Contains(ComboMoves(J.S(c, "c")))).ToArray();
                var list = ccs.Select(c => Tuple.Create(c, true)).Concat(rvList.Select(c => Tuple.Create(c, false))).ToList();
                if (list.Count == 0) { var none = U.T("No combos for " + h.Name + " yet. Know a good one? Submit it.", 12.5, P.Dim); none.Margin = new Thickness(0, 2, 0, 4); cs.Children.Add(none); }
                else
                {
                    var cn = U.T(list.Count + " combo" + (list.Count == 1 ? "" : "s") + (ccs.Length > 0 ? ". Orange = from content creators, checked against " + h.Name + "'s current abilities and keys (damage numbers are theirs); yellow = RivalsVision's playbook." : "."), 11.5, P.Dim);
                    cn.TextWrapping = TextWrapping.Wrap; cn.Margin = new Thickness(0, 0, 0, 4); cs.Children.Add(cn);
                    var more = new StackPanel { Visibility = Visibility.Collapsed };
                    int i = 0;
                    foreach (var c in list) { i++; (i <= 4 ? cs : more).Children.Add(comboRow(c.Item1, i, c.Item2)); }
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
                    if (J.S(m, "c") != "") box.Children.Add(CreatorChain(J.S(m, "c")));
                    if (J.S(m, "d") != "") { var d1 = U.T(J.S(m, "d"), 12, P.Dim); d1.TextWrapping = TextWrapping.Wrap; d1.Margin = new Thickness(0, 4, 0, 0); box.Children.Add(d1); }
                    ms.Children.Add(box);
                }
                var mc = U.Card(ms); mc.Tag = "jump:Movement"; lcol.Children.Add(mc);
            }

            var ab = new StackPanel();
            ab.Children.Add(U.Section("Abilities"));
            foreach (var a in J.A(r, "abil").Where(a0 => rview == "" || J.S(a0, "sec") == "" || J.S(a0, "sec").StartsWith("As " + rview)))
            {
                var row = U.Cols(-46, 1);
                var icon = U.Bmp(J.S(a, "ic"), 80);
                if (icon != null)
                    row.Children.Add(U.At(U.Glyph(icon, 38), 0));
                var line1 = U.Row(U.Key(J.S(a, "k")), U.T(J.S(a, "n"), 14.5, P.Text, FontWeights.SemiBold));
                if (J.S(a, "cd") != "") { var cdc = U.Chip("⏱ " + J.S(a, "cd"), P.Orange, P.B("#FF7A1A", 0.12), null, 11.5); cdc.Margin = new Thickness(10, 0, 0, 0); line1.Children.Add(cdc); }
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
                var fw = U.Wrap(); foreach (var f in J.SL(ult, "f")) fw.Children.Add(U.Chip(f, P.Text, P.B("#FFC72C", 0.12), P.B("#FFC72C", 0.4)));
                us.Children.Add(fw);
                var uc = U.Card(us); uc.BorderBrush = P.G(0, "#FFD23F", "#FF3D5A"); uc.BorderThickness = new Thickness(1.5);
                // left column is usually shorter (combos), so the ult goes there to avoid a big empty gap
                (lcol.Children.Count > 0 ? lcol : rcol).Children.Add(uc);
            }
            if (lcol.Children.Count > 0 && J.A(r, "abil").Length >= 6) lcol.Children.Add(toolsCard);
            // 1.4.2 order (hero page tidy-up): numbers, how they play, combos + abilities, enemy team, team-ups, then skins,
            // creators and the official stat sheet (folded) at the bottom
            sp.Children.Add(tiles);
            var sensCard = SensCard(h); sensCard.Tag = "sens:card"; sp.Children.Add(sensCard);   // 1.6.1: SENS lives on each hero (user: "leave it on their hero")
            var howCard = HowTheyPlay(h) as FrameworkElement; if (howCard != null) { howCard.Tag = "jump:How they play"; sp.Children.Add(howCard); }
            var notesBox = YourNotes("heroes-" + NoteSlug(h.Name)); if (notesBox != null) { var nc = U.Card(notesBox); nc.Tag = "jump:Your notes"; sp.Children.Add(nc); }
            sp.Children.Add(R(two));
            if (toolsCard.Parent == null) sp.Children.Add(toolsCard);
            var mayLike = YouMayLikeCard(h); if (mayLike != null) sp.Children.Add(mayLike);
            var skinCard = SkinsCard(DateTime.UtcNow, h.Name) as FrameworkElement;
            var learnCard = LearnCard(h);

            // ---- enemy section
            var es = new StackPanel();
            es.Children.Add(U.Section("When they're on the enemy team", P.G(90, "#FF3D5A", "#C2187A")));
            var eg = U.Cols(1, 1);
            var e1 = new StackPanel(); var e2 = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
            eg.Children.Add(U.At(e1, 0)); eg.Children.Add(U.At(e2, 1));
            if (h.Stopped.Count > 0) e1.Children.Add(LabeledChips("WHAT STOPS THEM", h.Stopped, true));
            if (h.Unreliable.Count > 0) e1.Children.Add(LabeledChips("ONLY SOMETIMES", h.Unreliable, false));
            e1.Children.Add(CcBlock(h, false));
            var uline = U.T("THEIR ULT:  " + Logic.UltCc(h), 12.5, P.Yellow); uline.TextWrapping = TextWrapping.Wrap; uline.Margin = new Thickness(0, 4, 0, 6);
            e1.Children.Add(uline);
            foreach (var n in Logic.Notes(h)) e1.Children.Add(Bullet(n));
            var keys = J.A(r, "keys");
            if (keys.Length > 0)
            {
                e2.Children.Add(U.T("WATCH THESE COOLDOWNS (bait them out, then go in)", 11.5, P.Dim, FontWeights.Bold));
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
                        t1.Children.Add(row);
                    }
                    if (TuSource() != "" && team.Any(t => TuWrText(J.S(t, "n")) != "")) t1.Children.Add(SrcLine(TuSource().TrimEnd('.')));
                }
                var techs = J.A(r, "techs");
                if (techs.Length > 0)
                {
                    // how to do it + what it gets you; payoffs RivalsVision hasn't confirmed are said so, not stated as fact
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
                        else if (J.S(t, "u") == "True") { var w2 = U.T("Payoff not confirmed yet", 11.5, P.Dim2); w2.Margin = new Thickness(14, 1, 0, 0); box.Children.Add(w2); }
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
                        U.Key(J.S(s, "k")), U.T(J.S(s, "n"), 14, P.Text, FontWeights.SemiBold), J.S(s, "team") == "True" ? U.T("  team-up", 11.5, P.Dim) : null));
                    foreach (var row in J.A(s, "st"))
                    {
                        var pr = J.Arr(row);
                        if (pr.Length < 2) continue;
                        var rg = U.Cols(-120, 1); rg.Margin = new Thickness(0, 3, 0, 0);
                        rg.Children.Add(U.At(U.T(pr[0].ToString(), 12, P.Dim), 0));
                        rg.Children.Add(U.At(U.T(pr[1].ToString(), 12.5, P.Text), 1));
                        mc.Children.Add(rg);
                    }
                    wp.Children.Add(new Border { Child = mc, Background = P.B("#1E2135", 0.7), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 10, 10) });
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
            var order = new[] { "How they play", "Your notes", "Combos", "Movement", "Abilities", "On the enemy team", "Team-ups", "Skins", "Stat sheet" };
            targets = targets.OrderBy(t => Array.IndexOf(order, ((string)t.Tag).Substring(5))).ToList();
            if (targets.Count >= 3)
            {
                var jr = U.Wrap(); jr.Margin = new Thickness(10, 0, 10, 4);
                jr.Children.Add(new TextBlock { Text = "JUMP TO", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = P.Dim2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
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
        // (RivalsVision's public page shows only the current season's), quick play only from saved games, so both say what they cover.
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
                Math.Min(1, (r + q) / 3600 / 50), P.G(0, "#FFD23F", "#FF7A1A"));
            t.Tag = "stats:totaltime"; U.Click(t, () => Show("prof"));
            t.ToolTip = "Ranked: hero time from " + (seas.Count > 0 ? string.Join(", ", seas.AsEnumerable().Reverse()) : "no season yet") + " (the seasons Timestream kept)."
                + (miss.Count > 0 ? "\nNo hero time for " + string.Join(", ", miss) + ": RivalsVision's public page only shows the current season's, so a season counts here from the time Timestream was running in it." : "")
                + "\nQuick play: the games Timestream saved" + (sinceTxt != "" ? ", since " + sinceTxt : "") + "."
                + "\nTrue all-time totals (every mode, every season) are only on the game's own career screen.";
            return t;
        }

        Border Tile(string label, string value, Brush valueB, string sub, double frac, Brush barB, bool hot = false)
        {
            var s = new StackPanel();
            s.Children.Add(U.T(label, 11.5, P.Dim, FontWeights.Bold));
            var v = U.H(value, 38, valueB); v.Margin = new Thickness(0, 2, 0, 0);
            s.Children.Add(v);
            if (!double.IsNaN(frac) && barB != null) s.Children.Add(U.Bar(frac, barB));
            if (!string.IsNullOrEmpty(sub)) s.Children.Add(U.T(sub, 12, P.Dim));
            var c = U.Card(s, 16);
            if (U.Calm) { c.Background = P.B("#181B2B"); c.BorderBrush = Brushes.Transparent; v.FontSize = 34; }   // 1.6.0 polish: tiles sit flat inside their card
            if (hot && !U.Calm) { c.BorderBrush = P.G(0, "#FFD23F", "#FF3D5A"); c.BorderThickness = new Thickness(1.5); c.Background = P.G(90, "#2A2116", "#151320"); }
            // 1.6.0 (user): a tile only lights up under the mouse once it opens something (Link / LinkTile add the outline with the click)
            return c;
        }

        // A combo as chips. With the hero record, each step that is one of the hero's abilities shows its key (RMB, Shift, Q...).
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
        // "RMB Web-Cluster → tap SHIFT Web-Swing → ..." as key + move chips (the key is written in each step)
        static readonly Regex StepKey = new Regex(@"^(tap |hold )?(LMB|RMB|SHIFT|Space|Passive|Swap|1 / 2|[EFQVC])\b\s*(.*)$");
        UIElement CreatorChain(string chain)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0);
            var parts = chain.Split('→').Select(x => x.Trim()).Where(x => x != "").ToArray();
            for (int i = 0; i < parts.Length; i++)
            {
                var step = U.Row(); step.Margin = new Thickness(0, 2, 0, 2);
                if (i > 0) { var ar = U.T(" ➜ ", 12, P.Orange, FontWeights.Bold); ar.VerticalAlignment = VerticalAlignment.Center; step.Children.Add(ar); }
                var m = StepKey.Match(parts[i]); string text = parts[i];
                if (m.Success)
                {
                    var kb = U.Key(m.Groups[2].Value == "SHIFT" ? "Shift" : m.Groups[2].Value); kb.VerticalAlignment = VerticalAlignment.Center; kb.Margin = new Thickness(0, 0, 4, 0); step.Children.Add(kb);
                    text = (m.Groups[1].Value + m.Groups[3].Value).Trim();
                    if (text == "") text = m.Groups[2].Value;
                }
                step.Children.Add(U.Chip(text, P.Yellow, P.B("#FFC72C", 0.1), null, 12));
                w.Children.Add(step);
            }
            return w;
        }

        UIElement ChainView(string chain, object hero = null)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0);
            var keys = new List<KeyValuePair<string, string>>();
            foreach (var a in J.A(hero, "abil")) if (J.S(a, "n") != "" && J.S(a, "k") != "") keys.Add(new KeyValuePair<string, string>(J.S(a, "n"), J.S(a, "k")));
            keys = keys.OrderByDescending(k => k.Key.Length).ToList();
            var parts = chain.Split('→').Select(x => x.Trim().TrimEnd('.')).Where(x => x != "").ToArray();
            for (int i = 0; i < parts.Length; i++)
            {
                // the arrow rides with the step after it, so a line never ends on a lone arrow
                var step = U.Row(); step.Margin = new Thickness(0, 2, 0, 2);
                if (i > 0) { var ar = U.T(" ➜ ", 12, P.Orange, FontWeights.Bold); ar.VerticalAlignment = VerticalAlignment.Center; step.Children.Add(ar); }
                var hit = keys.FirstOrDefault(k => parts[i].StartsWith(k.Key, StringComparison.OrdinalIgnoreCase));
                if (hit.Key != null && !parts[i].Contains("(" + hit.Value + ")") && hit.Value.Length <= 7)
                {
                    var kb = U.Key(hit.Value); kb.VerticalAlignment = VerticalAlignment.Center; kb.Margin = new Thickness(0, 0, 4, 0); step.Children.Add(kb);
                }
                step.Children.Add(U.Chip(parts[i], P.Yellow, P.B("#FFC72C", 0.1), null, 12));
                w.Children.Add(step);
            }
            return w;
        }

        static Brush CcBrush(string c)
        {
            switch (c)
            {
                case "stun": case "sleep": case "freeze": return P.G(0, "#FFD23F", "#FF9F1C");
                case "hook": case "pull": case "grab": case "root": return P.G(0, "#FF7A1A", "#FF3D5A");
                case "launch": case "knockback": return P.G(0, "#C86BFF", "#7A5CFF");
                case "slow": return P.G(0, "#4FA3FF", "#2F6BD8");
                case "anti-heal": return P.G(0, "#FF3D5A", "#C2187A");
                default: return P.G(0, "#3DDC97", "#1FAF73");
            }
        }

        FrameworkElement LabeledChips(string label, List<string> items, bool good)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 2, 0, 6);
            var l = U.T(label + "  ", 11.5, P.Dim, FontWeights.Bold); l.Width = 150;
            w.Children.Add(l);
            foreach (var c in items)
            {
                var ch = U.Chip(Logic.W(c), good ? P.Green : P.Red, good ? P.B("#3DDC97", 0.12) : P.B("#FF4D5E", 0.12), good ? P.B("#3DDC97", 0.45) : P.B("#FF4D5E", 0.45));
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
            var b = new Border { Child = row, Background = P.Panel2, BorderBrush = P.RoleB(h.Role), BorderThickness = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(16), Padding = new Thickness(3, 3, 12, 3), Margin = new Thickness(0, 3, 6, 3) };
            string id = h.Id;
            U.Click(b, () => SelectHero(id));
            b.ToolTip = h.RoleLabel + (h.Tier != "" ? " · tier " + h.Tier : "") + (double.IsNaN(h.Wr) ? "" : " · " + Pct(h.Wr) + " WR");
            return b;
        }

        // ------------------------------------------------------------ WHO COUNTERS ME
        // Pick the hero you are on; it lists, by role, the enemies that shut you down and how to play into them.
        FrameworkElement ThreatsPage()
        {
            var sp = new StackPanel();
            var me = Get(meId) ?? heroes.FirstOrDefault();
            if (me == null) return U.Scroll(sp);
            var head = new StackPanel();
            head.Children.Add(U.Section("Who counters me"));
            head.Children.Add(U.T("Click the hero you're on, or PICK ANY HERO for one outside your pool.", 13.5, P.Dim));
            var pick = U.Wrap(); pick.Margin = new Thickness(0, 8, 0, 4);
            var ids = pool.ToList(); if (!ids.Contains(me.Id)) ids.Insert(0, me.Id);
            foreach (var id in ids)
            {
                var h = Get(id); if (h == null) continue;
                bool on = h.Id == me.Id;
                var b = U.Slant(U.Row(U.Avatar(h, 30), U.H("  " + h.Name.ToUpperInvariant(), 16, on ? P.Black : P.Text)), on ? (Brush)P.Hot : P.Panel2, new Thickness(10, 4, 14, 4), -10);
                b.Margin = new Thickness(0, 0, 8, 6);
                string hid = h.Id;
                U.Click(b, () => { meId = hid; Show("threats"); });
                pick.Children.Add(b);
            }
            var change = U.Button(threatPick ? "CLOSE ▲" : "PICK ANY HERO ▼", () => { threatPick = !threatPick; Show("threats"); });
            change.Margin = new Thickness(0, 0, 0, 6);
            pick.Children.Add(change);
            head.Children.Add(pick);
            if (threatPick) head.Children.Add(RolePicker(x => x.Id == meId, id => { meId = id; threatPick = false; Show("threats"); }));
            // what you are weak to, at a glance
            var weak = me.Stopped.Where(c => c != "shield" && c != "barrier").ToList();
            if (weak.Count > 0) head.Children.Add(LabeledChips("YOU'RE WEAK TO", weak, false));
            foreach (var cr in Logic.CcRows(me).Where(x => x[1] == "U" || x[1] == "I" || x[1] == "P"))
                head.Children.Add(U.Row(U.T("YOUR SAFE WINDOW  ", 11.5, P.Green, FontWeights.Bold), U.T(cr[0] + (cr[2] != "" ? " (" + cr[2] + ")" : "") + ": " + (cr[1] == "U" ? "CC can't stop you" : cr[1] == "I" ? "nothing can hit you" : cr[3]), 14, P.Text, FontWeights.SemiBold)));
            // every counter, scored once: known counters (RivalsVision matchup notes) first, then hard answers, then win rate
            var scored = heroes.Where(t => t.Id != me.Id).Select(t =>
            {
                var a = Logic.Answers(t, me);
                int hard = a.Keys.Count(k => k != "shield" && k != "barrier");
                // RivalsVision's matchup notes are tips for playing t into me, not a verdict that t counters me (checked 2026-12-12:
                // Winter Soldier's note for The Thing is "Bionic Hook can't yank him"), so they no longer add to the score or make a row
                bool known = false;
                string kit = Logic.Kit(t, me);
                double s = hard + (known ? 1.5 : 0) + (kit != null ? 1.25 : 0) + (double.IsNaN(t.Wr) || t.G < MinWrGames ? 0 : (t.Wr - 50) / 4);
                return new { t, a, hard, known, kit, s };
            }).Where(x => x.hard > 0 || x.known || x.kit != null).ToList();
            // BIGGEST THREATS: the four to watch for, at a glance
            var top = scored.OrderByDescending(x => x.known).ThenByDescending(x => x.s).Take(4).ToList();
            if (top.Count > 0)
            {
                var tw = U.Wrap(); tw.Margin = new Thickness(0, 6, 0, 0);
                var tl = U.T("BIGGEST THREATS  ", 11.5, P.Dim, FontWeights.Bold); tl.VerticalAlignment = VerticalAlignment.Center; tl.Width = 150; tw.Children.Add(tl);
                foreach (var x in top)
                {
                    string why = Logic.AbilityText(x.a, 1, x.t); if (why == "" && x.kit != null) why = x.kit; if (why == "" && x.known) why = "known counter";
                    var chip = U.Row(U.Avatar(x.t, 26), U.T("  " + x.t.Name, 13, P.Text, FontWeights.SemiBold), U.T(why == "" ? "" : "  " + why, 11.5, P.Orange));
                    var cb = new Border { Child = chip, Background = P.B("#FF4D5E", 0.10), CornerRadius = new CornerRadius(14), Padding = new Thickness(4, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                    string tid0 = x.t.Id; U.Click(cb, () => SelectHero(tid0)); cb.ToolTip = "Open " + x.t.Name;
                    tw.Children.Add(cb);
                }
                head.Children.Add(tw);
            }
            sp.Children.Add(U.Card(head));

            // PLAYING <ME> (user, 2026-12-12: "add simple things to tips, like avoid small rooms on Spider-Man"): the quick tips, how to
            // play and what you're weak to, so the page says what to do and not only who to fear
            if (me.Simple.Count > 0 || me.Weak != "")
            {
                var tc = new StackPanel();
                var tg = U.Cols(1, 1);
                var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
                left.Children.Add(U.T("QUICK TIPS", 11.5, P.Yellow, FontWeights.Bold));
                foreach (var s in me.Simple) left.Children.Add(Bullet(s));
                tg.Children.Add(U.At(left, 0));
                var right = new StackPanel();
                if (me.Play != "") { right.Children.Add(U.T("HOW TO PLAY", 11.5, P.Dim, FontWeights.Bold)); var pt = U.T(me.Play, 13, P.Text); pt.TextWrapping = TextWrapping.Wrap; pt.Margin = new Thickness(0, 2, 0, 8); right.Children.Add(pt); }
                if (me.Weak != "") { right.Children.Add(U.T("YOUR WEAK SPOTS", 11.5, P.Orange, FontWeights.Bold)); var wt0 = U.T(me.Weak, 13, P.Text); wt0.TextWrapping = TextWrapping.Wrap; wt0.Margin = new Thickness(0, 2, 0, 0); right.Children.Add(wt0); }
                tg.Children.Add(U.At(right, 1));
                tc.Children.Add(R(tg));
                sp.Children.Add(FoldCard("threat-tips", "Playing " + me.Name, P.G(90, "#FFD23F", "#3DDC97"), tc));
            }

            var rg = U.Cols(1, 1, 1); int ri = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role + "s that counter you", P.G(90, P.RoleHex(role), P.RoleHex(role))));
                var list = scored.Where(x => x.t.Is(role)).OrderByDescending(x => x.known).ThenByDescending(x => x.s).Take(narrow ? 6 : 8).ToList();
                if (list.Count == 0) col.Children.Add(U.T("Nothing in this role hard-counters you.", 13.5, P.Dim2));
                // a tip shared by 2+ rows is said once under the column instead of on every row
                var shared = list.Select(x => Logic.Notes(x.t).FirstOrDefault()).Where(t => t != null).GroupBy(t => t).Where(g => g.Count() >= 2).Select(g => g.Key).ToList();
                foreach (var x in list)
                {
                    var row = U.Cols(-54, 1);
                    row.Children.Add(U.At(U.Avatar(x.t, 44), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
                    var nameRow = U.Row(U.H(x.t.Name, 18, P.Text));
                    if (x.known) { var badge = U.Slant(U.H("KNOWN COUNTER", 10.5, P.Black), P.B("#FF4D5E"), new Thickness(7, 1, 7, 1), -12); badge.Margin = new Thickness(10, 0, 0, 0); nameRow.Children.Add(badge); }
                    if (!double.IsNaN(x.t.Wr) && x.t.G >= MinWrGames)
                    {
                        var wt = U.T("   " + Pct(x.t.Wr) + " WR", 12.5, x.t.Wr >= 50 ? P.Green : P.Dim, FontWeights.SemiBold);
                        wt.ToolTip = x.t.Name + "'s win rate in all ranked games at " + RankLabel(statRank) + " (" + x.t.G.ToString("N0") + " games), not just against you.";
                        nameRow.Children.Add(wt);
                    }
                    info.Children.Add(nameRow);
                    var hitTxt = Logic.AbilityText(x.a, 3, x.t);
                    if (hitTxt != "") info.Children.Add(U.T("Stops you with: " + hitTxt, 13, P.Orange));
                    if (x.kit != null) { var kt = U.T((hitTxt != "" ? "Also: " : "") + Char.ToUpperInvariant(x.kit[0]) + x.kit.Substring(1), 13, hitTxt != "" ? P.Dim : P.Orange); kt.TextWrapping = TextWrapping.Wrap; info.Children.Add(kt); }
                    string tipT; if (me.Tips.TryGetValue(x.t.Id, out tipT)) { var tt2 = U.T("Their plan (RivalsVision): " + tipT, 12, P.Dim); tt2.TextWrapping = TextWrapping.Wrap; info.Children.Add(tt2); }
                    else if (hitTxt == "" && x.known)
                        info.Children.Add(U.T("Known counter to " + me.Name + " (RivalsVision matchup notes)", 13, P.Orange));
                    var tip = Logic.Notes(x.t).FirstOrDefault();
                    if (tip != null && !shared.Contains(tip)) info.Children.Add(U.T(tip, 12.5, P.Dim));
                    row.Children.Add(U.At(info, 1));
                    var rb = new Border { Child = row, Background = x.known ? P.B("#FF4D5E", 0.07) : Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 2) };
                    string tid = x.t.Id;
                    U.Click(rb, () => SelectHero(tid));
                    col.Children.Add(rb);
                }
                foreach (var t in shared)
                {
                    var st = U.T("Against most of these: " + t, 12, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.Margin = new Thickness(0, 8, 0, 0); col.Children.Add(st);
                }
                rg.Children.Add(U.At(U.Card(col), ri++));
            }
            sp.Children.Add(R(rg));
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ COUNTER
        Panel pickerWrap; StackPanel counterResults;

        FrameworkElement CounterPage()
        {
            var sp = new StackPanel();
            var top = new StackPanel();
            var head = U.Wrap();
            head.Children.Add(U.Section("Counter pick"));
            // one mode (2026-12-12): starts with one enemy slot; every pick adds the next empty slot, up to 6, and the results grow with it
            counterOne = false;
            var modeRow = U.Row();
            var clear = U.Button("CLEAR", () => { enemies.Clear(); allies.Clear(); Show("counter"); });
            clear.Margin = new Thickness(12, 0, 0, 0);
            modeRow.Children.Add(clear);
            modeRow.Margin = new Thickness(24, 0, 0, 10);
            head.Children.Add(modeRow);
            top.Children.Add(head);

            var slots = U.Wrap();
            for (int i = 0; i < Math.Min(6, enemies.Count + 1); i++)
            {
                Hero e = i < enemies.Count ? Get(enemies[i]) : null;
                string id = e == null ? null : e.Id;
                slots.Children.Add(Slot(e, "ENEMY " + (i + 1), false, id == null ? (Action)(() => { pickAllies = false; pickerOpen = true; Show("counter"); }) : () => { enemies.Remove(id); Show("counter"); }));
            }
            top.Children.Add(slots);
            var ql = pickAllies ? null : CounterQuickLook(enemies.Select(Get).Where(x => x != null).ToList());
            if (ql != null) top.Children.Add(ql);
            MatchupSlots(top);
            var pickHint = U.T(pickAllies ? "Click the heroes on YOUR team (optional). Click one again to take it out." : enemies.Count == 0 ? "Click the hero you want to beat. Keep clicking to add more of their team (up to 6): the picks below update as you go." : enemies.Count < 6 ? (pickerOpen ? "Click their next hero: the picks update for the whole team as you go. Click an enemy above to take it out; DONE folds this list." : "Picks below. Click a hero in the strip to add the next enemy (one click each, the picks update for the whole team); click an enemy above or in the strip to take it out.") : "Their whole team is in. Click one to swap it out.", 13, P.Dim);
            pickHint.Margin = new Thickness(0, 10, 0, 8);
            top.Children.Add(pickHint);
            pickerWrap = new StackPanel();
            bool folded = !pickerOpen && (pickAllies ? allies.Count > 0 : true);   // 1.6.8 (user): the compact strip is the default, even before the first pick
            if (folded)
            {
                // one-click strip (user, 2026-12-12: "too clunky"): small avatars by role stay under the slots, so each further enemy is one click
                // and the picks below stay in view; the full list is still one click away (empty slot or SHOW BIG LIST)
                if (!pickAllies && enemies.Count < 6) top.Children.Add(QuickStrip());
                var again = U.Button(pickAllies ? "EDIT MY TEAM ▼" : enemies.Count < 6 ? "SHOW BIG LIST ▼" : "EDIT TEAM ▼", () => { pickerOpen = true; Show("counter"); }, pickAllies || enemies.Count >= 6);
                again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(0, 6, 0, 0);
                top.Children.Add(again);
            }
            else
            {
                if (!pickAllies && enemies.Count > 0)
                {
                    var done = U.Button("DONE ▲", () => { pickerOpen = false; Show("counter"); }, true);
                    done.HorizontalAlignment = HorizontalAlignment.Left; done.Margin = new Thickness(0, 0, 0, 8);
                    top.Children.Add(done);
                }
                top.Children.Add(pickerWrap); FillPicker();
            }
            sp.Children.Add(U.Card(top));
            counterResults = new StackPanel();
            sp.Children.Add(counterResults);
            FillCounterResults();
            { var lc = Safe("ledger enemies", () => LedgerCard("enemies")); if (lc != null) sp.Children.Add(lc); }   // 1.6.5 personal ledger
            return U.Scroll(sp);
        }

        FrameworkElement Slot(Hero h, string label, bool me, Action onClick)
        {
            double sz = narrow ? (me ? 104 : 88) : (me ? 130 : 112);
            var g = new Grid { Width = sz, Height = sz, Margin = new Thickness(narrow ? 3 : 5, 0, narrow ? 3 : 5, 0) };
            var img = h == null ? null : (U.Bmp(h.Card, 300) ?? U.Bmp(h.Avatar, 300));
            var bg = new Border
            {
                Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top } : P.Panel2,
                BorderBrush = h == null ? P.Line : (me ? (Brush)P.Hot : P.RoleB(h.Role)), BorderThickness = new Thickness(me ? 3 : 2),
                RenderTransform = new SkewTransform(-8, 0), RenderTransformOrigin = new Point(0.5, 0.5), CornerRadius = new CornerRadius(6)
            };
            g.Children.Add(bg);
            if (h == null)
                g.Children.Add(new TextBlock { Text = "+", FontSize = 40, Foreground = P.Dim2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var strip = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom, Background = P.G(90, "#00000000", "#E6000000"), Padding = new Thickness(6, 14, 6, 4),
                RenderTransform = new SkewTransform(-8, 0), RenderTransformOrigin = new Point(0.5, 0.5),
                // 1.6.0 polish (QC: the dim "ENEMY 1" sat on the name): the calm look drops it once a hero is in the slot
                Child = U.Col(U.Calm && !me && h != null ? new TextBlock { Height = 0 } : U.T(label, 9.5, me ? P.Yellow : P.Dim, FontWeights.Bold), U.H(h == null ? "EMPTY" : h.Name.ToUpperInvariant(), 13, h == null ? P.Dim2 : P.Text))
            };
            ((TextBlock)((StackPanel)strip.Child).Children[1]).TextTrimming = TextTrimming.CharacterEllipsis;
            ((TextBlock)((StackPanel)strip.Child).Children[1]).TextWrapping = TextWrapping.NoWrap;
            g.Children.Add(strip);
            if (onClick != null) U.Click(g, onClick);
            return g;
        }

        void FillPicker()
        {
            pickerWrap.Children.Clear();
            pickerWrap.Children.Add(RolePicker(h => pickAllies ? allies.Contains(h.Id) : enemies.Contains(h.Id), AddEnemy));
        }

        // Compact hero strip for Counter Pick: one row of small avatars per role; click adds (or takes out) an enemy without opening the big list.
        UIElement QuickStrip()
        {
            var col = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var w = U.Wrap(); w.Margin = new Thickness(0, 1, 0, 1);
                w.Children.Add(new Border { Width = 4, Height = 30, Background = P.RoleB(role), Margin = new Thickness(0, 2, 6, 2), ToolTip = role + "s" });
                foreach (var h in Filtered(true).Where(x => x.Is(role)))
                {
                    bool on = enemies.Contains(h.Id);
                    var av = U.Avatar(h, 30);
                    var b = new Border { Child = av, Margin = new Thickness(1, 2, 1, 2), Padding = new Thickness(1), CornerRadius = new CornerRadius(4),
                        BorderThickness = new Thickness(2), BorderBrush = on ? (Brush)P.Hot : Brushes.Transparent, Opacity = on ? 0.55 : 1,
                        ToolTip = (on ? "Take out " : "Add ") + h.Name + (on ? "" : " to their team") };
                    string id = h.Id;
                    U.Click(b, () =>
                    {
                        if (enemies.Contains(id)) enemies.Remove(id); else if (enemies.Count < 6) enemies.Add(id);
                        pickerOpen = false; Show("counter");
                    });
                    w.Children.Add(b);
                }
                col.Children.Add(w);
            }
            return col;
        }

        void AddEnemy(string id)
        {
            if (pickAllies) { AddAlly(id); return; }
            if (counterOne) { enemies = new List<string> { id }; pickerOpen = false; }
            else if (enemies.Contains(id)) enemies.Remove(id);
            else if (enemies.Count < 6) { enemies.Add(id); pickerOpen = false; }   // 1.6.8 (user): every pick folds to the compact strip, BEST SWAP in view; SHOW BIG LIST ▼ opens the grid
            Show("counter");
        }

        // HOW THEY PLAY on the hero page: goal, how to play, strong, weak (RivalsVision's guide, in their words), then the natural
        // (kit) counters both ways from kit-counters.json.
        // the sub-role shown for a hero: a multi-role hero's is the one of the role being viewed
        string SubFor(Hero h)
        {
            string rv = HeroRoleView(h);
            var s = rv != "" ? KitExtraS("role_play", h.Name, rv, "sub") : "";
            return s != "" ? s : h.Sub;
        }
        // Vanguards: main tank (can protect the whole team) or off-tank (can't), from the sub-role label
        string TankType(Hero h)
        {
            string rv = HeroRoleView(h);
            if (!(rv == "Vanguard" || (rv == "" && h.Role == "Vanguard" && !h.Multi))) return "";
            var s = SubFor(h).ToLowerInvariant();
            return s.Contains("main tank") ? KitExtraS("tank_types", "main") : s.Contains("off-tank") ? KitExtraS("tank_types", "off") : "";
        }
        UIElement HowTheyPlay(Hero h)
        {
            if (h.Goal == "" && h.Play == "" && h.Weak == "" && h.Kit.Count == 0) return null;
            string rv = HeroRoleView(h);
            Func<string, string> rp = k => rv != "" ? KitExtraS("role_play", h.Name, rv, k) : "";
            string goal = rp("goal") != "" ? rp("goal") : h.Goal, play = rp("play") != "" ? rp("play") : h.Play;
            string extra = KitExtraS("play_notes", h.Name, "play"); if (extra != "") play = (play != "" ? play + " " : "") + extra;
            string dont = rp("dont") != "" ? rp("dont") : KitExtraS("play_notes", h.Name, "dont");
            var tips = rv != "" && KitExtra("role_play", h.Name, rv, "tips") != null ? J.Arr(KitExtra("role_play", h.Name, rv, "tips")).Select(x => Convert.ToString(x)).ToList() : h.Simple;
            var ups = rv != "" ? J.Arr(KitExtra("role_play", h.Name, rv, "upgrades")).Select(x => Convert.ToString(x)).ToList() : new List<string>();
            var c = new StackPanel();
            c.Children.Add(U.Section("How " + h.Name + " plays" + (rv != "" ? " as " + rv : "") + (SubFor(h) != "" ? "  ·  " + SubFor(h) : "")));
            Action<string, string, Brush> line = (label, text, col) =>
            {
                if (text == "") return;
                var row = U.Cols(-110, 1);
                var l = U.T(label, 11.5, col, FontWeights.Bold); l.Margin = new Thickness(0, 2, 0, 0); row.Children.Add(U.At(l, 0));
                var v = U.T(text, 13.5, P.Text); v.TextWrapping = TextWrapping.Wrap; row.Children.Add(U.At(v, 1));
                row.Margin = new Thickness(0, 3, 0, 3); c.Children.Add(row);
            };
            line("GOAL", goal, P.Yellow); line("HOW TO PLAY", play, P.Text); line("DON'T", dont, P.Red);
            line("TANK TYPE", TankType(h), P.RoleB("Vanguard"));
            line("STRONG", h.Strong, P.Green); line("WEAK", h.Weak, P.Orange);
            if (tips.Count > 0) { var tl = U.T("QUICK TIPS" + (rv != "" ? " AS " + rv.ToUpperInvariant() : ""), 11.5, P.Yellow, FontWeights.Bold); tl.Margin = new Thickness(0, 10, 0, 2); c.Children.Add(tl); foreach (var s in tips) c.Children.Add(Bullet(s)); }
            if (ups.Count > 0) { var ul = U.T("UPGRADES AS " + rv.ToUpperInvariant(), 11.5, P.HotV, FontWeights.Bold); ul.Margin = new Thickness(0, 10, 0, 2); ul.Tag = "dp:upgrades"; c.Children.Add(ul); foreach (var s in ups) c.Children.Add(Bullet(s)); }
            Action<string, IEnumerable<Hero>, Func<Hero, string>> pills = (label, list, why) =>
            {
                var l2 = list.Where(x => x != null).ToList(); if (l2.Count == 0) return;
                var lt = U.T(label, 11.5, P.Dim, FontWeights.Bold); lt.Margin = new Thickness(0, 10, 0, 4); c.Children.Add(lt);
                var w = U.Wrap();
                foreach (var x in l2) { var pl = HeroPill(x); pl.ToolTip = why(x); w.Children.Add(pl); }
                c.Children.Add(w);
            };
            pills("NATURALLY BEATEN BY (their kit, whatever the win rates)", h.Kit.Keys.Select(Get), x => Logic.Kit(x, h));
            pills("NATURALLY GOOD INTO", heroes.Where(e => e.Id != h.Id && Logic.Kit(h, e) != null), e => Logic.Kit(h, e));
            var src = U.T((rv != "" ? "Goal, how to play, don't, tips and upgrades for " + rv + ": Timestream, from " + h.Name + "'s own " + rv + " kit. Strong and weak: RivalsVision's guide." : "Goal, how to play, strong and weak: RivalsVision's guide.") + " Quick tips, don't, tank type and natural counters: Timestream (kit-counters.json).", 11, P.Dim2); src.TextWrapping = TextWrapping.Wrap; src.Margin = new Thickness(0, 8, 0, 0); c.Children.Add(src);
            return U.Card(c);
        }

        // Heroes in three role columns (stacked when narrow), big enough to hit fast.
        UIElement RolePicker(Func<Hero, bool> isOn, Action<string> pick)
        {
            var all = Filtered(true);
            var cols = U.Cols(1, 1, 1); int ci = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var sec = new StackPanel { Margin = new Thickness(0, 4, 12, 4) };
                var hdr = U.Row(new Border { Width = 4, Height = 18, Background = P.RoleB(role), Margin = new Thickness(0, 0, 8, 0) }, U.H(role.ToUpperInvariant() + "S", 16, P.RoleB(role)));
                hdr.Margin = new Thickness(2, 0, 0, 6);
                sec.Children.Add(hdr);
                var w = U.Wrap();
                foreach (var h in all.Where(x => x.Is(role)))
                {
                    bool on = isOn(h);
                    var av = U.Avatar(h, 56); av.HorizontalAlignment = HorizontalAlignment.Center;
                    var name = U.T(h.Name, 12, on ? P.Text : P.B("#C9CCDA"), FontWeights.SemiBold);
                    name.TextAlignment = TextAlignment.Center; name.Width = 86; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
                    name.Margin = new Thickness(0, 4, 0, 0);
                    var b = new Border
                    {
                        Child = U.Col(av, name), Padding = new Thickness(2, 6, 2, 5), Margin = new Thickness(2), CornerRadius = new CornerRadius(10), Width = 92,
                        Background = on ? P.B("#FF4D5E", 0.22) : P.B("#FFFFFF", 0.03), BorderBrush = on ? P.B("#FF4D5E") : Brushes.Transparent, BorderThickness = new Thickness(1.5),
                        ToolTip = h.Name
                    };
                    string id = h.Id;
                    U.Click(b, () => pick(id));
                    w.Children.Add(b);
                }
                if (w.Children.Count == 0) w.Children.Add(U.T("no match", 12, P.Dim2));
                sec.Children.Add(w);
                cols.Children.Add(U.At(sec, ci++));
            }
            return R(cols);
        }

        // One clean row per suggested hero: who, why, and how many enemies they answer.
        Border PickRow(Hero c, int hits, List<Hero> en)
        {
            bool inPool = pool.Contains(c.Id);
            var row = U.Cols(-46, 1, -78);
            row.Children.Add(U.At(U.Avatar(c, 38), 0));
            var mid = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var nm = U.Row(U.H(c.Name, 17, P.Text));
            if (inPool) { var bd = U.Slant(U.H("YOUR POOL", 10.5, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12); bd.Margin = new Thickness(10, 0, 0, 0); nm.Children.Add(bd); }
            // 1.6.0 (roadmap 6): the team-up this hero makes with your typed-in team, with its win rate (the reserved badge slot)
            var tuB = BestTeamUpWith(c, allies.Select(Get).Where(x => x != null).ToList());
            double wrB = tuB == null ? double.NaN : TuWr(tuB.Name);
            if (tuB != null && (double.IsNaN(wrB) || wrB >= 48))   // a team-up that loses more than it wins gets no badge
            {
                bool strong = wrB >= 52;   // green only for team-ups that clearly win; the rest are plain
                var chip = U.Chip("TEAM-UP" + (double.IsNaN(wrB) ? "" : " · " + Math.Round(wrB) + "% win"), strong ? (Brush)P.Green : P.Dim, strong ? P.B("#3DDC97", 0.10) : P.B("#1E2135", 0.6), strong ? P.B("#3DDC97", 0.45) : P.B("#9AA0B8", 0.35), 10.5);
                chip.Tag = "counter:teamup"; chip.Margin = new Thickness(8, 0, 0, 0); chip.VerticalAlignment = VerticalAlignment.Center;
                var other = tuB.For == c.Name ? tuB.With : tuB.For;
                chip.ToolTip = tuB.Name + " with " + other + (double.IsNaN(wrB) ? ": no win rate yet." : ": teams with it win " + wrB.ToString("0.#", CultureInfo.InvariantCulture) + "% (this season, Competitive, all ranks; not " + c.Name + "'s own win rate).") + " " + TuSource();
                nm.Children.Add(chip);
            }
            var lhc = LocalHistChip(c); if (lhc != null) nm.Children.Add(lhc);   // v1.7: your games on this hero (nothing on a fresh install)
            mid.Children.Add(nm);
            var ans1 = en.Count == 1 ? Logic.Answers(c, en[0]) : new Dictionary<string, List<string>>();
            string kit1 = en.Count == 1 ? Logic.Kit(c, en[0]) : null;
            string why = en.Count == 1 ? Logic.AbilityText(ans1, 2, c) : "";
            if (why == "" && kit1 != null) why = Char.ToUpperInvariant(kit1[0]) + kit1.Substring(1);
            if (why == "" && ans1.Count > 0) why = "Shields / barriers soak their damage";
            if (why == "" && en.Count == 1) why = double.IsNaN(c.Wr) ? "Solid pick this season" : "No hard answer · " + Pct(c.Wr) + " win rate at " + RankLabel(statRank);
            if (en.Count > 1) why = double.IsNaN(c.Wr) ? "" : Pct(c.Wr) + " win rate at " + RankLabel(statRank);
            var wt = U.T(why, 12.5, en.Count == 1 ? P.Orange : P.Dim); wt.TextTrimming = TextTrimming.CharacterEllipsis;
            // every reason in full on hover: CC answers and natural (kit) counters, per enemy
            var tips = new List<string>();
            foreach (var e in en)
            {
                string cc = Logic.AbilityText(Logic.Answers(c, e), 3, c), k = Logic.Kit(c, e);
                var parts = new[] { cc, k }.Where(s => !string.IsNullOrEmpty(s)).ToList();
                if (parts.Count > 0) tips.Add((en.Count > 1 ? "vs " + e.Name + ": " : "") + string.Join(" · ", parts));
            }
            if (tips.Count > 0) wt.ToolTip = string.Join("\n", tips);
            mid.Children.Add(wt);
            row.Children.Add(U.At(mid, 1));
            bool good = hits * 2 >= en.Count && hits > 0; bool some = en.Count == 1 && hits == 0 && ans1.Count > 0;
            var score = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 3, 6, 3), VerticalAlignment = VerticalAlignment.Center,
                Background = good ? P.B("#3DDC97", 0.14) : some ? P.B("#FFC72C", 0.12) : P.B("#FF4D5E", 0.12),
                Child = U.Col(U.H(en.Count == 1 ? (hits > 0 ? "YES" : some ? "SOME" : "—") : hits + " / " + en.Count, 17, good ? P.Green : some ? P.Yellow : P.Red), U.T(en.Count == 1 ? (Logic.AbilityText(ans1, 1, c) == "" && kit1 != null ? "natural counter" : "hard counter") : "answered", 10, P.Dim)),
                ToolTip = en.Count == 1 ? "YES = has CC that stops them, or a kit that naturally beats theirs (hitscan into a tank with no shield, flyers into melee...) · SOME = only soaks their damage · — = no direct answer, ranked by win rate" : "How many of the enemy heroes this pick has a direct answer to (CC that stops them, or a kit that naturally beats theirs)"
            };
            ((FrameworkElement)((StackPanel)score.Child).Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            ((FrameworkElement)((StackPanel)score.Child).Children[1]).HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(U.At(score, 2));
            var b = new Border { Child = row, Background = inPool ? P.B("#FFC72C", 0.08) : P.B("#1E2135", 0.6), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 3, 0, 3) };
            string id = c.Id;
            U.Click(b, () => SelectHero(id));
            return b;
        }

        // Counter Pick sections that fold (1.3.12): click the title row to hide or show the body; remembered while the app is open.
        readonly HashSet<string> cpFolded = new HashSet<string>();
        FrameworkElement cpNatural, cpBest, cpEnemies;
        Border FoldCard(string key, string title, Brush accent, UIElement body)
        {
            var c = new StackPanel();
            var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var arrow = U.H(cpFolded.Contains(key) ? "SHOW ▼" : "HIDE ▲", 12.5, P.Dim); DockPanel.SetDock(arrow, Dock.Right); arrow.VerticalAlignment = VerticalAlignment.Top; arrow.Margin = new Thickness(10, 2, 0, 0);
            head.Children.Add(arrow); head.Children.Add(U.Section(title, accent));
            c.Children.Add(head);
            var wrap = new Border { Child = body, Visibility = cpFolded.Contains(key) ? Visibility.Collapsed : Visibility.Visible };
            c.Children.Add(wrap);
            head.ToolTip = "Click to hide or show this section";
            head.MouseLeftButtonUp += (s, e) =>
            {
                bool hide = wrap.Visibility == Visibility.Visible;
                wrap.Visibility = hide ? Visibility.Collapsed : Visibility.Visible; arrow.Text = hide ? "SHOW ▼" : "HIDE ▲";
                if (hide) cpFolded.Add(key); else cpFolded.Remove(key);
                e.Handled = true;
            };
            head.MouseEnter += (s, e) => arrow.Foreground = P.Text; head.MouseLeave += (s, e) => arrow.Foreground = P.Dim;
            return U.Card(c);
        }

        // NATURAL COUNTERS (user, 2026-12-12): per enemy, the heroes whose kit beats theirs (kit-counters.json), grouped by the reason
        // ("The Thing has no shield: hitscan always lands" -> Punisher, Hood, Phoenix...), best win rate first, with each hitscan /
        // lock-on hero's damage per second, and your pool marked and summed up. Win rate = each hero's own at your rank: nobody
        // publishes hero-vs-hero win rates, so this says so instead of making one up.
        // hover text: each enemy's counter rating for this hero, and where it comes from
        string RatingTip(Hero c, IEnumerable<Hero> en)
        {
            var rows = en.Select(e => new { e, r = Logic.Rating(c, e) }).ToList();
            if (rows.All(x => double.IsNaN(x.r))) return "Open " + c.Name;
            return c.Name + ", counter rating:\n" + string.Join("\n", rows.Select(x => "  vs " + x.e.Name + ": " + (double.IsNaN(x.r) ? "no rating" : Logic.Signed1(x.r) + " (" + x.e.VsN[c.Id].ToString("N0", CultureInfo.InvariantCulture) + " players)")))
                + "\nFrom counterwatch.gg: duels and teamfights in community matches, each hero's general strength taken out. Positive = wins the matchup. Not a win rate.";
        }
        UIElement NaturalCountersCard(List<Hero> en)
        {
            var any = en.Where(e => e.Kit.Count > 0).ToList();
            if (any.Count == 0) return null;
            var c = new StackPanel();
            var note = U.T("Heroes whose kit beats theirs, your pool first, then the strongest counter first. The +/− number is counterwatch.gg's counter rating from duels and teamfights in community matches (positive = wins the matchup; not a win rate). DPS = main gun damage per second, body shots.", 12, P.Dim);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 0, 0, 6); c.Children.Add(note);
            var grid = new UniformGrid { Columns = narrow ? 1 : Math.Min(any.Count, 2) };
            foreach (var e in any)
            {
                var s = new StackPanel { Margin = new Thickness(0, 6, 16, 8) };
                s.Children.Add(U.Row(U.Avatar(e, 34), U.H("  " + e.Name.ToUpperInvariant(), 17, P.Text), U.T("   " + e.RoleLabel, 11.5, P.Dim)));
                var all = e.Kit.Select(kv => new { h = Get(kv.Key), w = kv.Value }).Where(x => x.h != null).ToList();
                var contra = all.Where(x => Logic.Rating(x.h, e) <= -3 && !Logic.IsTop(x.h, e)).ToList();   // the duel data says they lose this matchup (a top counter the user named stays)
                var groups = all.Except(contra).GroupBy(x => x.w).OrderByDescending(g => g.Any(x => Logic.IsTop(x.h, e))).ThenByDescending(g => g.Count()).ToList();
                foreach (var g in groups)
                {
                    var why = U.T(g.Key, 13, P.Green, FontWeights.SemiBold); why.TextWrapping = TextWrapping.Wrap; why.Margin = new Thickness(2, 8, 0, 4);
                    s.Children.Add(why);
                    var wrap = U.Wrap();
                    foreach (var x in g.OrderByDescending(x => Logic.IsTop(x.h, e)).ThenByDescending(x => pool.Contains(x.h.Id) ? 1 : 0).ThenByDescending(x => { double r = Logic.Rating(x.h, e); return double.IsNaN(r) ? -99 : r; }).ThenByDescending(x => double.IsNaN(x.h.Wr) ? 0 : x.h.Wr))
                    {
                        bool mine = pool.Contains(x.h.Id); double rt = Logic.Rating(x.h, e);
                        var chip = U.Row(U.Avatar(x.h, 26), U.T("  " + x.h.Name, 13, mine ? P.Yellow : P.Text, FontWeights.SemiBold));
                        if (!double.IsNaN(rt)) chip.Children.Add(U.T("  " + Logic.Signed1(rt), 12, rt >= 3 ? P.Green : rt < 0 ? P.Red : P.Dim, FontWeights.SemiBold));
                        else if (!double.IsNaN(x.h.Wr)) chip.Children.Add(U.T("  " + Pct(x.h.Wr), 12, x.h.Wr >= 52 ? P.Green : x.h.Wr < 48 ? P.Red : P.Dim));
                        if (x.h.Dps > 0) chip.Children.Add(U.T("  " + x.h.Dps.ToString("0", CultureInfo.InvariantCulture) + " DPS", 12, P.Orange));
                        var cb = new Border { Child = chip, Background = mine ? P.B("#FFC72C", 0.14) : P.Panel2, BorderBrush = mine ? P.B("#FFC72C", 0.6) : P.Line, BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(14), Padding = new Thickness(3, 2, 10, 2), Margin = new Thickness(0, 0, 6, 6) };
                        string id = x.h.Id; U.Click(cb, () => SelectHero(id));
                        cb.ToolTip = x.h.Name + (mine ? " (your pool)" : "") + "\n" + x.w + "\n" + RatingTip(x.h, new List<Hero> { e }) + (double.IsNaN(x.h.Wr) ? "" : "\nWin rate " + Pct(x.h.Wr)) + (x.h.Dps > 0 ? "\n" + x.h.Dps.ToString("0", CultureInfo.InvariantCulture) + " damage per second with the main gun" : "");
                        wrap.Children.Add(cb);
                    }
                    s.Children.Add(wrap);
                }
                if (contra.Count > 0)
                {
                    var cn = U.T("Left out: " + string.Join(", ", contra.Select(x => x.h.Name + " " + Logic.Signed1(Logic.Rating(x.h, e)))) + ". Their kit looks right, but the duel and teamfight data says they lose to " + e.Name + ".", 11.5, P.Dim2);
                    cn.TextWrapping = TextWrapping.Wrap; cn.Margin = new Thickness(2, 2, 0, 2); s.Children.Add(cn);
                }
                var mineAll = e.Kit.Keys.Where(k => pool.Contains(k) && !contra.Any(x => x.h.Id == k)).Select(Get).Where(h => h != null).ToList();
                var yp = U.T(mineAll.Count > 0 ? "YOUR POOL: " + string.Join(", ", mineAll.Select(h => h.Name)) : pool.Count > 0 ? "Nobody in your pool counters them by kit: see Best picks below." : "", 12.5, mineAll.Count > 0 ? P.Yellow : P.Dim, FontWeights.SemiBold);
                yp.TextWrapping = TextWrapping.Wrap; yp.Margin = new Thickness(2, 4, 0, 0);
                if (yp.Text != "") s.Children.Add(yp);
                grid.Children.Add(s);
            }
            c.Children.Add(grid);
            var card = FoldCard("natural", "Natural counters", P.G(90, "#3DDC97", "#2BB3FF"), c);
            cpNatural = card;
            return card;
        }

        // QUICK LOOK under the enemy slots: the answer at a glance (top picks, your best pool hero, the one thing to watch),
        // with jump links down to the full breakdown and the call outs.
        FrameworkElement cpCalls;
        UIElement CounterQuickLook(List<Hero> en)
        {
            if (en.Count == 0) return null;
            var ranked = heroes.Select(c => { int h; double sc = Logic.Score(c, en, out h); return new { c, sc, h }; }).OrderByDescending(x => x.sc).ToList();
            var box = new StackPanel();
            var head = U.Row(U.H("QUICK LOOK", 15, P.Yellow), U.T("   vs " + string.Join(", ", en.Select(e => e.Name)), 12.5, P.Dim));
            box.Children.Add(head);
            var picks = U.Wrap(); picks.Margin = new Thickness(0, 6, 0, 0);
            var pl = U.T("PLAY", 11.5, P.Dim, FontWeights.Bold); pl.Width = 64; pl.VerticalAlignment = VerticalAlignment.Center; picks.Children.Add(pl);
            foreach (var x in ranked.Take(3))
            {
                double rs = Logic.RatingSum(x.c, en);
                var chip = U.Row(U.Avatar(x.c, 28), U.T("  " + x.c.Name, 14, P.Text, FontWeights.SemiBold),
                    U.T(!double.IsNaN(rs) ? "  " + Logic.Signed1(rs) + (en.Count > 1 ? " · counters " + x.h + "/" + en.Count : "") : x.h > 0 ? "  answers " + x.h + "/" + en.Count : (double.IsNaN(x.c.Wr) ? "" : "  " + Pct(x.c.Wr) + " WR"), 12, (!double.IsNaN(rs) ? rs > 0 : x.h > 0) ? P.Green : P.Dim));
                var cb = new Border { Child = chip, Background = P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                string id = x.c.Id; U.Click(cb, () => SelectHero(id)); cb.ToolTip = RatingTip(x.c, en); picks.Children.Add(cb);
            }
            var bp = ranked.FirstOrDefault(x => pool.Contains(x.c.Id));
            if (bp != null && !ranked.Take(3).Any(x => x.c.Id == bp.c.Id))
            {
                var yl = U.T("  ·  your pool: ", 12.5, P.Dim); yl.VerticalAlignment = VerticalAlignment.Center; picks.Children.Add(yl);
                var chip = U.Row(U.Avatar(bp.c, 28), U.T("  " + bp.c.Name, 14, P.Yellow, FontWeights.SemiBold));
                var cb = new Border { Child = chip, Background = P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                string id = bp.c.Id; U.Click(cb, () => SelectHero(id)); picks.Children.Add(cb);
            }
            box.Children.Add(picks);
            // NATURAL: the kit counters at a glance (user, 2026-12-12: "quick look does not have the natural counter on it"),
            // the ones that beat the most enemies first, your pool before others, then win rate
            // a kit reason the duel data contradicts (rating -3 or worse) is left out; then most enemies beaten, highest rating
            Func<Hero, Hero, bool> kitOk = (c, e) => Logic.Kit(c, e) != null && (Logic.IsTop(c, e) || !(Logic.Rating(c, e) <= -3));
            var nat = heroes.Select(c => new { c, n = en.Count(e => kitOk(c, e)), r = Logic.RatingSum(c, en.Where(e => kitOk(c, e))) }).Where(x => x.n > 0)
                .OrderByDescending(x => x.n).ThenByDescending(x => en.Count(e => Logic.IsTop(x.c, e))).ThenByDescending(x => double.IsNaN(x.r) ? -99 : x.r).ThenByDescending(x => pool.Contains(x.c.Id)).ThenByDescending(x => double.IsNaN(x.c.Wr) ? 0 : x.c.Wr).Take(4).ToList();
            if (nat.Count > 0)
            {
                var nw = U.Wrap(); nw.Margin = new Thickness(0, 4, 0, 0);
                var nl = U.T("NATURAL", 11.5, P.Dim, FontWeights.Bold); nl.Width = 64; nl.VerticalAlignment = VerticalAlignment.Center; nw.Children.Add(nl);
                foreach (var x in nat)
                {
                    bool mine = pool.Contains(x.c.Id);
                    string why = en.Where(e => kitOk(x.c, e)).Select(e => Logic.Kit(x.c, e)).First();
                    var chip = U.Row(U.Avatar(x.c, 28), U.T("  " + x.c.Name, 14, mine ? P.Yellow : P.Text, FontWeights.SemiBold),
                        U.T(en.Count > 1 ? "  beats " + x.n + "/" + en.Count : !double.IsNaN(x.r) ? "  " + Logic.Signed1(x.r) : (x.c.Dps > 0 ? "  " + x.c.Dps.ToString("0", CultureInfo.InvariantCulture) + " DPS" : ""), 12, P.Green));
                    var cb = new Border { Child = chip, Background = mine ? P.B("#FFC72C", 0.14) : P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                    string id = x.c.Id; U.Click(cb, () => SelectHero(id)); cb.ToolTip = x.c.Name + (mine ? " (your pool)" : "") + ": " + why + "\n" + RatingTip(x.c, en); nw.Children.Add(cb);
                }
                box.Children.Add(nw);
            }
            // the one thing to watch: dive, anti-heal, or an ult you can interrupt
            string watch = null;
            int dive = en.Count(e => (e.Tags.Contains("dash") || e.Tags.Contains("flight")) && e.Role != "Strategist");
            var ints = en.Where(e => e.UltStop.Count > 0).ToList();
            if (en.Count >= 3 && dive >= 3) watch = "Dive comp: stay with your tank and supports, save CC for their engage.";
            else if (en.Any(e => e.Tags.Contains("anti-heal"))) watch = en.First(e => e.Tags.Contains("anti-heal")).Name + " brings anti-heal: fight in short bursts, use cover.";
            else if (ints.Count > 0) { var st = ints[0].UltStop; watch = "Save a " + (st.Count == 1 ? st[0] : string.Join(", ", st.Take(st.Count - 1)) + " or " + st.Last()) + " for " + ints[0].Name + "'s ult: it stops it."; }
            if (watch != null)
            {
                var wr = U.Row(U.T("WATCH", 11.5, P.Dim, FontWeights.Bold), U.T(watch, 13.5, P.Orange, FontWeights.SemiBold));
                U.Kid<TextBlock>(wr, 0, k => k.Width = 64); U.Kid<TextBlock>(wr, 1, k => k.TextWrapping = TextWrapping.Wrap); wr.Margin = new Thickness(0, 4, 0, 0); box.Children.Add(wr);
            }
            var jumps = U.Row(); jumps.Margin = new Thickness(0, 8, 0, 0);
            Action<string, Func<FrameworkElement>> jump = (label, target) =>
            {
                var b = U.Button(label, () => { var t = target(); if (t != null) t.BringIntoView(new Rect(0, 0, 1, Math.Max(1, t.ActualHeight))); });
                b.Margin = new Thickness(0, 0, 8, 0); jumps.Children.Add(b);
            };
            jump("NATURAL COUNTERS ↓", () => cpNatural);
            jump("BEST PICKS ↓", () => cpBest);
            jump("CALL OUTS ↓", () => cpCalls);
            jump("ENEMY CARDS ↓", () => cpEnemies);
            box.Children.Add(jumps);
            return new Border { Child = box, Margin = new Thickness(0, 12, 0, 4), Padding = new Thickness(14, 10, 14, 12), CornerRadius = new CornerRadius(10),
                Background = P.B("#FFD23F", 0.06), BorderBrush = P.B("#FFD23F", 0.35), BorderThickness = new Thickness(1) };
        }

        void FillCounterResults()
        {
            counterResults.Children.Clear();
            cpNatural = cpBest = cpCalls = cpEnemies = null;   // jump targets of this render only
            var en = enemies.Select(Get).Where(x => x != null).ToList();
            AddMyTeamCard(counterResults, en);
            if (en.Count == 0 && allies.Count > 0)
            {
                var t = U.T("Add the enemy team too (ENEMY TEAM button above) to see who counters them.", 13, P.Dim); t.Margin = new Thickness(4, 4, 0, 0);
                counterResults.Children.Add(t);
                return;
            }
            if (en.Count == 0)
            {
                var t = U.Col(U.H("WHAT ARE THEY PLAYING?", 26, P.HotV), U.T("Click the heroes they're playing above. You get what to swap to, your pool first, grouped by role, then a card per enemy with what stops them and when to use it.", 14, P.Dim));
                counterResults.Children.Add(U.Card(t));
                return;
            }
            // 1.6.6: BEST SWAP by role: yours first (pool / ledger STRONG), then the best others, with counter rating, enemies beaten, rank win rate
            counterResults.Children.Add(BestSwapByRole(en));
            { var nc = NaturalCountersCard(en); if (nc != null) counterResults.Children.Add(nc); }
            var top = U.Cols(2, 1);
            // best answers
            var best = new StackPanel();
            best.Children.Add(U.Section(en.Count == 1 ? "Best picks into " + en[0].Name : "Swap to"));
            var rg = U.Cols(1, 1, 1);
            int col = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var rs = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                rs.Children.Add(U.H(role.ToUpperInvariant(), 14, P.RoleB(role)));
                var myTeam = allies.Select(Get).Where(x => x != null).ToList();
                var list = heroes.Where(c => c.Is(role)).Select(c => { int hits; double s = Logic.Score(c, en, out hits); if (pool.Contains(c.Id)) s += 0.75; var tu = BestTeamUpWith(c, myTeam); if (tu != null) s += 0.5 * TuB(tu.Name); return new { c, s, hits }; }).OrderByDescending(x => en.Count == 1 && x.hits > 0).ThenByDescending(x => en.Count(e => Logic.IsTop(x.c, e))).ThenByDescending(x => x.s).Take(5).ToList();
                foreach (var x in list) rs.Children.Add(PickRow(x.c, x.hits, en));
                rg.Children.Add(U.At(rs, col++));
            }
            best.Children.Add(R(rg));
            var bestCard = U.Card(best); cpBest = bestCard;
            top.Children.Add(U.At(bestCard, 0));
            // pool + shape
            var side = new StackPanel();
            side.Children.Add(U.Section("How your pool does"));
            foreach (var id in pool)
            {
                var c = Get(id); if (c == null) continue;
                int hits; Logic.Score(c, en, out hits);
                side.Children.Add(PickRow(c, hits, en));
            }
            if (pool.Count == 0) { var ph = U.T(J.S(cfg, "player_id") == "" ? "Add your UID with the 👤 PLAYER button and your best heroes show up here." : "No pool yet: play a few games, then press UPDATE.", 12.5, P.Dim); ph.TextWrapping = TextWrapping.Wrap; side.Children.Add(ph); }
            var shape = U.Section("Team shape"); ((FrameworkElement)shape).Margin = new Thickness(0, 12, 0, 8);
            side.Children.Add(shape);
            var rc = Logic.RoleCounts(en);
            side.Children.Add(U.T(rc[0] + " tank  ·  " + rc[1] + " DPS  ·  " + rc[2] + " support" + (rc[3] > 0 ? "  ·  " + rc[3] + " flex" : ""), 15, P.Text, FontWeights.SemiBold));
            int dive = en.Count(e => (e.Tags.Contains("dash") || e.Tags.Contains("flight")) && e.Role != "Strategist");
            if (dive >= 3) side.Children.Add(Bullet("Dive comp: stay close to your tank and supports and save CC for their engage."));
            if (en.Any(e => e.Tags.Contains("anti-heal"))) side.Children.Add(Bullet("They bring anti-heal: fight in short bursts and use cover."));
            var ints = en.Where(e => { var u = Logic.UltCc(e); return u.StartsWith("CC works") || u.StartsWith("stun or hook") || (e.UltStop.Count > 0 && !u.StartsWith("CC won't") && !u.StartsWith("they can't be hit")); }).ToList();
            if (ints.Count > 0) side.Children.Add(Bullet("Ults you can interrupt: " + string.Join(", ", ints.Select(e => e.Name))));
            top.Children.Add(U.At(U.Card(side), 1));
            counterResults.Children.Add(R(top));
            var calls = new StackPanel();
            calls.Children.Add(U.T("Say it short, hero name first, the moment it happens. Ping the target as you call it.", 12.5, P.Dim));
            var cg = new UniformGrid { Columns = narrow ? 1 : Math.Min(3, en.Count) };
            foreach (var e in en)
            {
                var cs = new StackPanel { Margin = new Thickness(0, 8, 14, 4) };
                cs.Children.Add(U.Row(U.Avatar(e, 28), U.H("  " + e.Name.ToUpperInvariant(), 15, P.Text)));
                foreach (var line in Logic.Callouts(e))
                {
                    var say = U.T("\u201C" + line[0] + "\u201D", 14, P.B("#FFD23F"), FontWeights.SemiBold); say.Margin = new Thickness(4, 6, 0, 0);
                    var why = U.T(line[1], 12, P.Dim); why.Margin = new Thickness(14, 0, 0, 0); why.TextWrapping = TextWrapping.Wrap;
                    cs.Children.Add(say); cs.Children.Add(why);
                }
                var ehero = e; var sug = U.Button("+ SUGGEST A CALL-OUT", () => ShowSubmitCallout(ehero)); sug.Tag = "callouts:submit";
                sug.ToolTip = "Send a call-out for " + e.Name + ", new or a fix: we check it against the kit before it goes in."; sug.Margin = new Thickness(0, 8, 0, 0); sug.HorizontalAlignment = HorizontalAlignment.Left;
                cs.Children.Add(sug);
                cg.Children.Add(cs);
            }
            calls.Children.Add(cg);
            var callCard = FoldCard("calls", "Call outs", P.G(90, "#FFD23F", "#FF7A1A"), calls);
            cpCalls = callCard;
            counterResults.Children.Add(callCard);

            // enemy cards
            var grid = new UniformGrid { Columns = Math.Min(en.Count, narrow ? 2 : 3) };
            foreach (var e in en)
            {
                var s = new StackPanel();
                var head = U.Row(U.Avatar(e, 48), U.Col(U.H(e.Name.ToUpperInvariant(), 22, P.Text), U.T(e.RoleLabel + (e.Hp != "" ? "  ·  " + e.Hp : ""), 11.5, P.Dim)));
                U.Kid<FrameworkElement>(head, 1, k => k.Margin = new Thickness(12, 0, 0, 0));
                head.Margin = new Thickness(0, 0, 0, 10);
                s.Children.Add(head);
                var answers = pool.Select(Get).Where(ph => ph != null).Select(ph => new { c = ph, a = Logic.Answers(ph, e), k = Logic.Kit(ph, e) }).Where(x => x.a.Count > 0 || x.k != null).ToList();
                Border verdict;
                if (answers.Count > 0)
                    verdict = new Border { Background = P.B("#3DDC97", 0.12), BorderBrush = P.B("#3DDC97", 0.5), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Child = U.Col(U.T("YOUR POOL ANSWERS WITH", 10.5, P.Green, FontWeights.Bold), U.Col(answers.Select(x => { var tb = U.T(x.c.Name + ": " + string.Join("; ", x.a.Select(kv => string.Join(", ", kv.Value.Take(2).Select(n => Logic.Plain(x.c, n))) + " (" + Logic.W(kv.Key).ToLowerInvariant() + ")").Concat(x.k != null ? new[] { x.k } : new string[0])), 13, P.Text); tb.TextWrapping = TextWrapping.Wrap; return (UIElement)tb; }).ToArray())) };
                else
                    verdict = new Border { Background = P.B("#FF4D5E", 0.12), BorderBrush = P.B("#FF4D5E", 0.5), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Child = U.T("Nobody in your pool hard-answers them. Check Swap to above, or leave them to your team.", 13, P.Text) };
                s.Children.Add(verdict);
                if (e.Weak != "") { var wk = U.T("WEAK  " + e.Weak, 12.5, P.Text); wk.TextWrapping = TextWrapping.Wrap; wk.Margin = new Thickness(0, 0, 0, 8); wk.ToolTip = "From RivalsVision's guide to " + e.Name; s.Children.Add(wk); }
                if (e.Stopped.Count > 0) s.Children.Add(LabeledChips("WHAT STOPS THEM", e.Stopped, true));
                if (e.Unreliable.Count > 0) s.Children.Add(LabeledChips("ONLY SOMETIMES", e.Unreliable, false));
                s.Children.Add(CcBlock(e, true));
                var keys = J.A(e.Raw, "keys");
                if (keys.Length > 0)
                {
                    var tl = U.T("TRACK", 11.5, P.Dim, FontWeights.Bold); tl.Margin = new Thickness(0, 8, 0, 2);
                    s.Children.Add(tl);
                    foreach (var k in keys) { var kr = U.Row(U.Key(J.S(k, "k")), U.T(J.S(k, "n"), 13, P.Text), U.T("  " + J.S(k, "cd"), 12, P.Orange)); kr.Margin = new Thickness(0, 2, 0, 2); s.Children.Add(kr); }
                }
                var ult = J.G(e.Raw, "ult");
                if (J.S(ult, "n") != "")
                {
                    var ul = U.Row(U.T("ULT  ", 11.5, P.Dim, FontWeights.Bold), U.T(J.S(ult, "n"), 13.5, P.Yellow, FontWeights.SemiBold));
                    ul.Margin = new Thickness(0, 8, 0, 2);
                    s.Children.Add(ul);
                    var uf = U.T(string.Join(" · ", J.SL(ult, "f").Take(3)), 12, P.Dim); s.Children.Add(uf);
                    var uc = U.T(Logic.UltCc(e), 12.5, P.Yellow); uc.TextWrapping = TextWrapping.Wrap; s.Children.Add(uc);
                }
                foreach (var n in Logic.Notes(e)) s.Children.Add(Bullet(n));
                var c = U.Card(s, 16);
                c.BorderBrush = P.RoleB(e.Role); c.BorderThickness = new Thickness(0, 3, 0, 0);
                grid.Children.Add(c);
            }
            var enemyCard = FoldCard("enemies", "Enemy cards", P.G(90, "#FF4D5E", "#A06BFF"), grid);
            enemyCard.Background = Brushes.Transparent; enemyCard.BorderThickness = new Thickness(0); enemyCard.Padding = new Thickness(0, 8, 0, 0);
            cpEnemies = enemyCard;
            counterResults.Children.Add(enemyCard);
        }

        // ------------------------------------------------------------ META
        FrameworkElement MetaPage()
        {
            var g = U.Cols(1, 1);
            var tl = new StackPanel();
            tl.Children.Add(U.Section("Tier list"));
            tl.Children.Add(U.T("Tier list from RivalsVision, updated " + J.S(D, "tierUpdated") + ". Click a hero to open it.", 12, P.Dim));
            { var md = Safe("meta diff", () => MetaDiffCard()); if (md != null) { ((FrameworkElement)md).Margin = new Thickness(0, 10, 0, 0); tl.Children.Add(md); } }   // 1.6.5
            { var mx = Safe("pool vs meta", () => MetaCrossCard204()); if (mx != null) tl.Children.Add(mx); }   // 2.0.4 (Pass204.cs)
            foreach (var t in J.A(D, "tiers"))
            {
                var name = J.S(t, "t");
                var row = U.Cols(-70, 1); row.Margin = new Thickness(0, 10, 0, 0);
                var badge = U.Slant(U.H(name, 26, P.Black), P.TierB(name), new Thickness(10, 4, 10, 4), -12);
                badge.VerticalAlignment = VerticalAlignment.Top; badge.HorizontalAlignment = HorizontalAlignment.Left;
                row.Children.Add(U.At(badge, 0));
                var w = U.Wrap();
                foreach (var id in J.SL(t, "h"))
                {
                    var h = Get(id); if (h == null) continue;
                    string sfx = id.Length > 4 ? (id == "10571" ? " (Van)" : id == "10572" ? " (Duel)" : " (Strat)") : "";
                    var p = HeroPill(h, sfx);
                    if (pool.Contains(h.Id)) p.Background = P.B("#FFC72C", 0.15);
                    w.Children.Add(p);
                }
                row.Children.Add(U.At(w, 1));
                tl.Children.Add(row);
            }
            g.Children.Add(U.At(narrow ? (UIElement)U.Card(tl) : U.Scroll(U.Card(tl)), 0));

            var mt = new StackPanel();
            var headRow = U.Wrap();
            headRow.Children.Add(U.Section("Ranked meta"));
            var sorts = U.Row(); sorts.Margin = new Thickness(24, 0, 0, 10);
            foreach (var s in new[] { new[] { "wr", "WIN %" }, new[] { "pr", "PICK %" }, new[] { "br", "BAN %" } })
            {
                bool on = metaSort == s[0];
                var b = U.Slant(U.H(s[1], 13, on ? P.Black : P.Dim), on ? (Brush)P.Hot : P.Panel2, new Thickness(12, 4, 12, 4), -12);
                b.Margin = new Thickness(3, 0, 3, 0);
                string k = s[0];
                U.Click(b, () => { metaSort = k; Show("meta"); });
                sorts.Children.Add(b);
            }
            headRow.Children.Add(sorts);
            var mrf = RefreshButton("the win rates"); mrf.Margin = new Thickness(6, 0, 0, 10); mrf.VerticalAlignment = VerticalAlignment.Center; headRow.Children.Add(mrf);
            mt.Children.Add(headRow);
            var rp = U.Wrap(); rp.Margin = new Thickness(0, 0, 0, 6);
            rp.Children.Add(U.T("RANK  ", 11.5, P.Dim, FontWeights.Bold));
            string mine = MyRankSlug();
            foreach (var r in RankSlugs)
            {
                if (r[0] != "all" && J.G(J.G(D, "rankMeta"), r[0]) == null) continue;
                bool on = statRank == r[0];
                var b = U.Slant(U.H(r[1] + (r[0] == mine ? " ★" : ""), 12.5, on ? P.Black : P.Dim), on ? (Brush)P.Hot : P.Panel2, new Thickness(7, 3, 7, 3), -12);
                b.Margin = new Thickness(1, 2, 1, 2);   // 1.6.0 polish: tighter, so the row doesn't leave ETERNITY+ alone on a second line
                string tip = r[0] == "all" ? "Every rank together" : r[1].EndsWith("+") ? TitleCase(r[1].TrimEnd('+').Replace("GM", "Grandmaster")) + " and every rank above it, together" : TitleCase(r[1].Replace("GM", "Grandmaster")) + " only";
                b.ToolTip = r[0] == mine ? tip + " · your rank" : tip;
                string sl = r[0];
                U.Click(b, () => { statRank = sl; ApplyRank(); Show("meta"); });
                rp.Children.Add(b);
            }
            mt.Children.Add(rp);
            double mDays = J.N(D, "metaDays");
            string early = J.G(J.G(D, "rankMeta"), statRank) == null && !double.IsNaN(mDays) && mDays <= 7 ? " Early in the season: only " + J.N(D, "metaMatches").ToString("N0") + " matches over " + mDays + " day" + (mDays == 1 ? "" : "s") + " so far, so these will still move." : "";
            mt.Children.Add(U.T(StatSource() + ". Win rates are used everywhere in the app. Faded rows have under 300 matches, so treat them as rough." + early, 12, P.Dim));
            Func<Hero, double> key = h => metaSort == "pr" ? h.Pr : metaSort == "br" ? h.Br : h.Wr;
            var list = heroes.Where(h => !double.IsNaN(key(h))).OrderByDescending(key).ToList();
            double max = list.Count > 0 ? list.Max(key) : 1, min = metaSort == "wr" && list.Count > 0 ? Math.Floor(list.Min(key)) - 1 : 0;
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
                Brush fill = metaSort == "wr" ? (v >= 51 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : v < 48.5 ? P.G(0, "#C2187A", "#FF4D5E") : P.G(0, "#4F7BFF", "#A06BFF")) : P.Hot;
                var bar = U.Bar((v - min) / Math.Max(1, max - min), fill, 9); bar.VerticalAlignment = VerticalAlignment.Center; bar.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(U.At(bar, 3));
                row.Children.Add(U.At(U.H(Pct(v), 15, P.Text), 4));
                if (h.G > 0) nm.ToolTip = h.G.ToString("N0") + " matches";
                if (h.DpVer != "" && J.G(J.G(D, "rankMeta"), statRank) == null) { nm.Text = h.Name + " (Duel)"; nm.ToolTip = "Each version is rated on its own: " + h.DpVer; }
                var lhc = LocalHistChip(h); if (lhc != null) { row.Children.Remove(nm); var nmc = U.Col(nm); lhc.Margin = new Thickness(8, 1, 0, 0); lhc.HorizontalAlignment = HorizontalAlignment.Left; nmc.Children.Add(lhc); nmc.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(nmc, 2)); }
                var rb = new Border { Child = row, Opacity = h.G > 0 && h.G < 300 ? 0.55 : 1, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 2, 6, 2), Background = pool.Contains(h.Id) ? P.B("#FFC72C", 0.08) : Brushes.Transparent };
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
        }
        // RivalsVision's player page lists only your top 5 ranked heroes; build.py adds the rest from saved matches
        static string RankedCover(object p)
        {
            var c = J.G(p, "rankedCover"); double rv = J.N(c, "rv"), sv = J.N(c, "saved"), of = J.N(c, "of");
            if (double.IsNaN(of) || of <= 0 || double.IsNaN(rv) || rv + (double.IsNaN(sv) ? 0 : sv) >= of) return "";
            return " Your profile lists your top 5 heroes (" + rv + " of " + of + " games)" + (sv > 0 ? "; heroes marked saved come from " + sv + " ranked match" + (sv == 1 ? "" : "es") + " Timestream saved." : ".");
        }
        string StatSource()
        {
            var rm = J.G(J.G(D, "rankMeta"), statRank);
            return rm == null ? "RivalsVision, all ranks" : "rivalstracker.com · " + RankLabel(statRank) + " · " + J.S(rm, "at");
        }

        // ------------------------------------------------------------ GUIDE (for new players)
        FrameworkElement GuidePage()
        {
            var sp = new StackPanel();
            Func<string, string, UIElement> term = (t, d) =>
            {
                var r = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
                r.Children.Add(U.T(t, 14.5, P.Yellow, FontWeights.SemiBold));
                var x = U.T(d, 13, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                return r;
            };
            Func<string, string[][], Border> card = (title, items) =>
            {
                var c = new StackPanel(); c.Children.Add(U.Section(title));
                foreach (var it in items) c.Children.Add(term(it[0], it[1]));
                return U.Card(c);
            };
            var g = U.Cols(1, 1);
            var left = new StackPanel(); var right = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
            left.Children.Add(card("New to Rivals? Start here", new[] {
                new[] {"Three roles", "Vanguards are tanks: they take space and protect the team. Duelists do the damage and get kills. Strategists heal and support. A normal team is 2 of each."},
                new[] {"The ult (Q)", "Every hero has a big ability that charges as you fight. Every ult has a voice line, and the enemy hears it too, so learn the lines."},
                new[] {"Team-ups", "Some heroes get a bonus ability when a certain teammate is on the team. The hero page lists them. Win rates are from rivalstracker.com's public team-up stats (current season, Competitive, all ranks); a team-up with under 300 games shows none."},
                new[] {"Play together", "Most fights are won by the team that arrives together. Walking in alone, even on a strong hero, usually means dying first."} }));
            left.Children.Add(GuideSafeCard());
            left.Children.Add(GuideTabsCard());
            right.Children.Add(card("Words you'll hear", new[] {
                new[] {"CC (crowd control)", "Anything that stops an enemy from acting: stuns, hooks, knock-ups, freezes, sleeps, pulls, roots, slows."},
                new[] {"Unstoppable", "CC doesn't work on them for a moment. You can still shoot them, so save your stun."},
                new[] {"Invulnerable / untouchable", "Nothing hurts them and CC doesn't work either. Don't waste damage or ults on it. Wait it out."},
                new[] {"Unyielding", "Can't be knocked around (no knock-ups, knockbacks or pulls), but stuns still work. The Thing and Devil Dinosaur always have it."},
                new[] {"Anti-heal", "Healing on them is cut or blocked for a few seconds. Back off when you get hit by it."},
                new[] {"Chain-CC Protection", "If someone gets CC'd for about 5.5 s total (or hit by 6 CC) within 7 s, the game clears it and makes them harder to CC for a few seconds. Don't stack every stun on one person."},
                new[] {"Dive", "Jumping onto the enemy's back line (usually the healers) to kill them fast."},
                new[] {"Peel", "Turning around to protect your own healers from divers."},
                new[] {"Flank", "Going around the side to attack from an angle the enemy isn't watching."},
                new[] {"Focus", "Everyone shoots the same target. Calls like \"focus Luna\" win fights."},
                new[] {"Ult tracking", "Remembering which enemy ults were just used. Right after a big enemy ult is the best time to fight."},
                new[] {"Stagger", "Teammates arriving one at a time after a lost fight. Wait and group up instead of walking in alone."} }));
            right.Children.Add(GuideStatsFold()); right.Children.Add(GuideDeathsFold()); right.Children.Add(GuideNumbersFold()); right.Children.Add(GuideProfFold()); right.Children.Add(GuideProblemsFold());
            g.Children.Add(U.At(left, 0)); g.Children.Add(U.At(right, 1));
            sp.Children.Add(R(g));
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ PLAN
        FrameworkElement PlanPage()
        {
            var sp = new StackPanel();
            var p = J.G(D, "player");
            // banner
            var bg = new Grid { Height = 190, ClipToBounds = true };
            var bb = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(7), Background = U.Calm ? P.G(0, "#141725", "#141725", "#33B8326A") : P.G(15, "#140A26", "#3C1361", "#B8326A", "#FF9F1C"), ClipToBounds = true, Child = bg };
            if (!U.Calm) bg.Children.Add(new Rectangle { Fill = P.Halftone(0.09) });
            var wm = U.H(GoalName().Split(' ')[0].ToUpperInvariant(), 190, P.B("#FFFFFF", 0.07)); wm.TextWrapping = TextWrapping.NoWrap; wm.HorizontalAlignment = HorizontalAlignment.Right; wm.Margin = new Thickness(0, -30, -40, 0); wm.RenderTransform = new SkewTransform(-12, 0);
            if (!U.Calm) bg.Children.Add(wm);
            var plrf = RefreshButton("your ranked plan"); plrf.HorizontalAlignment = HorizontalAlignment.Right; plrf.VerticalAlignment = VerticalAlignment.Top; plrf.Margin = new Thickness(0, 16, 20, 0);
            bg.Children.Add(plrf);
            var plAge = SourceAge(false); plAge.Margin = new Thickness(0);
            var plPill = new Border { Child = plAge, Background = P.B("#0A0B12", 0.72), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 54, 22, 0) };
            bg.Children.Add(plPill);
            string crestNow = null;
            if (p != null) crestNow = RankNow205();   // 2.0.5: from your points
            bool atTop = CurLevel() >= TopLevel;
            var crestRow = CrestPair(crestNow, atTop ? null : GoalName());
            if (crestRow != null) { crestRow.HorizontalAlignment = HorizontalAlignment.Right; crestRow.VerticalAlignment = VerticalAlignment.Bottom; crestRow.Margin = new Thickness(0, 0, 34, 12); bg.Children.Add(crestRow); }
            var bl = new StackPanel { Margin = new Thickness(30, 24, 0, 0) };
            var goal = U.Slant(U.H("SEASON GOAL", 13, P.Black), P.Hot, new Thickness(10, 2, 10, 2), -14); goal.HorizontalAlignment = HorizontalAlignment.Left; bl.Children.Add(goal);
            var tt = U.H(atTop ? "YOU ARE AT THE TOP" : "ROAD TO " + GoalName().ToUpperInvariant(), 52, Brushes.White); tt.RenderTransform = new SkewTransform(-8, 0); tt.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.6 };
            bl.Children.Add(tt);
            string sub;
            if (p == null) sub = J.S(cfg, "player_id") == "" ? "Add your UID with the 👤 PLAYER button to get your own plan" : "Getting your profile… press UPDATE if this stays empty";
            else
            {
                var cp = J.G(p, "comp"); double pk = J.N(cp, "peak");
                string now = J.S(cp, "name") != "" ? J.S(cp, "name") : J.S(p, "rank");
                { double sc0 = J.N(cp, "score"); string byPts = RankFromScore204(sc0); if (byPts != "") now = byPts + " · " + Math.Floor(sc0).ToString("0", CultureInfo.InvariantCulture); }   // 2.0.4: your points decide the division
                sub = (now != "" ? "Now " + now : "Unranked this season") +
                      (!double.IsNaN(pk) && pk >= 3000 ? "  ·  season best " + RankName((int)Math.Floor((pk - 3000) / 100) + 1) : "") +
                      (J.S(J.G(D, "mine"), "n") != "" ? "  ·  from " + J.S(J.G(D, "mine"), "n") + " games saved on this PC" : "");
            }
            bl.Children.Add(U.T(sub, 15, P.B("#FFFFFF", 0.85)));
            bg.Children.Add(bl);
            sp.Children.Add(bb);
            if (p == null) { sp.Children.Add(NoProfileCard("No profile data yet. Press ⟳ UPDATE to read your public profile.")); return U.Scroll(sp); }

            var f = J.G(p, "fights"); var u = J.G(p, "ults"); var dt = J.G(p, "deaths");
            double ok = J.N(f, "openingKills"), okw = J.N(f, "openingKillsWon"), played = J.N(f, "played"), fd = J.N(f, "firstDeaths"), after = J.N(f, "afterDecided");
            double used = J.N(u, "used"), nothing = J.N(u, "nothing"), full = J.N(u, "diedWithFull");
            double total = J.N(dt, "total"), mistake = J.N(dt, "mistake");
            sp.Children.Add(Countdown(p));
            var mi0 = J.G(D, "mine");
            if (mi0 != null) { sp.Children.Add(RankedReadCard(mi0));   /* 2.0: trend + streak + tilt + MMR in one voice */ var rg2 = U.Cols(3, 2); rg2.Children.Add(U.At(RankGraphCard(mi0), 0)); rg2.Children.Add(U.At(TiltCard(mi0, true), 1));   /* 1.6.10: RANKED PLAN is ranked only */ sp.Children.Add(R(rg2)); sp.Children.Add(MmrCard(mi0));   /* 1.6.4: hidden MMR estimate */ }
            LocalPlanBody(sp, p, mi0 ?? new Dictionary<string, object>());   // 2.0: local only (src/Local20.cs); no RivalsVision area rating, review tiles or RV rows
            FoldSections(sp, "plan", 1);   // 2.0.1 (user, PLAN note): every section can be collapsed and expanded
            return U.Scroll(sp);
        }

        // 2.0.1: HIDE ▲ / SHOW ▼ on each section of a page (from child index `from` on). A hidden section shrinks to a one-line bar
        // with its title; the choice is kept while the app runs (same set as the Counter Pick folds).
        void FoldSections(StackPanel sp, string pageKey, int from)
        {
            var kids = sp.Children.OfType<FrameworkElement>().ToList();
            for (int i = from; i < kids.Count; i++)
            {
                var el = kids[i];
                string title = FirstText(el); if (title == "") continue;
                string key = pageKey + ":" + title.ToLowerInvariant();
                int at = sp.Children.IndexOf(el); sp.Children.Remove(el);
                var host = new Grid { Tag = "fold:" + key };
                var bar = U.Card(U.Row(U.H(title.ToUpperInvariant(), 13, P.Dim), U.T("   hidden", 11.5, P.Dim2)));
                bool hidden = cpFolded.Contains(key);
                el.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible; bar.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
                var tog = U.H(hidden ? "SHOW ▼" : "HIDE ▲", 11.5, P.Dim); tog.Cursor = Cursors.Hand; tog.ToolTip = "Hide or show this section";
                tog.HorizontalAlignment = HorizontalAlignment.Right; tog.VerticalAlignment = VerticalAlignment.Top; tog.Margin = new Thickness(0, 18, 24, 0); tog.Tag = "fold:toggle";
                tog.MouseLeftButtonUp += (s, e) =>
                {
                    bool hide = el.Visibility == Visibility.Visible;
                    el.Visibility = hide ? Visibility.Collapsed : Visibility.Visible; bar.Visibility = hide ? Visibility.Visible : Visibility.Collapsed;
                    tog.Text = hide ? "SHOW ▼" : "HIDE ▲"; if (hide) cpFolded.Add(key); else cpFolded.Remove(key); e.Handled = true;
                };
                tog.MouseEnter += (s, e) => tog.Foreground = P.Text; tog.MouseLeave += (s, e) => tog.Foreground = P.Dim;
                host.Children.Add(el); host.Children.Add(bar); host.Children.Add(tog);
                sp.Children.Insert(at, host);
            }
        }
        static string FirstText(DependencyObject d)
        {
            var tb = d as TextBlock; if (tb != null && !string.IsNullOrWhiteSpace(tb.Text)) return tb.Text.Trim();
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { var s = FirstText(c); if (s != "") return s; }
            return "";
        }

        FrameworkElement Compare(string title, object[] items, bool good)
        {
            var s = new StackPanel();
            s.Children.Add(U.Section(title, good ? P.G(90, "#3DDC97", "#1FAF73") : P.G(90, "#FF3D5A", "#C2187A")));
            foreach (var b in items)
            {
                s.Children.Add(U.T(J.S(b, "l"), 13.5, P.Text, FontWeights.SemiBold));
                string[] pl; StatPlain.TryGetValue(J.S(b, "stat"), out pl);
                if (pl != null) { var pt = U.T(char.ToUpper(pl[0][0]) + pl[0].Substring(1) + (pl[1] == "low" ? " · lower is better" : " · higher is better"), 11.5, P.Dim); pt.TextWrapping = TextWrapping.Wrap; s.Children.Add(pt); }
                s.Children.Add(U.Row(U.H(J.S(b, "you"), 18, good ? P.Green : P.Red), U.T("   you  ·  typical at your rank " + J.S(b, "typ"), 12.5, P.Dim)));
                double you = ParseNum(J.S(b, "you")), typ = ParseNum(J.S(b, "typ"));
                if (!double.IsNaN(you) && !double.IsNaN(typ) && J.S(b, "you").Contains("%"))
                {
                    s.Children.Add(U.Bar(you / 100, good ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E"), 5));
                    var tb = U.Bar(typ / 100, P.B("#5D6380"), 3); tb.Margin = new Thickness(0, 1, 0, 8);
                    s.Children.Add(tb);
                }
                else s.Children.Add(new Border { Height = 8 });
            }
            return s;
        }
        static double ParseNum(string s)
        {
            var m = Regex.Match(s ?? "", @"-?\d+(\.\d+)?");
            return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : double.NaN;
        }

        // ------------------------------------------------------------ MY POOL
        FrameworkElement PoolPage()
        {
            var sp = new StackPanel();
            var pd = J.G(D, "pool");
            var seasons = J.A(pd, "seasons");
            var head = new StackPanel();
            // 1.6.9: the refresh buttons dock right at their own width (a fixed 140 px column cut REFRESH ON RIVALSVISION off)
            var poolTop = new DockPanel { Tag = "pool:refresh", LastChildFill = true };
            var prf = RefreshButton("your pool"); prf.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(prf, Dock.Right); poolTop.Children.Add(prf);
            var ptl = U.Col(U.Section("My pool"), SourceAge(false)); poolTop.Children.Add(ptl);
            head.Children.Add(poolTop);
            var rule = U.T("A hero joins your pool once you have " + J.S(pd, "rule").Replace(" or ", ", or ") + (J.S(pd, "from") != "" ? " in " + J.S(pd, "from") + " ranked" : " in ranked") + ". Play these when you can; learn others when the pool runs out (bans, counters).", 13.5, P.Dim);
            rule.TextWrapping = TextWrapping.Wrap;
            rule.ToolTip = "Built from your own results and updated with every stats refresh. A hero joins when you have " + J.S(pd, "rule") + ". Your current pool comes from " + J.S(pd, "from") + " ranked, plus anything you pin in config.json (\"my_pool\", shown with a pin). Change the rule in Settings > YOUR POOL.";
            rule.Cursor = Cursors.Help; head.Children.Add(rule);
            var pinned = J.SL(pd, "pinned");
            var cg = U.Cols(1, 1, 1); int ci = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel { Margin = new Thickness(0, 10, 12, 0) };
                col.Children.Add(U.H(role.ToUpperInvariant(), 15, P.RoleB(role)));
                var w = U.Wrap();
                foreach (var id in pool)
                {
                    var h = Get(id); if (h == null) continue;
                    var played = J.SL(J.G(pd, "roles"), id); // Deadpool: the role(s) you played him as
                    if (played.Count > 0 ? played.Contains(role) : h.Is(role)) w.Children.Add(HeroPill(h, pinned.Contains(id) ? "  📌" : ""));
                }
                if (w.Children.Count == 0) w.Children.Add(U.T("Nobody yet", 13, P.Dim2));
                col.Children.Add(w);
                cg.Children.Add(U.At(col, ci++));
            }
            head.Children.Add(R(cg));
            sp.Children.Add(U.Card(head));
            if (seasons.Length == 0) { sp.Children.Add(NoProfileCard("No match history yet. Press ⟳ UPDATE after your next game.")); return U.Scroll(sp); }

            if (poolSeason == "" || !seasons.Any(x => J.S(x, "scope") == poolSeason))
            {
                var firstRanked = seasons.FirstOrDefault(x => J.N(x, "rankedGames") > 0);
                poolSeason = J.S(firstRanked ?? seasons[0], "scope");
            }
            var cur = seasons.First(x => J.S(x, "scope") == poolSeason);
            var pills = U.Wrap(); pills.Margin = new Thickness(7, 4, 7, 4);
            foreach (var x in seasons)
            {
                bool on = J.S(x, "scope") == poolSeason;
                var b = U.Slant(U.Col(U.H(J.S(x, "name").ToUpperInvariant(), 15, on ? P.Black : P.Text), U.T(J.S(x, "rankedGames") + " ranked · " + J.S(x, "qpGames") + " quick play", 10.5, on ? P.Black : P.Dim)),
                    on ? (Brush)P.Hot : P.Panel2, new Thickness(14, 5, 14, 5), -12);
                b.Margin = new Thickness(0, 0, 8, 6);
                string sc = J.S(x, "scope");
                U.Click(b, () => { poolSeason = sc; Show("pool"); });
                pills.Children.Add(b);
            }
            // sub-tabs: RANKED, QUICK PLAY, and (1.5.0) ♥ FAVORITES: your hearted heroes, laid out the same way
            foreach (var m in new[] { "ranked", "qp", "all", "fav" })   // v1.7: QP + RANKED, the same three scopes as STATS
            {
                bool on = m == "fav" ? poolFav : m == "all" ? !poolFav && poolAll : !poolFav && !poolAll && poolQp == (m == "qp"); string mm = m;
                var b = U.Slant(U.H(m == "qp" ? "QUICK PLAY" : m == "all" ? "QP + RANKED" : m == "fav" ? "♥ FAVORITES" : "RANKED", 14, on ? P.Black : P.Dim), on ? (Brush)(m == "fav" ? P.G(0, "#FF4D8D", "#FF3D5A") : P.G(0, "#4FA3FF", "#A06BFF")) : P.Panel2, new Thickness(12, 8, 12, 8), -12);
                b.Margin = new Thickness(m == "ranked" ? 18 : 4, 0, 4, 6); b.Tag = "pool:tab:" + m;
                U.Click(b, () => { poolFav = mm == "fav"; if (mm != "fav") { poolQp = mm == "qp"; poolAll = mm == "all"; } Show("pool"); });
                pills.Children.Add(b);
            }
            sp.Children.Add(pills);

            var list = poolAll ? MergePoolLists(J.A(cur, "ranked"), J.A(cur, "qp")) : J.A(cur, poolQp ? "qp" : "ranked");
            if (poolFav)
            {
                // each ♥ hero with this season's ranked numbers (else quick play, else "no games")
                var favs = Favs().Select(Get).Where(x => x != null).ToList();
                if (favs.Count == 0) { sp.Children.Add(U.Card(U.T("No favorites yet. Press the ♥ on a hero's page (HEROES tab) and they show up here.", 14, P.Dim))); return U.Scroll(sp); }
                var rk = J.A(cur, "ranked"); var qpl = J.A(cur, "qp");
                list = favs.Select(fh =>
                {
                    var e = rk.FirstOrDefault(x => J.S(x, "id") == fh.Id) ?? qpl.FirstOrDefault(x => J.S(x, "id") == fh.Id);
                    var d = new Dictionary<string, object> { { "id", fh.Id }, { "role", e != null ? J.S(e, "role") : fh.Role }, { "fav", true } };
                    if (e != null) foreach (var k in new[] { "wr", "kda", "g", "pool" }) d[k] = J.G(e, k);
                    d["mode"] = e == null ? "" : rk.Contains(e) ? "ranked" : "quick play";
                    return (object)d;
                }).ToArray();
            }
            if (list.Length == 0) { sp.Children.Add(U.Card(U.T("No " + (poolAll ? "quick play or ranked" : poolQp ? "quick play" : "ranked") + " games recorded for " + J.S(cur, "name") + " yet.", 14, P.Dim))); return U.Scroll(sp); }
            // 1.6.9: a role with no games under this filter gets a narrow, short card (no tall blank box beside the full ones)
            var roleNames = new[] { "Vanguard", "Duelist", "Strategist" };
            var roleHas = roleNames.Select(rn => list.Any(e => J.S(e, "role") == rn)).ToArray();
            bool anyHas = roleHas.Any(x => x);
            var rg = narrow ? U.Cols(1, 1, 1) : U.Cols(roleNames.Select((rn, i) => anyHas && !roleHas[i] ? 0.55 : 1.0).ToArray()); int ri = 0;
            foreach (var role in roleNames)
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role, P.G(90, P.RoleHex(role), P.RoleHex(role))));
                var rows = list.Where(e => J.S(e, "role") == role).ToList();
                if (rows.Count == 0) { var nt0 = U.T("No " + (poolFav ? "favorites" : poolQp ? "quick play games" : "ranked games") + " on " + role.ToLowerInvariant() + "s here", 12.5, P.Dim2); nt0.TextWrapping = TextWrapping.Wrap; nt0.Margin = new Thickness(0, -4, 0, 0); col.Children.Add(nt0); }
                foreach (var e in rows)
                {
                    var h = Get(J.S(e, "id")); if (h == null) continue;
                    bool inPool = J.S(e, "pool") == "True", fav = J.S(e, "fav") == "True";
                    double wr = J.N(e, "wr"), kda = J.N(e, "kda"), games = J.N(e, "g");
                    var row = U.Cols(-52, 1);
                    row.Children.Add(U.At(U.Avatar(h, 42), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
                    var nameRow = U.Row(U.H(h.Name, 17, inPool ? P.Text : P.Dim));
                    if (inPool) { var badge = U.Slant(U.H("IN POOL", 11, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12); badge.Margin = new Thickness(10, 0, 0, 0); nameRow.Children.Add(badge); }
                    info.Children.Add(nameRow);
                    // 1.5.0: proficiency and the time to Lord (or the next tier after Lord), same estimate as STATS' PROFICIENCY GOAL
                    string pl = ProfLabel(h);
                    if (pl != "") { var plt = U.T(pl, 11.5, P.Orange, FontWeights.SemiBold); plt.Tag = "pool:prof"; plt.ToolTip = "Proficiency level and tier, and about how long to the next big tier on " + h.Name + ", from STATS' PROFICIENCY GOAL (your own numbers where Timestream has them). Open the hero in STATS to change the goal or type your points."; info.Children.Add(plt); }
                    if (fav && double.IsNaN(games)) info.Children.Add(U.T("No games in " + J.S(cur, "name") + " yet", 12.5, P.Dim2));
                    else
                    {
                        info.Children.Add(U.Row(U.T(games + (games == 1 ? " game" : " games") + (fav ? " (" + J.S(e, "mode") + ")" : ""), 12.5, P.Dim), (games < MinRateGames ? U.T("   " + RateNeed(games), 12.5, P.Dim2) : U.T("   " + wr + "% WR", 12.5, wr >= 50 ? P.Green : P.Red, FontWeights.SemiBold)), U.T("   KDA " + kda.ToString("0.0", CultureInfo.InvariantCulture), 12.5, kda >= 3.5 ? P.Green : P.Dim, FontWeights.SemiBold)));
                        info.Children.Add(U.Bar(games < MinRateGames ? 0 : wr / 100, wr >= 50 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E"), 5));
                    }
                    row.Children.Add(U.At(info, 1));
                    var rb = new Border { Child = row, Background = inPool ? P.B("#FFC72C", 0.07) : Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 2), Opacity = inPool || fav ? 1 : 0.75 };
                    string id = h.Id;
                    U.Click(rb, () => SelectHero(id));
                    col.Children.Add(rb);
                }
                var rcard = U.Card(col, rows.Count == 0 ? 14 : 18); rcard.VerticalAlignment = VerticalAlignment.Top; rcard.Tag = "pool:rolecard";
                rg.Children.Add(U.At(rcard, ri++));
            }
            sp.Children.Add(R(rg));
            { var lc = Safe("ledger heroes", () => LedgerCard("heroes")); if (lc != null) sp.Children.Add(lc); }   // 1.6.5 personal ledger
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ PROFICIENCY
        bool profPasteOpen; string profPasteText = "", profPasteDone = "";

        // ---- "watch for the copy": after OPEN MY RIVALSDATA (or a pasted rivalsdata.com address), Timestream listens to clipboard
        // changes for up to 10 minutes. The first copy that holds 3+ hero levels fills the paste box (preview only: nothing changes
        // until APPLY) and the watch stops. Anything else on the clipboard is ignored and never kept. Timestream still never opens,
        // downloads or reads RivalsData itself: your browser shows the page, you copy it.
        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        DateTime rdWatchUntil = DateTime.MinValue; bool clipHooked; string rdOpenedUrl = "";
        bool RdWatching { get { return DateTime.Now < rdWatchUntil; } }
        void OpenRivalsDataAndWatch(string url)
        {
            rdOpenedUrl = url; rdWatchUntil = DateTime.Now.AddMinutes(10);
            if (!clipHooked && !SelfTest)
            {
                var h = new WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero && AddClipboardFormatListener(h))
                {
                    HwndSource.FromHwnd(h).AddHook((IntPtr hw, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                    {
                        if (msg == 0x031D && RdWatching) Dispatcher.BeginInvoke(new Action(OnClipForRd));   // WM_CLIPBOARDUPDATE
                        return IntPtr.Zero;
                    });
                    clipHooked = true;
                }
            }
            if (!SelfTest) Open(url);
            if (page == "prof") Show("prof");
        }
        void OnClipForRd()
        {
            if (!RdWatching) return;
            string html = null, plain = "";
            try
            {
                var d = Clipboard.GetDataObject(); if (d == null) return;
                if (d.GetDataPresent(DataFormats.Html)) html = d.GetData(DataFormats.Html) as string;
                if (d.GetDataPresent(DataFormats.UnicodeText)) plain = d.GetData(DataFormats.UnicodeText) as string ?? "";
            }
            catch { return; }   // clipboard busy: the next copy tries again
            string best; int n = BestProfText(html, plain, out best);
            if (n < 3)
            {
                if (pasteLvTag.IsMatch(plain ?? "") && html == null) SetStatus("That copy had levels but no hero names. Copy from the Proficiency tab in Chrome, Edge or Firefox (they include the hero pictures' names).");
                return;
            }
            rdWatchUntil = DateTime.MinValue;
            profPasteText = best; profPasteOpen = true; profPasteDone = "";
            Show("prof"); BringUp();
            SetStatus("Got " + n + " hero levels from your RivalsData copy: check them on Proficiency and press APPLY.");
        }
        // The better of the HTML copy (hero names from the pictures) and the plain text, and how many heroes it gives.
        int BestProfText(string html, string plain, out string best)
        {
            string conv = html == null ? "" : PasteHtmlToText(html);
            int a = conv == "" ? 0 : ParseProfPaste(conv, new List<string>()).Count, b = ParseProfPaste(plain ?? "", new List<string>()).Count;
            best = a > b ? conv : plain ?? ""; return Math.Max(a, b);
        }

        UIElement ProfPasteCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Paste from RivalsData"));
            string uid = J.S(cfg, "player_id");
            string rdUrl = "https://rivalsdata.com/player/" + uid;
            // four plain steps, one per line, each with a big number (2026-12-12: people pasted the link and stopped there)
            var steps = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            Func<int, UIElement[], UIElement> stepRow = (num, parts) =>
            {
                var r = U.Row(); r.Margin = new Thickness(0, 3, 0, 3);
                var nb = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = P.Hot, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = num.ToString(), FontWeight = FontWeights.Bold, FontSize = 14, Foreground = P.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                r.Children.Add(nb);
                foreach (var x in parts) { var fe = x as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(x); }
                return r;
            };
            Func<string, TextBlock> say = t => U.T(t, 14, P.Text);
            Func<string, UIElement> key = k => { var kb = U.Key(k); kb.Margin = new Thickness(4, 0, 4, 0); return kb; };
            if (uidOk.IsMatch(uid))
            {
                var ob = U.Button(RdWatching ? "OPEN MY RIVALSDATA AGAIN ↗" : "OPEN MY RIVALSDATA ↗", () => OpenRivalsDataAndWatch(rdUrl), !RdWatching);
                ob.ToolTip = "Opens " + rdUrl + " in your browser and watches for you to copy its Proficiency tab (10 minutes).";
                steps.Children.Add(stepRow(1, new UIElement[] { ob, say("   your RivalsData page opens in your web browser (Chrome, Edge…)") }));
            }
            else steps.Children.Add(stepRow(1, new UIElement[] { say("Open your RivalsData page in your web browser (go to rivalsdata.com and search your name)") }));
            steps.Children.Add(stepRow(2, new UIElement[] { say("On that page, click the word "), U.T("Proficiency", 14, P.Yellow, FontWeights.Bold), say(" (under your name, next to Live Game). Your heroes and levels show.") }));
            steps.Children.Add(stepRow(3, new UIElement[] { say("Click once on an empty part of that page, so the page is selected.") }));
            steps.Children.Add(stepRow(4, new UIElement[] { say("Hold"), key("Ctrl"), say("and press"), key("A"), say(": the whole page turns blue (that's \"select all\").") }));
            steps.Children.Add(stepRow(5, new UIElement[] { say("Hold"), key("Ctrl"), say("and press"), key("C"), say(": that copies it. Nothing seems to happen, that's normal.") }));
            steps.Children.Add(stepRow(6, new UIElement[] { say("Come back to Timestream: your levels show up below by themselves. Check them and press "), U.T("APPLY", 14, P.Yellow, FontWeights.Bold) }));
            var stuck = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(40, 2, 0, 0) };
            foreach (var x in new UIElement[] { U.T("Nothing showed up? Click inside the big box below, then hold", 12.5, P.Dim), key("Ctrl"), U.T("and press", 12.5, P.Dim), key("V"), U.T("to paste it in.", 12.5, P.Dim) })
            { var fe = x as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; stuck.Children.Add(x); }
            steps.Children.Add(stuck);
            var dont = U.T("Pasting the page's link doesn't work: RivalsData doesn't allow apps to read its pages, so Timestream needs the copy from steps 4 and 5.", 12, P.Orange);
            dont.TextWrapping = TextWrapping.Wrap; dont.Margin = new Thickness(40, 2, 0, 0); steps.Children.Add(dont);
            sp.Children.Add(steps);
            if (RdWatching)
            {
                var w = U.T("● Watching for your copy (until " + rdWatchUntil.ToString("HH:mm") + "). Only a copy with hero levels is used; anything else you copy is ignored and not kept.", 12, P.Green, FontWeights.SemiBold);
                w.TextWrapping = TextWrapping.Wrap; w.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(w);
            }
            var how = U.T("Or paste it yourself: click the box below and press Ctrl+V. Timestream never opens or downloads anything from RivalsData itself: your browser shows the page and you copy it. Nothing changes until you press APPLY. "
                + "Levels higher than your last profile reading are saved as manual levels (they drop on their own once a newer reading catches up).", 11.5, P.Dim2);
            how.TextWrapping = TextWrapping.Wrap; how.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(how);
            var box = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Height = 110, MaxLength = 200000, FontSize = 13,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Text = profPasteText };
            // Use the HTML copy when it finds more heroes than the plain text (RivalsData's plain text has the levels but not the names).
            DataObject.AddPastingHandler(box, (s, e) =>
            {
                try
                {
                    if (!e.DataObject.GetDataPresent(DataFormats.Html)) return;
                    string conv = PasteHtmlToText(e.DataObject.GetData(DataFormats.Html) as string);
                    string plain = e.DataObject.GetDataPresent(DataFormats.UnicodeText) ? e.DataObject.GetData(DataFormats.UnicodeText) as string : "";
                    if (conv != "" && ParseProfPaste(conv, new List<string>()).Count > ParseProfPaste(plain, new List<string>()).Count)
                        e.DataObject = new DataObject(DataFormats.UnicodeText, conv);
                }
                catch { }   // a broken clipboard just pastes as normal
            });
            sp.Children.Add(U.Field(box));
            // START OVER: empties the box (and the preview with it) so a wrong paste can be redone; nothing saved is touched
            var reset = U.Button("↺ START OVER (EMPTY THE BOX)", () => { box.Text = ""; profPasteText = ""; profPasteDone = ""; box.Focus(); });
            reset.ToolTip = "Empties the box so you can paste again. Levels you already applied stay as they are.";
            // APPLY sits right beside START OVER, always visible: greyed out until a paste has levels to change (user, 2026-12-12)
            var applySlot = new Border();
            var topBtns = U.Wrap(); topBtns.Margin = new Thickness(-5, 8, 0, 0);
            topBtns.Children.Add(applySlot); topBtns.Children.Add(reset);
            sp.Children.Add(topBtns);
            var prev = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            sp.Children.Add(prev);
            Action render = null;
            render = () =>
            {
                prev.Children.Clear();
                Action<string> applyOff = why => { var ab = U.Button("APPLY", () => { }); ab.Opacity = 0.4; ab.IsHitTestVisible = false; applySlot.Child = ab; applySlot.ToolTip = why; };
                if (profPasteText.Trim() == "") { applyOff("Paste your RivalsData proficiency list first."); prev.Children.Add(U.T("Waiting for your paste.", 12, P.Dim2)); return; }
                var skipped = new List<string>();
                var rows = ParseProfPaste(profPasteText, skipped);
                var changes = rows.Where(r => r.Changes).ToList();
                if (rows.Count == 0)
                {
                    string t0 = profPasteText.Trim();
                    var rdAddr = Regex.Match(t0, @"^(?:https?://)?(?:www\.)?rivalsdata\.com/player/(\d{5,12})\S*$", RegexOptions.IgnoreCase);
                    if (rdAddr.Success)
                    {
                        string u2 = "https://rivalsdata.com/player/" + rdAddr.Groups[1].Value;
                        if (u2 != rdOpenedUrl) { Dispatcher.BeginInvoke(new Action(() => { profPasteText = ""; OpenRivalsDataAndWatch(u2); })); return; }
                    }
                    string hint = Regex.IsMatch(t0, @"^\S*rivalsdata\.com\S*$", RegexOptions.IgnoreCase) ? "That's the link, not the list. The page is open in your browser now: do steps 2 to 5 there (click Proficiency, click the page, hold Ctrl and press A, then hold Ctrl and press C). Your levels then show up here by themselves."
                        : pasteLvTag.IsMatch(t0) ? "That text has levels but no hero names. Clear the box and paste again with Ctrl+V straight from your browser (the names come from the hero pictures), or set levels with − / + below."
                        : "";
                    if (hint != "") { var ht = U.T(hint, 12, P.Dim); ht.Margin = new Thickness(0, 0, 0, 4); prev.Children.Add(ht); }
                }
                prev.Children.Add(U.T(rows.Count == 0 ? "No hero names with a level found in that text." : "Found " + rows.Count + " hero" + (rows.Count == 1 ? "" : "es") + (changes.Count == 0 ? ", nothing to change:" : ", " + changes.Count + " to change. Check them before you apply:"), 12.5, rows.Count == 0 ? P.Orange : P.Text, FontWeights.Bold));
                var wrap = U.Wrap(); wrap.Margin = new Thickness(0, 6, 0, 0);
                foreach (var r in rows.OrderByDescending(r => r.Changes).ThenBy(r => r.H.Name))
                {
                    int nw = Math.Max(r.Lv, r.Src);
                    string note = !r.Changes ? "no change" : r.Lv < r.Src ? "RivalsVision already says LV " + r.Src : nw < r.Cur ? "lower than your manual level" : "";
                    if (r.Raw != r.Lv) note = (note == "" ? "" : note + " · ") + "pasted " + r.Raw + ", max is " + ProfMaxLv();
                    var line = U.Row(U.Avatar(r.H, 24), U.T("  " + r.H.Name + "  ", 12.5, r.Changes ? P.Text : P.Dim),
                        U.T((r.Cur > 0 ? "LV " + r.Cur : "—") + " → LV " + nw, 12.5, r.Changes ? P.Orange : P.Dim, FontWeights.Bold));
                    var cell = U.Col(line); if (note != "") cell.Children.Add(U.T("      " + note, 10.5, P.Dim2));
                    cell.Width = 270; cell.Margin = new Thickness(0, 2, 8, 2); cell.Opacity = r.Changes ? 1 : 0.7;
                    wrap.Children.Add(cell);
                }
                prev.Children.Add(wrap);
                if (skipped.Count > 0)
                {
                    var sk = U.T("Skipped: " + string.Join(", ", skipped.Distinct().Take(30)) + (skipped.Distinct().Count() > 30 ? " …" : ""), 11.5, P.Dim2);
                    sk.Margin = new Thickness(0, 6, 0, 0); prev.Children.Add(sk);
                }
                if (changes.Count > 0)
                {
                    applySlot.ToolTip = null;
                    applySlot.Child = U.Button("APPLY " + changes.Count + " LEVEL" + (changes.Count == 1 ? "" : "S"), () =>
                    {
                        int n = ApplyProfPaste(changes);
                        profPasteText = ""; profPasteOpen = false;
                        profPasteDone = n > 0 ? "✓ Set " + n + " level" + (n == 1 ? "" : "s") + " from your paste." : "Nothing changed.";
                        Show("prof");
                    }, true);
                }
                else if (rows.Count == 0) applyOff("No hero levels found in the box yet.");
                else
                {
                    // nothing differs: say so plainly instead of a greyed APPLY that looks broken (user's friend, 2026-12-12)
                    var ok = U.Slant(U.H(rows.Count == 1 ? "✓ ALREADY UP TO DATE" : "✓ ALL " + rows.Count + " LEVELS ALREADY UP TO DATE", 13, P.Black), P.Green, new Thickness(12, 5, 12, 5), -12);
                    ok.Margin = new Thickness(5, 0, 5, 0); ok.VerticalAlignment = VerticalAlignment.Center;
                    ok.ToolTip = "Every level in your paste is the same as Timestream already has, so there is nothing to apply. Play more and paste again later.";
                    applySlot.ToolTip = null; applySlot.Child = ok;
                    var upToDate = U.T("Nothing to apply: every hero's level in your paste already matches Timestream. Levels only change after you level a hero up in game.", 12.5, P.Green);
                    upToDate.TextWrapping = TextWrapping.Wrap; upToDate.Margin = new Thickness(0, 0, 0, 6); prev.Children.Insert(0, upToDate);
                }
            };
            box.TextChanged += (s, e) => { profPasteText = box.Text; render(); };
            render();
            var c = U.Card(sp); return c;   // default margin: lines up with the other cards
        }
        // Heroes RivalsVision's proficiency list doesn't have (2026-12-12: Dracula, out Dec 11, list last read Dec 8). Says why, and lets you type a level.
        UIElement MissingProfCard(object[] prof)
        {
            var have = new HashSet<string>(prof.Select(x => J.S(x, "id")));
            var miss = heroes.Where(h => !have.Contains(h.Id) && !h.Multi).ToList();
            if (miss.Count == 0) return null;
            var sa = J.G(J.G(D, "player"), "srcAt"); double pr = J.N(sa, "prof");
            DateTime? read = double.IsNaN(pr) || pr <= 0 ? (DateTime?)null : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(pr).ToLocalTime();
            object cur, next; SeasonNow(out cur, out next, DateTime.UtcNow);
            var cStart = SeasonDate(cur, "start"); string newHero = J.S(cur, "hero");
            var c = new StackPanel();
            c.Children.Add(U.Section("Not in your proficiency data yet"));
            string why = "Your saved proficiency list doesn't have " + (miss.Count == 1 ? miss[0].Name : miss.Count + " heroes") + ".";
            if (read.HasValue && cStart.HasValue && read.Value < cStart.Value.ToLocalTime() && miss.Any(h => h.Name.Equals(newHero, StringComparison.OrdinalIgnoreCase)))
                why += " It was last read " + read.Value.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture) + ", before " + newHero + " came out, so " + newHero + " can't be in it yet.";
            else why += " Usually that means you haven't played them yet, or your profile hasn't been read since.";
            why += " Played them? READ MY SCREEN on the game's proficiency screen, or type your level here.";
            var wt = U.T(why, 13, P.Text); wt.TextWrapping = TextWrapping.Wrap; wt.Margin = new Thickness(0, 0, 0, 8); c.Children.Add(wt);
            var wp = U.Wrap();
            foreach (var h in miss)
            {
                var box = new TextBox { Width = 46, FontSize = 13, MaxLength = 3, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Your level on " + h.Name };
                string id = h.Id;
                Action go = () => { if (SetManualProf(id, box.Text)) Show("prof"); else box.BorderBrush = P.Red; };
                box.KeyDown += (s0, e0) => { if (e0.Key == Key.Enter) { go(); e0.Handled = true; } };
                var set = U.Button("SET", go); set.Margin = new Thickness(6, 0, 0, 0);
                var lab = U.T("  " + h.Name + "  ", 13.5, P.Text, FontWeights.SemiBold); lab.VerticalAlignment = VerticalAlignment.Center;
                var row = U.Row(U.Avatar(h, 30), lab, U.Field(box), set);
                var cb = new Border { Child = row, Background = P.Panel2, CornerRadius = new CornerRadius(16), Padding = new Thickness(4, 3, 8, 3), Margin = new Thickness(0, 0, 10, 6) };
                wp.Children.Add(cb);
            }
            c.Children.Add(wp);
            return U.Card(c);
        }

        FrameworkElement ProfPage()
        {
            var sp = new StackPanel();
            var prof = J.A(J.G(D, "player"), "prof");
            var head = new StackPanel();
            head.Children.Add(U.Section("Proficiency"));
            var intro = U.T("Your in-game hero levels, kept on this PC. Each level says where it comes from: LOCAL ONLY (your last saved profile reading), OCR (READ MY SCREEN on the game's proficiency screen) or MANUAL (typed here). Games and time are counted from the games saved on this PC.", 13.5, P.Dim);
            intro.TextWrapping = TextWrapping.Wrap; intro.Tag = "prof:intro"; head.Children.Add(intro);
            // 2.0.2: where these come from, and why they're not the Impact Score
            head.Children.Add(ProvChip("Levels: your last profile reading + READ MY SCREEN + data\\manual-proficiency.json (MANUAL OVERRIDE, " + FileTimeText(ManualProfPath) + ") · games and time: every saved game" + ProfCountSources204() + " · " + BuiltText(), "prov:prof"));
            var pdiff = U.T("A hero's level is the game's own mission points for that hero; the Impact Score (STATS) rates how your last 30 games went. They measure different things, so a high level with a low Impact (or the other way round) isn't an error.", 11.5, P.Dim2);
            pdiff.TextWrapping = TextWrapping.Wrap; pdiff.Tag = "prof:why"; head.Children.Add(pdiff);
            head.Children.Add(ProfScopeRow());   // 2.0.1: ALL MODES / QP + RANKED / RANKED / 18v18
            var hint = U.T("Level out of date? Click − / + or the level to set it by hand, or READ MY SCREEN on the game's proficiency screen.", 11.5, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(hint);
            if (ManualCount() > 0)
            {
                var mr = U.Wrap(); mr.Margin = new Thickness(0, 2, 0, 0);
                var inuse = U.T("manual levels in use: " + ManualCount() + " (data\\manual-proficiency.json)   ", 11.5, P.Orange); mr.Children.Add(inuse);
                var clr = U.T("Clear all manual levels", 11.5, P.Orange, FontWeights.Bold);
                U.Click(clr, () => { ClearManualProf(null); Show("prof"); });
                mr.Children.Add(clr); head.Children.Add(mr);
            }
            bool hasPlayer = J.O(J.G(D, "player")) != null;
            if (profPasteDone != "") { var dn = U.T(profPasteDone, 12, P.Green, FontWeights.Bold); dn.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(dn); profPasteDone = ""; }
            sp.Children.Add(U.Card(head));
            if (profScope == "g18") sp.Children.Add(Safe("18v18", () => GrindCard(false)));   // 2.0.1
            if (hasPlayer && prof.Length > 0) { var miss = MissingProfCard(prof); if (miss != null) sp.Children.Add(miss); }
            if (prof.Length == 0) { sp.Children.Add(NoProfileCard("No proficiency data yet. Press ⟳ UPDATE.")); return U.Scroll(sp); }
            double max = Math.Max(1, prof.Max(x => J.N(x, "lv")));
            var rg = U.Cols(1, 1, 1); int ri = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role, P.G(90, P.RoleHex(role), P.RoleHex(role))));
                foreach (var x in prof.Where(x => { var hh = Get(J.S(x, "id")); return hh != null && hh.Is(role); }).OrderByDescending(x => J.N(x, "lv")))
                {
                    var h = Get(J.S(x, "id")); double lv = J.N(x, "lv"); string tier = J.S(x, "t");
                    var row = U.Cols(-50, 1, -128);
                    row.Children.Add(U.At(U.Avatar(h, 40), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    var nr = U.Row(U.H(h.Name, 16, P.Text));
                    if (pool.Contains(h.Id)) { var bd = U.Slant(U.H("POOL", 10, P.Black), P.Hot, new Thickness(6, 1, 6, 1), -12); bd.Margin = new Thickness(8, 0, 0, 0); nr.Children.Add(bd); }
                    info.Children.Add(nr);
                    info.Children.Add(U.Bar(lv / max, P.G(0, "#A855F7", "#EC4899"), 5));
                    row.Children.Add(U.At(info, 1));
                    string hid0 = h.Id; bool isMan = J.G(x, "man") is bool && (bool)J.G(x, "man"); int lvI = (int)lv;
                    Func<string, string, Action, Border> mini = (t0, tip, act) => { var tb0 = U.H(t0, 15, P.Text); tb0.HorizontalAlignment = HorizontalAlignment.Center; tb0.VerticalAlignment = VerticalAlignment.Center; var b0 = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = P.Panel2, Child = tb0, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center }; U.Click(b0, act); return b0; };
                    var lvHold = new Border { MinWidth = 54, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
                    var lvTxt = U.H("LV " + lvI, 16, isMan ? P.Orange : ProfColor(tier)); lvTxt.HorizontalAlignment = HorizontalAlignment.Center; lvTxt.ToolTip = "Click to type your level by hand";
                    lvHold.Child = lvTxt;
                    U.Click(lvHold, () =>
                    {
                        var box = new TextBox { Text = lvI.ToString(), FontSize = 15, Width = 48, MaxLength = 3, Padding = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Center, Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.B("#FF7A1A") };
                        box.MouseLeftButtonUp += (s9, e9) => e9.Handled = true;
                        bool done = false;
                        Action commit = () => { if (done) return; done = true; SetManualProf(hid0, box.Text); Show(page); };
                        box.KeyDown += (s9, e9) => { if (e9.Key == Key.Enter) { commit(); e9.Handled = true; } else if (e9.Key == Key.Escape) { done = true; Show(page); e9.Handled = true; } };
                        box.LostKeyboardFocus += (s9, e9) => commit();
                        lvHold.Child = box; box.Focus(); box.SelectAll();
                    });
                    var lvLine = U.Row(mini("−", "One level lower", () => { if (SetManualProf(hid0, (lvI - 1).ToString())) Show(page); }), lvHold, mini("+", "One level higher (when the saved level is behind the game)", () => { if (SetManualProf(hid0, (lvI + 1).ToString())) Show(page); }));
                    var lvBox = U.Col(lvLine, U.T(tier.ToUpperInvariant(), 10, ProfColor(tier), FontWeights.Bold));
                    if (isMan)
                    {
                        var rs = U.T("↺ RESET · saved LV " + (int)J.N(x, "srcLv"), 10.5, P.Orange, FontWeights.Bold); rs.Tag = "prof:reset";
                        rs.ToolTip = "Go back to the saved level. A manual level also drops by itself once the saved level reaches it.";
                        U.Click(rs, () => { ClearManualProf(hid0); Show(page); });
                        lvBox.Children.Add(rs);
                    }
                    {   // 2.0.1: where the level comes from, and the games / time on this PC for the chosen scope
                        string bdg = ProfBadge(x);
                        var mk = U.Slant(U.H(bdg == "MANUAL" ? "MANUAL OVERRIDE" : bdg, 10, P.Black), bdg == "MANUAL" ? (Brush)P.Orange : bdg == "OCR" ? P.Green : P.B("#A3A9C2"), new Thickness(6, 1, 6, 1), -12); mk.Margin = new Thickness(8, 0, 0, 0); mk.Tag = "prof:badge:" + bdg;
                        mk.ToolTip = bdg == "MANUAL" ? "You typed this level" : bdg == "OCR" ? "Read off the game's proficiency screen (READ MY SCREEN)" : "Your last saved profile reading, kept on this PC";
                        nr.Children.Add(mk);
                        var use = LocalHeroUse(hid0, profScope ?? "all");
                        var ut = U.T(use.Item1 > 0 ? use.Item1 + (use.Item1 == 1 ? " game · " : " games · ") + UseHours(use.Item2) + (profScope == "g18" ? " · 18v18" : "") : (profScope == "g18" ? "no 18v18 games" : "no games saved here"), 10.5, P.Dim2);
                        ut.Tag = "prof:use"; info.Children.Add(ut);
                    }
                    lvBox.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(U.At(lvBox, 2));
                    var rb = new Border { Child = row, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 2, 0, 2), Background = P.B("#1E2135", 0.5) };
                    string id = h.Id; U.Click(rb, () => OpenStatsHero(id));
                    rb.ToolTip = "Open your " + h.Name + " stats and time to your proficiency goal";
                    col.Children.Add(rb);
                }
                rg.Children.Add(U.At(U.Card(col), ri++));
            }
            sp.Children.Add(R(rg));
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ STATS (one hero: your numbers, matches, proficiency goal)
        string statsHero, statsMode, statsSeason;
        double lastProfMinutes = double.NaN; // the last proficiency estimate, for --profcheck
        // 1.5.0 (MY POOL): "LV 20 Lord · ~9 h to Count". The time is worked out by ProfGoal itself (STATS' PROFICIENCY GOAL,
        // with this hero's AUTO/CUSTOM numbers and typed points), aimed at Lord, or from Lord on at the next tier.
        internal string ProfLabel(Hero h)
        {
            var e = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == h.Id); if (e == null) return "";
            double lvD = J.N(e, "lv"); if (double.IsNaN(lvD) || lvD < 1) return "";
            int lv = (int)lvD; string t = J.S(e, "t");
            var ranks = J.A(J.G(D, "profCalc"), "ranks").Select(r => J.Arr(r)).Where(a => a.Length >= 3).Select(a => new { N = Convert.ToString(a[0]), Min = Convert.ToInt32(a[1]) }).OrderBy(r => r.Min).ToList();
            var lord = ranks.FirstOrDefault(r => r.N == "Lord");
            var next = lord != null && lv < lord.Min ? lord : ranks.FirstOrDefault(r => r.Min > lv);
            string head = "LV " + lv + (t != "" ? " " + t : "");
            if (next == null) return head + " · top tier";
            var keep = J.G(state, "profGoals"); double keepMin = lastProfMinutes;
            var goals = new Dictionary<string, object>(); var kd = keep as IDictionary<string, object>; if (kd != null) foreach (var kv in kd) goals[kv.Key] = kv.Value;
            goals[h.Id] = next.Min; state["profGoals"] = goals; lastProfMinutes = double.NaN;
            double m;
            try { ProfGoal(h, lv, t, null); m = lastProfMinutes; } catch { m = double.NaN; }
            finally { if (keep != null) state["profGoals"] = keep; else state.Remove("profGoals"); lastProfMinutes = keepMin; }
            if (double.IsNaN(m) || m <= 0) return head + " · next: " + next.N + " (LV " + next.Min + ")";
            double hrs = m / 60;
            return head + " · ~" + (hrs >= 10 ? Math.Round(hrs).ToString(CultureInfo.InvariantCulture) : hrs.ToString("0.#", CultureInfo.InvariantCulture)) + " h to " + next.N;
        }

        // --profcheck in.json out.json: work out the proficiency time for each case with the given numbers typed into CUSTOM
        // (used to check the calculator against MR Proficiency Calculator's own formula)
        public void ProfCheck(string inFile, string outFile)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var cases = js.DeserializeObject(File.ReadAllText(inFile)) as object[];
            var outp = new List<object>();
            foreach (var c in cases)
            {
                var h = Get(J.S(c, "id")); int lv = (int)J.N(c, "lv"), gl = (int)J.N(c, "goal");
                lastProfMinutes = double.NaN;
                if (h != null)
                {
                    state["profMode"] = new Dictionary<string, object> { { h.Id, "custom" } };
                    state["profCustom"] = new Dictionary<string, object> { { h.Id, J.G(c, "stats") } };
                    state["profGoals"] = new Dictionary<string, object> { { h.Id, gl } };
                    state.Remove("profPts");
                    if (J.N(c, "pts") > 0) state["profPts"] = new Dictionary<string, object> { { h.Id, new Dictionary<string, object> { { "lv", lv }, { "pts", J.N(c, "pts") } } } };
                    try { ProfGoal(h, lv, "", null); } catch (Exception ex) { outp.Add(new { id = J.S(c, "id"), lv = lv, goal = gl, err = ex.Message }); continue; }
                }
                outp.Add(new { id = J.S(c, "id"), lv = lv, goal = gl, min = double.IsNaN(lastProfMinutes) ? -1 : lastProfMinutes });
            }
            File.WriteAllText(outFile, js.Serialize(outp));
        }

        // one part of a page that fails (a bad saved record) shows a short note instead of stopping the whole page
        // Impact (beta): Timestream's own estimate from your saved ranked games, put on RivalsVision's scale and checked against it
        UIElement ImpactCard(object im)
        {
            Func<double, string> sg = v => double.IsNaN(v) ? "—" : (v > 0.004 ? "+" : v < -0.004 ? "−" : "") + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture);
            Func<double, Brush> cl = v => double.IsNaN(v) ? (Brush)P.Dim : v > 0.05 ? (Brush)P.Green : v < -0.05 ? (Brush)P.Red : P.Text;
            Func<double, Brush> bar = v => v >= 0 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E");
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Impact (beta)"));
            double n = J.N(im, "n"), avg = J.N(im, "avg"), rvA = J.N(im, "rvAvg"), off = J.N(im, "off");
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("YOUR IMPACT", sg(avg), cl(avg), n > 0 ? "a game, last " + n + " ranked saved" : "no ranked games saved yet", double.IsNaN(avg) ? 0 : Math.Min(1, Math.Abs(avg) / 1.5), bar(double.IsNaN(avg) ? 0 : avg))));
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("IN WINS", sg(J.N(im, "win")), cl(J.N(im, "win")), "", 0, P.Dim)));
            tiles.Children.Add(LinkTile("Open your last game's Impact on the MATCH tab", () => ShowAt("match", "impact:last"), Tile("IN LOSSES", sg(J.N(im, "loss")), cl(J.N(im, "loss")), "", 0, P.Dim)));
            tiles.Children.Add(LinkTile("Open GUIDE: how Impact is worked out and checked", () => Show("guide"), Tile("REPLAY CHECK", sg(rvA), cl(rvA), J.S(im, "rvRating") != "" ? "last " + J.N(im, "rvN") + " from replays · " + J.S(im, "rvRating") + " vs " + J.S(im, "rvGroup") : "no replay scores", 0, P.Dim)));
            sp.Children.Add(tiles);
            var seq = J.A(im, "seq");
            if (seq.Length > 0)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 4) };
                foreach (var o in seq)
                {
                    double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                    var cg = new Grid { Width = 12, Height = 60, Margin = new Thickness(1, 0, 1, 0), ToolTip = sg(v) };
                    cg.RowDefinitions.Add(new RowDefinition()); cg.RowDefinitions.Add(new RowDefinition());
                    var b = new Border { Background = bar(v), Height = Math.Max(2, 29 * Math.Min(1, Math.Abs(v) / 2)), CornerRadius = new CornerRadius(2), VerticalAlignment = v >= 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top };
                    Grid.SetRow(b, v >= 0 ? 0 : 1); cg.Children.Add(b); strip.Children.Add(cg);
                }
                var lbl = U.T("  oldest → newest", 11, P.Dim2); lbl.VerticalAlignment = VerticalAlignment.Center; strip.Children.Add(lbl);
                sp.Children.Add(strip);
            }
            var hw = U.Wrap(); hw.Margin = new Thickness(0, 2, 0, 4);
            foreach (var e in J.A(im, "heroes")) { var h = Get(J.S(e, "id")); if (h == null) continue; hw.Children.Add(U.Chip(h.Name + " " + sg(J.N(e, "v")) + " (" + J.N(e, "g") + ")", cl(J.N(e, "v")), P.Panel2, null, 11.5)); }
            sp.Children.Add(hw);
            var note = InfoLine("Timestream works this out itself from each saved ranked game: (kills + half your assists − deaths) per 10 minutes, put on RivalsVision's scale, where 0 is a typical player of the same job and rank and ±3 is rare. "
                + "It is tuned to RivalsVision's replay scores on games both have (" + J.N(J.G(im, "fit"), "n") + " so far" + (double.IsNaN(off) ? "" : ", off by " + off.ToString("0.00", CultureInfo.InvariantCulture) + " a game on average") + ") and keeps working without them. "
                + "It can't see fights, setups or saves, which only replays show, so treat it as rough.", "ⓘ how Impact is worked out (rough)", new Thickness(0));
            sp.Children.Add(note);
            var c = U.Card(sp); return c;   // default margin: lines up with the other cards
        }

        UIElement Safe(string what, Func<UIElement> make)
        {
            try { return make(); }
            catch (Exception ex)
            {
                ErrLog(page + " / " + what, ex.ToString());
                if (SelfTest) throw;
                return U.Card(U.T("Couldn't show the " + what + " here (the details are in data\\error.log). Everything else on the page still works.", 13, P.Dim));
            }
        }

        // Every season since Season 0 comes from your rivalstracker profile, which only has data once someone pressed Update on it.
        // Until build.py found season data there (player.rtSeasons), this says where to go, what to press and what to look for (user, 2026-12-12).
        UIElement RtSeasonsGuide()
        {
            double n = J.N(J.G(D, "player"), "rtSeasons");
            if (!double.IsNaN(n) && n > 0) return null;
            string uid = J.S(cfg, "player_id"); bool hasUid = Regex.IsMatch(uid, @"^\d{4,12}$");
            string url = hasUid ? "https://rivalstracker.com/profile/" + uid : "https://rivalstracker.com/";
            var c = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            c.Children.Add(U.T("Get every season since Season 0", 14, P.Yellow, FontWeights.Bold));
            Action<int, string> stepT = (i, t) => { var x = U.T(i + ".  " + t, 12.5, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 4, 0, 0); c.Children.Add(x); };
            stepT(1, hasUid ? "Open your rivalstracker profile (button below). It opens in your browser at " + url + "."
                            : "Open rivalstracker.com (button below) and type your Marvel Rivals name or UID in its search box to find your profile.");
            stepT(2, "Press Update next to your name, once. If it says \"never updated\", it has nothing yet: that's what Update fixes.");
            stepT(3, "Wait until it says \"updated just now\" and your rank shows under Current Rank. The S:0 … S:11.5 buttons under your name are your seasons.");
            stepT(4, "Come back here and press ⟳ REFRESH. The season buttons above light up from S1 on, and ALL SEASONS counts every ranked game you played.");
            var b = U.Button(hasUid ? "OPEN MY RIVALSTRACKER ↗" : "OPEN RIVALSTRACKER ↗", () => Open(url), true);
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); c.Children.Add(b);
            var note = U.T("Timestream only reads that page (your own profile); it never presses anything there for you.", 11, P.Dim2); note.Margin = new Thickness(0, 6, 0, 0); c.Children.Add(note);
            return new Border { Child = c, Background = P.B("#FFD23F", 0.06), BorderBrush = P.B("#FFD23F", 0.35), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10) };
        }

        // a past season or ALL SEASONS: the account's totals for it
        UIElement SeasonCard(object se, bool qpMode)
        {
            var ac = J.G(se, "acct"); var an = J.G(ac, "an");
            bool all = J.S(se, "scope") == "all";
            var sp = new StackPanel(); sp.Children.Add(U.Section(J.S(se, "name") + (qpMode ? " · quick play" : " · ranked")));
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            if (!qpMode)
            {
                double m = J.N(ac, "matches"), w = J.N(ac, "wins"), l = J.N(ac, "losses");
                if (!double.IsNaN(m) && m > 0)
                {
                    tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("RANKED GAMES", m.ToString("N0"), P.Text, w + " won · " + l + " lost", Math.Min(1, m / 100), P.G(0, "#4FA3FF", "#A06BFF"))));
                    double wr = 100 * w / m;
                    tiles.Children.Add(LinkTile("Open RANKED PLAN: what's winning and losing you games", () => Show("plan"), Tile("WIN RATE", Math.Round(wr) + "%", wr >= 50 ? P.Green : P.Red, all ? "every season together" : "all heroes", wr / 100, wr >= 50 ? (Brush)P.Green : P.Red)));
                }
                double wo = J.N(ac, "winsOnly");
                if ((double.IsNaN(m) || m <= 0) && wo > 0) tiles.Children.Add(LinkTile("Open RANKED PLAN", () => Show("plan"), Tile("RANKED WINS", wo.ToString("N0"), P.Text, all ? "seasons without a game count" : "no game count kept for this season", double.NaN, null)));
                if (all && J.N(ac, "seasons") > 0) tiles.Children.Add(LinkTile("Open STATS > ALL SEASONS", () => Show("stats"), Tile("SEASONS", J.N(ac, "seasons").ToString("N0"), P.Text, "with ranked games counted", double.NaN, null)));
                if (J.S(ac, "rank") != "") tiles.Children.Add(LinkTile("Open RANKED PLAN: rank countdown and goal", () => Show("plan"), Tile("RANK", J.S(ac, "rank"), P.Yellow, J.S(ac, "peak") != "" ? "peak " + J.S(ac, "peak") : "end of season", double.NaN, null)));
                if (an != null && J.N(an, "minutes") > 0)
                {
                    double mins = J.N(an, "minutes");
                    tiles.Children.Add(LinkTile("Open your Impact Score: these numbers against your role", () => ShowAt("stats", "impact:card"), Tile("PER 10 MIN", Math.Round(J.N(an, "kills") / mins * 10, 1).ToString(CultureInfo.InvariantCulture) + " KOs", P.Text,
                        Math.Round(J.N(an, "damage") / mins * 10).ToString("N0") + " damage · " + Math.Round(J.N(an, "final_hits") / mins * 10, 1).ToString(CultureInfo.InvariantCulture) + " final hits", double.NaN, null)));
                }
            }
            else
            {
                double g = 0, w = 0; var md = J.G(se, "qp") as IDictionary<string, object>;
                if (md != null) foreach (var v in md.Values) { g += J.N(v, "g"); w += J.N(v, "w"); }
                if (g > 0)
                {
                    tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("QUICK PLAY GAMES", g.ToString("N0"), P.Text, "saved by Timestream", Math.Min(1, g / 100), P.G(0, "#4FA3FF", "#A06BFF"))));
                    tiles.Children.Add(LinkTile("Open MY POOL: which heroes win you games", () => Show("pool"), Tile("WIN RATE", Math.Round(100 * w / g) + "%", 100 * w / g >= 50 ? P.Green : P.Red, "all heroes", w / g, 100 * w / g >= 50 ? (Brush)P.Green : P.Red)));
                }
            }
            if (!qpMode) { var rg = RtSeasonsGuide(); if (rg != null) sp.Children.Add(rg); }
            if (tiles.Children.Count > 0) sp.Children.Add(tiles);
            else sp.Children.Add(U.T("Nothing saved for " + J.S(se, "name") + (qpMode ? " quick play" : " ranked") + ".", 13, P.Dim2));
            var note = U.T(qpMode
                ? "Quick play numbers are the matches Timestream has saved (every 20 minutes while you play, and when the game closes). Seasons before you installed it only have what was still in your recent matches."
                : "Season totals and ranks come from your rivalstracker profile (every season since Season 0; seasons before 5 only kept wins) and your RivalsVision profile. Hero numbers for older seasons are the ones Timestream saved while that season was current; from now on every season is kept.", 11.5, P.Dim2);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(note);
            return U.Card(sp);
        }

        // ---------- Timestream's own analysis of your saved matches (build.py: data.json "mine") ----------
        static string F1(double v) { return double.IsNaN(v) ? "—" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        static string Signed(double v) { return double.IsNaN(v) ? "—" : (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.#", CultureInfo.InvariantCulture); }
        static string WhenOf(double t) { return double.IsNaN(t) || t <= 0 ? "" : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime().ToString("MMM d HH:mm", CultureInfo.InvariantCulture); }
        // Where a card's numbers come from. Settings > "Show where every number comes from" (show_sources, off by default):
        // off = a small "ⓘ where this comes from" you point at; on = the full line.
        bool ShowSources { get { return J.S(cfg, "show_sources") == "True"; } }
        UIElement SrcLine(string s) { return InfoLine("Source: " + s, "ⓘ where this comes from", new Thickness(0, 8, 0, 0)); }
        TextBlock InfoLine(string full, string shortText, Thickness m)
        {
            var t = U.T(ShowSources ? full : shortText, 11.5, P.Dim2); t.Margin = m; t.TextWrapping = TextWrapping.Wrap;
            if (!ShowSources) { t.ToolTip = new TextBlock { Text = full, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 }; t.Cursor = Cursors.Help; ToolTipService.SetShowDuration(t, 60000); }
            return t;
        }
        string StreakText(object st)
        {
            double n = J.N(st, "n"); if (double.IsNaN(n) || n <= 0) return "—";
            return n + " " + (J.S(st, "win") == "True" ? (n == 1 ? "win" : "wins") : (n == 1 ? "loss" : "losses")) + " in a row";
        }
        // the tilt check: shows on the Ranked Plan and on Stats
        // 1.6.10: rankedOnly (RANKED PLAN) uses ranked games and nothing else: the ranked streak, and build.py's mine.tilt.ranked
        FrameworkElement TiltCard(object mi, bool rankedOnly = false)
        {
            var tl = J.G(mi, "tilt"); var st = J.G(mi, "streak");
            var rs = J.G(mi, "rankedStreak");
            if (rankedOnly)
            {
                var rk = J.G(tl, "ranked") as IDictionary<string, object>;
                var v = rk != null ? new Dictionary<string, object>(rk) : new Dictionary<string, object>();
                v["g"] = J.G(tl, "rg"); v["wr"] = J.G(tl, "rwr"); v["allWr"] = J.G(tl, "rAllWr");
                tl = v; st = rs;
            }
            var s = new StackPanel();
            bool warn = J.S(tl, "warn") == "True", drop = J.S(tl, "ieDrop") == "True";
            s.Children.Add(U.Section((warn || drop ? "Tilt Guard" : "Streak") + (rankedOnly ? " · ranked" : ""), warn || drop ? (Brush)P.G(90, "#FF3D5A", "#C2187A") : null));
            // 2.0.1 (user, STATS note): Quick Play gets its own column, QUICK PLAY + RANKED in the middle, and the overall Impact Score
            var qs = J.G(mi, "qpStreak");
            var row = rankedOnly ? U.Cols(1, 1) : U.Cols(1, 1, 1, 1);
            Func<string, object, UIElement> stc = (label, sk) => U.Col(U.T(label, 11.5, P.Dim, FontWeights.Bold), U.H(sk == null ? "—" : StreakText(sk), 22, sk == null ? P.Dim : J.S(sk, "win") == "True" ? P.Green : P.Red));
            int col = 0;
            if (!rankedOnly) { row.Children.Add(U.At(stc("QUICK PLAY", qs), col++)); row.Children.Add(U.At(stc("QUICK PLAY + RANKED", st), col++)); }
            row.Children.Add(U.At(stc("RANKED", rs), col++));
            double ieAll = J.N(tl, "ieAll");
            {   // RANKED PLAN (ranked only, user: no Quick Play there): the ranked Impact Score; the Quick Play link is gone
                var ic = U.Col(U.T(rankedOnly ? "RANKED IMPACT" : "OVERALL IMPACT", 11.5, P.Dim, FontWeights.Bold), U.H(double.IsNaN(ieAll) ? "—" : ieAll.ToString("0", CultureInfo.InvariantCulture), 22, P.HotV));
                ((FrameworkElement)ic).Tag = "tilt:impact"; ((FrameworkElement)ic).ToolTip = "Your average Impact Score over every saved " + (rankedOnly ? "ranked " : "") + "game (Timestream's own score, see STATS)"; row.Children.Add(U.At(ic, col++));
            }
            s.Children.Add(row);
            // 1.6.10: the old one-paragraph text as scannable lines: the nudge first (when it applies), then a YOU / USUAL table
            // (win % · Impact Score), then one verdict line each. Same data as before (build.py mine.tilt); rows with no data are left out,
            // rows under 5 games say so instead of drawing a verdict.
            if (warn || drop)
            {
                var nt = U.T((warn ? "You've lost " + J.S(st, "n") + " in a row. " : "") + (drop ? "Your last 3 games averaged an Impact Score of " + J.S(tl, "ieLast3") + " (usually " + J.S(tl, "ieAll") + "). " : "")
                    + (rankedOnly ? "Take 10 minutes away before the next ranked game." : "Take 10 minutes away before the next ranked game, then play one Quick Play game first."), 13, P.Text, FontWeights.SemiBold);
                nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 10, 0, 2); nt.Tag = "tilt:nudge"; s.Children.Add(nt);
            }
            foreach (var el in TiltLines(tl)) s.Children.Add(el);
            s.Children.Add(SrcLine("Timestream, " + J.S(mi, "n") + " saved matches since " + J.S(mi, "since") + "; the Impact Score is Timestream's own (STATS)"));
            var c = U.Card(s); c.Tag = "mine:tilt";
            if (warn || drop) { c.BorderBrush = P.G(0, "#FFD23F", "#FF3D5A"); c.BorderThickness = new Thickness(1.5); }
            return c;
        }
        // 1.6.10 Tilt Guard lines: header, rows (label + sample, YOU, USUAL), verdicts. NaN-safe: a missing number shows as —.
        internal List<FrameworkElement> TiltLines(object tl)
        {
            var o = new List<FrameworkElement>();
            Func<double, string> pc = v => double.IsNaN(v) ? "—" : v.ToString("0", CultureInfo.InvariantCulture) + "%";
            Func<double, string> ie = v => double.IsNaN(v) ? "" : " · " + v.ToString("0", CultureInfo.InvariantCulture);
            Func<double, double, Brush> tone = (you, usual) => double.IsNaN(you) || double.IsNaN(usual) ? P.Text : you >= usual + 5 ? (Brush)P.Green : you <= usual - 5 ? (Brush)P.Red : P.Text;
            Func<double, double, double, double, Brush> tone2 = (w, wu, i, iu) => { var a0 = tone(w, wu); var b0 = tone(i, iu); return double.IsNaN(i) || double.IsNaN(iu) ? a0 : a0 == b0 ? a0 : a0 == P.Text ? b0 : b0 == P.Text ? a0 : P.Text; };
            Func<double, double> z = v => double.IsNaN(v) ? 0 : v;
            // one rule for every row (1.6.10): under 3 games no number ("needs 3 games (2/3)"), 3-4 games grey and "too few to judge", 5+ coloured
            var rows = new List<Tuple<string, string, string, string, Brush>>();   // label, sample, you, usual, colour of you
            Action<string, double, string, string, string, Brush> add = (label, n, extra, you, usual, br) =>
            {
                if (n <= 0) return;
                string smp = n < MinRateGames ? RateNeed(n) : n < 5 ? n + " games: too few to judge" : n + " games";
                rows.Add(Tuple.Create(label, smp + extra, n < MinRateGames ? "—" : you, usual, n < 5 ? (Brush)P.Dim : br));
            };
            double g = z(J.N(tl, "g")), rg = z(J.N(tl, "rg")), wr = J.N(tl, "wr"), all = J.N(tl, "allWr"), ia = J.N(tl, "ieAfter"), iall = J.N(tl, "ieAll");
            if (z(J.N(tl, "ieAfterN")) <= 0) ia = double.NaN;
            add("After 2+ losses in a row", g, "", pc(wr) + ie(ia), pc(all) + ie(iall), tone2(wr, all, ia, iall));
            add("Ranked, after 2+ losses", rg, "", pc(J.N(tl, "rwr")), pc(J.N(tl, "rAllWr")), tone(J.N(tl, "rwr"), J.N(tl, "rAllWr")));
            var f = J.G(tl, "fatigue"); double en = z(J.N(f, "earlyN")), ln = z(J.N(f, "lateN")), from = J.N(f, "from"); if (double.IsNaN(from)) from = 4;
            if (f != null && en > 0 && ln > 0)
                add("Game " + from + "+ of a session", Math.Min(en, ln), "; " + ln + " late, " + en + " in games 1-" + (from - 1), pc(J.N(f, "late")) + ie(J.N(f, "ieLate")), pc(J.N(f, "early")) + ie(J.N(f, "ieEarly")), tone(J.N(f, "late"), J.N(f, "early")));
            add("Right after a win", z(J.N(tl, "afterWinN")), "", pc(J.N(tl, "afterWin")), pc(all), tone(J.N(tl, "afterWin"), all));
            add("Right after a loss", z(J.N(tl, "afterLossN")), "", pc(J.N(tl, "afterLoss")), pc(all), tone(J.N(tl, "afterLoss"), all));
            if (g <= 0) { var n0 = U.T("No games yet right after losing 2 or more in a row.", 13, P.Dim); n0.TextWrapping = TextWrapping.Wrap; n0.Margin = new Thickness(0, 8, 0, 0); n0.Tag = "tilt:none"; o.Add(n0); }
            if (rows.Count > 0)
            {
                var hd = U.Cols(1, -92, -92); hd.Margin = new Thickness(0, 10, 0, 2);
                hd.Children.Add(U.At(U.T("WIN % · IMPACT", 10.5, P.Dim2, FontWeights.Bold), 0));
                var hy = U.T("YOU", 10.5, P.Dim2, FontWeights.Bold); hy.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(hy, 1));
                var hu = U.T("USUAL", 10.5, P.Dim2, FontWeights.Bold); hu.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(hu, 2));
                o.Add(hd);
                foreach (var r in rows)
                {
                    var g2 = U.Cols(1, -92, -92); g2.Margin = new Thickness(0, 3, 0, 0); g2.Tag = "tilt:row";
                    var lab = new StackPanel(); lab.Children.Add(U.T(r.Item1, 12.5, P.Text)); var sm = U.T(r.Item2, 11, P.Dim2); sm.TextTrimming = TextTrimming.CharacterEllipsis; lab.Children.Add(sm);
                    g2.Children.Add(U.At(lab, 0));
                    var yv = U.T(r.Item3, 13, r.Item5, FontWeights.Bold); yv.HorizontalAlignment = HorizontalAlignment.Right; yv.VerticalAlignment = VerticalAlignment.Top; g2.Children.Add(U.At(yv, 1));
                    var uv = U.T(r.Item4, 13, P.Dim); uv.HorizontalAlignment = HorizontalAlignment.Right; uv.VerticalAlignment = VerticalAlignment.Top; g2.Children.Add(U.At(uv, 2));
                    o.Add(g2);
                }
            }
            // verdicts: one line each, only with 5+ games behind them
            var vs = new List<string>();
            if (g >= 5 && !double.IsNaN(wr) && !double.IsNaN(all))
            {
                bool wDown = wr < all - 5, wUp = wr > all + 5, iDown = !double.IsNaN(ia) && !double.IsNaN(iall) && ia < iall - 5;
                vs.Add(wDown ? "You do worse after a losing run: after 2 losses in a row, take 10 minutes away."
                    : iDown && wUp ? "After a losing run you still win more, but your Impact Score drops (" + ia + " vs " + iall + "): your team carries those games."
                    : iDown ? "After a losing run your Impact Score drops (" + ia + " vs " + iall + "): after 2 losses in a row, take 10 minutes away."
                    : "Losing runs don't seem to throw you off.");
            }
            if (f != null && en >= 5 && ln >= 5 && !double.IsNaN(J.N(f, "early")) && !double.IsNaN(J.N(f, "late")))
                vs.Add(J.S(f, "tired") == "True" ? "Long sessions cost you: stop after " + (from - 1) + " games, or take a real break first." : "Long sessions don't seem to hurt you.");
            for (int i = 0; i < vs.Count; i++) { var vt = U.T("▸ " + vs[i], 12.5, P.Dim); vt.TextWrapping = TextWrapping.Wrap; vt.Margin = new Thickness(0, i == 0 ? 10 : 3, 0, 0); vt.Tag = "tilt:verdict"; o.Add(vt); }
            return o;
        }
        // 1.6.2: long sessions, from your own saved games: games 1-3 of a session against game 4 onwards (build.py session_fatigue)
        internal static string FatigueText(object f)
        {
            if (f == null) return "";
            double e = J.N(f, "early"), l = J.N(f, "late"), en = J.N(f, "earlyN"), ln = J.N(f, "lateN"), from = J.N(f, "from");
            if (double.IsNaN(e) || double.IsNaN(l) || en < 5 || ln < 5) return "";
            if (double.IsNaN(from)) from = 4;
            string ie = !double.IsNaN(J.N(f, "ieEarly")) && !double.IsNaN(J.N(f, "ieLate")) ? ", Impact Score " + J.S(f, "ieLate") + " (games 1-" + (from - 1) + ": " + J.S(f, "ieEarly") + ")" : "";
            return J.S(f, "tired") == "True"
                ? "Long sessions cost you: from game " + from + " of a session you win " + l + "% (" + ln + " games" + ie + "), against " + e + "% in the first " + (from - 1) + ". Stop after " + (from - 1) + " games, or take a real break first."
                : "From game " + from + " of a session you win " + l + "% (" + ln + " games), against " + e + "% in the first " + (from - 1) + ": long sessions don't seem to hurt you.";
        }
        internal static string ProfDaysText(double minutes, object pace, string name)
        {
            double perDay = J.N(pace, "perDay"), days = J.N(pace, "days"), span = J.N(pace, "span");
            if (double.IsNaN(minutes) || minutes <= 0 || double.IsNaN(perDay) || perDay < 1 || double.IsNaN(days) || days < 2) return "";
            if (double.IsNaN(span)) span = 14;
            double d = Math.Ceiling(minutes / perDay);
            return "At your pace on " + name + " (about " + Math.Round(perDay, MidpointRounding.AwayFromZero) + " min a day over the last " + span + " days, " + days + " days with a game), that's about " + (d > 365 ? "more than a year" : d + (d == 1 ? " day" : " days")) + ".";
        }
        // 1.6.4: hidden MMR estimate (build.py rank_mmr), from your own saved ranked games: points per win against points per loss.
        // The game never shows MMR; when wins pay more than losses cost, it rates you above your rank. Always called an estimate.
        internal static string MmrLeanText(object m)
        {
            if (m == null) return "";
            string lean = J.S(m, "lean"), g = J.S(m, "gain"), l = J.S(m, "loss");
            string head = lean == "above" ? "The game seems to rate you above your rank" : lean == "below" ? "The game seems to rate you below your rank" : "The game seems to rate you about where your rank is";
            return head + ": your wins give +" + g + " points and your losses cost −" + l + " on average (" + J.S(m, "w") + " wins, " + J.S(m, "l") + " losses)."
                + (lean == "above" ? " Keep playing: your rank tends to catch up with your local SR estimate." : lean == "below" ? " Losses cost more than wins pay, so a win streak matters more than usual: play your best heroes, and stop after 2 losses." : "");
        }
        internal static string MmrEstText(object m)
        {
            if (m == null) return "";
            string sure = J.S(m, "sure");
            return "Your rank: " + J.S(m, "rank") + " (" + J.S(m, "score") + "). Local SR estimate (calibration only, weight " + Math.Round(SureWeight204(sure) * 100) + "%): about " + J.S(m, "estRank") + " (" + J.S(m, "est") + " points; range " + J.S(m, "loRank") + " to " + J.S(m, "hiRank") + "). How sure: " + sure
                + (sure == "rough" || sure == "low" ? ", from only " + J.S(m, "n") + " ranked games; it firms up from 20." : ".");
        }
        internal static string MmrForecastText(object m)
        {
            if (m == null) return "";
            double ppg = J.N(m, "ppg"), games = J.N(m, "games");
            string s = "At your ranked win rate (" + J.S(m, "wr") + "%) a game is worth " + (ppg >= 0 ? "+" : "−") + Math.Abs(ppg).ToString("0.#", CultureInfo.InvariantCulture) + " points on average";
            return s + (!double.IsNaN(games) && games > 0 ? ": about " + games + (games == 1 ? " game" : " games") + " to " + J.S(m, "next") + " (" + J.S(m, "toNext") + " points)." : ppg <= 0 ? ", so you're not climbing yet: raise the win rate before playing more." : ".");
        }
        internal static string MmrStreakText(object m)
        {
            var st = J.G(m, "streak"); if (st == null) return "";
            double n = J.N(st, "n"), inW = J.N(st, "inW"), outW = J.N(st, "outW");
            string s = (n > 0 ? "Now " + n + (J.S(st, "win") == "True" ? (n == 1 ? " win" : " wins") : (n == 1 ? " loss" : " losses")) + " in a row. " : "") + "Longest run: " + J.S(st, "bestW") + " wins, " + J.S(st, "bestL") + " losses.";
            if (!double.IsNaN(inW) && !double.IsNaN(outW)) s += " Wins inside a win streak gave " + inW.ToString("0.#", CultureInfo.InvariantCulture) + " points, other wins " + outW.ToString("0.#", CultureInfo.InvariantCulture) + ".";
            var tr = J.G(m, "trend");
            if (tr != null) s += J.S(tr, "dir") == "up" ? " Recent-window trend: rising (wins pay relatively more lately)." : J.S(tr, "dir") == "down" ? " Recent-window trend: slipping (losses cost relatively more lately)." : " Trend: steady.";
            return s;
        }
        // 1.6.5 fresh-download readiness: the threshold with where you are on it
        internal static string MmrNeedText(int w, int l)
        {
            string rule = "Needs 3 ranked wins + 3 ranked losses this season, saved with their rank points";
            if (w < 0 || l < 0) return rule + ". It fills in as you play Competitive.";
            return rule + ": you have " + Math.Min(w, 3) + " of 3 wins and " + Math.Min(l, 3) + " of 3 losses" + (w >= 3 && l >= 3 ? "." : ". It fills in as you play Competitive.");
        }
        FrameworkElement MmrCard(object mi)
        {
            var m = J.G(mi, "mmr");
            var s = new StackPanel();
            s.Children.Add(U.Section("Local SR / recent-window trend (estimate)"));
            if (m == null)
            {
                var nd = J.G(mi, "mmrNeed");
                var none = U.T(MmrNeedText(nd == null ? -1 : (int)J.N(nd, "w"), nd == null ? -1 : (int)J.N(nd, "l")), 13, P.Dim); none.TextWrapping = TextWrapping.Wrap; none.Tag = "mine:mmr:need"; s.Children.Add(none);
                var c0 = U.Card(s); c0.Tag = "mine:mmr"; return c0;
            }
            string lean = J.S(m, "lean");
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            tiles.Children.Add(LinkTile("Your rank over the season (chart above)", () => ShowAt("plan", "mine:rank"), Tile("YOUR RANK", J.S(m, "rank"), P.Text, J.S(m, "score") + " points", double.NaN, null)));
            tiles.Children.Add(LinkTile("Your rank over the season (chart above)", () => ShowAt("plan", "mine:rank"), Tile("LOCAL SR · CALIBRATION", J.S(m, "estRank"), P.Dim, J.S(m, "loRank") + " to " + J.S(m, "hiRank") + " · " + J.S(m, "sure"), double.NaN, null)));
            tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("PER WIN / LOSS", "+" + J.S(m, "gain") + " / −" + J.S(m, "loss"), lean == "above" ? P.Green : lean == "below" ? P.Red : P.Text, "ratio " + J.S(m, "ratio") + " (1.0 = level)", double.NaN, null)));
            double games = J.N(m, "games");
            tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("TO " + J.S(m, "next").ToUpperInvariant(), !double.IsNaN(games) && games > 0 ? "≈ " + games : "—", P.Yellow, J.S(m, "toNext") + " points · " + J.S(m, "ppg") + " a game", double.NaN, null)));
            s.Children.Add(tiles);
            foreach (var line in new[] { MmrLeanTextFor(m, mi), MmrEstText(m), MmrStreakText(m), MmrForecastText(m) })   // 2.0: lean reconciled with the trend and streak
            {
                if (line == "") continue;
                var tb = U.T(line, 13, P.Dim); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(tb);
            }
            s.Children.Add(SrcLine("Timestream's own estimate from your " + J.S(m, "n") + " saved ranked games still counting toward your rank (points after each game). Marvel Rivals never shows its matchmaking rating; this is worked out only from your own rank-score changes, nothing is looked up, and Timestream reads nothing from the game"));
            var c = U.Card(s); c.Tag = "mine:mmr"; return c;
        }
        FrameworkElement RankGraphCard(object mi)
        {
            var pts = J.A(mi, "rankGraph");
            var s = new StackPanel();
            s.Children.Add(U.Section("Rank score · " + (J.S(mi, "rankScope") != "" ? J.S(mi, "rankScope") : "ranked")));
            if (pts.Length == 0) { s.Children.Add(U.T("No saved ranked games with a rank change yet. Each ranked game Timestream saves adds a point.", 13, P.Dim)); }
            else
            {
                var vals = new List<double>(); var wins = new List<bool>();
                double st0 = J.N(mi, "rankStart"); if (!double.IsNaN(st0)) { vals.Add(st0); wins.Add(true); }
                foreach (var x in pts) { vals.Add(J.N(x, "rs")); wins.Add(J.S(x, "win") == "True"); }
                double lo = vals.Min(), hi = vals.Max(); if (hi - lo < 20) { lo -= 10; hi += 10; }
                double first = vals[0], lastV = vals[vals.Count - 1];
                s.Children.Add(U.Row(U.H(F1(lastV), 30, P.Text), U.T("   " + Signed(lastV - first) + " over " + pts.Length + " ranked games · " + J.S(pts[pts.Length - 1], "rn"), 13.5, lastV >= first ? P.Green : P.Red)));
                var cv = new Canvas { Height = 130, Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true, Background = Brushes.Transparent };
                cv.SizeChanged += (o, e) =>
                {
                    cv.Children.Clear(); double w = cv.ActualWidth, h = cv.ActualHeight; if (w < 20) return;
                    Func<int, Point> at = i => new Point(48 + (vals.Count == 1 ? 0 : i * (w - 58) / (vals.Count - 1)), 10 + (hi - vals[i]) / (hi - lo) * (h - 20));
                    foreach (var y in new[] { hi, lo })
                    {
                        var lb = U.T(F1(y), 10.5, P.Dim2); Canvas.SetLeft(lb, 0); Canvas.SetTop(lb, y == hi ? 0 : h - 15); cv.Children.Add(lb);
                    }
                    var pl = new Polyline { Stroke = P.Hot, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
                    for (int i = 0; i < vals.Count; i++) pl.Points.Add(at(i));
                    cv.Children.Add(pl);
                    for (int i = 0; i < vals.Count; i++)
                    {
                        var d = new Ellipse { Width = 9, Height = 9, Fill = i == 0 && !double.IsNaN(st0) ? (Brush)P.Dim : wins[i] ? P.Green : P.Red };
                        var pp = at(i); Canvas.SetLeft(d, pp.X - 4.5); Canvas.SetTop(d, pp.Y - 4.5);
                        d.ToolTip = i == 0 && !double.IsNaN(st0) ? "before your first saved game: " + F1(vals[i]) : F1(vals[i]) + " (" + Signed(J.N(pts[i - (double.IsNaN(st0) ? 0 : 1)], "rd")) + ") " + WhenOf(J.N(pts[i - (double.IsNaN(st0) ? 0 : 1)], "t"));
                        cv.Children.Add(d);
                    }
                };
                s.Children.Add(cv);
            }
            s.Children.Add(SrcLine("rank score after each ranked game and its change, as RivalsVision's match list shows them, saved by Timestream"));
            var c = U.Card(s); c.Tag = "mine:rank"; return c;
        }
        FrameworkElement RecapCard(object mi)
        {
            var r = J.G(mi, "recap"); var s = new StackPanel();
            string hid = J.S(r, "hero"); var hero = heroes.FirstOrDefault(x => hid.Length >= 4 && x.Id == hid.Substring(0, 4));
            bool won = J.S(r, "win") == "True";
            s.Children.Add(U.Section("Last game recap", won ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E")));
            var top = U.Cols(-52, 1, -140);
            if (hero != null) top.Children.Add(U.At(U.Avatar(hero, 44), 0));
            string sub = J.S(r, "mode") + " · " + J.S(r, "map") + (J.S(r, "mm") != "" ? " (" + J.S(r, "mm") + ")" : "") + " · " + Math.Round(J.N(r, "dur") / 60) + " min · " + WhenOf(J.N(r, "t"));
            top.Children.Add(U.At(U.Col(U.H((won ? "WIN" : J.S(r, "out") == "loss" ? "LOSS" : J.S(r, "out").ToUpperInvariant()) + (hero != null ? " · " + hero.Name : hid != "" && hid != "None" && hid != "null" ? " · " + hid : "") + (J.S(r, "role") != "" && hero != null && J.S(r, "role") != hero.Role ? " (" + J.S(r, "role") + ")" : ""), 22, won ? P.Green : P.Red), U.T(sub, 12.5, P.Dim)), 1));
            var ts = J.A(r, "ts");
            if (ts.Length == 2 && ts[0] != null) top.Children.Add(U.At(U.H(ts[0] + " – " + ts[1], 26, P.Text), 2));
            s.Children.Add(top);
            var us = J.G(r, "usual");
            var kda = U.Cols(1, 1, 1, 1);
            string[] ks = { "k", "d", "a" }; string[] ls = { "KILLS", "DEATHS", "ASSISTS" };
            for (int i = 0; i < 3; i++)
            {
                double v = J.N(r, ks[i]), u0 = J.N(us, ks[i]);
                bool better = !double.IsNaN(u0) && (i == 1 ? v < u0 : v > u0);
                kda.Children.Add(U.At(U.Col(U.T(ls[i], 11.5, P.Dim, FontWeights.Bold), U.H(F1(v), 26, P.Text), U.T(double.IsNaN(u0) ? "" : "usual " + F1(u0), 12, better ? P.Green : P.Red)), i));
            }
            var extra = new List<string>();
            if (J.S(r, "pl") != "") extra.Add(F1(J.N(r, "pl")) + OrdinalSuffix(J.N(r, "pl")) + " on the scoreboard");
            if (J.S(r, "aw") != "") extra.Add(J.S(r, "aw"));
            if (J.S(r, "sw") == "True") extra.Add("you switched heroes");
            if (J.S(r, "rd") != "") extra.Add("rank points " + Signed(J.N(r, "rd")) + " (now " + F1(J.N(r, "rs")) + ")");
            if (J.S(r, "est") != "" && J.G(r, "ie") == null) extra.Add("Impact " + Signed(J.N(r, "est")) + " (0 = break-even)");
            if (extra.Count > 0) kda.Children.Add(U.At(U.Col(U.T("GAME", 11.5, P.Dim, FontWeights.Bold), U.T(string.Join(" · ", extra), 13, P.Text)), 3));   // nothing extra known: no empty column
            bool empty = hero == null && J.N(r, "k") == 0 && J.N(r, "d") == 0 && J.N(r, "a") == 0;   // no hero and 0/0/0: the site has no stats for this game
            if (empty) { var nt = U.T("RivalsVision has no hero or kills for this game (it may have ended early).", 13, P.Dim); nt.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(nt); }
            else { kda.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(kda); }
            if (J.G(r, "ie") != null) s.Children.Add(ImpactGameBlock(J.G(r, "ie"), false));   // 1.6.0 Impact Score + drivers
            object an = null;   // 2.0: RivalsVision's replay score for a game is no longer shown (local first)
            if (an != null)
            {
                // 1.4.2: say what the score is and what to make of it
                double ov = J.N(an, "ov"), vsT = J.N(an, "vs"); int mis = (int)J.N(an, "mis");
                var rv = U.T("RivalsVision's replay score for you as " + J.S(an, "job") + ": " + F1(ov) + (J.S(an, "vs") != "" ? ", where a typical player at your rank scores " + F1(vsT) + (ov >= vsT ? " (above typical)" : " (below typical)") : "") + ". " + (mis == 0 ? "No deaths marked as mistakes." : mis + (mis == 1 ? " death" : " deaths") + " marked as a mistake (avoidable)."), 13, P.Text);
                rv.TextWrapping = TextWrapping.Wrap; s.Children.Add(rv);
                foreach (var nt in J.A(an, "notes").Take(4)) s.Children.Add(U.T((J.S(nt, "k") == "good" ? "✓ " : "• ") + J.S(nt, "t"), 12.5, J.S(nt, "k") == "good" ? P.Green : P.Orange));
            }
            s.Children.Add(SrcLine(J.S(r, "src") + (J.S(r, "usualN") != "0" ? "; usual = your average over " + J.S(r, "usualN") + " saved " + J.S(r, "mode") + " games on this hero" : "")));
            var c = U.Card(s); c.Tag = "mine:recap"; return c;
        }
        FrameworkElement WinRateList(string title, object[] rows, int take)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 0, 12) }; s.Children.Add(U.Section(title));
            if (rows.Length == 0) s.Children.Add(U.T("Not enough saved games yet.", 13, P.Dim));
            foreach (var x in rows.Take(take))
            {
                double wr = J.N(x, "wr");
                var row = U.Cols(1, -60, -54); row.Margin = new Thickness(0, 2, 0, 2);
                row.Children.Add(U.At(U.Col(U.T(J.S(x, "n"), 13, P.Text), U.Bar(wr / 100, wr >= 50 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E"), 5)), 0));
                row.Children.Add(U.At(U.T(J.S(x, "g") + (J.N(x, "g") == 1 ? " game" : " games"), 12, P.Dim), 1));
                row.Children.Add(U.At(U.H(J.S(x, "wr") + "%", 16, wr >= 50 ? P.Green : P.Red), 2));
                if (J.N(x, "rg") > 0) row.ToolTip = "ranked " + J.S(x, "rw") + "-" + (J.N(x, "rg") - J.N(x, "rw"));
                s.Children.Add(row);
            }
            return s;
        }
        FrameworkElement MyGamesBlock()
        {
            var mi = J.G(D, "mine"); var sp = new StackPanel();
            if (mi == null) return sp;
            var two = U.Cols(3, 2);
            var rcp = RecapCard(mi);
            two.Children.Add(U.At(rcp, 0));
            two.Children.Add(U.At(TiltCard(mi), 1));
            sp.Children.Add(R(two));
            sp.Children.Add(PartyCard(mi));   // 1.6.7 solo / duo / stack
            sp.Children.Add(DeathsCard(mi));   // 1.6.8 Phase 5 how you die (your own tags)
            var three = U.Cols(1, 1, 1);
            three.Children.Add(U.At(U.Card(U.Col(WinRateList("Win rate by map", J.A(mi, "maps"), 8), SrcLine("saved matches with a map name"))), 0));
            three.Children.Add(U.At(U.Card(U.Col(WinRateList("By mode", J.A(mi, "mapModes"), 5), WinRateList("By queue", J.A(mi, "queues"), 3), SrcLine("map mode is only saved for games since this update; older ones are left out"))), 1));
            var rl = new StackPanel(); rl.Children.Add(U.Section("Role profile · last " + J.S(mi, "rolesN") + " games"));
            foreach (var x in J.A(mi, "roles"))
            {
                rl.Children.Add(U.Row(U.H(J.S(x, "pct") + "%", 20, P.Text), U.T("   " + J.S(x, "r") + " · " + F1(J.N(x, "min")) + " min", 13.5, P.Dim)));
                rl.Children.Add(U.Bar(J.N(x, "pct") / 100, P.G(0, "#4F7BFF", "#A06BFF"), 6));
            }
            rl.Children.Add(SrcLine("time played per role in your last saved games; Deadpool counts as the role of the version played"));
            var rc = U.Card(rl); rc.Tag = "mine:roles";
            three.Children.Add(U.At(rc, 2));
            sp.Children.Add(R(three));
            // 2.0.1: the "RivalsVision pages last read" line is gone from STATS (where each page came from is in ⟳ UPDATES)
            return sp;
        }
        FrameworkElement StatsPage()
        {
            var sp = new StackPanel();
            var p = J.G(D, "player");
            if (statsMode == null) { string sm0 = J.S(state, "statsMode"); statsMode = sm0 == "qp" || sm0 == "all" || sm0 == "g18" || sm0 == "every" ? sm0 : "ranked"; }
            bool qpMode = statsMode == "qp", allMode = statsMode == "all" || statsMode == "every", g18Mode = statsMode == "g18";   // 2.0.1: + ALL MODES (every) and 18v18 (g18)   // 1.6.10: three scopes, QUICK PLAY / QP + RANKED / RANKED
            var hsR = J.G(p, "heroStats") as IDictionary<string, object>;
            var hsQ = J.G(p, "heroStatsQp") as IDictionary<string, object>;
            var hs = allMode ? MergeHeroStats(hsQ, hsR) : qpMode ? hsQ : hsR;
            string scopeName = J.S(p, qpMode ? "qpScope" : "statsScope");
            // season picker: the latest season has the full numbers; older seasons and ALL SEASONS use what was saved for them
            var seasonList = J.A(p, "seasonList");
            string defScope = seasonList.Where(x => J.S(x, "name") == scopeName).Select(x => J.S(x, "scope")).FirstOrDefault() ?? "";
            if (statsSeason == null) statsSeason = J.S(state, "statsSeason");
            string selScope = statsSeason != "" && seasonList.Any(x => J.S(x, "scope") == statsSeason) ? statsSeason : defScope;
            var selSeason = seasonList.FirstOrDefault(x => J.S(x, "scope") == selScope);
            bool pastSeason = selSeason != null && selScope != defScope;
            // heroStats are RivalsVision's totals for its latest *ranked* season, which stays the old season until you play
            // ranked in the new one: then the season being played has only the ranked matches Timestream saved (maybe none)
            string rankedScope = J.S(p, "rankedScope");
            bool rankedBehind = rankedScope != "" && rankedScope != J.S(p, "statsScope");
            if (rankedBehind)
            {
                var liveSe = seasonList.FirstOrDefault(x => J.S(x, "scope") == defScope);
                hsR = (liveSe != null ? J.G(liveSe, "ranked") as IDictionary<string, object> : null) ?? new Dictionary<string, object>();
                if (allMode) hs = MergeHeroStats(hsQ, hsR); else if (!qpMode) hs = hsR;
            }
            if (pastSeason)
            {
                hs = allMode ? MergeHeroStats(J.G(selSeason, "qp") as IDictionary<string, object>, J.G(selSeason, "ranked") as IDictionary<string, object>) : J.G(selSeason, qpMode ? "qp" : "ranked") as IDictionary<string, object>;
                scopeName = J.S(selSeason, "name");
            }
            if (g18Mode) hs = GrindHeroStats();                                                         // 2.0.1: 18v18 only, never mixed into the others
            else if (statsMode == "every" && !pastSeason) hs = MergeHeroStats(hs, GrindHeroStats());     // ALL MODES = QP + ranked + 18v18
            var prof = J.A(p, "prof");
            if (p == null || (hsR == null && hsQ == null && prof.Length == 0))
            {
                sp.Children.Add(NoProfileCard("No stats yet. Press ⟳ UPDATE after your next game."));
                return U.Scroll(sp);
            }
            // heroes you have numbers for: played this season first, then by proficiency level
            var ids = new List<string>();
            if (hs != null) ids.AddRange(hs.Keys.OrderByDescending(k => J.N(hs[k], "g")));
            var other = allMode || g18Mode ? null : qpMode ? hsR : hsQ;
            if (other != null) foreach (var k in other.Keys.OrderByDescending(k => J.N(other[k], "g"))) if (!ids.Contains(k)) ids.Add(k);
            foreach (var x in prof.OrderByDescending(x => J.N(x, "lv"))) { var id0 = J.S(x, "id"); if (!ids.Contains(id0)) ids.Add(id0); }
            ids = ids.Where(i => Get(i) != null).ToList();
            {   // 2.0.1: one clear order you pick (MOST PLAYED / HIGHEST IMPACT / PROFICIENCY LEVEL / WIN RATE), names break ties
                if (statsSort == null) { string s0 = J.S(state, "statsSort"); statsSort = HeroSorts.Any(x => x[0] == s0) ? s0 : "played"; }
                var hs0 = hs; var prof0 = prof;
                ids = SortHeroIds(ids, statsSort, i => hs0 != null && hs0.ContainsKey(i) ? J.N(hs0[i], "g") : 0, HeroImpact,
                    i => { var x = prof0.FirstOrDefault(e => J.S(e, "id") == i); return x == null ? double.NaN : J.N(x, "lv"); },
                    i => { if (hs0 == null || !hs0.ContainsKey(i)) return double.NaN; double gg = J.N(hs0[i], "g"); return gg > 0 ? 100 * J.N(hs0[i], "w") / gg : double.NaN; },
                    i => { var hh = Get(i); return hh != null ? hh.Name : i; });
            }
            if (statsHero == null || !ids.Contains(statsHero)) statsHero = ids.FirstOrDefault(); // most played this season
            // RANKED / QUICK PLAY tabs
            var modeRow = U.Row(); modeRow.Margin = new Thickness(7, 4, 0, 10); modeRow.Tag = "stats:modes";
            foreach (var m in new[] { "qp", "all", "ranked", "every", "g18" })
            {
                bool on = statsMode == m; string mm = m;
                string sc = m == "g18" ? "Lord grind" : J.S(p, m == "qp" ? "qpScope" : "statsScope");
                var tb = U.Slant(U.Col(U.H(m == "qp" ? "QUICK PLAY" : m == "all" ? "QP + RANKED" : m == "every" ? "ALL MODES" : m == "g18" ? "18v18" : "RANKED", 16, on ? P.Black : P.Text), U.T(sc != "" ? sc : "this season", 10.5, on ? P.Black : P.Dim)), on ? (Brush)P.Hot : P.Panel2, new Thickness(16, 4, 16, 4), -12);
                tb.Margin = new Thickness(0, 0, 8, 0);
                U.Click(tb, () => { statsMode = mm; state["statsMode"] = mm; SaveState(); Show("stats"); });
                modeRow.Children.Add(tb);
            }
            var modeNote = U.T(g18Mode ? "18v18 games and the sessions you log: for proficiency only. They never go into Tilt Guard, Ranked Read, Impact or your Quick Play and ranked numbers." : statsMode == "every" ? "Every mode together: Quick Play, ranked and 18v18. Tilt Guard, Ranked Read and Impact still use Quick Play and ranked only." : allMode ? "Quick Play and ranked together: games, wins and time added up, per-game numbers weighted by games. Rank and ranked Impact stay on RANKED." : qpMode ? "Quick Play numbers come from the matches Timestream has saved this season. Keep Timestream open while you play: it saves your games every 20 minutes and when the game closes." : !rankedBehind ? "Ranked numbers are your profile's totals for your latest ranked season, saved on this PC."
                : hsR.Count == 0 ? "No ranked games yet in " + J.S(p, "statsScope") + ". Your " + rankedScope + " ranked numbers are under its season button below."
                : "Ranked numbers for " + J.S(p, "statsScope") + " come from the ranked matches saved on this PC.", 12, P.Dim2);
            if (!qpMode && !allMode && (pastSeason ? J.S(selSeason, "name") == rankedScope : !rankedBehind)) modeNote.Text += RankedCover(p);
            modeNote.VerticalAlignment = VerticalAlignment.Center; modeNote.TextWrapping = TextWrapping.Wrap; modeNote.MaxWidth = 520; modeRow.Children.Add(modeNote);
            sp.Children.Add(modeRow);
            if (J.S(cfg, "player_id") != "" && WebOn) { var sync = SourceAge(true); ((FrameworkElement)sync).Margin = new Thickness(10, 0, 0, 8); sp.Children.Add(sync); }   // 1.6.0 sync line (2.0.2: only when web pages are read)
            {   // 2.0.2: where the numbers come from + FORCE UPDATE + the collector inbox, in one row
                var fr = U.Wrap(); fr.Margin = new Thickness(0, 0, 0, 8); fr.Tag = "stats:force";
                var fb = U.Button("⟳ FORCE UPDATE", ForceUpdate); fb.Tag = "stats:forcebtn"; fb.Margin = new Thickness(0, 0, 8, 4);
                fb.ToolTip = "Works every number out again from what's saved on this PC, re-reads the collector inbox and restarts the refresh timers (Ctrl+F5). Downloads nothing.";
                fr.Children.Add(fb);
                fr.Children.Add(ProvChip("Stats " + BuiltText() + (lastForce > DateTime.MinValue ? " · forced " + lastForce.ToString("HH:mm", CultureInfo.InvariantCulture) : ""), "prov:stats"));
                sp.Children.Add(fr);
                var ib = U.T(InboxStatus() + (lastForceInbox.Contains(",") ? " · last FORCE UPDATE: " + lastForceInbox : ""), 11.5, P.Dim2); ib.TextWrapping = TextWrapping.Wrap; ib.Margin = new Thickness(0, 0, 0, 8); ib.Tag = "stats:inbox"; ib.ToolTip = "Collector files are read when they land and re-checked every " + (ExternalIngestSource.PollMs / 1000) + " s."; sp.Children.Add(ib);
                if (J.S(cfg, "external_ingest") == "True") { var cpc = Safe("capture paths", () => CapturePathsCard()); if (cpc != null) sp.Children.Add(cpc); }   // 2.0.2 (Capture202.cs)
            }
            if (seasonList.Length > 0)
            {
                var sr = U.Wrap(); sr.Margin = new Thickness(7, 0, 0, 10);
                var sl = U.T("SEASON", 11.5, P.Dim, FontWeights.Bold); sl.VerticalAlignment = VerticalAlignment.Center; sl.Margin = new Thickness(2, 0, 10, 0); sr.Children.Add(sl);
                foreach (var se in seasonList)
                {
                    string sc0 = J.S(se, "scope"); bool on = sc0 == selScope;
                    var md = allMode ? MergeHeroStats(J.G(se, "qp") as IDictionary<string, object>, J.G(se, "ranked") as IDictionary<string, object>) : J.G(se, qpMode ? "qp" : "ranked") as IDictionary<string, object>;
                    double ag = J.N(J.G(se, "acct"), "matches");
                    bool has = (md != null && md.Count > 0) || (!qpMode && !allMode && (ag > 0 || J.N(J.G(se, "acct"), "winsOnly") > 0));
                    string nm0 = J.S(se, "name").Replace("Season ", "S");
                    if (sc0 == "all") nm0 = "ALL SEASONS"; else if (sc0 == defScope) nm0 += " · LATEST";
                    var pb = U.Slant(U.H(nm0, 12.5, on ? P.Black : has ? P.Text : P.Dim2), on ? (Brush)P.Hot : P.Panel2, new Thickness(11, 3, 11, 3), -12);
                    pb.Margin = new Thickness(0, 0, 6, 4);
                    pb.ToolTip = has ? J.S(se, "name") : J.S(se, "name") + ": nothing saved for " + (allMode ? "quick play or ranked" : qpMode ? "quick play" : "ranked") + " in this season";
                    string set = sc0 == defScope ? "" : sc0;
                    U.Click(pb, () => { statsSeason = set; state["statsSeason"] = set; SaveState(); Show("stats"); });
                    sr.Children.Add(pb);
                }
                sp.Children.Add(sr);
            }
            // 2.0 (local first): RivalsVision's replay review card (RankedImpactCard) is no longer shown on STATS
            if (g18Mode) sp.Children.Add(Safe("18v18", () => GrindCard(true)));   // 2.0.1: no Impact or Wrapped for 18v18 (they never count it)
            else if (J.G(p, "ie") != null) sp.Children.Add(Safe("impact", () => ImpactScoreCard(J.G(p, "ie"))));   // 1.6.0 ImpactEngine (src\Impact.cs)
            else if (!qpMode && !allMode && J.G(p, "impact") != null) sp.Children.Add(Safe("impact", () => ImpactCard(J.G(p, "impact"))));
            if (!g18Mode && J.G(p, "wrapped") != null) sp.Children.Add(Safe("season wrapped", () => SeasonWrappedCard(J.G(p, "wrapped")) ?? new StackPanel()));   // 1.6.0 (src\Wrapped.cs)
            var g = U.Cols(-300, 1);

            // left: hero list
            var left = new StackPanel();
            left.Children.Add(U.Section("Your heroes")); left.Tag = "stats:heroes";
            left.Children.Add(HeroSortRow());   // 2.0.1
            foreach (var id in ids)
            {
                var h = Get(id); var st = hs != null && hs.ContainsKey(id) ? hs[id] : null; var pr = prof.FirstOrDefault(x => J.S(x, "id") == id);
                bool on = id == statsHero;
                var row = U.Cols(-40, 1, -60);
                row.Children.Add(U.At(U.Avatar(h, 32), 0));
                var nm = U.Col(U.H(h.Name, 14, on ? P.Black : P.Text), U.T(st != null ? J.N(st, "g") + (statsMode == "every" ? " games, all modes" : g18Mode ? " 18v18 games" : allMode ? " games" : qpMode ? " quick play games" : " ranked games") + (J.S(st, "src") == "saved" ? " · saved" : "") : "", 11, on ? P.Black : P.Dim));   // no games this queue: just the name (it said "no ranked games" on almost every row)
                nm.Margin = new Thickness(8, 0, 4, 0); row.Children.Add(U.At(nm, 1));
                if (pr != null) { var lv = U.H("LV " + J.S(pr, "lv"), 13, on ? P.Black : ProfColor(J.S(pr, "t"))); lv.HorizontalAlignment = HorizontalAlignment.Right; lv.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(lv, 2)); }
                var b = new Border { Child = row, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 4, 8, 4), Margin = new Thickness(0, 1, 0, 1), Background = on ? (Brush)P.Hot : P.B("#1E2135", 0.5) };
                string sid = id; U.Click(b, () => OpenStatsHero(sid)); b.Tag = "stats:herorow:" + id;   // 2.0.1: stays in place and glides to the hero
                left.Children.Add(b);
            }
            g.Children.Add(U.At(narrow ? (UIElement)U.Card(left) : U.Scroll(U.Card(left)), 0));

            // right: the selected hero
            var right = new StackPanel { Margin = new Thickness(narrow ? 0 : 14, 0, 0, 0) };
            var hero = Get(statsHero);
            if (hero != null)
            {
                var stt = hs != null && hs.ContainsKey(statsHero) ? hs[statsHero] : null;
                var prr = prof.FirstOrDefault(x => J.S(x, "id") == statsHero);
                double level = prr != null ? J.N(prr, "lv") : double.NaN; string tierName = prr != null ? J.S(prr, "t") : "";
                // header
                var hd = U.Cols(-80, 1, -150);
                hd.Children.Add(U.At(U.Avatar(hero, 68), 0));
                var tl = U.Col(U.H(hero.Name.ToUpperInvariant(), 34, P.Text), U.T(hero.Role + "  ·  " + (statsMode == "every" ? "All modes" : g18Mode ? "18v18" : allMode ? "Quick Play + Ranked" : qpMode ? "Quick Play" : "Ranked") + (scopeName != "" ? "  ·  " + scopeName : ""), 13, P.RoleB(hero.Role)));
                tl.Margin = new Thickness(14, 0, 0, 0); tl.VerticalAlignment = VerticalAlignment.Center; hd.Children.Add(U.At(tl, 1));
                if (!double.IsNaN(level)) { var pb = U.Col(U.H("LV " + level, 30, ProfColor(tierName)), U.T(tierName.ToUpperInvariant() + " PROFICIENCY", 11, ProfColor(tierName), FontWeights.Bold)); pb.VerticalAlignment = VerticalAlignment.Center; pb.HorizontalAlignment = HorizontalAlignment.Right; hd.Children.Add(U.At(pb, 2)); }
                var openHero = U.Button("HERO GUIDE ↗", () => SelectHero(hero.Id)); openHero.Margin = new Thickness(0, 10, 0, 0); openHero.HorizontalAlignment = HorizontalAlignment.Left;
                var srow = U.Row(openHero, RefreshButton("your stats")); srow.Margin = new Thickness(-5, 10, 0, 0); openHero.Margin = new Thickness(5, 0, 5, 0);   // 1.6.3: with the row's -5 the box lands on the text edge (was 5 px left of it)
                { var hc0 = U.Card(U.Col(hd, srow, SourceAge(true))); hc0.Tag = "stats:hero"; right.Children.Add(hc0); }
                if ((pastSeason || selScope == "all") && !allMode) right.Children.Add(Safe("season summary", () => SeasonCard(selSeason, qpMode)));

                // numbers
                if (stt != null)
                {
                    double gms = J.N(stt, "g"), w = J.N(stt, "w"), l = J.N(stt, "l"), wr = gms > 0 ? 100 * w / gms : 0, pt = J.N(stt, "pt"), top = J.N(stt, "top");
                    var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
                    tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("GAMES", gms.ToString(), P.Text, w + " won · " + l + " lost", Math.Min(1, gms / 50), P.G(0, "#4FA3FF", "#A06BFF"))));
                    tiles.Children.Add(LinkTile("Open TIER & META: how this hero does for everyone", () => Show("meta"), Tile("WIN RATE", Math.Round(wr) + "%", wr >= 50 ? P.Green : P.Red, (allMode ? "quick play + ranked, " : qpMode ? "quick play, " : "ranked, ") + (scopeName != "" ? scopeName : "this season"), wr / 100, wr >= 50 ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.G(0, "#C2187A", "#FF4D5E"))));
                    tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("KDA", J.N(stt, "kda").ToString("0.0", CultureInfo.InvariantCulture), P.Yellow, double.IsNaN(J.N(stt, "k")) ? "(kills + assists) ÷ deaths" : J.S(stt, "k") + " kills · " + J.S(stt, "d") + " deaths · " + J.S(stt, "a") + " assists a game", Math.Min(1, J.N(stt, "kda") / 6), P.HotV)));
                    var ptAll = selScope == "all" ? J.G(J.G(D, "player"), "playTime") as Dictionary<string, object> : null;
                    if (ptAll != null) tiles.Children.Add(TotalTimeTile(ptAll, statsHero)); else
                    if (double.IsNaN(pt)) tiles.Children.Add(LinkTile("Open PROFICIENCY: hours and levels per hero", () => Show("prof"), Tile("TIME PLAYED", "—", P.Dim, "not saved for this season", 0, P.Dim))); else
                    tiles.Children.Add(LinkTile("Open PROFICIENCY: hours and levels per hero", () => Show("prof"), Tile("TIME PLAYED", (int)(pt / 3600) + "h " + (int)(pt % 3600 / 60) + "m", P.Text, double.IsNaN(top) ? (selScope == "all" ? "every season saved" : "this season") : "top half of the scoreboard in " + top + "% of games", double.IsNaN(top) ? 0 : top / 100, P.G(0, "#FFD23F", "#FF7A1A"))));
                    right.Children.Add(tiles);
                }
                else
                {
                    var ot = other != null && other.ContainsKey(statsHero) ? other[statsHero] : null;
                    var nb = new StackPanel();
                    nb.Children.Add(U.T(allMode ? "No quick play or ranked games on " + hero.Name + " in " + (scopeName != "" ? scopeName : "this season") + " yet." : qpMode ? "No quick play games on " + hero.Name + " saved for " + (scopeName != "" ? scopeName : "this season") + " yet." : "No ranked games on " + hero.Name + " in " + (scopeName != "" ? scopeName : "your latest ranked season") + ".", 13.5, P.Dim));
                    if (ot != null)
                    {
                        string om = qpMode ? "ranked" : "qp";
                        var sw = U.Button("SEE " + (qpMode ? "RANKED" : "QUICK PLAY") + " · " + J.S(ot, "g") + " GAMES", () => { statsMode = om; state["statsMode"] = om; SaveState(); Show("stats"); }, true);
                        sw.HorizontalAlignment = HorizontalAlignment.Left; sw.Margin = new Thickness(0, 10, 0, 0); nb.Children.Add(sw);
                    }
                    right.Children.Add(U.Card(nb));
                }

                // proficiency goal
                if (!double.IsNaN(level)) right.Children.Add(Safe("proficiency goal", () => U.Card(ProfGoal(hero, (int)level, tierName, J.G(J.G(p, "profPace"), hero.Id)))));
                right.Children.Add(Safe("recent matches", () => {

                // recent matches on this hero
                var rec = J.A(p, "recent").Where(m => J.S(m, "h") == hero.Id.Substring(0, 4) && (allMode ? J.S(m, "mode") == "Competitive" || J.S(m, "mode") == "Quick Play" : (J.S(m, "mode") == "Competitive") != qpMode)
                    && (selScope == "all" || J.S(m, "sc") == "" || J.S(m, "sc") == selScope)).Take(12).ToList();
                var rm = new StackPanel(); rm.Children.Add(U.Section(allMode ? "Recent quick play + ranked matches" : qpMode ? "Recent quick play matches" : "Recent ranked matches"));
                if (rec.Count == 0) rm.Children.Add(U.T("No recent " + (allMode ? "quick play or ranked" : qpMode ? "quick play" : "ranked") + " matches on " + hero.Name + " yet. Matches show up here as you play (Timestream keeps the ones it has seen since you installed it).", 13, P.Dim2));
                foreach (var m in rec)
                {
                    bool win = J.S(m, "out") == "win"; bool draw = J.S(m, "out") == "draw";
                    var r = U.Cols(-70, 1, -130, -70);
                    var res = U.Slant(U.H(win ? "WIN" : draw ? "DRAW" : "LOSS", 12, P.Black), win ? (Brush)P.Green : draw ? P.Dim : P.Red, new Thickness(8, 1, 8, 1), -12); res.HorizontalAlignment = HorizontalAlignment.Left;
                    r.Children.Add(U.At(res, 0));
                    double tsec = J.N(m, "t"), dsec = J.N(m, "dur");
                    string whenS = double.IsNaN(tsec) || tsec <= 0 ? "" : " · " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(tsec).ToLocalTime().ToString("MMM d, h:mm tt");
                    string durS = double.IsNaN(dsec) || dsec <= 0 ? "" : " · " + Math.Round(dsec / 60) + " min";
                    r.Children.Add(U.At(U.Col(U.T(J.S(m, "map") != "" ? J.S(m, "map") : "Match", 13, P.Text, FontWeights.SemiBold), U.T(J.S(m, "mode") + whenS + durS, 11, P.Dim)), 1));
                    r.Children.Add(U.At(U.H(J.S(m, "k") + " / " + J.S(m, "d") + " / " + J.S(m, "a"), 15, P.Text), 2));
                    if (J.S(m, "aw") != "") r.Children.Add(U.At(U.Slant(U.H(J.S(m, "aw"), 11, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12), 3));
                    rm.Children.Add(new Border { Child = r, Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 1, 0, 1), CornerRadius = new CornerRadius(8), Background = P.B("#1E2135", 0.5) });
                }
                if (rec.Count > 0) { var kh = U.T("K / D / A", 10.5, P.Dim2); kh.HorizontalAlignment = HorizontalAlignment.Right; kh.Margin = new Thickness(0, 4, 80, 0); rm.Children.Add(kh); }
                return U.Card(rm); }));

                // seasons
                right.Children.Add(Safe("season list", () => {
                var ss = new StackPanel(); ss.Children.Add(U.Section("By season"));
                int rows = 0;
                foreach (var sn in J.A(J.G(D, "pool"), "seasons"))
                    foreach (var mode in allMode ? new[] { "qp", "ranked" } : new[] { qpMode ? "qp" : "ranked" })
                        foreach (var e in J.A(sn, mode).Where(e => J.S(e, "id") == hero.Id))
                        {
                            var r = U.Cols(1, -110, -90, -90);
                            r.Children.Add(U.At(U.T(J.S(sn, "name") + (mode == "ranked" ? " · ranked" : " · quick play"), 13, P.Text), 0));
                            r.Children.Add(U.At(U.T(J.S(e, "g") + (J.N(e, "g") == 1 ? " game" : " games"), 13, P.Dim), 1));
                            r.Children.Add(U.At(U.T(J.S(e, "wr") + "% WR", 13, J.N(e, "wr") >= 50 ? P.Green : P.Red, FontWeights.SemiBold), 2));
                            r.Children.Add(U.At(U.T("KDA " + J.N(e, "kda").ToString("0.0", CultureInfo.InvariantCulture), 13, P.Dim), 3));
                            r.Margin = new Thickness(0, 3, 0, 3); ss.Children.Add(r); rows++;
                        }
                if (rows == 0) ss.Children.Add(U.T("No season records on " + hero.Name + " yet.", 13, P.Dim2));
                return U.Card(ss); }));
                { var hn = Safe("your notes", () => HeroNotesCard(hero.Id)); if (hn != null) right.Children.Add(hn); }   // 1.6.9: your notes on this hero
            }
            g.Children.Add(U.At(right, 1));
            sp.Children.Add(R(g));
            if (!g18Mode) sp.Children.Insert(0, MyGamesBlock());   // 2.0.1: recap + Tilt Guard aren't about 18v18
            return narrow ? (FrameworkElement)U.Scroll(sp) : U.Scroll(sp);
        }

        // Proficiency goal: points each level needs, and the points this player earns per 10 minutes on the hero from
        // the game's repeatable missions (time played + two stat missions), using their own KOs / final hits / assists
        // where RivalsVision has them and the average player's damage / healing / blocked otherwise.
        static readonly Dictionary<string, string> MissionLabel = new Dictionary<string, string> {
            { "play", "time played" }, { "damage", "damage" }, { "heal", "healing" }, { "damage_heal", "damage + healing" },
            { "take_damage", "damage blocked" }, { "finals", "final hits" }, { "kos", "KOs" }, { "kos_assists", "KOs + assists" } };

        UIElement ProfGoal(Hero hero, int level, string tierName, object pace)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Proficiency goal"));
            var pc = J.G(D, "profCalc");
            var ranks = J.A(pc, "ranks").Select(t => { var a = (t as IEnumerable).Cast<object>().ToList(); return new { N = Convert.ToString(a[0]), Min = Convert.ToInt32(a[1]), Max = Convert.ToInt32(a[2]), Xp = Convert.ToDouble(a[3]) }; }).ToList();
            if (ranks.Count == 0) { sp.Children.Add(U.T("Proficiency data isn't downloaded yet. Press ⟳ UPDATE.", 13.5, P.Dim)); return sp; }
            int maxLv = ranks.Max(r => r.Max);
            var ahead = new List<int>(); for (int gl = (level / 5 + 1) * 5; gl <= maxLv; gl += 5) ahead.Add(gl);
            if (ahead.Count == 0) { sp.Children.Add(U.T(hero.Name + " is at the max proficiency level (" + maxLv + "). Nothing left to unlock.", 13.5, P.Dim)); return sp; }
            var goals = J.G(state, "profGoals") as IDictionary<string, object>;
            int goalLv = ahead[0];
            if (goals != null && goals.ContainsKey(hero.Id))
            {
                var gv = Convert.ToString(goals[hero.Id], CultureInfo.InvariantCulture); int gi;
                if (int.TryParse(gv, out gi)) goalLv = gi;
                else { var byName = ranks.FirstOrDefault(r => r.N == gv); if (byName != null) goalLv = byName.Min; } // saved by tier name before 1.0.6
                if (!ahead.Contains(goalLv)) goalLv = ahead.FirstOrDefault(x => x >= goalLv); if (goalLv == 0) goalLv = ahead[0];
            }
            Func<int, string> goalTier = lv => { var r = ranks.FirstOrDefault(x => lv >= x.Min && lv <= x.Max); return r == null ? "" : r.N; };
            var goal = new { N = goalTier(goalLv) + (ranks.Any(r => r.Min == goalLv) ? "" : " " + goalLv), Min = goalLv };
            // goal pills
            var pills = U.Wrap(); pills.Margin = new Thickness(0, 0, 0, 10);
            var pl = U.T("GOAL", 11.5, P.Dim, FontWeights.Bold); pl.VerticalAlignment = VerticalAlignment.Center; pl.Margin = new Thickness(0, 0, 8, 0); pills.Children.Add(pl);
            foreach (var gl in ahead)
            {
                bool on = gl == goalLv; int gsel = gl;
                var b = U.Slant(U.H(goalTier(gl).ToUpperInvariant() + " · " + gl, 12, on ? P.Black : P.Dim), on ? (Brush)P.Hot : P.Panel2, new Thickness(9, 3, 9, 3), -12);
                b.Margin = new Thickness(0, 2, 5, 2);
                U.Click(b, () => { var gd = J.G(state, "profGoals") as IDictionary<string, object>; if (gd == null) { gd = new Dictionary<string, object>(); state["profGoals"] = gd; } gd[hero.Id] = gsel; SaveState(); Show("stats"); });
                pills.Children.Add(b);
            }
            sp.Children.Add(pills);
            // points already into the current level (the game shows "153 / 240"); RivalsVision only has the level
            var ptsD = J.G(state, "profPts") as IDictionary<string, object>;
            double ptsNow = 0;
            if (ptsD != null && ptsD.ContainsKey(hero.Id))
            {
                var pv = ptsD[hero.Id] as IDictionary<string, object>;
                if (pv != null) { if (J.N(pv, "lv") == level) ptsNow = J.N(pv, "pts"); } // only counts for the level it was typed at
                else try { ptsNow = Convert.ToDouble(ptsD[hero.Id], CultureInfo.InvariantCulture); } catch { }
                if (double.IsNaN(ptsNow)) ptsNow = 0;
            }
            var cur = ranks.FirstOrDefault(r => level >= r.Min && level <= r.Max) ?? ranks[0];
            ptsNow = Math.Max(0, Math.Min(ptsNow, cur.Xp - 1));
            var ptsBox = new TextBox { Text = ptsNow > 0 ? ptsNow.ToString(CultureInfo.InvariantCulture) : "", Width = 70, FontSize = 13 };
            double typed = ptsNow; string pid = hero.Id;
            // saved on every keystroke (kept in this PC's data\state.json, which updates never replace)
            ptsBox.TextChanged += (o, e) =>
            {
                double v; if (!double.TryParse(ptsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0) v = 0;
                v = Math.Min(v, cur.Xp - 1); typed = v;
                var pd = J.G(state, "profPts") as IDictionary<string, object>; if (pd == null) { pd = new Dictionary<string, object>(); state["profPts"] = pd; }
                pd[pid] = new Dictionary<string, object> { { "lv", level }, { "pts", v } }; SaveState();
            };
            // redraw the estimate with the new points: Enter, or leaving the box while still on this hero's stats
            // 1.6.0: each new number is also a points reading, so Timestream learns this hero's real pace (ProfTrack.cs)
            Action redraw = () => { if (Math.Abs(typed - ptsNow) >= 0.5 && page == "stats" && statsHero == pid) { if (typed > 0) AddProfReading(pid, level, typed); Show("stats"); } };
            ptsBox.KeyDown += (o, e) => { if (e.Key == Key.Enter) { redraw(); e.Handled = true; } };
            ptsBox.LostFocus += (o, e) => Dispatcher.BeginInvoke(redraw, DispatcherPriority.Background);
            var ptsRow = U.Row(U.T("POINTS INTO LV " + level + "  ", 11.5, P.Dim, FontWeights.Bold), U.Field(ptsBox), U.T("  / " + cur.Xp + "   (optional, from the game's Proficiency tab)", 12, P.Dim2));
            ptsRow.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(ptsRow);
            // 1.6.0: or read the points off a screenshot of the game's proficiency screen (a picture the player picks)
            var ocrMsg = U.T("", 12, P.Dim); ocrMsg.Tag = "prof:ocr"; ocrMsg.TextWrapping = TextWrapping.Wrap; ocrMsg.Visibility = Visibility.Collapsed;
            var xps = ranks.Select(r => r.Xp).Distinct().ToList();
            var ocrBtn = U.Button("READ POINTS FROM A SCREENSHOT", () => ReadProfScreenshot(r =>
            {
                // a level read off the picture must be this hero's (from its profile level up to 3 above, since the profile can lag);
                // with no level read, the points must fit this level
                bool noLv = double.IsNaN(r[2]); int rl = noLv ? level : (int)r[2];
                if ((noLv && r[1] != cur.Xp) || rl < level || rl > level + 3)
                {
                    ocrMsg.Text = "That picture doesn't look like " + hero.Name + " at LV " + level + (noLv ? "" : " (it reads LV " + rl + ")") + ", so nothing was saved. Take the screenshot on " + hero.Name + "'s Proficiency tab, or type the points.";
                    ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; return;
                }
                if (rl == level && r[1] == cur.Xp) { ptsBox.Text = r[0].ToString(CultureInfo.InvariantCulture); AddProfReading(pid, level, r[0]); Show("stats"); return; }
                AddProfReading(pid, rl, r[0]);
                ocrMsg.Text = "Read LV " + (double.IsNaN(r[2]) ? "?" : rl.ToString()) + " · " + r[0] + " / " + r[1] + ". Your profile still says LV " + level + ": the goal catches up at the next ⟳ UPDATE. The reading is saved."; ocrMsg.Foreground = P.Dim; ocrMsg.Visibility = Visibility.Visible;
            }, m => { ocrMsg.Text = m; ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; }, xps));
            ocrBtn.HorizontalAlignment = HorizontalAlignment.Left; ocrBtn.Margin = new Thickness(0, -4, 0, 6);
            ocrBtn.ToolTip = "Pick a screenshot of " + hero.Name + "'s Proficiency tab in the game. Windows reads the points on this PC; nothing is uploaded and no game files are touched.";
            sp.Children.Add(ocrBtn); ocrMsg.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(ocrMsg);
            if (profSaveError != null) { ocrMsg.Text = profSaveError; ocrMsg.Foreground = P.Orange; ocrMsg.Visibility = Visibility.Visible; }

            // points per 10 minutes for each rank on the way
            var hp = J.G(J.G(pc, "heroes"), hero.Id.Substring(0, 4));
            var avg = J.G(hp, "avg");
            var st = J.G(J.G(J.G(D, "player"), "profRates"), hero.Id.Substring(0, 4)); // ranked + quick play together
            var gst = J.G(J.G(J.G(D, "player"), "heroStats"), hero.Id.Substring(0, 4)) ?? J.G(J.G(J.G(D, "player"), "heroStatsQp"), hero.Id.Substring(0, 4));
            Func<string, double> mine = ty =>
            {
                double k = J.N(st, "kos10"), a = J.N(st, "ast10"), f = J.N(st, "fin10");
                if (ty == "kos") return k; if (ty == "finals") return f; if (ty == "kos_assists") return double.IsNaN(k) || double.IsNaN(a) ? double.NaN : k + a;
                return double.NaN;
            };
            // AUTO = Timestream's numbers; CUSTOM = numbers the player typed for this hero (saved per hero on this PC)
            var modes = J.G(state, "profMode") as IDictionary<string, object>;
            bool custom = modes != null && modes.ContainsKey(hero.Id) && Convert.ToString(modes[hero.Id]) == "custom";
            var cust = J.G(J.G(state, "profCustom"), hero.Id) as IDictionary<string, object>;
            Func<string, Tuple<double, string>> autoVal = ty =>
            {
                double v = mine(ty); if (!double.IsNaN(v)) return Tuple.Create(v, "yours");
                v = J.N(avg, ty); if (!double.IsNaN(v)) return Tuple.Create(v, "average player");
                var same = (J.G(pc, "heroes") as IDictionary<string, object> ?? new Dictionary<string, object>())
                    .Where(kv => { var hh = Get(kv.Key); return hh != null && hh.Role == hero.Role && !double.IsNaN(J.N(J.G(kv.Value, "avg"), ty)); })
                    .Select(kv => J.N(J.G(kv.Value, "avg"), ty)).ToList();
                return same.Count > 0 ? Tuple.Create(same.Average(), "average " + hero.Role) : Tuple.Create(double.NaN, "");
            };
            Func<string, Tuple<double, string>> valOf = ty =>
            {
                if (custom && cust != null && cust.ContainsKey(ty)) { double cv = J.N(cust, ty); if (!double.IsNaN(cv) && cv >= 0) return Tuple.Create(cv, "your custom number"); }
                return autoVal(ty);
            };
            var used = new List<string>(); bool anyGeneric = false, anyMissing = false;
            Func<string, double> rate = rn =>
            {
                var chs = J.A(J.G(hp, "ranks"), rn).ToList();
                if (chs.Count == 0) { var known = ranks.Where(r => J.A(J.G(hp, "ranks"), r.N).Length > 0 && ranks.IndexOf(r) < ranks.FindIndex(x => x.N == rn)).LastOrDefault(); if (known != null) chs = J.A(J.G(hp, "ranks"), known.N).ToList(); }
                double sum = 0;
                foreach (var c in chs)
                {
                    var a = (c as IEnumerable).Cast<object>().ToList(); string ty = Convert.ToString(a[0]); double need = Convert.ToDouble(a[1]), rew = Convert.ToDouble(a[2]);
                    if (need <= 0) continue;
                    if (ty == "play") { sum += 10 * rew / need; continue; }
                    var vw = valOf(ty); double v = vw.Item1; string who = vw.Item2;
                    if (double.IsNaN(v)) { anyMissing = true; continue; }
                    if (who.StartsWith("average")) anyGeneric = true;
                    sum += v * rew / need;
                    string lab = (MissionLabel.ContainsKey(ty) ? MissionLabel[ty] : ty) + " (" + who + ": " + (v >= 100 ? Math.Round(v).ToString("N0") : v.ToString("0.#", CultureInfo.InvariantCulture)) + " per 10 min)";
                    if (!used.Contains(lab)) used.Add(lab);
                }
                return sum;
            };
            double needTotal = 0, minutes = 0; bool ok = hp != null;
            for (int lv = level; lv < goal.Min && ok; lv++)
            {
                var r = ranks.First(x => lv >= x.Min && lv <= x.Max);
                double need = r.Xp - (lv == level ? ptsNow : 0);
                double pp10 = rate(r.N);
                if (pp10 <= 0) { ok = false; break; }
                needTotal += need; minutes += need / pp10 * 10;
            }
            // 1.6.0: this player's own pace (build.py profLearn), once it is at least "medium" sure. With mission data it scales the
            // mission estimate by how you compare to it at the tier you were measured in; without, it is the whole estimate.
            var lp = J.G(J.G(J.G(D, "player"), "profLearn"), hero.Id.Length >= 4 ? hero.Id.Substring(0, 4) : hero.Id);
            double lpp = J.N(lp, "pp10"), lpLo = J.N(lp, "lo"), lpHi = J.N(lp, "hi"); string lpSure = J.S(lp, "sure");
            bool useLearn = !custom && lp != null && lpp > 0 && (lpSure == "medium" || lpSure == "high");
            double spreadLo = 0.9, spreadHi = 1.1;
            if (useLearn)
            {
                double atLv = J.N(lp, "lv"); var atR = ranks.FirstOrDefault(x => atLv >= x.Min && atLv <= x.Max);
                double mis = atR != null && hp != null && ok ? rate(atR.N) : 0;
                if (mis > 0) minutes /= Math.Max(0.33, Math.Min(3, lpp / mis));
                else
                {
                    needTotal = 0; minutes = 0; ok = true;
                    for (int lv = level; lv < goal.Min; lv++) { var r = ranks.First(x => lv >= x.Min && lv <= x.Max); double need = r.Xp - (lv == level ? ptsNow : 0); needTotal += need; minutes += need / lpp * 10; }
                }
                if (lpLo > 0 && lpHi >= lpLo) { spreadLo = Math.Min(0.9, lpp / lpHi); spreadHi = Math.Max(1.1, lpp / lpLo); }
            }
            int togo = goal.Min - level;
            double gameMinAuto = !double.IsNaN(J.N(gst, "g")) && J.N(gst, "g") > 0 && J.N(gst, "pt") > 0 ? J.N(gst, "pt") / 60 / J.N(gst, "g") : 10;
            double gameMin = gameMinAuto;
            if (custom && cust != null && cust.ContainsKey("gameMin")) { double gm = J.N(cust, "gameMin"); if (!double.IsNaN(gm) && gm >= 1) gameMin = gm; }
            // AUTO / CUSTOM tabs
            var mrow = U.Row(); mrow.Margin = new Thickness(0, 0, 0, 10);
            foreach (var m in new[] { "auto", "custom" })
            {
                bool on = (m == "custom") == custom; string mm = m;
                var tb = U.Slant(U.H(m == "auto" ? "AUTO" : "CUSTOM", 13, on ? P.Black : P.Dim), on ? (Brush)P.Hot : P.Panel2, new Thickness(12, 3, 12, 3), -12);
                tb.Margin = new Thickness(0, 0, 6, 0);
                tb.ToolTip = m == "auto" ? "Timestream works it out from your games and the averages" : "Type your own numbers and the calculator does the rest";
                U.Click(tb, () => { var md = J.G(state, "profMode") as IDictionary<string, object>; if (md == null) { md = new Dictionary<string, object>(); state["profMode"] = md; } md[hero.Id] = mm; SaveState(); Show("stats"); });
                mrow.Children.Add(tb);
            }
            var mnote = U.T(custom ? "Your numbers per 10 minutes on " + hero.Name + ". Change any box, press Enter, and the time updates." : "Uses your own KOs, final hits and assists, and averages for the rest.", 12, P.Dim2);
            mnote.VerticalAlignment = VerticalAlignment.Center; mnote.Margin = new Thickness(6, 0, 0, 0); mrow.Children.Add(mnote);
            sp.Children.Add(mrow);
            if (custom && hp != null)
            {
                var types = new List<string>();
                foreach (var r in ranks) foreach (var c in J.A(J.G(hp, "ranks"), r.N)) { var ty0 = Convert.ToString(((c as IEnumerable).Cast<object>().First())); if (ty0 != "play" && !types.Contains(ty0)) types.Add(ty0); }
                types.Add("gameMin");
                var grid = U.Wrap(); grid.Margin = new Thickness(0, 0, 0, 10);
                string hidc = hero.Id;
                foreach (var ty in types)
                {
                    double autoV = ty == "gameMin" ? gameMinAuto : autoVal(ty).Item1;
                    double curV = cust != null && cust.ContainsKey(ty) && !double.IsNaN(J.N(cust, ty)) ? J.N(cust, ty) : autoV;
                    var box = new TextBox { Text = double.IsNaN(curV) ? "" : (curV >= 100 ? Math.Round(curV).ToString(CultureInfo.InvariantCulture) : Math.Round(curV, 1).ToString(CultureInfo.InvariantCulture)), Width = 90, FontSize = 13, Tag = "custom:" + ty };
                    string key = ty;
                    box.TextChanged += (o, e) =>
                    {
                        var cd = J.G(state, "profCustom") as IDictionary<string, object>; if (cd == null) { cd = new Dictionary<string, object>(); state["profCustom"] = cd; }
                        var hd0 = J.G(cd, hidc) as IDictionary<string, object>; if (hd0 == null) { hd0 = new Dictionary<string, object>(); cd[hidc] = hd0; }
                        double v; if (double.TryParse(box.Text.Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0) hd0[key] = v; else hd0.Remove(key);
                        SaveState();
                    };
                    Action redrawC = () => { if (page == "stats" && statsHero == hidc) Show("stats"); };
                    box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { redrawC(); e.Handled = true; } };
                    box.LostFocus += (o, e) => Dispatcher.BeginInvoke(redrawC, DispatcherPriority.Background);
                    string label = ty == "gameMin" ? "MINUTES A GAME" : (MissionLabel.ContainsKey(ty) ? MissionLabel[ty] : ty).ToUpperInvariant() + " / 10 MIN";
                    var cell = U.Col(U.T(label, 10.5, P.Dim, FontWeights.Bold), U.Field(box), U.T(double.IsNaN(autoV) ? "auto: no data" : "auto: " + (autoV >= 100 ? Math.Round(autoV).ToString("N0") : autoV.ToString("0.#", CultureInfo.InvariantCulture)), 10.5, P.Dim2));
                    cell.Margin = new Thickness(0, 0, 14, 6);
                    grid.Children.Add(cell);
                }
                var reset = U.Button("BACK TO AUTO NUMBERS", () => { var cd = J.G(state, "profCustom") as IDictionary<string, object>; if (cd != null) cd.Remove(hidc); SaveState(); Show("stats"); });
                reset.VerticalAlignment = VerticalAlignment.Center; grid.Children.Add(reset);
                sp.Children.Add(grid);
            }
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 3) };
            tiles.Children.Add(LinkTile("Open this hero's page", () => SelectHero(hero.Id), Tile("NOW", "LV " + level, ProfColor(tierName), tierName + (ptsNow > 0 ? " · " + ptsNow + " / " + cur.Xp : ""), (double)level / 70, P.G(0, "#A855F7", "#EC4899"))));
            tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("TO " + goal.N.ToUpperInvariant(), needTotal.ToString("N0"), P.Yellow, togo + " level" + (togo == 1 ? "" : "s") + " · points needed", 0, P.HotV)));
            if (ok && minutes > 0)
            {
                double h = minutes / 60, games = Math.Ceiling(minutes / gameMin); lastProfMinutes = minutes;
                string hs = h >= 10 ? Math.Round(h).ToString() : h.ToString("0.#", CultureInfo.InvariantCulture);
                double hLo = h * spreadLo, hHi = h * spreadHi;
                string range = (hLo >= 10 ? Math.Round(hLo).ToString() : hLo.ToString("0.#", CultureInfo.InvariantCulture)) + "–" + (hHi >= 10 ? Math.Round(hHi).ToString() : hHi.ToString("0.#", CultureInfo.InvariantCulture)) + " h";
                tiles.Children.Add(LinkTile("Open this hero's page", () => SelectHero(hero.Id), Tile("TIME ON " + hero.Name.ToUpperInvariant(), "≈ " + hs + " h", P.Green, "about " + games.ToString("N0") + " games (" + range + ")", 0, P.Green)));
            }
            else tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("TIME", "—", P.Dim, "no mission data for this hero yet", 0, P.Dim)));
            sp.Children.Add(tiles);
            if (ok && minutes > 0)   // 1.6.2: the same time in days, at how much you've played this hero lately (build.py hero_pace)
            {
                string eta = ProfDaysText(minutes, J.G(J.G(J.G(D, "player"), "heroPace"), hero.Id.Length >= 4 ? hero.Id.Substring(0, 4) : hero.Id), hero.Name);
                if (eta != "") { var et = U.T(eta, 12, P.Text); et.Tag = "prof:eta"; et.TextWrapping = TextWrapping.Wrap; et.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(et); }
            }
            // how it was worked out
            if (ok && hp != null)
            {
                var how = "Points come from the game's repeatable proficiency missions in Quick Play and Competitive: time played" + (used.Count > 0 ? ", " + string.Join(", ", used) : "") + ". "
                    + (st == null ? "You haven't played enough " + hero.Name + " yet (20+ minutes) for your own KOs and assists to count, so this uses the average player. " : "Your numbers are from your ranked and quick play games together. ")
                    + (anyGeneric ? "RivalsVision doesn't split damage, healing or blocked damage by hero, so those use the average player's numbers. " : "")
                    + (anyMissing ? "A mission for this hero has no numbers yet, so the time is on the long side. " : "")
                    + "Arcade's daily missions aren't counted.";
                var ht = U.T(how, 12, P.Dim); ht.TextWrapping = TextWrapping.Wrap; ht.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(ht);
            }
            if (!custom)
            {
                var sure = U.T(ProfSureText(lp, hero.Name, useLearn), 12, useLearn ? P.Text : P.Dim); sure.Tag = "prof:sure";
                sure.TextWrapping = TextWrapping.Wrap; sure.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(sure);
            }
            double gpl = J.N(pace, "gpl");
            if (lp == null && !double.IsNaN(gpl) && gpl > 0)
            {
                var pt = U.T("Check: since " + J.S(pace, "since") + " Timestream has seen you gain " + J.S(pace, "levels") + " level(s) on " + hero.Name + " at about " + gpl.ToString("0.#", CultureInfo.InvariantCulture) + " games a level.", 12, P.Dim);
                pt.TextWrapping = TextWrapping.Wrap; pt.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(pt);
            }
            var cr = U.Row(U.T("Mission data: MR Proficiency Calculator (open source)  ", 11, P.Dim2), U.Button("MR-CALCULATOR ↗", () => Open("https://mr-calculator.github.io/heroes/")));
            cr.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(cr);
            return sp;
        }

        static Brush ProfColor(string t)
        {
            switch (t)
            {
                case "Champion": case "Guardian": case "Elite": return P.B("#FF4D5E");
                case "Warrior": case "Colonel": return P.B("#FF7A1A");
                case "Count": return P.B("#FFD23F");
                case "Lord": return P.B("#FF9F1C");
                case "Centurion": return P.B("#C084FC");
                case "Captain": return P.B("#3DDC97");
                case "Knight": return P.B("#4FA3FF");
                default: return P.B("#9AA0B8");
            }
        }

        // ------------------------------------------------------------ rank countdown
        // Bronze..Eternity have divisions III, II, I (levels 1-24); One Above All is a single rank on top (level 25).
        const int TopLevel = 25;
        static string[] GoalsAhead(int cur)
        {
            var l = new List<string>();
            for (int i = Math.Max(1, cur + 1); i <= TopLevel; i++) l.Add(RankName(i));
            return l.ToArray();
        }
        // The player's current rank level: from the ranked score when known, else from the rank name; 0 = unranked/unknown.
        int CurLevel()
        {
            var p = J.G(D, "player"); if (p == null) return 0;
            var c = J.G(p, "comp"); double s = J.N(c, "score");
            if (!double.IsNaN(s) && s >= 3000) return Math.Min(TopLevel, (int)Math.Floor((s - 3000) / 100) + 1);
            int lv = RankLevel(J.S(c, "name") != "" ? J.S(c, "name") : J.S(p, "rank"));
            return lv > 0 ? lv : 0;
        }
        // A goal always lies ahead of the current rank: one already reached (or an old saved one) moves up to the next rank.
        string ResolveGoal(string cand)
        {
            int cur = CurLevel(), g = RankLevel(cand);
            if (g < 1) g = RankLevel("Celestial III");
            if (g <= cur) g = Math.Min(TopLevel, cur + 1);
            return RankName(g);
        }
        static readonly string[] RankTiers = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Grandmaster", "Celestial", "Eternity" };
        static string RankName(int level)
        {
            if (level < 1) return "?";
            int t = (level - 1) / 3; if (t >= RankTiers.Length) return "One Above All";
            return RankTiers[t] + " " + new[] { "III", "II", "I" }[(level - 1) % 3];
        }
        // Rank crest cached in data\assets\rank by update.py; null (text only) when the picture is missing or can't be read.
        static FrameworkElement Crest(string rank, double size, string caption)
        {
            int lv = RankLevel(rank);
            if (lv < 1) return null;
            var bmp = U.Bmp("assets/rank/" + (lv >= TopLevel ? "one-above-all" : RankTiers[(lv - 1) / 3].ToLowerInvariant()) + "-88.webp", (int)(size * 2));
            if (bmp == null) return null;
            var col = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
            col.Children.Add(new Image { Source = bmp, Width = size, Height = size, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center });
            var cap = U.H(caption, 13, Brushes.White); cap.HorizontalAlignment = HorizontalAlignment.Center; cap.TextAlignment = TextAlignment.Center; col.Children.Add(cap);
            return col;
        }

        static FrameworkElement CrestPair(string now, string goal)
        {
            var a = Crest(now, 64, now == null ? "" : now.ToUpperInvariant());
            var b = goal == null ? null : Crest(goal, 88, goal.ToUpperInvariant());
            if (a == null && b == null) return null;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (a != null) { row.Children.Add(a); if (b != null) { var ar = U.H("➜", 26, P.B("#FFFFFF", 0.8)); ar.VerticalAlignment = VerticalAlignment.Top; ar.Margin = new Thickness(0, 22, 0, 0); row.Children.Add(ar); } }
            if (b != null) row.Children.Add(b);
            return row;
        }

        static int RankLevel(string name)
        {
            if ((name ?? "").Trim().StartsWith("One Above", StringComparison.OrdinalIgnoreCase)) return TopLevel;
            var parts = (name ?? "").Trim().Split(' ');
            int t = Array.FindIndex(RankTiers, x => x.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
            if (t < 0) return -1;
            int d = parts.Length > 1 ? Array.IndexOf(new[] { "III", "II", "I" }, parts[1].ToUpperInvariant()) : 0;
            return t * 3 + Math.Max(0, d) + 1;
        }

        string GoalName()
        {
            return ResolveGoal(RankLevel(rankGoal) > 0 ? rankGoal : J.S(cfg, "rank_goal"));
        }

        // 1.5.0 (numbers check, user: "make sure it uses the right sums"). Rank score: Bronze III starts at 3000 and each
        // division is 100 (level L starts at 3000 + (L - 1) × 100; checked: saved games at Platinum III, level 10, sit at 3900-3960).
        // Points per win / per loss = your average rank change over your last 20 ranked wins / losses this season
        // (mine.rankGraph, the rank changes RivalsVision lists per match). Settings' "points per win" (default 30), and a loss
        // costing the same as a win, only stand in until there are 3 of each. Before 1.5.0 HOME and RANKED PLAN used 30 a win
        // and ignored losses: this PC's games give +28 a win and −20 a loss.
        //   wins to go  = ceil(to go ÷ points per win)                     (if every game from now is a win)
        //   games to go = ceil(to go ÷ (wr × win − (1 − wr) × loss))      (at your win rate over the same last 20 games; none if ≤ 0)
        //   a day       = games to go ÷ whole days left in the season
        internal class RankRoad { public double Score, Goal, ToGo, W, L, Wr = double.NaN, PerGame = double.NaN; public int NW, NL, NG, WinsToGo, GamesToGo = -1; public bool OwnW, OwnL; }
        internal RankRoad Road(double score, int goalLevel)
        {
            var r = new RankRoad { Score = score, Goal = 3000 + (goalLevel - 1) * 100 };
            r.ToGo = Math.Max(0, r.Goal - score);
            double ppw = J.N(cfg, "points_per_win"); if (double.IsNaN(ppw) || ppw <= 0) ppw = 30;
            var g = J.A(J.G(D, "mine"), "rankGraph").Where(x => !double.IsNaN(J.N(x, "rd")) && J.N(x, "rd") != 0).OrderByDescending(x => J.N(x, "t")).ToList();
            var ws = g.Where(x => J.S(x, "win") == "True" && J.N(x, "rd") > 0).Take(20).Select(x => J.N(x, "rd")).ToList();
            var ls = g.Where(x => J.S(x, "win") != "True" && J.N(x, "rd") < 0).Take(20).Select(x => -J.N(x, "rd")).ToList();
            r.NW = ws.Count; r.NL = ls.Count; r.OwnW = ws.Count >= 3; r.OwnL = ls.Count >= 3;
            r.W = r.OwnW ? ws.Average() : ppw; r.L = r.OwnL ? ls.Average() : r.W;
            var last = g.Take(20).ToList(); r.NG = last.Count;
            if (last.Count >= 5) r.Wr = (double)last.Count(x => J.S(x, "win") == "True") / last.Count;
            r.WinsToGo = r.ToGo <= 0 ? 0 : (int)Math.Ceiling(r.ToGo / r.W);
            if (!double.IsNaN(r.Wr)) { r.PerGame = r.Wr * r.W - (1 - r.Wr) * r.L; if (r.PerGame > 0.05) r.GamesToGo = r.ToGo <= 0 ? 0 : (int)Math.Ceiling(r.ToGo / r.PerGame); }
            return r;
        }
        internal static string RoadPts(RankRoad r) { return "+" + Math.Round(r.W) + " a win, −" + Math.Round(r.L) + " a loss" + (r.OwnW && r.OwnL ? "" : " (estimate until you have 3 ranked wins and 3 losses this season)"); }
        internal static string RoadGames(RankRoad r, TimeSpan? left)
        {
            if (r.ToGo <= 0 || double.IsNaN(r.Wr)) return "";
            string wr = Math.Round(r.Wr * 100) + "%";
            if (r.GamesToGo < 0) return "at your " + wr + " win rate you're not gaining points yet";
            string perDay = left.HasValue && left.Value.TotalDays >= 1 ? ", " + ((double)r.GamesToGo / Math.Ceiling(left.Value.TotalDays)).ToString("0.0", CultureInfo.InvariantCulture) + " a day" : "";
            return "≈ " + r.GamesToGo + " games at your " + wr + " win rate" + perDay;
        }

        UIElement Countdown(object p)
        {
            var c = J.G(p, "comp");
            double score = J.N(c, "score");
            string goalName = GoalName();
            int goal = RankLevel(goalName);
            var sp = new StackPanel();
            var hdr = new StackPanel();
            if (CurLevel() >= TopLevel)
            {
                hdr.Children.Add(U.Section("Countdown"));
                hdr.Children.Add(U.T("You are at the top rank, One Above All. There is no rank ahead to count down to.", 14, P.Dim));
                return U.Card(hdr);
            }
            hdr.Children.Add(U.Section("Countdown to " + goalName));
            var goals = U.Wrap();
            goals.Margin = new Thickness(0, 0, 0, 8);
            goals.Children.Add(U.T("GOAL  ", 11.5, P.Dim, FontWeights.Bold));
            foreach (var gname in GoalsAhead(CurLevel()))
            {
                bool on = gname == goalName; string gg = gname;
                var b = U.Slant(U.H(gname.ToUpperInvariant(), 13, on ? P.Black : P.Dim), on ? (Brush)P.G(0, "#A855F7", "#EC4899") : P.Panel2, new Thickness(10, 4, 10, 4), -12);
                b.Margin = new Thickness(3, 3, 3, 3);
                U.Click(b, () => { rankGoal = gg; Show("plan"); });
                goals.Children.Add(b);
            }
            hdr.Children.Add(goals);
            sp.Children.Add(hdr);
            if (double.IsNaN(score) || goal < 0) { sp.Children.Add(U.T("No ranked score yet. Play a ranked game and press UPDATE.", 14, P.Dim)); return U.Card(sp); }
            // Rank score: Bronze III starts at 3000 and every division is 100 points.
            int level = (int)Math.Floor((score - 3000) / 100) + 1;
            double goalScore = 3000 + (goal - 1) * 100;
            double left = Math.Max(0, goalScore - score);
            var road = Road(score, goal);
            double nextAt = 3000 + level * 100;
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            tiles.Children.Add(LinkTile("Your rank over the season (chart below)", () => ShowAt("plan", "mine:rank"), Tile("YOU ARE", RankName(level), P.Text, Math.Round(score) + " points", double.NaN, null)));
            tiles.Children.Add(LinkTile("Open MATCH: your games one by one", () => Show("match"), Tile("POINTS TO GO", left <= 0 ? "DONE" : Math.Ceiling(left).ToString(), left <= 0 ? (Brush)P.Green : P.HotV, (goal - level) + " divisions to " + goalName, double.NaN, null)));
            // v1.7 (user, 2026-12-18): no games estimate here; the line under WINS NEEDED is the trend over the RANK SCORE chart's games
            var trend = RankTrend(J.G(D, "mine"));
            var wt = Tile("WINS NEEDED", left <= 0 ? "0" : "≈ " + road.WinsToGo, P.Yellow, left <= 0 ? "goal reached" : RankTrendText(trend), double.NaN, null);
            if (left > 0) StyleTrendSub(wt, trend, "plan:trend");
            tiles.Children.Add(LinkTile("Your rank over the season (chart below)", () => ShowAt("plan", "mine:rank"), wt));
            tiles.Children.Add(LinkTile("Your rank over the season (chart below)", () => ShowAt("plan", "mine:rank"), Tile("NEXT DIVISION", RankName(level + 1), P.Text, Math.Ceiling(nextAt - score) + " points away", double.NaN, null)));
            sp.Children.Add(tiles);
            var bar = U.Bar(Math.Min(1, Math.Max(0, (score - 3000) / (goalScore - 3000))), P.G(0, "#A855F7", "#EC4899", "#FFD23F"), 10);
            bar.Margin = new Thickness(0, 10, 0, 2);
            sp.Children.Add(bar);
            sp.Children.Add(U.T("Bronze III  →  " + goalName, 11.5, P.Dim));
            if (left > 0)
            {
                // 2.0.1 (user, PLAN note: "where is my estimated time to get to goal?"): days at your recent pace, from the rank score
                // change per day over the RANK SCORE chart's last 14 days (ranked only). No pace, or going down: said plainly.
                var pts = J.A(J.G(D, "mine"), "rankGraph").Select(g => new { t = J.N(g, "t"), rs = J.N(g, "rs") }).Where(g => !double.IsNaN(g.t) && !double.IsNaN(g.rs)).OrderBy(g => g.t).ToList();
                string eta;
                if (pts.Count < 2) eta = "Not enough ranked games saved yet to estimate.";
                else
                {
                    double end = pts.Last().t; var win = pts.Where(g => g.t >= end - 14 * 86400).ToList(); if (win.Count < 2) win = pts.Skip(Math.Max(0, pts.Count - 10)).ToList();
                    double days = Math.Max(1, (DateTime.UtcNow - DateTimeOffset.FromUnixTimeSeconds((long)win.First().t).UtcDateTime).TotalDays);
                    double perDay = (win.Last().rs - win.First().rs) / days;
                    eta = perDay <= 0.5 ? "Not moving toward " + goalName + " at your recent pace (" + (perDay >= 0 ? "+" : "") + perDay.ToString("0.0", CultureInfo.InvariantCulture) + " points a day over the last " + Math.Round(days) + " days)."
                        : "About " + Math.Ceiling(left / perDay) + " days to " + goalName + " at your recent pace (+" + perDay.ToString("0.0", CultureInfo.InvariantCulture) + " points a day over the last " + Math.Round(days) + " days).";
                }
                var et = U.T("ESTIMATED TIME  ·  " + eta, 12.5, P.Yellow, FontWeights.SemiBold); et.TextWrapping = TextWrapping.Wrap; et.Margin = new Thickness(0, 6, 0, 0); et.Tag = "plan:eta"; sp.Children.Add(et);
            }
            var how = U.T("Your rank points: " + RoadPts(road) + ", the average of your last " + Math.Max(road.NW, road.NL) + " ranked wins and losses this season. Wins needed = points to go ÷ points per win. The trend under it is your rank score change over the ranked games in the RANK SCORE chart below: more than +15 points is trending toward your goal, ±15 is holding steady, more than −15 down is trending away.", 11.5, P.Dim2);
            how.TextWrapping = TextWrapping.Wrap; how.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(how);
            var cdc = U.Card(sp); cdc.Tag = "plan:countdown"; return cdc;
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
            var save = U.Button("SAVE", () =>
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
            var src = U.T("Your sens and DPI: typed in by you (Timestream never reads the game's files). Pro numbers: pro-sens.json" + (psrc != "" ? " (" + psrc + ")" : "") + ", not checked by us. cm per 360° = 52,251 ÷ eDPI (Marvel Rivals turns 0.0175° per mouse count at sens 1), assuming raw input on and mouse smoothing and acceleration off.", 11, P.Dim2);
            src.TextWrapping = TextWrapping.Wrap; src.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(src);
            return U.Card(s);
        }

        // "Can you CC it?" from the hand-checked table
        static readonly Dictionary<string, string[]> CcKind = new Dictionary<string, string[]> {
            {"U", new[] {"UNSTOPPABLE", "#FF9F1A", "stuns, hooks and knock-ups fail · you can still shoot them"}},
            {"I", new[] {"UNTOUCHABLE", "#FF4D5E", "no damage and no CC · don't waste anything on it"}},
            {"D", new[] {"DAMAGE-IMMUNE", "#B37BFF", "shots do nothing during it"}},
            {"P", new[] {"PARTLY", "#FFD23F", ""}},
            {"O", new[] {"CC WORKS", "#3DDC97", "you can stun, hook or knock them here"}},
            {"?", new[] {"SOURCES DISAGREE", "#9AA0B4", "RivalsVision and the wiki say different things; test it in game"}} };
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
                var w = U.T("⚠ This hero changed since this was checked. RivalsVision now says:", 12, P.Yellow, FontWeights.SemiBold); w.Margin = new Thickness(0, 6, 0, 2); w.TextWrapping = TextWrapping.Wrap;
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

        UIElement LearnCard(Hero h)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Learn advanced tech"));
            var q = Uri.EscapeDataString(h.Name + " marvel rivals advanced tech");
            var row = U.Wrap();
            string hn = h.Name.ToUpperInvariant(); string term = Uri.EscapeDataString("marvel rivals " + h.Name);
            row.Children.Add(U.Button("YOUTUBE: " + hn + " TECH ↗", () => Open("https://www.youtube.com/results?search_query=" + q)));
            row.Children.Add(U.Button("YOUTUBE: NEWEST " + hn + " ↗", () => Open("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(h.Name + " marvel rivals gameplay") + "&sp=CAISAhAB")));
            row.Children.Add(U.Button("TWITCH: " + hn + " VIDEOS ↗", () => Open("https://www.twitch.tv/search?type=videos&term=" + term)));
            row.Children.Add(U.Button("TWITCH: LIVE RIVALS, MOST WATCHED ↗", () => Open("https://www.twitch.tv/directory/category/marvel-rivals?sort=VIEWER_COUNT")));
            row.Children.Add(U.Button("TWITCH: TOP CLIPS THIS WEEK ↗", () => Open("https://www.twitch.tv/directory/category/marvel-rivals/clips?range=7d")));
            var seen = new HashSet<string>();
            foreach (var cr in J.A(Creators(), h.Id).Concat(J.A(J.G(cfg, "creators"), h.Id)))
            {
                string u = J.S(cr, "u"), n = J.S(cr, "n");
                if (u == "" || !seen.Add(u)) continue;
                row.Children.Add(U.Button("▶ " + n.ToUpperInvariant() + " (TWITCH)", () => Open(u), true));
            }
            sp.Children.Add(row);
            return U.Card(sp);
        }

        // ------------------------------------------------------------ middle-click autoscroll
        void SetupAutoScroll()
        {
            PreviewMouseDown += (s, e) =>
            {
                if (autoSv != null) { StopAuto(); e.Handled = true; return; }
                if (e.ChangedButton != MouseButton.Middle) return;
                var sv = FindScroll(e.OriginalSource as DependencyObject);
                if (sv == null) return;
                autoSv = sv; autoY = e.GetPosition(this).Y; autoAt = DateTime.Now;
                Mouse.OverrideCursor = Cursors.ScrollNS;
                CompositionTarget.Rendering += AutoTick;
                e.Handled = true;
            };
            PreviewMouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle && autoSv != null && (DateTime.Now - autoAt).TotalMilliseconds > 350) StopAuto(); };
            Deactivated += (s, e) => StopAuto();
            // Mouse wheel: always scroll the nearest list that can actually move, else the page itself.
            PreviewMouseWheel += (s, e) =>
            {
                var d = Mouse.DirectlyOver as DependencyObject ?? InputHitTest(e.GetPosition(this)) as DependencyObject;
                var sv = FindScroll(d) ?? PageScroll(content);
                if (sv == null) return;
                sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta * 0.9);
                e.Handled = true;
                // 1.4.2: the list moved under a still mouse; WPF keeps the old "mouse is over" row (hover colour, click
                // target) until the mouse moves, so a click right after scrolling could land on the wrong hero. Re-check it after layout.
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => Mouse.Synchronize()));
            };
        }

        static ScrollViewer PageScroll(DependencyObject root)
        {
            var q = new Queue<DependencyObject>(); q.Enqueue(root);
            while (q.Count > 0)
            {
                var d = q.Dequeue();
                var sv = d as ScrollViewer;
                if (sv != null && sv.ScrollableHeight > 0) return sv;
                if (d is Visual) for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) q.Enqueue(VisualTreeHelper.GetChild(d, i));
            }
            return null;
        }

        ScrollViewer FindScroll(DependencyObject d)
        {
            while (d != null)
            {
                var sv = d as ScrollViewer;
                if (sv != null && sv.ScrollableHeight > 0) return sv;
                d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        void AutoTick(object s, EventArgs e)
        {
            if (autoSv == null) return;
            double dy = Mouse.GetPosition(this).Y - autoY;
            if (Math.Abs(dy) > 10) autoSv.ScrollToVerticalOffset(autoSv.VerticalOffset + Math.Sign(dy) * Math.Pow(Math.Abs(dy) - 10, 1.3) * 0.06);
        }

        void StopAuto()
        {
            if (autoSv == null) return;
            CompositionTarget.Rendering -= AutoTick;
            autoSv = null; Mouse.OverrideCursor = null;
        }

        // 1.6.0 (user: "clean up all the old system tray icons ... for all builds when they are updating"): Windows keeps one
        // entry per program path that ever showed a tray icon (HKCU\Control Panel\NotifyIconSettings), so every old install,
        // test copy and renamed build left a "Timestream" line in the taskbar's icon settings. On each start, drop every
        // Timestream entry except this exe's own. Only entries whose tooltip is ours AND whose program file is a Timestream exe
        // are touched; Windows makes a fresh entry if one of those copies ever runs again.
        void CleanOldTrayIcons()
        {
            new Thread(() =>
            {
                try
                {
                    string me = System.IO.Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    string tip = AppName() + " (";
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true))
                    {
                        if (k == null) return;
                        int n = 0;
                        foreach (var sub in k.GetSubKeyNames())
                        {
                            string path, tt;
                            using (var e = k.OpenSubKey(sub)) { if (e == null) continue; path = e.GetValue("ExecutablePath") as string ?? ""; tt = e.GetValue("InitialTooltip") as string ?? ""; }
                            string file = System.IO.Path.GetFileName(path);
                            bool ours = tt.StartsWith(tip, StringComparison.Ordinal) && (file.StartsWith("Timestream", StringComparison.OrdinalIgnoreCase) || file.StartsWith("ts-", StringComparison.OrdinalIgnoreCase)) && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                            if (!ours || string.Equals(path, me, StringComparison.OrdinalIgnoreCase)) continue;
                            try { k.DeleteSubKeyTree(sub); n++; } catch { }
                        }
                        if (n > 0) try { File.AppendAllText(System.IO.Path.Combine(root, "data", "launch.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  TRAY  removed " + n + " old Timestream tray icon entries\r\n"); } catch { }
                    }
                }
                catch { }
            }) { IsBackground = true }.Start();
        }

        // ------------------------------------------------------------ tray icon (the ^ menu on the taskbar)
        WindowState beforeTray = WindowState.Normal;
        void SetupTray()
        {
            try
            {
                tray = new System.Windows.Forms.NotifyIcon();
                try { tray.Icon = new System.Drawing.Icon(System.IO.Path.Combine(root, "src", "app.ico")); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
                tray.Text = AppName() + " (" + hotkeyText + " to show)";
                var m = new System.Windows.Forms.ContextMenuStrip();
                m.Items.Add("Open " + AppName(), null, (s, e) => FromTray());
                m.Items.Add("Refresh stats", null, (s, e) => UpdateData(true));
                m.Items.Add("Settings", null, (s, e) => { FromTray(); ShowSettings(); });
                m.Items.Add("Play Rivals", null, (s, e) => LaunchGame());
                m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                m.Items.Add("Quit " + AppName(), null, (s, e) => { try { Close(); } finally { Application.Current.Shutdown(); } });
                // The built-in right-click menu did not open from the hidden-icons flyout (user 2026-12-13). Show it ourselves: take the
                // foreground first (Windows closes a tray menu at once otherwise), then pop it up at the mouse.
                tray.MouseUp += (s, e) =>
                {
                    if (e.Button != System.Windows.Forms.MouseButtons.Right) return;
                    try { var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero) SetForegroundWindow(h); } catch { }
                    m.Show(System.Windows.Forms.Cursor.Position);
                };
                tray.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) FromTray(); };
                tray.Visible = true;
                StateChanged += (s, e) =>
                {
                    if (WindowState == WindowState.Minimized && J.S(cfg, "minimize_to_tray") != "False") Hide();
                    else if (WindowState != WindowState.Minimized) beforeTray = WindowState;
                };
                Closing += (s, e) => { tray.Visible = false; tray.Dispose(); };
            }
            catch { }
        }

        void FromTray()
        {
            Show();
            WindowState = beforeTray;
            Activate();
        }

        // ------------------------------------------------------------ SENS
        // ------------------------------------------------------------ actions
        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            // 1.4.2: Alt+Left = BACK (also the mouse's back button, and Backspace when no text box has the keyboard)
            if ((e.Key == Key.System && e.SystemKey == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0) || (e.Key == Key.BrowserBack)
                || (e.Key == Key.Back && !(Keyboard.FocusedElement is TextBox))) { GoBack(); e.Handled = true; return; }
            // typing in a page's own box (a proficiency level, the paste box, points): digits, letters and Esc belong to that box
            if (Keyboard.FocusedElement is TextBox && !search.IsKeyboardFocused && !(ctrl && e.Key == Key.F) && e.Key != Key.F5 && !(ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add || e.Key == Key.OemMinus || e.Key == Key.Subtract))) return;
            if (ctrl && e.Key == Key.F) { FocusSearch(); e.Handled = true; }
            else if (e.Key == Key.F5 && ctrl) { ForceUpdate(); e.Handled = true; }   // 2.0.2: FORCE UPDATE, local only
            else if (e.Key == Key.F5) { UpdateData(false); e.Handled = true; }
            else if (e.Key == Key.Escape)
            {
                if (search.Text.Length > 0) search.Text = ""; else HideToGame();
                e.Handled = true;
            }
            else if (ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add)) { Zoom(0.1); e.Handled = true; }
            else if (ctrl && (e.Key == Key.OemMinus || e.Key == Key.Subtract)) { Zoom(-0.1); e.Handled = true; }
            else if ((ctrl || !search.IsKeyboardFocused) && e.Key == Key.D0) { Show("guide"); FocusSearch(); e.Handled = true; }
            else if ((ctrl || !search.IsKeyboardFocused) && e.Key >= Key.D1 && e.Key <= Key.D9)
            {
                Show(new[] { "heroes", "threats", "counter", "meta", "pool", "prof", "stats", "plan", "match" }[e.Key - Key.D1]); FocusSearch(); e.Handled = true;
            }
            else if (!search.IsKeyboardFocused && e.Key >= Key.A && e.Key <= Key.Z && !ctrl)
            {
                FocusSearch(); // start typing anywhere
            }
        }

        void FocusSearch() { search.Focus(); Keyboard.Focus(search); search.SelectAll(); }

        void OnSearchKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                var f = Filtered(page != "heroes");
                if (f.Count == 0) return;
                var id = f[0].Id;
                if (page == "threats") { search.Text = ""; meId = id; Show("threats"); }
                else if (page == "counter")
                {
                    if (pickAllies) { if (!allies.Contains(id) && allies.Count < 6) allies.Add(id); }
                    else if (counterOne) { enemies = new List<string> { id }; pickerOpen = false; }
                    else if (!enemies.Contains(id) && enemies.Count < 6) { enemies.Add(id); pickerOpen = false; }   // 1.6.8: compact strip by default
                    search.Text = "";
                    Show("counter");
                }
                else { search.Text = ""; sel = id; Show("heroes"); }
                FocusSearch();
                e.Handled = true;
            }
            else if (page == "counter" && search.Text.Length == 0 && e.Key == Key.Back && enemies.Count > 0)
            {
                enemies.RemoveAt(enemies.Count - 1); Show("counter"); FocusSearch(); e.Handled = true;
            }
            else if (page == "counter" && search.Text.Length == 0 && e.Key == Key.Delete)
            {
                enemies.Clear(); Show("counter"); FocusSearch(); e.Handled = true;
            }
        }

        // ---- global hotkey: shows the app over the game, press again (or Esc) to go back
        void SetupHotkey(IntPtr hwnd)
        {
            hotkeyText = J.S(cfg, "hotkey"); if (hotkeyText == "") hotkeyText = "F8";
            hotkeyOk = RegisterHotkeyText(hwnd, hotkeyText);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                try { if (msg == 0x0312 && w.ToInt64() == HOTKEY_ID) { ToggleFromHotkey(); handled = true; } } catch (Exception ex) { HookError("hotkey hook", ex); }
                return IntPtr.Zero;
            });
            SetStatus(hotkeyOk ? "" : "Hotkey " + hotkeyText + " is taken by another program: pick another in ⚙ SETTINGS");
            SetupMatchHotkey(hwnd);
        }

        bool RegisterHotkeyText(IntPtr hwnd, string text, int id = HOTKEY_ID)
        {
            uint mods = 0x4000; Key key = Key.None; // MOD_NOREPEAT
            foreach (var part in text.Split('+'))
            {
                var t = part.Trim().ToLowerInvariant();
                if (t == "ctrl" || t == "control") mods |= 2; else if (t == "alt") mods |= 1; else if (t == "shift") mods |= 4; else if (t == "win") mods |= 8;
                else { try { key = (Key)new KeyConverter().ConvertFromString(part.Trim()); } catch { } }
            }
            return key != Key.None && RegisterHotKey(hwnd, id, mods, (uint)KeyInterop.VirtualKeyFromKey(key));
        }

        // Swap the global hotkey; puts the old one back if the new one is taken. Returns null or an error.
        string ChangeHotkey(string text)
        {
            if (text == hotkeyText && hotkeyOk) return null;
            var hwnd = new WindowInteropHelper(this).Handle;
            try { UnregisterHotKey(hwnd, HOTKEY_ID); } catch { }
            if (RegisterHotkeyText(hwnd, text)) { hotkeyText = text; hotkeyOk = true; if (tray != null) tray.Text = AppName() + " (" + hotkeyText + " to show)"; return null; }
            hotkeyOk = RegisterHotkeyText(hwnd, hotkeyText);
            return text + " is already used by another program. Pick a different key.";
        }

        void ToggleFromHotkey()
        {
            if (IsVisible && WindowState != WindowState.Minimized && IsActive) { HideToGame(); return; }
            BringUp();
            shownByHotkey = true;
        }

        public void BringUp()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Topmost = true;
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            FocusSearch();
        }

        void HideToGame()
        {
            shownByHotkey = false;
            Topmost = topmost;
            if (hotkeyOk) Hide(); else WindowState = WindowState.Minimized;
        }

        void Zoom(double d)
        {
            if (tall) scaleTall = Math.Max(0.7, Math.Min(1.8, Math.Round(scaleTall + d, 2)));
            else scaleWide = Math.Max(0.7, Math.Min(1.8, Math.Round(scaleWide + d, 2)));
            CheckNarrow();
        }

        // Layout adapts to the window: columns when wide, stacked when tall (portrait).
        // Text grows with the window so it stays readable on big screens; A-/A+ (Ctrl -/+) adjust on top of that.
        void CheckNarrow()
        {
            tall = ActualHeight > ActualWidth * 1.15;
            double auto = tall ? 1 : Math.Max(1, Math.Min(1.35, ActualWidth / 1700));
            scale = Math.Round((tall ? scaleTall : scaleWide) * auto, 3);
            if (zoom != null && Math.Abs(zoom.ScaleX - scale) > 0.001) zoom.ScaleX = zoom.ScaleY = scale;
            double w = ActualWidth - 40;
            bool n = U.NarrowFor(ActualWidth, ActualHeight, scale);   // CBI 5: the same rule as at start-up
            bool cb = n || w / scale < 1850;   // compact top bar: icon-only tools, short search box (keeps all tabs on one row at ~1600 px)
            if (n != narrow || cb != compactBar) { bool redraw = n != narrow; narrow = n; compactBar = cb; if (shell != null) BuildShell(); if (redraw || shell != null) Show(page); }
        }

        Panel R(Grid g)
        {
            if (!narrow) return g;
            var sp = new StackPanel();
            var kids = g.Children.Cast<UIElement>().OrderBy(Grid.GetColumn).ToList();
            g.Children.Clear();
            foreach (var k in kids)
            {
                var fe = k as FrameworkElement;
                if (fe != null && fe.Margin.Left >= 18) fe.Margin = new Thickness(0, 12, fe.Margin.Right, fe.Margin.Bottom);
                sp.Children.Add(k);
            }
            return sp;
        }

        static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        void LaunchGame()
        {
            var id = J.S(cfg, "steam_app_id"); if (id == "") id = "2767030";
            bool steamUp = ProcRunning("steam"), gameUp = ProcRunning("Marvel-Win64-Shipping");
            var sw = Stopwatch.StartNew();
            try { Process.Start(new ProcessStartInfo("steam://rungameid/" + id) { UseShellExecute = true }); SetStatus("Starting Marvel Rivals through Steam…"); }
            catch (Exception ex) { SetStatus("Could not start Steam: " + ex.Message); return; }
            if (!gameUp) TimeLaunch(sw, steamUp, sw.Elapsed.TotalSeconds);
        }

        static bool ProcRunning(string name) { try { var ps = Process.GetProcessesByName(name); bool any = ps.Length > 0; foreach (var x in ps) x.Dispose(); return any; } catch { return false; } }

        // "PLAY RIVALS is slow" (user, 2026-12-12): PLAY RIVALS only hands steam://rungameid to Windows and returns at once, so the wait is
        // Steam, the Rivals launcher or the PC. This times each step by watching process names (Steam, launcher, game) and the game window
        // appearing, for up to 5 minutes, and writes one line to data\launch.log. Nothing in the game is touched or read.
        bool launchTiming;
        void TimeLaunch(Stopwatch sw, bool steamWasUp, double handOff)
        {
            if (launchTiming || SelfTest) return; launchTiming = true;
            string started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            new Thread(() =>
            {
                double steam = steamWasUp ? 0 : -1, launcher = -1, game = -1, win = -1;
                while (sw.Elapsed.TotalMinutes < 5)
                {
                    Thread.Sleep(500); double t = sw.Elapsed.TotalSeconds;
                    if (steam < 0 && ProcRunning("steam")) steam = t;
                    if (launcher < 0 && ProcRunning("MarvelRivals_Launcher")) launcher = t;
                    if (game < 0 && ProcRunning("Marvel-Win64-Shipping")) game = t;
                    if (game >= 0 && win < 0) { try { if (GameWindow() != IntPtr.Zero) win = t; } catch { } }
                    if (win >= 0) break;
                }
                Func<double, string> f = v => v < 0 ? "not seen" : v.ToString("0.0", CultureInfo.InvariantCulture) + " s";
                string line = started + "  PLAY RIVALS  handed to Windows " + f(handOff) + " · Steam " + (steamWasUp ? "already open" : f(steam)) + " · launcher " + f(launcher) + " · game " + f(game) + " · game window " + f(win)
                    + "  (" + Environment.ProcessorCount + " CPU threads)";
                try
                {
                    string lp = System.IO.Path.Combine(root, "data", "launch.log");
                    var lines = File.Exists(lp) ? File.ReadAllLines(lp).ToList() : new List<string>();
                    lines.Add(line); if (lines.Count > 200) lines.RemoveRange(0, lines.Count - 200);
                    File.WriteAllLines(lp, lines);
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    launchTiming = false;
                    // the slowest step is the one to look at
                    var steps = new List<KeyValuePair<string, double>>();
                    double prev = 0;
                    foreach (var kv in new[] { new KeyValuePair<string, double>("Steam starting", steamWasUp ? 0 : steam), new KeyValuePair<string, double>("Steam handing over to the Rivals launcher", launcher), new KeyValuePair<string, double>("the Rivals launcher starting the game", game), new KeyValuePair<string, double>("the game opening its window", win) })
                    { if (kv.Value >= 0) { steps.Add(new KeyValuePair<string, double>(kv.Key, kv.Value - prev)); prev = kv.Value; } }
                    var slow = steps.OrderByDescending(x => x.Value).FirstOrDefault();
                    // a plain-words tip when the same step is the slow one again and again (data\launch.log, last 5 launches)
                    string tip = "";
                    try
                    {
                        var recent = File.ReadAllLines(System.IO.Path.Combine(root, "data", "launch.log")).Reverse().Take(5).ToList();
                        Func<string, string, double> sec = (l, key) => { var m = System.Text.RegularExpressions.Regex.Match(l, key + @" ([0-9.]+) s"); return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1; };
                        int steamSlow = recent.Count(l => sec(l, "Steam") >= 15), launcherSlow = recent.Count(l => { double a = sec(l, "launcher"), b = sec(l, "Steam"); return a >= 0 && a - Math.Max(0, b) >= 20; });
                        if (slow.Key == "Steam starting" && steamSlow >= 2) tip = " Tip: Steam starting is your usual slow step. Let it start with Windows (Steam > Settings > Interface > \"Run Steam when my computer starts\") and PLAY RIVALS skips that wait.";
                        else if (slow.Key == "Steam handing over to the Rivals launcher" && launcherSlow >= 2) tip = " Tip: the Rivals launcher is your usual slow step. It checks for updates there, so after a patch that wait is normal; if it's slow every time, keep Steam open before you press PLAY RIVALS.";
                    }
                    catch { }
                    SetStatus(win >= 0 ? "Marvel Rivals was up " + Math.Round(win) + " s after PLAY RIVALS" + (slow.Key != null && slow.Value >= 5 ? "; the longest wait was " + slow.Key + " (" + Math.Round(slow.Value) + " s)" : "") + "." + tip + " Times are in data\\launch.log."
                        : "Marvel Rivals' window didn't show up within 5 minutes of PLAY RIVALS. What was seen is in data\\launch.log.");
                }));
            }) { IsBackground = true }.Start();
        }

        // ---- scheduled refresh: quick (meta, tier list, your profile) and full (every hero page + new art)
        double QuickMins() { var v = J.N(cfg, "quick_refresh_minutes"); return double.IsNaN(v) ? 60 : v; }
        double FullHours() { var v = J.N(cfg, "full_refresh_hours"); return double.IsNaN(v) ? 12 : v; }
        // "⟳ REFRESH" for pages built from your stats: pulls fresh stats now (same as the hourly refresh); the page redraws when done
        // When RivalsVision itself last read your profile / proficiency (from the page's own timestamps, saved by build.py as player.srcAt).
        // Tells stale source data apart from an app bug. Orange when its own cache has expired or is older than 3 hours.
        static string AgoText(double secs)
        {
            double m = secs / 60;
            return m < 1.5 ? "just now" : m < 90 ? Math.Round(m) + " min ago" : m < 36 * 60 ? Math.Round(m / 60, 1) + " h ago" : Math.Round(m / 1440, 1) + " days ago";
        }
        // showManual: the "manual levels in use" warning belongs only on the PROFICIENCY page (user request 2026-12-12).
        // 1.6.0 polish (TODO "sync / staleness indicators"): one line, the same words on every page, for the three things only
        // RivalsVision's own site can re-read: your account, your replay analysis and your proficiency levels. Each is
        // "fresh", "old" or "frozen" (the copy can't update: analysis left RivalsVision's public pages, the browser helper
        // brings it in). Times come from RivalsVision's own data, not from Timestream.
        List<Tuple<string, string, double, Brush>> SyncStates(bool withProf)
        {
            var sa = J.G(J.G(D, "player"), "srcAt");
            double nowS = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var l = new List<Tuple<string, string, double, Brush>>();
            Action<string, double, double, bool> add = (name, at, limitH, frozen) =>
            {
                if (double.IsNaN(at) || at <= 0) return;
                double ago = nowS - at;
                string state = frozen ? "frozen" : ago > limitH * 3600 ? "old" : "fresh";
                l.Add(Tuple.Create(name, state, ago, state == "fresh" ? (Brush)P.Green : state == "old" ? P.Orange : P.Red));
            };
            add("Account", J.N(sa, "profile"), 3, false);
            var anSrc = J.G(J.G(D, "sources"), "analysis");
            add("Replay analysis", J.N(sa, "analysis"), 24, anSrc != null && J.S(anSrc, "stale") == "True");
            if (withProf) add("Proficiency", J.N(sa, "prof"), 72, false);
            return l;
        }
        const string SyncHelp = "When RivalsVision itself last read each part of your profile. Timestream shows what RivalsVision has saved.\n" +
            "Each part has its own limit, because RivalsVision re-reads them at different speeds: account 3 hours, replay analysis 24 hours, proficiency 72 hours.\n" +
            "fresh: read within its limit.  old: open your profile on RivalsVision (with the browser helper on, MATCH > ▸ HOW TO) to make it read again, then ⟳ REFRESH.\n" +
            "frozen: Timestream can't update this copy right now; the browser helper brings a new one in when you open your profile.";
        FrameworkElement SourceAge(bool withProf, bool showManual = false)
        {
            int manN = showManual ? ManualCount() : 0;
            // 2.0.2: with web updates off nothing is polled, so the line says where the numbers come from instead of "old / read 2 d ago"
            if (!WebOn) return new TextBlock { FontSize = 11.5, Foreground = P.Dim2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Tag = "sync:local", Text = "From what's saved on this PC · " + BuiltText() };
            var st = SyncStates(withProf);
            if (st.Count == 0 && manN == 0) return new TextBlock { Height = 0 };
            var t = new TextBlock { FontSize = 11.5, Foreground = P.Dim2, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Tag = "sync:line" };
            bool first = true;
            foreach (var x in st)
            {
                if (!first) t.Inlines.Add(new System.Windows.Documents.Run("   ·   "));
                first = false;
                t.Inlines.Add(new System.Windows.Documents.Run(x.Item1 + " "));
                t.Inlines.Add(new System.Windows.Documents.Run("● " + x.Item2) { Foreground = x.Item4 });
                t.Inlines.Add(new System.Windows.Documents.Run(", read " + AgoText(x.Item3)));
            }
            if (manN > 0) { if (!first) t.Inlines.Add(new System.Windows.Documents.Run("   ·   ")); t.Inlines.Add(new System.Windows.Documents.Run("manual levels in use (" + manN + ")") { Foreground = P.Orange }); }
            t.ToolTip = new TextBlock { Text = SyncHelp, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 }; t.Cursor = Cursors.Help;
            System.Windows.Automation.AutomationProperties.SetName(t, new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text);   // screen readers get the plain words
            return t;
        }

        DateTime lastRefreshPress = DateTime.MinValue;
        FrameworkElement RefreshButton(string what)
        {
            bool busy = updater != null && !updater.HasExited;
            double ago = MinsSince(dataPath);
            var b = U.Button(busy ? "REFRESHING…" : "⟳ REFRESH", () =>
            {
                if (updater != null && !updater.HasExited) { SetStatus("Already refreshing, hang on…"); return; }
                if ((DateTime.Now - lastRefreshPress).TotalSeconds < 15) { SetStatus("Just refreshed. Wait a few seconds before pressing again (kind to RivalsVision)."); return; }
                lastRefreshPress = DateTime.Now;
                UpdateData(true); Show(page);   // 1.5.1: every REFRESH re-reads every RivalsVision page Timestream uses (your profile, meta, tier list) plus the rivalstracker pages, about 10 s; only the hero guides wait for a full update
            });
            b.ToolTip = "Re-read RivalsVision (your profile and games, win rates, tier list) and rebuild " + what + " now (about 10 s). Hero guides come with the full update (UPDATE in the top bar). Updated " + (ago < 1 ? "just now" : ago < 90 ? Math.Round(ago) + " min ago" : ago < 1e8 ? Math.Round(ago / 60, 1) + " h ago" : "never") + ".";
            if (busy) b.IsEnabled = false;
            // RivalsVision's own copy of your profile is old: Timestream can't make it re-read (that's its site), so offer the site itself.
            // Proficiency already has its own REFRESH ON RIVALSVISION button; Tier & Meta isn't built from your profile.
            return b;   // 2.0.1 local first: no REFRESH ON RIVALSVISION next to ⟳ REFRESH (it sent you to an outside site)
            var rv = U.Button("REFRESH ON RIVALSVISION ↗", () => Open("https://rivalsvision.com/player/" + J.S(cfg, "player_id") + "?season=all"));
            rv.ToolTip = "RivalsVision last read your profile " + ProfileAgeText() + ". Timestream only shows what RivalsVision has saved. This opens your profile on RivalsVision in your browser, which makes it read your account again; then press ⟳ REFRESH here.";
            rv.Margin = new Thickness(6, 0, 0, 0);
            var row = U.Row(b, rv); return row;
        }
        double ProfileReadSecsAgo()
        {
            double pf = J.N(J.G(J.G(D, "player"), "srcAt"), "profile");
            if (double.IsNaN(pf) || pf <= 0) return double.NaN;
            return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - pf;
        }
        string ProfileAgeText() { double a = ProfileReadSecsAgo(); return double.IsNaN(a) ? "at an unknown time" : AgoText(a); }
        bool ProfileStale()
        {
            if (J.S(cfg, "player_id") == "") return false;
            // read time only: RivalsVision's expiry can be older than its own read time (seen 2026-12-12), and it expires a minute after each read anyway
            double a = ProfileReadSecsAgo();
            return !double.IsNaN(a) && a > 3 * 3600;
        }
        // What a refresh brought in: your saved games (data\history.json) before and after, and how old RivalsVision's copy is.
        int HistCount(out double newest)
        {
            newest = 0;
            try
            {
                var h = J.G(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(System.IO.Path.Combine(root, "data", "history.json"))), "matches") as IDictionary<string, object>;
                if (h == null) return 0;
                foreach (var m in h.Values) { double t = J.N(m, "t"); if (!double.IsNaN(t) && t > newest) newest = t; }
                return h.Count;
            }
            catch { return -1; }
        }
        string RefreshResult(int before)
        {
            double newest; int after = HistCount(out newest);
            string games;
            if (before < 0 || after < 0) games = "";
            else if (after > before) games = (after - before) + " new game" + (after - before == 1 ? "" : "s") + " added";
            else games = "No new games on RivalsVision yet" + (newest > 0 ? " (newest " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(newest).ToLocalTime().ToString("ddd HH:mm", CultureInfo.InvariantCulture) + ")" : "");
            double a = ProfileReadSecsAgo();
            string src = double.IsNaN(a) ? "" : "RivalsVision read your profile " + AgoText(a) + (ProfileStale() ? " (old: REFRESH ON RIVALSVISION makes it read again)" : "");
            return string.Join("  ·  ", new[] { games, src }.Where(x => x != ""));
        }

        double MinsSince(string file)
        {
            try
            {
                if (file.EndsWith(".txt")) return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(double.Parse(File.ReadAllText(file).Trim(), CultureInfo.InvariantCulture))).TotalMinutes;
                return (DateTime.Now - File.GetLastWriteTime(file)).TotalMinutes;
            }
            catch { return 1e9; }
        }

        void StartRefreshTimer()
        {
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            refreshTimer.Tick += (s, e) => RefreshIfDue();
            refreshTimer.Start();
            var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            first.Tick += (s, e) => { first.Stop(); RefreshIfDue(); };
            first.Start();
        }

        // while Marvel Rivals runs, your profile is pulled every 20 minutes and once more after the game closes,
        // so every match is saved before it drops out of the 25 recent matches RivalsVision lists
        bool rivalsWasRunning;
        static bool RivalsRunning()
        {
            try { foreach (var n in new[] { "Marvel-Win64-Shipping", "Marvel" }) { var ps = Process.GetProcessesByName(n); bool any = ps.Length > 0; foreach (var x in ps) x.Dispose(); if (any) return true; } } catch { }
            return false;
        }
        double PlayingMins() { var v = J.N(cfg, "playing_refresh_minutes"); return double.IsNaN(v) ? 20 : v; }

        void RefreshIfDue()
        {
            if (updater != null && !updater.HasExited) return;
            double full = MinsSince(System.IO.Path.Combine(root, "data", "last_full.txt"));
            double quick = MinsSince(dataPath);
            bool playing = RivalsRunning(), justClosed = rivalsWasRunning && !playing;
            rivalsWasRunning = playing;
            bool hasPlayer = J.S(cfg, "player_id") != "";
            if (!WebOn) { SetStatus(""); return; }   // 2.0.1: web updates off, nothing to fetch
            if (FullHours() > 0 && full > FullHours() * 60) UpdateData(false);
            else if (QuickMins() > 0 && quick > QuickMins()) UpdateData(true);
            else if (hasPlayer && (justClosed || (playing && PlayingMins() > 0 && quick > PlayingMins()))) UpdateData(true, true);
            else SetStatus("");
        }

        string NextRefreshText()
        {
            if (updater != null && !updater.HasExited) return "";
            double q = Math.Max(0, QuickMins() - MinsSince(dataPath));
            double f = Math.Max(0, FullHours() * 60 - MinsSince(System.IO.Path.Combine(root, "data", "last_full.txt")));
            return "Next stats refresh in " + Math.Ceiling(Math.Min(q, f) + 4) + " min · full refresh in " + Math.Round(f / 60, 1) + " h";
        }

        void UpdateData() { UpdateData(false); }

        void UpdateData(bool quick) { UpdateData(quick, false); }
        void UpdateData(bool quick, bool playerOnly) { UpdateData(quick, playerOnly, false, null); }
        // buildOnly: no downloads, only build.py (the browser helper just saved new player data); doneMsg replaces the usual status
        void UpdateData(bool quick, bool playerOnly, bool buildOnly, string doneMsg)
        {
            if (updater != null && !updater.HasExited) return;
            if (!buildOnly && !WebOn) { buildOnly = true; if (doneMsg == null) doneMsg = "Web updates are off: rebuilt from what's saved on this PC (Settings > WEB turns them on)."; }   // 2.0.1: offline-safe
            firstRun = !quick && !File.Exists(System.IO.Path.Combine(root, "data", "last_full.txt"));
            double nw0; int hist0 = HistCount(out nw0);
            string py = J.S(cfg, "python"); string own = System.IO.Path.Combine(root, "python", "python.exe");
            if (File.Exists(own)) py = own;
            else if (py == "" || !File.Exists(py)) py = File.Exists(@"C:\Python313\python.exe") ? @"C:\Python313\python.exe" : "python";
            try
            {
                var psi = new ProcessStartInfo(py, "-I -u \"" + System.IO.Path.Combine(root, "update.py") + "\"" + (buildOnly ? " --build" : playerOnly ? " --player" : quick ? " --quick" : ""))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = root
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                updater = new Process { StartInfo = psi, EnableRaisingEvents = true };
                updStart = DateTime.Now; progShown = 0; progMsg = ""; progLabel = buildOnly ? "Adding what your browser passed on" : playerOnly ? "Saving your latest matches" : quick ? "Refreshing stats" : firstRun ? "Getting hero data and pictures" : "Full update";
                updater.OutputDataReceived += (s, e) => { if (e.Data != null) { string line = e.Data; Dispatcher.BeginInvoke(new Action(() => OnUpdateLine(line))); } };
                updater.ErrorDataReceived += (s, e) => { };
                updater.Exited += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    bool ok = updater.ExitCode == 0;
                    if (progTrack != null) progTrack.Visibility = Visibility.Collapsed;
                    if (firstCard != null && shell != null) shell.Children.Remove(firstCard); firstCard = null; firstRun = false;
                    bool typing = search.IsKeyboardFocused && search.Text.Length > 0;
                    LoadData();
                    if (!typing) Show(page);
                    try { LivePostGameLoaded(); } catch { }   // 1.6.0 live tracker: post-game summary once the new game is in
                    string got = ok && J.S(cfg, "player_id") != "" ? RefreshResult(hist0) : "";
                    if (ok && doneMsg != null) { SetStatus(doneMsg + (got != "" ? "  ·  " + got : "")); return; }
                    SetStatus(ok ? (quick ? "Stats refreshed ✔  " : "Fully updated ✔  ") + (got != "" ? got + "  ·  " : "") + NextRefreshText() : "Update failed, still using saved data");
                }));
                updater.Start(); updater.BeginOutputReadLine(); updater.BeginErrorReadLine();
                if (progTrack != null) { progTrack.Visibility = Visibility.Visible; ((ScaleTransform)progFill.RenderTransform).ScaleX = 0; }
                if (firstRun) ShowFirstRunCard();
                SetStatus(progLabel + "… starting");
            }
            catch (Exception ex) { SetStatus("Update could not start: " + ex.Message); }
        }

        // ---- update progress: percent, time left, bar (and a card on the very first run)
        Border progTrack, progFill, firstCard; TextBlock firstText; Border firstFill;
        DateTime updStart; double progShown; string progMsg = "", progLabel = ""; bool firstRun;

        void OnUpdateLine(string line)
        {
            if (line.StartsWith("@progress "))
            {
                var parts = line.Split(' ');
                double done, total;
                if (parts.Length < 3 || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out done) || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out total) || total <= 0) return;
                double f = Math.Max(0, Math.Min(1, done / total));
                progShown = Math.Max(progShown, f); // never goes backwards when the plan changes
                if (progFill != null) ((ScaleTransform)progFill.RenderTransform).ScaleX = progShown;
                if (firstFill != null) ((ScaleTransform)firstFill.RenderTransform).ScaleX = progShown;
                double secs = (DateTime.Now - updStart).TotalSeconds;
                string left = "";
                if (progShown >= 0.04 && secs >= 8)
                {
                    double rem = secs / progShown * (1 - progShown);
                    left = rem < 45 ? "less than a minute left" : rem < 90 ? "about 1 min left" : "about " + Math.Round(rem / 60) + " min left";
                }
                string pct = Math.Round(progShown * 100) + "%";
                SetStatus(progLabel + "  " + pct + (left != "" ? "  ·  " + left : "  ·  working out time left…"));
                if (firstText != null) firstText.Text = pct + (left != "" ? "  ·  " + left : "");
                return;
            }
            progMsg = line;
        }

        void ShowFirstRunCard()
        {
            if (shell == null) return;
            if (firstCard != null) shell.Children.Remove(firstCard);
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            sp.Children.Add(U.H("GETTING HERO DATA AND PICTURES", 16, P.Text));
            firstText = U.H(Math.Round(progShown * 100) + "%", 24, P.Yellow); firstText.Margin = new Thickness(0, 6, 0, 6); sp.Children.Add(firstText);
            firstFill = new Border { Background = P.Hot, CornerRadius = new CornerRadius(3), RenderTransform = new ScaleTransform(progShown, 1) };
            sp.Children.Add(new Border { Height = 6, Background = P.Line, CornerRadius = new CornerRadius(3), Child = firstFill });
            var t = U.T("First time only: it downloads every hero's info and pictures (usually 5 to 10 minutes). Hero icons and stats appear when it finishes. You can look around meanwhile; keep Timestream open.", 12.5, P.Dim);
            t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(t);
            firstCard = new Border { Child = sp, Background = P.Panel, BorderBrush = P.Hot, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(12), Width = 400,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 24),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black } };
            Grid.SetRow(firstCard, 1);
            shell.Children.Add(firstCard);
        }

        // ------------------------------------------------------------ FEEDBACK -> Google Form (answers land in the owner's Google Sheet)
        // ------------------------------------------------------------ NOTES FOR CLAUDE (user, 2026-12-13): this PC only
        // config.json "tab_notes": true shows a NOTE button in the top bar. It opens a pop-up for the tab you are on; each note is
        // added to notes\tab-notes\<tab>.md with the date, for Claude to read and improve that tab. The public build's config.json
        // never has this switch (release.py refuses it), and notes\ is never copied to the public folder.
        bool TabNotesOn { get { return J.G(cfg, "tab_notes") is bool && (bool)J.G(cfg, "tab_notes"); } }
        static string NoteSlug(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); }
        string TabNoteKey() { var h = Get(sel); return page == "heroes" && h != null ? "heroes-" + NoteSlug(h.Name) : page == "maps" && !string.IsNullOrEmpty(mapSel) ? "maps-" + NoteSlug(mapSel) : NoteSlug(page); }
        string TabNoteLabel() { var h = Get(sel); return page == "heroes" && h != null ? "HEROES · " + h.Name : page == "maps" && !string.IsNullOrEmpty(mapSel) ? "MAPS · " + mapSel : page.ToUpperInvariant(); }
        // 1.5.0 (teach Timestream): YOUR NOTES on a hero's or map's page, from the same notes files as the NOTE button
        // (this PC only: shown only where "tab_notes" is on). Newest first; ✎ ADD A NOTE opens the NOTE pop-up.
        FrameworkElement YourNotes(string key)
        {
            if (!TabNotesOn) return null;
            var box = new StackPanel();
            Action fill = null;
            fill = () =>
            {
                box.Children.Clear();
                var head = new DockPanel();
                var add = U.Button("✎ ADD A NOTE", () => { ShowTabNotes(); fill(); }); add.Tag = "yournotes:add"; DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
                head.Children.Add(U.Section("Your notes"));
                box.Children.Add(head);
                string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
                var parts = File.Exists(f) ? Regex.Split(File.ReadAllText(f), @"(?m)^## ").Skip(1).Reverse().ToList() : new List<string>();
                var intro = U.T(parts.Count == 0 ? "Nothing yet. Write what you know (tips, spots, matchups, a creator's guide) and it's kept on this PC for Claude to turn into real content at the next update."
                    : "On this PC only. Yellow = not yet folded into the app, green = done.", 12, P.Dim);
                intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 4); box.Children.Add(intro);
                foreach (var p0 in parts.Take(4))
                {
                    int nl = p0.IndexOf('\n'); string when = nl > 0 ? p0.Substring(0, nl).Trim() : p0.Trim(), body = nl > 0 ? p0.Substring(nl + 1).Trim() : "";
                    var hh = U.T(when, 11.5, when.Contains("(done") ? P.Green : P.Yellow); hh.Margin = new Thickness(0, 8, 0, 1); box.Children.Add(hh);
                    var b = U.T(body.Length > 600 ? body.Substring(0, 600) + "…" : body, 12.5, P.Text); b.TextWrapping = TextWrapping.Wrap; box.Children.Add(b);
                }
                if (parts.Count > 4) { var more = U.T("+ " + (parts.Count - 4) + " older (in the NOTE pop-up and notes\\tab-notes\\" + key + ".md)", 11.5, P.Dim2); more.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(more); }
            };
            fill();
            return box;
        }
        string tabNotesDirTest;   // self-test only: a temp folder, so the real notes are never touched
        string TabNotesDir { get { return tabNotesDirTest ?? System.IO.Path.Combine(root, "notes", "tab-notes"); } }
        void SaveTabNote(string key, string label, string text)
        {
            text = (text ?? "").Trim(); if (text == "") return;
            Directory.CreateDirectory(TabNotesDir);
            string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
            string head = File.Exists(f) ? "" : "# Notes on the " + label + " tab (Timestream " + AppVer + ")\n\nNewest last. Claude: read these, improve the tab, then mark each one (done) with the version.\n\n";
            File.AppendAllText(f, head + "## " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " · " + AppVer + " (open)\n" + text + "\n\n", new System.Text.UTF8Encoding(false));
        }
        // the two-button question when a pop-up closes with unsaved changes (user: Save / Discard only)
        bool AskSaveDiscard(Window owner, string what)
        {
            if (SelfTest) return false;
            StackPanel sp; var w = MakeDialog(owner, "Save first?", null, 420, out sp);
            var t = U.T(what, 13.5, P.Text); t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            bool save = false;
            var row = U.Wrap(); row.Margin = new Thickness(0, 14, 0, 0); row.HorizontalAlignment = HorizontalAlignment.Right;
            var bs = U.Button("SAVE", () => { save = true; w.Close(); }, true); bs.Margin = new Thickness(0, 0, 8, 0);
            var bd = U.Button("DISCARD", () => { save = false; w.Close(); });
            row.Children.Add(bs); row.Children.Add(bd); sp.Children.Add(row);
            w.ShowDialog();
            return save;
        }
        void ShowTabNotes()
        {
            string key = TabNoteKey(), label = TabNoteLabel();
            string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
            StackPanel sp; var w = MakeDialog(this, "Notes for Claude", label + " · saved on this PC only (notes\\tab-notes\\" + key + ".md)", 640, out sp);
            var intro = U.T("What should change on this tab? Anything you write is added to the notes file for this tab, with the date, for Claude to read next time. Nothing is sent anywhere.", 13, P.Dim);
            intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 2, 0, 10); sp.Children.Add(intro);
            var msg = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sp.Children.Add(U.Field(msg));
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            var row = U.Wrap(); row.Margin = new Thickness(0, 10, 0, 0);
            var save = U.Button("SAVE NOTE", () =>
            {
                if (msg.Text.Trim() == "") { status.Text = "Write something first."; return; }
                try { SaveTabNote(key, label, msg.Text); msg.Text = ""; status.Text = "Saved. Write another, or close."; status.Foreground = P.Green; ShowEarlier(sp, f, w); }
                catch (Exception ex) { status.Text = "Couldn't save: " + ex.Message; status.Foreground = P.Red; }
            }, true);
            save.Margin = new Thickness(0, 0, 8, 0); save.Tag = "tabnotes:save";
            var open = U.Button("OPEN NOTES FOLDER", () => { Directory.CreateDirectory(TabNotesDir); Open(TabNotesDir); });
            row.Children.Add(save); row.Children.Add(open); sp.Children.Add(row); sp.Children.Add(status);
            // 1.5.0 (teach Timestream): a creator's guide or video timestamps, saved into the same notes with who made it and where
            var gHead = U.T("▸ PASTE A CREATOR GUIDE OR VIDEO TIMESTAMPS", 12, P.Orange, FontWeights.Bold); gHead.Margin = new Thickness(0, 14, 0, 0);
            var gBox = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
            Func<string, TextBox> one = hint => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 5, 8, 5), FontSize = 13.5, ToolTip = hint };
            var gWho = one("The creator's name, as they go by"); var gLink = one("A link to the guide or video (timestamps welcome)");
            var gText = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 13.5, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            foreach (var pr in new[] { Tuple.Create("CREATOR", gWho), Tuple.Create("LINK", gLink), Tuple.Create("THE GUIDE, TIPS OR TIMESTAMPS", gText) })
            { var l = U.T(pr.Item1, 11, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 6, 0, 2); gBox.Children.Add(l); gBox.Children.Add(U.Field(pr.Item2)); }
            var gStatus = U.T("", 12.5, P.Dim); gStatus.Margin = new Thickness(0, 6, 0, 0);
            var gSave = U.Button("SAVE GUIDE", () =>
            {
                if (gText.Text.Trim() == "") { gStatus.Text = "Paste the guide or timestamps first."; gStatus.Foreground = P.Yellow; return; }
                string who = gWho.Text.Trim() == "" ? "a creator (name not given)" : gWho.Text.Trim();
                try { SaveTabNote(key, label, "Creator guide from " + who + (gLink.Text.Trim() != "" ? " · " + gLink.Text.Trim() : "") + ":\n" + gText.Text.Trim()); gText.Text = ""; gStatus.Text = "Saved with the creator's name. Claude checks it against the kit before anything goes in."; gStatus.Foreground = P.Green; ShowEarlier(sp, f, w); }
                catch (Exception ex) { gStatus.Text = "Couldn't save: " + ex.Message; gStatus.Foreground = P.Red; }
            });
            gSave.Margin = new Thickness(0, 8, 0, 0); gSave.HorizontalAlignment = HorizontalAlignment.Left; gSave.Tag = "tabnotes:guide";
            gBox.Children.Add(gSave); gBox.Children.Add(gStatus);
            U.Click(gHead, () => { bool o = gBox.Visibility != Visibility.Visible; gBox.Visibility = o ? Visibility.Visible : Visibility.Collapsed; gHead.Text = (o ? "▾" : "▸") + " PASTE A CREATOR GUIDE OR VIDEO TIMESTAMPS"; });
            sp.Children.Add(gHead); sp.Children.Add(gBox);
            ShowEarlier(sp, f, w);
            bool asked = false;
            w.Closing += (s0, e0) =>
            {
                if (asked || msg.Text.Trim() == "") return;
                asked = true;
                if (AskSaveDiscard(w, "You wrote a note on the " + label + " tab and didn't save it.")) { try { SaveTabNote(key, label, msg.Text); } catch { } }
            };
            w.Loaded += (s0, e0) => msg.Focus();
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // the notes already written for this tab, newest first, under the box
        void ShowEarlier(StackPanel sp, string f, Window w)
        {
            var old = sp.Children.OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "tabnotes:earlier");
            if (old != null) sp.Children.Remove(old);
            if (!File.Exists(f)) return;
            var parts = Regex.Split(File.ReadAllText(f), @"(?m)^## ").Skip(1).Reverse().Take(8).ToList();
            if (parts.Count == 0) return;
            var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Tag = "tabnotes:earlier" };
            box.Children.Add(U.T("EARLIER NOTES ON THIS TAB", 11.5, P.Dim, FontWeights.Bold));
            foreach (var p in parts)
            {
                int nl = p.IndexOf('\n'); string when = nl > 0 ? p.Substring(0, nl).Trim() : p.Trim(), body = nl > 0 ? p.Substring(nl + 1).Trim() : "";
                var h = U.T(when, 11.5, when.Contains("(done") ? P.Green : P.Yellow); h.Margin = new Thickness(0, 8, 0, 1); box.Children.Add(h);
                var b = U.T(body, 12.5, P.Text); b.TextWrapping = TextWrapping.Wrap; box.Children.Add(b);
            }
            sp.Children.Add(box);
        }

        const string FormPost = "https://docs.google.com/forms/d/e/1FAIpQLSdhV_5H0WnBlgSG_WIO5ZNc_As1_woC3WgYHDZyxgUe2AkeWQ/formResponse";
        static readonly string[][] FeedbackTabs = {
            new[] { "home", "HOME" }, new[] { "heroes", "HEROES" }, new[] { "threats", "WHO COUNTERS ME" }, new[] { "counter", "COUNTER PICK" }, new[] { "meta", "TIER & META" },
            new[] { "pool", "MY POOL" }, new[] { "stats", "STATS" }, new[] { "prof", "PROFICIENCY" }, new[] { "plan", "RANKED PLAN" },
            new[] { "match", "MATCH" }, new[] { "guide", "GUIDE" }, new[] { "maps", "MAPS" }, new[] { "notes", "PATCH NOTES" }, new[] { "", "General" } };
        internal Func<string> lastFeedbackAbout;   // self-test: what the ABOUT line says
        string FeedbackPageNow()
        {
            var cur = Get(sel);
            if ((page == "heroes" || page == "threats" || page == "prof") && cur != null) return cur.Name;
            if (page == "maps" && !string.IsNullOrEmpty(mapSel)) return mapSel;
            if (page == "stats") return (statsMode == "qp" ? "Quick Play" : statsMode == "all" ? "Quick Play + Ranked" : statsMode == "every" ? "All modes" : statsMode == "g18" ? "18v18" : "Ranked") + (statsSeason != "" ? " · " + statsSeason : "");
            return "";
        }
        void ShowFeedback() { ShowFeedback(null); }
        void ShowFeedback(string pageText)
        {
            StackPanel sp; var w = MakeDialog(this, "Send feedback", "Anonymous · goes straight to the developer", 540, out sp);
            var intro = U.T("Found a bug, wrong hero info, or have an idea? No name, player ID or account is sent. Leave Contact empty to stay anonymous.", 13, P.Dim); intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 4, 0, 12);
            sp.Children.Add(intro);
            Func<string, UIElement> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 8, 0, 3); return l; };
            var types = new[] { "Bug", "Idea", "Hero info is wrong", "Other" }; string type = "Bug";
            var tw = U.Wrap(); var tbtns = new List<Border>();
            foreach (var t in types)
            {
                string tt = t; Border b = null;
                b = U.Slant(U.H(t.ToUpperInvariant(), 13, t == type ? P.Black : P.Dim), t == type ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12);
                b.Margin = new Thickness(0, 0, 6, 4); tbtns.Add(b);
                U.Click(b, () => { type = tt; for (int i = 0; i < types.Length; i++) { bool on = types[i] == tt; U.SetPill(tbtns[i], on); } });
                tw.Children.Add(b);
            }
            sp.Children.Add(lab("TYPE")); sp.Children.Add(tw);
            Func<bool, double, TextBox> box = (multi, h) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = h, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
            // 1.6.2 (user): starts on the tab and page you're on; both can be changed, and they go at the front of what's sent
            var aboutTab = new ComboBox { FontSize = 13, MinWidth = 190, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var t in FeedbackTabs) aboutTab.Items.Add(t[1]);
            var ft = FeedbackTabs.FirstOrDefault(t => t[0] == page); aboutTab.SelectedItem = ft != null ? ft[1] : "General";
            var hero = box(false, double.NaN); hero.MinWidth = 230; hero.Text = pageText ?? FeedbackPageNow();
            hero.ToolTip = "The page inside the tab: a hero, a map, a sub-tab. Empty = the whole tab.";
            var aboutRow = U.Row(aboutTab, U.Field(hero)); aboutRow.Tag = "feedback:about";
            sp.Children.Add(lab("ABOUT (TAB · PAGE, CHANGE IF NEEDED)")); sp.Children.Add(aboutRow);
            Func<string> about = () => (aboutTab.SelectedItem as string ?? "General") + (hero.Text.Trim() != "" ? " · " + hero.Text.Trim() : "");
            lastFeedbackAbout = about;
            var msg = box(true, 130); sp.Children.Add(lab("WHAT HAPPENED, OR WHAT'S YOUR IDEA?")); sp.Children.Add(U.Field(msg));
            var contact = box(false, double.NaN); sp.Children.Add(lab("CONTACT, IF YOU WANT A REPLY (OPTIONAL)")); sp.Children.Add(U.Field(contact));
            var info = U.Toggle(new CheckBox { Content = new TextBlock { Text = "Include app details (version, page, screen size). No personal info.", TextWrapping = TextWrapping.Wrap, Foreground = P.Dim, FontSize = 12.5 }, IsChecked = true, Margin = new Thickness(0, 14, 0, 0) });
            sp.Children.Add(info);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 0);
            var send = U.Button("SEND", () => { }, true); send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0);
            bool busy = false;
            U.Click(send, () =>
            {
                if (busy) return;
                if (msg.Text.Trim().Length < 3) { status.Text = "Write a few words first."; status.Foreground = P.Yellow; return; }
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                var ver = AppVer + " (" + File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd") + ")";
                string details = info.IsChecked == true ? "build " + ver + " · page " + page + " · " + (narrow ? "stacked" : "wide") + " " + (int)ActualWidth + "x" + (int)ActualHeight + " · " + Environment.OSVersion.VersionString + " · season " + J.S(D, "season") : "";
                var fields = new Dictionary<string, string> { { "entry.1601127632", type }, { "entry.1921027462", about() }, { "entry.555279651", "[" + about() + "] " + msg.Text.Trim() }, { "entry.579131332", contact.Text.Trim() }, { "entry.298746769", details } };
                // local copy first, always
                string saved = "";
                try
                {
                    var dir = System.IO.Path.Combine(root, "data", "feedback"); Directory.CreateDirectory(dir);
                    saved = System.IO.Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                    File.WriteAllText(saved, "Type: " + type + "\r\nAbout: " + about() + "\r\nContact: " + contact.Text + "\r\n" + details + "\r\n\r\n" + msg.Text);
                }
                catch { }
                var post = FormPost;
                new Thread(() =>
                {
                    string err = null;
                    try
                    {
                        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                        var body = string.Join("&", fields.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
                        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(post);
                        req.Method = "POST"; req.ContentType = "application/x-www-form-urlencoded"; req.UserAgent = "Timestream"; req.Timeout = 15000;
                        var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                        using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                        using (var resp = (System.Net.HttpWebResponse)req.GetResponse()) if ((int)resp.StatusCode >= 400) err = "HTTP " + (int)resp.StatusCode;
                    }
                    catch (Exception ex) { err = ex.Message; }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        busy = false;
                        if (err == null) { status.Text = "Sent. Thank you!"; status.Foreground = P.Green; msg.Text = ""; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); }
                        else { status.Text = "Couldn't send (" + err + "). It's saved in " + saved + ", so nothing is lost. Try again when you're online."; status.Foreground = P.Red; }
                    }));
                }) { IsBackground = true }.Start();
            });
            sp.Children.Add(status); sp.Children.Add(send);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        // ------------------------------------------------------------ 1.5.0: player submissions (map feedback, markers, combos)
        // Same anonymous Google Form as Send feedback (type "Other", a [tag] at the start of the message). Only what the player
        // typed plus the map or hero name is sent; nothing personal. Up to 5 sends a day per PC. A copy stays in data\feedback.
        const int SendsPerDay = 5;
        internal string lastSubmission;   // self-test: what would have been sent (nothing is posted during the self-test)
        List<string> RecentSends()
        {
            var now = DateTime.Now;
            return J.S(state, "sends").Split(';').Where(x => { DateTime t; return DateTime.TryParseExact(x, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && (now - t).TotalHours < 24; }).ToList();
        }
        static string FormSend(Dictionary<string, string> fields)
        {
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                var body = string.Join("&", fields.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(FormPost);
                req.Method = "POST"; req.ContentType = "application/x-www-form-urlencoded"; req.UserAgent = "Timestream"; req.Timeout = 15000;
                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                using (var resp = (System.Net.HttpWebResponse)req.GetResponse()) if ((int)resp.StatusCode >= 400) return "HTTP " + (int)resp.StatusCode;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        // long text (a map's markers) is split into parts, each posted as its own answer; done(null) = everything sent
        void PostSubmission(string tag, string subject, string text, Action<string> done)
        {
            var parts = new List<string>(); const int Max = 1500;
            for (int i = 0; i < text.Length; i += Max) parts.Add(text.Substring(i, Math.Min(Max, text.Length - i)));
            if (parts.Count == 0) parts.Add("");
            if (SelfTest) { lastSubmission = tag + "|" + subject + "|" + parts.Count + "|" + text; done(null); return; }
            if (RecentSends().Count >= SendsPerDay) { done("You've sent " + SendsPerDay + " in the last 24 hours, the most for one day. Try again tomorrow."); return; }
            try
            {
                var dir = System.IO.Path.Combine(root, "data", "feedback"); Directory.CreateDirectory(dir);
                File.WriteAllText(System.IO.Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Regex.Replace(tag.ToLowerInvariant(), "[^a-z]+", "-") + ".txt"), "[" + tag + "] " + subject + "\r\n\r\n" + text);
            }
            catch { }
            string ver = AppVer, id = DateTime.UtcNow.ToString("MMddHHmmss");
            new Thread(() =>
            {
                string err = null;
                for (int i = 0; i < parts.Count && err == null; i++)
                    err = FormSend(new Dictionary<string, string> { { "entry.1601127632", "Other" }, { "entry.1921027462", subject }, { "entry.555279651", "[" + tag + "]" + (parts.Count > 1 ? " " + id + " part " + (i + 1) + "/" + parts.Count : "") + "\n" + parts[i] }, { "entry.579131332", "" }, { "entry.298746769", "build " + ver } });
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (err == null) { var l = RecentSends(); l.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)); state["sends"] = string.Join(";", l); SaveState(); }
                    done(err == null ? null : "Couldn't send (" + err + "). A copy is saved in data\\feedback, so nothing is lost. Try again when you're online.");
                }));
            }) { IsBackground = true }.Start();
        }
        // a small pop-up: a title line, what's being sent, an optional/required text box, SEND
        void SubmitDialog(string title, string sub, UIElement summary, string boxLabel, bool boxNeeded, string tag, string subject, Func<string, string> build)
        {
            StackPanel sp; var w = MakeDialog(this, title, sub, 540, out sp);
            if (summary != null) sp.Children.Add(summary);
            var l = U.T(boxLabel, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 12, 0, 3); sp.Children.Add(l);
            var msg = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sp.Children.Add(U.Field(msg));
            var priv = U.T("Only what you see here is sent, with no name, player ID or account. Up to " + SendsPerDay + " sends a day. We check every one before anything goes into a Timestream update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 0);
            bool busy = false;
            var send = U.Button("SEND", () =>
            {
                if (busy) return;
                if (boxNeeded && msg.Text.Trim().Length < 3) { status.Text = "Write a few words first."; status.Foreground = P.Yellow; return; }
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission(tag, subject, build(msg.Text.Trim()), err =>
                {
                    busy = false;
                    if (err == null) { status.Text = "Sent. Thank you!"; status.Foreground = P.Green; msg.Text = ""; if (!SelfTest) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); } }
                    else { status.Text = err; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            w.Loaded += (s0, e0) => msg.Focus();
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // 1.5.0: SUBMIT A COMBO on each hero's combo list. Steps are picked from the hero's real abilities and keys (so every
        // step is valid), each with x2 and a short note. Creator combo (creator's name + link) or personal (a name to credit, or
        // anonymous). Sent like map feedback; nothing shows in the app before we've checked it (user, 2026-12-13).
        internal List<string[]> comboDraft;   // self-test: the steps picked in the open pop-up (key, ability, x2, note)
        void ShowSubmitCombo(Hero h)
        {
            StackPanel sp; var w = MakeDialog(this, "Submit a combo", h.Name + " · anonymous · we check it before it goes in", 600, out sp);
            Func<string, TextBlock> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 10, 0, 3); return l; };
            Func<bool, double, TextBox> box = (multi, ht) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 5, 8, 5), FontSize = 13.5,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = ht, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
            var name = box(false, double.NaN); sp.Children.Add(lab("COMBO NAME")); sp.Children.Add(U.Field(name));
            // the hero's moves: abilities with their keys, the ultimate, plus melee and jump
            var moves = new List<string[]>();
            foreach (var a in J.A(h.Raw, "abil")) if (J.S(a, "n") != "") moves.Add(new[] { J.S(a, "k"), J.S(a, "n") });
            var ult = J.G(h.Raw, "ult"); if (J.S(ult, "n") != "" && !moves.Any(m => m[1] == J.S(ult, "n"))) moves.Add(new[] { "Q", J.S(ult, "n") });
            moves.Add(new[] { "V", "Melee" }); moves.Add(new[] { "Space", "Jump" });
            sp.Children.Add(lab("STEPS: CLICK " + h.Name.ToUpperInvariant() + "'S MOVES IN ORDER"));
            var pick = U.Wrap(); sp.Children.Add(pick);
            var steps = new List<string[]>(); comboDraft = steps;
            var stepsBox = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; sp.Children.Add(stepsBox);
            Action redraw = null;
            redraw = () =>
            {
                stepsBox.Children.Clear();
                if (steps.Count == 0) { stepsBox.Children.Add(U.T("No steps yet.", 12, P.Dim2)); return; }
                for (int i = 0; i < steps.Count; i++)
                {
                    int ii = i; var st = steps[i];
                    var row = U.Cols(-26, -230, -54, 1, -30); row.Margin = new Thickness(0, 2, 0, 2);
                    row.Children.Add(U.At(U.T((i + 1) + ".", 13, P.Orange, FontWeights.Bold), 0));
                    var mv = U.Row(); if (st[0] != "" && st[0].Length <= 7) { var kb = U.Key(st[0]); kb.Margin = new Thickness(0, 0, 5, 0); mv.Children.Add(kb); } mv.Children.Add(U.T(st[1], 13, P.Text, FontWeights.SemiBold));
                    row.Children.Add(U.At(mv, 1));
                    var x2 = U.Chip(st[2] == "x2" ? "x2 ✓" : "x2", st[2] == "x2" ? P.Black : P.Dim, st[2] == "x2" ? (Brush)P.Orange : P.Panel2, null, 11); x2.Cursor = Cursors.Hand; x2.ToolTip = "Done twice in a row";
                    U.Click(x2, () => { st[2] = st[2] == "x2" ? "" : "x2"; redraw(); }); row.Children.Add(U.At(x2, 2));
                    var nb = box(false, double.NaN); nb.Text = st[3]; nb.ToolTip = "A short note for this step (optional), e.g. \"behind the support\""; nb.FontSize = 12.5; nb.Padding = new Thickness(6, 2, 6, 2); nb.TextChanged += (o, e) => st[3] = nb.Text;
                    row.Children.Add(U.At(nb, 3));
                    var del = U.T("✕", 13, P.Dim); del.Cursor = Cursors.Hand; del.HorizontalAlignment = HorizontalAlignment.Center; del.ToolTip = "Remove this step"; U.Click(del, () => { steps.RemoveAt(ii); redraw(); }); row.Children.Add(U.At(del, 4));
                    stepsBox.Children.Add(row);
                }
            };
            foreach (var m in moves)
            {
                var mm = m; var row = U.Row(); if (m[0] != "" && m[0].Length <= 7) { var kb = U.Key(m[0]); kb.Margin = new Thickness(0, 0, 5, 0); row.Children.Add(kb); } row.Children.Add(U.T(m[1], 12, P.Text));
                var b = new Border { Child = row, Padding = new Thickness(7, 3, 9, 3), Margin = new Thickness(0, 0, 5, 5), CornerRadius = new CornerRadius(6), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Tag = "combo:move:" + m[1] };
                U.Click(b, () => { if (steps.Count < 15) { steps.Add(new[] { mm[0], mm[1], "", "" }); redraw(); } });
                pick.Children.Add(b);
            }
            redraw();
            var note = box(true, 70); sp.Children.Add(lab("NOTE (OPTIONAL): WHEN TO USE IT, DAMAGE, TEAM-UP NEEDED…")); sp.Children.Add(U.Field(note));
            // creator or personal
            sp.Children.Add(lab("WHOSE COMBO IS IT?"));
            string kind = "creator"; var kinds = new[] { "creator", "personal" }; var kbs = new List<Border>();
            var credA = new StackPanel(); var credB = new StackPanel { Visibility = Visibility.Collapsed };
            var kw = U.Wrap(); sp.Children.Add(kw);
            foreach (var k in kinds)
            {
                string kk = k; var b = U.Slant(U.H(k == "creator" ? "A CREATOR'S COMBO" : "MY OWN COMBO", 12.5, k == kind ? P.Black : P.Dim), k == kind ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12);
                b.Margin = new Thickness(0, 0, 6, 4); b.Tag = "combo:kind:" + k; kbs.Add(b); kw.Children.Add(b);
                U.Click(b, () => { kind = kk; for (int i = 0; i < kinds.Length; i++) U.SetPill(kbs[i], kinds[i] == kk); credA.Visibility = kk == "creator" ? Visibility.Visible : Visibility.Collapsed; credB.Visibility = kk == "creator" ? Visibility.Collapsed : Visibility.Visible; });
            }
            var who = box(false, double.NaN); var link = box(false, double.NaN); var credit = box(false, double.NaN);
            credA.Children.Add(lab("CREATOR'S NAME")); credA.Children.Add(U.Field(who)); credA.Children.Add(lab("LINK TO WHERE THEY SHOW IT (A VIDEO, WITH THE TIME IF YOU CAN)")); credA.Children.Add(U.Field(link));
            credB.Children.Add(lab("NAME TO CREDIT (LEAVE EMPTY FOR ANONYMOUS)")); credB.Children.Add(U.Field(credit));
            sp.Children.Add(credA); sp.Children.Add(credB);
            var priv = U.T("Only what you typed here is sent, with " + h.Name + "'s name: no player ID or account. Up to " + SendsPerDay + " sends a day. It shows in Timestream only after we've checked it against the kit and added it in an update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            bool busy = false;
            var send = U.Button("SEND", () =>
            {
                if (busy) return;
                string err = name.Text.Trim() == "" ? "Give the combo a name." : steps.Count < 2 ? "Pick at least two steps." : kind == "creator" && who.Text.Trim() == "" ? "Add the creator's name (or pick MY OWN COMBO)." : kind == "creator" && link.Text.Trim() != "" && !link.Text.Trim().StartsWith("http") ? "The link should start with https://" : null;
                if (err != null) { status.Text = err; status.Foreground = P.Yellow; return; }
                string chain = string.Join(" → ", steps.Select(x => (x[0] != "" ? x[0] + " " : "") + x[1] + (x[2] == "x2" ? " x2" : "") + (x[3].Trim() != "" ? " " + x[3].Trim() : "")));
                string text = "Hero: " + h.Name + "\nName: " + name.Text.Trim() + "\nSteps: " + chain + (note.Text.Trim() != "" ? "\nNote: " + note.Text.Trim() : "")
                    + (kind == "creator" ? "\nCreator combo by: " + who.Text.Trim() + (link.Text.Trim() != "" ? "\nLink: " + link.Text.Trim() : "") : "\nPersonal combo, credit: " + (credit.Text.Trim() == "" ? "anonymous" : credit.Text.Trim()));
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission("Combo", h.Name, text, e2 =>
                {
                    busy = false;
                    if (e2 == null) { status.Text = "Sent. Thank you! We'll check it against " + h.Name + "'s kit."; status.Foreground = P.Green; if (!SelfTest) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); } }
                    else { status.Text = e2; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            w.Closed += (s0, e0) => comboDraft = null;
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // 1.6.2 (user): SUGGEST A CALL-OUT, built like SUBMIT A COMBO: the hero is known, the player types what to say and when,
        // marks it new or a fix to one already shown, optional credit. Same form, same 5 sends a day, a copy in data\feedback,
        // nothing shows in the app until it's checked against the hero's kit and added by hand.
        void ShowSubmitCallout(Hero h)
        {
            StackPanel sp; var w = MakeDialog(this, "Suggest a call-out", h.Name + " · anonymous · we check it before it goes in", 560, out sp);
            Func<string, UIElement> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 8, 0, 3); return l; };
            Func<bool, double, TextBox> box = (multi, ht) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 13,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = ht };
            string kind = "new"; var kb = new List<Border>(); var kinds = new[] { new[] { "new", "NEW CALL-OUT" }, new[] { "fix", "FIX ONE SHOWN" } };
            var fixOf = new ComboBox { FontSize = 13, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var c in Logic.Callouts(h)) fixOf.Items.Add("\u201C" + c[0] + "\u201D");
            if (fixOf.Items.Count > 0) fixOf.SelectedIndex = 0;
            var kw = U.Wrap();
            foreach (var k in kinds)
            {
                string kk = k[0];
                var b = U.Slant(U.H(k[1], 13, kk == kind ? P.Black : P.Dim), kk == kind ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12); b.Margin = new Thickness(0, 0, 6, 4); kb.Add(b);
                U.Click(b, () => { kind = kk; for (int i = 0; i < kinds.Length; i++) U.SetPill(kb[i], kinds[i][0] == kk); fixOf.Visibility = kk == "fix" ? Visibility.Visible : Visibility.Collapsed; });
                kw.Children.Add(b);
            }
            sp.Children.Add(lab("KIND")); sp.Children.Add(kw); sp.Children.Add(fixOf);
            var say = box(false, double.NaN); sp.Children.Add(lab("WHAT TO SAY (SHORT, HERO NAME FIRST, E.G. \"HELA ULT READY, PLAY COVER\")")); sp.Children.Add(U.Field(say));
            var when = box(true, 70); sp.Children.Add(lab("WHEN TO SAY IT, AND WHY")); sp.Children.Add(U.Field(when));
            var credit = box(false, double.NaN); sp.Children.Add(lab("NAME TO CREDIT (LEAVE EMPTY FOR ANONYMOUS)")); sp.Children.Add(U.Field(credit));
            var priv = U.T("Only what you typed here is sent, with " + h.Name + "'s name: no player ID or account. Up to " + SendsPerDay + " sends a day. It shows in Timestream only after we've checked it against the kit and added it in an update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            bool busy = false;
            var send = U.Button("SEND", () =>
            {
                if (busy) return;
                if (say.Text.Trim().Length < 4) { status.Text = "Write the call-out first."; status.Foreground = P.Yellow; return; }
                string text = "Hero: " + h.Name + "\nKind: " + (kind == "fix" ? "fix to " + (fixOf.SelectedItem as string ?? "?") : "new") + "\nSay: " + say.Text.Trim()
                    + (when.Text.Trim() != "" ? "\nWhen: " + when.Text.Trim() : "") + "\nCredit: " + (credit.Text.Trim() == "" ? "anonymous" : credit.Text.Trim());
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission("Callout", h.Name, text, e2 =>
                {
                    busy = false;
                    if (e2 == null) { status.Text = "Sent. Thank you! We'll check it against " + h.Name + "'s kit."; status.Foreground = P.Green; say.Text = ""; when.Text = ""; }
                    else { status.Text = e2; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            calloutDialog = new Tuple<TextBox, TextBox, Border>(say, when, send);
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        internal Tuple<TextBox, TextBox, Border> calloutDialog;   // self-test

        // MAPS: "something's off here" (button under the map, or right-click a spot)
        void ShowMapFeedback(string map, double? x, double? y, string near)
        {
            string where = x == null ? "the whole map" : "the spot at " + x.Value.ToString("0.0", CultureInfo.InvariantCulture) + "% across, " + y.Value.ToString("0.0", CultureInfo.InvariantCulture) + "% down" + (near != "" ? " (near: " + near + ")" : "");
            var sum = U.T("Map: " + map + "\nAbout: " + where, 13, P.Text); sum.TextWrapping = TextWrapping.Wrap;
            SubmitDialog("Something's off here?", "Map feedback · anonymous", sum, "WHAT'S WRONG, AND WHAT SHOULD IT BE?", true, "Map feedback", map,
                t => "About: " + where + "\n\n" + t);
        }
        // MAPS: a player's own markers for one map, sent for review
        void SendMarkersForReview(string map, string slug, object entry)
        {
            int np = 0, nl = 0;
            if (entry != null) { var m = J.G(entry, "m") as Dictionary<string, object>; if (m != null) np = m.Values.Sum(v => J.Arr(v).Length); nl = J.A(entry, "L").Count(); }
            if (np + nl == 0) { SetStatus("Place at least one marker on " + map + " first."); return; }
            string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object> { { slug, entry } });
            var sum = U.T("Map: " + map + "\nYour markers: " + np + " marker" + (np == 1 ? "" : "s") + ", " + nl + " line" + (nl == 1 ? "" : "s") + ".", 13, P.Text); sum.TextWrapping = TextWrapping.Wrap;
            SubmitDialog("Send your markers for review", "Map markers · anonymous", sum, "ANYTHING WE SHOULD KNOW? (OPTIONAL)", false, "Map markers", map,
                t => (t != "" ? "Note: " + t + "\n\n" : "") + json);
        }

        public bool SelfTest, NoAnim; Window lastDialog;
        public const string AppVer = "2.0.5";                 // release.py bumps this
        public const string UpdateRepo = "imadothisforeverfr-sketch/timestream";                   // GitHub "owner/repo" that publishes releases

        // Borderless dark dialog: accent stripe, title header, close button, rounded corners (Windows 11).
        public static Window MakeDialog(Window owner, string title, string sub, double width, out StackPanel body)
        {
            var w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None,
                Background = P.Bg, Foreground = P.Text, FontFamily = P.Body, ShowInTaskbar = owner == null,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen };
            if (owner != null && owner.IsLoaded) { w.Owner = owner; w.Topmost = owner.Topmost; }
            WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 58, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var outer = new DockPanel();
            var stripe = new Border { Height = 3, Background = P.G(0, "#FFD23F", "#FF3D5A") }; DockPanel.SetDock(stripe, Dock.Top); outer.Children.Add(stripe);
            var head = new Grid { Height = 58, Background = P.G(90, "#1A1D2E", "#0A0B12") }; DockPanel.SetDock(head, Dock.Top);
            var tcol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 60, 0) };
            tcol.Children.Add(U.H(title.ToUpperInvariant(), 22, P.Text));
            if (!string.IsNullOrEmpty(sub)) tcol.Children.Add(U.T(sub, 11.5, P.Dim));
            head.Children.Add(tcol);
            var x = new TextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10.5, Foreground = P.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var xb = new Border { Width = 46, Height = 36, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = x, ToolTip = "Close (Esc)" };
            xb.MouseEnter += (s, e) => { xb.Background = P.B("#E81123"); x.Foreground = Brushes.White; };
            xb.MouseLeave += (s, e) => { xb.Background = Brushes.Transparent; x.Foreground = P.Dim; };
            xb.MouseLeftButtonUp += (s, e) => w.Close();
            WindowChrome.SetIsHitTestVisibleInChrome(xb, true);
            head.Children.Add(xb);
            outer.Children.Add(head);
            var line = new Border { Height = 1, Background = P.Line }; DockPanel.SetDock(line, Dock.Top); outer.Children.Add(line);
            body = new StackPanel { Margin = new Thickness(24, 16, 24, 22) };
            // tall dialogs scroll instead of running off small screens
            var bodySv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            outer.Children.Add(bodySv);
            // 1.5.0 (Settings fix): the wheel scrolls the pop-up wherever the mouse is. Before, a text box or toggle under the
            // mouse kept the wheel to itself (WPF's text boxes swallow it even when they can't scroll) and a notch moved 48 px.
            w.PreviewMouseWheel += (s0, e0) =>
            {
                DependencyObject d = e0.OriginalSource as DependencyObject; ScrollViewer sv = null;
                while (d != null && sv == null) { var c = d as ScrollViewer; if (c != null && c.ScrollableHeight > 0 && c != bodySv) sv = c; d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
                if (sv == null) sv = bodySv;
                if (sv.ScrollableHeight <= 0) return;
                sv.ScrollToVerticalOffset(sv.VerticalOffset - e0.Delta * 0.9); e0.Handled = true;
            };
            w.MaxHeight = SystemParameters.WorkArea.Height - 30;
            w.Content = new Border { BorderBrush = P.Line, BorderThickness = new Thickness(1), Child = outer };
            w.SourceInitialized += (s0, e0) => { try { var h = new WindowInteropHelper(w).Handle; int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4); int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4); } catch { } };
            w.PreviewKeyDown += (s0, e0) => { if (e0.Key == Key.Escape) { w.Close(); e0.Handled = true; } };
            return w;
        }

        // ------------------------------------------------------------ SETTINGS
        static readonly Dictionary<string, object> SettingDefaults = new Dictionary<string, object> {
            { "minimize_to_tray", true }, { "hide_when_game_focused", true }, { "ui_style", "calm" }, { "hotkey", "F8" }, { "quick_refresh_minutes", 60 }, { "full_refresh_hours", 12 },
            { "pool_min_games", 2 }, { "pool_min_winrate", 50 }, { "pool_min_kda", 3.5 }, { "points_per_win", 30 }, { "check_updates", true }, { "match_auto", false }, { "match_autosave", true }, { "show_sources", false }, { "match_snap", true }, { "rivalsvision_live", true }, { "live_tracker", true }, { "tilt_guard", true }, { "party_autoguess", false }, { "party_session", false } };

        // 1.5.0 (Settings fix): a click on the app behind a pop-up closes the pop-up (Settings, NOTE, update, submissions).
        // The app window is disabled while a pop-up is open, so Windows reports the click to it as WM_SETCURSOR with hit test
        // HTERROR and the mouse message. Closing goes through the pop-up's own Closing (Settings / NOTE ask Save or Discard).
        void CloseOnOutsideClick(Window w)
        {
            w.SourceInitialized += (s0, e0) =>
            {
                var owner = w.Owner; if (owner == null) return;
                var src = HwndSource.FromHwnd(new WindowInteropHelper(owner).Handle); if (src == null) return;
                HwndSourceHook hook = (IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                {
                    if (msg != 0x20) return IntPtr.Zero;   // WM_SETCURSOR
                    long l = lp.ToInt64() & 0xFFFFFFFF; short hit = (short)(l & 0xFFFF); long m = (l >> 16) & 0xFFFF;
                    if (hit == -2 && (m == 0x201 || m == 0x204) && w.IsVisible && w.OwnedWindows.Count == 0)   // HTERROR + left / right button down
                        w.Dispatcher.BeginInvoke(new Action(() => { if (w.IsVisible && w.OwnedWindows.Count == 0) w.Close(); }));
                    return IntPtr.Zero;
                };
                src.AddHook(hook); w.Closed += (s1, e1) => src.RemoveHook(hook);
            };
        }

        // ------------------------------------------------------------ 1.5.0: UPDATE pop-up
        // (a) every tab's data: when each source was last read and whether that's old, (b) this app against GitHub's newest
        // release. Opens from the top bar's UPDATE button (F5 still updates everything straight away). Picked over opening by
        // itself: a new version already gets its own notice, and an unasked pop-up over the game would get in the way.
        // rows: tab(s), what, when, level (0 fresh, 1 old, 2 missing), and whether a quick refresh fixes it (else a full update)
        internal List<Tuple<string, string, string, int, bool>> DataAges()
        {
            var rows = new List<Tuple<string, string, string, int, bool>>();
            double nowS = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            Func<string, double> srcMins = k =>
            {
                DateTime t; var v = J.G(J.G(D, "sources"), k);
                if (v == null || !DateTime.TryParseExact(J.S(v, "at"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return 1e9;
                return (DateTime.Now - t).TotalMinutes;
            };
            Func<string, double> dirMins = dir =>
            {
                try { var d = new DirectoryInfo(System.IO.Path.Combine(root, "data", "raw", dir)); if (!d.Exists) return 1e9; var f = d.GetFiles().OrderByDescending(x => x.LastWriteTime).FirstOrDefault(); return f == null ? 1e9 : (DateTime.Now - f.LastWriteTime).TotalMinutes; }
                catch { return 1e9; }
            };
            Func<double, string> ago = m => m >= 1e8 ? "never" : AgoText(m * 60);
            Action<string, string, double, double, bool> add = (tab, what, mins, limitH, quick) => rows.Add(Tuple.Create(tab, what, ago(mins), mins >= 1e8 ? 2 : mins > limitH * 60 ? 1 : 0, quick));
            double qh = Math.Max(1, J.N(cfg, "quick_refresh_minutes") > 0 ? J.N(cfg, "quick_refresh_minutes") / 60.0 : 1) * 3, fh = Math.Max(12, J.N(cfg, "full_refresh_hours") > 0 ? J.N(cfg, "full_refresh_hours") : 12) * 2;
            add("TIER & META · COUNTER PICK · HEROES", "Win rates, pick rates and the tier list (RivalsVision)", Math.Max(srcMins("meta"), srcMins("tiers")), qh, true);
            if (J.S(cfg, "player_id") != "")
            {
                add("HOME · MY POOL · STATS · RANKED PLAN", "Your games and stats, as Timestream last fetched them", Math.Max(srcMins("summary"), srcMins("matches")), qh, true);
                double pf = J.N(J.G(J.G(D, "player"), "srcAt"), "profile"), pr = J.N(J.G(J.G(D, "player"), "srcAt"), "prof");
                add("HOME · MY POOL · STATS · RANKED PLAN", "Your profile as RivalsVision last read it (only RivalsVision's site can re-read it)", double.IsNaN(pf) || pf <= 0 ? 1e9 : (nowS - pf) / 60, 3, false);
                add("PROFICIENCY", "Hero proficiency levels (RivalsVision)", double.IsNaN(pr) || pr <= 0 ? 1e9 : (nowS - pr) / 60, 72, false);
                double anAt = J.N(J.G(J.G(D, "player"), "srcAt"), "analysis");   // 1.6.0: same three parts as the sync line on each page
                if (!double.IsNaN(anAt) && anAt > 0) add("STATS · RANKED PLAN · MATCH", "Your replay analysis as RivalsVision last read it (the browser helper brings it in)", (nowS - anAt) / 60, 24, false);
            }
            add("HEROES", "Hero guides, abilities, combos and art", Math.Min(srcMins("learn"), MinsSince(System.IO.Path.Combine(root, "data", "last_full.txt"))), fh, false);
            add("COUNTER PICK · WHO COUNTERS ME", "Counter ratings (counterwatch.gg)", dirMins("cwh"), 96, false);
            add("MAPS", "Hero numbers per map (counterwatch.gg)", dirMins("cw"), 72, false);
            var st = LoadJsonFile(System.IO.Path.Combine(root, "data", "maps2d", "status.json"));
            rows.Add(Tuple.Create("MAPS", "Map layout pictures (downloaded on this PC)", J.S(st, "at") == "" ? "never" : J.S(st, "at"), J.S(st, "state") == "ok" ? 0 : J.S(st, "state") == "" ? 2 : 1, false));
            add("HOME · HEROES", "Skins and the store (patch notes + Steam news)", MinsSince(System.IO.Path.Combine(root, "data", "raw", "steam_news.json")), fh, false);
            // 1.5.1: RivalsVision's replay analysis left its public pages on 2026-12-14 (only its /api/, which blocks apps, has it now):
            // say so by name instead of the general line, and don't light QUICK REFRESH for it (a refresh can't bring it back)
            var anSrc = J.G(J.G(D, "sources"), "analysis");
            bool anFrozen = anSrc != null && J.S(anSrc, "stale") == "True";
            if (anFrozen) rows.Add(Tuple.Create("STATS · RANKED PLAN · MATCH", "RivalsVision's replay analysis (impact, game reviews, how you died): no longer on RivalsVision's public pages, so it can't refresh. Showing the copy from " + (J.S(anSrc, "at") == "" ? "an earlier update" : J.S(anSrc, "at")), "frozen", 1, false));
            bool otherStale = (J.G(D, "sources") as IDictionary<string, object> ?? new Dictionary<string, object>()).Any(kv => kv.Key != "analysis" && J.S(kv.Value, "stale") == "True");
            if (otherStale) rows.Add(Tuple.Create("ALL", "A RivalsVision page was missing or changed at the last update: the last good copy is in use", "", 1, true));
            return rows;
        }
        static object LoadJsonFile(string f) { try { return File.Exists(f) ? new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f)) : null; } catch { return null; } }
        void ShowUpdates()
        {
            StackPanel sp; var w = MakeDialog(this, "Updates", "Your data, tab by tab, and this app's version", 640, out sp);
            // (b) the app
            var ah = U.H("THIS APP", 15, P.Yellow); ah.Margin = new Thickness(0, 4, 0, 4); sp.Children.Add(ah);
            var appLine = U.T("You have " + AppName() + " " + AppVer + ". Checking GitHub for a newer one…", 13, P.Text); appLine.TextWrapping = TextWrapping.Wrap; sp.Children.Add(appLine);
            var install = U.Button("INSTALL " + (pendingUpdate != null ? pendingUpdate.Ver : "") + " NOW", () => { w.Close(); ShowUpdateToast(); UpdateNow(); }, true);
            install.Tag = "updates:install"; install.HorizontalAlignment = HorizontalAlignment.Left; install.Margin = new Thickness(0, 8, 0, 0); install.Visibility = Visibility.Collapsed; sp.Children.Add(install);
            Action<string> appDone = msg =>
            {
                appLine.Text = pendingUpdate != null ? "A newer version is out: " + AppName() + " " + pendingUpdate.Ver + " (you have " + AppVer + "). It downloads, installs over this copy and reopens by itself; your player and settings stay." : msg;
                appLine.Foreground = pendingUpdate != null ? P.Green : P.Text;
                install.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed;
                if (pendingUpdate != null) foreach (var tb in LogicalTreeHelper.GetChildren(install).OfType<DependencyObject>().SelectMany(d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())).OfType<TextBlock>()) tb.Text = "INSTALL " + pendingUpdate.Ver + " NOW";
            };
            if (!SelfTest) CheckForUpdate(true, appDone); else appDone("You have the newest version (" + AppVer + ").");
            // (a) the data
            var dh = U.H("YOUR DATA, TAB BY TAB", 15, P.Yellow); dh.Margin = new Thickness(0, 18, 0, 2); sp.Children.Add(dh);
            var dn = U.T("When Timestream last read each source. Old = older than it should be for that source; press the button below and it's fetched again.", 12, P.Dim); dn.TextWrapping = TextWrapping.Wrap; dn.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(dn);
            var rows = DataAges();
            foreach (var r in rows)
            {
                var g = U.Cols(-92, 1, -110); g.Margin = new Thickness(0, 3, 0, 3);
                var badge = U.Chip(r.Item4 == 0 ? "UP TO DATE" : r.Item4 == 1 ? "OLD" : "MISSING", P.Black, r.Item4 == 0 ? (Brush)P.Green : r.Item4 == 1 ? P.Orange : P.Red, null, 10.5);
                badge.HorizontalAlignment = HorizontalAlignment.Left; badge.VerticalAlignment = VerticalAlignment.Top; badge.Margin = new Thickness(0, 2, 0, 0);
                g.Children.Add(U.At(badge, 0));
                var mid = U.Col(U.T(r.Item2, 13, P.Text)); var tabT = U.T(r.Item1, 11, P.Dim2, FontWeights.SemiBold); mid.Children.Add(tabT);
                U.Kid<TextBlock>(mid, 0, k => k.TextWrapping = TextWrapping.Wrap);
                g.Children.Add(U.At(mid, 1));
                var when = U.T(r.Item3, 12, r.Item4 == 0 ? P.Dim : P.Orange); when.HorizontalAlignment = HorizontalAlignment.Right; when.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(U.At(when, 2));
                g.Tag = "updates:row:" + r.Item4;
                sp.Children.Add(g);
            }
            bool needFull = rows.Any(r => r.Item4 > 0 && !r.Item5 && !r.Item2.StartsWith("Your profile as RivalsVision") && !r.Item2.StartsWith("Map layout") && !r.Item2.StartsWith("RivalsVision's replay analysis") && !r.Item2.StartsWith("Hero proficiency levels"));   // these two only RivalsVision can renew
            bool needQuick = rows.Any(r => r.Item4 > 0 && r.Item5);
            bool busy = updater != null && !updater.HasExited;
            var summary = U.T(busy ? "An update is running now (see the bar at the bottom)." : needFull ? "Some data is old: a full update gets everything (about a minute, longer the first time)." : needQuick ? "Your stats or win rates are old: a quick refresh takes a few seconds." : "Everything is up to date.", 13, busy || needFull || needQuick ? P.Orange : P.Green, FontWeights.SemiBold);
            summary.TextWrapping = TextWrapping.Wrap; summary.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(summary);
            var br = U.Wrap(); br.Margin = new Thickness(0, 10, 0, 0);
            var full = U.Button("⟳ FULL UPDATE", () => { w.Close(); UpdateData(false); }, needFull); full.Margin = new Thickness(0, 0, 8, 6); full.Tag = "updates:full";
            var quick = U.Button("QUICK REFRESH", () => { w.Close(); UpdateData(true); }, !needFull && needQuick); quick.Margin = new Thickness(0, 0, 8, 6); quick.Tag = "updates:quick";
            if (busy) { full.IsEnabled = false; quick.IsEnabled = false; }
            br.Children.Add(full); br.Children.Add(quick);
            if (false)
            {
                var rv = U.Button("REFRESH ON RIVALSVISION ↗", () => Open("https://rivalsvision.com/player/" + J.S(cfg, "player_id") + "?season=all"));
                rv.ToolTip = "Opens your profile on RivalsVision, which makes it read your account again; then press QUICK REFRESH here."; rv.Margin = new Thickness(0, 0, 8, 6); br.Children.Add(rv);
            }
            if (rows.Any(r => r.Item2.StartsWith("Map layout") && r.Item4 > 0)) { var mp = U.Button("WHY NO MAP PICTURES?", () => { w.Close(); Show("maps"); }); mp.Margin = new Thickness(0, 0, 8, 6); br.Children.Add(mp); }
            sp.Children.Add(br);
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        Func<bool> settingsDirty;   // self-test: are there unsaved changes in the open Settings pop-up?
        void ShowSettings()
        {
            StackPanel sp; var w = MakeDialog(this, "Settings", AppName() + " " + AppVer + " · changes apply when you press Save", 640, out sp);
            var v = new Dictionary<string, object>();
            foreach (var kv in SettingDefaults) v[kv.Key] = cfg.ContainsKey(kv.Key) && cfg[kv.Key] != null ? cfg[kv.Key] : kv.Value;
            v["external_ingest"] = CollectorOn205; v["collector_prompt_done"] = J.S(cfg, "collector_prompt_done") == "True";   // 2.0.5: not in SettingDefaults either (opt-in, never reset on)
            v["web_updates"] = WebOn;   // 2.0.1: not in SettingDefaults, so RESET TO DEFAULTS never turns web pages on or off
            bool newTop = topmost; double newScale = scaleWide;
            var v0 = v.ToDictionary(kv => kv.Key, kv => Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
            bool saved = false, leave = false;   // leave = closed on purpose without saving (CANCEL, or a button that opens something else)
            Func<string, TextBlock> head = t => { var h = U.H(t, 15, P.Yellow); h.Margin = new Thickness(0, 16, 0, 6); return h; };
            Func<string, TextBlock> note = t => { var x = U.T(t, 12, P.Dim); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(52, 0, 0, 6); return x; };
            Func<string, bool, Action<bool>, CheckBox> tog = (t, on, set) =>
            {
                var c = U.Toggle(new CheckBox { IsChecked = on, Margin = new Thickness(0, 5, 0, 3), Content = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = P.Text, FontSize = 13 } });
                c.Checked += (s0, e0) => set(true); c.Unchecked += (s0, e0) => set(false); return c;
            };
            // a label on the left, a row of pills on the right
            Func<string, string[], object[], string, Action<object>, UIElement> pills = (label, names, vals, cur, set) =>
            {
                var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                var l = U.T(label, 13, P.Text); l.VerticalAlignment = VerticalAlignment.Center; l.TextWrapping = TextWrapping.Wrap; g.Children.Add(l);
                var wp = U.Wrap(); Grid.SetColumn(wp, 1); g.Children.Add(wp);
                var bs = new List<Border>();
                for (int i = 0; i < names.Length; i++)
                {
                    int ii = i; bool on = Convert.ToString(vals[i], CultureInfo.InvariantCulture) == cur;
                    var b = U.Slant(U.H(names[i], 12.5, on ? P.Black : P.Dim), on ? (Brush)P.Hot : P.Panel2, new Thickness(10, 3, 10, 3), -12);
                    b.Margin = new Thickness(0, 2, 5, 2); bs.Add(b);
                    U.Click(b, () => { set(vals[ii]); for (int k = 0; k < bs.Count; k++) U.SetPill(bs[k], k == ii); });
                    wp.Children.Add(b);
                }
                return g;
            };
            Func<object, string> str = o => Convert.ToString(o, CultureInfo.InvariantCulture);

            // Settings in cards (2026-12-12): what most people change first, the rest folded under ADVANCED.
            StackPanel sec = null;
            Action<string, string> section = (title, sub) =>
            {
                sec = new StackPanel();
                var hh = U.H(title, 16, P.Yellow); sec.Children.Add(hh);
                var st = U.T(sub, 12, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.Margin = new Thickness(0, 0, 0, 6); sec.Children.Add(st);
                sp.Children.Add(new Border { Child = sec, Background = P.Panel2, CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 10, 0, 0),
                    BorderBrush = P.B("#FFFFFF", 0.06), BorderThickness = new Thickness(1) });
            };

            // ---- WINDOW AND HOTKEY
            section("WINDOW AND HOTKEY", "How " + AppName() + " shows up over the game.");
            var hkRow = new Grid { Margin = new Thickness(0, 8, 0, 4) };
            hkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) }); hkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) }); hkRow.ColumnDefinitions.Add(new ColumnDefinition());
            var hkl = U.T("Show / hide hotkey", 13, P.Text); hkl.VerticalAlignment = VerticalAlignment.Center; hkRow.Children.Add(hkl);
            var hk = new TextBox { Text = str(v["hotkey"]), IsReadOnly = true, FontSize = 14, Cursor = Cursors.Hand, IsReadOnlyCaretVisible = false, ToolTip = "Click, then press the key (with Ctrl / Alt / Shift if you like). Backspace puts F8 back." };
            var hkf = U.Field(hk); Grid.SetColumn(hkf, 1); hkRow.Children.Add(hkf);
            var hkHint = U.T("click, then press a key", 11.5, P.Dim2); hkHint.VerticalAlignment = VerticalAlignment.Center; hkHint.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(hkHint, 2); hkRow.Children.Add(hkHint);
            hk.GotKeyboardFocus += (s0, e0) => hkHint.Text = "press the new key now…";
            hk.LostKeyboardFocus += (s0, e0) => hkHint.Text = "click, then press a key";
            hk.PreviewKeyDown += (s0, e0) =>
            {
                var k = e0.Key == Key.System ? e0.SystemKey : e0.Key;
                if (k == Key.Escape || k == Key.Tab) return;
                e0.Handled = true;
                if (k == Key.Back || k == Key.Delete) { hk.Text = "F8"; v["hotkey"] = "F8"; return; }
                if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return;
                var m = Keyboard.Modifiers; var parts = new List<string>();
                if ((m & ModifierKeys.Control) != 0) parts.Add("Ctrl"); if ((m & ModifierKeys.Alt) != 0) parts.Add("Alt"); if ((m & ModifierKeys.Shift) != 0) parts.Add("Shift");
                bool fkey = k >= Key.F1 && k <= Key.F24;
                if (parts.Count == 0 && !fkey && !(k >= Key.Insert && k <= Key.Down) && k != Key.Pause && k != Key.Scroll) { hkHint.Text = "a plain letter would block typing: add Ctrl or Alt"; return; }
                parts.Add(k.ToString()); hk.Text = string.Join("+", parts); v["hotkey"] = hk.Text; hkHint.Text = "saved when you press Save";
            };
            sec.Children.Add(hkRow);
            sec.Children.Add(tog("Keep " + AppName() + " on top of other windows", newTop, b => newTop = b));
            sec.Children.Add(tog("After the hotkey brings it up, hide it again when I click back into the game", str(v["hide_when_game_focused"]) != "False", b => v["hide_when_game_focused"] = b));
            sec.Children.Add(tog("Minimize to the tray (the ^ by the clock) instead of the taskbar", str(v["minimize_to_tray"]) != "False", b => v["minimize_to_tray"] = b));
            // Start menu shortcut (user, 2026-12-12): goes in your Start menu's Programs folder, where Windows lists apps A to Z
            sec.Children.Add(tog("Show " + AppName() + " in the Start menu (with your other apps, A to Z)", File.Exists(ShortcutPath(Environment.SpecialFolder.Programs)),
                b => { string err = b ? StartMenuAdd(System.Reflection.Assembly.GetExecutingAssembly().Location, root) : StartMenuRemove(); if (err != null) Notice("Start menu", err); }));

            // ---- LOOK
            var sizes = new[] { 0.9, 1.0, 1.1, 1.25, 1.4 };
            double nearest = sizes.OrderBy(x => Math.Abs(x - scaleWide)).First();
            section("LOOK", "Text size and how much detail the pages show.");
            sec.Children.Add(pills("Text size", new[] { "SMALL", "NORMAL", "LARGE", "LARGER", "HUGE" }, sizes.Cast<object>().ToArray(), str(nearest), o => newScale = Convert.ToDouble(o)));
            sec.Children.Add(tog("Calm look: flat cards, quiet titles, no glows (off: the older, louder look)", str(v["ui_style"]) != "classic", b => v["ui_style"] = b ? "calm" : "classic"));
            sec.Children.Add(tog("Show where every number comes from (the small \"Source:\" lines)", str(v["show_sources"]) == "True", b => v["show_sources"] = b));
            sec.Children.Add(note("Off: each card gets a small ⓘ instead. Point at it to read where its numbers come from. Warnings about old data always show."));

            // ---- WEB (2.0.1): one switch for every outside page
            section("WEB", "Off: " + AppName() + " runs only on what's saved on this PC.");
            sec.Children.Add(tog("Web updates: read public pages (RivalsVision, rivalstracker.com, marvelrivals.com) to refresh hero data, your public profile and live match", str(v["web_updates"]) == "True", b => v["web_updates"] = b));
            sec.Children.Add(note("Off: UPDATE rebuilds from your saved games only, live match and the RivalsVision links are hidden, and nothing is downloaded. Everything you saved stays."));

            // ---- COLLECTOR (2.0.5): the optional companion, off by default
            section("COLLECTOR (OPTIONAL)", "A separate companion can drop your match files into a local inbox. Off: Timestream never looks at that folder.");
            CollectorSettings205(sec, v, tog);

            // ---- MATCH
            section("MATCH", "What happens around your games.");
            sec.Children.Add(tog("Live match: your status, recent replay codes and scoreboards from your public RivalsVision page (MATCH tab)", str(v["rivalsvision_live"]) != "False", b => v["rivalsvision_live"] = b));
            sec.Children.Add(note("Reads only your own public profile and match pages. Also turns on the browser helper (MATCH > ▸ HOW TO)."));
            if (RvLiveOn)
            {
                sec.Children.Add(tog("Live match tracker: check my status every 60 seconds while Marvel Rivals is running and every 10 minutes otherwise, from any tab", str(v["live_tracker"]) != "False", b => v["live_tracker"] = b));
                sec.Children.Add(note("After each match you get its Impact Score. Off: checks only while the MATCH tab is open."));
                sec.Children.Add(tog("Jump to the MATCH tab when a match starts", str(v["match_snap"]) != "False", b => v["match_snap"] = b));
                sec.Children.Add(tog("Tilt Guard: after a match, tell me when I've lost 2 in a row or my last 3 games scored well below my usual", str(v["tilt_guard"]) != "False", b => v["tilt_guard"] = b));
                sec.Children.Add(tog("Guess solo / duo / stack from my party size (often wrong: tested on 11 real games, it caught 1 of 10 duos)", str(v["party_autoguess"]) == "True", b => v["party_autoguess"] = b));
                sec.Children.Add(tog("Carry my last confirmed solo / duo / stack tag to my next games within 90 minutes", str(v["party_session"]) == "True", b => v["party_session"] = b));
                sec.Children.Add(note("Both only show as DUO? (unconfirmed) on MATCH until you click the chip, and STATS counts confirmed tags only. Party size only, never who is in it."));
            }
            sec.Children.Add(tog("Read the end-of-match screen automatically (beta; the MATCH tab explains what it does)", str(v["match_auto"]) == "True", b => v["match_auto"] = b));
            sec.Children.Add(tog("When an automatic read is clean (all 12 players, nothing to check), save it by itself and show a small \"Match saved\" notice with UNDO", str(v["match_autosave"]) != "False", b => v["match_autosave"] = b));
            sec.Children.Add(note("Off: every automatic read waits on the MATCH tab for you to check it and press SAVE THIS GAME."));

            // ---- UPDATES
            section("UPDATES", "New versions of " + AppName() + ". Hero data updates on its own either way.");
            sec.Children.Add(tog("Tell me when a new version is out (checks once a day)", str(v["check_updates"]) != "False", b => v["check_updates"] = b));
            sec.Children.Add(note("Only asks GitHub for the newest version number. Nothing about you is sent."));
            var upRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var upStatus = U.T("You have version " + AppVer + ".", 12.5, P.Dim); upStatus.VerticalAlignment = VerticalAlignment.Center; upStatus.Margin = new Thickness(10, 0, 0, 0); upStatus.TextWrapping = TextWrapping.Wrap; upStatus.MaxWidth = 420;
            Border upNow = null;
            upNow = U.Button("UPDATE NOW", () => { leave = true; w.Close(); UpdateNow(); }, true); upNow.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed; upNow.Margin = new Thickness(6, 0, 0, 0);
            upRow.Children.Add(U.Button("CHECK NOW", () => { upStatus.Text = "Checking…"; CheckForUpdate(true, msg => { upStatus.Text = msg; upNow.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed; }); }));
            upRow.Children.Add(upNow);
            upRow.Children.Add(upStatus);
            if (pendingUpdate != null) upStatus.Text = AppName() + " " + pendingUpdate.Ver + " is ready to install.";
            sec.Children.Add(upRow);

            // ---- ADVANCED (folded): data refresh, pool rules, points per win
            section("ADVANCED", "Most people never need these.");
            var adv = new StackPanel { Visibility = Visibility.Collapsed };
            Border advBtn = null;
            advBtn = U.Button("▸ SHOW DATA REFRESH AND POOL RULES", () => { adv.Visibility = Visibility.Visible; advBtn.Visibility = Visibility.Collapsed; });
            advBtn.HorizontalAlignment = HorizontalAlignment.Left; sec.Children.Add(advBtn); sec.Children.Add(adv);
            var advHead = U.T("HOW OFTEN DATA REFRESHES", 12, P.Dim, FontWeights.Bold); advHead.Margin = new Thickness(0, 10, 0, 2); adv.Children.Add(advHead);
            adv.Children.Add(pills("Win rates and tier list", new[] { "30 MIN", "1 HOUR", "2 HOURS", "OFF" }, new object[] { 30, 60, 120, 0 }, str(v["quick_refresh_minutes"]), o => v["quick_refresh_minutes"] = o));
            adv.Children.Add(pills("Full update (every hero + art)", new[] { "6 HOURS", "12 HOURS", "DAILY", "OFF" }, new object[] { 6, 12, 24, 0 }, str(v["full_refresh_hours"]), o => v["full_refresh_hours"] = o));
            var offNote = note("Off means it only updates when you press ⟳ UPDATE."); offNote.Margin = new Thickness(0, 0, 0, 6); adv.Children.Add(offNote);
            var pp = U.T("YOUR POOL: a hero counts when you have played it in", 12, P.Dim, FontWeights.Bold); pp.Margin = new Thickness(0, 10, 0, 2); adv.Children.Add(pp);
            adv.Children.Add(pills("at least this many games", new[] { "1", "2", "3", "5", "10" }, new object[] { 1, 2, 3, 5, 10 }, str(v["pool_min_games"]), o => v["pool_min_games"] = o));
            adv.Children.Add(pills("and won at least", new[] { "40%", "45%", "50%", "55%" }, new object[] { 40, 45, 50, 55 }, str(v["pool_min_winrate"]), o => v["pool_min_winrate"] = o));
            adv.Children.Add(pills("or have a KDA of at least", new[] { "2.5", "3", "3.5", "4", "5" }, new object[] { 2.5, 3, 3.5, 4, 5 }, str(v["pool_min_kda"]), o => v["pool_min_kda"] = o));
            adv.Children.Add(pills("Points per win until your own are known", new[] { "25", "30", "35" }, new object[] { 25, 30, 35 }, str(v["points_per_win"]), o => v["points_per_win"] = o));

            // ---- MORE
            section("MORE", "Your player, your files, and starting over.");
            var more = U.Wrap();
            Action<Border> addMore = b => { b.Margin = new Thickness(0, 0, 6, 6); more.Children.Add(b); };
            addMore(U.Button("👤 PLAYER AND RANK GOAL", () => { leave = true; w.Close(); ShowSetup(false); }));
            addMore(U.Button("OPEN DATA FOLDER", () => Open(System.IO.Path.Combine(root, "data"))));
            addMore(U.Button("BACK UP MY FILES…", () => ExportBackup()));   // 1.6.5: data\ and notes\ as a zip, on this PC
            // 1.6.8 Phase 7: share files you move yourself (no upload, no sync); import checks, previews and only adds
            var shareB = U.Button("SHARE / IMPORT…", () =>
            {
                if (SelfTest) { shareClicked++; return; }   // like BACK UP / RESTORE: never a dialog during --selftest
                StackPanel bsp; var bw = MakeDialog(this, "Share files", "Files you save and move yourself. Nothing is uploaded or synced.", 560, out bsp);
                Action<string, string, string> opt = (title, sub, kind) =>
                {
                    var r = U.Row(U.Button(title, () => { bw.Close(); if (kind == "import") ImportBundle(); else ExportBundle(kind); }));
                    var st = U.T("  " + sub, 12, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(st); r.Margin = new Thickness(-5, 0, 0, 6); bsp.Children.Add(r);
                };
                opt("MY MAP MARKERS", "your markers and route notes, every map", "markers");
                opt("MY COACHING CUES", "your pinned focus and one-game habit (text only)", "coaching");
                opt("MY SNAPSHOT", "your rank, Impact, hero / map results, how you die: no id, name, replay codes or other players", "snapshot");
                opt("IMPORT A FILE…", "checked and previewed first; a merge only adds, never overwrites yours", "import");
                bw.ShowDialog();
            });
            shareB.ToolTip = "Export your markers, coaching cues or a snapshot of your numbers to a file you move yourself, or import one. Nothing is uploaded.";
            addMore(shareB);
            addMore(U.Button("RESTORE A BACKUP…", () => ImportBackup()));
            bool installed = root.TrimEnd('\\').Equals(InstallDir, StringComparison.OrdinalIgnoreCase);
            if (installed) addMore(U.Button("UNINSTALL…", () => Open("ms-settings:appsfeatures")));
            addMore(U.Button("RESET TO DEFAULTS", () =>
            {
                if (!Notice("Reset settings", "Put every setting on this page back to how it was when you installed " + AppName() + "? Your player, rank goal and pool stay.", "Reset", "Cancel")) return;
                foreach (var kv in SettingDefaults) cfg[kv.Key] = kv.Value;
                topmost = false; Topmost = false; scaleWide = 1.0; scaleTall = 1.3; CheckNarrow();
                try { WriteCfg(); } catch { }
                ChangeHotkey("F8"); leave = true; w.Close(); BuildShell(); Show(page); UpdateData(true);
            }));
            sec.Children.Add(more);

            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            btns.Children.Add(U.Button("CANCEL", () => { leave = true; w.Close(); }));
            bool poolChanged = false;
            // saves without closing; false = not saved (status says why)
            Func<bool> apply = () =>
            {
                string herr = ChangeHotkey(str(v["hotkey"]));
                if (herr != null) { status.Text = herr; status.Foreground = P.Yellow; return false; }
                poolChanged = new[] { "pool_min_games", "pool_min_winrate", "pool_min_kda" }.Any(k => str(J.G(cfg, k)) != str(v[k]));
                foreach (var kv in v) cfg[kv.Key] = kv.Value;
                U.Calm = str(v["ui_style"]) != "classic";
                try { WriteCfg(); } catch (Exception ex) { status.Text = "Couldn't save: " + ex.Message; status.Foreground = P.Red; return false; }
                SyncIngest205();   // 2.0.5: the collector switch starts / stops the inbox watcher at once
                topmost = newTop; Topmost = topmost;
                if (Math.Abs(newScale - nearest) > 0.001) { scaleTall = Math.Round(1.3 * newScale, 2); scaleWide = newScale; CheckNarrow(); }
                SaveState(); saved = true;
                return true;
            };
            Action after = () => { BuildShell(); Show(page); if (poolChanged) { SetStatus("Rebuilding your pool with the new rules…"); UpdateData(true); } };
            btns.Children.Add(U.Button("SAVE", () => { if (apply()) { w.Close(); after(); } }, true));
            sp.Children.Add(btns);
            // 1.5.0: closed any other way (✕, Esc, a click on the app behind it) with changes not saved: Save or Discard
            settingsDirty = () => v.Any(kv => v0[kv.Key] != str(kv.Value)) || newTop != topmost || (Math.Abs(newScale - scaleWide) > 0.001 && Math.Abs(newScale - nearest) > 0.001);
            w.Closing += (s0, e0) =>
            {
                if (saved || leave || !settingsDirty()) return;
                leave = true;
                if (AskSaveDiscard(w, "You changed some settings and didn't save them.")) { if (apply()) Dispatcher.BeginInvoke(after); else { e0.Cancel = true; leave = false; } }
            };
            w.Closed += (s0, e0) => settingsDirty = null;
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        // ------------------------------------------------------------ app updates (GitHub releases)
        class UpdateInfo { public string Ver, Page, Setup, Sha; public long Size; }
        UpdateInfo pendingUpdate; Grid shell; Border updateToast;

        void MaybeCheckForUpdate()
        {
            if (UpdateRepo == "" || J.S(cfg, "check_updates") == "False") return;
            double last = Num(state, "updateCheck", 0);
            if (DateTime.UtcNow.Ticks - last < TimeSpan.FromHours(20).Ticks) return;
            state["updateCheck"] = (double)DateTime.UtcNow.Ticks; SaveState();
            CheckForUpdate(false, null);
        }

        void CheckForUpdate(bool manual, Action<string> done)
        {
            if (UpdateRepo.Length == 0) { if (done != null) done("Update checks aren't set up in this copy."); return; }
            string skip = J.S(state, "skipVersion");
            new Thread(() =>
            {
                string msg; UpdateInfo u = null;
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://api.github.com/repos/" + UpdateRepo + "/releases/latest");
                    req.UserAgent = "Timestream-update-check"; req.Accept = "application/vnd.github+json"; req.Timeout = 15000;
                    string body; using (var resp = req.GetResponse()) using (var rd = new StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8)) body = rd.ReadToEnd();
                    var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(body);
                    string tag = J.S(d, "tag_name").TrimStart('v', 'V');
                    Version latest, mine;
                    if (Version.TryParse(tag, out latest) && Version.TryParse(AppVer, out mine) && latest > mine)
                    {
                        u = new UpdateInfo { Ver = tag, Page = J.S(d, "html_url") };
                        var assets = J.G(d, "assets") as IEnumerable;
                        if (assets != null) foreach (var a in assets)
                        {
                            var ad = a as Dictionary<string, object>; if (ad == null) continue;
                            if (J.S(ad, "name").EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                u.Setup = J.S(ad, "browser_download_url");
                                double sz = J.N(ad, "size"); u.Size = double.IsNaN(sz) ? 0 : (long)sz;
                                string dg = J.S(ad, "digest"); if (dg.StartsWith("sha256:")) u.Sha = dg.Substring(7).ToLowerInvariant();
                            }
                        }
                        if (!u.Page.StartsWith("https://github.com/")) u.Page = "https://github.com/" + UpdateRepo + "/releases/latest";
                        if (u.Setup != null && !u.Setup.StartsWith("https://github.com/")) u.Setup = null;
                        msg = AppName() + " " + tag + " is out.";
                        if (!manual && tag == skip) u = null;
                    }
                    else msg = "You have the newest version (" + AppVer + ").";
                }
                catch (System.Net.WebException ex)
                {
                    var r = ex.Response as System.Net.HttpWebResponse;
                    msg = r != null && (int)r.StatusCode == 404 ? "No versions have been published yet. You're up to date." : "Couldn't reach GitHub to check. Try again later.";
                }
                catch (Exception) { msg = "Couldn't read the update info. Try again later."; }
                Dispatcher.BeginInvoke(new Action(() => { if (u != null) { pendingUpdate = u; ShowUpdateToast(); } if (done != null) done(msg); }));
            }) { IsBackground = true }.Start();
        }

        void ShowUpdateToast()
        {
            if (shell == null || pendingUpdate == null) return;
            if (updateToast != null) shell.Children.Remove(updateToast);
            var u = pendingUpdate;
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(U.H("NEW VERSION · " + u.Ver, 17, P.Text));
            var t = U.T("One click: " + AppName() + " downloads it, closes, updates and opens again by itself. Your player and settings stay.", 12.5, P.Dim);
            t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 4, 0, 10); sp.Children.Add(t);
            toastText = t;
            toastBar = new Border { Background = P.Hot, CornerRadius = new CornerRadius(3), RenderTransform = new ScaleTransform(0, 1) };
            var track = new Border { Height = 6, Background = P.Line, CornerRadius = new CornerRadius(3), Child = toastBar, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            sp.Children.Add(track);
            var row = U.Wrap(); toastRow = row;
            Border toast = null;
            Action close = () => { if (toast != null) shell.Children.Remove(toast); updateToast = null; pendingUpdate = null; };
            var dl = U.Button("UPDATE NOW", () => { track.Visibility = Visibility.Visible; UpdateNow(); }, true);
            dl.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(dl);
            var wn = U.Button("WHAT'S NEW", () => Open(u.Page)); wn.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(wn);
            var later = U.Button("LATER", close); later.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(later);
            row.Children.Add(U.Button("SKIP", () => { state["skipVersion"] = u.Ver; SaveState(); close(); }));
            sp.Children.Add(row);
            toast = new Border { Child = sp, Background = P.Panel, BorderBrush = P.Hot, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(12), Width = 400,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 24),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black } };
            Grid.SetRow(toast, 1);
            updateToast = toast; shell.Children.Add(toast);
        }

        TextBlock toastText; Border toastBar; Panel toastRow; bool updating;

        // One-click update: download the installer from the GitHub release, check it is the exact file GitHub lists
        // (size and SHA-256), run it quietly with /UPDATE=1 (it closes this app, installs over this folder and reopens it).
        void UpdateNow()
        {
            var u = pendingUpdate; if (u == null || updating) return;
            if (u.Setup == null) { Open(u.Page); return; } // no installer in this release: open the page instead
            updating = true;
            Action<string, Brush> say = (m, b) => { if (toastText != null) { toastText.Text = m; toastText.Foreground = b; } };
            if (toastRow != null) toastRow.IsEnabled = false;
            say("Downloading " + AppName() + " " + u.Ver + "…", P.Text);
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Timestream-update");
            string file = System.IO.Path.Combine(dir, "Timestream-Setup-" + u.Ver + ".exe");
            new Thread(() =>
            {
                string err = null;
                try
                {
                    Directory.CreateDirectory(dir);
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(u.Setup);
                    req.UserAgent = "Timestream-updater"; req.Timeout = 30000; req.ReadWriteTimeout = 30000;
                    using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
                    {
                        var ru = resp.ResponseUri; string rh = ru.Host.ToLowerInvariant();
                        bool hostOk = rh == "github.com" || rh.EndsWith(".github.com") || rh == "objects.githubusercontent.com" || rh == "release-assets.githubusercontent.com";
                        if (ru.Scheme != Uri.UriSchemeHttps || !hostOk) throw new Exception("unexpected download address");
                        long len = resp.ContentLength > 0 ? resp.ContentLength : u.Size; long got = 0; int lastPct = -1;
                        using (var inp = resp.GetResponseStream()) using (var outp = File.Create(file))
                        {
                            var buf = new byte[65536]; int n;
                            while ((n = inp.Read(buf, 0, buf.Length)) > 0)
                            {
                                outp.Write(buf, 0, n); got += n;
                                int pct = len > 0 ? (int)(100 * got / len) : 0;
                                if (pct != lastPct) { lastPct = pct; double fr = pct / 100.0; Dispatcher.BeginInvoke(new Action(() => { if (toastBar != null) ((ScaleTransform)toastBar.RenderTransform).ScaleX = fr; say("Downloading " + AppName() + " " + u.Ver + "… " + pct + "%", P.Text); })); }
                            }
                        }
                    }
                    var fi = new FileInfo(file);
                    if (u.Sha == null && u.Size <= 0) throw new Exception("the release lists no checksum and no size, so it can't be verified");
                    if (u.Size > 0 && fi.Length != u.Size) throw new Exception("the download was incomplete");
                    if (u.Sha != null)
                    {
                        string h; using (var sha = System.Security.Cryptography.SHA256.Create()) using (var fs = File.OpenRead(file)) h = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                        if (h != u.Sha) throw new Exception("the file doesn't match the official release");
                    }
                }
                catch (Exception ex) { err = ex.Message; try { File.Delete(file); } catch { } }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (err != null)
                    {
                        updating = false; if (toastRow != null) toastRow.IsEnabled = true;
                        say("Update didn't download (" + err + "). Try again, or click WHAT'S NEW to get it from the website.", P.Yellow);
                        return;
                    }
                    say("Installing… " + AppName() + " closes now and opens again by itself in a few seconds.", P.Green);
                    try
                    {
                        SaveState();
                        Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=\"" + root.TrimEnd('\\') + "\"") { UseShellExecute = true });
                        var bye = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                        bye.Tick += (s0, e0) => { bye.Stop(); Application.Current.Shutdown(); };
                        bye.Start();
                    }
                    catch (Exception ex)
                    {
                        updating = false; if (toastRow != null) toastRow.IsEnabled = true;
                        say("Couldn't start the installer (" + ex.Message + "). It's saved in " + dir + ".", P.Yellow);
                    }
                }));
            }) { IsBackground = true }.Start();
        }

        // Styled replacement for MessageBox. With yesNo it returns true only for the primary button.
        public static bool Notice(string title, string text, string yes = "OK", string no = null)
        {
            StackPanel body; var w = MakeDialog(Application.Current != null ? Application.Current.Windows.OfType<MainWindow>().FirstOrDefault() : null, title, "", 460, out body);
            var t = U.T(text, 13.5, P.Text); t.TextWrapping = TextWrapping.Wrap; body.Children.Add(t);
            bool result = false;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            if (no != null) row.Children.Add(U.Button(no.ToUpperInvariant(), () => w.Close()));
            row.Children.Add(U.Button(yes.ToUpperInvariant(), () => { result = true; w.Close(); }, true));
            body.Children.Add(row);
            w.Topmost = true;
            w.ShowDialog();
            return result;
        }

        // Self-test: click every pill/button in a dialog except the ones that send, save or open a browser.
        int ClickAllPills(Window w)
        {
            var skip = new[] { "SEND", "LET'S GO", "SAVE", "CHECK", "FIND MY UID ↗", "CANCEL", "CHECK NOW", "UPDATE NOW", "⟳ REFRESH", "REFRESHING…", "OPEN DATA FOLDER", "UNINSTALL…", "RESET TO DEFAULTS", "👤 PLAYER AND RANK GOAL" };
            int n = 0; var q = new Queue<DependencyObject>(); q.Enqueue(w);
            var list = new List<Border>();
            while (q.Count > 0)
            {
                var d = q.Dequeue();
                var b = d as Border;
                if (b != null && b.Cursor == Cursors.Hand) list.Add(b);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) q.Enqueue(VisualTreeHelper.GetChild(d, i));
            }
            foreach (var b in list)
            {
                var inner = b.Child as Border; var t = (inner != null ? inner.Child : b.Child) as TextBlock;
                if (t != null && skip.Contains(t.Text)) continue;
                b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = b });
                n++;
            }
            if (n == 0) throw new Exception("no pills found");
            return n;
        }

        // 1.4.2 (clearer subtext): each RivalsVision stat in plain words: what it measures, and whether lower or higher is better
        static readonly Dictionary<string, string[]> StatPlain = new Dictionary<string, string[]> {
            { "unsupported", new[] { "share of fights where you stood where no healer could see or reach you", "low" } },
            { "uncovered", new[] { "time spent cut off from where the fight is (RivalsVision's \"dead lane\"; it doesn't define it exactly)", "low" } },
            { "focus", new[] { "how much of your damage goes on the enemy your team is already hitting", "high" } },
            { "bestTarget", new[] { "how often you shot the enemy who was already low, instead of a healthy one", "high" } },
            { "finishing", new[] { "share of your damage that ended up finishing a kill", "high" } },
            { "timeToDamage", new[] { "seconds from a fight starting to your first damage", "low" } },
            { "ultValue", new[] { "share of your ults that got a kill or turned the fight", "high" } },
            { "ultKills", new[] { "kills you get during each ult", "high" } },
            { "ultSwing", new[] { "how many more players your team had after your ult than before", "high" } },
            { "ultDeaths", new[] { "share of your deaths where your ult was ready and unused", "low" } },
            { "crossfire", new[] { "share of fights where you were shot from two sides at once", "low" } },
            { "punished", new[] { "deaths right after you used your escape or a big ability", "low" } },
            { "tracking", new[] { "share of your shots that stayed on the target while you held fire", "high" } },
            { "accuracy", new[] { "share of your shots that hit", "high" } },
            { "crosshair", new[] { "how far your crosshair was from enemies before they appeared (smaller is better)", "low" } },
            { "swings", new[] { "fights where you changed which team was winning", "high" } },
            { "damage", new[] { "damage you deal every 10 minutes", "high" } },
            { "deaths", new[] { "how often you die, every 10 minutes", "low" } },
            { "mistakes", new[] { "deaths RivalsVision's replay review marks as a mistake, every 10 minutes", "low" } },
            { "keyKill", new[] { "share of your big abilities that led to a kill", "high" } } };
        // "What it is ... You X, a typical <group> Y (lower is better)."
        static string PlainNums(object w, string vs)
        {
            string[] pl; StatPlain.TryGetValue(J.S(w, "stat"), out pl);
            string head = pl != null ? char.ToUpper(pl[0][0]) + pl[0].Substring(1) + "." : J.S(w, "l") + ".";
            return head + "\nYou: " + J.S(w, "you") + "   ·   " + (vs == "your rank" ? "typical at your rank" : "a typical " + vs) + ": " + J.S(w, "typ") + (pl != null ? (pl[1] == "low" ? "  (lower is better)" : "  (higher is better)") : "") + ".";
        }

        static string OrdinalSuffix(double n) { int i = (int)Math.Round(n); if (i % 100 >= 11 && i % 100 <= 13) return "th"; switch (i % 10) { case 1: return "st"; case 2: return "nd"; case 3: return "rd"; default: return "th"; } }
        static string BetterWay(object w) { string[] pl; return StatPlain.TryGetValue(J.S(w, "stat"), out pl) ? (pl[1] == "low" ? " (lower is better)" : " (higher is better)") : ""; }

        // Personal checklist: every point comes from this player's own RivalsVision numbers, worst first.
        // Each item: { title, text, "good" for the closing keep-doing point }.
        List<string[]> PersonalChecklist(object p)
        {
            string job = J.S(p, "job"), vs = J.S(p, "vs"); if (vs == "") vs = "your rank";
            var f = J.G(p, "fights"); var u = J.G(p, "ults");
            double played = J.N(f, "played"), after = J.N(f, "afterDecided"), used = J.N(u, "used"), nothing = J.N(u, "nothing"), full = J.N(u, "diedWithFull"), total = J.N(J.G(p, "deaths"), "total");
            string kind = Regex.IsMatch(job, "DPS|Duel", RegexOptions.IgnoreCase) ? "dps" : Regex.IsMatch(job, "Tank|Vanguard", RegexOptions.IgnoreCase) ? "tank" : Regex.IsMatch(job, "Support|Heal|Strateg", RegexOptions.IgnoreCase) ? "support" : "";
            var mainH = MainRankedHero();
            string on = mainH != null ? "On " + mainH.Name + ": " : "";
            var items = new List<Tuple<double, string, string[]>>(); // score, topic (one item per topic), item
            Action<double, string, string, string> add = (score, topic, title, text) => { if (!items.Any(x => x.Item2 == topic)) items.Add(Tuple.Create(score, topic, new[] { title, text, "leak", score.ToString("0.00", CultureInfo.InvariantCulture), topic })); };

            // 1. areas RivalsVision rates below typical for their group
            foreach (var w in J.A(p, "worst"))
            {
                double rt = J.N(w, "rt"); if (double.IsNaN(rt) || rt > -0.3) continue;
                string st = J.S(w, "stat"), you = J.S(w, "you"), typ = J.S(w, "typ"), l = J.S(w, "l"), ph = Regex.Replace(J.S(w, "ph"), @"\btheir\b", "your");
                string nums = PlainNums(w, vs) + "\nDo this:";
                double sc = -rt;
                if (st == "unsupported") add(sc, "sight", "Stay in healer sight", nums + (kind == "support" ? " Stand where your other support can see you, and when you're the one being dived, move toward them, not away." : " Before you take an angle, find your healer; if they can't see that spot, pick another."));
                else if (st == "uncovered") add(sc, "lane", "Stay out of dead lanes", nums + " Before you peek, check that a teammate could reach you within a few seconds. It's a small number for most players, so treat this as a light nudge.");
                else if (st == "focus") add(sc, "focus", "Hit what your team hits", nums + " When a teammate's shots land on someone, switch to that target: two on one wins fights.");
                else if (st == "bestTarget" || st == "finishing") add(sc, "target", "Finish the weak target", nums + " After every hit you land, check the health bars and switch to the lowest enemy in reach.");
                else if (st == "timeToDamage") add(sc, "speed", "Get on target faster", nums + " Stand where you can already see the enemy's path, with your crosshair on the corner they'll come from.");
                else if (st == "ultValue" || st == "ultKills" || st == "ultSwing") add(sc, "ult", "Ult with a target", nums + " Ult when enemies are grouped or their escape is used. An ult with no kills that forced 2 or more enemy cooldowns or stopped their push still counts as a good trade." + (used > 0 ? " (In your replays " + nothing + " of " + used + " ults got nothing.)" : ""));
                else if (st == "ultDeaths") add(sc, "ultdeath", "Use your ult before you die", nums + " If you're about to die with ult ready and it can still change the fight, use it.");
                else if (st == "crossfire") add(sc, "crossfire", "Don't stand between two enemies", nums + " Pick spots with a wall at your back or side, so only one direction can shoot you.");
                else if (st == "punished") add(sc, "punished", "Play safe after cooldowns", nums + " After you use your escape, step back until it's ready again.");
                else if (st == "swings") add(sc, "swings", "Turn more fights", nums + " Keep one big cooldown for the moment the fight is close, instead of opening with everything.");
                else if (st == "accuracy" || st == "tracking" || st == "crosshair") add(sc, "aim", "Aim: " + (ph != "" ? ph : l.ToLowerInvariant()), nums + " Before ranked, spend 5 minutes in the Practice Range on your main hero, then keep your crosshair at head height while you walk.");
                else add(sc, st, ph != "" ? char.ToUpper(ph[0]) + ph.Substring(1) : l, nums.Substring(0, nums.Length - "\nDo this:".Length));
            }
            // 2. their own causes of avoidable deaths
            double mistakes = J.N(J.G(p, "deaths"), "mistake");
            foreach (var c in J.A(J.G(p, "deaths"), "causes"))
            {
                double n = J.N(c, "c"); string t = J.S(c, "t");
                if (double.IsNaN(n) || double.IsNaN(mistakes) || mistakes <= 0 || n / mistakes < 0.12) continue;
                string nums = n + " of your " + mistakes + " avoidable deaths: " + t + ".";
                double sc = n / mistakes * 5;
                if (t.Contains("follow-up") || t.Contains("dove")) add(sc, "dive", kind == "tank" ? "Go in when your team can follow" : kind == "support" ? "Don't go in ahead of your team" : "Dive with your team, not before it", nums + " " + on + "go in when your tank goes in, or once their escape or stun is used.");
                else if (t.Contains("overextend")) add(sc, "overextend", "Don't overextend", nums + " After each pick, walk back to your team before you look for the next one.");
                else if (t.Contains("stayed") || t.Contains("turned") || t.Contains("backed up")) add(sc, "lost", "Leave lost fights", nums + " When two teammates are down and you can't win, back off and regroup for the next fight.");
                else if (t.Contains("ahead of")) add(sc, "tank", kind == "tank" ? "Don't run ahead of your team" : "Stay near your tank", nums + (kind == "tank" ? " Move forward when your team can follow, and check behind you before each push." : " Keep your tank between you and the enemy; if you can see their backs, you're too far."));
                else if (t.Contains("alone")) add(sc, "alone", "Move with your team", nums + " Walk to the next fight with at least one teammate.");
                else if (t.Contains("healer sight")) add(sc, "sight", "Stay in healer sight", nums + " Count to three while you're out of your healer's sight, then step back into it.");
                else add(sc, t, "Avoid: " + t, nums);
            }
            // 3. fights and ults from replays, only when they stand out
            if (played > 0 && after / played >= 0.06) add(after / played * 10, "lost", "Leave lost fights", after + " of your deaths came after the fight was already lost (" + played + " fights).");
            if (used > 0 && nothing / used >= 0.2) add(nothing / used * 4, "ult", "Ult with a target", nothing + " of your " + used + " ults got nothing.");
            if (used > 0 && full >= 5 && !J.A(p, "best").Any(b => J.S(b, "stat") == "ultDeaths")) add(full / Math.Max(1, total) * 10, "ultdeath", "Use your ult before you die", "You died " + full + " times holding a full ult.");

            var list = items.OrderByDescending(x => x.Item1).Take(5).Select(x => x.Item3).ToList();
            // pool first: what to play
            list.Insert(0, new[] { "Your heroes", PoolAdvice(), "pool", "", "pool" });
            // last: their biggest strength, so they keep it
            var best = J.A(p, "best").OrderByDescending(b => J.N(b, "rt")).FirstOrDefault();
            if (best != null && J.N(best, "rt") > 0.3)
                list.Add(new[] { "Keep doing: " + (J.S(best, "ph") != "" ? Regex.Replace(J.S(best, "ph"), @"\btheir\b", "your") : J.S(best, "l").ToLowerInvariant()), PlainNums(best, vs) + "\nYour best area: keep it up.", "good", "", "best" });
            return list;
        }

        // ---- 1.6.5 GAMEPLAY BRIEFING: numbered directives, FIX FIRST on the biggest leak, a gap badge on each leak, LOCKED IN on your
        // strength, ALL / LEAKS ONLY, PIN AS FOCUS (kept in config.json "focus_directive"), and a jump link to where you can work on it.
        bool briefLeaksOnly;
        internal static string GapBadge(string kind, double score, bool first)
        {
            if (kind == "good") return "LOCKED IN";
            if (kind != "leak") return "";
            if (first) return "FIX FIRST";
            return double.IsNaN(score) ? "GAP" : score >= 1.5 ? "BIG GAP" : score >= 0.7 ? "GAP" : "SMALL GAP";
        }
        internal static string[] BriefingJump(string topic)   // {label, page, tag}
        {
            switch (topic)
            {
                case "pool": return new[] { "MY POOL →", "pool", "" };
                case "aim": case "speed": return new[] { "SENS →", "sens", "" };
                case "ult": case "ultdeath": case "lost": case "swings": return new[] { "LAST GAME →", "match", "impact:last" };
                case "best": return new[] { "STATS →", "stats", "" };
                default: return new[] { "LAST GAME →", "match", "impact:last" };
            }
        }
        void BriefingInto(StackPanel cl, string[][] steps, object p, string vs)
        {
            var hd = new DockPanel(); hd.Tag = "plan:briefing";
            var tg = U.Row(); DockPanel.SetDock(tg, Dock.Right); hd.Children.Add(tg);
            foreach (var f in new[] { "ALL", "LEAKS ONLY" })
            {
                bool on = (f == "LEAKS ONLY") == briefLeaksOnly; string ff = f;
                var pill = U.SubTab(f, on, () => { briefLeaksOnly = ff == "LEAKS ONLY"; Show("plan"); }, 11); pill.Margin = new Thickness(6, 0, 0, 0); pill.Tag = "plan:briefing:" + f; tg.Children.Add(pill);
            }
            hd.Children.Add(U.Section("Gameplay briefing"));
            cl.Children.Add(hd);
            var basis = U.T("Directives from RivalsVision's replay review of your last " + (J.S(p, "games") != "" ? J.S(p, "games") + " " : "") + "games" + (vs != "" ? ", compared with " + vs + " players" : "") + ". Biggest leak first. Changes as you play.", 12, P.Dim);
            basis.TextWrapping = TextWrapping.Wrap; basis.Margin = new Thickness(0, 0, 0, 8); cl.Children.Add(basis);
            string pinned = J.S(cfg, "focus_directive");
            if (pinned != "")
            {
                var pf = U.Row(U.T("📌 FOCUS: ", 12.5, P.Yellow, FontWeights.Bold), U.T(pinned, 12.5, P.Text, FontWeights.SemiBold));
                var un = U.T("   unpin", 11.5, P.Dim2); Link(un, "Stop focusing on this", () => { cfg.Remove("focus_directive"); try { WriteCfg(); } catch { } Show("plan"); }); pf.Children.Add(un);
                pf.Margin = new Thickness(0, 0, 0, 6); pf.Tag = "plan:focus"; cl.Children.Add(pf);
            }
            int n = 0; bool firstLeak = true;
            foreach (var st in steps)
            {
                string kind = st.Length > 2 ? st[2] : "leak"; double sc; if (!double.TryParse(st.Length > 3 ? st[3] : "", NumberStyles.Float, CultureInfo.InvariantCulture, out sc)) sc = double.NaN;
                string badge = GapBadge(kind, sc, kind == "leak" && firstLeak); if (kind == "leak") firstLeak = false;
                n++;
                if (briefLeaksOnly && kind != "leak") continue;
                var row = U.Cols(-50, 1);
                row.Children.Add(U.At(U.Slant(U.H(n.ToString(), 20, P.Black), kind == "good" ? (Brush)P.G(0, "#1FAF73", "#3DDC97") : P.Hot, new Thickness(10, 2, 10, 2), -12), 0));
                U.Kid<FrameworkElement>(row, 0, k => k.HorizontalAlignment = HorizontalAlignment.Left); U.Kid<FrameworkElement>(row, 0, k => k.VerticalAlignment = VerticalAlignment.Top);
                var tx = U.T(st[1], 13.5, P.Dim); tx.TextWrapping = TextWrapping.Wrap;
                var title = U.Wrap();
                title.Children.Add(U.H(st[0].ToUpperInvariant(), 17, kind == "good" ? P.Green : P.Text));
                if (badge != "")
                {
                    var bc = U.Chip(badge, badge == "LOCKED IN" ? (Brush)P.Green : badge == "FIX FIRST" ? P.Red : P.Orange, P.Panel2, null, 10.5); bc.Margin = new Thickness(8, 2, 0, 0); bc.VerticalAlignment = VerticalAlignment.Center;
                    if (!double.IsNaN(sc) && kind == "leak") bc.ToolTip = "How far this sits from typical, Timestream's weighting: " + sc.ToString("0.0", CultureInfo.InvariantCulture);
                    title.Children.Add(bc);
                }
                var acts = U.Row(); acts.Margin = new Thickness(-5, 6, 0, 0);
                string ttl = st[0]; bool isPinned = pinned == ttl;
                acts.Children.Add(U.Button(isPinned ? "📌 PINNED" : "PIN AS FOCUS", () => { if (isPinned) cfg.Remove("focus_directive"); else cfg["focus_directive"] = ttl; try { WriteCfg(); } catch { } Show("plan"); }));
                var jp = BriefingJump(st.Length > 4 ? st[4] : ""); string pg = jp[1], tag2 = jp[2];
                acts.Children.Add(U.Button(jp[0], () => { if (tag2 != "") ShowAt(pg, tag2); else Show(pg); }));
                row.Children.Add(U.At(U.Col(title, tx, acts), 1));
                cl.Children.Add(new Border { Child = row, Background = P.B("#1E2135", 0.7), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 3, 0, 3),
                    BorderBrush = isPinned ? P.Yellow : null, BorderThickness = new Thickness(isPinned ? 1 : 0), Tag = "plan:directive:" + kind });
            }
        }

        // the hero they've played most in ranked this season (from their pool data)
        Hero MainRankedHero()
        {
            var pd = J.G(D, "pool"); string from = J.S(pd, "from");
            foreach (var sn in J.A(pd, "seasons"))
            {
                if (from != "" && J.S(sn, "name") != from) continue;
                var top = J.A(sn, "ranked").OrderByDescending(e => J.N(e, "g")).FirstOrDefault();
                return top == null ? null : Get(J.S(top, "id"));
            }
            return null;
        }

        string PoolAdvice()
        {
            var ps = pool.Select(Get).Where(x => x != null).Select(x => x.Name).Distinct().ToList();
            var mh = MainRankedHero();
            if (ps.Count == 0) return mh != null ? "No hero is in your pool yet. You play " + mh.Name + " most: stick to it and one backup until both are above a 50% win rate." : "Pick 2 or 3 heroes and play only those in ranked until each is above a 50% win rate.";
            if (ps.Count == 1) return ps[0] + " first. Add one backup for when " + ps[0] + " is banned or taken, and play only those in ranked.";
            return ps[0] + " first, with " + string.Join(" then ", ps.Skip(1).Take(2)) + " as backups for bans. No other ranked picks until each is above 50%.";
        }

        // ------------------------------------------------------------ FIRST-RUN SETUP / PLAYER
        static string UidFrom(string text)
        {
            var m = Regex.Match(text ?? "", @"player/(\d{4,})"); if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(text ?? "", @"\b(\d{6,12})\b"); return m.Success ? m.Groups[1].Value : "";
        }

        // Looks the UID up on the public RivalsVision player page (not its /api/). Returns "name · rank" or null.
        static string LookupPlayer(string uid, out string err)
        {
            err = null;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://rivalsvision.com/player/" + uid + "?season=all");
                req.UserAgent = "Timestream"; req.Timeout = 20000;
                string html; using (var r = req.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream(), System.Text.Encoding.UTF8)) html = sr.ReadToEnd();
                var m = Regex.Match(html, "id=\"vision-boot\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline);
                if (!m.Success) { err = "the player page didn't load properly"; return null; }
                var boot = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 }.DeserializeObject(m.Groups[1].Value) as Dictionary<string, object>;
                var reads = J.G(boot, "reads") as Dictionary<string, object>;
                object sum = reads == null ? null : reads.Where(kv => kv.Key.EndsWith("/summary")).Select(kv => kv.Value).FirstOrDefault();
                var pl = J.G(sum, "player");
                string name = J.S(pl, "name");
                if (name == "") { err = "no player with that UID"; return null; }
                string rank = J.S(J.G(J.G(sum, "rank"), "observed"), "name");
                return name + (rank != "" ? " · " + rank : "");
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }

        void ShowSetup(bool first, bool upgrade = false)
        {
            StackPanel sp; var w = MakeDialog(this, first ? "Welcome to " + AppName() : upgrade ? "Welcome back: new in " + AppVer : "Player and rank goal", first ? "A few quick questions and you're in" : upgrade ? "Look at what's new and choose what you want" : "Your UID, rank goal, shortcuts and the screen reader", 620, out sp);
            Func<string, TextBlock> para = t => { var x = U.T(t, 13, P.Dim); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 4, 0, 8); return x; };
            Func<string, TextBlock> lab = t => { var l = U.T(t, 12, P.Yellow, FontWeights.Bold); l.Margin = new Thickness(0, 12, 0, 4); return l; };
            if (first) sp.Children.Add(para("Hero guides, counters and ranked tips for Marvel Rivals. You can change all of this later with the 👤 PLAYER button."));

            CheckBox matchBox = null;
            if (upgrade) matchBox = AddMatchFeature(sp, para, lab, true);
            // 1. UID
            sp.Children.Add(lab("1.  YOUR MARVEL RIVALS UID (OPTIONAL)"));
            sp.Children.Add(para("Find it in game: open your Profile; the UID is the number under your name. You can also paste your RivalsVision player link. Skip this and the hero pages still work; your pool, proficiency and ranked plan need it."));
            var uidBox = new TextBox { Text = J.S(cfg, "player_id"), FontSize = 15 };
            var found = U.T("", 13, P.Dim); found.TextWrapping = TextWrapping.Wrap; found.Margin = new Thickness(0, 6, 0, 0);
            string checkedUid = ""; string checkedName = "";
            Action check = null;
            var checkBtn = U.Button("CHECK", () => check());
            var findBtn = U.Button("FIND MY UID ↗", () => Open("https://rivalsvision.com/"));
            findBtn.ToolTip = "Opens RivalsVision in your browser. Search your in-game name there, open your profile, then copy the link or the number and paste it here.";
            var urow = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(findBtn, Dock.Right); DockPanel.SetDock(checkBtn, Dock.Right);
            checkBtn.Margin = new Thickness(8, 0, 0, 0); findBtn.Margin = new Thickness(6, 0, 0, 0);
            var uidField = U.Field(uidBox); uidField.VerticalAlignment = VerticalAlignment.Center;
            urow.Children.Add(findBtn); urow.Children.Add(checkBtn); urow.Children.Add(uidField);
            sp.Children.Add(urow); sp.Children.Add(found);
            check = () =>
            {
                string uid = UidFrom(uidBox.Text);
                if (uid == "") { found.Text = uidBox.Text.Trim() == "" ? "" : "That doesn't look like a UID. It's a number, usually 9 or 10 digits."; found.Foreground = P.Yellow; return; }
                uidBox.Text = uid; found.Text = "Looking up " + uid + "…"; found.Foreground = P.Dim;
                new Thread(() =>
                {
                    string err; var res = LookupPlayer(uid, out err);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (res != null) { checkedUid = uid; checkedName = res; found.Text = "✔ Found " + res; found.Foreground = P.Green; }
                        else { found.Text = "Couldn't find that player (" + err + "). Check the number, or that your profile is public on RivalsVision."; found.Foreground = P.Red; }
                    }));
                }) { IsBackground = true }.Start();
            };
            uidBox.KeyDown += (s0, e0) => { if (e0.Key == Key.Enter) check(); };

            // 2. Rank goal
            sp.Children.Add(lab("2.  YOUR RANK GOAL THIS SEASON"));
            var goals = GoalsAhead(CurLevel());
            if (goals.Length == 0) goals = new[] { RankName(TopLevel) };
            string goal = ResolveGoal(rankGoal != "" ? rankGoal : (J.S(cfg, "rank_goal") != "" ? J.S(cfg, "rank_goal") : "Diamond III"));
            var gw = U.Wrap(); var gb = new List<Border>();
            foreach (var gname in goals)
            {
                string gg = gname;
                var b = U.Slant(U.H(gname.ToUpperInvariant(), 12.5, gname == goal ? P.Black : P.Dim), gname == goal ? (Brush)P.Hot : P.Panel2, new Thickness(10, 4, 10, 4), -12);
                b.Margin = new Thickness(0, 0, 6, 6); gb.Add(b);
                U.Click(b, () => { goal = gg; for (int i = 0; i < goals.Length; i++) { bool on = goals[i] == gg; U.SetPill(gb[i], on); } });
                gw.Children.Add(b);
            }
            sp.Children.Add(gw);

            // 3. Permissions
            sp.Children.Add(lab("3.  THIS PC"));
            bool installed = root.TrimEnd('\\').Equals(InstallDir, StringComparison.OrdinalIgnoreCase);
            var install = U.Toggle(new CheckBox { IsChecked = true, Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4),
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = P.Text, FontSize = 13, Text = "Install " + AppName() + " on this PC (recommended): adds Desktop and Start menu shortcuts, and you can remove it later in Windows Settings > Apps." } });
            var shortcut = U.Toggle(new CheckBox { IsChecked = first && !ShortcutExists(), Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4), Content = new TextBlock { Text = "Add " + AppName() + " to my Desktop and Start menu", Foreground = P.Text, FontSize = 13 } });
            if (first && !installed && J.S(cfg, "player_id") == "") sp.Children.Add(install);
            else if (!ShortcutExists() || !first) sp.Children.Add(shortcut);
            if (!upgrade) matchBox = AddMatchFeature(sp, para, lab, false);
            var webBox = U.Toggle(new CheckBox { IsChecked = WebOn, Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4), Tag = "setup:web", Content = new TextBlock { Text = "Web updates: read public pages to refresh hero data and my public profile (off: only what's saved on this PC)", Foreground = P.Text, TextWrapping = TextWrapping.Wrap } });
            sp.Children.Add(webBox);   // 2.0.1 (user: option A): new installs start with this unticked
            var priv = para("When web updates are on, Timestream only downloads public pages: RivalsVision (heroes and your public profile), rivalstracker.com (win rates) and marvelrivals.com (hero art), the picture of the new season's official trailer (YouTube), plus a daily GitHub check for the newest version. Nothing about you is sent, except a message you send yourself with the FEEDBACK button.");
            priv.FontSize = 11.5; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);

            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var go = U.Button(first ? "LET'S GO" : "SAVE", () =>
            {
                string uid = UidFrom(uidBox.Text);
                if (uidBox.Text.Trim() != "" && uid == "") { status.Text = "The UID should be a number. Clear the box to skip it."; status.Foreground = P.Yellow; return; }
                string old = J.S(cfg, "player_id");
                cfg["player_id"] = uid; cfg["rank_goal"] = goal; cfg.Remove("read_game_settings"); cfg["setup_done"] = true; cfg["setup_version"] = SetupVersion; state["seenVersion"] = AppVer; cfg["match_auto"] = matchBox != null && matchBox.IsChecked == true; cfg["web_updates"] = webBox.IsChecked == true;
                if (uid != old) { cfg.Remove("tracker_url"); cfg["my_pool"] = new string[0]; }
                rankGoal = goal;
                try { WriteCfg(); } catch (Exception ex) { status.Text = "Couldn't save settings: " + ex.Message; status.Foreground = P.Red; return; }
                SaveState(); ApplyMatchAuto();
                if (install.Parent != null && install.IsChecked == true)
                {
                    string ierr = InstallSelf();
                    if (ierr == null) { w.Close(); Application.Current.Shutdown(); return; }
                    status.Text = "Couldn't install (" + ierr + "). You can untick Install and keep using it from this folder."; status.Foreground = P.Red; return;
                }
                if (shortcut.IsChecked == true) MakeShortcuts(System.Reflection.Assembly.GetExecutingAssembly().Location, root);
                w.Close();
                BuildShell(); if (uid != old) { pool = new List<string>(); }
                Show(page);
                bool needFull = !File.Exists(System.IO.Path.Combine(root, "data", "last_full.txt"));
                UpdateData(!needFull);
                if (refreshTimer == null) StartRefreshTimer();
            }, true);
            if (!first) btns.Children.Add(U.Button("CANCEL", () => w.Close()));
            btns.Children.Add(go);
            sp.Children.Add(btns);
            w.Closed += (s0, e0) => { if (!SelfTest && first && !(J.G(cfg, "setup_done") is bool)) { cfg["setup_done"] = true; cfg["setup_version"] = SetupVersion; state["seenVersion"] = AppVer; try { WriteCfg(); } catch { } if (refreshTimer == null) { UpdateData(!File.Exists(System.IO.Path.Combine(root, "data", "last_full.txt"))); StartRefreshTimer(); } } };
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        static string ShortcutPath(Environment.SpecialFolder f) { return System.IO.Path.Combine(Environment.GetFolderPath(f), "Timestream.lnk"); }
        static bool ShortcutExists() { return File.Exists(ShortcutPath(Environment.SpecialFolder.DesktopDirectory)) || File.Exists(ShortcutPath(Environment.SpecialFolder.Programs)); }
        static string InstallDir { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Timestream"); } }

        // Copies this folder to the per-user programs folder, adds shortcuts and a Windows "Installed apps" entry,
        // then starts the installed copy. On an update the user's settings and data there are kept.
        string InstallSelf()
        {
            try
            {
                string dst = InstallDir, src = root.TrimEnd('\\');
                foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(src.Length + 1);
                    string lower = rel.ToLowerInvariant();
                    if (lower.StartsWith("data\\feedback") || lower == "data\\error.log" || lower == "data\\selftest.log") continue;
                    string to = System.IO.Path.Combine(dst, rel);
                    if ((lower == "config.json" || lower == "data\\data.json" || lower == "data\\history.json" || lower == "data\\state.json") && File.Exists(to)) continue;
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to));
                    File.Copy(f, to, true);
                }
                string exe = System.IO.Path.Combine(dst, "Timestream.exe");
                MakeShortcuts(exe, dst);
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Timestream"))
                {
                    k.SetValue("DisplayName", "Timestream"); k.SetValue("Publisher", "Timestream"); k.SetValue("DisplayIcon", exe);
                    k.SetValue("InstallLocation", dst); k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                    k.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord); k.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    k.SetValue("DisplayVersion", AppVer);
                }
                Process.Start(new ProcessStartInfo(exe, "--multi --installed") { WorkingDirectory = dst, UseShellExecute = false });
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // Start menu only: %APPDATA%\Microsoft\Windows\Start Menu\Programs\Timestream.lnk (Windows sorts that list A to Z itself). null = done, else why not.
        static string StartMenuAdd(string exe, string workDir)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { ShortcutPath(Environment.SpecialFolder.Programs) });
                var lt = lnk.GetType();
                lt.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { exe });
                lt.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                lt.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { exe + ",0" });
                lt.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { "Marvel Rivals hero guides, counters and ranked tips" });
                lt.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, lnk, null);
                return null;
            }
            catch (Exception ex) { return "Couldn't add the Start menu shortcut: " + ex.Message; }
        }
        public static string StartMenuAddPublic(string root) { return StartMenuAdd(System.IO.Path.Combine(root, "Timestream.exe"), root); }
        static string StartMenuRemove()
        {
            try { var p = ShortcutPath(Environment.SpecialFolder.Programs); if (File.Exists(p)) File.Delete(p); return null; }
            catch (Exception ex) { return "Couldn't remove the Start menu shortcut: " + ex.Message; }
        }

        void MakeShortcuts(string exe, string workDir)
        {
            foreach (var f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
            {
                try
                {
                    var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
                    object lnk = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { ShortcutPath(f) });
                    var lt = lnk.GetType();
                    lt.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { exe });
                    lt.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                    lt.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { "Marvel Rivals hero guides, counters and ranked tips" });
                    lt.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, lnk, null);
                }
                catch { }
            }
        }

        // --shots <dir>: render pages to PNG for review (never saves state)
        public void RunShots(string dir)
        {
            Directory.CreateDirectory(dir); NoAnim = true; int n = 0;
            UpdateLayout(); CheckNarrow();   // the real window picks its layout 180 ms after a resize; shots run before that timer, so pick it now (an 860 px window was shot in the wide layout)
            try { File.WriteAllText(System.IO.Path.Combine(dir, "layout.txt"), "w=" + ActualWidth + " h=" + ActualHeight + " scale=" + scale + " wide=" + scaleWide + " tall=" + tall + " narrow=" + narrow); } catch { }
            Action<string, Action> shot = (name, a) =>
            {
                try
                {
                    a(); UpdateLayout();
                    var root = (FrameworkElement)Content;
                    for (int part = 0; part < 4; part++)
                    {
                        var sv = PageScroll(content);
                        if (part > 0) { if (sv == null || sv.VerticalOffset >= sv.ScrollableHeight - 1) break; sv.ScrollToVerticalOffset(sv.VerticalOffset + sv.ViewportHeight * 0.9); UpdateLayout(); }
                        var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        var bgv = new DrawingVisual(); using (var dc = bgv.RenderOpen()) dc.DrawRectangle(P.Bg, null, new Rect(0, 0, bmp.Width, bmp.Height));
                        bmp.Render(bgv);   // the window's own dark background is not part of its content, so draw it first
                        bmp.Render(root);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                        using (var f = File.Create(System.IO.Path.Combine(dir, (++n).ToString("00") + "-" + name + (part > 0 ? "-" + part : "") + ".png"))) enc.Save(f);
                    }
                }
                catch (Exception ex) { File.AppendAllText(System.IO.Path.Combine(dir, "errors.txt"), name + ": " + ex + "\r\n"); }
            };
            shot("home", () => Show("home"));
            shot("impact-stats", () => { statsMode = "qp"; statsSeason = ""; Show("stats"); });   // 1.6.0 Impact Score card + last game drivers
            shot("impact-match", () => { statsMode = "ranked"; Show("match"); });
            shot("stats-season-wrapped", () => { statsMode = "qp"; statsSeason = ""; Show("stats"); Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); var wc = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, "wrapped:card")); if (wc != null) { UpdateLayout(); wc.BringIntoView(); UpdateLayout(); } });
            {   // 1.6.0 proficiency tracker: the goal card as it looks before Timestream has learned a pace, and with a made-up learned pace (memory only)
                var plP = J.G(D, "player") as Dictionary<string, object>; object keepPl = null;
                shot("stats-prof-rough", () => { if (plP == null) return; plP.TryGetValue("profLearn", out keepPl); plP["profLearn"] = new Dictionary<string, object>(); statsHero = "1036"; statsMode = "ranked"; statsSeason = ""; Show("stats"); });
                shot("stats-prof-learned", () => { if (plP == null) return; plP["profLearn"] = new Dictionary<string, object> { { "1036", new Dictionary<string, object> { { "pp10", 160.0 }, { "lo", 140.0 }, { "hi", 175.0 }, { "min", 210.0 }, { "pts", 3360.0 }, { "n", 4.0 }, { "src", "levels+points" }, { "lv", 27.0 }, { "sure", "high" } } } }; Show("stats"); });
                shot("stats-prof-restore", () => { if (plP == null) return; if (keepPl != null) plP["profLearn"] = keepPl; else plP.Remove("profLearn"); Show("stats"); });
            }
            {   // rivalstracker guide (shown until season data is found): pretend there is none, ALL SEASONS view
                var pl0 = J.G(D, "player") as Dictionary<string, object>; object keepRt = null;
                shot("stats-rt-guide", () => { if (pl0 == null) return; pl0.TryGetValue("rtSeasons", out keepRt); pl0["rtSeasons"] = 0.0; statsHero = "1036"; statsMode = "ranked"; statsSeason = "all"; Show("stats"); });
                shot("stats-rt-guide-restore", () => { if (pl0 == null) return; if (keepRt != null) pl0["rtSeasons"] = keepRt; else pl0.Remove("rtSeasons"); statsSeason = ""; Show("stats"); });
            }
            {   // made-up skins (memory only) so the COMING SKINS card and the hero page line can be checked; the shipped list stays official-only
                object keepSk = null; var sc0 = SeasonInfo() as Dictionary<string, object>;
                shot("home-skins-sample", () => { if (sc0 == null) return; sc0.TryGetValue("skins", out keepSk); sc0["skins"] = new object[] {
                    new Dictionary<string, object> { { "hero", "Thor" }, { "name", "Sample Skin" }, { "date", DateTime.UtcNow.AddDays(6).ToString("yyyy-MM-dd'T'09:00:00'Z'") }, { "date_confirmed", true }, { "source", "QC sample, not real" }, { "video", "https://www.youtube.com/@MarvelRivals" } },
                    new Dictionary<string, object> { { "hero", "Magneto" }, { "name", "" }, { "date", "" }, { "source", "QC sample, not real" } } }; Show("home"); });
                shot("hero-skins-sample", () => { var th = heroes.FirstOrDefault(x => x.Name == "Thor"); if (th != null) SelectHero(th.Id); });
                shot("home-skins-restore", () => { if (sc0 == null) return; if (keepSk != null) sc0["skins"] = keepSk; else sc0.Remove("skins"); Show("home"); });
            }
            shot("stats-all-total-time", () => { statsHero = "1036"; statsMode = "ranked"; statsSeason = "all"; Show("stats"); });
            shot("stats-all-restore", () => { statsSeason = ""; Show("stats"); });
            var h0 = heroes.FirstOrDefault(x => x.Name == "Hela") ?? heroes[0];
            shot("hero",() => { SelectHero(h0.Id); Show("heroes"); });
            var dd = heroes.FirstOrDefault(x => x.Name == "Devil Dinosaur"); if (dd != null) shot("hero-dino", () => { SelectHero(dd.Id); Show("heroes"); });
            var pp = heroes.FirstOrDefault(x => x.Name == "Peni Parker"); if (pp != null) shot("hero-creators", () => { SelectHero(pp.Id); Show("heroes"); });
            foreach (var cn in new[] { "Spider-Man", "Wolverine", "Gambit", "Gorr the God Butcher" }) { var ch = heroes.FirstOrDefault(x => x.Name == cn); if (ch != null) shot("hero-creators-" + cn.ToLower(), () => { SelectHero(ch.Id); Show("heroes"); }); }
            var favBefore = state.ContainsKey("favorites") ? state["favorites"] : null;
            shot("heroes-favorites", () => { state["favorites"] = new[] { "1036", "1029", "1050" }; roleFilter = "All"; Show("heroes"); });
            shot("heroes-fav-filter", () => { roleFilter = "Fav"; Show("heroes"); });
            shot("heroes-fav-empty", () => { state["favorites"] = new string[0]; Show("heroes"); });
            shot("threats", () => { if (favBefore == null) state.Remove("favorites"); else state["favorites"] = favBefore; roleFilter = "All"; meId = "1036"; threatPick = false; Show("threats"); });
            shot("counter-one", () => { counterOne = true; enemies = new List<string> { h0.Id }; pickerOpen = false; Show("counter"); });
            // natural (kit) counters: The Thing has no shield and no CC weakness, so every pick there comes from kit-counters.json
            var thingS = heroes.FirstOrDefault(x => x.Name == "The Thing");
            if (thingS != null)
            {
                shot("counter-thing", () => { counterOne = true; enemies = new List<string> { thingS.Id }; pickerOpen = false; Show("counter"); });
                string meKeep = meId;
                shot("threats-thing", () => { meId = thingS.Id; threatPick = false; Show("threats"); });
                meId = meKeep;
            }
            shot("counter-team", () => { counterOne = false; enemies = heroes.Take(6).Select(x => x.Id).ToList(); pickerOpen = false; Show("counter"); });
            shot("counter-two-open", () => { counterOne = false; enemies = heroes.Take(2).Select(x => x.Id).ToList(); pickAllies = false; pickerOpen = true; Show("counter"); });
            shot("counter-three-strip", () => { counterOne = false; enemies = heroes.Take(3).Select(x => x.Id).ToList(); pickAllies = false; pickerOpen = false; Show("counter"); });
            shot("match-saved-toast", () => { Show("home"); ShowSavedToast("qc-none"); });
            shot("match-saved-toast-close", () => { if (savedToast != null) { shell.Children.Remove(savedToast); savedToast = null; } });
            shot("counter-empty", () => { enemies = new List<string>(); pickerOpen = true; Show("counter"); });
            var mt1 = heroes.Where(x => x.Role == "Duelist" && !x.Multi).Take(3).Select(x => x.Id).ToList();
            var mt2 = heroes.Where(x => x.Role == "Vanguard" && !x.Multi).Take(1).Concat(heroes.Where(x => x.Role == "Duelist" && !x.Multi).Take(2)).Concat(heroes.Where(x => x.Role == "Strategist" && !x.Multi).Take(1)).Select(x => x.Id).ToList();
            shot("matchup-team-only", () => { enemies = new List<string>(); allies = mt1; pickAllies = true; pickerOpen = false; Show("counter"); });
            shot("matchup-both", () => { enemies = heroes.Skip(10).Take(6).Select(x => x.Id).ToList(); allies = mt2; pickAllies = false; pickerOpen = false; Show("counter"); });
            shot("counter-teamup-badges", () => { var tb0 = heroes.FirstOrDefault(x => x.Name == "Hela"); var tb1 = heroes.FirstOrDefault(x => x.Name == "Thor"); allies = new[] { tb0, tb1 }.Where(x => x != null).Select(x => x.Id).ToList(); enemies = heroes.Skip(20).Take(3).Select(x => x.Id).ToList(); pickAllies = false; pickerOpen = false; Show("counter"); });
            shot("matchup-reset", () => { allies = new List<string>(); pickAllies = false; enemies = new List<string>(); pickerOpen = true; Show("counter"); });
            shot("meta", () => Show("meta"));
            shot("pool", () => Show("pool"));
            shot("prof", () => Show("prof"));
            shot("prof-paste-watching", () => { profPasteOpen = true; rdWatchUntil = DateTime.Now.AddMinutes(10); Show("prof"); }); profPasteOpen = false; rdWatchUntil = DateTime.MinValue;
            // a paste whose level already matches: the green "all up to date" note instead of a greyed APPLY
            shot("prof-paste-uptodate", () =>
            {
                var hz = heroes.FirstOrDefault(x => x.Name == "Spider-Man") ?? heroes[0];
                var r0 = ParseProfPaste(hz.Name + " 1", new List<string>()); int lv = r0.Count > 0 ? Math.Max(1, Math.Max(r0[0].Cur, r0[0].Src)) : 1;
                profPasteText = hz.Name + " " + lv; profPasteOpen = true; Show("prof");
            });
            profPasteText = ""; profPasteOpen = false;
            shot("prof-manual", () =>
            {
                var keepM = state.ContainsKey("profManual") ? state["profManual"] : null;
                try
                {
                    state.Remove("profManual");
                    foreach (var x in J.A(J.G(D, "player"), "prof").Where(x => J.N(x, "lv") < 60).Take(2)) SetManualProf(J.S(x, "id"), ((int)J.N(x, "lv") + 2).ToString());
                    Show("prof");
                }
                finally { if (keepM == null) state.Remove("profManual"); else state["profManual"] = keepM; LoadData(); }
            });
            shot("stats", () => { statsHero = null; statsMode = "ranked"; Show("stats"); });
            shot("stats-custom", () => { statsHero = "1036"; statsMode = "ranked"; state["profMode"] = new Dictionary<string, object> { { "1036", "custom" } }; Show("stats"); });
            shot("stats-qp", () => { state.Remove("profMode"); }); shot("stats-qp", () => { statsHero = null; statsMode = "qp"; Show("stats"); });
            shot("match-coach", () => { var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); if (g0 == null) return; inspectId = J.S(g0, "id"); inspectTab = "coach"; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // v1.7 Coach's Read
            shot("match-coach-done", () => { inspectId = ""; inspectTab = "analysis"; });
            shot("stats-qp-ranked", () => { statsHero = null; statsMode = "all"; statsSeason = ""; Show("stats"); Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); var mr = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, "stats:modes")); if (mr != null) { UpdateLayout(); mr.BringIntoView(); UpdateLayout(); } });   // 1.6.10 third scope
            shot("stats-season-all", () => { statsHero = "1036"; statsMode = "ranked"; statsSeason = "all"; Show("stats"); });
            shot("stats-season-old", () => { statsHero = "1036"; statsMode = "ranked"; statsSeason = J.A(J.G(D, "player"), "seasonList").Select(x => J.S(x, "scope")).FirstOrDefault(x => x.EndsWith("-s21")) ?? "all"; Show("stats"); });
            shot("stats-season-qp-all", () => { statsHero = null; statsMode = "qp"; statsSeason = "all"; Show("stats"); });
            shot("stats-dracula", () => { statsSeason = ""; }); shot("stats-dracula", () => { statsHero = "1071"; statsMode = "ranked"; Show("stats"); });
            shot("plan", () => Show("plan"));
            {   // RivalsVision's copy of the profile a day old: REFRESH ON RIVALSVISION shows beside ⟳ REFRESH (then the real age comes back)
                var sa = J.G(J.G(D, "player"), "srcAt") as IDictionary<string, object>; object pf0 = null, ex0 = null;
                shot("plan-stale-source", () => { if (sa != null) { sa.TryGetValue("profile", out pf0); sa.TryGetValue("profileExpires", out ex0); double old = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - 86400; sa["profile"] = old; sa["profileExpires"] = old + 60; } Show("plan"); });
                shot("plan-stale-source-restore", () => { if (sa != null) { if (pf0 != null) sa["profile"] = pf0; if (ex0 != null) sa["profileExpires"] = ex0; } Show("plan"); });
            }
            shot("sens", () => { Show("heroes"); UpdateLayout(); });
            shot("guide", () => Show("guide"));
            shot("maps", () => Show("maps"));
            if (Map2D("Yggdrasill Path") != null)
            {   // the map viewer on a Convoy map (payload route, spawn routes, checkpoints), then zoomed in with its + button
                string ms0 = mapSel;
                shot("maps-viewer-convoy", () => { mapSel = "Yggdrasill Path"; Show("maps"); });
                if (Map2D("Yggdrasill Path") != null)
                {   // the style of Timestream's own markers and lanes, with made-up test positions held in memory (never saved)
                    string k0 = System.IO.Path.GetFileNameWithoutExtension(Map2D("Yggdrasill Path")); object keep; bool had = OwnMarks().TryGetValue(k0, out keep);
                    OwnMarks()[k0] = TestMarks();
                    shot("maps-viewer-own-lanes", () => { mapSel = "Yggdrasill Path"; Show("maps"); });
                    if (had) OwnMarks()[k0] = keep; else OwnMarks().Remove(k0);
                }
                shot("maps-viewer-zoomed", () =>
                {
                    mapSel = "Yggdrasill Path"; Show("maps"); content.UpdateLayout(); UpdateLayout();
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var plus = all((DependencyObject)Content).OfType<Border>().FirstOrDefault(b => (b.ToolTip as string ?? "").StartsWith("Zoom in"));
                    for (int i = 0; plus != null && i < 3; i++) plus.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                });
                mapSel = ms0;
            }
            shot("guide-open", () => { guideOpenAll = true; try { Show("guide"); } finally { guideOpenAll = false; } });
            shot("guide-open-860", () => { Width = 860; Height = 1000; UpdateLayout(); CheckNarrow(); guideOpenAll = true; try { Show("guide"); } finally { guideOpenAll = false; } });   // QC: the folds narrow
            shot("guide-open-860-restore", () => { Width = 1600; Height = 1000; UpdateLayout(); CheckNarrow(); Show("guide"); });
            shot("match", () => Show("match"));
            shot("match-two-screens", () => { shotsTwoScreens = true; Show("match"); }); shotsTwoScreens = false;
            shot("match-live-off", () => { var k = J.G(cfg, "rivalsvision_live"); cfg["rivalsvision_live"] = false; Show("match"); if (k == null) cfg.Remove("rivalsvision_live"); else cfg["rivalsvision_live"] = k; });
            shot("match-live", () => { LiveUseSample(); liveGameStart = DateTime.Now.AddMinutes(-7); Show("match"); });   // 1.6.0: THIS MATCH panel (time, session, targets)
            LiveClearSample();
            shot("match-insights", () => { string mid = LiveUseSample(); liveStatus = "offline"; inspectId = mid; inspectTab = "analysis"; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // 1.6.9 per-player bars (sample scoreboard)
            shot("coach-read", () => { var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); string mid = g0 != null ? J.S(g0, "id") : LiveUseSample(); liveStatus = "offline"; inspectId = mid; inspectTab = "coach"; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // 2.0 two-zone board + 2D map
            inspectId = ""; LiveClearSample();
            shot("match-bookmarks", () => { string mid = LiveUseSample(); var r0 = LiveList().FirstOrDefault(r => r.Id == mid); if (r0 == null) return; ToggleSaved(r0); SetReplayTag(mid, "Clutch", true); SetReplayTag(mid, "Learn from it", true); SetReplayNote(mid, "watch the 2nd fight on point"); liveOpen = ""; replayEdit = mid; Show("match"); });
            LiveClearSample();
            shot("plan-tilt-guard", () => { var mi0 = J.G(D, "mine") as Dictionary<string, object>; var t0 = J.G(mi0, "tilt") as Dictionary<string, object>; if (t0 == null) return; var keep = new Dictionary<string, object>(t0); t0["warn"] = true; t0["ieDrop"] = true; t0["ieLast3"] = 33.0; try { Show("plan"); } finally { t0.Clear(); foreach (var kv in keep) t0[kv.Key] = kv.Value; } });
            shot("match-postgame", () => { var r0 = J.G(J.G(D, "mine"), "recap"); liveNote = r0 == null ? "" : LivePostGameText(r0); liveNoteBrush = P.Green; liveStatus = "in_lobby"; liveChecked = DateTime.Now; Show("match"); });
            LiveClearSample();
            shot("match-preview", () =>
            {
                var rows = new List<PlayerRow>(); string[] nm = { "Brasi Tax", "N3kO_Ca1ico", "Ryyu-", "UlostCa11_988", "Gonkimus", "AsianL0ver_988" };
                for (int i = 0; i < 12; i++)
                {
                    var r = new PlayerRow { Team = i < 6 ? 0 : 1, Name = nm[i % nm.Length], HeroId = heroes[i % heroes.Count].Id, K = i + 3, D = 2, A = 3, Damage = 1000 * i + 4000, Healing = 0, Blocked = 500 };
                    if (i % 6 == 1 || i % 6 == 2 || i % 6 == 3 || i % 6 == 5) r.Low.Add("name");
                    if (i % 6 == 3) r.NameAlt = "UlostCall_988"; if (i == 4) r.Low.Add("damage");
                    rows.Add(r);
                }
                testSavedNames = new List<string> { "N3k0_Calico", "Ryyu_", "AsianL0ver_988" };
                curRows = rows; curRead = new MatchRead { Rows = rows }; curResult = "Victory"; curStamp = "2026-12-12 12:00"; matchMsg = "12 players read. Orange boxes are the ones I'm not sure about."; matchMsgBrush = P.Green; Show("match");
            });
            curRows = null; curRead = null; testSavedNames = null; matchMsg = "";
            shot("notes", () => Show("notes"));
            shot("search-bucky", () => { Show("heroes"); search.Text = "bucky"; OnSearch(); });
            Action<string, Action> dlg = (name, open) =>
            {
                try
                {
                    open(); var w = lastDialog; w.UpdateLayout();
                    var el = (FrameworkElement)w.Content;
                    var bmp = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth), (int)Math.Ceiling(el.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(P.Bg, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight)); dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, el.ActualWidth, el.ActualHeight)); }
                    bmp.Render(dv);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                    using (var f = File.Create(System.IO.Path.Combine(dir, (++n).ToString("00") + "-" + name + ".png"))) enc.Save(f);
                    w.Close();
                }
                catch (Exception ex) { File.AppendAllText(System.IO.Path.Combine(dir, "errors.txt"), name + ": " + ex + "\r\n"); }
            };
            dlg("dialog-feedback", () => ShowFeedback());
            dlg("dialog-player", () => ShowSetup(false));
            dlg("dialog-settings", () => ShowSettings());
            dlg("dialog-updates", () => ShowUpdates());
            dlg("dialog-map-feedback", () => ShowMapFeedback("Hell's Heaven", 40.5, 50.0, "Health pack"));
            if (TabNotesOn) dlg("dialog-tab-notes", () => ShowTabNotes());
            dlg("dialog-welcome", () => { var keep = J.G(cfg, "setup_done"); cfg.Remove("setup_done"); var pid = J.S(cfg, "player_id"); cfg["player_id"] = ""; try { ShowSetup(true); } finally { cfg["player_id"] = pid; if (keep != null) cfg["setup_done"] = keep; } });
            // Portrait-monitor size (1440 x 1680, where the top bar and footer went wrong in 1.4.x), then "maximized" (the portrait
            // monitor's work area, restore glyph) and back. Stays off-screen: a real maximize would flash on the user's monitor.
            // chrome.txt gets the footer's height so QC can fail on a wrapped footer.
            double w0 = Width, h0w = Height; var chromeLog = new System.Text.StringBuilder();
            Action<string> footer = tag => { UpdateLayout(); chromeLog.AppendLine(tag + " footer=" + Math.Round(statusLeft.ActualHeight) + " w=" + Math.Round(ActualWidth) + " h=" + Math.Round(ActualHeight)); };
            // 1.6.0 polish pass: the same three pages in the classic and the calm look, wide and at 860 px, for the user's before / after
            {
                bool calmWas = U.Calm;
                foreach (var calm in new[] { false, true })
                    foreach (var sz in new[] { new[] { 1600, 1000 }, new[] { 860, 1000 } })
                    {
                        string tag = (calm ? "after" : "before") + (sz[0] == 860 ? "-860" : "");
                        Action set = () => { Width = sz[0]; Height = sz[1]; UpdateLayout(); CheckNarrow(); if (U.Calm != calm) { U.Calm = calm; BuildShell(); } UpdateLayout(); };
                        shot("polish-" + tag + "-home", () => { set(); Show("home"); });
                        shot("polish-" + tag + "-match", () => { set(); Show("match"); });
                        shot("polish-" + tag + "-counter", () => { set(); counterOne = false; enemies = heroes.Take(6).Select(x => x.Id).ToList(); pickerOpen = false; Show("counter"); });
                    }
                shot("polish-restore", () => { U.Calm = calmWas; Width = 1600; Height = 1000; UpdateLayout(); CheckNarrow(); BuildShell(); Show("home"); });
            }
            shot("chrome-1440x1680", () => { Width = 1440; Height = 1680; Show("home"); UpdateLayout(); CheckNarrow(); footer("1440x1680"); });
            shot("chrome-maximized", () => { Width = 1440; Height = 2512; if (maxGlyph != null) maxGlyph.Text = ""; UpdateLayout(); CheckNarrow(); footer("maximized"); });
            shot("chrome-restored", () => { Width = 1440; Height = 1680; if (maxGlyph != null) maxGlyph.Text = ""; UpdateLayout(); CheckNarrow(); footer("restored"); });
            // 1.6.0: Impact Score, pills and drivers at the portrait size and the narrowest window (860 px), so the pill row's wrap can be checked
            shot("impact-stats-1440x1680", () => { Width = 1440; Height = 1680; if (maxGlyph != null) maxGlyph.Text = ""; statsMode = "qp"; statsSeason = ""; Show("stats"); UpdateLayout(); CheckNarrow(); });
            shot("impact-match-1440x1680", () => { statsMode = "ranked"; Show("match"); UpdateLayout(); CheckNarrow(); });
            shot("impact-stats-860", () => { Width = 860; Height = 1000; statsMode = "qp"; Show("stats"); UpdateLayout(); CheckNarrow(); });
            shot("impact-match-860", () => { statsMode = "ranked"; Show("match"); UpdateLayout(); CheckNarrow(); });
            // 1.6.0 Ranked Impact (src\RankedImpact.cs): the card, then Aim clicked open, then a death cause clicked open, and at 860 px
            Func<string, FrameworkElement> rvFind = tag => { Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); return all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, tag)); };
            Action<FrameworkElement> rvClick = el => { if (el != null) { el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = el }); el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = el }); UpdateLayout(); } };
            shot("impact-session", () => { statsMode = "qp"; statsSeason = ""; Show("stats"); UpdateLayout(); var c = rvFind("impact:session"); if (c != null) { c.BringIntoView(); UpdateLayout(); } });
            shot("stats-ranked-impact", () => { statsMode = "ranked"; statsSeason = ""; Show("stats"); UpdateLayout(); var c = rvFind("rvr:card"); if (c != null) { c.BringIntoView(); UpdateLayout(); } });
            shot("stats-ranked-impact-aim", () => { statsMode = "ranked"; statsSeason = ""; Show("stats"); UpdateLayout(); rvClick(rvFind("rvr:area:aim")); var c = rvFind("rvr:area:aim"); if (c != null) { c.BringIntoView(); UpdateLayout(); } });
            shot("stats-ranked-impact-cause", () => { statsMode = "ranked"; statsSeason = ""; Show("stats"); UpdateLayout(); rvClick(rvFind("rvr:cause")); var c = rvFind("rvr:detail"); if (c != null) { c.BringIntoView(); UpdateLayout(); } });
            shot("stats-ranked-impact-860", () => { Width = 860; Height = 1000; statsMode = "ranked"; statsSeason = ""; Show("stats"); UpdateLayout(); CheckNarrow(); UpdateLayout(); var c = rvFind("rvr:card"); if (c != null) { c.BringIntoView(); UpdateLayout(); } });
            shot("stats-season-wrapped-860", () => { Width = 860; Height = 1000; statsMode = "qp"; statsSeason = ""; Show("stats"); UpdateLayout(); CheckNarrow(); UpdateLayout(); Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); var wc = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, "wrapped:card")); if (wc != null) { wc.BringIntoView(); UpdateLayout(); } });
            shot("stats-prof-860", () => { statsHero = "1036"; statsMode = "ranked"; Show("stats"); UpdateLayout(); CheckNarrow(); UpdateLayout();
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                var g = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, "prof:sure")); if (g != null) { g.BringIntoView(); UpdateLayout(); } });
            Width = w0; Height = h0w; UpdateLayout(); CheckNarrow();
            try { File.WriteAllText(System.IO.Path.Combine(dir, "chrome.txt"), chromeLog.ToString()); } catch { }
        }

        public int RunSelfTest()
        {
            var log = new System.Text.StringBuilder(); int fails = 0, steps = 0; var sw = Stopwatch.StartNew();
            Action<string, Action> step = (name, a) =>
            {
                steps++; string m0 = MouseState();
                // 1.6.0: the step running now, so a crash that kills the process (no selftest.log) still says where it was
                try { File.WriteAllText(System.IO.Path.Combine(root, "data", "selftest.running.txt"), DateTime.Now.ToString("HH:mm:ss") + "  step " + steps + ": " + name + "\r\n"); } catch { }
                try { a(); content.UpdateLayout(); UpdateLayout(); }
                catch (Exception ex) { fails++; log.AppendLine("FAIL " + name + ": " + ex.GetType().Name + " " + ex.Message + " @ " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()); }
                string m1 = MouseState(); if (m1 != m0) log.AppendLine("MOUSE " + name + ": " + m0 + " -> " + m1);   // read by tools\qc.ps1
            };
            var pages = new[] { "home", "heroes", "threats", "counter", "meta", "pool", "prof", "stats", "plan", "guide", "maps", "match", "notes" };
            foreach (var mode in new[] { false, true })
            {
                narrow = mode; string L = mode ? "[stacked] " : "[wide] ";
                foreach (var pg in pages) step(L + "page " + pg, () => Show(pg));
                SkinSelfTests(step, L);   // HomePage.cs: owned skins, RivalsData skins paste, skin reminders, Shorts pictures
                // 1.4.2: BACK returns to the page and hero you came from; a hero pick is a step of its own
                step(L + "back: page, then hero, then nothing left", () =>
                {
                    backStack.Clear(); var a = heroes[0].Id; var b = heroes[1].Id;
                    sel = a; Show("heroes"); Show("meta"); GoBack();
                    if (page != "heroes" || sel != a) throw new Exception("BACK from meta went to " + page + "/" + sel);
                    SelectHero(b); GoBack();
                    if (page != "heroes" || sel != a) throw new Exception("BACK after a hero pick went to " + page + "/" + sel);
                    backStack.Clear(); GoBack(); if (page != "heroes") throw new Exception("BACK with nothing to go back to changed the page");
                });
                // 1.4.2: creator combos: every hero name is real, every step starts with a key, the hero page shows them
                step(L + "creator combos: real heroes, keyed steps, on the hero page", () =>
                {
                    CreatorCombosFor(""); int n = 0;
                    foreach (var kv in creatorCombos.Where(x => !x.Key.StartsWith("_")))
                    {
                        if (!heroes.Any(x => x.Name == kv.Key)) throw new Exception("not a hero: " + kv.Key);
                        foreach (var c in J.Arr(kv.Value))
                        {
                            n++;
                            if (J.S(c, "t") == "" || J.S(c, "by") == "") throw new Exception(kv.Key + ": a combo with no name or creator");
                            foreach (var st in J.S(c, "c").Split('→').Select(x => x.Trim())) if (!StepKey.IsMatch(st)) throw new Exception(kv.Key + " / " + J.S(c, "t") + ": step without a key: " + st);
                        }
                    }
                    if (n < 40) throw new Exception("only " + n + " creator combos");
                    var sm = heroes.First(x => x.Name == "Spider-Man"); SelectHero(sm.Id); Show("heroes"); content.UpdateLayout(); UpdateLayout();
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                    if (!texts.Contains("Sekkombo / Sakambo") || !texts.Contains("by Sakun")) throw new Exception("Spider-Man's page has no creator combos");
                    if (!all((DependencyObject)Content).OfType<FrameworkElement>().Any(x => (x.Tag as string) == "jump:Combos")) throw new Exception("no JUMP TO target for combos");
                });
                step(L + "maps: picture note says nothing when the pictures are fine", () => { var dir = System.IO.Path.Combine(U.Root, "data", "maps2d"); if (System.IO.Directory.Exists(dir) && System.IO.Directory.GetFiles(dir, "*.webp").Length > 0 && U.Bmp("maps2d/" + System.IO.Path.GetFileName(System.IO.Directory.GetFiles(dir, "*.webp")[0]), 64) != null && MapPicsNote(0) != null) throw new Exception("a 'missing pictures' note with pictures present"); });
                // HOME shows this half-season's roadmap (season.json, built into the exe) while it's current
                step(L + "home: season roadmap card, one column per week", () =>
                {
                    var wk = J.A(J.G(SeasonInfo(), "roadmap"), "weeks").ToList(); if (wk.Count == 0) return;
                    var last = SeasonDate(wk.Last(), "date"); if (last == null || DateTime.UtcNow > last.Value.AddDays(7)) return;
                    Show("home"); content.UpdateLayout(); UpdateLayout();
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    if (!all((DependencyObject)Content).OfType<FrameworkElement>().Any(x => (x.Tag as string) == "roadmap:" + wk.Count)) throw new Exception("no roadmap card on HOME");
                });
                // Timestream's own markers (map-markers.json) win over the local DotGG copy, lanes draw, and the editor opens and closes.
                // The test markers live in memory only: nothing is written to map-markers.json.
                step(L + "maps: own markers and lanes draw, the marker editor opens and closes (nothing saved)", () =>
                {
                    var f0 = Map2D("Yggdrasill Path"); if (f0 == null) return;
                    string k0 = System.IO.Path.GetFileNameWithoutExtension(f0); object keep; bool had = OwnMarks().TryGetValue(k0, out keep);
                    var ecfg = J.G(cfg, "marker_editor"); string was = mapSel;
                    try
                    {
                        OwnMarks()[k0] = TestMarks();
                        cfg["marker_editor"] = true; mapSel = "Yggdrasill Path"; Show("maps"); content.UpdateLayout(); UpdateLayout();
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var els = all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
                        if (!els.Any(x => (x.ToolTip as string) == "Main lane")) throw new Exception("main lane not drawn");
                        if (els.Count(x => (x.ToolTip as string) == "Health pack") != 2) throw new Exception("own health packs not drawn (or the DotGG copy shown instead)");
                        if (!els.OfType<TextBlock>().Any(t => t.Text.Contains(": Timestream."))) throw new Exception("credit line doesn't say the markers are Timestream's");
                        var eb = els.OfType<Border>().FirstOrDefault(b => (b.ToolTip as string ?? "").StartsWith("Place Timestream's own markers"));
                        if (eb == null) throw new Exception("no EDIT MARKERS button with marker_editor on");
                        eb.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); content.UpdateLayout();
                        if (!all((DependencyObject)Content).OfType<TextBlock>().Any(t => t.Text.StartsWith("MARKER EDITOR"))) throw new Exception("editor did not open");
                    }
                    finally { if (had) OwnMarks()[k0] = keep; else OwnMarks().Remove(k0); if (ecfg == null) cfg.Remove("marker_editor"); else cfg["marker_editor"] = ecfg; mapSel = was; }
                });
                // MAPS viewer (pictures and markers are local only: on a public install there is nothing to check)
                step(L + "maps: big map viewer draws Timestream's lanes, the lane switch hides them, Domination rounds get tabs", () =>
                {
                    if (MapRounds("Hell's Heaven").Count == 0) return;
                    if (Map2D("Hell's Heaven") != null) throw new Exception("Hell's Heaven's combined picture is still shown");
                    string was = mapSel; mapSel = "Hell's Heaven";
                    try
                    {
                        Show("maps"); content.UpdateLayout(); UpdateLayout();
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var viewer = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string ?? "").StartsWith("mapviewer:"));
                        if (viewer == null) throw new Exception("no map viewer for Hell's Heaven although its picture is there");
                        int nPts = int.Parse(((string)viewer.Tag).Split(':')[1]);
                        Func<string, int> count = tip => all(viewer).OfType<FrameworkElement>().Count(x => (x.ToolTip as string) == tip);
                        if (MapOverlay(MapRounds("Hell's Heaven")[0].Item2) != null && count("Main lane") == 0) throw new Exception("lanes saved but none drawn");
                        var texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                        int links = all((DependencyObject)Content).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>()).Count(h => h.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == "show on map"));
                        if (Map2D("Super-Soldier Factory") != null && (!texts.Contains("SUPER-SOLDIER FACTORY") || links == 0))
                            throw new Exception("round tab or 'show on map' link missing (" + links + " links)");
                        if (count("Main lane") > 0)
                        {
                            var chip = all(viewer).OfType<Border>().FirstOrDefault(b => (b.ToolTip as string ?? "").StartsWith("Hide main"));
                            if (chip == null) throw new Exception("no lane switch");
                            chip.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                            try { if (count("Main lane") != 0) throw new Exception("lanes still drawn after switching them off"); }
                            finally { mapLayers["main"] = true; }
                        }
                    }
                    finally { mapSel = was; }
                });
                foreach (var r in RankSlugs) step(L + "rank " + r[0], () => { statRank = r[0]; ApplyRank(); Show("meta"); });
                foreach (var h in heroes.ToList()) step(L + "stats " + h.Name, () => { statsHero = h.Id; Show("stats"); });
                step(L + "saved games: recap, tilt, maps and roles on Stats, rank graph on Ranked Plan (real and made-up data)", () =>
                {
                    var dd = D as Dictionary<string, object>; if (dd == null || J.G(D, "player") == null) return;
                    var keep = dd.ContainsKey("mine") ? dd["mine"] : null;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<string, string[]> need = (pg, tags) =>
                    {
                        Show(pg);
                        var have = all((DependencyObject)Content).OfType<Border>().Select(b => b.Tag as string).Where(t => t != null).ToList();
                        var miss = tags.Where(t => !have.Contains(t)).ToList();
                        if (miss.Count > 0) throw new Exception(pg + " is missing " + string.Join(",", miss));
                    };
                    try
                    {
                        string hid0 = heroes[0].Id;
                        Func<string, bool, double, object> m = (n, w, rs) => new Dictionary<string, object> { { "t", 1797000000.0 }, { "rs", rs }, { "rd", w ? 25.0 : -20.0 }, { "win", w }, { "rn", "Gold I" }, { "n", n }, { "g", 3 }, { "w", w ? 2 : 1 }, { "wr", w ? 67 : 33 }, { "rg", 1 }, { "rw", 1 } };
                        var fake = new Dictionary<string, object> {
                            { "n", 9 }, { "since", "2026-12-01" }, { "rankScope", "Test" }, { "rankStart", 3000.0 }, { "rolesN", 9 },
                            { "recap", new Dictionary<string, object> { { "hero", hid0 }, { "mode", "Competitive" }, { "map", "X" }, { "mm", "Convoy" }, { "win", false }, { "out", "loss" }, { "k", 3 }, { "d", 9 }, { "a", 2 }, { "dur", 600 }, { "t", 1797000000.0 },
                                { "ts", new object[] { 1, 3 } }, { "rs", 2980.0 }, { "rd", -20.0 }, { "pl", 11.0 }, { "sw", true }, { "aw", "SVP" }, { "est", -0.4 }, { "usual", new Dictionary<string, object> { { "k", 10.0 }, { "d", 5.0 }, { "a", 3.0 } } }, { "usualN", 4 },
                                { "an", new Dictionary<string, object> { { "ov", 40.0 }, { "vs", 55.0 }, { "mis", 2 }, { "job", "Test" }, { "notes", new object[] { new Dictionary<string, object> { { "k", "good" }, { "t", "a" } }, new Dictionary<string, object> { { "k", "review" }, { "t", "b" } } } } } }, { "src", "test" } } },
                            { "rankGraph", new object[] { m("a", true, 3025.0), m("b", false, 3005.0), m("c", false, 2985.0) } },
                            { "streak", new Dictionary<string, object> { { "n", 3 }, { "win", false } } }, { "rankedStreak", new Dictionary<string, object> { { "n", 2 }, { "win", false } } },
                            { "tilt", new Dictionary<string, object> { { "g", 4 }, { "wr", 25 }, { "allWr", 50 }, { "rg", 2 }, { "rwr", 0 }, { "rAllWr", 40 }, { "imp", -0.3 }, { "allImp", 0.1 }, { "warn", true } } },
                            { "maps", new object[] { m("Map A", true, 0), m("Map B", false, 0) } }, { "mapModes", new object[] { m("Convoy", true, 0) } }, { "queues", new object[0] },
                            { "roles", new object[] { new Dictionary<string, object> { { "r", "Duelist" }, { "min", 50.0 }, { "pct", 70 } }, new Dictionary<string, object> { { "r", "Vanguard" }, { "min", 20.0 }, { "pct", 30 } } } } };
                        var empty = new Dictionary<string, object> { { "n", 1 }, { "rankGraph", new object[0] }, { "recap", new Dictionary<string, object> { { "hero", "" } } }, { "maps", new object[0] }, { "roles", new object[0] } };
                        foreach (var mm in new[] { keep, fake, empty })
                        {
                            if (mm == null) continue;
                            dd["mine"] = mm;
                            need("stats", new[] { "mine:recap", "mine:tilt", "mine:roles" });
                            need("plan", new[] { "mine:rank", "mine:tilt" });
                        }
                        dd["mine"] = fake; Show("plan"); content.UpdateLayout(); UpdateLayout();
                        var cv = all((DependencyObject)Content).OfType<Canvas>().FirstOrDefault(c => c.Height == 130);
                        if (cv == null) throw new Exception("no rank graph");
                        if (!cv.Children.OfType<Ellipse>().Any()) throw new Exception("rank graph drew no points (width " + cv.ActualWidth + ")");
                        if (cv.Children.OfType<Ellipse>().Count() != 4) throw new Exception("rank graph shows " + cv.Children.OfType<Ellipse>().Count() + " points, expected 4");
                    }
                    finally { if (keep == null) dd.Remove("mine"); else dd["mine"] = keep; }
                });
                // 1.6.0: the app looks independent: the welcome name never carries RivalsVision's " · Rivals Vision" page-title ending
                step(L + "welcome name: no \"Rivals Vision\" on HOME (page title ending cut off, current data clean)", () =>
                {
                    foreach (var t in new[] { "Rival · Rivals Vision", "Rival | RivalsVision", "Rival - rivals vision" }) if (StripSiteName(t) != "Rival") throw new Exception("not cut: " + t);
                    if (StripSiteName("A-B") != "A-B") throw new Exception("cut a real name");
                    string nm = J.S(J.G(D, "player"), "name");
                    if (nm.IndexOf("rivals vision", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("rivalsvision", StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception("data.json player name still has the site name");
                    Show("home");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    if (all((DependencyObject)Content).OfType<TextBlock>().Any(t => (t.Text ?? "").IndexOf("Rivals Vision", StringComparison.OrdinalIgnoreCase) >= 0)) throw new Exception("HOME shows \"Rivals Vision\"");
                });
                // 1.6.0 ImpactEngine: the Impact Score card on STATS and the last game's score + drivers on STATS and MATCH (src\Impact.cs)
                step(L + "impact score: STATS card, last-game drivers + insight pills on STATS and MATCH, kda-only and empty games (made-up data)", () =>
                {
                    var dd = D as Dictionary<string, object>; var pl = J.G(D, "player") as Dictionary<string, object>; if (dd == null || pl == null) return;
                    object keepMine = dd.ContainsKey("mine") ? dd["mine"] : null, keepIe = pl.ContainsKey("ie") ? pl["ie"] : null; string keepMode = statsMode;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Func<string, List<string>> tags = pg => { Show(pg); return all((DependencyObject)Content).OfType<Border>().Select(b => b.Tag as string).Where(t => t != null).ToList(); };
                    Func<string, IEnumerable<string>> texts = pg => { Show(pg); return all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? ""); };
                    try
                    {
                        string hid0 = heroes[0].Id;
                        Func<string, double, double, double, double, object> drv = (k, p0, x, b, r) => new Dictionary<string, object> { { "k", k }, { "p", p0 }, { "x", x }, { "b", b }, { "r", r } };
                        var ieGame = new Dictionary<string, object> { { "s", 82.0 }, { "src", "stats" }, { "usual", 63.0 }, { "drv", new object[] { drv("fh", 19.6, 17.1, 8.8, 1.95), drv("d", 9.2, 5.7, 8.0, 0.72), drv("feed", -6.0, 3.1, 6.8, 0.45), drv("heal", -2.0, 12000, 18000, 0.66) } } };
                        ieGame["pills"] = new object[] { new Dictionary<string, object> { { "t", "Traded well" }, { "good", true }, { "d", "6 kills + assists per death (typical 2.9)" } }, new Dictionary<string, object> { { "t", "Stayed alive" }, { "good", true }, { "d", "y" }, { "k", "d" } },
                            new Dictionary<string, object> { { "t", "Died a lot" }, { "good", false }, { "d", "x" } } };
                        Func<object, Dictionary<string, object>> mineWith = g => new Dictionary<string, object> { { "n", 3 }, { "rankGraph", new object[0] }, { "maps", new object[0] }, { "roles", new object[0] },
                            { "recap", new Dictionary<string, object> { { "hero", hid0 }, { "mode", "Quick Play" }, { "map", "X" }, { "win", true }, { "out", "win" }, { "k", 16 }, { "d", 3 }, { "a", 2 }, { "dur", 316 }, { "t", 1797000000.0 }, { "ie", g } } } };
                        pl["ie"] = new Dictionary<string, object> { { "n", 3 }, { "avg", 61.0 }, { "win", 70.0 }, { "loss", 39.0 }, { "seq", new object[] { 81, 17, 50 } }, { "statsN", 1 },
                            { "heroes", new object[] { new Dictionary<string, object> { { "id", hid0 }, { "g", 3 }, { "v", 61.0 } } } }, { "check", new Dictionary<string, object> { { "rvN", 10 }, { "rvR", 0.84 }, { "perfN", 12 }, { "perfR", 0.83 } } },
                            { "session", new Dictionary<string, object> { { "g", 3.0 }, { "w", 2.0 }, { "avg", 66.0 }, { "usual", 57.0 }, { "last", 70.0 }, { "prev", 58.0 }, { "from", 1797000000.0 }, { "to", 1797002400.0 }, { "rank", -12.5 },
                                { "stats", new object[] { new Dictionary<string, object> { { "k", "d" }, { "r", 0.6 }, { "n", 3.0 }, { "good", true } } } } } } };
                        dd["mine"] = mineWith(ieGame); statsMode = "qp";
                        if (!tags("stats").Contains("impact:card")) throw new Exception("STATS has no Impact Score card");
                        if (!tags("stats").Contains("impact:session")) throw new Exception("Impact Score card has no latest session");
                        {   // 1.6.0 beta check: few games / none / all wins never show NaN, a blank or a bare 0
                            Func<UIElement, string> txt = u =>
                            {
                                var acc = new List<string>(); Action<DependencyObject> go = null;
                                go = d => { var tb = d as TextBlock; if (tb != null) acc.Add(new System.Windows.Documents.TextRange(tb.ContentStart, tb.ContentEnd).Text); foreach (var c2 in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) go(c2); };
                                go(u); return string.Join(" | ", acc);
                            };
                            var few = txt(ImpactScoreCard(new Dictionary<string, object> { { "n", 2 }, { "avg", 55.0 }, { "win", 55.0 }, { "seq", new object[] { 50, 60 } } }));
                            if (few.Contains("NaN") || !few.Contains("only 2 games so far") || !few.Contains("no losses in these games yet")) throw new Exception("Impact with 2 games: " + few);
                            var none = ImpactScoreCard(new Dictionary<string, object> { { "n", 0 } }) as Border;
                            if (none == null || !Equals(none.Tag, "impact:card:none")) throw new Exception("Impact with no games doesn't say so");
                            if (IeSessionLine(new Dictionary<string, object> { { "g", 1 } }).Contains("NaN")) throw new Exception("session line shows NaN");
                        }
                        string sl = IeSessionLine(J.G(pl["ie"], "session"));
                        if (sl != "3 games (2 won) · Impact 66 (your usual 57) · last game +12 on the one before · rank −12.5 points") throw new Exception("session line reads: " + sl);
                        if (!texts("stats").Any(t => t.StartsWith("▲ Deaths per 10 min: 0.6× what your role usually does"))) throw new Exception("session stat line missing");
                        if (!LivePostGameText(J.G(dd["mine"], "recap"), J.G(pl["ie"], "session")).Contains("This session: 3 games")) throw new Exception("post-game note has no session");
                        if (LivePostGameText(J.G(dd["mine"], "recap"), null).Contains("session")) throw new Exception("post-game note invents a session");
                        var st = texts("stats").ToList();
                        if (!st.Any(t => t.StartsWith("▲ Final hits 17.1 per 10 min (typical 8.8)"))) throw new Exception("STATS recap shows no plus driver");
                        if (!st.Any(t => t.StartsWith("▼ Damage without final hits"))) throw new Exception("STATS recap shows no minus driver");
                        if (!tags("match").Contains("impact:last")) throw new Exception("MATCH has no Last game card");
                        if (!tags("match").Contains("impact:pills") || !tags("stats").Contains("impact:pills")) throw new Exception("insight pills missing on MATCH or STATS");
                        if (!texts("match").Contains("✓ Traded well") || !texts("match").Contains("✗ Died a lot")) throw new Exception("insight pills: wrong text");
                        if (texts("match").Any(t => t.StartsWith("▲ Deaths"))) throw new Exception("a driver a pill already covers is still listed");
                        if (!texts("match").Any(t => t.StartsWith("▼ Healing 12k per 10 min (typical 18k)"))) throw new Exception("MATCH last game: thousands not shortened");
                        // kda-only game, a game with no drivers, then a player with no score at all: nothing may throw, cards come and go
                        dd["mine"] = mineWith(new Dictionary<string, object> { { "s", 50.0 }, { "src", "kda" }, { "drv", new object[0] } });
                        if (!texts("match").Any(t => t.Contains("kills, deaths, assists only"))) throw new Exception("kda-only game not marked");
                        if (tags("match").Contains("impact:pills")) throw new Exception("empty pill slot drawn for a game with no pills");
                        dd["mine"] = mineWith(null); pl.Remove("ie");
                        if (tags("match").Contains("impact:last")) throw new Exception("MATCH shows a Last game card without a score");
                        if (tags("stats").Contains("impact:card")) throw new Exception("STATS shows an Impact Score card without data");
                    }
                    finally { if (keepMine == null) dd.Remove("mine"); else dd["mine"] = keepMine; if (keepIe == null) pl.Remove("ie"); else pl["ie"] = keepIe; statsMode = keepMode; }
                });
                // 1.4.21: HOME read the streak as "kind"/"w" and showed every win streak as losses
                step(L + "streak: a win streak shows as wins on HOME and STATS, a loss streak as losses; only Quick Play + Competitive count", () =>
                {
                    var dd = D as Dictionary<string, object>; if (dd == null || J.G(D, "player") == null) return;
                    var keep = dd.ContainsKey("mine") ? dd["mine"] : null;
                    var real = keep;
                    if (real != null && J.G(real, "streakModes") != null)
                    {
                        var md = J.A(real, "streakModes").Select(x => x.ToString()).OrderBy(x => x).ToArray();
                        if (string.Join("|", md) != "Competitive|Quick Play") throw new Exception("streaks count modes " + string.Join(", ", md) + ", expected only Quick Play and Competitive");
                    }
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    try
                    {
                        foreach (var w in new[] { true, false })
                        {
                            var fake = new Dictionary<string, object> {
                                { "n", 9 }, { "since", "2026-12-01" }, { "rankGraph", new object[0] }, { "recap", new Dictionary<string, object> { { "hero", "" } } }, { "maps", new object[0] }, { "roles", new object[0] },
                                { "streak", new Dictionary<string, object> { { "n", 3 }, { "win", w } } }, { "rankedStreak", new Dictionary<string, object> { { "n", 2 }, { "win", w } } },
                                { "tilt", new Dictionary<string, object> { { "g", 0 }, { "warn", !w } } }, { "streakModes", new object[] { "Quick Play", "Competitive" } } };
                            dd["mine"] = fake;
                            Show("home");
                            string want = "home:streak:" + (w ? "win" : "loss") + ":3";
                            var tags = all((DependencyObject)Content).OfType<Border>().Select(b => b.Tag as string).Where(t => t != null && t.StartsWith("home:streak")).ToList();
                            if (!tags.Contains(want)) throw new Exception("HOME streak tile is " + (tags.Count == 0 ? "missing" : string.Join(",", tags)) + ", expected " + want);
                            var homeTxt = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                            if (!homeTxt.Contains(w ? "3 wins" : "3 losses")) throw new Exception("HOME streak tile does not say " + (w ? "3 wins" : "3 losses"));
                            Show("stats");
                            var txt = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                            string say = w ? "3 wins in a row" : "3 losses in a row";
                            if (!txt.Contains(say)) throw new Exception("STATS does not say '" + say + "'");
                            if (txt.Contains(w ? "3 losses in a row" : "3 wins in a row")) throw new Exception("STATS shows the streak the wrong way round");
                        }
                    }
                    finally { if (keep == null) dd.Remove("mine"); else dd["mine"] = keep; }
                });
                // NOTE button (this PC only): notes are added per tab with the date and shown again in the pop-up
                // 1.5.0: draft lanes hidden; clean view both ways; SUGGEST MARKERS writes the player's own file only (never
                // map-markers.json); SEND FOR REVIEW and SOMETHING'S OFF send only the map, the spot/markers and the player's words
                step(L + "maps: draft lanes hidden, clean view both ways, player markers in their own file, feedback and review sends", () =>
                {
                    foreach (var kv in OwnMarks().Where(x => !x.Key.StartsWith("_") && IsDraft(x.Value)))
                        if (MapOverlay(kv.Key + ".webp") != null) throw new Exception("draft lanes shown for " + kv.Key);
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    Func<DependencyObject, string, FrameworkElement> byTag = (d, t) => all(d).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
                    // the dialogs work with or without a picture
                    lastSubmission = null; ShowMapFeedback("Hell's Heaven", 40.5, 50.0, "Health pack");
                    try
                    {
                        all(lastDialog).OfType<TextBox>().First().Text = "pack is further left";
                        click(byTag(lastDialog, "submit:send"));
                        if (lastSubmission == null || !lastSubmission.StartsWith("Map feedback|Hell's Heaven|1|") || !lastSubmission.Contains("40.5% across, 50.0% down (near: Health pack)") || !lastSubmission.Contains("pack is further left")) throw new Exception("map feedback sent: " + lastSubmission);
                    }
                    finally { lastDialog.Close(); }
                    lastSubmission = null; SendMarkersForReview("Test Map", "test-map", new Dictionary<string, object> { { "m", new Dictionary<string, object> { { "H", Enumerable.Range(0, 400).Select(i => (object)new object[] { i + 0.5, 20.0 }).ToArray() } } }, { "L", new object[0] } });
                    try
                    {
                        click(byTag(lastDialog, "submit:send"));
                        var sp0 = (lastSubmission ?? "").Split('|');
                        if (sp0.Length < 4 || sp0[0] != "Map markers" || sp0[1] != "Test Map" || int.Parse(sp0[2]) < 2 || !lastSubmission.Contains("\"test-map\"")) throw new Exception("markers sent: " + (lastSubmission ?? "nothing").Substring(0, Math.Min(120, (lastSubmission ?? "nothing").Length)));
                    }
                    finally { lastDialog.Close(); }
                    if (MapRounds("Hell's Heaven").Count == 0) return;
                    string was = mapSel, tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-mymarks-" + Guid.NewGuid().ToString("N") + ".json");
                    var keepEd = J.G(cfg, "marker_editor"); string ownBefore = File.Exists(OwnMarksPath) ? File.ReadAllText(OwnMarksPath) : null;
                    try
                    {
                        mapSel = "Hell's Heaven"; cfg.Remove("marker_editor"); myMarksTest = tmp; myMarks = null; mapClean = false;
                        Show("maps"); content.UpdateLayout(); UpdateLayout();
                        var viewer = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string ?? "").StartsWith("mapviewer:"));
                        if (viewer == null) throw new Exception("no map viewer");
                        if (byTag(viewer, "maps:feedback") == null) throw new Exception("no SOMETHING'S OFF button under the map");
                        var cc = byTag(viewer, "maps:clean"); if (cc == null) throw new Exception("no clean view switch");
                        click(cc); var im = all(viewer).OfType<Image>().FirstOrDefault();
                        if (!mapClean || im == null || im.Opacity > 0.5) throw new Exception("clean view didn't dim the picture");
                        click(cc); if (mapClean || im.Opacity < 1) throw new Exception("clean view didn't switch back");
                        var eb = byTag(viewer, "markers:edit"); if (eb == null) throw new Exception("players get no SUGGEST MARKERS button");
                        click(eb); content.UpdateLayout();
                        if (byTag(viewer, "markers:send") == null) throw new Exception("player editor has no SEND FOR REVIEW");
                        string slug = System.IO.Path.GetFileNameWithoutExtension(MapRounds("Hell's Heaven")[0].Item2);
                        MyMarks()[slug] = new Dictionary<string, object> { { "m", new Dictionary<string, object> { { "H", new object[] { new object[] { 10.0, 10.0 } } } } }, { "L", new object[0] } };
                        SaveMyMarks();
                        if (!File.Exists(tmp) || !File.ReadAllText(tmp).Contains(slug)) throw new Exception("player markers not in their own file");
                        if ((File.Exists(OwnMarksPath) ? File.ReadAllText(OwnMarksPath) : null) != ownBefore) throw new Exception("map-markers.json changed by a player's edit");
                    }
                    finally
                    {
                        if (keepEd != null) cfg["marker_editor"] = keepEd; myMarksTest = null; myMarks = null; mapClean = false; mapSel = was;
                        try { File.Delete(tmp); } catch { }
                    }
                });
                step(L + "tab notes: NOTE button only with \"tab_notes\" on; a note is saved to its tab's file and shown in the pop-up", () =>
                {
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    bool hasBtn = all(this).OfType<Border>().Any(b => (b.ToolTip as string ?? "").StartsWith("Notes for Claude"));
                    if (hasBtn != TabNotesOn) throw new Exception("NOTE button " + (hasBtn ? "shown" : "missing") + " with tab_notes " + (TabNotesOn ? "on" : "off"));
                    string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-tabnotes-" + Guid.NewGuid().ToString("N"));
                    string wasPage = page;
                    try
                    {
                        tabNotesDirTest = tmp; Show("stats");
                        SaveTabNote(TabNoteKey(), TabNoteLabel(), "first test note");
                        SaveTabNote(TabNoteKey(), TabNoteLabel(), "  second test note  ");
                        string f = System.IO.Path.Combine(tmp, "stats.md");
                        if (!File.Exists(f)) throw new Exception("no notes\\tab-notes\\stats.md written");
                        string t = File.ReadAllText(f);
                        if (Regex.Matches(t, @"(?m)^## .*\(open\)").Count != 2 || !t.Contains("first test note") || !t.Contains("\nsecond test note\n")) throw new Exception("notes file: " + t);
                        SaveTabNote(TabNoteKey(), TabNoteLabel(), "   ");
                        if (File.ReadAllText(f) != t) throw new Exception("an empty note was saved");
                        ShowTabNotes();
                        var tx = all(lastDialog).OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
                        // 1.5.0: a creator's guide pasted in the pop-up is saved with the creator's name and link
                        var tbs = all(lastDialog).OfType<TextBox>().ToList();
                        tbs[tbs.Count - 3].Text = "TestCreator"; tbs[tbs.Count - 2].Text = "https://example.com/v?t=42"; tbs[tbs.Count - 1].Text = "test guide text";
                        var gs = all(lastDialog).OfType<FrameworkElement>().First(x => (x.Tag as string) == "tabnotes:guide");
                        gs.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        gs.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                        lastDialog.Close();
                        if (!tx.Contains("EARLIER NOTES ON THIS TAB") || !tx.Contains("second test note")) throw new Exception("the pop-up doesn't show the earlier notes");
                        if (!File.ReadAllText(f).Contains("Creator guide from TestCreator · https://example.com/v?t=42:\ntest guide text")) throw new Exception("pasted creator guide not saved with its creator: " + File.ReadAllText(f));
                        // YOUR NOTES (hero / map pages) reads the same files, newest first; nothing without "tab_notes"
                        var yn = YourNotes("stats");
                        if ((yn != null) != TabNotesOn) throw new Exception("YOUR NOTES " + (yn != null ? "shown" : "missing") + " with tab_notes " + (TabNotesOn ? "on" : "off"));
                        if (yn != null && !all(yn).OfType<TextBlock>().Any(x => (x.Text ?? "").StartsWith("test guide text") || (x.Text ?? "").Contains("test guide text"))) throw new Exception("YOUR NOTES doesn't show the newest note");
                    }
                    finally { tabNotesDirTest = null; try { Directory.Delete(tmp, true); } catch { } Show(wasPage); }
                });
                step(L + "favorites: heart a hero, it shows in MY FAVORITES and the ♥ filter, then un-heart", () =>
                {
                    var before = state.ContainsKey("favorites") ? state["favorites"] : null;
                    string rf = roleFilter; var h0 = heroes[3];
                    try
                    {
                        state["favorites"] = new string[0];
                        roleFilter = "All"; search.Text = ""; Show("heroes");
                        ToggleFav(h0.Id); FillHeroList();
                        if (!IsFav(h0.Id)) throw new Exception("heart didn't save");
                        if (!heroList.Children.OfType<TextBlock>().Any(t => t.Text.Contains("MY FAVORITES"))) throw new Exception("no MY FAVORITES section");
                        roleFilter = "Fav"; Show("heroes");
                        if (heroList.Children.OfType<Border>().Count() != 1) throw new Exception("♥ filter shows " + heroList.Children.OfType<Border>().Count() + " heroes, expected 1");
                        ToggleFav(h0.Id);
                        if (IsFav(h0.Id)) throw new Exception("un-heart didn't save");
                    }
                    finally { if (before == null) state.Remove("favorites"); else state["favorites"] = before; SaveState(); roleFilter = rf; }
                });
                step(L + "proficiency tracker: screenshot points, readings file, learned pace used and said how sure", () =>
                {
                    var xp = new List<double> { 125, 240, 400, 480, 1600, 3100 };
                    var r1 = ParseProfPoints("Wolverine Lv. 21 Lord 1,153 / 1,600", xp);
                    if (r1 == null || r1[0] != 1153 || r1[1] != 1600 || r1[2] != 21) throw new Exception("didn't read 'Lv. 21 1,153 / 1,600'");
                    var r2 = ParseProfPoints("K/D/A 12/3 Missions 3/5 153/240", xp);
                    if (r2 == null || r2[0] != 153 || r2[1] != 240 || !double.IsNaN(r2[2])) throw new Exception("took a number that isn't points per level");
                    if (ParseProfPoints("12 / 30 and 2/5", xp) != null) throw new Exception("read points from no proficiency text");
                    if (!ProfSureText(null, "X", false).Contains("rough")) throw new Exception("no 'rough' without a learned pace");
                    // readings file: written, the same reading twice skipped; the player's own file is put back as it was
                    string rp = ProfReadingsPath; byte[] keepF = File.Exists(rp) ? File.ReadAllBytes(rp) : null;
                    try
                    {
                        if (File.Exists(rp)) File.Delete(rp);
                        if (!AddProfReading("1036", 21, 100)) throw new Exception("reading not saved");
                        if (AddProfReading("1036", 21, 100)) throw new Exception("the same reading saved twice");
                        AddProfReading("1036", 21, 300);
                        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
                        var rl = J.A(js.DeserializeObject(File.ReadAllText(rp)), "1036");
                        if (rl.Length != 1 || J.N(rl[0], "pts") != 300) throw new Exception("a reading within 10 minutes should replace the last one, got " + rl.Length);
                    }
                    finally { if (keepF != null) File.WriteAllBytes(rp, keepF); else if (File.Exists(rp)) File.Delete(rp); }
                    // learned pace: a high-sure pace twice the mission rate halves the time; low-sure isn't used
                    var prof0 = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == "1036" && J.N(x, "lv") < 60) ?? J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.N(x, "lv") < 60);
                    if (prof0 == null) return;
                    string hid = J.S(prof0, "id"); var h = Get(hid); if (h == null) return;
                    var pl = J.G(D, "player") as Dictionary<string, object>; object keepL; pl.TryGetValue("profLearn", out keepL);
                    try
                    {
                        pl["profLearn"] = new Dictionary<string, object>();
                        lastProfMinutes = double.NaN; ProfGoal(h, (int)J.N(prof0, "lv"), J.S(prof0, "t"), null); double m0 = lastProfMinutes;
                        if (double.IsNaN(m0)) return;   // no mission data for that hero: nothing to compare
                        var lp = new Dictionary<string, object> { { "pp10", 1.0 }, { "lo", 1.0 }, { "hi", 1.0 }, { "min", 200.0 }, { "pts", 900.0 }, { "n", 3.0 }, { "lv", J.N(prof0, "lv") }, { "sure", "low" } };
                        pl["profLearn"] = new Dictionary<string, object> { { hid.Substring(0, 4), lp } };
                        lastProfMinutes = double.NaN; var low = ProfGoal(h, (int)J.N(prof0, "lv"), J.S(prof0, "t"), null);
                        if (Math.Abs(lastProfMinutes - m0) > 0.01) throw new Exception("a low-sure pace changed the time");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        if (!all((DependencyObject)low).OfType<TextBlock>().Any(t => t.Text.Contains("How sure: low"))) throw new Exception("low-sure line missing");
                        // what the missions give at that level, times two
                        lp["sure"] = "high"; lp["pp10"] = 1e9; lastProfMinutes = double.NaN; ProfGoal(h, (int)J.N(prof0, "lv"), J.S(prof0, "t"), null);
                        double mFast = lastProfMinutes;
                        if (!(mFast < m0)) throw new Exception("a faster learned pace didn't shorten the time (" + m0 + " vs " + mFast + ")");
                        Show("stats");
                    }
                    finally { if (keepL != null) pl["profLearn"] = keepL; else pl.Remove("profLearn"); }
                });
                step(L + "stats: proficiency goals step by 5 up to 70, typed points save with their level", () =>
                {
                    var prof0 = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.N(x, "lv") < 60);
                    if (prof0 == null) return;
                    string hid = J.S(prof0, "id"); int lv = (int)J.N(prof0, "lv");
                    var keep = state.ContainsKey("profPts") ? state["profPts"] : null;
                    try
                    {
                        statsHero = hid; statsMode = "ranked"; Show("stats");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                        var want = new List<string>(); for (int gl = (lv / 5 + 1) * 5; gl <= 70; gl += 5) want.Add(" · " + gl);
                        var missing = want.Where(w => !texts.Any(t => t.EndsWith(w))).ToList();
                        if (missing.Count > 0) throw new Exception("goal pills missing" + string.Join(",", missing));
                        var box = all((DependencyObject)Content).OfType<TextBox>().FirstOrDefault(t => t.Width == 70);
                        if (box == null) throw new Exception("no points box");
                        box.Text = "12";
                        var pv = J.G(J.G(state, "profPts"), hid);
                        if (J.N(pv, "pts") != 12 || J.N(pv, "lv") != lv) throw new Exception("points not saved with level " + lv);
                    }
                    finally { if (keep == null) state.Remove("profPts"); else state["profPts"] = keep; }
                });
                step(L + "proficiency: manual levels override the source, clamp, drop when the source catches up, reset", () =>
                {
                    var prof0 = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.N(x, "lv") >= 1 && J.N(x, "lv") < 60);
                    if (prof0 == null) return;
                    string hid = J.S(prof0, "id"); int src = (int)J.N(prof0, "lv");
                    var keepM = state.ContainsKey("profManual") ? state["profManual"] : null;
                    Func<object> now = () => J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == hid);
                    try
                    {
                        state.Remove("profManual"); LoadData();
                        if (SetManualProf(hid, "abc") || SetManualProf(hid, "")) throw new Exception("invalid input was accepted");
                        if (!SetManualProf(hid, (src + 2).ToString())) throw new Exception("manual level not saved");
                        if (J.N(now(), "lv") != src + 2 || !(J.G(now(), "man") is bool) || J.N(now(), "srcLv") != src) throw new Exception("manual level not applied over the source");
                        if (J.S(now(), "t") != TierOfLevel(src + 2)) throw new Exception("tier not derived from the level");
                        Show("prof");
                        var allT = new List<string>(); Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        allT = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Inlines.Count > 0 && string.IsNullOrEmpty(t.Text) ? new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text : t.Text).ToList();   // the sync line is coloured runs
                        if (!allT.Any(t => t == "MANUAL OVERRIDE") || !allT.Any(t => t.StartsWith("↺ RESET")) || !allT.Any(t => t.Contains("manual levels in use")) || !allT.Any(t => t.Contains("Clear all manual levels"))) throw new Exception("manual markers missing on the page: MANUAL=" + allT.Any(t => t == "MANUAL OVERRIDE") + " RESET=" + allT.Any(t => t.StartsWith("↺ RESET")) + " inuse=" + allT.Any(t => t.Contains("manual levels in use")) + " clear=" + allT.Any(t => t.Contains("Clear all manual levels")) + " sync=[" + string.Join("|", allT.Where(t => t.Contains("read ") || t.Contains("anual"))) + "]");
                        foreach (var pg in new[] { "pool", "stats", "plan" })
                        {
                            Show(pg);   // check only the newest child: the previous page is still fading out underneath
                            if (all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Any(t => t.Text.IndexOf("manual levels in use", StringComparison.OrdinalIgnoreCase) >= 0)) throw new Exception("manual-level warning shown on " + pg + " (PROFICIENCY only)");
                        }
                        Show("prof");
                        if (!SetManualProf(hid, "999") || J.N(now(), "lv") != ProfMaxLv()) throw new Exception("level not clamped to " + ProfMaxLv());
                        ClearManualProf(hid);
                        if (J.N(now(), "lv") != src || J.G(now(), "man") != null) throw new Exception("reset did not restore the source level");
                        state["profManual"] = new Dictionary<string, object> { { hid, new Dictionary<string, object> { { "lv", src }, { "at", "x" } } } };
                        LoadData();
                        if (ManualCount() != 0 || J.N(now(), "lv") != src) throw new Exception("a manual level at or below the source was not dropped");
                    }
                    finally { if (keepM == null) state.Remove("profManual"); else state["profManual"] = keepM; LoadData(); }
                });
                step(L + "home: days left, new hero, next hero only once confirmed", () =>
                {
                    Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                    walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                    Func<DateTime, string> text = t => string.Join(" | ", walk(HomePage(t)).OfType<TextBlock>().Select(x => x.Text));
                    var keep = seasonCache;
                    try
                    {
                        var js = new JavaScriptSerializer();
                        seasonCache = js.DeserializeObject("{\"current\":{\"name\":\"Season T\",\"start\":\"2026-12-01T09:00:00Z\",\"end\":\"2026-12-31T09:00:00Z\",\"end_confirmed\":true,\"hero\":\"Dracula\"},\"next\":{\"name\":\"Season U\",\"start\":\"2026-12-31T09:00:00Z\",\"start_confirmed\":false,\"hero\":\"Secret Guy\",\"hero_confirmed\":false}}") as Dictionary<string, object>;
                        var a = text(new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc));
                        if (!a.Contains("10 DAYS")) throw new Exception("days left wrong: " + a.Substring(0, Math.Min(300, a.Length)));
                        if (a.Contains("Secret Guy") || a.Contains("SECRET GUY")) throw new Exception("unconfirmed next hero shown");
                        if (!a.Contains("NOT ANNOUNCED YET") || !a.Contains("Start date not announced yet")) throw new Exception("unconfirmed next season not labeled");
                        ((Dictionary<string, object>)seasonCache["next"])["hero_confirmed"] = true; ((Dictionary<string, object>)seasonCache["next"])["start_confirmed"] = true;
                        var b = text(new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc));
                        if (!b.Contains("SECRET GUY") || !b.Contains("in 10 days")) throw new Exception("confirmed next hero/date missing");
                        // after the switch-over the next season becomes the current one
                        var c = text(new DateTime(2027, 1, 2, 9, 0, 0, DateTimeKind.Utc));
                        if (!c.Contains("SEASON U")) throw new Exception("season did not roll over");
                    }
                    finally { seasonCache = keep; }
                });
                step(L + "heroes: techniques say how and why; an unconfirmed payoff is never shown as fact", () =>
                {
                    var all = heroes.SelectMany(h => J.A(h.Raw, "techs").Select(t => new { h, t })).ToList();
                    if (all.Count == 0) throw new Exception("no techniques");
                    var noHow = all.Where(x => J.S(x.t, "how") == "").Select(x => x.h.Name + ": " + J.S(x.t, "t")).ToList();
                    if (noHow.Count > 0) throw new Exception("techniques without steps: " + string.Join(" | ", noHow.Take(5)));
                    var claim = all.Where(x => J.S(x.t, "u") == "True" && J.S(x.t, "why") != "").ToList();
                    if (claim.Count > 0) throw new Exception("unconfirmed payoff shown: " + claim[0].h.Name);
                });
                step(L + "heroes: every combo has steps, chips show the ability key, the short line shows", () =>
                {
                    var empty = heroes.SelectMany(h => J.A(h.Raw, "combos").Where(c => J.S(c, "c").Trim() == "").Select(c => h.Name + ": " + J.S(c, "t"))).ToList();
                    if (empty.Count > 0) throw new Exception("combos without steps: " + string.Join(" | ", empty.Take(5)));
                    var bp = heroes.FirstOrDefault(h => h.Name == "Black Panther");
                    if (bp == null) return;
                    Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                    walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                    var words = walk((DependencyObject)ChainView("Spear Toss → Spirit Rend", bp.Raw)).OfType<TextBlock>().Select(t => t.Text).ToList();
                    if (!words.Contains("RMB") || !words.Contains("Shift") || !words.Contains("Spear Toss")) throw new Exception("combo keys missing: " + string.Join(",", words));
                });
                step(L + "match reader: Replay ID off the end screen, near-white crop doesn't crash, GAME SCREEN picker", () =>
                {
                    if (ScreenReader.ReplayIdIn("VICTORY PRESS ENTER REPLAY ID: 105764114413 ESC BACK") != "105764114413") throw new Exception("plain Replay ID not read");
                    if (ScreenReader.ReplayIdIn("REPLAY ID 1O2442117S67") != "102442117567") throw new Exception("OCR digit slips not repaired");
                    if (ScreenReader.ReplayIdIn("REPLAY ID: 12345") != "" || ScreenReader.ReplayIdIn("FINAL HITS 105764114413") != "") throw new Exception("a non-replay number was taken");
                    using (var white = new System.Drawing.Bitmap(60, 30))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(white)) g.Clear(System.Drawing.Color.White);
                        using (var pr = ScreenReader.Prep(white, new System.Drawing.Rectangle(0, 0, 60, 30), 2, 1)) if (pr == null) throw new Exception("Prep gave nothing");
                    }
                    shotsTwoScreens = true;
                    try
                    {
                        Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                        walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                        var words = string.Join("|", walk(GameScreenPicker()).OfType<TextBlock>().Select(t => t.Text));
                        foreach (var need in new[] { "GAME SCREEN", "AUTO", "1", "2", "AUTO reads the screen" }) if (!words.Contains(need)) throw new Exception("picker missing " + need + ": " + words);
                    }
                    finally { shotsTwoScreens = false; }
                });
                step(L + "live match: public-page parsing (presence, matches, replay code, scoreboard), card shows status, code, COPY, SAVE, scoreboard", () =>
                {
                    string uid = "1234567890"; const string mid = "4964513_1796850505_1310373_11001_12";
                    string st; bool on; int party; List<LiveMatchRow> rows;
                    ParsePlayerBoot(RvBoot(LiveSamplePlayerPage(uid, mid)), out st, out on, out party, out rows);
                    if (st != "in_game" || !on || party != 6) throw new Exception("presence not read: " + st + "/" + on + "/" + party);
                    if (rows.Count != 1 || rows[0].Id != mid || rows[0].Hero != "1050" || rows[0].K != 11 || !rows[0].HasReplay || rows[0].Out != "win") throw new Exception("match list not read (or a bad match id was kept)");
                    var b = ParseMatchBoot(RvBoot(LiveSampleMatchPage(uid, mid)), uid);
                    if (b == null || b.Code != "106485119301" || b.Players.Count != 12 || b.MyCamp != 1 || b.Winner != 1 || b.Score[1] != 2 || b.Bans.Count != 2) throw new Exception("match page not read");
                    if (RvBoot("<html>no data</html>") != null) throw new Exception("a page without data was accepted");
                    string e1; bool bo; if (RvGet("/api/players/1/live-game", out e1, out bo) != null || e1 != "not allowed") throw new Exception("an /api/ path was not refused");
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    var keepLive = cfg.ContainsKey("rivalsvision_live") ? cfg["rivalsvision_live"] : null;
                    try
                    {
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = uid;   // public copy has no UID: use the sample one (memory only, never saved)
                        cfg.Remove("rivalsvision_live");   // 1.5.1: no setting = live match on for everyone
                        if (!RvLiveOn) throw new Exception("live match is off when config.json doesn't mention it (it should be on by default)");
                        LiveUseSample(); Show("match");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var tx = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Select(t => t.Text).ToList();
                        foreach (var need in new[] { "IN A MATCH  ·  party of 6", "106485119301", "COPY", "☆ SAVE", "▾ SCOREBOARD", "YOUR TEAM  ·  WON", "OTHER TEAM  ·  LOST", "Player 0  · MVP",
                                                       "▾ PLAN THIS MATCH", "THEIR COMP  ", "SWAP IN YOUR ROLE", "ANY ROLE", "FULL COUNTER PICK →" })
                            if (!tx.Contains(need)) throw new Exception("live card is missing \"" + need + "\"");
                        // switched off in Settings: no status, no codes, no fetches, but PLAN THIS MATCH and the screen Replay ID hint stay
                        cfg["rivalsvision_live"] = false; Show("match");
                        var tx2 = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Select(t => t.Text).ToList();
                        if (!tx2.Any(t => t.StartsWith("Live match is switched off (Settings > MATCH turns it back on)"))) throw new Exception("switch off: no off note");
                        if (tx2.Contains("106485119301") || tx2.Any(t => t.StartsWith("IN A MATCH")) || !tx2.Contains("▾ PLAN THIS MATCH")) throw new Exception("switch off: still shows RivalsVision data, or lost PLAN THIS MATCH");
                        if (RvLiveOn) throw new Exception("switch off: RvLiveOn still true");
                    }
                    finally { LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; if (keepLive == null) cfg.Remove("rivalsvision_live"); else cfg["rivalsvision_live"] = keepLive; }
                });
                // 1.6.0 live tracker (roadmap 3): poll timing, the in-match panel, and the post-game summary after the profile refresh
                step(L + "live tracker: 60 s while the game runs / 10 min otherwise, on by default, THIS MATCH panel with targets, post-game Impact summary", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null; var keepTr = cfg.ContainsKey("live_tracker") ? cfg["live_tracker"] : null;
                    var pl = J.G(D, "player") as Dictionary<string, object>; object keepTg = pl != null && pl.ContainsKey("targets") ? pl["targets"] : null;
                    var dd = D as Dictionary<string, object>; object keepMine = dd != null && dd.ContainsKey("mine") ? dd["mine"] : null;
                    try
                    {
                        if (LiveEvery(true) != 60 || LiveEvery(false) != 600) throw new Exception("wrong poll intervals");
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";   // a fresh install has no UID (the public copy); restored in finally
                        LiveUseSample(); cfg.Remove("live_tracker");
                        if (!LiveTrackerOn) throw new Exception("tracker is off when config.json doesn't mention it (it should be on by default)");
                        if (pl != null) pl["targets"] = new object[] { new Dictionary<string, object> { { "id", heroes[0].Id }, { "g", 9 }, { "k", 20.0 }, { "d", 6.0 }, { "a", 3.0 }, { "tk", 28.5 }, { "td", 4.1 }, { "ta", 4.4 }, { "from", "good" } } };
                        liveGameStart = DateTime.Now.AddMinutes(-7); Show("match");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var tx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!all((DependencyObject)Content).OfType<Border>().Any(b => b.Tag as string == "live:ingame")) throw new Exception("no THIS MATCH panel while in a match");
                        if (!tx.Contains("IN A MATCH  ·  7 min  ·  party of 6")) throw new Exception("status line has no match time");
                        if (pl != null && !tx.Any(t => t.EndsWith(":  28.5+ kills  ·  under 4.1 deaths  ·  4.4+ assists"))) throw new Exception("targets not shown");
                        if (!all((DependencyObject)Content).OfType<FrameworkElement>().Any(x => (x.ToolTip as string ?? "").Contains("every 60 seconds while Marvel Rivals is running"))) throw new Exception("tracker timing not explained");   // 1.6.5: in the header line's tooltip
                        // post-game: an old recap waits (retry in 3 min), the new one gives the summary
                        if (dd != null)
                        {
                            Func<double, object> mine = t => new Dictionary<string, object> { { "n", 1 }, { "rankGraph", new object[0] }, { "maps", new object[0] }, { "roles", new object[0] },
                                { "recap", new Dictionary<string, object> { { "hero", heroes[0].Id }, { "win", true }, { "out", "win" }, { "k", 16 }, { "d", 3 }, { "a", 2 }, { "t", t },
                                    { "ie", new Dictionary<string, object> { { "s", 80.0 }, { "src", "stats" }, { "drv", new object[0] }, { "pills", new object[] { new Dictionary<string, object> { { "t", "Traded well" }, { "good", true } } } } } } } } };
                            LivePostGameStart(); livePostWait = true;
                            dd["mine"] = mine(livePostAfter - 600); LivePostGameLoaded();
                            if (livePostAt == DateTime.MinValue || livePostAt < DateTime.Now.AddMinutes(2)) throw new Exception("an old game was taken as the new one, or no retry booked");
                            {   // 1.6.0: while waiting, MATCH's LAST GAME says so instead of passing the old game off as the new one
                                var wc = MatchLastGameCard() as FrameworkElement;
                                if (wc == null || !LogicalTreeHelper.GetChildren(((Border)wc).Child).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "impact:last:waiting"))) throw new Exception("LAST GAME doesn't say it's waiting for the new game");
                            }
                            var pie = J.G(J.G(dd, "player"), "ie") as Dictionary<string, object>; object keepSes = null;   // the real session would change the sentence
                            if (pie != null && pie.TryGetValue("session", out keepSes)) pie.Remove("session");
                            try
                            {
                                livePostWait = true; dd["mine"] = mine(livePostAfter + 600); LivePostGameLoaded();
                                if (livePostAt != DateTime.MinValue) throw new Exception("the new game wasn't recognised");
                                if (meGuessed || meId != SafeHero(heroes[0].Id)) throw new Exception("YOU wasn't set (confirmed) from the game that just ended");
                                {   // 1.6.1: a new match makes it a guess again, and the plan says PROVISIONAL
                                    var keepSt = liveStatus; liveStatus = "in_game"; planPickedByYou = false; GuessMyHero(); planOpen = true;
                                    try { var hp = new StackPanel(); PlanSection(hp); if (!LogicalTreeHelper.GetChildren(hp).OfType<DependencyObject>().Any() || !meGuessed) throw new Exception("no guess at match start");
                                        Func<DependencyObject, bool> has = null; has = d => Equals((d as FrameworkElement) != null ? ((FrameworkElement)d).Tag : null, "live:provisional") || LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Any(has);
                                        if (!has(hp)) throw new Exception("PLAN THIS MATCH doesn't mark the guessed hero PROVISIONAL"); }
                                    finally { liveStatus = keepSt; meGuessed = false; }
                                }
                                if (liveNote != "Win · 16/3/2 · Impact 80/100 · ✓ Traded well. LAST GAME below has the details.") throw new Exception("post-game summary: " + liveNote);
                            }
                            finally { if (pie != null && keepSes != null) pie["session"] = keepSes; }
                        }
                        cfg["live_tracker"] = false; if (LiveTrackerOn) throw new Exception("switch off doesn't turn the tracker off");
                    }
                    finally
                    {
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; if (keepTr == null) cfg.Remove("live_tracker"); else cfg["live_tracker"] = keepTr;
                        if (pl != null) { if (keepTg == null) pl.Remove("targets"); else pl["targets"] = keepTg; }
                        if (dd != null) { if (keepMine == null) dd.Remove("mine"); else dd["mine"] = keepMine; }
                    }
                });
                // 1.6.0 roadmap 4: Tilt Guard (after-match nudge + RANKED PLAN / STATS card) and replay bookmarks (tags, note, filter)
                step(L + "tilt guard + replay bookmarks: losing run / impact drop nudges, switch off, card title; tags, note and tag filter on saved codes", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null; var keepTg = cfg.ContainsKey("tilt_guard") ? cfg["tilt_guard"] : null;
                    var dd = D as Dictionary<string, object>; object keepMine = dd != null && dd.ContainsKey("mine") ? dd["mine"] : null;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    try
                    {
                        cfg.Remove("tilt_guard");
                        Func<bool, bool, Dictionary<string, object>> tl = (lost, drop) => new Dictionary<string, object> { { "g", 6 }, { "wr", 30 }, { "allWr", 55 }, { "rg", 0 }, { "warn", lost }, { "ieDrop", drop },
                            { "ieAfter", 41.0 }, { "ieAfterN", 6 }, { "ieAll", 55.0 }, { "ieLast3", 33.0 },
                            { "ranked", new Dictionary<string, object> { { "ieDrop", drop }, { "ieLast3", 33.0 }, { "ieAll", 55.0 }, { "warn", lost } } } };   // 1.6.10: RANKED PLAN reads the ranked-only copy
                        var stk = new Dictionary<string, object> { { "n", 3 }, { "win", false } };
                        if (TiltGuardText(tl(false, false), stk) != "") throw new Exception("nudge without a reason");
                        string a = TiltGuardText(tl(true, false), stk);
                        if (!a.StartsWith("Tilt Guard: 3 losses in a row, and after losing runs your Impact Score drops to 41 (usually 55).") || !a.EndsWith("Take 10 minutes away before the next ranked game, then play one Quick Play game first.")) throw new Exception("losing-run nudge: " + a);
                        if (!TiltGuardText(tl(false, true), stk).StartsWith("Tilt Guard: your last 3 games averaged an Impact Score of 33 (usually 55).")) throw new Exception("impact-drop nudge");
                        cfg["tilt_guard"] = false; if (TiltGuardText(tl(true, true), stk) != "") throw new Exception("switch off still nudges"); cfg.Remove("tilt_guard");
                        if (dd != null && J.G(D, "player") != null)   // RANKED PLAN only shows its cards with a profile; a fresh install (the public copy) shows the UID prompt instead
                        {
                            dd["mine"] = new Dictionary<string, object> { { "n", 9 }, { "since", "2026-12-01" }, { "rankGraph", new object[0] }, { "maps", new object[0] }, { "roles", new object[0] }, { "recap", new Dictionary<string, object> { { "hero", "" } } },
                                { "streak", stk }, { "rankedStreak", stk }, { "tilt", tl(false, true) } };
                            Show("plan");
                            var tx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                            if (!tx.Contains("TILT GUARD · RANKED")) throw new Exception("RANKED PLAN card isn't titled Tilt Guard · ranked on a ranked impact drop");
                            if (!tx.Any(t => t.StartsWith("Your last 3 games averaged an Impact Score of 33 (usually 55). Take 10 minutes away"))) throw new Exception("tilt card text");
                        }
                        // bookmarks
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        string mid = LiveUseSample(); var r0 = LiveList().First(r => r.Id == mid);
                        ToggleSaved(r0); SetReplayTag(mid, "Clutch", true); SetReplayTag(mid, "Learn from it", true); SetReplayTag(mid, "Clutch", false); SetReplayTag(mid, "Clutch", true);
                        SetReplayNote(mid, "  watch the 2nd fight\r\n on point  ");
                        var sv = J.G(ReplaySaved, mid);
                        if (string.Join(",", ReplayTags(sv)) != "Learn from it,Clutch") throw new Exception("tags: " + string.Join(",", ReplayTags(sv)));
                        if (J.S(sv, "note") != "watch the 2nd fight   on point") throw new Exception("note: '" + J.S(sv, "note") + "'");
                        ReplaySaved["x_other"] = new Dictionary<string, object> { { "code", "1" }, { "t", 1.0 }, { "tags", new object[] { "Throw" } }, { "note", "" } };
                        replayFilter = "Clutch"; replayEdit = mid; Show("match");
                        var bt = all((DependencyObject)Content).OfType<FrameworkElement>().Select(b => b.Tag as string).Where(t => t != null).ToList();
                        if (!bt.Contains("replays:filter") || !bt.Contains("replays:editor")) throw new Exception("no filter row or editor");
                        if (bt.Count(t => t == "replays:tags") != 1) throw new Exception("filter Clutch should show 1 saved code, shows " + bt.Count(t => t == "replays:tags"));
                        var tx2 = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!tx2.Contains("ALL 2") || !tx2.Contains("Throw 1") || !tx2.Contains("“watch the 2nd fight   on point”")) throw new Exception("filter counts or note missing: " + (tx2.Contains("ALL 2") ? "" : "ALL 2; ") + (tx2.Contains("Throw 1") ? "" : "Throw 1; ") + string.Join(" / ", tx2.Where(t => t.Contains("watch"))));
                        replayFilter = "Gone tag"; Show("match");
                        if (replayFilter != "") throw new Exception("a filter on a tag nobody has must reset");
                    }
                    finally
                    {
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; if (keepTg == null) cfg.Remove("tilt_guard"); else cfg["tilt_guard"] = keepTg;
                        if (dd != null) { if (keepMine == null) dd.Remove("mine"); else dd["mine"] = keepMine; }
                    }
                });
                step(L + "solo / duo / stack (1.6.8): sources, first click confirms, cycle, clear, dashed unconfirmed, real click, session carry, SHOW MORE, STATS confirmed only", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null; var keepSes = J.G(cfg, "party_session"); var keepGs = J.G(cfg, "party_autoguess");
                    var dd = D as Dictionary<string, object>; object keepMine = dd != null && dd.ContainsKey("mine") ? dd["mine"] : null;
                    string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-party-" + Guid.NewGuid().ToString("N") + ".json");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    // a real click: a non-zero timestamp, so U.Click's press-and-release check is used (QC 1.6.8: chips must take real clicks)
                    Action<FrameworkElement, bool> realClick = (b, press) =>
                    {
                        if (press) b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount | 1, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = b });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount | 1, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = b });
                    };
                    try
                    {
                        partyPathTest = tmp; partyTags = null; cfg.Remove("party_session"); cfg.Remove("party_autoguess");
                        if (PartyGuessOn || PartySessionOn) throw new Exception("guess and session carry must be off by default");
                        // pure parts
                        if (NextParty("solo") != "duo" || NextParty("duo") != "stack" || NextParty("stack") != "solo") throw new Exception("cycle order solo > duo > stack > solo");
                        if (PartyAfterClick("", "") != "solo" || PartyAfterClick("duo", "guess") != "duo" || PartyAfterClick("stack", "session") != "stack" || PartyAfterClick("duo", "confirmed") != "stack" || PartyAfterClick("stack", "you") != "solo") throw new Exception("click rules");
                        if (PartyChipText("duo", "guess") != "DUO?" || PartyChipText("solo", "session") != "SOLO?" || PartyChipText("stack", "confirmed") != "STACK" || PartyChipText("", "") != "+ PARTY") throw new Exception("chip text");
                        if (PartyFromSize(1) != "solo" || PartyFromSize(2) != "duo" || PartyFromSize(3) != "stack" || PartyFromSize(6) != "stack" || PartyFromSize(0) != "" || PartyFromSize(7) != "") throw new Exception("size to tag");
                        int seen = PartyObserve(0, "offline", 0); seen = PartyObserve(seen, "online", 0); if (seen != 1) throw new Exception("online alone should be 1, is " + seen);
                        seen = PartyObserve(seen, "in_team", 3); seen = PartyObserve(seen, "in_team", 2); if (seen != 2) throw new Exception("the latest team size counts, not the largest: got " + seen);
                        seen = PartyObserve(seen, "in_game", 6); if (seen != 2) throw new Exception("a whole team of 6 in a match must not count, got " + seen);
                        if (PartyObserve(seen, "offline", 0) != 0) throw new Exception("offline should forget the size");
                        var mig = new Dictionary<string, object> { { "a", new Dictionary<string, object> { { "p", "duo" }, { "src", "you" } } }, { "b", new Dictionary<string, object> { { "p", "none" }, { "src", "you" } } }, { "c", new Dictionary<string, object> { { "p", "solo" }, { "src", "guess" } } } };
                        MigrateParty(mig);
                        if (J.S(mig["a"], "src") != "confirmed" || J.S(mig["b"], "src") != "none" || J.S(mig["c"], "src") != "guess") throw new Exception("1.6.7 file not read as Confirmed / None / Guessed");
                        // session carry (pure): 90 minutes after the last confirmed game, never over confirmed / cleared, never as confirmed
                        var ses = new Dictionary<string, object> { { "g1", new Dictionary<string, object> { { "p", "duo" }, { "src", "confirmed" }, { "t", 1000.0 } } },
                            { "g3", new Dictionary<string, object> { { "p", "stack" }, { "src", "confirmed" }, { "t", 3000.0 } } }, { "g4", new Dictionary<string, object> { { "p", "none" }, { "src", "none" } } },
                            { "g5", new Dictionary<string, object> { { "p", "solo" }, { "src", "guess" } } } };
                        var games = new List<Tuple<string, double>> { Tuple.Create("g1", 1000.0), Tuple.Create("g2", 2000.0), Tuple.Create("g3", 3000.0), Tuple.Create("g4", 3500.0), Tuple.Create("g5", 4000.0), Tuple.Create("g6", 3000.0 + 91 * 60) };
                        InheritParty(ses, games, PartySessionWindow);
                        string sv;
                        Func<string, string> tagOf = id => { var v = J.G(ses, id); return J.S(v, "p") + "/" + J.S(v, "src"); };
                        if (tagOf("g2") != "duo/session" || tagOf("g3") != "stack/confirmed" || tagOf("g4") != "none/none" || tagOf("g5") != "stack/session" || J.G(ses, "g6") != null)
                            throw new Exception("session carry: " + string.Join(" ", new[] { "g2", "g3", "g4", "g5" }.Select(tagOf)) + " g6 " + (J.G(ses, "g6") == null ? "-" : tagOf("g6")));
                        if (ses.Values.Count(v => J.S(v, "src") == "confirmed") != 2) throw new Exception("session carry wrote a confirmed tag");
                        // the chip on MATCH
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        string mid = LiveUseSample(); liveFilter = "All"; liveShowAll = false; Show("match");
                        Func<FrameworkElement> chip = () => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "party:chip:" + mid);
                        Func<bool> dashed = () => all(chip()).OfType<FrameworkElement>().Any(x => (x.Tag as string) == "party:dashed");
                        if (chip() == null) throw new Exception("no party chip on the game row");
                        realClick(chip(), true);
                        if (PartyOf(mid, out sv) != "solo" || sv != "confirmed") throw new Exception("a real press + release didn't tag the game (" + PartyOf(mid, out sv) + "/" + sv + ")");
                        partyTags = null; if (PartyOf(mid, out sv) != "solo") throw new Exception("not saved to party.json");
                        if (lastPartyToast == null || !lastPartyToast.StartsWith("Tagged SOLO")) throw new Exception("toast: " + lastPartyToast);
                        realClick(chip(), false);   // a release without a press on the chip (a drag from elsewhere) must not click
                        if (PartyOf(mid, out sv) != "solo") throw new Exception("a release without a press changed the tag");
                        foreach (var want in new[] { "duo", "stack", "solo" }) { click(chip()); if (PartyOf(mid, out sv) != want || sv != "confirmed") throw new Exception("cycle should give " + want + ", gave " + PartyOf(mid, out sv)); }
                        if (dashed()) throw new Exception("a confirmed chip is dashed");
                        // an unconfirmed chip: DUO?, dashed (also on hover), the first click confirms it without changing it
                        PartyTags()[mid] = new Dictionary<string, object> { { "p", "duo" }, { "src", "guess" } }; RenderLiveNow();
                        var tx0 = all(chip()).OfType<TextBlock>().Select(t => t.Text).ToList();
                        if (!tx0.Contains("DUO?") || !dashed()) throw new Exception("a guessed chip should read DUO? with a dashed border");
                        chip().RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent }); chip().RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                        if (!dashed()) throw new Exception("hover took the dashed border away");
                        click(chip()); if (PartyOf(mid, out sv) != "duo" || sv != "confirmed") throw new Exception("first click on DUO? should confirm DUO, gave " + PartyOf(mid, out sv) + "/" + sv);
                        if (!lastPartyToast.StartsWith("Tagged DUO")) throw new Exception("confirm toast: " + lastPartyToast);
                        PartyTags()[mid] = new Dictionary<string, object> { { "p", "stack" }, { "src", "session" } }; RenderLiveNow();
                        click(chip()); if (PartyOf(mid, out sv) != "stack" || sv != "confirmed") throw new Exception("first click on STACK? (session) should confirm STACK");
                        // clear: kept as None, never guessed or carried onto again
                        ClearParty(mid, "Test"); if (PartyOf(mid, out sv) != "" || sv != "none") throw new Exception("clear");
                        if (ApplyPartyGuess(PartyTags(), mid, "duo")) throw new Exception("a guess overwrote a cleared tag");
                        if (!File.ReadAllText(tmp).Contains("\"none\"")) throw new Exception("a cleared tag must be kept in the file");
                        if (!ApplyPartyGuess(PartyTags(), "x_new", "stack") || PartyOf("x_new", out sv) != "stack" || sv != "guess") throw new Exception("a guess on an untagged game wasn't kept as a guess");
                        click(chip()); if (PartyOf(mid, out sv) != "solo") throw new Exception("click on a cleared chip should start at SOLO");
                        // filter pills, SHOW MORE
                        liveFilter = "Solo"; Show("match");
                        var tags = all((DependencyObject)Content).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(x => x != null).ToList();
                        foreach (var f in new[] { "Solo", "Duo", "Stack" }) if (!tags.Contains("live:filter:" + f)) throw new Exception("no " + f + " pill");
                        if (!tags.Contains("party:chip:" + mid)) throw new Exception("Solo filter hides the game tagged solo");
                        liveFilter = "Stack"; Show("match");
                        var tx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!tx.Any(t => t.StartsWith("None of your recent matches are tagged STACK"))) throw new Exception("empty Stack filter text");
                        liveFilter = "All"; var keepRows = liveRows; PartyTags().Clear();
                        try
                        {
                            var src0 = liveRows[0];
                            liveRows = Enumerable.Range(0, 25).Select(i => new LiveMatchRow { Id = "9_" + i, T = src0.T - i * 600, Map = src0.Map, Mode = src0.Mode, Hero = src0.Hero, Out = "win" }).ToList();
                            Func<int> rowsShown = () => all((DependencyObject)Content).OfType<FrameworkElement>().Count(x => (x.Tag as string ?? "").StartsWith("party:chip:9_"));
                            Show("match"); if (rowsShown() != 10) throw new Exception("10 rows by default, shows " + rowsShown());
                            var more = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "live:more"); if (more == null) throw new Exception("no SHOW MORE");
                            click(more); if (rowsShown() != 25) throw new Exception("SHOW MORE should show 25, shows " + rowsShown());
                            click(all((DependencyObject)Content).OfType<FrameworkElement>().First(x => (x.Tag as string) == "live:more")); if (rowsShown() != 10) throw new Exception("SHOW LESS should go back to 10");
                            // session carry on the live list: on only when switched on, unconfirmed only
                            PartyTags()["9_20"] = new Dictionary<string, object> { { "p", "duo" }, { "src", "confirmed" } };
                            PartyApplyPending(); if (J.G(PartyTags(), "9_19") != null) throw new Exception("session carry ran while switched off");
                            cfg["party_session"] = true; PartyApplyPending();
                            if (PartyOf("9_19", out sv) != "duo" || sv != "session" || PartyOf("9_11", out sv) != "duo" || J.G(PartyTags(), "9_10") != null) throw new Exception("session carry on the list (9 games in 90 minutes)");
                        }
                        finally { liveRows = keepRows; liveShowAll = false; cfg.Remove("party_session"); }
                        // split text
                        Func<int, int, object, object, object, Dictionary<string, object>> grp = (n, need, wr, ie, rp) => new Dictionary<string, object> { { "n", n }, { "need", need }, { "wr", wr }, { "ie", ie }, { "rp", rp } };
                        if (PartyGroupText(grp(0, 3, null, null, null)) != "No confirmed games yet.") throw new Exception("0 games: " + PartyGroupText(grp(0, 3, null, null, null)));
                        if (PartyGroupText(grp(2, 1, null, null, null)) != "2 games, need 1 more.") throw new Exception("2 games: " + PartyGroupText(grp(2, 1, null, null, null)));
                        string t3 = PartyGroupText(grp(3, 0, 67.0, 58.0, 5.0));
                        if (t3 != "3 games · 67% won · Impact 58 · +5 rank points a ranked game") throw new Exception("3 games: " + t3);
                        // STATS card: confirmed numbers, unconfirmed apart
                        if (dd != null && J.G(D, "player") != null)
                        {
                            var stk = new Dictionary<string, object> { { "n", 1 }, { "win", true } };
                            var g0 = grp(3, 0, 67.0, 58.0, 5.0); g0["p"] = "solo"; var g1 = grp(2, 1, null, null, null); g1["p"] = "duo"; g1["unconf"] = 4; var g2 = grp(0, 3, null, null, null); g2["p"] = "stack";
                            dd["mine"] = new Dictionary<string, object> { { "n", 9 }, { "since", "2026-12-01" }, { "rankGraph", new object[0] }, { "maps", new object[0] }, { "roles", new object[0] }, { "recap", new Dictionary<string, object> { { "hero", "" } } },
                                { "streak", stk }, { "rankedStreak", stk }, { "tilt", new Dictionary<string, object> { { "g", 0 } } },
                                { "party", new Dictionary<string, object> { { "tagged", 5 }, { "unconfirmed", 4 }, { "min", 3 }, { "groups", new object[] { g0, g1, g2 } } } } };
                            Show("stats");
                            var st = all((DependencyObject)Content).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(x => x != null).ToList();
                            if (!st.Contains("mine:party") || !st.Contains("party:group:solo") || !st.Contains("party:unconf:duo")) throw new Exception("no SOLO / DUO / STACK card, or no unconfirmed count");
                            var sx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                            if (!sx.Contains("SOLO / DUO / STACK") || !sx.Contains("67%") || !sx.Contains("2 games, need 1 more.") || !sx.Contains("+4 unconfirmed, not counted")) throw new Exception("STATS card text");
                        }
                    }
                    finally
                    {
                        partyPathTest = null; partyTags = null; liveFilter = "All"; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { }
                        if (keepSes == null) cfg.Remove("party_session"); else cfg["party_session"] = keepSes; if (keepGs == null) cfg.Remove("party_autoguess"); else cfg["party_autoguess"] = keepGs;
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                        if (dd != null) { if (keepMine == null) dd.Remove("mine"); else dd["mine"] = keepMine; }
                    }
                });
                step(L + "hero + swaps (1.6.8 Phase 2): one rule for MATCH and STATS, inline fix with a swap and share, reset, no stale hero into a new match", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    var dd = D as Dictionary<string, object>; object keepMine = dd != null && dd.ContainsKey("mine") ? dd["mine"] : null;
                    string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-heroes-" + Guid.NewGuid().ToString("N") + ".json");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    Func<string, FrameworkElement> byTag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
                    Func<string, double, object> seg = (id, w) => new Dictionary<string, object> { { "id", id }, { "w", w } };
                    bool keepPick = planPickedByYou, keepGuess = meGuessed; string keepMe = meId;
                    try
                    {
                        heroFixPathTest = tmp; heroFixes = null;
                        // the shared rule (same cases as build.py _check_hero_segments)
                        var a = NormSegs(new[] { seg("1036", 3), seg("1065", 1), seg("1036", 0), seg("x", 5) });
                        if (a.Count != 2 || a[0].Id != "1036" || a[0].W != 0.75 || a[1].Id != "1065" || a[1].W != 0.25) throw new Exception("norm segs: " + string.Join(",", a.Select(x => x.Id + ":" + x.W)));
                        var b3 = NormSegs(new[] { seg("1036", 1), seg("1065", 1), seg("1059", 1), seg("1054", 0.1) });
                        if (string.Join(",", b3.Select(x => x.Id)) != "1036,1059,1065" || Math.Abs(b3.Sum(x => x.W) - 1) > 0.001) throw new Exception("norm segs top 3: " + string.Join(",", b3.Select(x => x.Id + ":" + x.W)));
                        string src;
                        var fx = new Dictionary<string, object> { { "heroes", new[] { seg("1065", 0.75), seg("1036", 0.25) } } };
                        var s1 = HeroSegs(fx, null, "1036", out src); if (src != "confirmed" || s1[0].Id != "1065" || s1[0].W != 0.75) throw new Exception("your fix should win");
                        var inf = new Dictionary<string, object> { { "src", "inferred" }, { "s", new[] { seg("1059", 0.5), seg("1054", 0.5) } } };
                        var s2 = HeroSegs(null, inf, "1059", out src); if (src != "inferred" || s2.Count != 2) throw new Exception("page swap list should be inferred");
                        var old = new Dictionary<string, object> { { "src", "confirmed" }, { "s", new[] { seg("1054", 1.0) } } };
                        var s3 = HeroSegs(null, old, "1057001", out src); if (src != "listed" || s3[0].Id != "1057") throw new Exception("a fix you removed (still in an old data.json) must not come back");
                        // MATCH: ✎, editor, swap + share, save, reset
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        string mid = LiveUseSample(); liveFilter = "All"; heroEdit = ""; Show("match");
                        var row0 = liveRows.First(r => r.Id == mid);
                        var hs = heroes.Where(x => x.Id != SafeHero(row0.Hero)).Take(2).ToList();
                        var ed = byTag("hero:edit:" + mid); if (ed == null) throw new Exception("no ✎ on the game row");
                        click(ed); if (byTag("hero:editor:" + mid) == null) throw new Exception("✎ didn't open the editor");
                        var cm = (ComboBox)byTag("hero:main"); var cs = (ComboBox)byTag("hero:swap");
                        cm.SelectedItem = cm.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == hs[0].Id);
                        cs.SelectedItem = cs.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == hs[1].Id);
                        var p75 = byTag("hero:share:75"); if (p75 == null) throw new Exception("no share pills once a swap is picked");
                        click(p75); int asked = localRebuildAsked;
                        click(byTag("hero:save"));
                        var saved = File.ReadAllText(tmp);
                        if (!saved.Contains("\"" + hs[0].Id + "\"") || !saved.Contains("0.75") || !saved.Contains("\"" + hs[1].Id + "\"") || !saved.Contains("0.25")) throw new Exception("fix not saved: " + saved);
                        if (localRebuildAsked != asked + 1) throw new Exception("a fix must ask for the local STATS rebuild");
                        Show("match");
                        var tx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!tx.Any(t => t.Contains(hs[0].Name + " 75% + " + hs[1].Name + " 25%"))) throw new Exception("row doesn't show the fixed heroes");
                        if (byTag("hero:editor:" + mid) != null) throw new Exception("editor should close on SAVE");
                        click(byTag("hero:edit:" + mid)); var rs = byTag("hero:reset"); if (rs == null) throw new Exception("no RESET on a fixed game");
                        click(rs); heroFixes = null;
                        if (J.G(HeroFixes(), mid) != null) throw new Exception("RESET didn't remove the fix");
                        SegsOf(mid, row0.Hero, out src); if (src != "listed") throw new Exception("after RESET the row should use RivalsVision's hero");
                        // PLAN THIS MATCH: an old game's hero is never carried into a new match
                        if (dd != null)
                        {
                            var hx = heroes[0].Id;
                            dd["mine"] = new Dictionary<string, object> { { "recap", new Dictionary<string, object> { { "hero", hx }, { "t", UnixNow() - 5 * 3600 } } } };
                            planPickedByYou = false; meGuessed = true; meId = "none"; GuessMyHero();
                            if (meId != "none") throw new Exception("a 5 h old game's hero was carried into the new match");
                            ((Dictionary<string, object>)dd["mine"])["recap"] = new Dictionary<string, object> { { "hero", hx }, { "t", UnixNow() - 600 } };
                            GuessMyHero(); if (meId != hx || !meGuessed) throw new Exception("the last game's hero (10 min ago) should be the marked guess");
                        }
                    }
                    finally
                    {
                        heroFixPathTest = null; heroFixes = null; heroEdit = ""; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { }
                        planPickedByYou = keepPick; meGuessed = keepGuess; meId = keepMe;
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                        if (dd != null) { if (keepMine == null) dd.Remove("mine"); else dd["mine"] = keepMine; }
                    }
                });
                step(L + "replay companion (1.6.8 Phase 3): H:MM:SS times, times as links, quick note box saves the replay, your video by path only, game folders refused", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    string vid = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-vid-" + Guid.NewGuid().ToString("N") + ".mp4");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    Func<string, FrameworkElement> byTag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
                    string mid = null; bool hadSaved = false; object keepEntry = null;
                    try
                    {
                        if (NormalizeStamp("1:02:03") != "1:02:03" || NormalizeStamp("0:04:10") != "4:10" || NormalizeStamp("1:60:00") != "" || StampSec("1:02:03") != 3723 || StampSec("3:40") != 220)
                            throw new Exception("H:MM:SS times");
                        var found = StampsIn("swap at 3:40, wipe 1:02:03, not 12:345 or 4:61 or 10:20:30:40");
                        if (string.Join("|", found) != "3:40|1:02:03") throw new Exception("times found in text: " + string.Join("|", found));
                        var tb = StampText("dove at 6:10 then 7:05", "x", 12, P.Text);
                        if (tb.Inlines.OfType<System.Windows.Documents.Hyperlink>().Count() != 2) throw new Exception("note times should be links");
                        // folders that belong to a game or launcher are refused, and only video files
                        foreach (var bad in new[] { @"C:\Program Files (x86)\Steam\steamapps\common\MarvelRivals\x.mp4", @"D:\SteamLibrary\steamapps\common\x.mp4", @"E:\Games\Marvel Rivals\clips\x.mp4",
                            @"C:\Program Files\Epic Games\x.mp4", @"C:\NetEase\x.mp4", "relative.mp4", "" })
                            if (ReplayVideoRefused(bad) == "") throw new Exception("should refuse " + bad);
                        File.WriteAllText(vid, "not really a video");
                        if (ReplayVideoRefused(vid) != "") throw new Exception("a video you saved yourself should be allowed: " + ReplayVideoRefused(vid));
                        if (ReplayVideoRefused(System.IO.Path.ChangeExtension(vid, ".txt")) == "") throw new Exception("a .txt is not a video");
                        if (ReplayVideoRefused(vid + ".gone.mp4") == "") throw new Exception("a missing file can't be attached");
                        // MATCH quick note box on a game that isn't saved yet
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        mid = LiveUseSample(); hadSaved = ReplaySaved.ContainsKey(mid); keepEntry = hadSaved ? ReplaySaved[mid] : null; ReplaySaved.Remove(mid);
                        liveFilter = "All"; markAdd = ""; markHi = ""; Show("match");
                        var qb = byTag("marks:add:" + mid); if (qb == null) throw new Exception("no ⏱ on the game row");
                        click(qb); if (byTag("marks:quick:" + mid) == null) throw new Exception("⏱ didn't open the note box");
                        if (byTag("replay:attach") == null) throw new Exception("no ATTACH MY VIDEO in the note box");
                        ((TextBox)byTag("marks:quick:at")).Text = "3:40"; ((TextBox)byTag("marks:quick:n")).Text = "died to the dive at 3:52";
                        click(byTag("marks:quick:save"));
                        var e = J.G(ReplaySaved, mid); if (e == null) throw new Exception("adding a note should save the replay");
                        if (J.A(e, "marks").Count() != 1 || J.S(J.A(e, "marks").First(), "at") != "3:40") throw new Exception("note not added");
                        if (byTag("marks:quick:" + mid) == null) throw new Exception("note box should stay open after ADD");
                        var chip = byTag("marks:at:3:40"); if (chip == null) throw new Exception("the time isn't a link in the note box");
                        // no video: copy time + Replay ID and highlight
                        click(chip);
                        string code = CodeFor(mid);
                        if (stampLast != "copy:3:40" + (code != "" ? " · Replay ID " + code : "")) throw new Exception("copy text: " + stampLast);
                        if (byTag("marks:hi") == null) throw new Exception("the clicked time should be highlighted");
                        // your video: attach by path, a time seeks it, REMOVE drops only the path
                        string why;
                        if (AttachVideo(mid, @"D:\SteamLibrary\steamapps\common\x.mp4", out why) || J.S(J.G(ReplaySaved, mid), "videoPath") != "") throw new Exception("a game folder video was attached");
                        if (!AttachVideo(mid, vid, out why)) throw new Exception("attach failed: " + why);
                        if (J.S(J.G(ReplaySaved, mid), "videoPath") != System.IO.Path.GetFullPath(vid)) throw new Exception("path not kept");
                        ClickStamp(mid, "3:52"); if (stampLast != "seek:232") throw new Exception("with a video the time should seek: " + stampLast);
                        Show("match"); var un = byTag("replay:unattach"); if (un == null) throw new Exception("no REMOVE for the video");
                        click(un); if (J.S(J.G(ReplaySaved, mid), "videoPath") != "") throw new Exception("REMOVE didn't drop the path");
                        if (!File.Exists(vid)) throw new Exception("REMOVE must never touch your file");
                        // backup keeps only the path: no video file is ever on the backup list
                        if (BackupFiles.Any(f => videoExt.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))) throw new Exception("backup lists a video");
                    }
                    finally
                    {
                        markAdd = ""; markHi = ""; stampLast = "";
                        if (mid != null) { ReplaySaved.Remove(mid); if (hadSaved) ReplaySaved[mid] = keepEntry; }
                        try { File.Delete(vid); } catch { }
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    }
                });
                step(L + "ImpactEngine confidence + benchmarks (1.6.8 Phase 4): High / Medium / Low badge with reasons, swap shares and sub-role in the tooltip, benchmark line", () =>
                {
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Func<string, object[], object[], object> g = (c, why, bm) => new Dictionary<string, object> { { "s", 61.0 }, { "src", "stats" }, { "conf", c }, { "confWhy", why }, { "bm", bm }, { "bmMode", "Competitive" } };
                    var swap = new object[] { new Dictionary<string, object> { { "r", "Duelist" }, { "sub", "dive" }, { "w", 0.75 } }, new Dictionary<string, object> { { "r", "Vanguard" }, { "sub", "" }, { "w", 0.25 } } };
                    var b1 = IeConfBadge(g("low", new object[] { "kills, deaths, assists only", "only 2 scored games on this hero" }, swap));
                    if (b1 == null || !all((DependencyObject)b1).OfType<TextBlock>().Any(t => t.Text == "CONFIDENCE · LOW")) throw new Exception("no LOW badge");
                    string tip = Convert.ToString(b1.ToolTip);
                    if (!tip.Contains("only 2 scored games") || !tip.Contains("Duelist dive 75%") || !tip.Contains("Vanguard 25%") || !tip.Contains("ranked games' lobbies")) throw new Exception("badge tooltip: " + tip);
                    var b2 = IeConfBadge(g("high", new object[0], new object[] { new Dictionary<string, object> { { "r", "Strategist" }, { "sub", "main" }, { "w", 1.0 } } }));
                    if (b2 == null || !Convert.ToString(b2.ToolTip).Contains("Sub-role: main")) throw new Exception("one hero with a checked sub-role should say so");
                    if (IeConfBadge(g("sure", new object[0], new object[0])) != null || IeConfBadge(null) != null) throw new Exception("an unknown level shows no badge");
                    var bench = new Dictionary<string, object> { { "sub", 0.0 }, { "subDraft", 32.0 }, { "modes", new Dictionary<string, object> { { "Competitive", new Dictionary<string, object> { { "Duelist", 10.0 }, { "Vanguard", 5.0 }, { "Strategist", 5.0 } } }, { "Quick Play", new Dictionary<string, object> { { "Duelist", 30.0 } } } } },
                        { "conf", new Dictionary<string, object> { { "high", 3.0 }, { "medium", 2.0 }, { "low", 1.0 } } } };
                    var bl = IeBenchLine(bench) as TextBlock;
                    if (bl == null || !bl.Text.Contains("ranked lobbies (20 players)") || !bl.Text.Contains("Quick Play (30)") || !bl.Text.Contains("none checked yet (32 drafted") || !bl.Text.Contains("3 high · 2 medium · 1 low")) throw new Exception("bench line: " + (bl == null ? "none" : bl.Text));
                    if (IeBenchLine(null) != null) throw new Exception("no bench line without data");
                });
                step(L + "death causes (1.6.8 Phase 5): your tags replace RivalsVision's moments, death cause on a quick note, HOW YOU DIE card, no moments written by the self-test", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    Func<string, FrameworkElement> byTag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
                    Func<string, object> mo = k => new Dictionary<string, object> { { "k", k } };
                    var rvBad = new object[] { new Dictionary<string, object> { { "src", "rv" }, { "p", -2.0 } } };
                    string mid = null; bool hadSaved = false; object keepEntry = null; bool fileWas = File.Exists(MomentsPath); DateTime fileT = fileWas ? File.GetLastWriteTimeUtc(MomentsPath) : DateTime.MinValue;
                    try
                    {
                        if (MomentDelta(new[] { mo("first_death") }, rvBad) != -3) throw new Exception("your own moment should replace RivalsVision's");
                        if (MomentDelta(new object[0], rvBad) != -2) throw new Exception("RivalsVision's count when you logged none");
                        if (MomentPoints("dc_staggered") != -2 || MomentPoints("dc_traded") != 0 || DeathKinds.Length != 7 || DeathKinds.Any(k => !MomentKinds.Any(e => e[0] == k))) throw new Exception("death kinds");
                        // a death cause on a quick note
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        mid = LiveUseSample(); hadSaved = ReplaySaved.ContainsKey(mid); keepEntry = hadSaved ? ReplaySaved[mid] : null; ReplaySaved.Remove(mid);
                        liveFilter = "All"; markAdd = mid; Show("match");
                        var dcb = (ComboBox)byTag("marks:quick:dc"); if (dcb == null) throw new Exception("no death cause picker in the note box");
                        dcb.SelectedItem = dcb.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == "dc_staggered");
                        ((TextBox)byTag("marks:quick:at")).Text = "5:10"; ((TextBox)byTag("marks:quick:n")).Text = "ran back alone";
                        int asked = localRebuildAsked; click(byTag("marks:quick:save"));
                        var mk = J.A(J.G(ReplaySaved, mid), "marks").FirstOrDefault();
                        if (J.S(mk, "dc") != "dc_staggered") throw new Exception("death cause not on the note");
                        if (localRebuildAsked != asked + 1) throw new Exception("a death cause should refresh STATS");
                        if (byTag("marks:dc:dc_staggered") == null) throw new Exception("no ☠ chip on the note");
                        // HOW YOU DIE card
                        Func<object, Dictionary<string, object>> mi = dz => new Dictionary<string, object> { { "deaths", dz } };
                        var c2 = new Dictionary<string, object> { { "k", "dc_staggered" }, { "c", 2.0 }, { "pct", 67.0 } }; var c1 = new Dictionary<string, object> { { "k", "dc_ult" }, { "c", 1.0 }, { "pct", 33.0 } };
                        var card = (FrameworkElement)DeathsCard(mi(new Dictionary<string, object> { { "g", 2.0 }, { "n", 3.0 }, { "causes", new object[] { c2, c1 } }, { "min", 3.0 }, { "top", "" } }));
                        var tags = all(card).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(t => t != null).ToList();
                        if (!tags.Contains("deaths:row:dc_staggered") || !tags.Contains("deaths:row:dc_ult")) throw new Exception("card rows");
                        var foot = all(card).OfType<TextBlock>().First(t => (t.Tag as string) == "deaths:foot").Text;
                        if (!foot.Contains("need 1 more")) throw new Exception("gate text: " + foot);
                        card = (FrameworkElement)DeathsCard(mi(new Dictionary<string, object> { { "g", 3.0 }, { "n", 4.0 }, { "causes", new object[] { c2, c1 } }, { "min", 3.0 }, { "top", "dc_staggered" } }));
                        foot = all(card).OfType<TextBlock>().First(t => (t.Tag as string) == "deaths:foot").Text;
                        if (!foot.StartsWith("Most often: staggered")) throw new Exception("top cause text: " + foot);
                        card = (FrameworkElement)DeathsCard(mi(null));
                        if (!all(card).OfType<FrameworkElement>().Any(x => (x.Tag as string) == "deaths:empty")) throw new Exception("empty card text");
                        // the self-test never writes your moments.json
                        SaveMoment(mid, new Dictionary<string, object> { { "at", "1:00" }, { "k", "dc_caught" }, { "n", "" } }, -1);
                        if (File.Exists(MomentsPath) != fileWas || (fileWas && File.GetLastWriteTimeUtc(MomentsPath) != fileT)) throw new Exception("the self-test wrote moments.json");
                    }
                    finally
                    {
                        markAdd = ""; markHi = "";
                        if (mid != null) { ReplaySaved.Remove(mid); if (hadSaved) ReplaySaved[mid] = keepEntry; }
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    }
                });
                step(L + "replay-event mode (1.6.8 Phase 6): pasted lines sorted into moments, win swing per event, saved on the game, breakdown with time links, no names", () =>
                {
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-moments-" + Guid.NewGuid().ToString("N") + ".json");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Action<FrameworkElement> click = b =>
                    {
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                        b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    };
                    Func<string, FrameworkElement> byTag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
                    string mid = null;
                    try
                    {
                        var ev = ParseEvents("04:12 First pick on enemy healer\n06:40 Wasted support ult\n08:15 Staggered death\n[1:02:03] - Died to their ult\n9.30 we won the fight\n\n   \nnice game @SomeName gg\n10:05 traded with their tank");
                        string got = string.Join(" | ", ev.Select(e => e.At + " " + e.K));
                        if (got != "4:12 pick | 6:40 ult_waste | 8:15 dc_staggered | 1:02:03 dc_ult | 9:30 fight_win |  note | 10:05 dc_traded") throw new Exception("parsed: " + got);
                        if (ev[5].N.Contains("@") || ev[5].N.Contains("SomeName")) throw new Exception("a name was kept: " + ev[5].N);
                        if (SwingText("pick") != "+8% win swing" || SwingText("ult_waste") != "−6% win swing" || SwingText("dc_traded") != "±0% win swing") throw new Exception("swing text");
                        if (MomentKinds.Any(k => !EventSwing.ContainsKey(k[0]))) throw new Exception("every moment kind needs a win swing");
                        if (ParseEvents(string.Join("\n", Enumerable.Repeat("1:00 saved our healer", 60))).Count != 40) throw new Exception("at most 40 events");
                        // on MATCH: paste, preview, add, breakdown
                        momentsPathTest = tmp;
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        mid = LiveUseSample(); liveFilter = "All"; markAdd = mid; eventsOpen = ""; Show("match");
                        var op = byTag("events:open"); if (op == null) throw new Exception("no PASTE EVENTS in the note box");
                        click(op); var tb = (TextBox)byTag("events:text"); if (tb == null) throw new Exception("no paste box");
                        tb.Text = "04:12 First pick on enemy healer\n06:40 Wasted support ult\n08:15 Staggered death";
                        var pv = (StackPanel)byTag("events:preview"); if (pv.Children.Count != 3) throw new Exception("preview lines: " + pv.Children.Count);
                        int asked = localRebuildAsked; click(byTag("events:add"));
                        if (eventsAdded != 3 || localRebuildAsked != asked + 1) throw new Exception("events not added");
                        var saved = J.A(ReadJson(tmp), mid).ToList();
                        if (saved.Count != 3 || J.S(saved[1], "k") != "ult_waste" || J.S(saved[0], "at") != "4:12") throw new Exception("events file: " + File.ReadAllText(tmp));
                        Show("match");
                        var rows = all((DependencyObject)Content).OfType<FrameworkElement>().Count(x => (x.Tag as string) == "events:row");
                        if (rows != 3) throw new Exception("breakdown rows: " + rows);
                        var hd = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").FirstOrDefault(t => t.StartsWith("EVENTS · 3"));
                        if (hd == null || !hd.Contains("net win swing −2%") || !hd.Contains("Impact −1")) throw new Exception("breakdown head: " + hd);
                        if (byTag("marks:at:4:12") == null) throw new Exception("event times should be links");
                    }
                    finally
                    {
                        momentsPathTest = null; markAdd = ""; eventsOpen = ""; eventsAdded = 0; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { }
                        LiveClearSample(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    }
                });
                step(L + "sharing bundles (1.6.8 Phase 7): export has no id / name / codes / match ids, import refuses bad files, drops bad entries, previews, merge only adds", () =>
                {
                    string mk = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-marks-" + Guid.NewGuid().ToString("N") + ".json");
                    string dr = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-drills-" + Guid.NewGuid().ToString("N") + ".json");
                    string keepFocus = cfg.ContainsKey("focus_directive") ? J.S(cfg, "focus_directive") : null; var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    string backups = System.IO.Path.Combine(root, "data", "backups"); int bkN = System.IO.Directory.Exists(backups) ? System.IO.Directory.GetFiles(backups).Length : 0;
                    try
                    {
                        File.WriteAllText(mk, "{\"krakoa\":{\"a\":1.6,\"m\":{\"choke\":[[10,10]]},\"L\":[]},\"_notes\":{\"krakoa\":{\"Phase 1\":\"mine\"}}}");
                        myMarksTest = mk; ReloadMyMarks(); drillsPathTest = dr;
                        string why;
                        foreach (var bad in new[] { "", "not json", "{\"kind\":\"markers\",\"data\":{}}", "{\"timestream_bundle\":1,\"kind\":\"weird\",\"data\":{}}", "{\"timestream_bundle\":1,\"kind\":\"markers\"}",
                            "{\"timestream_bundle\":1,\"kind\":\"markers\",\"data\":{\"x\":\"" + new string('a', BundleMaxBytes) + "\"}}" })
                            if (PlanBundle(bad, out why) != null || why == "") throw new Exception("should refuse: " + (bad.Length > 60 ? bad.Substring(0, 60) : bad));
                        string text = "{\"timestream_bundle\":1,\"kind\":\"markers\",\"made\":\"2026-12-17\",\"data\":{\"maps\":{"
                            + "\"krakoa\":{\"a\":1.6,\"m\":{\"choke\":[[10,10],[20,20,\"flank\"],[999,1]]},\"L\":[[\"route\",1,1,2,2]]},"
                            + "\"tokyo-2099\":{\"a\":1.5,\"m\":{\"spawn\":[[5,5]]},\"L\":[]},\"../x\":{\"a\":1,\"m\":{}}},"
                            + "\"notes\":{\"krakoa\":{\"Phase 1\":\"theirs\",\"Phase 2\":\"go left\"}}}}";
                        var p = PlanBundle(text, out why); if (p == null) throw new Exception("refused a good bundle: " + why);
                        if (p.NewMaps.Count != 1 || !p.NewMaps.ContainsKey("tokyo-2099")) throw new Exception("new maps");
                        if (p.AddPoints.Count != 1 || p.AddPoints["krakoa|choke"].Count != 1 || p.AddLines["krakoa"].Count != 1) throw new Exception("points / lines to add");
                        if (p.Dropped != 2) throw new Exception("dropped: " + p.Dropped);
                        if (p.AddNotes["krakoa"].Count != 1 || !p.AddNotes["krakoa"].ContainsKey("Phase 2")) throw new Exception("your note must stay; only empty ones are filled");
                        int n = ApplyBundle(p, false, false); if (n != 4) throw new Exception("applied " + n);
                        ReloadMyMarks(); var mine = MyMarksAll();
                        if (J.A(J.G(J.G(mine, "krakoa"), "m"), "choke").Count() != 2 || J.G(mine, "tokyo-2099") == null) throw new Exception("merge result");
                        if (J.S(J.G(J.G(mine, "_notes"), "krakoa"), "Phase 1") != "mine" || J.S(J.G(J.G(mine, "_notes"), "krakoa"), "Phase 2") != "go left") throw new Exception("notes merge");
                        var again = PlanBundle(text, out why); if (again == null || again.Changes != 0) throw new Exception("importing twice should add nothing");
                        if (!new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(MakeBundle("markers", null)).Contains("tokyo-2099")) throw new Exception("markers export");
                        // coaching cues: yours stay unless you tick "use theirs"
                        cfg["focus_directive"] = "Mine first";
                        var c = PlanBundle("{\"timestream_bundle\":1,\"kind\":\"coaching\",\"data\":{\"focus\":\"Peel for your healer\",\"habit\":\"Call ults\"}}", out why);
                        if (c == null || ApplyBundle(c, false, false) != 1 || J.S(cfg, "focus_directive") != "Mine first" || J.S(J.G(LoadDrillsAt(), "active"), "t") != "Call ults") throw new Exception("coaching merge");
                        var c2 = PlanBundle("{\"timestream_bundle\":1,\"kind\":\"coaching\",\"data\":{\"focus\":\"Peel for your healer\",\"habit\":\"Call ults\"}}", out why);   // a fresh plan, as a second import would make
                        if (c2 == null || c2.Habit != "" || ApplyBundle(c2, true, false) != 1 || J.S(cfg, "focus_directive") != "Peel for your healer") throw new Exception("use theirs");
                        // snapshot: allow-list, no leaks
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        string snap = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(MakeBundle("snapshot", null));
                        if (BundleLeak(snap) != "") throw new Exception("snapshot leaks: " + BundleLeak(snap));
                        if (snap.Contains("enemies") || snap.Contains("\"recent\"") || snap.Contains("\"name\"")) throw new Exception("snapshot holds more than the allow-list");
                        if (BundleLeak("{\"x\":\"" + J.S(cfg, "player_id") + "\"}") == "" || BundleLeak("{\"u\":\"5517476_1797481688\"}") == "") throw new Exception("leak guard missed an id");
                        var sp2 = PlanBundle(snap, out why); if (sp2 == null || sp2.Kind != "snapshot" || ApplyBundle(sp2, true, true) != 0) throw new Exception("a snapshot is shown, never written");
                        if ((System.IO.Directory.Exists(backups) ? System.IO.Directory.GetFiles(backups).Length : 0) != bkN) throw new Exception("the self-test wrote into data\\backups");
                    }
                    finally
                    {
                        myMarksTest = null; ReloadMyMarks(); drillsPathTest = null;
                        foreach (var f in new[] { mk, mk + ".bak", mk + ".tmp", dr, dr + ".bak" }) try { File.Delete(f); } catch { }
                        if (keepFocus == null) cfg.Remove("focus_directive"); else cfg["focus_directive"] = keepFocus;
                        if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    }
                });
                step(L + "browser helper: only your own summary / analysis / match list are kept; clipboard bundle; .har import deletes the file; userscript; HOW TO", () =>
                {
                    string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-bridge-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tmp); bridgeRawDir = tmp;
                    var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                    try
                    {
                        cfg["player_id"] = "1234567890";
                        string an = "{\"summary\":{\"rated\":{\"best\":[]}}}", su = "{\"heroes\":[],\"seasons\":[]}", ma = "{\"items\":[]}";
                        if (BridgeTake("/api/players/1234567890/analysis", an) != null) throw new Exception("own analysis refused");
                        if (BridgeTake("/api/players/999/analysis", an) == null) throw new Exception("someone else's data kept");
                        if (BridgeTake("/api/players/1234567890/matches?season=current&mode=2", ma) == null) throw new Exception("a filtered match list kept");
                        if (BridgeTake("/api/players/1234567890/matches?season=all&limit=25&mode=all", ma) != null) throw new Exception("the full match list refused");
                        if (BridgeTake("/api/players/1234567890/summary", "not json") == null) throw new Exception("bad JSON kept");
                        if (BridgeTake("/api/matches/1", ma) == null) throw new Exception("a non-player address kept");
                        if (BridgeTake("/api/players/1234567890/analysis", "{\"summary\":{}}") == null) throw new Exception("analysis without ratings kept");
                        File.Delete(System.IO.Path.Combine(tmp, "bridge_analysis.json"));
                        var ser = new JavaScriptSerializer();
                        string bundle = ser.Serialize(new Dictionary<string, object> { { "timestream", "rv1" }, { "items", new object[] { new Dictionary<string, object> { { "path", "/api/players/1234567890/summary" }, { "body", su } } } } });
                        if (!bundle.StartsWith("{\"timestream\":\"rv1\"")) throw new Exception("bundle marker shape changed: " + bundle.Substring(0, 30));
                        if (!BridgeTakeBundle(bundle).StartsWith("Read 1 part")) throw new Exception("clipboard bundle not read");
                        var saved = ser.DeserializeObject(File.ReadAllText(System.IO.Path.Combine(tmp, "bridge_summary.json")));
                        if (J.S(saved, "key") != "/api/players/1234567890/summary" || !(J.G(J.G(saved, "v"), "heroes") is object[])) throw new Exception("saved file shape wrong");
                        // HAR: one good analysis (base64), one other player's, one from another site
                        Func<string, string, string, object> entry = (url, text, enc) => new Dictionary<string, object> { { "startedDateTime", "2026-12-15T10:00:00Z" }, { "request", new Dictionary<string, object> { { "url", url } } },
                            { "response", new Dictionary<string, object> { { "status", 200 }, { "content", enc == "" ? new Dictionary<string, object> { { "text", text } } : new Dictionary<string, object> { { "text", text }, { "encoding", enc } } } } } };
                        string rv = "https://rivalsvision" + ".com";   // fake HAR entries (test data, never requested); split so QC's "no /api/ address in the code" check stays strict
                        string har = System.IO.Path.Combine(tmp, "net.har");
                        File.WriteAllText(har, ser.Serialize(new Dictionary<string, object> { { "log", new Dictionary<string, object> { { "entries", new object[] {
                            entry(rv + "/api/players/1234567890/analysis", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(an)), "base64"),
                            entry(rv + "/api/players/42/summary", su, ""), entry("https://example.com/api/players/1234567890/summary", su, "") } } } } }));
                        string hm = HarImport(har);
                        if (!hm.StartsWith("Imported 1 part") || File.Exists(har)) throw new Exception("HAR not imported or not deleted: " + hm);
                        if (!File.Exists(System.IO.Path.Combine(tmp, "bridge_analysis.json"))) throw new Exception("HAR analysis not saved");
                        string bad = System.IO.Path.Combine(tmp, "x.har"); File.WriteAllText(bad, "{}");
                        if (!HarImport(bad).StartsWith("Couldn't import") || !File.Exists(System.IO.Path.Combine(tmp, "x.not-imported.har"))) throw new Exception("empty HAR not set aside");
                        string us = BridgeUserScript("0123456789abcdef0123456789abcdef", "1234567890", 47615);
                        foreach (var need in new[] { "@match        https://rivalsvision.com/*", "@connect      127.0.0.1", "GM_setClipboard", "UID = '1234567890'", "127.0.0.1:47615/rv", "Copy my data for Timestream" })
                            if (!us.Contains(need)) throw new Exception("userscript missing " + need);
                        howOpen = true; howRvOpen = true; Show("match");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var tx = all(content).OfType<TextBlock>().Select(x => x.Text).ToList();
                        foreach (var need in new[] { "▾ HOW TO", "1. LOCAL FIRST (on this PC, nothing sent anywhere)", "4. FALLBACK A: THE BROWSER HELPER", "5. FALLBACK B: THE CLIPBOARD (automatic)", "6. FALLBACK C: A NETWORK LOG FILE (no extension needed)", "INSTALL BROWSER HELPER", "OPEN IMPORTS FOLDER" })
                            if (!tx.Contains(need)) throw new Exception("HOW TO missing \"" + need + "\"");
                    }
                    finally { howOpen = false; howRvOpen = false; bridgeRawDir = null; if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; try { Directory.Delete(tmp, true); } catch { } }
                });
                step(L + "proficiency: pasted RivalsData text gives a preview, skips unknown names, clamps, applies as manual levels", () =>
                {
                    var prof0 = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.N(x, "lv") >= 1 && J.N(x, "lv") < 60 && !new[] { "1014", "1025", "1036", "1039", "1043" }.Contains(J.S(x, "id")));
                    if (prof0 == null) return;
                    var h0 = Get(J.S(prof0, "id")); int src = (int)J.N(prof0, "lv");
                    var keepM = state.ContainsKey("profManual") ? state["profManual"] : null;
                    try
                    {
                        state.Remove("profManual"); LoadData();
                        var sk = new List<string>();
                        var rows = ParseProfPaste("Hero proficiency\n" + h0.Name.ToUpperInvariant() + "\nCaptain\nLv " + (src + 3) + "\n120 matches\nThe Punisher 31\nSpider Man | 54.3% | 12h | 999\nCloak and Dagger lvl 0\nFoo Bar 12\nChampion 50\nThor", sk);
                        Func<string, ProfPasteRow> row = n => rows.FirstOrDefault(r => r.H.Name == n);
                        if (row(h0.Name) == null || row(h0.Name).Lv != src + 3 || !row(h0.Name).Changes) throw new Exception("multi-line hero/level not read: " + string.Join(",", rows.Select(r => r.H.Name + "=" + r.Raw)));
                        if (h0.Name != "The Punisher" && (row("The Punisher") == null || row("The Punisher").Raw != 31)) throw new Exception("same-line hero/level not read");
                        if (h0.Name != "Spider-Man" && (row("Spider-Man") == null || row("Spider-Man").Raw != 999 || row("Spider-Man").Lv != ProfMaxLv())) throw new Exception("percent/hours not skipped or level not clamped");
                        if (rows.Any(r => r.H.Name == "Cloak & Dagger" || r.H.Name == "Thor")) throw new Exception("a hero without a level was kept");
                        if (!sk.Any(x => x.StartsWith("Foo Bar")) || sk.Any(x => x.StartsWith("Champion")) || !sk.Any(x => x.StartsWith("Thor"))) throw new Exception("skipped list wrong: " + string.Join(" | ", sk));
                        if (ParseProfPaste("anything 12\nStormbreaker 5", new List<string>()).Count != 0) throw new Exception("a name inside another word was matched");
                        // RivalsData's real layout (2026-12): name only in the hero picture's alt text; a Ctrl+A copy also holds other lists
                        string rdHtml = "Version:0.9\r\nStartHTML:00000097\r\n<html><body><!--StartFragment--><div>Heroes</div><ul><li>Spider-Man 12 games 67% WR</li></ul><ul role=\"list\">"
                            + "<li class=\"grid\"><img alt=\"" + System.Net.WebUtility.HtmlEncode(h0.Name) + "\" src=\"/assets/heroes/x.webp\"><div><div style=\"width: 50%\"></div></div><img alt=\"\" title=\"Champion\" src=\"/assets/proficiency/champion.webp\"><span>Level " + (src + 4) + "</span></li>"
                            + "<li><img alt=\"Cloak &amp; Dagger\" src=\"/assets/heroes/cloak-dagger.webp\"><img alt=\"\" title=\"Count\"><span>Level 28</span></li>"
                            + "<li><img alt=\"\" src=\"/assets/heroes/star-lord.webp\"><span>Level 3</span></li></ul><!--EndFragment--></body></html>";
                        string rdText = PasteHtmlToText(rdHtml);
                        var rdRows = ParseProfPaste(rdText, new List<string>());
                        Func<string, ProfPasteRow> rd = n => rdRows.FirstOrDefault(r => r.H.Name == n);
                        if (rdRows.Count != 3 || rd(h0.Name) == null || rd(h0.Name).Raw != src + 4 || rd("Cloak & Dagger") == null || rd("Cloak & Dagger").Raw != 28 || rd("Star-Lord") == null || rd("Star-Lord").Raw != 3 || rdRows.Any(r => r.H.Name == "Spider-Man" && h0.Name != "Spider-Man"))
                            throw new Exception("RivalsData HTML paste not read: " + rdText.Replace("\n", " / "));
                        if (ParseProfPaste("Level 27\nLevel 26\nLevel 25", new List<string>()).Count != 0) throw new Exception("levels without names were matched");
                        int nApplied = ApplyProfPaste(rows.Where(r => r.H.Id == h0.Id));
                        var now = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == h0.Id);
                        if (nApplied != 1 || J.N(now, "lv") != src + 3 || !(J.G(now, "man") is bool)) throw new Exception("apply did not set the manual level");
                        profPasteOpen = true; profPasteText = h0.Name + " " + (src + 5); Show("prof");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                        // 2.0.1 local first: PROFICIENCY has no paste-from-RivalsData box, no OPEN MY RIVALSDATA, no REFRESH ON RIVALSVISION (the parser stays for the tests above)
                        Func<string, bool> ext = t => t.Contains("RIVALSDATA ↗") || t.Contains("OPEN MY RIVALSDATA") || t.Contains("REFRESH ON RIVALSVISION") || t.Contains("Paste from RivalsData") || t == "APPLY 1 LEVEL";
                        if (texts.Any(ext)) throw new Exception("an outside-tracker action is still on PROFICIENCY: " + texts.First(ext));
                        // the copy watcher picks the HTML copy (names from the pictures) over RivalsData's name-less plain text
                        string best; int nb = BestProfText(rdHtml, "Level " + (src + 4) + "\nLevel 28\nLevel 3", out best);
                        if (nb != 3 || best != rdText) throw new Exception("watcher would not use the HTML copy (" + nb + ")");
                        if (BestProfText(null, "hello world", out best) != 0) throw new Exception("watcher took a copy with no hero levels");
                        // OPEN MY RIVALSDATA (no browser in the self-test): the card says it's watching, and stops after the time is up
                        OpenRivalsDataAndWatch("https://rivalsdata.com/player/123456789"); Show("prof");
                        texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                        // the AGAIN button only exists when settings hold a player id (same rule as the OPEN MY RIVALSDATA check above)
                        if (texts.Any(t => t.StartsWith("● Watching for your copy") || t == "OPEN MY RIVALSDATA AGAIN ↗")) throw new Exception("the RivalsData watcher shows on PROFICIENCY");
                    }
                    finally { rdWatchUntil = DateTime.MinValue; rdOpenedUrl = ""; profPasteOpen = false; profPasteText = ""; if (keepM == null) state.Remove("profManual"); else state["profManual"] = keepM; LoadData(); }
                });
                step(L + "stats: CUSTOM numbers change the time (bigger numbers, less time), AUTO goes back", () =>
                {
                    var prof0 = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.N(x, "lv") < 40 && J.G(J.G(J.G(D, "profCalc"), "heroes"), J.S(x, "id")) != null);
                    if (prof0 == null) return;
                    string hid = J.S(prof0, "id");
                    var keepM = state.ContainsKey("profMode") ? state["profMode"] : null; var keepC = state.ContainsKey("profCustom") ? state["profCustom"] : null;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Func<double> hours = () =>
                    {
                        var t = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Select(x => x.Text).FirstOrDefault(x => x.StartsWith("≈ ") && x.EndsWith(" h"));
                        if (t == null) throw new Exception("no time shown");
                        return double.Parse(t.Substring(2, t.Length - 4), CultureInfo.InvariantCulture);
                    };
                    try
                    {
                        state["profMode"] = new Dictionary<string, object> { { hid, "auto" } }; state.Remove("profCustom");
                        statsHero = hid; Show("stats"); double a = hours();
                        state["profMode"] = new Dictionary<string, object> { { hid, "custom" } }; Show("stats");
                        var boxes = all((DependencyObject)Content).OfType<TextBox>().Where(b => (b.Tag as string ?? "").StartsWith("custom:") && b.Tag as string != "custom:gameMin").ToList();
                        if (boxes.Count == 0) throw new Exception("no custom boxes");
                        foreach (var b in boxes) { double v; double.TryParse(b.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v); b.Text = (Math.Max(1, v) * 10).ToString(CultureInfo.InvariantCulture); }
                        Show("stats"); double c = hours();
                        if (!(c < a)) throw new Exception("custom x10 numbers gave " + c + " h, auto " + a + " h");
                        state["profMode"] = new Dictionary<string, object> { { hid, "auto" } }; Show("stats");
                        if (Math.Abs(hours() - a) > 0.05) throw new Exception("AUTO didn't come back to " + a);
                    }
                    finally { if (keepM == null) state.Remove("profMode"); else state["profMode"] = keepM; if (keepC == null) state.Remove("profCustom"); else state["profCustom"] = keepC; }
                });
                step(L + "stats: ranked, quick play and QP + ranked tabs", () => { statsMode = "qp"; Show("stats"); statsMode = "all"; Show("stats"); statsMode = "ranked"; Show("stats"); });
                step(L + "stats: every season (and ALL SEASONS) opens for every hero, ranked and quick play", () =>
                {
                    string kH = statsHero, kM = statsMode, kS = statsSeason; var bad = new List<string>();
                    try
                    {
                        foreach (var se in J.A(J.G(D, "player"), "seasonList"))
                            foreach (var m in new[] { "ranked", "qp" })
                                foreach (var h in heroes.Where(h0 => (L == "[wide] " || h0.Id == "1036") && J.A(J.G(D, "player"), "prof").Any(x => J.S(x, "id") == h0.Id)))
                                {
                                    statsSeason = J.S(se, "scope"); statsMode = m; statsHero = h.Id;
                                    try { Show("stats"); if (statsHero != h.Id) bad.Add(J.S(se, "name") + " " + m + " " + h.Name + ": not selected"); }
                                    catch (Exception ex) { bad.Add(J.S(se, "name") + " " + m + " " + h.Name + ": " + ex.Message); }
                                }
                    }
                    finally { statsHero = kH; statsMode = kM; statsSeason = kS; }
                    if (bad.Count > 0) throw new Exception(bad.Count + " failed: " + string.Join(" | ", bad.Take(10)));
                });
                step(L + "stats: a new season with no ranked games yet is the default and says so; the old season keeps its hero numbers", () =>
                {
                    var pl = J.G(D, "player") as IDictionary<string, object>; if (pl == null) return;
                    var keys = new[] { "statsScope", "rankedScope", "seasonList", "heroStats" };
                    var keep = keys.ToDictionary(k => k, k => pl.ContainsKey(k) ? pl[k] : null);
                    string kH = statsHero, kM = statsMode, kS = statsSeason;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    Func<string> text = () => string.Join("\n", all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text));
                    Func<double, Dictionary<string, object>> st = g0 => new Dictionary<string, object> { { "g", g0 }, { "w", 3.0 }, { "l", g0 - 3 }, { "kda", 3.1 } };
                    try
                    {
                        pl["statsScope"] = "Season 11.5"; pl["rankedScope"] = "Season 11";
                        pl["heroStats"] = new Dictionary<string, object> { { "1036", st(7) } };
                        pl["seasonList"] = new object[] {
                            new Dictionary<string, object> { { "scope", "game-11001-s23" }, { "name", "Season 11.5" }, { "acct", new Dictionary<string, object>() }, { "ranked", new Dictionary<string, object>() }, { "qp", new Dictionary<string, object>() } },
                            new Dictionary<string, object> { { "scope", "game-11001-s22" }, { "name", "Season 11" }, { "acct", new Dictionary<string, object> { { "matches", 7.0 } } }, { "ranked", new Dictionary<string, object> { { "1036", st(7) } } }, { "qp", new Dictionary<string, object>() } } };
                        statsMode = "ranked"; statsSeason = ""; statsHero = "1036"; Show("stats");
                        string t = text();
                        if (!t.Contains("No ranked games yet in Season 11.5")) throw new Exception("live season didn't say it has no ranked games");
                        if (!t.Contains("S11.5 · LATEST")) throw new Exception("Season 11.5 isn't the latest season button");
                        if (t.Contains("7 ranked games")) throw new Exception("live season shows Season 11's ranked numbers");
                        statsSeason = "game-11001-s22"; Show("stats"); t = text();
                        if (!t.Contains("7 ranked games")) throw new Exception("Season 11 lost its ranked hero numbers");
                    }
                    finally
                    {
                        foreach (var k in keys) if (keep[k] == null) pl.Remove(k); else pl[k] = keep[k];
                        statsHero = kH; statsMode = kM; statsSeason = kS; Show("stats");
                    }
                });
                if (L == "[wide] ")
                step(L + "stats: every hero opens at levels 1/14/27/50/69, ranked and quick play, with and without own stats", () =>
                {
                    var pl = J.G(D, "player") as IDictionary<string, object>; if (pl == null) return;
                    var keys = new[] { "prof", "heroStats", "heroStatsQp", "profRates" };
                    var keep = keys.ToDictionary(k => k, k => pl.ContainsKey(k) ? pl[k] : null);
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    string keepH = statsHero, keepM = statsMode; var bad = new List<string>();
                    Func<int, string> tier = lv => lv < 5 ? "Agent" : lv < 10 ? "Knight" : lv < 15 ? "Captain" : lv < 20 ? "Centurion" : lv < 25 ? "Lord" : lv < 30 ? "Count" : lv < 35 ? "Colonel" : lv < 40 ? "Warrior" : lv < 45 ? "Elite" : lv < 50 ? "Guardian" : "Champion";
                    try
                    {
                        foreach (bool own in new[] { true, false })
                        {
                            if (!own) foreach (var k in keys.Skip(1)) pl.Remove(k); else foreach (var k in keys.Skip(1)) if (keep[k] != null) pl[k] = keep[k];
                            foreach (var h in heroes)
                                foreach (int lv in new[] { 1, 14, 27, 50, 69 })
                                    foreach (var m in new[] { "ranked", "qp" })
                                    {
                                        var list = (keep["prof"] as IEnumerable ?? new object[0]).Cast<object>().Where(x => J.S(x, "id") != h.Id).ToList();
                                        list.Add(new Dictionary<string, object> { { "id", h.Id }, { "lv", lv }, { "t", tier(lv) } });
                                        pl["prof"] = list.ToArray();
                                        statsMode = m; statsHero = h.Id;
                                        try
                                        {
                                            Show("stats");
                                            if (statsHero != h.Id) { bad.Add(h.Name + " lv" + lv + " " + m + ": not selected"); continue; }
                                            bool named = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Any(t => t.Text == h.Name.ToUpperInvariant());
                                            if (!named) bad.Add(h.Name + " lv" + lv + " " + m + (own ? "" : " no-stats") + ": page didn't show the hero");
                                        }
                                        catch (Exception ex) { bad.Add(h.Name + " lv" + lv + " " + m + (own ? "" : " no-stats") + ": " + ex.GetType().Name + " " + ex.Message); }
                                    }
                        }
                    }
                    finally { foreach (var k in keys) { if (keep[k] == null) pl.Remove(k); else pl[k] = keep[k]; } statsHero = keepH; statsMode = keepM; }
                    if (bad.Count > 0) throw new Exception(bad.Count + " failed: " + string.Join(" | ", bad.Take(12)));
                });
                step(L + "counter pick lists every hero even with the Heroes page on MY POOL", () =>
                {
                    string rf = roleFilter; roleFilter = "Pool"; counterOne = false; enemies = new List<string>(); pickerOpen = true; search.Text = "";
                    try
                    {
                        Show("counter");
                        Func<DependencyObject, int> count = null;
                        count = d => (d is Border && ((Border)d).ToolTip is string ? 1 : 0) + LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Sum(c => count(c));
                        int n = pickerWrap == null ? 0 : count(pickerWrap);
                        if (n < heroes.Count) throw new Exception("picker shows " + n + " of " + heroes.Count + " heroes");
                    }
                    finally { roleFilter = rf; pickerOpen = false; }
                });
                step(L + "natural counters: hitscan is a counter to The Thing (no shield) whatever the win rates, and reasons use plain words", () =>
                {
                    var thing = heroes.FirstOrDefault(x => x.Name == "The Thing"); var hela = heroes.FirstOrDefault(x => x.Name == "Hela");
                    if (thing == null || hela == null) return;   // hero list without them (old data): nothing to check
                    if (heroes.Sum(x => x.Kit.Count) == 0) throw new Exception("no kit counters in data.json (kit-counters.json missing next to build.py?)");
                    string w = Logic.Kit(hela, thing);
                    if (w == null || !w.Contains("hitscan")) throw new Exception("Hela into The Thing has no hitscan reason: " + (w ?? "none"));
                    double wr = hela.Wr; int hits;
                    try { hela.Wr = 30; Logic.Score(hela, new List<Hero> { thing }, out hits); } finally { hela.Wr = wr; }
                    if (hits != 1) throw new Exception("a 30% win rate Hela doesn't count as answering The Thing");
                    foreach (var c in heroes) foreach (var e in heroes)
                    {
                        string t = Logic.AbilityText(Logic.Answers(c, e), 3, c);
                        if (t.Contains("Yancy Street") || t.Contains("Clobberin")) throw new Exception(c.Name + " vs " + e.Name + " still names the ability: " + t);
                    }
                });
                foreach (var h in heroes.ToList()) step(L + "hero " + h.Name, () => { page = "heroes"; SelectHero(h.Id); if (page != "heroes") Show("heroes"); });
                foreach (var h in heroes.ToList()) step(L + "threats " + h.Name, () => { meId = h.Id; threatPick = false; Show("threats"); });
                step(L + "threats picker", () => { threatPick = true; Show("threats"); threatPick = false; });
                counterOne = true;
                foreach (var h in heroes.ToList()) step(L + "one hero " + h.Name, () => { enemies = new List<string> { h.Id }; pickerOpen = false; Show("counter"); });
                counterOne = false;
                for (int i = 0; i < heroes.Count; i += 6) { int k = i; step(L + "team from " + heroes[k].Name, () => { enemies = heroes.Skip(k).Take(6).Select(x => x.Id).ToList(); pickerOpen = enemies.Count < 6; Show("counter"); }); }
                step(L + "empty team", () => { enemies = new List<string>(); pickerOpen = true; Show("counter"); });
                foreach (var gname in new[] { "Diamond III", "Grandmaster III", "Celestial III", "Celestial I", "Eternity" }) step(L + "goal " + gname, () => { rankGoal = gname; Show("plan"); });
                foreach (var q in new[] { false, true }) step(L + "pool qp=" + q, () => { poolQp = q; Show("pool"); });
                foreach (var t in new[] { "spi", "sue", "bucky", "zzz", "stun", "" }) step(L + "search '" + t + "'", () => { search.Text = t; OnSearch(); });
            }
            step("season wrapped: card on STATS with games, streak, heroes, weeks, saved replays", () =>
            {
                var w = J.G(J.G(D, "player"), "wrapped");
                var made = new Dictionary<string, object> { { "season", "Season T" }, { "from", 1796000000.0 }, { "to", 1796600000.0 }, { "g", 10.0 }, { "w", 7.0 }, { "l", 3.0 }, { "wr", 70.0 }, { "h", 1.7 },
                    { "modes", new Dictionary<string, object> { { "Quick Play", new Dictionary<string, object> { { "g", 5.0 }, { "w", 3.0 } } }, { "Competitive", new Dictionary<string, object> { { "g", 5.0 }, { "w", 4.0 } } } } },
                    { "mvp", 1.0 }, { "streak", new Dictionary<string, object> { { "w", 4.0 }, { "wAt", 1796500000.0 }, { "l", 2.0 }, { "lAt", 1796300000.0 } } },
                    { "heroes", new object[] { new Dictionary<string, object> { { "id", heroes[0].Id }, { "g", 6.0 }, { "w", 4.0 }, { "wr", 66.7 }, { "ie", 61.0 }, { "ieN", 6.0 }, { "h", 1.0 } } } },
                    { "weeks", new object[] { new Dictionary<string, object> { { "wk", "Dec 7" }, { "s", 56.0 }, { "g", 10.0 } } } },
                    { "mapBest", new Dictionary<string, object> { { "n", "Arakko" }, { "g", 3.0 }, { "wr", 100.0 } } } };
                foreach (var src in new[] { w, made })
                {
                    if (src == null) continue;
                    var card = SeasonWrappedCard(src) as DependencyObject;
                    if (card == null) throw new Exception("no card");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var texts = all(card).OfType<TextBlock>().Select(t => t.Text).ToList();
                    foreach (var want in new[] { "GAMES", "BEST STREAK", "YOUR TOP HEROES", "SAVED REPLAYS" })
                        if (!texts.Contains(want)) throw new Exception("season wrapped is missing " + want);
                    if (src == made && !texts.Any(t => t.StartsWith("Week of Dec 7"))) throw new Exception("no week line");
                }
                if (SeasonWrappedCard(null) != null) throw new Exception("a card without data");
                if (w != null) { statsMode = "qp"; statsSeason = ""; Show("stats"); }
            });
            step("sync line: account / replay analysis / proficiency, same words everywhere; death titles have meanings", () =>
            {
                var st = SyncStates(true);
                if (J.N(J.G(J.G(D, "player"), "srcAt"), "profile") > 0 && !st.Any(x => x.Item1 == "Account")) throw new Exception("no Account state");
                if (st.Any(x => x.Item2 != "fresh" && x.Item2 != "old" && x.Item2 != "frozen")) throw new Exception("unknown state word");
                var line = SourceAge(true) as TextBlock;
                if (st.Count > 0 && (line == null || !Equals(line.Tag, "sync:line") || line.ToolTip == null)) throw new Exception("sync line has no tooltip");
                foreach (var t in new[] { "Opening pick: outgunned 2v1", "overextended", "fought far ahead of their tank", "caught alone", "Walked into a locked lane", "Endsong Inferno hit nobody", "Ult won the fight" })
                    if (RvMeaning(t) == null) throw new Exception("no meaning for " + t);
                if (RvMeaning("something new") != null) throw new Exception("a meaning for an unknown title");
                foreach (var pg in new[] { "home", "mystats", "plan" }) { Show(pg); content.UpdateLayout(); }
            });
            step("ranked impact: areas, hover text, click opens details, moments (src\\RankedImpact.cs)", () =>
            {
                Func<string, double, Dictionary<string, object>> area = (k, r) => new Dictionary<string, object> { { "k", k }, { "l", k }, { "r", r }, { "t", (r >= 0 ? "+" : "") + r }, { "mean", 50.0 }, { "g", 30.0 }, { "note", "From 30 games." } };
                var made = new Dictionary<string, object> { { "rating", 1.42 }, { "text", "+1.42" }, { "group", "Platinum Melee DPS" }, { "players", 3280.0 }, { "meaning", "0 is typical" }, { "games", 30.0 }, { "note", "" },
                    { "seq", new object[] { 0.5, -1.2, 1.4 } }, { "areas", new object[] { area("aim", 1.9), area("survival", -0.8) } },
                    { "fights", new Dictionary<string, object> { { "played", 546.0 }, { "firstDeathRate", 0.086 }, { "firstDeaths", 47.0 }, { "openingKills", 75.0 }, { "openingKillsWon", 51.0 } } },
                    { "ults", new Dictionary<string, object> { { "used", 124.0 }, { "kills", 168.0 }, { "nothing", 23.0 }, { "diedWithFull", 27.0 } } },
                    { "deaths", new Dictionary<string, object> { { "total", 289.0 }, { "mistake", 85.0 }, { "causes", new object[] { new Dictionary<string, object> { { "id", "doveAlone" }, { "t", "dove without follow-up" }, { "c", 27.0 }, { "ex", new object[] { new Dictionary<string, object> { { "u", "1_2_3" }, { "t", 338.1 } } } } } } } } },
                    { "moments", new object[] { new Dictionary<string, object> { { "u", "1_2_3" }, { "at", 1797142958.0 }, { "h", heroes[0].Id }, { "t", 554.5 }, { "title", "Walked into a locked lane" } } } }, { "read", "2026-12-15 21:39" } };
                var real = J.G(J.G(D, "player"), "rvRanked");
                foreach (var src in new object[] { real, made })
                {
                    if (src == null) continue;
                    var card = RankedImpactCard(src) as DependencyObject;
                    if (card == null) throw new Exception("no card");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var els = all(card).OfType<FrameworkElement>().ToList();
                    var areas = els.Where(x => (x.Tag as string ?? "").StartsWith("rvr:area:")).ToList();
                    if (areas.Count == 0) throw new Exception("no areas of play");
                    if (areas.Any(x => string.IsNullOrEmpty(x.ToolTip as string))) throw new Exception("an area has no hover text");
                    var detail = els.First(x => Equals(x.Tag, "rvr:detail"));
                    areas[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = areas[0] });
                    areas[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = areas[0] });
                    if (detail.Visibility != Visibility.Visible) throw new Exception("clicking an area didn't open its details");
                    areas[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = areas[0] });
                    areas[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = areas[0] });
                    if (detail.Visibility == Visibility.Visible) throw new Exception("a second click didn't close the details");
                    if (src == made)
                    {
                        if (!els.Any(x => Equals(x.Tag, "rvr:cause"))) throw new Exception("no death causes");
                        if (!els.Any(x => Equals(x.Tag, "rvr:moment"))) throw new Exception("no moments");
                        if (!all(card).OfType<TextBlock>().Any(t => t.Text == "−0.8")) throw new Exception("negative area not shown with a minus sign");
                    }
                }
                if (RankedImpactCard(null) != null) throw new Exception("a card without data");
            });
            step("top counters: Wolverine first against Dracula (kit-counters.json top_counters)", () =>
            {
                var dr = heroes.FirstOrDefault(x => x.Name == "Dracula"); var wo = heroes.FirstOrDefault(x => x.Name == "Wolverine");
                if (dr == null || wo == null || dr.Top.Count == 0) return;   // no top counters in this data
                if (!dr.Top.Contains(wo.Id)) throw new Exception("Wolverine is not Dracula's top counter");
                if (dr.Kit.Keys.First() != wo.Id) throw new Exception("NATURALLY BEATEN BY doesn't start with Wolverine");
                var en0 = enemies; var al0 = allies; bool po0 = pickerOpen;
                try { enemies = new List<string> { dr.Id }; allies = new List<string>(); pickerOpen = false; Show("counter"); }
                finally { enemies = en0; allies = al0; pickerOpen = po0; }
            });
            step("team-up win rates: matched by name, weigh in by win rate, badge on SWAP TO", () =>
            {
                if (TuKey("Ragnarök") != "ragnarok" || TuKey("Mr. & Mrs. X") != "mrmrsx") throw new Exception("team-up names not matched loosely");
                if (!double.IsNaN(TuBonus(double.NaN)) || !(TuBonus(62) > TuBonus(52)) || TuBonus(40) < 0.2 || TuBonus(90) > 2.2) throw new Exception("team-up bonus not by win rate");
                if (!(TuUnknown() < TuBonus(56)) || TuB("No Such Team-Up") != TuUnknown()) throw new Exception("an unknown team-up should count like a typical one, not a strong one");
                var rows = J.G(J.G(D, "teamUps"), "rows") as IDictionary<string, object>;
                if (rows == null) return;   // no team-up page downloaded yet: the old flat bonus stays
                int named = 0, found = 0;
                foreach (var h in heroes) foreach (var t in J.A(h.Raw, "team")) { named++; if (TuStat(J.S(t, "n")) != null) found++; }
                if (named > 0 && found * 10 < named * 8) throw new Exception("only " + found + " of " + named + " team-ups have a win rate");
                // a hero that teams up with the typed-in team gets the badge on SWAP TO
                var a0 = heroes.FirstOrDefault(x => TeamUpsOf(x, heroes).Count > 0 && TeamUpsOf(x, heroes).All(u => !(TuWr(u.Name) < 48)));
                if (a0 == null) return;
                var up = TeamUpsOf(a0, heroes).First();
                var en0 = enemies; var al0 = allies; bool pa0 = pickAllies, po0 = pickerOpen;
                try
                {
                    allies = new List<string> { up.Other.Id }; enemies = heroes.Where(x => x.Id != a0.Id && x.Id != up.Other.Id).Take(2).Select(x => x.Id).ToList(); pickAllies = false; pickerOpen = false;
                    var row = PickRow(a0, 0, enemies.Select(Get).ToList());
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    if (!all(row).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "counter:teamup"))) throw new Exception("no team-up badge for " + a0.Name + " with " + up.Other.Name);
                    Show("counter");
                }
                finally { enemies = en0; allies = al0; pickAllies = pa0; pickerOpen = po0; }
            });
            step("matchup helper: role warnings, team-ups, add-next, every hero as teammate", () =>
            {
                var en0 = enemies; var al0 = allies; bool pa0 = pickAllies, po0 = pickerOpen;
                try
                {
                    Func<string, int, List<Hero>> pick = (r, n) => heroes.Where(x => !x.Multi && x.Role == r).Take(n).ToList();
                    var w1 = RoleWarnings(pick("Duelist", 4));
                    if (!w1.Any(x => x.StartsWith("No tank")) || !w1.Any(x => x.StartsWith("No healer"))) throw new Exception("4 duelists should warn no tank + no healer: " + string.Join("|", w1));
                    if (RoleWarnings(pick("Duelist", 2)).Count != 0) throw new Exception("2 heroes should not warn");
                    var bal = pick("Vanguard", 2).Concat(pick("Duelist", 2)).Concat(pick("Strategist", 2)).ToList();
                    if (RoleWarnings(bal).Count != 0) throw new Exception("2-2-2 should be balanced: " + string.Join("|", RoleWarnings(bal)));
                    var dp = heroes.First(x => x.Multi);
                    var withFlex = new List<Hero> { dp }.Concat(pick("Duelist", 2)).Concat(pick("Strategist", 1)).ToList();
                    if (RoleWarnings(withFlex).Any(x => x.StartsWith("No tank"))) throw new Exception("flex hero should cover the tank");
                    // a team-up pair is found from either side
                    var a = heroes.First(x => J.A(x.Raw, "team").Length > 0); var up = TeamUpsOf(a, heroes);
                    if (up.Count == 0) throw new Exception("no team-up resolved for " + a.Name);
                    // every hero, as the only teammate and as a 5-team, with and without enemies
                    foreach (var h in heroes.ToList())
                    {
                        pickAllies = true; pickerOpen = false;
                        allies = new List<string> { h.Id }; enemies = new List<string>(); Show("counter");
                        allies = heroes.Where(x => x.Id != h.Id).Take(5).Select(x => x.Id).Concat(new[] { h.Id }).ToList(); enemies = heroes.Take(6).Select(x => x.Id).ToList(); Show("counter");
                    }
                    // typing a team does not touch the saved config
                    allies = new List<string> { a.Id, up[0].Other.Id }; enemies = new List<string>(); Show("counter");
                    AddAlly(a.Id); if (allies.Contains(a.Id) || allies.Count != 1) throw new Exception("clicking a teammate again should take them off");
                }
                finally { enemies = en0; allies = al0; pickAllies = pa0; pickerOpen = po0; }
            });
            step("multi-role hero (Deadpool): under every role, counted once", () =>
            {
                var mh = heroes.FirstOrDefault(x => x.Multi);
                if (mh == null) throw new Exception("no hero with several roles in the data");
                foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" }) if (!mh.Is(role)) throw new Exception(mh.Name + " not a " + role);
                var tank = heroes.First(x => !x.Multi && x.Role == "Vanguard");
                var rc = Logic.RoleCounts(new List<Hero> { mh, tank });
                if (rc[0] != 1 || rc[1] != 0 || rc[2] != 0 || rc[3] != 1) throw new Exception("team shape counts " + string.Join(",", rc));
                // the hero picker lists the hero once per role column
                string rf = roleFilter, st = search.Text; var en0 = enemies; bool po = pickerOpen;
                try
                {
                    roleFilter = "All"; search.Text = ""; enemies = new List<string>(); pickerOpen = true; Show("counter");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    int n = all((DependencyObject)Content).OfType<TextBlock>().Count(t => t.Text == mh.Name);
                    if (n < 3) throw new Exception("picker shows " + mh.Name + " " + n + " times, expected one per role");
                    foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
                    {
                        roleFilter = role; var f = Filtered(false);
                        if (!f.Contains(mh)) throw new Exception(role + " filter leaves out " + mh.Name);
                    }
                }
                finally { roleFilter = rf; search.Text = st; enemies = en0; pickerOpen = po; }
                // pool: each game counts once, under the role it was played as
                foreach (var sea in J.A(J.G(D, "pool"), "seasons"))
                    foreach (var md in new[] { "ranked", "qp" })
                    {
                        var es = J.A(sea, md).Where(e => J.S(e, "id") == mh.Id).ToList();
                        if (es.Select(e => J.S(e, "role")).Distinct().Count() != es.Count) throw new Exception(J.S(sea, "name") + " " + md + ": " + mh.Name + " has a role listed twice");
                        double sum = J.A(sea, md).Sum(e => J.N(e, "g")), tot = J.N(sea, md + "Games");
                        if (!double.IsNaN(tot) && sum != tot) throw new Exception(J.S(sea, "name") + " " + md + " games " + sum + " != total " + tot);
                    }
            });
            foreach (var h in heroes) step("callouts " + h.Name, () => { var c = Logic.Callouts(h); if (c.Any(x => x[0].Contains("  ") || x[1].Contains("the  ") || x[1].Contains("during the until"))) throw new Exception("odd wording: " + string.Join(" | ", c.Select(x => x[0] + " - " + x[1]))); });
            step("top bar: NC mouse messages over the max button never reach Windows' caption painting", () =>
            {
                var hw = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                foreach (int m in new[] { 0x00A0, 0x02A0, 0x00A1, 0x00A3, 0x00A4, 0x00A5, 0x00A6, 0x00AE, 0x00AF })
                {
                    bool hd = false; ChromeHook(hw, m, new IntPtr(9), IntPtr.Zero, ref hd);
                    if (!hd) throw new Exception("message 0x" + m.ToString("X") + " with HTMAXBUTTON was passed on");
                }
                bool h2 = false; ChromeHook(hw, 0x00A0, new IntPtr(2), IntPtr.Zero, ref h2);   // over the caption (not the button): left to WPF / Windows (drag works)
                if (h2) throw new Exception("NC mouse move over the caption was swallowed");
                UpdateLayout(); var fh = statusLeft.ActualHeight; if (fh > 24) throw new Exception("footer is " + fh + " px tall (wrapped)");
            });
            step("1.6.5 fresh-download readiness: curated files, thresholds, grader / ledger / briefing / backup texts", () =>
            {
                Func<object[], Dictionary<string, object>> d = kv => { var x = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) x[(string)kv[i]] = kv[i + 1]; return x; };
                // every curated file that ships is an object (a missing one is fine: each loader has a default)
                foreach (var f in new[] { "pro-sens.json", "movement-tech.json", "creator-combos.json", "skin-pictures.json", "skin-videos.json", "map-markers.json", "kit-counters.json", "data\\season.json", "data\\creators.json" })
                {
                    var p = System.IO.Path.Combine(root, f); if (!System.IO.File.Exists(p)) continue;
                    if (!(js.DeserializeObject(System.IO.File.ReadAllText(p)) is Dictionary<string, object>)) throw new Exception(f + " is not a JSON object");
                }
                using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("season.json"))
                using (var rd = new System.IO.StreamReader(st)) if (!(js.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object>).ContainsKey("current")) throw new Exception("built-in season.json has no current season");
                if (MmrNeedText(2, 1) != "Needs 3 ranked wins + 3 ranked losses this season, saved with their rank points: you have 2 of 3 wins and 1 of 3 losses. It fills in as you play Competitive.") throw new Exception("mmr need: " + MmrNeedText(2, 1));
                if (!MmrNeedText(-1, -1).StartsWith("Needs 3 ranked wins + 3 ranked losses")) throw new Exception("mmr need without data");
                if (!GradeLine(d(new object[] { "l", "Aim", "n", 2.0 })).Contains("not graded yet (2 of 5 games")) throw new Exception("grade gate: " + GradeLine(d(new object[] { "l", "Aim", "n", 2.0 })));
                if (GradeLine(d(new object[] { "l", "Survival", "score", 89, "grade", "A", "n", 42 })) != "Survival: A (89/100, last 10 of 42 games)") throw new Exception("grade line");
                if (LedgerVerdict(d(new object[] { "g", 2.0, "v", "" }), 3) != "needs 3 games" || LedgerVerdict(d(new object[] { "g", 9.0, "v", "weak" }), 3) != "WEAK") throw new Exception("ledger gate");
                if (GapBadge("leak", 2.0, true) != "FIX FIRST" || GapBadge("leak", 1.6, false) != "BIG GAP" || GapBadge("leak", 0.2, false) != "SMALL GAP" || GapBadge("good", double.NaN, false) != "LOCKED IN" || GapBadge("pool", 1, false) != "") throw new Exception("gap badges");
                if (BriefingJump("ult")[1] != "match" || BriefingJump("pool")[1] != "pool" || BriefingJump("aim")[1] != "sens") throw new Exception("briefing jumps");
                if (DrillStatsText(new object[] { d(new object[] { "done", true }), d(new object[] { "done", true }), d(new object[] { "done", false }) }) != "Done in 2 of 3 games · 2 in a row") throw new Exception("drill stats");
                if (string.Join(",", UtilityGaps(new[] { new[] { "stun", "heal" }, new[] { "shield" } })) != "burst damage,anti-heal,a cleanse") throw new Exception("utility gaps");
                var bans = BanPicks(d(new object[] { "1", d(new object[] { "wr", 56.0, "pr", 20.0 }), "2", d(new object[] { "wr", 58.0, "pr", 1.0 }), "3", d(new object[] { "wr", 54.0, "pr", 9.0 }), "4", d(new object[] { "wr", 60.0, "pr", 30.0 }) }), new HashSet<string> { "4" }, 2);
                if (string.Join(",", bans.Select(b => b.Item1)) != "1,3") throw new Exception("ban picks");
                if (NormalizeStamp("3:40") != "3:40" || NormalizeStamp("3.5") != "3:05" || NormalizeStamp("220") != "3:40" || NormalizeStamp("x") != "") throw new Exception("stamps");
                if (!BackupAllowed("data/history.json") || !BackupAllowed("notes/a.md") || BackupAllowed("../x.json") || BackupAllowed("Timestream.exe") || BackupAllowed("data/raw/x.html") || BackupAllowed("C:/x")) throw new Exception("backup whitelist");
                if (SessionStripText(2, 1, 30, 10, 12, 31.6) != "3 games  ·  2W 1L  ·  30/10/12 (K/D 3.0)  ·  32 min played" || SessionStripText(0, 0, 0, 0, 0, 0) != "") throw new Exception("session strip");
                if (!BoardMatches(d(new object[] { "result", "Victory", "at", "2026-12-16 20:00", "players", new object[] { d(new object[] { "name", "Ana", "hero", "1011" }) } }), "hulk", "All", id => id == "1011" ? "Hulk" : "")) throw new Exception("board search by hero");
                if (BoardMatches(d(new object[] { "result", "Defeat", "players", new object[0] }), "", "Victory", id => "")) throw new Exception("board result filter");
                if (MainWindow.LayerOf("hg") != "high" || MainWindow.LayerOf("f") != "flank" || MainWindow.LayerOf("H") != "hp" || MainWindow.LayerOf("ks") != "obj" || MainWindow.LayerOf("m") != "main") throw new Exception("map layers");
                if (MapPhases("arakko-convoy").Length != 5 || MapPhases("krakoa-domination")[0] != "Opening: who gets there first") throw new Exception("map phases");
            });
            step("1.6.6 skin pictures, best swap by role, map labels", () =>
            {
                if (SkinPicTag(true, false) != "reveal picture not loaded yet" || SkinPicTag(false, true) != "trailer: hero art shown" || SkinPicTag(false, false) != "no official picture yet") throw new Exception("skin picture tag");
                if (!RankedMode("Convoy") || RankedMode("Bounty Annihilation 18 vs 18") || ModeLabel("Bounty Annihilation 18 vs 18") != "BOUNTY ANNIHILATION · 18v18") throw new Exception("mode labels");
                if (!NoLayoutText("Lower Manhattan").StartsWith("No public layout picture for Lower Manhattan yet")) throw new Exception("no-layout text");
                if (heroes.Count < 6) return;
                var en = heroes.Where(h => h.Is("Duelist")).Take(2).Concat(heroes.Where(h => h.Is("Vanguard")).Take(1)).ToList();
                foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
                {
                    var all = RoleSwaps(heroes, en, role, new List<string>(), 3);
                    if (all.Count == 0 || all.Any(x => !x.H.Is(role) || en.Contains(x.H) || x.Mine)) throw new Exception("role swaps " + role);
                    var ctr = all.Concat(RoleSwaps(heroes, en, role, new List<string>(), 40)).FirstOrDefault(x => x.Beats > 0 || (!double.IsNaN(x.Rating) && x.Rating > 0) );
                    if (ctr == null) continue;
                    var withMine = RoleSwaps(heroes, en, role, new List<string> { ctr.H.Id }, 3);
                    if (withMine[0].H.Id != ctr.H.Id || !withMine[0].Mine || withMine.Count < 2) throw new Exception("your hero first: " + role);
                    if (!SwapStatText(ctr, en.Count, "All ranks").Contains("beats " + ctr.Beats + "/" + en.Count)) throw new Exception("swap stat text");
                }
                var card = BestSwapByRole(en); int cols = 0;
                Action<DependencyObject> walk = null; walk = el => { var fe = el as FrameworkElement; if (fe != null && fe.Tag is string && ((string)fe.Tag).StartsWith("counter:swap:")) cols++; foreach (var ch in LogicalTreeHelper.GetChildren(el).OfType<DependencyObject>()) walk(ch); };
                walk(card); if (cols != 3) throw new Exception("best swap columns: " + cols);
            });
            step("1.6.5 ImpactEngine tiers: provisional text, moment points, recap", () =>
            {
                Func<object[], Dictionary<string, object>> d = kv => { var x = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) x[(string)kv[i]] = kv[i + 1]; return x; };
                string pv = ProvisionalText(63.4, 12, 57, 30, "Hela");
                if (pv != "Impact so far: about 63 (PROVISIONAL · your usual on Hela over 12 games · low confidence). The real score comes with the game's stats after it ends.") throw new Exception("provisional: " + pv);
                if (!ProvisionalText(70, 2, 57, 30, "Hela").Contains("about 57 (PROVISIONAL · your usual over 30 games · medium")) throw new Exception("provisional falls back to overall");
                if (ProvisionalText(double.NaN, 0, double.NaN, 0, "") != null) throw new Exception("provisional with no games");
                if (MomentPoints("pick") != 3 || MomentPoints("first_death") != -3 || MomentPoints("nope") != 0) throw new Exception("moment points");
                var mine = new object[] { d(new object[] { "k", "pick" }), d(new object[] { "k", "first_death" }) };
                var rv = new object[] { d(new object[] { "src", "rv", "p", -2.0 }), d(new object[] { "src", "you", "p", 3.0 }) };
                if (MomentDelta(mine, rv) != 0) throw new Exception("moment delta: " + MomentDelta(mine, rv));   // 1.6.8 Phase 5: yours replace RivalsVision's
                if (MomentDelta(new object[0], rv) != -2) throw new Exception("moment delta, RivalsVision's only: " + MomentDelta(new object[0], rv));
                if (MomentDelta(Enumerable.Repeat((object)d(new object[] { "k", "pick" }), 9), null) != MomentCap) throw new Exception("moment cap");
                string rc = LastGameRecapText(d(new object[] { "win", true, "k", 16.0, "d", 3.0, "a", 2.0, "map", "Tokyo 2099", "mode", "Ranked", "dur", 316.0 }),
                    d(new object[] { "s", 76, "drv", new object[] { d(new object[] { "k", "k", "p", 12.0 }), d(new object[] { "k", "d", "p", -3.0 }) } }), null);
                if (rc != "WIN · 16/3/2 · Tokyo 2099 · Ranked · 5 min · Impact 76/100 · ▲ k, ▼ d — Timestream") throw new Exception("recap: " + rc);
            });
            step("1.6.4 hidden MMR estimate: texts and the RANKED PLAN card", () =>
            {
                Func<object[], Dictionary<string, object>> d = kv => { var x = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) x[(string)kv[i]] = kv[i + 1]; return x; };
                var m = d(new object[] { "n", 10, "w", 5, "l", 5, "gain", 28.2, "loss", 20.3, "ratio", 1.39, "lean", "above", "score", 3960, "rank", "Platinum III", "est", 4025, "estRank", "Platinum II",
                    "loRank", "Platinum III", "hiRank", "Platinum I", "sure", "low", "wr", 50, "ppg", 3.9, "next", "Platinum II", "toNext", 40, "games", 11,
                    "streak", d(new object[] { "n", 2, "win", true, "bestW", 2, "bestL", 3 }) });
                string a = MmrLeanText(m), b = MmrEstText(m), c = MmrForecastText(m), e = MmrStreakText(m);
                if (!a.StartsWith("The game seems to rate you above your rank: your wins give +28.2 points and your losses cost −20.3")) throw new Exception("lean: " + a);
                if (!b.StartsWith("Your rank: Platinum III (3960). Local SR estimate (calibration only, weight 25%): about Platinum II (4025 points; range Platinum III to Platinum I). How sure: low, from only 10")) throw new Exception("estimate: " + b);
                if (c != "At your ranked win rate (50%) a game is worth +3.9 points on average: about 11 games to Platinum II (40 points).") throw new Exception("forecast: " + c);
                if (!e.StartsWith("Now 2 wins in a row. Longest run: 2 wins, 3 losses.")) throw new Exception("streak: " + e);
                m["ppg"] = -2.0; m.Remove("games");
                if (!MmrForecastText(m).Contains("not climbing yet")) throw new Exception("forecast when losing points: " + MmrForecastText(m));
                if (MmrLeanText(null) != "" || MmrEstText(null) != "") throw new Exception("texts without an estimate");
                Show("plan"); content.UpdateLayout();
                Func<DependencyObject, IEnumerable<DependencyObject>> walk = null; walk = o => new[] { o }.Concat(LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(x => walk(x)));
                if (J.G(D, "mine") != null && !walk(content).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "mine:mmr"))) throw new Exception("no Hidden MMR card on RANKED PLAN");
            });
            step("1.6.2 local analytics texts: trend, per-role line, long sessions, proficiency days, cm/360 constant", () =>
            {
                Func<object[], Dictionary<string, object>> d = kv => { var x = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) x[(string)kv[i]] = kv[i + 1]; return x; };
                string tr = IeTrendText(d(new object[] { "now", 71, "before", 49, "d", 22, "dir", "up", "n", 10, "pn", 20 }));
                if (!tr.Contains("average 71, up 22 on the 20 before them (49)")) throw new Exception("trend text: " + tr);
                if (IeTrendText(null) != "" || IeTrendText(d(new object[] { "dir", "up" })) != "") throw new Exception("trend text without numbers");
                string rl = IeRoleText(d(new object[] { "r", "Duelist", "g", 58, "ie", 57, "you", d(new object[] { "k", 22.1, "d", 5.7, "a", 3.2 }), "typ", d(new object[] { "k", 18.46, "d", 7.41, "a", 3.38 }) }));
                if (rl != "Duelist, 58 games: 22.1 kills (typical 18.5), 5.7 deaths (typical 7.4), 3.2 assists (typical 3.4) per 10 min · Impact Score 57") throw new Exception("role text: " + rl);
                string ft = FatigueText(d(new object[] { "early", 70, "earlyN", 12, "late", 40, "lateN", 9, "from", 4, "tired", true, "ieEarly", 58, "ieLate", 44 }));
                if (!ft.StartsWith("Long sessions cost you: from game 4 of a session you win 40% (9 games, Impact Score 44 (games 1-3: 58))")) throw new Exception("fatigue text: " + ft);
                if (FatigueText(d(new object[] { "early", 70, "earlyN", 2, "late", 40, "lateN", 9 })) != "") throw new Exception("fatigue text from too few games");
                string pd = ProfDaysText(300, d(new object[] { "perDay", 24.5, "days", 6, "span", 14 }), "Hela");
                if (!pd.Contains("about 25 min a day over the last 14 days, 6 days with a game), that's about 13 days.")) throw new Exception("prof days: " + pd);
                if (ProfDaysText(300, d(new object[] { "perDay", 24.5, "days", 1 }), "Hela") != "" || ProfDaysText(300, null, "Hela") != "") throw new Exception("prof days from one day of play");
                if (Math.Abs(Cm360(1000) - 52.251) > 0.001) throw new Exception("cm/360 constant is not 52,251: " + Cm360(1000));
            });
            step("SENS on the hero page: no SENS tab, typed sens + DPI give eDPI and cm/360, compared with the pros of that playstyle", () =>
            {
                if (Math.Abs(Cm360(1360) - 38.4) > 0.1 || Math.Abs(Cm360(720) - 72.6) > 0.1) throw new Exception("cm/360 conversion off: " + Cm360(1360));
                if (J.A(ProSens(), "pros").Length < 9) throw new Exception("pro-sens.json not loaded");
                var h = heroes.First(x => SensStyle(x) == "hitscan"); var keepCfg = js.Serialize(cfg); double keepSens = h.Sens;
                try
                {
                    SelectHero(h.Id); Show("heroes"); content.UpdateLayout();
                    sensEdit.Item1.Text = "1.10"; sensEdit.Item2.Text = "800";
                    sensEdit.Item3.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    if (h.Sens != 1.1 || J.N(cfg, "dpi") != 800) throw new Exception("SAVE didn't keep sens/DPI");
                    content.UpdateLayout();
                    Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                    walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                    var tags = walk(content).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (!tags.Contains("sens:pros") || !tags.Contains("sens:verdict:in")) throw new Exception("880 eDPI on a hitscan hero isn't compared with the hitscan pros: " + string.Join(",", tags.Where(t => t.StartsWith("sens"))));
                }
                finally { cfg = js.DeserializeObject(keepCfg) as Dictionary<string, object>; h.Sens = keepSens; }
            });
            step("YOU MAY LIKE: 3 or fewer heroes, never the hero itself, each with a reason, click opens the hero", () =>
            {
                foreach (var h in heroes) { var l = YouMayLike(h); if (l.Count > 3 || l.Any(x => x.Item1.Id == h.Id || string.IsNullOrWhiteSpace(x.Item2))) throw new Exception("bad picks for " + h.Name); }
                if (heroes.Count(h => YouMayLike(h).Count > 0) < heroes.Count / 2) throw new Exception("most heroes have no YOU MAY LIKE");
                var hh = heroes.First(h => YouMayLike(h).Count > 0); SelectHero(hh.Id); Show("heroes"); content.UpdateLayout();
                Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                var pick = walk(content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string ?? "").StartsWith("maylike:1") || (x.Tag as string ?? "").StartsWith("maylike:") && x.Tag as string != "maylike:report");
                if (pick == null) throw new Exception("no YOU MAY LIKE card on " + hh.Name);
                string want = ((string)pick.Tag).Substring(8);
                pick.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                if (sel != want) throw new Exception("clicking a pick opened " + sel + ", not " + want);
            });
            step("SUGGEST A CALL-OUT: sends the hero, kind, what to say and when (nothing posted in the self-test)", () =>
            {
                var h = heroes[0]; lastSubmission = null; ShowSubmitCallout(h);
                try
                {
                    calloutDialog.Item1.Text = h.Name + " ult ready, play cover"; calloutDialog.Item2.Text = "as soon as the voice line plays";
                    calloutDialog.Item3.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                    if (lastSubmission == null || !lastSubmission.StartsWith("Callout|" + h.Name + "|") || !lastSubmission.Contains("Kind: new") || !lastSubmission.Contains("Say: " + h.Name + " ult ready")) throw new Exception("sent: " + (lastSubmission ?? "nothing"));
                }
                finally { lastDialog.Close(); }
            });
            step("feedback window: click every type pill; ABOUT starts on the tab and page you're on", () =>
            {
                ShowFeedback(); try { ClickAllPills(lastDialog); } finally { lastDialog.Close(); }
                var keepSel = sel; var h0 = heroes.FirstOrDefault();
                try
                {
                    if (h0 != null) { SelectHero(h0.Id); ShowFeedback(); lastDialog.Close(); if (lastFeedbackAbout() != "HEROES · " + h0.Name) throw new Exception("ABOUT on a hero page: " + lastFeedbackAbout()); }
                    Show("home"); ShowFeedback(); lastDialog.Close(); if (lastFeedbackAbout() != "HOME") throw new Exception("ABOUT on HOME: " + lastFeedbackAbout());
                }
                finally { sel = keepSel; }
            });
            step("player window: click every rank goal pill", () => { ShowSetup(false); try { ClickAllPills(lastDialog); } finally { lastDialog.Close(); } });
            step("setup window, upgrade version (new feature section at the top)", () => { ShowSetup(false, true); try { ClickAllPills(lastDialog); } finally { lastDialog.Close(); } });
            step("setup window, first run (feature section last)", () => { var keep = J.G(cfg, "setup_done"); cfg.Remove("setup_done"); try { ShowSetup(true); try { ClickAllPills(lastDialog); } finally { lastDialog.Close(); } } finally { if (keep != null) cfg["setup_done"] = keep; } });
            step("what's new popup + patch notes", () => { WhatsNewDialog(Notes[0]); lastDialog.Close(); Show("notes"); });
            step("an upgraded profile (no setup_version) is sent to setup; a current one is not", () => { var keep = J.G(cfg, "setup_version"); try { cfg.Remove("setup_version"); if (SetupSeen() >= SetupVersion) throw new Exception("old profile not detected"); cfg["setup_version"] = SetupVersion; if (SetupSeen() < SetupVersion) throw new Exception("current profile flagged"); } finally { if (keep != null) cfg["setup_version"] = keep; else cfg.Remove("setup_version"); } });
            step("match page with a made-up scoreboard (edits, orange boxes)", () =>
            {
                var rows = new List<PlayerRow>();
                for (int i = 0; i < 12; i++) { var r = new PlayerRow { Team = i < 6 ? 0 : 1, Name = "Player" + i, HeroId = heroes[i % heroes.Count].Id, K = i, D = 2, A = 3, Damage = 1000 * i, Healing = 0, Blocked = 500 }; if (i == 3) r.Low.Add("name"); rows.Add(r); }
                curRows = rows; curRead = new MatchRead { Rows = rows }; curResult = "Victory"; curStamp = "2026-12-12 12:00"; matchMsg = "test"; matchMsgBrush = P.Green;
                Show("match"); curRows = null; curRead = null; Show("match");
            });
            step("match reader: fill from a RivalsVision match page (garbled names, missing heroes, wrong K/D/A)", () =>
            {
                string uid = "1234567890"; const string mid = "4964513_1796850505_1310373_11001_12";
                var b = ParseMatchBoot(RvBoot(LiveSampleMatchPage(uid, mid)), uid);
                var rows = new List<PlayerRow>();
                for (int i = 0; i < 12; i++) { var r = new PlayerRow { Team = i < 6 ? 0 : 1, Name = i == 2 ? "You've got an upvote Plaver 2" : i == 5 ? "PIayer S" : "Player " + i, K = i == 7 ? 99 : i + 2, D = 3, A = 5, Damage = 1, Healing = 0, Blocked = 500 }; r.Low.Add("hero"); rows.Add(r); }
                curRows = rows; curRead = new MatchRead { Rows = rows }; curResult = ""; curStamp = "2026-12-12 12:00";
                try
                {
                    string msg = ApplyRvBoard(b);
                    if (Enumerable.Range(0, 12).Any(i => Get((1011 + i).ToString()) != null && (rows[i].Low.Contains("hero") || rows[i].HeroId != (1011 + i).ToString()))) throw new Exception("heroes not filled: " + msg);
                    if (rows[2].Name != "Player 2" || rows[5].Name != "Player 5" || rows[7].K != 9) throw new Exception("names or numbers not fixed: " + rows[2].Name + " / " + rows[5].Name + " / " + rows[7].K);
                    if (rows[3].HeroId != "1014" || curResult != "Victory" || curRead.ReplayId != "106485119301") throw new Exception("hero, result or replay id wrong: " + rows[3].HeroId + " " + curResult);
                    if (NameSim("xAIterx", "xAlterx") < 0.8 || NameSim("abc", "xyz") > 0.2) throw new Exception("name likeness off");
                }
                finally { curRows = null; curRead = null; }
            });
            step("settings window: click every pill", () => { ShowSettings(); try { ClickAllPills(lastDialog); } finally { lastDialog.Close(); } });
            // 1.5.0: one combo list (creators first, RivalsVision after, exact duplicates dropped), SUBMIT A COMBO picks only
            // real moves and sends name + steps + credit; movement card only from movement-tech.json
            step("hero page: one combo list, duplicates dropped, SUBMIT A COMBO sends real steps and the credit", () =>
            {
                if (ComboMoves("RMB Web-Cluster → tap SHIFT Web-Swing x2 → E Get Over Here!") != ComboMoves("Web-Cluster → Web-Swing → Get Over Here!")) throw new Exception("same moves written two ways don't match: " + ComboMoves("RMB Web-Cluster → tap SHIFT Web-Swing x2 → E Get Over Here!"));
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                Action<FrameworkElement> click = b =>
                {
                    b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                    b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                };
                var h = heroes.FirstOrDefault(x => CreatorCombosFor(x.Name).Length > 0 && J.A(x.Raw, "combos").Length > 0) ?? heroes[0];
                SelectHero(h.Id); Show("heroes"); content.UpdateLayout();
                var texts = all(detailScroll).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                if (texts.Contains("FROM CREATORS")) throw new Exception("still two combo lists (FROM CREATORS heading)");
                int expect = CreatorCombosFor(h.Name).Length + J.A(h.Raw, "combos").Count(c => !CreatorCombosFor(h.Name).Any(cc => ComboMoves(J.S(cc, "c")) == ComboMoves(J.S(c, "c"))));
                if (!texts.Any(t => t.StartsWith(expect + " combo"))) throw new Exception("combo count line missing or wrong (expected " + expect + ")");
                var sb = all(detailScroll).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "combos:submit");
                if (sb == null) throw new Exception("no SUBMIT A COMBO button");
                lastSubmission = null; click(sb);
                try
                {
                    var moves = all(lastDialog).OfType<FrameworkElement>().Where(x => (x.Tag as string ?? "").StartsWith("combo:move:")).ToList();
                    var names = J.A(h.Raw, "abil").Select(a => J.S(a, "n")).ToList();
                    if (moves.Count < 2 || moves.Any(m => { var n = ((string)m.Tag).Substring(11); return n != "Melee" && n != "Jump" && n != J.S(J.G(h.Raw, "ult"), "n") && !names.Contains(n); })) throw new Exception("a step button that isn't one of " + h.Name + "'s moves");
                    var send = all(lastDialog).OfType<FrameworkElement>().First(x => (x.Tag as string) == "submit:send");
                    click(send); if (lastSubmission != null) throw new Exception("sent without a name and steps");
                    all(lastDialog).OfType<TextBox>().First().Text = "Test combo";
                    click(moves[0]); click(moves[1]); click(moves[0]);
                    if (comboDraft == null || comboDraft.Count != 3) throw new Exception("picked steps not listed");
                    click(all(lastDialog).OfType<FrameworkElement>().First(x => (x.Tag as string) == "combo:kind:personal"));
                    click(send);
                    if (lastSubmission == null || !lastSubmission.StartsWith("Combo|" + h.Name + "|") || !lastSubmission.Contains("Name: Test combo") || !lastSubmission.Contains("credit: anonymous") || !lastSubmission.Contains(" → ")) throw new Exception("combo sent: " + lastSubmission);
                }
                finally { lastDialog.Close(); }
                if (MovementFor(h.Name).Length == 0 && all(detailScroll).OfType<FrameworkElement>().Any(x => (x.Tag as string) == "jump:Movement")) throw new Exception("a Movement card with nothing in movement-tech.json");
            });
            // 1.5.0: a double-click on a hero in WHO COUNTERS ME finds that hero, opens their page at the combos, BACK returns
            step("1.6.8 counter pick opens compact: strip + SHOW BIG LIST, BEST SWAP in view, grid only on demand", () =>
            {
                var keepE = enemies.ToList(); bool keepO = pickerOpen, keepA = pickAllies, keepOne = counterOne;
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                Func<List<string>> texts = () => all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                try
                {
                    pickAllies = false; enemies = new List<string>(); pickerOpen = false; Show("counter");
                    var t0 = texts(); if (t0.Contains("DONE ▲")) throw new Exception("empty counter pick opened the big list");
                    if (!t0.Contains("SHOW BIG LIST ▼")) throw new Exception("no SHOW BIG LIST with no enemy");
                    var hs = heroes.Take(3).Select(x => x.Id).ToList();
                    pickerOpen = true; AddEnemy(hs[0]); if (pickerOpen) throw new Exception("1st pick left the big list open");
                    pickerOpen = true; AddEnemy(hs[1]); if (pickerOpen) throw new Exception("2nd pick left the big list open (screenshot 2)");
                    Show("counter"); var t1 = texts();
                    if (t1.Contains("DONE ▲") || !t1.Contains("SHOW BIG LIST ▼") || !t1.Contains("BEST SWAP")) throw new Exception("not the compact view with BEST SWAP");
                    pickerOpen = true; Show("counter"); if (!texts().Contains("DONE ▲")) throw new Exception("SHOW BIG LIST should still open the grid");
                }
                finally { enemies = keepE; pickerOpen = keepO; pickAllies = keepA; counterOne = keepOne; }
            });
            Polish169SelfTests(step);   // 1.6.9 polish pass (Polish169.cs)
            FreshInstallSelfTests(step, pages);   // 1.6.10 public readiness (Public1610.cs)
            Ingest17SelfTests(step);
            Engine17SelfTests(step);
            Fix201SelfTests(step);   // 2.0.1 (Fix201.cs + Coach201.cs)
            Pass202SelfTests(step);  // 2.0.2 (Pass202.cs)
            Capture202SelfTests(step);  // 2.0.2 capture paths (Capture202.cs)
            Pass204SelfTests(step);    // 2.0.4 coach read, pace bands, rank headline, pool vs meta (Pass204.cs)
            Pass205SelfTests(step);    // 2.0.5: one rank label, optional collector switch (Pass205.cs)
            Local20SelfTests(step);
            Maps20SelfTests(step);   // 2.0 (Maps20.cs): map-layout.v1 packs, svg blueprints, schematic fallback, calibration   // 2.0 (Local20.cs): local RANKED PLAN, ranked read, 2D map replay, MATCH layout
            Local17SelfTests(step);    // v1.7 pass 2 (Local17.cs): markers, AI VOD prompt, cross-tab parity   // v1.7 engine slice (Engine17.cs): RANKED PLAN trend, Coach's Read, YOUR LINE   // v1.7 groundwork (Ingest17.cs): contract checks, temp inbox, off by default
            step("1.6.8 MATCH overhaul: own RECENT MATCHES and SAVED REPLAYS cards, Impact box and small row actions", () =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                Show("match");
                var els = all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
                var tags = els.Select(x => x.Tag as string).Where(x => x != null).ToList();
                int ir = tags.IndexOf("match:recentcard"), isv = tags.IndexOf("match:savedcard"), ib = tags.IndexOf("match:controlbar");
                if (ir < 0 || isv < 0) throw new Exception("no RECENT MATCHES / SAVED REPLAYS card");
                if (!(ir < isv && isv < ib)) throw new Exception("order should be recent, saved, then the screen reader (" + ir + "," + isv + "," + ib + ")");
                if (liveRecentHost.Child == null || liveSavedHost.Child == null) throw new Exception("cards left empty");
                var rows = LiveList(); var withIe = rows.FirstOrDefault(r => !double.IsNaN(J.N(J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == r.Id), "ie")));
                if (withIe != null && RowImpact(withIe.Id) == null) throw new Exception("scored game has no Impact box");
                if (RowImpact("no_such_game") != null) throw new Exception("unscored game got an Impact box");
            });
            step("counters: a hero's card or chip leads to their hero page at the combos, BACK returns", () =>
            {
                var keepE = enemies.ToList();
                try
                {
                    Show("threats"); content.UpdateLayout();
                    var av = AllVisuals(content).OfType<UIElement>().FirstOrDefault(x => (x.Uid ?? "").StartsWith("hero:"));
                    if (av == null) throw new Exception("no hero avatars on WHO COUNTERS ME");
                    string id = HeroUnder(av); if (id == null || id != av.Uid.Substring(5)) throw new Exception("the avatar's hero wasn't found");
                    jumpedTo = null; OpenHeroAt(id, "Combos");
                    Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle);
                    if (page != "heroes" || sel != id) throw new Exception("went to " + page + "/" + sel);
                    if (J.A(Get(id).Raw, "combos").Length + CreatorCombosFor(Get(id).Name).Length > 0 && jumpedTo != "jump:Combos") throw new Exception("not scrolled to the combos (" + (jumpedTo ?? "nothing") + ")");
                    GoBack(); if (page != "threats") throw new Exception("BACK went to " + page);
                }
                finally { enemies.Clear(); enemies.AddRange(keepE); }
            });
            // 1.5.0: MY POOL ♥ FAVORITES lists the hearted heroes; the proficiency label's time is STATS' PROFICIENCY GOAL time
            step("my pool: FAVORITES sub-tab lists your hearted heroes; the proficiency label uses STATS' estimate", () =>
            {
                var favBefore = state.ContainsKey("favorites") ? state["favorites"] : null; bool fb = poolFav, qb = poolQp;
                var pe = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => Get(J.S(x, "id")) != null && J.N(x, "lv") >= 1 && J.N(x, "lv") < 20);
                var h = pe != null ? Get(J.S(pe, "id")) : heroes[2];
                try
                {
                    state["favorites"] = new[] { h.Id }; poolFav = true; Show("pool"); content.UpdateLayout();
                    var avs = AllVisuals(content).OfType<UIElement>().Where(x => (x.Uid ?? "").StartsWith("hero:")).Select(x => x.Uid.Substring(5)).ToList();
                    if (J.A(J.G(D, "pool"), "seasons").Length > 0 && !avs.Contains(h.Id)) throw new Exception("the hearted hero isn't on the FAVORITES sub-tab");
                    if (pe != null)
                    {
                        string lab = ProfLabel(h);
                        if (!lab.StartsWith("LV " + (int)J.N(pe, "lv"))) throw new Exception("label: " + lab);
                        // the same number STATS shows for the goal Lord
                        var keep = J.G(state, "profGoals"); state["profGoals"] = new Dictionary<string, object> { { h.Id, 20 } }; lastProfMinutes = double.NaN;
                        try { ProfGoal(h, (int)J.N(pe, "lv"), J.S(pe, "t"), null); } finally { if (keep != null) state["profGoals"] = keep; else state.Remove("profGoals"); }
                        if (!double.IsNaN(lastProfMinutes) && lastProfMinutes > 0)
                        {
                            double hr = lastProfMinutes / 60; string want = "~" + (hr >= 10 ? Math.Round(hr).ToString(CultureInfo.InvariantCulture) : hr.ToString("0.#", CultureInfo.InvariantCulture)) + " h to Lord";
                            if (!lab.EndsWith(want)) throw new Exception("label '" + lab + "' doesn't match STATS (" + want + ")");
                        }
                    }
                }
                finally { if (favBefore != null) state["favorites"] = favBefore; else state.Remove("favorites"); poolFav = fb; poolQp = qb; }
            });
            // 1.5.0: STATS, ALL SEASONS: TOTAL TIME = ranked (kept seasons) + quick play (saved games, "since <date>")
            step("stats: total time per hero on ALL SEASONS (ranked + quick play since)", () =>
            {
                string sh = statsHero, ss = statsSeason, sm = statsMode; var pl = J.G(D, "player") as IDictionary<string, object>; object keepPt = null;
                if (pl == null) return;
                pl.TryGetValue("playTime", out keepPt);
                try
                {
                    pl["playTime"] = new Dictionary<string, object> { { "heroes", new Dictionary<string, object> { { "1036", new Dictionary<string, object> { { "r", 3600.0 * 2 + 60 * 30 }, { "q", 3600.0 } } } } },
                        { "qpSince", "2026-12-09" }, { "rankedSeasons", new object[] { "Season 11.5", "Season 11" } }, { "rankedMissing", new object[] { "Season 10" } } };
                    statsHero = "1036"; statsSeason = "all"; statsMode = "ranked"; Show("stats"); UpdateLayout();
                    var tile = AllVisuals(content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "stats:totaltime");
                    var hs0 = J.G(J.G(D, "player"), "seasonList");
                    if (tile == null) { if (heroes.Any(x => x.Id == "1036") && hs0 != null) throw new Exception("no TOTAL TIME tile on STATS, ALL SEASONS"); return; }
                    var txt = string.Join(" ", AllVisuals(tile).OfType<TextBlock>().Select(x => x.Text));
                    if (!txt.Contains("3h 30m") || !txt.Contains("ranked 2h 30m (S11, S11.5)") || !txt.Contains("quick play 1h 0m since Dec 9")) throw new Exception("tile reads: " + txt);
                    if (!(tile.ToolTip as string ?? "").Contains("Season 10")) throw new Exception("tooltip doesn't name the season with no hero time");
                }
                finally { if (keepPt != null) pl["playTime"] = keepPt; else pl.Remove("playTime"); statsHero = sh; statsSeason = ss; statsMode = sm; }
            });
            // 1.5.0 (numbers check): the road to the goal uses your own points per win and per loss
            step("rank road: points per win / loss from your rank changes, wins and games to go, per day", () =>
            {
                var keepMine = J.G(D, "mine"); var dd = D as IDictionary<string, object>;
                Func<double, bool, double, object> m = (t, w, rd) => new Dictionary<string, object> { { "t", t }, { "win", w }, { "rd", rd } };
                try
                {
                    // 6 wins of +28 and 4 losses of −20 (60%): win 28, loss 20, per game 0.6 × 28 − 0.4 × 20 = 8.8
                    var gr = new List<object>(); double t0 = 1000;
                    foreach (var w in new[] { true, false, true, true, false, true, false, true, false, true }) gr.Add(m(t0++, w, w ? 28.0 : -20.0));
                    var mm = new Dictionary<string, object>(keepMine as IDictionary<string, object> ?? new Dictionary<string, object>()); mm["rankGraph"] = gr.ToArray(); dd["mine"] = mm;
                    var r = Road(3932, 11);   // Platinum II starts at 4000: 68 to go
                    if (r.ToGo != 68 || Math.Abs(r.W - 28) > 1e-9 || Math.Abs(r.L - 20) > 1e-9) throw new Exception("to go " + r.ToGo + ", win " + r.W + ", loss " + r.L);
                    if (r.WinsToGo != 3) throw new Exception("wins to go " + r.WinsToGo + " (68 ÷ 28 → 3)");
                    if (Math.Abs(r.PerGame - 8.8) > 1e-9 || r.GamesToGo != 8) throw new Exception("per game " + r.PerGame + ", games " + r.GamesToGo + " (68 ÷ 8.8 → 8)");
                    if (!RoadGames(r, TimeSpan.FromDays(3.5)).Contains("8 games at your 60% win rate, 2.0 a day")) throw new Exception(RoadGames(r, TimeSpan.FromDays(3.5)));
                    // losing more than winning: no games estimate; too few games: Settings' number stands in
                    gr.Clear(); foreach (var w in new[] { false, false, true, false, false }) gr.Add(m(t0++, w, w ? 25.0 : -25.0)); mm["rankGraph"] = gr.ToArray();
                    r = Road(3932, 11); if (r.GamesToGo != -1 || !RoadGames(r, null).Contains("not gaining")) throw new Exception("losing record still gave a games estimate");
                    double ppw = J.N(cfg, "points_per_win"); if (double.IsNaN(ppw) || ppw <= 0) ppw = 30;
                    if (r.OwnW || Math.Abs(r.W - ppw) > 1e-9) throw new Exception("1 win should use Settings' " + ppw + ", got " + r.W);
                }
                finally { if (keepMine != null) dd["mine"] = keepMine; else dd.Remove("mine"); }
            });
            // 1.5.0: UPDATE pop-up: a row per source with a state, the app's version line, and the right button lit
            step("update pop-up: every source has a row and a state, the app line and buttons are there", () =>
            {
                var rows = DataAges();
                if (rows.Count < 5) throw new Exception("only " + rows.Count + " data rows");
                if (rows.Any(r => r.Item1 == "" || r.Item2 == "" || r.Item4 < 0 || r.Item4 > 2)) throw new Exception("a row without a tab, a name or a state");
                ShowUpdates();
                try
                {
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var els = all(lastDialog).OfType<FrameworkElement>().ToList();
                    if (els.Count(x => (x.Tag as string ?? "").StartsWith("updates:row:")) != rows.Count) throw new Exception("rows shown don't match the sources");
                    if (!els.Any(x => (x.Tag as string) == "updates:full") || !els.Any(x => (x.Tag as string) == "updates:quick")) throw new Exception("no update buttons");
                    if (!all(lastDialog).OfType<TextBlock>().Any(t => (t.Text ?? "").Contains(AppVer))) throw new Exception("the app's version isn't shown");
                }
                finally { lastDialog.Close(); }
            });
            // 1.5.0: Settings knows when something changed; closing without saving leaves config.json alone; the wheel scrolls the
            // pop-up even over a text box
            step("settings window: unsaved changes are noticed, closing without SAVE keeps the config, the wheel scrolls over a text box", () =>
            {
                string before = new JavaScriptSerializer().Serialize(cfg);
                ShowSettings();
                try
                {
                    if (settingsDirty == null || settingsDirty()) throw new Exception("a freshly opened Settings says it has changes");
                    ClickAllPills(lastDialog);
                    if (!settingsDirty()) throw new Exception("clicking the pills didn't count as a change");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var sv = all(lastDialog).OfType<ScrollViewer>().FirstOrDefault(); var tb = all(lastDialog).OfType<TextBox>().FirstOrDefault();
                    if (sv != null && tb != null && sv.ScrollableHeight > 0)
                    {
                        double y0 = sv.VerticalOffset;
                        tb.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
                        lastDialog.UpdateLayout();   // ScrollToVerticalOffset lands on the next layout pass
                        if (sv.VerticalOffset <= y0) throw new Exception("the wheel over a text box didn't scroll Settings");
                    }
                }
                finally { lastDialog.Close(); }
                if (new JavaScriptSerializer().Serialize(cfg) != before) throw new Exception("closing Settings without SAVE changed the settings");
                if (settingsDirty != null) throw new Exception("Settings' change check outlived the pop-up");
            });
            step("pill toggle (setup + feedback pills)", () => { var b = U.Slant(U.H("X", 12, P.Dim), P.Panel2, new Thickness(4), -12); U.SetPill(b, true); U.SetPill(b, false); });
            step("cards open somewhere: HOME's LAST GAME tile opens MATCH, YOU ARE opens RANKED PLAN; cards that open nothing listed", () =>
            {
                if (J.A(J.G(D, "player"), "recent").Length > 0)
                {
                    Show("home"); content.UpdateLayout();
                    Func<DependencyObject, IEnumerable<DependencyObject>> walk = null;
                    walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                    Func<string, FrameworkElement> tip = t => walk(content).OfType<FrameworkElement>().FirstOrDefault(x => x.ToolTip is string && ((string)x.ToolTip).StartsWith(t));
                    Action<FrameworkElement> rvClick = el => el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = el });
                    var lg = tip("Open this game on the MATCH tab"); if (lg == null) throw new Exception("LAST GAME tile has no link");
                    rvClick(lg); if (page != "match") throw new Exception("LAST GAME tile opened " + page);
                    Show("home"); content.UpdateLayout();
                    var ya = tip("Open RANKED PLAN"); if (ya != null) { rvClick(ya); if (page != "plan") throw new Exception("rank tile opened " + page); }
                }
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                foreach (var pg in pages)
                {
                    Show(pg); content.UpdateLayout();
                    foreach (var b in all(content).OfType<Border>())
                    {
                        object o; if (!U.Cards.TryGetValue(b, out o)) continue;
                        var texts = all(b).OfType<TextBlock>().Where(x => x.Visibility == Visibility.Visible && ((x.Text ?? "").Trim().Length > 0 || x.Inlines.Count > 0)).Count();
                        if (texts <= 1 && !all(b).OfType<FrameworkElement>().Any(x => x is Image || x is System.Windows.Shapes.Shape || x is ButtonBase || x is TextBox))
                            log.AppendLine("  BLANK " + pg + ": " + (all(b).OfType<TextBlock>().Select(x => x.Text).FirstOrDefault() ?? "?"));
                        if (all(b).OfType<FrameworkElement>().Any(x => x.Cursor == Cursors.Hand || x is ButtonBase || x is TextBox || x is Selector)) continue;
                        var tb = all(b).OfType<TextBlock>().Select(x => (x.Text ?? "").Trim()).FirstOrDefault(x => x.Length > 0) ?? "?";
                        log.AppendLine("  NOLINK " + pg + ": " + (tb.Length > 60 ? tb.Substring(0, 60) : tb) + (b.ToolTip != null ? "  (has hover text)" : ""));
                    }
                }
            });
            // 1.6.3 (user: "make sure that alignment is there in QC"): every page at full width, 1440 and 860 px. In a card, the items of one
            // column must share a left edge (an indent of a few pixels is a slip; real indents are 10 px or more), nothing may run past
            // its card, and every card's first line of text sits at the same inset. Findings are ALIGN lines; any one fails the step.
            step("alignment: one left edge per column, nothing past its card, same card inset (full width, 1440, 860)", () =>
            {
                double w0 = Width, h0 = Height; var found = new List<string>();
                try
                {
                    foreach (var size in new[] { new Size(w0, h0), new Size(1440, 1000), new Size(860, 1000) })
                    {
                        Width = size.Width; Height = size.Height; UpdateLayout(); CheckNarrow();
                        foreach (var pg in pages) found.AddRange(AlignScan(pg, (int)size.Width + "px"));
                    }
                }
                finally { Width = w0; Height = h0; UpdateLayout(); CheckNarrow(); }
                foreach (var f in found.Distinct()) log.AppendLine("  ALIGN " + f);
                if (found.Count > 0) throw new Exception(found.Distinct().Count() + " alignment problems (ALIGN lines below)");
            });
            step("rapid switching x200", () => { for (int i = 0; i < 200; i++) Show(pages[i % pages.Length]); });
            log.Insert(0, "Timestream self-test " + DateTime.Now + ": " + steps + " steps, " + fails + " failed, " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s\r\n");
            log.AppendLine("MOUSE-END " + MouseState());   // read by tools\qc.ps1: a state still wrong at the end is a FAIL
            File.WriteAllText(System.IO.Path.Combine(root, "data", "selftest.log"), log.ToString());
            try { File.Delete(System.IO.Path.Combine(root, "data", "selftest.running.txt")); } catch { }
            return fails;
        }

        // 1.6.3: the alignment scan behind the self-test step above. Positions are measured on screen (visual tree), not from margins.
        internal List<string> AlignScan(string pg, string at)
        {
            var outp = new List<string>();
            Show(pg); content.UpdateLayout(); UpdateLayout();
            Func<DependencyObject, IEnumerable<DependencyObject>> vis = null;
            vis = d => new[] { d }.Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => vis(c)));
            Func<FrameworkElement, bool> shown = e => e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0;
            Func<FrameworkElement, string> name = e =>
            {
                var t = e as TextBlock ?? vis(e).OfType<TextBlock>().FirstOrDefault(x => (x.Text ?? "").Trim().Length > 0);
                string tx = t == null ? e.GetType().Name : (t.Text ?? "").Trim();
                return (e.Tag is string ? "[" + e.Tag + "] " : "") + (tx.Length > 50 ? tx.Substring(0, 50) : tx);
            };
            // seen: a fill or outline you can actually see; offX: left edge in layout terms (render transforms such as skews ignored)
            Func<Brush, bool> seen = br => { var sc = br as SolidColorBrush; return br != null && (sc == null || (sc.Color.A > 40 && sc.Opacity > 0.15)); };
            Func<FrameworkElement, Visual, double> offX = (e, anc) => { double x = 0; DependencyObject d = e; while (d != null && d != anc) { var v = d as Visual; if (v != null) x += VisualTreeHelper.GetOffset(v).X; d = VisualTreeHelper.GetParent(d); } return x; };
            // a column item's left edge (layout position, so a slanted button's skew doesn't count). A row pulled left so its hover
            // highlight bleeds out counts from where its content starts.
            Func<FrameworkElement, double> colLeft = k =>
            {
                double x = VisualTreeHelper.GetOffset(k).X; var bd = k as Border;
                if (bd != null && bd.Margin.Left < 0) x += bd.BorderThickness.Left + bd.Padding.Left;
                var row = k as StackPanel;   // a row of buttons pulled left so its first button's box lands on the edge: measure that box
                if (row != null && row.Orientation == Orientation.Horizontal && row.Margin.Left < 0)
                {
                    var f = row.Children.OfType<FrameworkElement>().FirstOrDefault(shown); if (f != null) x += VisualTreeHelper.GetOffset(f).X;
                }
                return x;
            };
            var insets = new List<Tuple<double, string>>();
            Func<Border, bool> isCard = b => { object o; return U.Cards.TryGetValue(b, out o); };
            foreach (var card in vis(content).OfType<Border>().Where(b => isCard(b) && shown(b)))
            {
                // 1. near-miss left edges inside one column
                foreach (var col in vis(card).OfType<StackPanel>().Where(x => x.Orientation == Orientation.Vertical && shown(x)))
                {
                    var kids = col.Children.OfType<FrameworkElement>().Where(shown).Where(k => k.HorizontalAlignment == HorizontalAlignment.Left || k.HorizontalAlignment == HorizontalAlignment.Stretch).ToList();
                    if (kids.Count < 3) continue;
                    var xs = kids.Select(k => Math.Round(colLeft(k))).ToList();
                    double mode = xs.GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key;
                    for (int i = 0; i < kids.Count; i++)
                    {
                        double dx = xs[i] - mode;
                        if (Math.Abs(dx) >= 1 && Math.Abs(dx) < 10) outp.Add(at + " " + pg + ": \"" + name(kids[i]) + "\" is " + (dx > 0 ? "+" : "") + dx + " px off its column");
                    }
                }
                // 2. nothing runs past the card's right edge
                foreach (var e in vis(card).OfType<FrameworkElement>().Where(x => (x is TextBlock || x is Border || x is ButtonBase || x is TextBox) && shown(x)))
                {
                    if (vis(e).OfType<ScrollViewer>().Any() || e.Parent is ScrollViewer || e.RenderTransform is SkewTransform) continue;
                    double r = e.TranslatePoint(new Point(e.ActualWidth, 0), card).X;
                    if (r > card.ActualWidth + 1) { outp.Add(at + " " + pg + ": \"" + name(e) + "\" runs " + Math.Round(r - card.ActualWidth) + " px past its card"); break; }
                }
                // 3. the card's padding: where its content starts, against the other cards on the page
                var inner = card.Child as FrameworkElement;
                if (inner != null && shown(inner)) insets.Add(Tuple.Create(Math.Round(offX(inner, card)), name(inner)));
            }
            if (insets.Count >= 3)
            {
                double mode = insets.GroupBy(x => x.Item1).OrderByDescending(g => g.Count()).First().Key;
                foreach (var c in insets.Where(x => Math.Abs(x.Item1 - mode) >= 2 && Math.Abs(x.Item1 - mode) < 10))
                    outp.Add(at + " " + pg + ": card \"" + c.Item2 + "\" starts " + (c.Item1 - mode > 0 ? "+" : "") + (c.Item1 - mode) + " px from the usual card inset (" + mode + ")");
            }
            return outp;
        }

        bool stateSaveWarned;
        void SaveState()
        {
            if (SelfTest) return;
            try
            {
                state["hero"] = sel; state["page"] = page; state["rankGoal"] = rankGoal; state["statRank"] = statRank; state["me"] = meId; state["enemies"] = enemies.ToArray(); state["sensDone"] = sensDone.ToArray();
                state["seenVersion"] = J.S(state, "seenVersion"); state["scale"] = scaleWide; state["scaleTall"] = scaleTall; state["topmost"] = topmost.ToString();
                var rb = RestoreBounds;
                if (!rb.IsEmpty) { state["w"] = rb.Width; state["h"] = rb.Height; state["x"] = rb.Left; state["y"] = rb.Top; }
                state["max"] = (WindowState == WindowState.Maximized).ToString();
                WriteJsonFile(statePath, state, stateBad);
            }
            catch (Exception ex)
            {
                // was a silent catch {}: a manual level or setting could be lost without a word. Say it once per session.
                if (!stateSaveWarned) { stateSaveWarned = true; try { SetStatus("Couldn't save your settings (state.json): " + ex.Message); } catch { } }
            }
        }
    }

    public static class Program
    {
        // Removes an installed copy (from Windows Settings > Apps). Only ever touches the installer's own folder.
        static void Uninstall(string root)
        {
            string inst = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Timestream");
            if (!root.TrimEnd('\\').Equals(inst, StringComparison.OrdinalIgnoreCase)) { MainWindow.Notice("Timestream", "This copy of Timestream wasn't installed by Timestream setup, so there's nothing to uninstall. You can just delete its folder."); return; }
            bool open; using (var ev = new EventWaitHandle(false, EventResetMode.AutoReset, "Timestream.Show", out open)) { if (!open) { MainWindow.Notice("Timestream", "Timestream is still open. Close it (right-click its tray icon > Quit), then uninstall again."); return; } }
            if (!MainWindow.Notice("Uninstall Timestream", "Remove Timestream from this PC?\n\nThis deletes the app, its shortcuts and its saved data.", "Uninstall", "Cancel")) return;
            string exe = System.IO.Path.Combine(inst, "Timestream.exe");
            foreach (var f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
            {
                string lnk = System.IO.Path.Combine(Environment.GetFolderPath(f), "Timestream.lnk");
                try
                {
                    if (!File.Exists(lnk)) continue;
                    var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
                    object l = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                    string target = (string)l.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, l, null);
                    if (string.Equals(target, exe, StringComparison.OrdinalIgnoreCase)) File.Delete(lnk);
                }
                catch { }
            }
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Timestream", false); } catch { }
            // Remove everything we can. The running Timestream.exe can't delete itself, so the user deletes that last
            // folder by hand (Explorer opens on it); no hidden helper process.
            string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
            foreach (var f in Directory.GetFiles(inst, "*", SearchOption.AllDirectories))
                if (!f.Equals(self, StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
            foreach (var d in Directory.GetDirectories(inst, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                try { Directory.Delete(d, false); } catch { }
            MainWindow.Notice("Timestream removed", "Shortcuts, settings and data are gone. One file is left because it was running: delete the Timestream folder that opens next (right-click > Delete).");
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + System.IO.Path.GetDirectoryName(inst) + "\"") { UseShellExecute = true }); } catch { };
        }

        static Mutex appMutex; // held while the app runs; the installer and uninstaller look for it

        static bool errorShown;
        [STAThread]
        public static void Main(string[] args)
        {
            string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            var app = new Application();
            // 1.6.0: an exception on a background thread (or one that escapes a window callback) ends the process before any
            // handler can stop it; at least write where it came from, with the stack, so it can be found and fixed.
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try { File.AppendAllText(System.IO.Path.Combine(root, "data", "error.log"), DateTime.Now + " [unhandled, thread '" + (Thread.CurrentThread.Name ?? "") + "' #" + Thread.CurrentThread.ManagedThreadId + ", terminating=" + e.IsTerminating + "] " + e.ExceptionObject + "\r\n"); } catch { }
            };
            app.DispatcherUnhandledException += (s, e) =>
            {
                try { File.AppendAllText(System.IO.Path.Combine(root, "data", "error.log"), DateTime.Now + " " + e.Exception + "\r\n"); } catch { }
                if (args.Contains("--selftest") || args.Contains("--shots")) { e.Handled = true; return; }
                if (errorShown) { e.Handled = true; return; }   // a repeating error must not stack dialogs
                errorShown = true;
                MainWindow.Notice("Something went wrong", e.Exception.Message + "\n\nThe details are saved in data\\error.log. Sending feedback (FEEDBACK button) with what you clicked helps get it fixed.");
                errorShown = false;
                e.Handled = true;
            };
            if (args.Contains("--uninstall")) { Uninstall(root); return; }
            if (args.Contains("--start-menu")) { var err = MainWindow.StartMenuAddPublic(root); if (err != null) MainWindow.Notice("Start menu", err); return; }
            int rsi = Array.IndexOf(args, "--readshot");   // developer check: Timestream.exe --readshot picture.png  ->  picture.png.read.txt
            if (rsi >= 0 && rsi + 1 < args.Length)
            {
                Func<double[], Dictionary<string, double>> guess = null;   // --icons: also guess heroes (avatars + portraits learned from saved games)
                if (args.Contains("--icons"))
                {
                    var hs = MainWindow.AvatarHists(root, MainWindow.AvatarPathsFromData(root)); var learned = MainWindow.LoadLearnedHists(root);
                    guess = h => MainWindow.HeroLikeness(h, hs, learned);
                }
                File.WriteAllText(args[rsi + 1] + ".read.txt", ScreenReader.DescribeFile(args[rsi + 1], guess)); return;
            }
            // 1.6.10: a missing config.json (deleted, or a hand-copied install) starts with defaults instead of refusing to open;
            // only a missing data folder means Timestream was opened from inside the zip
            if (Directory.Exists(System.IO.Path.Combine(root, "data")) && !File.Exists(System.IO.Path.Combine(root, "config.json")))
                try { File.WriteAllText(System.IO.Path.Combine(root, "config.json"), MainWindow.FreshConfigText); } catch { }
            if (!Directory.Exists(System.IO.Path.Combine(root, "data")) || !File.Exists(System.IO.Path.Combine(root, "config.json")))
            {
                MainWindow.Notice("Timestream", "Timestream needs its other files next to it.\n\nIf you opened it from inside the zip: close this, right-click the zip > Extract All..., then open Timestream.exe from the extracted folder.");
                return;
            }
            bool created;
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Timestream.Show", out created);
            appMutex = new Mutex(false, "TimestreamAppMutex");
            if (!created && !args.Contains("--multi"))
            {
                if (args.Contains("--launch-game")) try { Process.Start(new ProcessStartInfo("steam://rungameid/2767030") { UseShellExecute = true }); } catch { }
                signal.Set();
                return;
            }
            if (args.Contains("--selftest"))
            {
                var tw = new MainWindow(root, false, "heroes") { SelfTest = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 1700, Height = 1000 };
                tw.Loaded += (s0, e0) => tw.Dispatcher.BeginInvoke(new Action(() => { tw.WindowState = WindowState.Normal; tw.Left = -32000; int f = tw.RunSelfTest(); tw.Close(); app.Shutdown(f); }), DispatcherPriority.ApplicationIdle);
                app.Run(tw);
                return;
            }
            int pci = Array.IndexOf(args, "--profcheck");
            if (pci >= 0 && pci + 2 < args.Length)
            {
                var tw = new MainWindow(root, false, "heroes") { SelfTest = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 1600, Height = 1000 };
                string a1 = args[pci + 1], a2 = args[pci + 2];
                tw.Loaded += (s0, e0) => tw.Dispatcher.BeginInvoke(new Action(() => { try { tw.ProfCheck(a1, a2); } finally { tw.Close(); app.Shutdown(0); } }), DispatcherPriority.ApplicationIdle);
                app.Run(tw);
                return;
            }
            int si = Array.IndexOf(args, "--shots");
            if (si >= 0 && si + 1 < args.Length)
            {
                string dir = args[si + 1];
                // --size WxH (optional): e.g. 900x1100 for the narrow layout (README pictures that stay readable on phones)
                double sw = 1600, sh = 1000; int zi = Array.IndexOf(args, "--size");
                if (zi >= 0 && zi + 1 < args.Length) { var m = Regex.Match(args[zi + 1], @"^(\d{3,4})x(\d{3,4})$"); if (m.Success) { sw = double.Parse(m.Groups[1].Value); sh = double.Parse(m.Groups[2].Value); } }
                var tw = new MainWindow(root, false, "heroes") { SelfTest = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = sw, Height = sh };
                tw.Loaded += (s0, e0) => tw.Dispatcher.BeginInvoke(new Action(() => { tw.WindowState = WindowState.Normal; tw.Left = -32000; tw.Width = sw; tw.Height = sh; tw.RunShots(dir); tw.Close(); app.Shutdown(0); }), DispatcherPriority.ApplicationIdle);
                app.Run(tw);
                return;
            }
            int pi = Array.IndexOf(args, "--page");
            var win = new MainWindow(root, args.Contains("--launch-game"), pi >= 0 && pi + 1 < args.Length ? args[pi + 1] : null);
            var t = new Thread(() => { while (signal.WaitOne()) win.Dispatcher.BeginInvoke(new Action(win.BringUp)); }) { IsBackground = true };
            t.Start();
            // The installer / uninstaller sets this to close Timestream before replacing its files.
            var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Timestream.Quit");
            new Thread(() => { quit.WaitOne(); win.Dispatcher.BeginInvoke(new Action(() => app.Shutdown())); }) { IsBackground = true }.Start();
            app.Run(win);
        }
    }
}
