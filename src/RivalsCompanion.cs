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
    // ------------------------------------------------------------------ main window
    public partial class MainWindow : Window
    {
        public const string AppVer = "3.5.2";                 // release.py bumps this
        public const string UpdateRepo = "imadothisforeverfr-sketch/timestream";                   // GitHub "owner/repo" that publishes releases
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
            U.Calm = true;   // 2.1: one look; the classic one is gone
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
            ToTrayAtStart206(); if (J.S(state, "max") == "True" && !(TrayStart206 && !SelfTest)) Loaded += (s0, e0) => WindowState = WindowState.Maximized;
            Background = P.Bg; Foreground = P.Text; FontFamily = P.Body;
            Topmost = topmost;
            UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            LoadStyles();
            LoadData(); WriteOverlay206();
            BuildShell();
            if (!string.IsNullOrEmpty(startPage)) page = startPage;
            Show(page);
            TakeDrops206();   // 2.1: drop replay files or a folder on the window
            Loaded += (s0, e0) => ScanReplays206();   // 2.0.6: replay files left in the imports folder
            Loaded += (s0, e0) => StartAuto206();   // 2.0.6: the collector starts with the game, replay files are picked up (Auto206.cs)
            Loaded += (s0, e0) => StartIngestIfOn();   // v1.7 stub (src\Ingest17.cs): only with "external_ingest": true in config.json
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
            Closing += (s, e) => { SaveState(); try { QuitRec303(); } catch { } StopMatchAuto(); if (ingest != null) { ingest.Dispose(); ingest = null; } try { UnregisterHotKey(new WindowInteropHelper(this).Handle, HOTKEY_ID); } catch { } };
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
                ut.Tick += (s1, e1) => { ut.Interval = TimeSpan.FromHours(3.1); MaybeCheckForUpdate(); };
                ut.Start();
                if (!(J.G(cfg, "setup_done") is bool && (bool)J.G(cfg, "setup_done"))) Dispatcher.BeginInvoke(new Action(() => ShowSetup(true)), DispatcherPriority.ApplicationIdle);
                else if (SetupSeen() < SetupVersion) Dispatcher.BeginInvoke(new Action(ShowUpgradeSetup), DispatcherPriority.ApplicationIdle);
                else if (TrayStart206) StartRefreshTimer();   // started with Windows: nothing pops up, What's new waits for a normal start
                else { StartRefreshTimer(); Dispatcher.BeginInvoke(new Action(MaybeWhatsNew), DispatcherPriority.ApplicationIdle); }
                StartMatchAuto(); StartImport303();   // one asked for before a restart (installing moves the app)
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
            // WM_ACTIVATEAPP, leaving: another program (the game) has the mouse now. Done after Windows has finished switching.
            if (msg == 0x001C && w == IntPtr.Zero && !SelfTest) { Dispatcher.BeginInvoke(new Action(LeftApp303)); return IntPtr.Zero; }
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
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='2' Background='#33FFFFFF' Margin='3,2,1,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ToolTip'><Setter Property='Background' Value='#15181C'/><Setter Property='Foreground' Value='#F3F4F6'/><Setter Property='BorderBrush' Value='#33373E'/></Style>
</ResourceDictionary>";
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(x));
            // dropdowns in the app's own colors, in pop-ups too
            const string drop = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='#F3F4F6'/><Setter Property='Background' Value='#15181C'/><Setter Property='BorderBrush' Value='#33373E'/><Setter Property='Padding' Value='9,4,8,4'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
      <ToggleButton x:Name='tb' Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'>
        <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='bd' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='7'><TextBlock Text='▾' FontSize='11' Foreground='#A0A4AE' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,9,0'/></Border>
          <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='#202328'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
      </ToggleButton>
      <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='Left'/>
      <FrameworkElement Width='22' HorizontalAlignment='Right'/>
      <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Bottom' VerticalOffset='2' Focusable='False' IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}}'>
        <Border Background='#15181C' BorderBrush='#33373E' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>
          <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><ScrollViewer.Resources><Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='2' Background='#33FFFFFF' Margin='3,2,1,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style></ScrollViewer.Resources><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
        </Border></Popup></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='tb' Property='BorderBrush' Value='#7C818B'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='#F3F4F6'/><Setter Property='Padding' Value='10,5,10,5'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='b' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter Property='Foreground' Value='#E9BE62'/></Trigger><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#202328'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
            (Application.Current != null ? Application.Current.Resources : Resources).MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(drop));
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
            if (!SelfTest) try { AdoptTypedGames(J.A(J.G(D, "player"), "recent")); } catch (Exception ex) { HookError("typed games", ex); }   // 2.1 (Matches.cs)
            if (!SelfTest) try { KeepWithGame303(); } catch (Exception ex) { HookError("tags with their game", ex); }   // 3.0.3 (Own303.cs)
            ScheduleSkinReminders();   // HomePage.cs: tray notice for your heroes' skins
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
            var mark = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Background = P.Hot, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = name.Length > 0 && char.IsLetter(name[0]) ? name.Substring(0, 1) : "T", FontFamily = P.Head, FontWeight = FontWeights.Bold, FontSize = 14, Foreground = P.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var logo = U.Row(mark, narrow ? null : U.T(AppName(), 15, P.Text, FontWeights.SemiBold, true), narrow || !Beta ? null : BetaChip303());
            if (logo.Children.Count > 1) U.Kid<FrameworkElement>(logo, 1, k => k.Margin = new Thickness(10, 0, 0, 0));
            logo.Margin = new Thickness(16, 11, 16, 8); logo.VerticalAlignment = VerticalAlignment.Top;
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
            var sbox = new Grid { Width = compactBar ? 160 : 230, Height = 32, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            sbox.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1) });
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
            var toolsBox = new Border { Child = tools, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(toolsBox);
            Func<string, string, string, Action, Border> tool = (glyph, label, tip, act) =>
            {
                var ic = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = P.Text, VerticalAlignment = VerticalAlignment.Center };
                var row = U.Row(ic);
                if (!compactBar && label != "") { var lt = U.T(label, 12, P.Dim, FontWeights.SemiBold); lt.Margin = new Thickness(7, 0, 0, 0); lt.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(lt); }
                var b = new Border { Child = row, Padding = new Thickness(9, 6, 9, 6), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
                b.MouseEnter += (s, e) => b.Background = P.B("#FFFFFF", 0.08); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                U.Click(b, act);
                tools.Children.Add(b);
                return b;
            };
            tool("\uE72C", "UPDATE", "Update everything now: your games, win and pick rates, the tier list and the hero guides. Most of it happens by itself. Right-click: how old everything is (F5 updates too)", UpdateEverything206).MouseRightButtonUp += (s, e) => { e.Handled = true; ShowUpdates(); };
            // one PLAYER menu instead of four buttons: change player, plus the profile links that apply
            Border who = null;
            who = tool("\uE77B", "Player ▾", "Change player (UID) and rank goal", () =>
            {
                var items = new List<object> { "Change player, rank goal and permissions…", (Action)(() => ShowSetup(false)) };
                if (J.S(cfg, "player_id") != "")
                {
                }
                if (J.S(cfg, "tracker_url") != "") { items.Add("My profile on Tracker.gg ↗"); items.Add((Action)(() => Open(J.S(cfg, "tracker_url")))); }
                ShowMenu(who, items.ToArray());
            });
            if (TabNotesOn) tool("\uE70F", "NOTE", "Notes about this tab (only on this PC): what to fix or improve here", ShowTabNotes);
            tool("\uE715", "", "Feedback: report a bug, wrong hero info, or send an idea", ShowFeedback);
            tool("\uE713", "", "Settings: hotkey, text size (also Ctrl + / Ctrl −), refresh, pool rules, updates, Start menu", ShowSettings);
            tool("\uE897", "", "Guide, maps and patch notes", () => Show(LastInGroup("help")));
            Border pin = null;
            pin = tool(topmost ? "\uE841" : "\uE718", "", topmost ? "Pinned on top of other windows: click to unpin" : "Pin Timestream on top of other windows", () =>
            {
                topmost = !topmost; Topmost = topmost;
                var ic = (TextBlock)((StackPanel)pin.Child).Children[0];
                ic.Text = topmost ? "\uE841" : "\uE718"; ic.Foreground = topmost ? (Brush)P.Yellow : P.Text;
                pin.ToolTip = topmost ? "Pinned on top of other windows: click to unpin" : "Pin Timestream on top of other windows";
            });
            if (topmost) ((TextBlock)((StackPanel)pin.Child).Children[0]).Foreground = P.Yellow;
            var play = U.Button(compactBar ? "▶ Play" : "▶  Play Rivals", LaunchGame, true);
            play.Margin = new Thickness(12, 0, 2, 0); play.ToolTip = "Start Marvel Rivals through Steam";
            right.Children.Add(play);
            outer.Children.Add(bar);

            // accent line
            var lineB = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = P.B("#FFFFFF", 0.07), Margin = new Thickness(0, 0, 0, 0) };
            outer.Children.Add(lineB);

            content = new Grid { Margin = new Thickness(9, 6, 9, 2) };
            content.PreviewMouseLeftButtonDown += OnCountersDoubleClick;
            zoom = new ScaleTransform(scale, scale);
            content.LayoutTransform = zoom;
            Grid.SetRow(content, 1);
            outer.Children.Add(content);

            var status = new DockPanel { Margin = new Thickness(16, 4, 16, 6) };
            progFill = new Border { Background = P.Hot, CornerRadius = new CornerRadius(2), RenderTransform = new ScaleTransform(progShown, 1) };
            progTrack = new Border { Height = 3, Background = P.Line, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 0, 5), Child = progFill,
                Visibility = updater != null && !updater.HasExited ? Visibility.Visible : Visibility.Collapsed };
            DockPanel.SetDock(progTrack, Dock.Top); status.Children.Add(progTrack);
            statusRight = U.T("", 12, P.Dim); DockPanel.SetDock(statusRight, Dock.Right);
            statusLeft = U.T("", 12, P.Dim);
            statusLeft.TextWrapping = TextWrapping.NoWrap; statusLeft.TextTrimming = TextTrimming.CharacterEllipsis;   // one line on narrow windows (1440 wide wrapped to 3)
            var ver = U.T("What's new in " + VerText, 12, P.Yellow, FontWeights.SemiBold); ver.Cursor = Cursors.Hand; ver.Margin = new Thickness(14, 0, 0, 0); ver.ToolTip = "Patch notes";
            ver.MouseLeftButtonUp += (s0, e0) => Show("notes"); ver.MouseEnter += (s0, e0) => ver.Foreground = P.Text; ver.MouseLeave += (s0, e0) => ver.Foreground = P.Yellow;
            DockPanel.SetDock(ver, Dock.Right);
            status.Children.Add(ver); status.Children.Add(statusRight); status.Children.Add(statusLeft);
            Grid.SetRow(status, 2);
            outer.Children.Add(status);
            Content = outer; shell = outer; updateToast = null; firstCard = null;
            if (pendingUpdate != null) ShowUpdateToast(); if (!SelfTest) HotNotice303();   // Hot303.cs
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
            { "home", "Your last game, your form, skins and the season" }, { "heroes", "Every hero: combos, abilities, how to play and how to beat them" },
            { "matches", "Every saved game with its full match page, and the tools to add one" },
            { "mystats", "Your play over all your games: overview, stats, hero pool, proficiency" }, { "herotab", "Every hero: kit, counters, counter pick and the tier list" },
            { "plan", "Your road to the next rank, and what to fix first" }, { "sens", "Your sensitivity per hero" },
            { "match", "Your saved games" }, { "help", "Guide, maps and patch notes" } };

        void BuildNav()
        {
            nav.Children.Clear();
            // 1.4.2: BACK first in the tab row (Alt+Left / mouse back button); greyed when there is nowhere to go back to
            {
                bool can = backStack.Count > 0;
                var bt = new TextBlock { Text = "\uE72B", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = can ? P.Text : P.Dim2, VerticalAlignment = VerticalAlignment.Center };
                var bb = U.Slant(bt, Brushes.Transparent, new Thickness(10, 8, 10, 8), 0);
                bb.Margin = new Thickness(1, 2, 6, 2); bb.MinHeight = 32;
                bb.ToolTip = can ? "Back to " + PageName(backStack[backStack.Count - 1].Page) + "  (Alt+Left or the mouse's back button)" : "Nothing to go back to yet  (Alt+Left)";
                System.Windows.Automation.AutomationProperties.SetName(bb, "Back");
                MakeKeyButton(bb, GoBack);
                U.Click(bb, GoBack);
                nav.Children.Add(bb);
            }
            // COUNTERS = Who Counters Me + Counter Pick, STATS = Stats + Proficiency (one tab each, a switch on the page; 2026-12-12)
            var tabs = new[] { new[] { "home", "Home" }, new[] { "matches", "Matches" }, new[] { "mystats", "You" }, new[] { "herotab", "Heroes" }, new[] { "plan", "Ranked" } };   // 2.1: five tabs (docs/OVERHAUL_PLAN.md); the guide is the ? button
            foreach (var t in tabs)
            {
                if (t[0] == "sens") continue;   // 1.6.1 (user): the SENS tab is gone; sens is on each hero
                bool on = t[0] == page || TabGroupOf(page) == t[0];
                var idle = P.B("#A5A9B2");   // idle tabs readable (was the dim grey), the active one filled and glowing
                var tb = U.T(t[1], 13, on ? P.Text : idle, FontWeights.SemiBold, true);
                // 1.4.2: bigger targets (36 px tall at least), keyboard (Tab / arrows, Enter or Space) and screen-reader names
                var b = U.Slant(tb, on ? P.B("#FFFFFF", 0.10) : Brushes.Transparent, narrow ? new Thickness(11, 6, 11, 7) : new Thickness(14, 6, 14, 7), 0);
                b.Margin = new Thickness(1, 2, 1, 2); b.MinHeight = 32;
                string help; if (TabHelp.TryGetValue(t[0], out help)) b.ToolTip = help;
                System.Windows.Automation.AutomationProperties.SetName(b, t[1] + (on ? " (current page)" : ""));
                System.Windows.Automation.AutomationProperties.SetHelpText(b, help ?? "");
                string key = t[0];
                U.Click(b, () => { youReturn = key == "mystats" && !OnYou; if (key == "mystats" && OnYou) YouJump("you"); else Show(TabGroups.ContainsKey(key) ? LastInGroup(key) : key); });
                MakeKeyButton(b, () => { youReturn = key == "mystats" && !OnYou; if (key == "mystats" && OnYou) YouJump("you"); else Show(TabGroups.ContainsKey(key) ? LastInGroup(key) : key); });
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
            if (p == "heroes") return "Heroes" + (Get(sel) != null ? " (" + Get(sel).Name + ")" : ""); foreach (var g in TabGroups) foreach (var x in g.Value) if (x[0] == p) return x[1];
            switch (p) { case "home": return "Home"; case "plan": return "Ranked"; }
            return p.ToUpperInvariant();
        }

        static readonly Dictionary<string, string[][]> TabGroups = new Dictionary<string, string[][]> {
            { "matches", new[] { new[] { "session", "This session" }, new[] { "match", "Games" }, new[] { "matchlog", "Read & saved" } } },
            { "mystats", new[] { new[] { "you", "Overview" }, new[] { "stats", "Stats" }, new[] { "pool", "Hero pool" }, new[] { "prof", "Proficiency" } } },
            { "herotab", new[] { new[] { "heroes", "Heroes" }, new[] { "counter", "Counter pick" }, new[] { "threats", "Who counters me" }, new[] { "meta", "Tier list" } } },
            { "help", new[] { new[] { "guide", "Guide" }, new[] { "maps", "Maps" }, new[] { "notes", "Patch notes" } } } };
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
                if (g != "mystats") bar.Children.Add(U.SubTab(t[1], on, () => Show(k), 13));   // CBI 6
            }
            if (g == "mystats") { youBar = bar; FillYouBar(); }
            var dp = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); dp.Children.Add(bar); dp.Children.Add(el);
            return dp;
        }

        void SetStatus(string right)
        {
            double mins = MinsSince(dataPath); string when = "Updated " + SinceText(mins);
            statusLeft.Inlines.Clear();
            statusLeft.Inlines.Add(new System.Windows.Documents.Run("● ") { Foreground = mins < 2880 ? P.Green : P.Orange });
            statusLeft.Inlines.Add(new System.Windows.Documents.Run(J.S(D, "season") + "  ·  " + when) { Foreground = P.Text });
            if (MatchStateText206 != "") statusLeft.Inlines.Add(new System.Windows.Documents.Run("  ·  " + MatchStateText206) { Foreground = liveStatus == "in_game" ? P.Green : P.Dim });
            if (!U.Calm && !narrow) statusLeft.Inlines.Add(new System.Windows.Documents.Run("   ·   Hero facts: marvelrivals.com · win rates: " + (HotOn303 ? "NetEase until " + Hot303.Until(J.N(J.G(D, "official"), "until")) + ", then " : "") + "rivalstracker.com, " + J.N(D, "metaMatches").ToString("N0", CultureInfo.InvariantCulture) + " ranked matches · art © Marvel / NetEase, cached for personal use") { Foreground = P.Dim2 });
            statusLeft.ToolTip = J.S(D, "season") + "  ·  " + when + " (" + At12(J.S(D, "built")) + ")\nHero facts: marvelrivals.com · win rates: " + (HotOn303 ? "NetEase until " + Hot303.Until(J.N(J.G(D, "official"), "until")) + ", then " : "") + "rivalstracker.com, " + J.N(D, "metaMatches").ToString("N0", CultureInfo.InvariantCulture) + " ranked matches\nart © Marvel / NetEase, cached for personal use";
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
            bool samePage = (page == p || (IsYou(p) && OnYou)) && content.Children.Count > 0;
            bool youStay = samePage && IsYou(p) && (page == p || YouVisible(p));   // 2.1: a click inside YOU only redraws; a link to another part jumps
            if (!samePage || (IsYou(p) && !youStay)) PushBack();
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
                case "match": el = GamesPage(); break;   // 2.1 (Matches.cs)
                case "session": el = SessionPage206(); break;   // 2.0.6 (Session206.cs)
                case "matchlog": el = MatchPage(); break;
                case "maps": el = MapsPage(); break;
                case "notes": el = NotesPage(); break;
                case "sens": el = HeroesPage(); p = "heroes"; page = "heroes"; break;   // 1.6.1: old links land on the hero
                case "you": case "stats": case "pool": case "prof": el = YouAll(); break;   // 2.1: one page (YouPage.cs)
                case "threats": el = ThreatsPage(); break;
                case "home": el = HomePage(); break;
                default: el = HeroesPage(); break;
            }
            if (!IsYou(p)) try { LinkCards(el, p); } catch (Exception ex) { HookError("LinkCards " + p, ex); }
            el = WithGroupSwitch(p, el);
            try { if (IsYou(p)) { double my; bool back = youReturn && scrollMem.TryGetValue(YouKey, out my); double yy = youStay ? sameY : back ? scrollMem[YouKey] : -1; bool own = scrollIntent; scrollIntent = false; youReturn = false; YouAfter(own || yy >= 0 ? "" : p, own ? -1 : yy); } else if (page == "counter") { shownKey = ScrollKey(page); scrollIntent = false; } else ScrollAfter(el, page, sameY); } catch (Exception ex) { HookError("scroll memory", ex); }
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
                m.Items.Add("Update everything", null, (s, e) => UpdateEverything206());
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
            if (PlayerKey303(e)) { e.Handled = true; return; }   // 3.0.3: Space, arrows and F11 for the player you clicked (Fight303.cs)
            // typing in a page's own box (a proficiency level, the paste box, points): digits, letters and Esc belong to that box
            if (Keyboard.FocusedElement is TextBox && !search.IsKeyboardFocused && !(ctrl && e.Key == Key.F) && e.Key != Key.F5 && !(ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add || e.Key == Key.OemMinus || e.Key == Key.Subtract))) return;
            if (ctrl && e.Key == Key.F) { FocusSearch(); e.Handled = true; }
            else if (e.Key == Key.F5 && ctrl) { ForceUpdate(); e.Handled = true; }   // 2.0.2: FORCE UPDATE, local only
            else if (e.Key == Key.F5) { UpdateEverything206(); e.Handled = true; }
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
            SetStatus(hotkeyOk ? "" : "Hotkey " + hotkeyText + " is taken by another program: pick another in Settings");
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

        // Mouse trouble when switching between the game and Timestream (a player's report, 2026-12-26). Coming up over the game
        // makes the window topmost; it has to stop being that, and the game has to get the focus back, or the game is on
        // screen without the mouse (no aiming, clicks land in Timestream). Only window handles are used, like Alt+Tab does.
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        IntPtr gameBack = IntPtr.Zero;   // the game window that was in front when Timestream came up over it

        public void BringUp()
        {
            var fg = GetForegroundWindow();
            if (IsGameTitle(WindowTitle(fg))) gameBack = fg; else if (!IsActive) gameBack = IntPtr.Zero;
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Topmost = true;
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
            FocusSearch();
            // Windows can refuse the focus (a screen read that ends while you play): don't stay on top of a game that kept the mouse
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            t.Tick += (s, e) => { t.Stop(); try { if (!SelfTest && IsVisible && IsGameTitle(WindowTitle(GetForegroundWindow()))) StepBehind303(GetForegroundWindow()); } catch (Exception ex) { HookError("bring up", ex); } };
            t.Start();
        }

        void HideToGame()
        {
            shownByHotkey = false;
            Topmost = topmost;
            var back = gameBack; gameBack = IntPtr.Zero;
            // focus first, hide second: Windows only lets the program in front hand the focus on
            if (back != IntPtr.Zero && IsActive && !SelfTest && IsWindow(back)) { if (IsIconic(back)) ShowWindowAsync(back, 9); SetForegroundWindow(back); }
            if (hotkeyOk) Hide(); else WindowState = WindowState.Minimized;
        }

        void LeftApp303()
        {
            try
            {
                if (IsActive || OwnedWindows.Cast<Window>().Any(x => x.IsActive)) return;   // already back
                gameBack = IntPtr.Zero;
                if (!IsVisible || WindowState == WindowState.Minimized) { Topmost = topmost; return; }
                if (topmost) return;   // the user pinned it on top
                bool dialog = OwnedWindows.Cast<Window>().Any(x => x.IsVisible);   // hiding under an open dialog would strand it
                if (shownByHotkey && !dialog && J.S(cfg, "hide_when_game_focused") != "False") { HideToGame(); return; }
                StepBehind303(GetForegroundWindow());
            }
            catch (Exception ex) { HookError("left the app", ex); }
        }

        // No longer topmost, and behind the window in front: switching topmost off alone leaves a window above every normal one.
        void StepBehind303(IntPtr front)
        {
            if (topmost) return;
            var all = new List<Window> { this }; all.AddRange(OwnedWindows.Cast<Window>().Where(x => x.IsVisible));
            if (!all.Any(x => x.Topmost)) return;
            foreach (var x in all) x.Topmost = false;
            if (front == IntPtr.Zero || !IsWindow(front) || (GetWindowLong(front, -20) & 0x8) != 0) return;   // in front is itself topmost: we are under it already
            foreach (var x in all) SetWindowPos(new WindowInteropHelper(x).Handle, front, 0, 0, 0, 0, 0x0213);   // no size, move, activate or owner change
        }

        void FocusSelfTests303(Action<string, Action> step)
        {
            step("3.5.1 a refresh says so when nothing saves your games", () =>
            {
                if (!NoSource303(false, false).Contains("collector is off") || NoSource303(true, false) != "" || NoSource303(false, true) != "") throw new Exception("wrong note");
                var keep = cfg.ToDictionary(k => k.Key, k => k.Value);
                try { cfg["external_ingest"] = false; cfg["match_auto"] = false; if (!RefreshResult(int.MaxValue).Contains("collector is off")) throw new Exception("off: " + RefreshResult(int.MaxValue)); cfg["external_ingest"] = true; if (RefreshResult(int.MaxValue).Contains("collector is off")) throw new Exception("on, but called off"); }
                finally { cfg.Clear(); foreach (var k in keep) cfg[k.Key] = k.Value; }
            });
            step("3.5.1 leaving for the game: no longer on top, and behind it", () =>
            {
                Func<Window> mk = () => new Window { Left = -32000, Top = -32000, Width = 200, Height = 100, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
                var game = mk(); bool was = Topmost, pin = topmost; IntPtr me = new WindowInteropHelper(this).Handle;
                Func<IntPtr, IntPtr, bool> above = (a, b) => { bool first = false, done = false; EnumWindows((h, l) => { if (h == a) { first = true; done = true; } else if (h == b) done = true; return !done; }, IntPtr.Zero); return first; };
                try
                {
                    game.Show(); var g = new WindowInteropHelper(game).Handle;
                    topmost = false; Topmost = true; if (!above(me, g)) throw new Exception("the test window didn't start on top");
                    StepBehind303(g);
                    if (Topmost || (GetWindowLong(me, -20) & 0x8) != 0) throw new Exception("still topmost");
                    if (!above(g, me)) throw new Exception("still above the game");
                    topmost = true; Topmost = true; StepBehind303(g); if (!Topmost) throw new Exception("a pinned window lost its pin");
                }
                finally { topmost = pin; Topmost = was; game.Close(); }
            });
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
                        if (slow.Key == "Steam starting" && steamSlow >= 2) tip = " Tip: Steam starting is your usual slow step. Let it start with Windows (Steam > Settings > Interface > \"Run Steam when my computer starts\") and Play skips that wait.";
                        else if (slow.Key == "Steam handing over to the Rivals launcher" && launcherSlow >= 2) tip = " Tip: the Rivals launcher is your usual slow step. It checks for updates there, so after a patch that wait is normal; if it's slow every time, keep Steam open before you press Play.";
                    }
                    catch { }
                    SetStatus(win >= 0 ? "Marvel Rivals was up " + Math.Round(win) + " s after you pressed Play" + (slow.Key != null && slow.Value >= 5 ? "; the longest wait was " + slow.Key + " (" + Math.Round(slow.Value) + " s)" : "") + "." + tip + " Times are in data\\launch.log."
                        : "Marvel Rivals' window didn't show up within 5 minutes of pressing Play. What was seen is in data\\launch.log.");
                }));
            }) { IsBackground = true }.Start();
        }

        // ---- scheduled refresh: quick (meta, tier list, your profile) and full (every hero page + new art)
        double QuickMins() { var v = J.N(cfg, "quick_refresh_minutes"); return double.IsNaN(v) ? 60 : v; }
        double FullHours() { var v = J.N(cfg, "full_refresh_hours"); return double.IsNaN(v) ? 12 : v; }
        // "⟳ REFRESH" for pages built from your stats: pulls fresh stats now (same as the hourly refresh); the page redraws when done
        static string AgoText(double secs)
        {
            double m = secs / 60;
            return m < 1.5 ? "just now" : m < 90 ? Math.Round(m) + " min ago" : m < 36 * 60 ? Math.Round(m / 60, 1) + " h ago" : Math.Round(m / 1440, 1) + " days ago";
        }
        // showManual: the "manual levels in use" warning belongs only on the PROFICIENCY page (user request 2026-12-12).
        // one line, the same words on every page, for the parts that are read from somewhere else: your rank (your public rivalstracker page)
        // and your proficiency levels (the newest reading). "fresh" or "old"; build.py saves the times as player.srcAt.
        List<Tuple<string, string, double, Brush>> SyncStates(bool withProf)
        {
            var sa = J.G(J.G(D, "player"), "srcAt");
            double nowS = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var l = new List<Tuple<string, string, double, Brush>>();
            Action<string, double, double> add = (name, at, limitH) =>
            {
                if (double.IsNaN(at) || at <= 0) return;
                double ago = nowS - at; bool old = ago > limitH * 3600;
                l.Add(Tuple.Create(name, old ? "old" : "fresh", ago, old ? (Brush)P.Orange : P.Green));
            };
            add("Rank", J.N(sa, "profile"), 24);
            if (withProf) add("Proficiency", J.N(sa, "prof"), 168);
            return l;
        }
        const string SyncHelp = "Rank: when Timestream last read your public rivalstracker.com page. It counts as old after a day; the round arrow at the top reads it again.\n" +
            "Proficiency: when your levels were last read from the game's proficiency screen. It counts as old after a week.";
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
        // 2.0.6: one button for everything, the round arrow at the top (F5 does the same). The collector brings your games by itself,
        // so the pages have no refresh button of their own.
        internal void UpdateEverything206()
        {
            if (SelfTest) return; if (updater != null && !updater.HasExited) { SetStatus("Already updating, hang on…"); return; }
            if ((DateTime.Now - lastRefreshPress).TotalSeconds < 60) { SetStatus("Just updated. Wait a minute before pressing again."); return; }
            lastRefreshPress = DateTime.Now; UpdateData(false);
        }
        double ProfileReadSecsAgo()
        {
            double pf = J.N(J.G(J.G(D, "player"), "srcAt"), "profile");
            if (double.IsNaN(pf) || pf <= 0) return double.NaN;
            return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - pf;
        }
        // What a refresh brought in: your saved games (data\history.json) before and after.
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
        // 3.5.1 (a player: "stats aren't updating"): with nothing that saves games switched on, say that instead of only "No new games"
        internal static string NoSource303(bool collector, bool screen) { return collector || screen ? "" : "New games aren't being saved: the collector is off (Settings > Collector)"; }
        string RefreshResult(int before)
        {
            double newest; int after = HistCount(out newest);
            string games;
            if (before < 0 || after < 0) games = "";
            else if (after > before) games = (after - before) + " new game" + (after - before == 1 ? "" : "s") + " added";
            else games = "No new games" + (newest > 0 ? " (newest " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(newest).ToLocalTime().ToString("ddd h:mm tt", CultureInfo.InvariantCulture) + ")" : "");
            double a = ProfileReadSecsAgo();
            string src = double.IsNaN(a) ? "" : "rank read " + AgoText(a);
            string off = after > before ? "" : NoSource303(CollectorOn205, MatchAutoOn);
            return string.Join("  ·  ", new[] { off != "" ? off : games, src }.Where(x => x != ""));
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
        // so every match is saved before it drops out of the 25 recent matches the old profile page lists
        bool rivalsWasRunning;
        static bool RivalsRunning()
        {
            try { foreach (var n in new[] { "Marvel-Win64-Shipping", "Marvel" }) { var ps = Process.GetProcessesByName(n); bool any = ps.Length > 0; foreach (var x in ps) x.Dispose(); if (any) return true; } } catch { }
            return false;
        }
        double PlayingMins() { var v = J.N(cfg, "playing_refresh_minutes"); return double.IsNaN(v) ? 20 : v; }

        void RefreshIfDue()
        {
            HotTick303(); HotNotice303();   // Hot303.cs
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
            return f > q ? "Next refresh in " + SpanText(q + 4) + "  ·  full refresh in " + SpanText(f + 4) : "Next full refresh in " + SpanText(f + 4);
        }
        // 12 min, 3 h, 2 days: never "0 h"
        static string SpanText(double mins)
        {
            if (mins < 90) return Math.Max(1, (int)Math.Ceiling(mins)) + " min";
            if (mins < 2880) return (int)Math.Round(mins / 60) + " h";
            return (int)Math.Round(mins / 1440) + " days";
        }
        static string SinceText(double mins) { return mins < 1 ? "just now" : SpanText(Math.Floor(mins)) + " ago"; }

        void UpdateData() { UpdateData(false); }

        void UpdateData(bool quick) { UpdateData(quick, false); }
        void UpdateData(bool quick, bool playerOnly) { UpdateData(quick, playerOnly, false, null); }
        // buildOnly: no downloads, only build.py (the browser helper just saved new player data); doneMsg replaces the usual status
        void UpdateData(bool quick, bool playerOnly, bool buildOnly, string doneMsg)
        {
            if (updater != null && !updater.HasExited) return;
            if (!buildOnly && !WebOn) { buildOnly = true; if (doneMsg == null) doneMsg = "Web updates are off: rebuilt from what's saved on this PC (Settings > Web turns them on)."; }   // 2.0.1: offline-safe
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
                updStart = DateTime.Now; progShown = 0; progMsg = ""; progLabel = buildOnly ? "Adding what your browser passed on" : playerOnly ? "Saving your latest matches" : quick ? "Refreshing stats" : firstRun ? "Getting hero data and pictures" : "Full update";
                updater = StartUpdater303(psi, OnUpdateLine, (code, newest) =>
                {
                    bool ok = code == 0;
                    if (!newest) { LoadData(); WriteOverlay206(); if (!(search.IsKeyboardFocused && search.Text.Length > 0)) Show(page); return; }   // a newer update is running: its bar and status line stay
                    if (progTrack != null) progTrack.Visibility = Visibility.Collapsed;
                    if (firstCard != null && shell != null) shell.Children.Remove(firstCard); firstCard = null; firstRun = false;
                    bool typing = search.IsKeyboardFocused && search.Text.Length > 0;
                    LoadData(); WriteOverlay206();
                    if (!typing) Show(page);
                    try { if (!SelfTest) AttachPendingNotes(); } catch (Exception ex) { HookError("pending notes", ex); }   // 1.6.9: notes typed during a match join the game
                    string got = ok && J.S(cfg, "player_id") != "" ? RefreshResult(hist0) : "";
                    if (ok && doneMsg != null) { SetStatus(doneMsg + (got != "" ? "  ·  " + got : "")); return; }
                    SetStatus(ok ? (quick ? "Stats refreshed ✔  " : "Fully updated ✔  ") + (got != "" ? got + "  ·  " : "") + NextRefreshText() : "Update failed, still using saved data");
                });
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
            sp.Children.Add(U.H("Getting hero data and pictures", 16, P.Text));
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
                MainWindow.Notice("Something went wrong", e.Exception.Message + "\n\nThe details are saved in data\\error.log. Sending feedback (the envelope at the top) with what you clicked helps get it fixed.");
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
            new Thread(() => { quit.WaitOne(); win.Dispatcher.BeginInvoke(new Action(() => { win.StopData303(); app.Shutdown(); })); }) { IsBackground = true }.Start();
            app.Run(win);
        }
    }
}
