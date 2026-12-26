// Timestream 3.0.3, "Ideas of 2026-12-26" (user: "All five"): the fight player for games without a replay file, who is ahead, the turning point,
// playback both players share (skip the quiet parts, key moments in a row, keys, full screen), and your own recordings found by their time.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// The fight player uses the kills, fights and your ult charge the collector read. It has no positions, so there is no map in it, and how long
// someone is dead is an estimate. Heroes only, no names.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace RivalsCompanion
{
    internal static class Fight303
    {
        // how long someone stays dead: the middle value over 262 deaths in three exported replays (2026-12-26); most were 8 to 12 s
        internal const double Back = 10;
        internal class Man
        {
            public int Row; public bool Ours, Me; public string Main = ""; public readonly List<double[]> Dead = new List<double[]>(); public readonly List<KeyValuePair<double, string>> Hero = new List<KeyValuePair<double, string>>();
            public string HeroAt(double t) { string h = Hero.Count > 0 ? Hero[0].Value : Main; foreach (var k in Hero) if (k.Key <= t + 0.05) h = k.Value; return h; }
            // seconds until they are back, 0 = alive
            public double Down(double t) { var d = Dead.LastOrDefault(x => t >= x[0] && t < x[1]); return d == null ? 0 : d[1] - t; }
        }
        internal static List<Man> Men(object raw)
        {
            var kills = Match206.Kills(raw); var st = Field206.RoundStarts(raw); var o = new List<Man>(); int n = 0;
            foreach (var x in J.A(raw, "lob").Take(24))
            {
                int row = n++; var m = new Man { Row = row, Ours = J.N(x, "s") == 1, Me = J.N(x, "me") == 1, Main = J.A(x, "h").FirstOrDefault() as string ?? "" };
                foreach (var k in kills) { string h = k.Of == row ? k.OfHero : k.By == row ? k.ByHero : ""; if (h != "") m.Hero.Add(new KeyValuePair<double, string>(k.At, h)); }
                foreach (var k in kills.Where(k => k.Of == row))
                {
                    // back earlier than the estimate when they are seen killing or dying again, or when a new round starts. A kill in the first 3 s is a trade
                    double to = k.At + Back; foreach (var q in kills) if (q.At < to && (q.By == row && q.Of != row && q.At > k.At + 3 || q.Of == row && q.At > k.At)) to = q.At; foreach (double r in st) if (r > k.At && r < to) to = r;
                    m.Dead.Add(new[] { k.At, to });
                }
                o.Add(m);
            }
            return o;
        }
        // {yours, theirs} still up. A team is six at most, also when someone left and another came in
        internal static int[] Alive(List<Man> men, double t) { return new[] { true, false }.Select(us => { var l = men.Where(m => m.Ours == us).ToList(); return Math.Max(0, Math.Min(6, l.Count) - l.Count(m => m.Down(t) > 0)); }).ToArray(); }

        // the fight from which the winner stopped being behind: where their lead in fights won was at its lowest, the last time
        internal class Turn { public Match206.FightRow F; public int N, WonBefore, Before, WonAfter, After; }
        internal static Turn TurnOf(List<Match206.FightRow> all, bool? won)
        {
            var l = all.Where(f => f.W >= 0).ToList(); if (!won.HasValue || l.Count < 4) return null; int win = won.Value ? 1 : 0, sum = 0, low = 0, at = 0; for (int i = 0; i < l.Count; i++) { if (sum <= low) { low = sum; at = i; } sum += l[i].W == win ? 1 : -1; }
            if (low >= 0) return new Turn(); int after = l.Skip(at).Sum(f => f.W == win ? 1 : -1); if (after < 2) return null;   // decided by the objective, not by a run of fights
            return new Turn { F = l[at], N = all.IndexOf(l[at]) + 1, Before = at, WonBefore = l.Take(at).Count(f => f.W == 1), After = l.Count - at, WonAfter = l.Skip(at).Count(f => f.W == 1) };
        }

        // ------------------------------------------------------------ playback, without a screen
        // the next moment; with skip on, a stretch without a fight is jumped over (from 3 s after one to 5 s before the next)
        internal static double Next(double at, List<Match206.FightRow> fights, double end, bool skip)
        {
            if (!skip || fights.Count == 0 || fights.Any(f => at >= f.Start - 5 && at <= f.End + 3)) return at; var n = fights.FirstOrDefault(f => f.Start - 5 > at); return n == null ? end : n.Start - 5;
        }
        // the key moments in a row: each from 8 s before to 4 s after. i = the one being shown, moved on when it's over
        internal static double TourStep(double at, List<KeyValuePair<double, string>> tour, double end, ref int i) { if (at < Math.Min(tour[i].Key + 4, end - 0.05)) return at; i++; return i >= tour.Count ? at : Math.Max(at, tour[i].Key - 8); }

        // ------------------------------------------------------------ your own recordings: names and dates only, no file is opened to list it
        internal class Clip { public string Path = ""; public double From = double.NaN, To; }   // unix seconds; From is unknown when the file was written in one go
        // Only in the folder you picked. Never a folder of the game, a launcher or Program Files. "Marvel Rivals" in a folder's name is fine inside
        // your Videos folder (recorders name folders after the game), not elsewhere.
        internal static bool ClipOk(string path, string videos)
        {
            string p = (path ?? "").Replace('/', '\\').ToLowerInvariant(), v = (videos ?? "").TrimEnd('\\').ToLowerInvariant() + "\\"; if (new[] { "\\steamapps\\", "\\steamlibrary\\", "\\steam\\", "\\epic games\\", "\\netease\\", "\\program files\\", "\\program files (x86)\\" }.Any(p.Contains)) return false;
            return v.Length > 1 && p.StartsWith(v, StringComparison.Ordinal) || !new[] { "marvel rivals", "marvelrivals", "marvel_rivals", "marvel-rivals" }.Any(p.Contains);
        }
        internal static double Unix(DateTime utc) { return (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        internal static List<Clip> Scan(string root, string videos, string[] ext)
        {
            var o = new List<Clip>(); if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return o; var todo = new Queue<KeyValuePair<DirectoryInfo, int>>(); todo.Enqueue(new KeyValuePair<DirectoryInfo, int>(new DirectoryInfo(root), 0));
            while (todo.Count > 0 && o.Count < 5000)
            {
                var d = todo.Dequeue(); if (!ClipOk(d.Key.FullName + "\\", videos)) continue;
                try
                {
                    foreach (var f in d.Key.GetFiles()) { if (!ext.Contains(f.Extension.ToLowerInvariant())) continue; double a = Unix(f.CreationTimeUtc), b = Unix(f.LastWriteTimeUtc); o.Add(new Clip { Path = f.FullName, To = b, From = b - a >= 3 && b - a <= 6 * 3600 ? a : double.NaN }); }
                    if (d.Value < 4) foreach (var s in d.Key.GetDirectories()) if ((s.Attributes & FileAttributes.ReparsePoint) == 0) todo.Enqueue(new KeyValuePair<DirectoryInfo, int>(s, d.Value + 1));
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return o;
        }
        // the recordings of one game, which ended at t and took dur seconds. One without a known start counts when it was saved in the game or up to 2 minutes later
        internal static List<Clip> Of(IEnumerable<Clip> all, double t, double dur) { if (!(t > 0) || !(dur >= 60)) return new List<Clip>(); double a = t - dur; return all.Where(c => double.IsNaN(c.From) ? c.To > a + 5 && c.To < t + 120 : c.From < t - 5 && c.To > a + 5).OrderBy(c => c.To).Take(8).ToList(); }
        // where a moment of the game is in a recording, in seconds; NaN = not in it
        internal static double In(Clip c, double t, double dur, double at) { double s = t - dur + at - c.From; return double.IsNaN(s) || s < 0 || s > c.To - c.From ? double.NaN : s; }
    }

    // the clock, Play, the key moments and the keys of one player on screen
    internal class Deck303
    {
        internal readonly FrameworkElement Host; internal readonly MainWindow.View303 V; internal readonly double End; internal readonly List<Match206.FightRow> Fights; internal readonly List<KeyValuePair<double, string>> Tour;
        internal readonly TextBlock Cap; internal readonly Border Play; internal Action Draw, Full; internal int TourAt = -1; readonly DispatcherTimer timer; DateTime last;
        internal Deck303(FrameworkElement host, MainWindow.View303 v, double end, List<Match206.FightRow> fights, List<KeyValuePair<double, string>> tour)
        {
            Host = host; V = v; End = end; Fights = fights; Tour = tour; Cap = U.T("", 14, P.Yellow, FontWeights.SemiBold); Cap.TextWrapping = TextWrapping.Wrap; Cap.Margin = new Thickness(0, 8, 0, 0); Cap.Visibility = Visibility.Collapsed; Cap.Tag = "view303:cap";
            timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) }; timer.Tick += (o, e) => Tick(); host.Unloaded += (o, e) => Stop(); Play = U.Button("▶ Play", Toggle, true); Play.Tag = "view303:play"; Play.MinWidth = 88;
        }
        internal bool On { get { return timer.IsEnabled; } }
        void Label(string t) { var x = Play.Child as TextBlock; if (x != null) x.Text = t; }
        internal void Stop() { timer.Stop(); Label("▶ Play"); }
        internal void Start() { last = DateTime.UtcNow; timer.Start(); Label("❚❚ Pause"); }
        internal void Toggle() { if (On) { Stop(); return; } if (V.At >= End - 0.1) Go(0); Start(); }
        void Put(double t) { V.At = Math.Max(0, Math.Min(End, t)); if (Draw != null) Draw(); }
        // you picked a time yourself: the key moments end there
        internal void Go(double t) { TourAt = -1; Say(); Put(t); }
        void Say() { bool on = TourAt >= 0 && TourAt < Tour.Count; Cap.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Cap.Text = on ? (TourAt + 1) + " of " + Tour.Count + " · " + CoachsRead.Clock(Tour[TourAt].Key) + " · " + Tour[TourAt].Value : ""; }
        internal void StartTour() { if (Tour.Count == 0) return; TourAt = 0; Say(); Put(Tour[0].Key - 8); Start(); }
        void Tick()
        {
            if (!Host.IsVisible) { Stop(); return; } var now = DateTime.UtcNow; double t = V.At + Math.Min(0.25, (now - last).TotalSeconds) * V.Speed; last = now;
            if (TourAt >= 0) { int i = TourAt; t = Fight303.TourStep(t, Tour, End, ref i); if (i >= Tour.Count) { Stop(); Go(V.At); return; } if (i != TourAt) { TourAt = i; Say(); } } else t = Fight303.Next(t, Fights, End, V.Skip); Put(t); if (V.At >= End) Stop();
        }
        internal void Fight(bool next) { if (next) { var f = Fights.FirstOrDefault(q => q.Start - 4 > V.At + 0.5); if (f != null) Go(f.Start - 4); } else { var f = Fights.LastOrDefault(q => q.Start - 4 < V.At - 1); Go(f == null ? 0 : f.Start - 4); } }
        internal bool Press(Key k, bool shift)
        {
            if (k == Key.Space) Toggle(); else if (k == Key.Left || k == Key.Right) { bool r = k == Key.Right; if (shift) Fight(r); else Go(V.At + (r ? 5 : -5)); } else if (k == Key.F11 && Full != null) Full(); else return false; return true;
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ shared by both players
        Deck303 deck303, deckMade303;   // the one you last clicked (it gets the keys), and the one built last
        Deck303 NewDeck303(FrameworkElement host, string id, View303 v, double end, You206.Game g, List<Match206.FightRow> fights)
        {
            var tour = Coach303.Moments(g.Read.Findings.Where(f => !IsWrong206(id, f)), 6).Select(f => new KeyValuePair<double, string>(f.At, Sentence(f.Tag) + ". " + f.Text)).ToList(); var d = new Deck303(host, v, end, fights, tour); deckMade303 = d; host.PreviewMouseLeftButtonDown += (o, e) => deck303 = d; return d;
        }
        // Space, the arrows and F11 belong to the player you clicked, while it's on the page and you aren't typing
        bool PlayerKey303(KeyEventArgs e)
        {
            var d = deck303; if (d == null || !d.Host.IsVisible || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return false; var tb = Keyboard.FocusedElement as TextBox; if (tb != null ? tb != search || tb.Text != "" : Keyboard.FocusedElement is Border) return false; return d.Press(e.Key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        }
        FrameworkElement Controls303(Deck303 d, You206.Game g, TextBlock clock)
        {
            var ctl = U.Wrap(); ctl.Margin = new Thickness(0, 8, 0, 0); ctl.Children.Add(d.Play); clock.VerticalAlignment = VerticalAlignment.Center; clock.Margin = new Thickness(10, 0, 14, 0); ctl.Children.Add(clock); Action<string, string, string, Action> btn = (t, tag, tip, a) => { var b = U.Button(t, a); b.Tag = "view303:" + tag; b.ToolTip = tip; b.Margin = new Thickness(5, 0, 5, 4); ctl.Children.Add(b); }; var v = d.V;
            if (d.Tour.Count > 0) btn("▶ Key moments", "tour", "Plays your " + d.Tour.Count + " key moments in a row, with what to look for", d.StartTour); btn("−30 s", "b30", "Back 30 seconds", () => d.Go(v.At - 30)); btn("−5 s", "b5", "Back 5 seconds (left arrow)", () => d.Go(v.At - 5)); btn("+5 s", "f5", "Forward 5 seconds (right arrow)", () => d.Go(v.At + 5)); btn("+30 s", "f30", "Forward 30 seconds", () => d.Go(v.At + 30));
            btn("◀ Fight", "prev", "To the fight before (Shift + left arrow)", () => d.Fight(false)); btn("Fight ▶", "next", "To the next fight (Shift + right arrow)", () => d.Fight(true)); btn("Next death", "death", "To your next death, 8 seconds before it", () => { var x = g.Ev.Where(q => q.Type == "death" && q.At - 8 > v.At + 0.5).OrderBy(q => q.At).FirstOrDefault(); if (x != null) d.Go(x.At - 8); });
            if (d.Full != null) btn("Full screen", "full", "F11. Esc closes it. Space plays and pauses", () => d.Full()); return ctl;
        }
        // a switch: a lit one can be clicked off again (U.SubTab alone takes no click while it's on)
        static void Switch303(Panel to, string t, string tag, string tip, bool on, Action a) { var b = U.SubTab(t, on, a, 11); if (on) U.Click(b, a); b.Tag = "view303:" + tag; b.ToolTip = tip; b.Margin = new Thickness(0, 0, 6, 4); to.Children.Add(b); }
        static void Seekable303(Canvas bar, double bw, Deck303 d)
        {
            Action<double> seek = x => d.Go((x - 6) / (bw - 12) * d.End); bar.MouseLeftButtonDown += (o, e) => { bar.CaptureMouse(); seek(e.GetPosition(bar).X); e.Handled = true; }; bar.MouseMove += (o, e) => { if (bar.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) seek(e.GetPosition(bar).X); }; bar.MouseLeftButtonUp += (o, e) => bar.ReleaseMouseCapture();
        }
        // who is ahead at every second, under the time bar: up and green = your team has more players up, down and orange = theirs
        internal const double Lane303 = 34;
        static void Ahead303(Canvas bar, Func<double, double> X, double y, double end, Func<double, double> ahead)
        {
            double mid = y + Lane303 / 2, one = (Lane303 / 2 - 2) / 4; var all = new List<double>(); for (double t = 0; t < end; t++) { double a = ahead(t); all.Add(double.IsNaN(a) ? 0 : Math.Max(-4, Math.Min(4, a))); }
            foreach (int sign in new[] { 1, -1 })
            {
                var geo = new StreamGeometry(); using (var c = geo.Open()) for (int i = 0; i < all.Count; i++) { if (all[i] * sign <= 0) continue; int j = i; while (j + 1 < all.Count && all[j + 1] == all[i]) j++; double x1 = X(i), x2 = X(Math.Min(end, j + 1)), h = mid - all[i] * one; c.BeginFigure(new Point(x1, mid), true, true); c.LineTo(new Point(x1, h), false, false); c.LineTo(new Point(x2, h), false, false); c.LineTo(new Point(x2, mid), false, false); i = j; }
                geo.Freeze(); bar.Children.Add(new System.Windows.Shapes.Path { Data = geo, Fill = sign > 0 ? P.B("#4CCB92", 0.75) : P.B("#E9A15B", 0.8), IsHitTestVisible = false, Tag = "view303:ahead" });
            }
            bar.Children.Add(new Line { X1 = X(0), X2 = X(end), Y1 = mid, Y2 = mid, Stroke = P.B("#FFFFFF", 0.25), StrokeThickness = 1, IsHitTestVisible = false });
        }
        // the player on the whole screen the app is on. It shares the clock with the one on the page
        Window Full303(Deck303 from, Func<FrameworkElement> build)
        {
            from.Stop(); var el = build(); var d = deckMade303; if (el == null) return null; var w = new Window { Title = "Timestream", Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = P.Bg, FontFamily = FontFamily, Foreground = P.Text, WindowStartupLocation = WindowStartupLocation.Manual, Width = 800, Height = 600, ShowActivated = !SelfTest };
            var at = PointToScreen(new Point(40, 40)); var src = PresentationSource.FromVisual(this); if (src != null) at = src.CompositionTarget.TransformFromDevice.Transform(at); w.Left = SelfTest ? -32000 : at.X; w.Top = SelfTest ? -32000 : at.Y; w.Content = new Viewbox { Child = el, Stretch = Stretch.Uniform, Margin = new Thickness(16) }; d.Full = w.Close;
            if (!SelfTest) w.Loaded += (o, e) => w.WindowState = WindowState.Maximized; w.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { w.Close(); e.Handled = true; } else if (d.Press(e.Key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) e.Handled = true; }; w.Closed += (o, e) => { d.Stop(); deck303 = from; if (from.Draw != null) from.Draw(); if (!SelfTest) Activate(); }; w.Show(); return w;
        }

        // ------------------------------------------------------------ the fight player
        FrameworkElement FightPlayer303(string id, You206.Game g) { return MovesOf303(g) != null ? null : Fights303(id, g, false); }
        FrameworkElement Fights303(string id, You206.Game g, bool big)
        {
            var kills = Match206.Kills(g.Raw); var fights = Match206.Fights(g.Raw); var men = Fight303.Men(g.Raw).OrderByDescending(m => m.Me).ToList(); if (kills.Count < 4 || fights.Count == 0 || !men.Any(m => m.Ours) || !men.Any(m => !m.Ours)) return null; bool nw = narrow && !big;
            View303 v; if (!views303.TryGetValue(id, out v)) views303[id] = v = new View303(); double end = Math.Max(g.Dur >= 60 && g.Dur < 7200 ? g.Dur : 0, kills[kills.Count - 1].At + 3); var seen = J.G(g.Raw, "seen"); double from = seen == null ? 0 : J.N(seen, "from"), to = seen == null ? end : J.N(seen, "to"); if (!(from > 0)) from = 0; if (!(to > from)) to = end;
            if (!big && LooksAt206(id)) v.At = lookAt206; if (double.IsNaN(v.At)) v.At = from > 15 ? from : 0; v.At = Math.Min(v.At, end); var st = Field206.RoundStarts(g.Raw); var uc = Field206.Rows(g.Raw, "uc", 2); double W = nw ? 700 : 1120; bool half = Timeline206.Cover(g.Raw) < Timeline206.Enough;
            var s = new StackPanel { Tag = "review:full:fight" }; if (big) s.Width = W; s.Children.Add(Head206T("FIGHT PLAYER", (FromReplay206(g.Raw) ? "from your exported replay" : J.S(g.Raw, "name") == Own303.Source ? "read by Timestream" : "read by your collector") + " · no positions, so no map · times until someone is back are estimated"));
            // both teams left and right, the state of the fight in the middle
            double tile = nw ? 76 : 96, face = nw ? 46 : 58; var stage = new Grid { Width = W, Background = P.B("#FFFFFF", 0.03) }; foreach (var c in new[] { new GridLength(tile * 3 + 12), new GridLength(1, GridUnitType.Star), new GridLength(tile * 3 + 12) }) stage.ColumnDefinitions.Add(new ColumnDefinition { Width = c });
            var tiles = new List<Border>(); var faces = new List<Border>(); var cross = new List<TextBlock>(); var score = new List<TextBlock>(); var backT = new List<TextBlock>(); var shown = new string[men.Count]; var sides = new[] { new WrapPanel(), new WrapPanel() }; for (int i = 0; i < 2; i++) { sides[i].Margin = new Thickness(6, 10, 6, 10); stage.Children.Add(U.At(sides[i], i * 2)); }
            foreach (var m in men)
            {
                var b = new Border { Width = face + 6, Height = face + 6, CornerRadius = new CornerRadius(face / 2 + 3), BorderThickness = new Thickness(3), BorderBrush = m.Me ? (Brush)P.Yellow : m.Ours ? P.Green : P.Orange }; var x = U.T("✕", face * 0.6, m.Ours ? P.Orange : P.Green, FontWeights.Bold); x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; x.IsHitTestVisible = false; var gr = new Grid { HorizontalAlignment = HorizontalAlignment.Center }; gr.Children.Add(b); gr.Children.Add(x);
                var kd = U.T("", 12, m.Me ? (Brush)P.Yellow : P.Text, FontWeights.SemiBold); kd.HorizontalAlignment = HorizontalAlignment.Center; var bk = U.T("", 11, P.Dim); bk.HorizontalAlignment = HorizontalAlignment.Center; bk.Height = 15; var col = U.Col(gr, kd, bk); var t = new Border { Width = tile, Padding = new Thickness(0, 5, 0, 2), CornerRadius = new CornerRadius(8), Child = col, Tag = "fight303:man" }; sides[m.Ours ? 0 : 1].Children.Add(t); tiles.Add(t); faces.Add(b); cross.Add(x); score.Add(kd); backT.Add(bk);
            }
            var mid = new StackPanel { Margin = new Thickness(8, 10, 8, 6) }; stage.Children.Add(U.At(mid, 1)); var alive = U.T("", 34, P.Text, FontWeights.Bold); alive.HorizontalAlignment = HorizontalAlignment.Center; alive.Tag = "fight303:alive"; var state = U.T("", 12.5, P.Dim); state.HorizontalAlignment = HorizontalAlignment.Center; state.TextAlignment = TextAlignment.Center; state.TextWrapping = TextWrapping.Wrap; state.Tag = "fight303:state"; mid.Children.Add(alive); mid.Children.Add(state);
            var ultT = U.T("", 12, P.Text); ultT.HorizontalAlignment = HorizontalAlignment.Center; var ultB = new Border { Height = 6, Background = P.B("#C9CDD5", 0.6), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }; var ultG = new Border { Width = 160, Height = 6, Background = P.B("#FFFFFF", 0.12), CornerRadius = new CornerRadius(3), Child = ultB, Margin = new Thickness(0, 3, 0, 6) }; if (uc.Count > 0) { ultT.Margin = new Thickness(0, 6, 0, 0); mid.Children.Add(ultT); mid.Children.Add(ultG); } var feed = new StackPanel { Height = 112, HorizontalAlignment = HorizontalAlignment.Center, ClipToBounds = true, Tag = "fight303:feed" }; mid.Children.Add(feed);
            Func<FrameworkElement, FrameworkElement> fitIn = e => new Viewbox { Child = e, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }; s.Children.Add(fitIn(stage));
            // the time bar: fights, kills, your ults, and who is ahead under it
            double bh = 46 + Lane303; var bar = new Canvas { Width = W, Height = bh, Background = P.B("#FFFFFF", 0.04), Cursor = Cursors.Hand, Tag = "view303:bar", Margin = new Thickness(0, 6, 0, 0) }; Func<double, double> X = t => 6 + (W - 12) * Math.Max(0, Math.Min(1, t / end)); Action<UIElement, double, double> put = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); bar.Children.Add(e); };
            foreach (var q in new[] { new[] { 0, from }, new[] { to, end } }) if (q[1] - q[0] > 15) put(new Rectangle { Width = X(q[1]) - X(q[0]), Height = bh, Fill = P.B("#FFFFFF", 0.07), ToolTip = "Not watched" }, X(q[0]), 0);
            foreach (var f in fights) put(new Rectangle { Width = Math.Max(3, X(f.End) - X(f.Start)), Height = bh, Fill = f.W == 1 ? P.B("#4CCB92", 0.16) : f.W == 0 ? P.B("#F2636F", 0.16) : P.B("#FFFFFF", 0.08) }, X(f.Start), 0); foreach (double r in st.Where(r => r > 0)) bar.Children.Add(new Line { X1 = X(r), X2 = X(r), Y1 = 0, Y2 = bh, Stroke = P.B("#FFFFFF", 0.5), StrokeDashArray = new DoubleCollection { 3, 3 } });
            foreach (var k in kills) bar.Children.Add(new Line { X1 = X(k.At), X2 = X(k.At), Y1 = k.Ours ? 4 : 24, Y2 = k.Ours ? 20 : 40, Stroke = k.Ours ? P.Green : P.Orange, StrokeThickness = 1.6 }); var ults = g.Ev.Where(e => e.Type == "ult").Select(e => e.At).ToList(); foreach (double u in ults) put(U.T("◆", 10, P.Yellow), X(u) - 5, 14);
            Ahead303(bar, X, 46, end, t => { if (t < from || t > to) return 0; var a = Fight303.Alive(men, t); return a[0] - a[1]; }); var head = new Line { Y1 = 0, Y2 = bh, Stroke = P.Yellow, StrokeThickness = 2 }; bar.Children.Add(head); s.Children.Add(fitIn(bar)); var clock = U.T("", 15, P.Text, FontWeights.SemiBold); clock.Tag = "view303:clock";
            var deck = NewDeck303(s, id, v, end, g, fights); if (!big) deck.Full = () => Full303(deck, () => Fights303(id, g, true)); Seekable303(bar, W, deck);
            deck.Draw = () =>
            {
                double at = v.At; head.X1 = head.X2 = X(at); clock.Text = Clk206(at) + " / " + Clk206(end); var past = kills.Where(k => k.At <= at + 0.02).ToList(); var a = Fight303.Alive(men, at); bool blind = at < from - 1 || at > to + 1; alive.Text = blind ? "not watched" : a[0] + " v " + a[1]; alive.FontSize = blind ? 20 : 34; alive.Foreground = blind || a[0] == a[1] ? (Brush)P.Text : a[0] > a[1] ? P.Green : P.Orange;
                var fg = fights.FirstOrDefault(f => at >= f.Start - 1 && at <= f.End + 1); state.Text = "kills " + (half ? "seen " : "") + past.Count(k => k.Ours) + " - " + past.Count(k => !k.Ours) + (st.Count > 1 ? " · round " + (Field206.RoundAt(st, at) + 1) : "") + (fg == null ? " · no fight" : " · fight " + (fights.IndexOf(fg) + 1) + " of " + fights.Count);
                for (int i = 0; i < men.Count; i++)
                {
                    var m = men[i]; string h = m.HeroAt(at); if (shown[i] != h) { shown[i] = h; var he = Get(h); faces[i].Child = he == null ? null : U.Avatar(he, face); tiles[i].ToolTip = (m.Me ? "You, " : "") + HeroNameOf(h); }
                    double dn = m.Down(at); faces[i].Opacity = dn > 0 ? 0.3 : 1; cross[i].Visibility = dn > 0 ? Visibility.Visible : Visibility.Collapsed; backT[i].Text = dn > 0 ? "back ~" + Math.Ceiling(dn) + " s" : ""; score[i].Text = past.Count(k => k.By == m.Row && k.Of != m.Row) + " / " + past.Count(k => k.Of == m.Row); tiles[i].Background = past.Any(k => k.By == m.Row && k.Of != m.Row && at - k.At < 1.6) ? P.B("#FFD666", 0.22) : (Brush)Brushes.Transparent;
                }
                if (uc.Count > 0) { var u = uc.LastOrDefault(r => r[0] <= at + 0.05); double p = u == null ? 0 : Math.Max(0, Math.Min(100, u[1])); ultT.Text = u == null ? "your ult" : p >= 99.5 ? "your ult is ready" : "your ult " + Math.Floor(p) + "%"; ultB.Width = 160 * p / 100; ultB.Background = p >= 99.5 ? (Brush)P.Yellow : P.B("#C9CDD5", 0.6); }
                feed.Children.Clear(); if (ults.Any(u => u <= at && at - u <= 5)) { var t = U.T("◆ You used your ult", 13, P.Yellow, FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; feed.Children.Add(t); } foreach (var k in past.Where(k => at - k.At <= 7).Reverse<Match206.KillRow>().Take(4)) { var r = KillPair206(k, 24); r.HorizontalAlignment = HorizontalAlignment.Center; r.Margin = new Thickness(0, 0, 0, 3); feed.Children.Add(r); }
            };
            s.Children.Add(deck.Cap); s.Children.Add(Controls303(deck, g, clock)); var opt = U.Wrap(); opt.Margin = new Thickness(0, 6, 0, 0); Action paint = null; paint = () => { opt.Children.Clear(); foreach (double q in Speeds303) { double sv = q; var b = U.SubTab(q.ToString("0.#", CultureInfo.InvariantCulture) + "×", v.Speed == q, () => { v.Speed = sv; paint(); }, 11); b.Tag = "view303:speed"; b.Margin = new Thickness(0, 0, 6, 4); opt.Children.Add(b); } Switch303(opt, "SKIP QUIET", "skip", "Jump over the parts without a fight", v.Skip, () => { v.Skip = !v.Skip; paint(); }); }; paint(); s.Children.Add(opt);
            var mom = Moments303(id, g, t => { deck.Stop(); deck.Go(t); }); if (mom != null) s.Children.Add(mom); s.Children.Add(Line206("Under the bar: how many more players one team has up, green for yours, orange for theirs." + (half ? " Too few kills were seen in this game to trust it: take it as a sketch." : "") + " A player counts as dead for about 10 s, less when they are seen again earlier.", 11.5, P.Dim2, 6)); deck.Draw(); return s;
        }

        // ------------------------------------------------------------ the turning point, at the top of the match page
        internal string TurnText303(You206.Game g, out double at)
        {
            at = double.NaN; if (!Team303.Known(g.Raw)) return ""; var t = Fight303.TurnOf(Match206.Fights(g.Raw), g.Won); if (t == null) return ""; if (t.F == null) return g.Won == true ? "None: your team was never behind in fights won." : "None: your team was never ahead in fights won."; var f = t.F; at = f.Start;
            var l = Match206.Kills(g.Raw).Where(k => k.Ours == (f.W == 1) && k.By >= 0 && k.By != k.Of && k.At >= f.Start - 0.05 && k.At <= f.End + 0.05).GroupBy(k => k.By).OrderByDescending(q => q.Count()).ThenBy(q => q.Key).FirstOrDefault(); string who = ""; if (l != null && l.Count() >= 2) { bool me = J.N(J.A(g.Raw, "lob").ElementAtOrDefault(l.Key), "me") == 1; string h = l.First().ByHero; if (me || h != "") who = " " + (me ? "You" : HeroNameOf(h)) + " got " + l.Count() + " of the kills."; }
            return Clk206(f.Start) + ", fight " + t.N + ", " + (f.W == 1 ? "won " : "lost ") + f.Us + "-" + f.Them + "." + who + " Your team won " + t.WonBefore + " of the " + (t.Before == 1 ? "1 fight" : t.Before + " fights") + " before it, and " + t.WonAfter + " of the " + t.After + " from there on.";
        }
        FrameworkElement Turn303(string id, You206.Game g)
        {
            double at; string t = TurnText303(g, out at); if (t == "") return null; var s = new StackPanel { Tag = "review:full:turn" }; s.Children.Add(Head206T("TURNING POINT", "the fight after which the winner was no longer behind in fights won")); s.Children.Add(Line206(t, 13.5, P.Text, 2)); if (double.IsNaN(at)) return s;
            var b = U.Button("▶ Watch it", () => Watch303(id, Math.Max(0, at - 6))); b.Tag = "turn303:watch"; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(b); return s;
        }
        // the match page's player, at this moment
        void Watch303(string id, double at)
        {
            LookAt206(id, at); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { var el = FindTag206(liveInspectHost, "review:full:viewer") ?? FindTag206(liveInspectHost, "review:full:fight"); if (el != null) el.BringIntoView(new Rect(0, 0, Math.Max(1, el.ActualWidth), Math.Max(1, content.ActualHeight - 40))); }));
        }

        // ------------------------------------------------------------ your own recordings
        List<Fight303.Clip> clips303; DateTime clipsAt303; bool clipsBusy303; string clipsTest303;   // clipsTest303: self-test only
        string ClipsDir303 { get { return clipsTest303 ?? J.S(cfg, "clips_folder"); } }
        void LoadClips303(Action done)
        {
            if (clips303 != null && (DateTime.UtcNow - clipsAt303).TotalSeconds < 60) { done(); return; } string dir = ClipsDir303, vid = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos); if (SelfTest) { clips303 = clipsTest303 == null ? new List<Fight303.Clip>() : Fight303.Scan(dir, vid, videoExt); clipsAt303 = DateTime.UtcNow; done(); return; }
            if (clipsBusy303) return; clipsBusy303 = true; ThreadPool.QueueUserWorkItem(_ => { List<Fight303.Clip> l = null; try { l = Fight303.Scan(dir, vid, videoExt); } catch (Exception ex) { HookError("recordings", ex); } Dispatcher.BeginInvoke(new Action(() => { clipsBusy303 = false; if (dir != ClipsDir303) return; clips303 = l ?? new List<Fight303.Clip>(); clipsAt303 = DateTime.UtcNow; done(); })); });
        }
        void PickClips303()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "The folder your recorder saves to. Timestream looks at names and dates in it, nothing else.", SelectedPath = ClipsDir303 != "" ? ClipsDir303 : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return; if (!Fight303.ClipOk(d.SelectedPath + "\\", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))) { SetLiveNote("That folder belongs to a game or launcher. Pick the one your recorder saves to.", P.Orange); return; } SetClips303(d.SelectedPath);
            }
        }
        void SetClips303(string dir) { if (SelfTest) return; if (dir == "") cfg.Remove("clips_folder"); else cfg["clips_folder"] = dir; clips303 = null; try { WriteCfg(); } catch (Exception ex) { HookError("recordings folder", ex); } RenderLive(); }
        // a clicked time in your notes: the recording that has it, when you attached none yourself
        Fight303.Clip ClipAt303(string id, double sec, out double at) { at = double.NaN; var g = OwnGame206(id); if (g == null || clips303 == null) return null; foreach (var c in Fight303.Of(clips303, g.T, g.Dur)) { at = Fight303.In(c, g.T, g.Dur, sec); if (!double.IsNaN(at) && File.Exists(c.Path)) return c; } return null; }
        FrameworkElement Clips303(string id, You206.Game g)
        {
            if (!(g.T > 0) || !(g.Dur >= 60)) return null; var s = new StackPanel { Tag = "review:full:clips" };
            s.Children.Add(Head206T("SAVED REPLAY", "the game keeps its replays for the season only; a recording of one stays yours")); s.Children.Add(VideoLine(id));
            string att = VideoOf(id); if (att != "" && File.Exists(att)) { var fr = U.Button("Play from the player's time", () => { View303 v; double x = views303.TryGetValue(id, out v) && !double.IsNaN(v.At) ? v.At : 0; if (!SelfTest) OpenReplayPlayer(id, att, (int)(x + VideoStart303(id, att))); }); fr.HorizontalAlignment = HorizontalAlignment.Left; fr.ToolTip = "Starts where the player above stands. Is it off? Open the video and press Game starts here once."; s.Children.Add(fr); }
            if (ClipsDir303 == "") { var r = U.Wrap(); r.Margin = new Thickness(0, 12, 0, 0); var b = U.Button("Link my recordings", PickClips303); b.Tag = "clips303:pick"; b.Margin = new Thickness(0, 0, 8, 0); r.Children.Add(b); var n = U.T("Do you record your games? Pick the folder once: each game then shows its recordings.", 12, P.Dim); n.VerticalAlignment = VerticalAlignment.Center; n.TextWrapping = TextWrapping.Wrap; r.Children.Add(n); s.Children.Add(r); return s; }
            s.Children.Add(Head206T("YOUR RECORDINGS", "found by their date and time, so the times are about right")); var list = new StackPanel(); s.Children.Add(list); list.Children.Add(Line206("Looking…", 12.5, P.Dim)); LoadClips303(() =>
            {
                list.Children.Clear(); var l = Fight303.Of(clips303, g.T, g.Dur); if (l.Count == 0) list.Children.Add(Line206("None from this game.", 12.5, P.Dim));
                foreach (var c0 in l)
                {
                    var c = c0; double a = g.T - g.Dur; bool known = !double.IsNaN(c.From); string when = !known ? "saved at about " + Clk206(Math.Max(0, Math.Min(g.Dur, c.To - a))) : c.From <= a + 20 && c.To >= g.T - 20 ? "the whole game" : "about " + Clk206(Math.Max(0, c.From - a)) + " to " + Clk206(Math.Min(g.Dur, c.To - a)); var r = U.Wrap(); r.Margin = new Thickness(0, 4, 0, 0); r.Tag = "clips303:row";
                    var p = U.Button("▶ Play", () => { if (!SelfTest) OpenReplayPlayer(id, c.Path, known ? (int)Math.Max(0, a - c.From) : 0); }); p.Margin = new Thickness(0, 0, 8, 0); r.Children.Add(p); if (known) { var h = U.Button("From the player's time", () => { View303 v; double x = Fight303.In(c, g.T, g.Dur, views303.TryGetValue(id, out v) && !double.IsNaN(v.At) ? v.At : 0); if (double.IsNaN(x)) { SetLiveNote("That moment isn't in this recording.", P.Orange); return; } if (!SelfTest) OpenReplayPlayer(id, c.Path, (int)x); }); h.ToolTip = "Starts where the player above stands"; h.Margin = new Thickness(0, 0, 8, 0); r.Children.Add(h); }
                    string nm = Path.GetFileName(c.Path); var t = U.T((nm.Length > 48 ? nm.Substring(0, 47) + "…" : nm) + " · " + when, 12.5, P.Text); t.VerticalAlignment = VerticalAlignment.Center; t.ToolTip = c.Path; r.Children.Add(t); list.Children.Add(r);
                }
            });
            var f = U.Wrap(); f.Margin = new Thickness(0, 6, 0, 0); var ft = U.T("Folder: " + ClipsDir303, 11.5, P.Dim2); ft.VerticalAlignment = VerticalAlignment.Center; ft.Margin = new Thickness(0, 0, 6, 0); f.Children.Add(ft); f.Children.Add(U.Button("Change", PickClips303)); var off = U.Button("Stop", () => SetClips303("")); off.ToolTip = "Forget the folder"; f.Children.Add(off); s.Children.Add(f); return s;
        }

        // ------------------------------------------------------------ self-test
        void Fight303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); }; Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<double, int, int, int, object> kill = (t, side, by, of) => L206(t, side, by, of, by < 0 ? "" : new[] { "1036", "1047", "1048", "1050" }[by], new[] { "1036", "1047", "1048", "1050" }[of]);
            var lob = L206(M206("s", 1, "me", 1, "h", L206("1036")), M206("s", 1, "me", 0, "h", L206("1047")), M206("s", 0, "me", 0, "h", L206("1048")), M206("s", 0, "me", 0, "h", L206("1050"))); Func<int[], object[]> fts = w => w.Select((x, i) => (object)M206("s", 20.0 + i * 60, "e", 30.0 + i * 60, "w", x, "us", x == 1 ? 2 : 0, "th", x == 0 ? 2 : 0)).ToArray();
            step("3.0.3 fight player: who is up at each second, back early when seen again or when a round starts, never fewer than none", () =>
            {
                var raw = M206("lob", lob, "kl", L206(kill(100, 1, 0, 2), kill(101, -1, 2, 1), kill(106, 1, 0, 3), kill(107, -1, 2, 0), kill(200, -1, -1, 0)), "rounds", L206(M206("at", 0.0), M206("at", 204.0))); var m = Fight303.Men(raw); Func<double, string> up = t => string.Join("-", Fight303.Alive(m, t));
                eq("before", up(99), "2-2"); eq("one down", up(100.5), "2-1"); eq("a kill 1 s after death is a trade", up(102), "1-1"); eq("seen killing: alive", up(107), "0-1"); eq("back after ten", up(118), "2-2"); eq("new round", up(204), "2-2"); eq("nobody known got it", up(201), "1-2"); eq("hero", m[2].HeroAt(5) + m[0].HeroAt(500), "10481036"); eq("empty", Fight303.Men(null).Count, 0); eq("seconds left", m[1].Down(105), 6);
            });
            step("3.0.3 turning point: the last time the winner was furthest behind; none when they never were, or when the fights don't show it", () =>
            {
                Func<bool?, int[], string> t = (won, w) => { var r = Fight303.TurnOf(Match206.Fights(M206("lob", lob, "ft", fts(w))), won); return r == null ? "-" : r.F == null ? "never" : r.N + " " + r.WonBefore + "/" + r.Before + " " + r.WonAfter + "/" + r.After; };
                eq("won", t(true, new[] { 0, 0, 1, 1, 1 }), "3 0/2 3/3"); eq("lost", t(false, new[] { 1, 1, 0, 0, 0 }), "3 2/2 0/3"); eq("even fights are skipped but counted", t(true, new[] { 0, -1, 0, 1, 1, 1 }), "4 0/2 3/3"); eq("the last low", t(true, new[] { 0, 1, 0, 1, 1 }), "4 1/3 2/2"); eq("ahead all along", t(true, new[] { 1, 1, 0, 1 }), "never"); eq("not in the fights", t(true, new[] { 0, 0, 0, 1 }), "-"); eq("no result", t(null, new[] { 0, 0, 1, 1, 1 }), "-"); eq("few", t(true, new[] { 0, 1, 1 }), "-");
            });
            step("3.0.3 players: quiet parts are jumped over, key moments follow each other and end", () =>
            {
                var f = Match206.Fights(M206("lob", lob, "ft", fts(new[] { 1, 0 }))); eq("in a fight", Fight303.Next(25, f, 200, true), 25); eq("quiet", Fight303.Next(40, f, 200, true), 75); eq("just before", Fight303.Next(76, f, 200, true), 76); eq("after the last", Fight303.Next(100, f, 200, true), 200); eq("off", Fight303.Next(40, f, 200, false), 40);
                var tour = new[] { 50.0, 61, 199 }.Select(x => new KeyValuePair<double, string>(x, "x")).ToList(); int i = 0; eq("still the first", Fight303.TourStep(53, tour, 200, ref i) + "/" + i, "53/0"); eq("no way back", Fight303.TourStep(54, tour, 200, ref i) + "/" + i, "54/1"); eq("on", Fight303.TourStep(65, tour, 200, ref i) + "/" + i, "191/2"); Fight303.TourStep(199.96, tour, 200, ref i); eq("done at the end of the match", i, 3);
            });
            step("3.0.3 fight player: draws at every moment, wide, narrow and full, and every button and key works", () =>
            {
                bool kn = narrow; var kd = deck303; try
                {
                    var kl = new List<object>(); foreach (double t in new[] { 20.0, 80, 140, 200 }) { kl.Add(kill(t, 1, 0, 2)); kl.Add(kill(t + 4, -1, 3, 0)); } var raw = M206("lob", lob, "kl", kl.ToArray(), "ft", fts(new[] { 0, 0, 1, 1 }), "uc", L206(L206(5, 10), L206(60, 100)), "seen", M206("from", 0, "to", 300, "gap", 0, "kills", 8, "of", 8), "name", "timestream-collector", "dur", 300, "hero", "1036", "t", 1797000000, "out", "win");
                    raw["evs"] = L206(M206("a", 24.0, "t", "death", "h", "1050"), M206("a", 84.0, "t", "death", "h", "1050"), M206("a", 20.0, "t", "fight", "e", 30.0, "w", 0, "f", 0, "g", 2, "o", -1), M206("a", 80.0, "t", "fight", "e", 90.0, "w", 0, "f", 0, "g", 2, "o", -1)); var g = You206.From("fp", raw, h => "Duelist", HeroNameOf); if (g == null) throw new Exception("no game");
                    foreach (int mode in new[] { 0, 1, 2 }) { narrow = mode == 1; views303["fp"] = new View303(); for (double t = 0; t <= 300; t += 41) { views303["fp"].At = t; var e = Fights303("fp", g, mode == 2); if (e == null) throw new Exception("no player"); e.Measure(new Size(mode == 1 ? 700 : 1200, 2000)); e.Arrange(new Rect(0, 0, mode == 1 ? 700 : 1200, 2000)); if (all(e).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("NaN"))) throw new Exception("NaN"); eq("players", all(e).OfType<Border>().Count(x => Equals(x.Tag, "fight303:man")), 4); if (mode == 2 && all(e).OfType<Border>().Any(x => Equals(x.Tag, "view303:full"))) throw new Exception("full screen inside full screen"); } }
                    narrow = false; var v = views303["fp"] = new View303 { Speed = 8 }; var el = (FrameworkElement)Fights303("fp", g, false); var d = deckMade303; var w = new Window { Left = -32000, Top = -32000, Width = 1300, Height = 900, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Content = el }; try
                    {
                        w.Show(); w.UpdateLayout(); Action<string> press = tag => { var b = all(el).OfType<Border>().First(x => Equals(x.Tag, "view303:" + tag)); foreach (var ev in new[] { UIElement.MouseLeftButtonDownEvent, UIElement.MouseLeftButtonUpEvent }) b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ev }); }; Action<int> wait = ms => { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); };
                        press("play"); wait(500); if (!(v.At > 1 && v.At < 12)) throw new Exception("play went to " + v.At); press("play"); double a1 = v.At; wait(200); eq("paused", v.At, a1); d.Go(100); press("f30"); press("b5"); eq("steps", v.At, 125); press("prev"); eq("fight before", v.At, 76); d.Press(Key.Right, true); eq("shift + right", v.At, 136); d.Press(Key.Left, false); eq("left", v.At, 131); eq("other keys stay free", d.Press(Key.A, false), false);
                        press("skip"); eq("skip on", v.Skip, true); press("skip"); eq("skip off again", v.Skip, false); d.Go(0); press("death"); eq("death", v.At, 16); if (d.Tour.Count == 0) throw new Exception("no key moments"); press("tour"); eq("tour", d.On + "/" + d.TourAt + "/" + d.Cap.Visibility, "True/0/Visible"); d.Press(Key.Space, false); eq("space stops it", d.On, false); d.Go(50); eq("your own time ends the tour", d.TourAt + "/" + d.Cap.Visibility, "-1/Collapsed"); d.Go(82); eq("up", all(el).OfType<TextBlock>().First(x => Equals(x.Tag, "fight303:alive")).Text, "2 v 1"); press("play"); wait(100); var fw = Full303(d, () => Fights303("fp", g, true)); wait(200); eq("the page stops", d.On, false); var fd = deckMade303; if (fd == d || !fd.Host.IsVisible) throw new Exception("no full screen"); eq("same time", fd.V == v, true); fd.Go(130); fd.Press(Key.Space, false); wait(150); eq("plays there", fd.On && v.At > 130, true); fd.Press(Key.F11, false); wait(100); eq("F11 closes it", fw.IsLoaded + "/" + fd.On + "/" + (deck303 == d), "False/False/True"); eq("the page is at the same time", all(el).OfType<TextBlock>().First(x => Equals(x.Tag, "view303:clock")).Text.StartsWith(Clk206(v.At)), true); press("play"); w.Close(); wait(100); eq("closed", d.On, false);
                    }
                    finally { w.Close(); }
                    double at; string tt = TurnText303(g, out at); eq("turn", at + " " + tt.Contains("Your team won 0 of the 2 fights before it, and 2 of the 2 from there on."), "140 True"); var card = Turn303("fp", g); if (card == null || !all(card).OfType<Border>().Any(x => Equals(x.Tag, "turn303:watch"))) throw new Exception("no way to watch it"); raw["seen"] = M206("from", 0, "to", 300, "gap", 0, "kills", 4, "of", 10); eq("half watched says nothing", TurnText303(g, out at), "");
                }
                finally { narrow = kn; deck303 = kd; views303.Remove("fp"); }
            });
            step("3.0.3 your recordings: found by their time, only in the folder you picked, never in a game's folder", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-clips-" + Guid.NewGuid().ToString("N")); var kc = clips303; var kt = clipsTest303; Directory.CreateDirectory(Path.Combine(dir, "Epic Games")); Directory.CreateDirectory(Path.Combine(dir, "sub")); try
                {
                    var end = DateTime.UtcNow.AddDays(-1); double T = Fight303.Unix(end); Action<string, double, double> put = (n, a, b) => { string f = Path.Combine(dir, n); File.WriteAllText(f, "x"); File.SetCreationTimeUtc(f, end.AddSeconds(a)); File.SetLastWriteTimeUtc(f, end.AddSeconds(b)); };
                    put("whole.mp4", -640, 20); put(@"sub\clip.mkv", -300, -299); put("late.mp4", 60, 61); put("other.mp4", -9000, -8000); put("note.txt", -300, -200); put(@"Epic Games\x.mp4", -300, -200); var l = Fight303.Scan(dir, "", videoExt); eq("listed", string.Join(",", l.Select(c => Path.GetFileName(c.Path)).OrderBy(x => x)), "clip.mkv,late.mp4,other.mp4,whole.mp4"); var of = Fight303.Of(l, T, 600); eq("of this game", string.Join(",", of.Select(c => Path.GetFileName(c.Path))), "clip.mkv,whole.mp4,late.mp4");
                    var wh = of.First(c => c.Path.EndsWith("whole.mp4")); eq("4:00 is in it at", Math.Round(Fight303.In(wh, T, 600, 240)), 280); eq("no start, no place", double.IsNaN(Fight303.In(of[0], T, 600, 240)), true); eq("other game", Fight303.Of(l, T + 9000, 600).Count, 0); eq("no folder", Fight303.Scan(Path.Combine(dir, "none"), "", videoExt).Count, 0);
                    foreach (var p in new[] { @"D:\Me\Videos\Marvel Rivals\x.mp4|True", @"D:\Marvel Rivals\x.mp4|False", @"D:\Me\Videos\steamapps\x.mp4|False", @"C:\Program Files\x.mp4|False", @"E:\Clips\x.mp4|True" }) eq(p, Fight303.ClipOk(p.Split('|')[0], @"D:\Me\Videos"), p.Split('|')[1]);
                    clipsTest303 = dir; clips303 = null; var g = new You206.Game { Id = "cl", T = T, Dur = 600 }; var card = Clips303("cl", g); eq("rows", all(card).OfType<WrapPanel>().Count(x => Equals(x.Tag, "clips303:row")), 3); if (!all(card).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("the whole game"))) throw new Exception("the whole game isn't called that"); clipsTest303 = ""; clips303 = null; if (!all(Clips303("cl", g)).OfType<Border>().Any(x => Equals(x.Tag, "clips303:pick"))) throw new Exception("no way to pick the folder");
                }
                finally { clips303 = kc; clipsTest303 = kt; try { Directory.Delete(dir, true); } catch { } }
            });
            step("3.0.3 recorder: a playable video of one window, and the file is closed at the end", () =>
            {
                if (!Rec303.Supported) return; string f = Path.Combine(Path.GetTempPath(), "ts-rec-" + Guid.NewGuid().ToString("N") + ".mp4.part"); try
                {
                    var r = new Rec303(); r.Start(new System.Windows.Interop.WindowInteropHelper(this).Handle, f, 30); Thread.Sleep(2500); r.Stop(); if (!r.Wait(10000)) throw new Exception("it didn't stop"); if (r.Error != null) throw new Exception(r.Error);
                    var b = File.ReadAllBytes(f); string s = System.Text.Encoding.ASCII.GetString(b); if (!s.Contains("ftyp") || !s.Contains("moov") || r.Shown < 20) throw new Exception("not a whole video: " + b.Length + " bytes, " + r.Shown + " pictures");
                }
                finally { try { File.Delete(f); } catch { } }
            });
            step("3.0.3 save a replay: the next finished recording goes to the game you pressed it on", () =>
            {
                Func<string, double, double, Fight303.Clip> C = (n, a, b) => new Fight303.Clip { Path = n, From = a, To = b }; double F = 10000; var none = new string[0];
                Func<double, string[], Fight303.Clip[], string> pick = (now, used, l) => { var r = KeepPick303(l, F, now, used); return r == null ? "-" : r.Path; };
                eq("the first finished one", pick(F + 2000, none, new[] { C("old", F - 5000, F - 4000), C("short", F + 10, F + 40), C("second", F + 900, F + 1700), C("first", F + 30, F + 800), C("one go", double.NaN, F + 100) }), "first");
                eq("still being written", pick(F + 810, none, new[] { C("first", F + 30, F + 800) }), "-"); eq("started just before the button", pick(F + 900, none, new[] { C("early", F - 60, F + 700) }), "early"); eq("one another game has", pick(F + 900, new[] { "first" }, new[] { C("first", F + 30, F + 800) }), "-");
                string vids = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos); eq("NVIDIA's folder", ReplayVideoRefused(Path.Combine(vids, "Marvel Rivals", "no such file.mp4")), "That file isn't there any more."); eq("the game's folder", ReplayVideoRefused(@"D:\Marvel Rivals\x.mp4").StartsWith("That folder belongs"), true);
                string id = "keep303", f = Path.Combine(Path.GetTempPath(), "ts-keep-" + Guid.NewGuid().ToString("N") + ".mp4"); object ki = J.G(cfg, "keep_id"), kf = J.G(cfg, "keep_from"); File.WriteAllText(f, "x"); try
                {
                    ReplaySaved[id] = new Dictionary<string, object> { { "t", UnixNow() }, { "hero", "" }, { "marks", new object[0] } }; SetKeep303(""); Func<string, int> tags = t => all((FrameworkElement)VideoLine(id)).OfType<FrameworkElement>().Count(x => Equals(x.Tag, t));
                    eq("button", tags("replay:keep") + " " + tags("replay:keeping"), "1 0"); StartKeep303(id); eq("waiting", KeepFor303 + " " + tags("replay:keep") + " " + tags("replay:keeping"), id + " 0 1"); TakeKeep303(id, f); eq("attached", VideoOf(id) + "|" + KeepFor303, f + "|");
                    ((Dictionary<string, object>)ReplaySaved[id])["videoStart"] = 42.5; eq("starts at", VideoStart303(id, f) + " " + VideoStart303(id, "other"), "42.5 0"); string why; AttachVideo(id, f, out why); eq("a new video starts at 0", VideoStart303(id, f), 0.0);
                    foreach (var q in new[] { "Marvel Rivals  |UnrealWindow|True", "MarvelRivals|CabinetWClass|False", "Marvel Rivals|Chrome_WidgetWin_1|False", "Marvel Rivals tier list|UnrealWindow|False", "||False" }) { var z = q.Split('|'); eq("game window " + q, RecWindow303(z[0], z[1]), z[2]); }
                    eq("when", RecDue303(5, false, false) + "|" + RecDue303(5, true, false) + "|" + RecDue303(5, true, true) + "|" + RecDue303(recWait303 + 1, true, false) + "|" + RecDue303(double.NaN, true, false), "wait|record|||"); eq("name", RecName303(new DateTime(2026, 12, 26, 9, 5, 0), "Elsa Bloodstone", "K'un-Lun: Heart?"), "2026-12-26 09-05 Elsa Bloodstone K'un-Lun Heart");
                    eq("sizes", string.Join(" ", Rec303.SizeFor(1681, 1050)) + " " + string.Join(" ", Rec303.SizeFor(2560, 1440)) + " " + string.Join(" ", Rec303.SizeFor(3440, 1440)), "1680 1050 1920 1080 2580 1080");
                    cfg["keep_id"] = id; cfg["keep_from"] = UnixNow() - keepWait303 - 1; eq("gives up", KeepFor303, "");
                }
                finally { ReplaySaved.Remove(id); if (ki == null) cfg.Remove("keep_id"); else cfg["keep_id"] = ki; if (kf == null) cfg.Remove("keep_from"); else cfg["keep_from"] = kf; SaveReplays(); try { File.Delete(f); } catch { } }
            });
        }
    }
}
