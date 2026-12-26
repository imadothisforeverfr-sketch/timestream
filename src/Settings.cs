// Timestream: Settings, the update pop-up, app updates and first-run setup.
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
        // ------------------------------------------------------------ SETTINGS
        static readonly Dictionary<string, object> SettingDefaults = new Dictionary<string, object> {
            { "minimize_to_tray", true }, { "hide_when_game_focused", true }, { "ui_style", "calm" }, { "hotkey", "F8" }, { "quick_refresh_minutes", 60 }, { "full_refresh_hours", 12 },
            { "pool_min_games", 2 }, { "pool_min_winrate", 50 }, { "pool_min_kda", 3.5 }, { "points_per_win", 30 }, { "check_updates", true }, { "match_auto", false }, { "match_autosave", true }, { "collector_auto", true }, { "collector_update", true }, { "replay_downloads", true }, { "match_hotkey", "F9" }, { "record_hotkey", "F10" }, { "record_quality", "1080p60" }, { "record_sound", true }, { "show_sources", false } };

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
            Func<string, double> rawMins = f => MinsSince(System.IO.Path.Combine(root, "data", "raw", f));
            Func<string, double> dirMins = dir =>
            {
                try { var d = new DirectoryInfo(System.IO.Path.Combine(root, "data", "raw", dir)); if (!d.Exists) return 1e9; var f = d.GetFiles().OrderByDescending(x => x.LastWriteTime).FirstOrDefault(); return f == null ? 1e9 : (DateTime.Now - f.LastWriteTime).TotalMinutes; }
                catch { return 1e9; }
            };
            Func<double, string> ago = m => m >= 1e8 ? "never" : AgoText(m * 60);
            Action<string, string, double, double, bool> add = (tab, what, mins, limitH, quick) => rows.Add(Tuple.Create(tab, what, ago(mins), mins >= 1e8 ? 2 : mins > limitH * 60 ? 1 : 0, quick));
            double qh = Math.Max(1, J.N(cfg, "quick_refresh_minutes") > 0 ? J.N(cfg, "quick_refresh_minutes") / 60.0 : 1) * 3, fh = Math.Max(12, J.N(cfg, "full_refresh_hours") > 0 ? J.N(cfg, "full_refresh_hours") : 12) * 2;
            add("Heroes · Counter pick · Tier list", "Win rates, pick rates and the tier list (rivalstracker.com)", rawMins("rt_all.html"), qh, true);
            if (J.S(cfg, "player_id") != "")
            {
                add("Home · You · Ranked", "Your rank and points (rivalstracker.com)", rawMins("rtp_profile.html"), qh, true);
            }
            add("Heroes", "Heroes, abilities and art (marvelrivals.com)", MinsSince(System.IO.Path.Combine(root, "data", "last_full.txt")), fh, false);
            add("Counter pick · Who counters me", "Counter ratings (counterwatch.gg)", dirMins("cwh"), 96, false);
            add("Maps", "Hero numbers per map (counterwatch.gg)", dirMins("cw"), 72, false);
            var st = LoadJsonFile(System.IO.Path.Combine(root, "data", "maps2d", "status.json"));
            rows.Add(Tuple.Create("Maps", "Map layout pictures (downloaded on this PC)", J.S(st, "at") == "" ? "never" : At12(J.S(st, "at")), J.S(st, "state") == "ok" ? 0 : J.S(st, "state") == "" ? 2 : 1, false));
            add("Home · Heroes", "Skins and the store (patch notes + Steam news)", MinsSince(System.IO.Path.Combine(root, "data", "raw", "steam_news.json")), fh, false);
            var sec = J.G(D, "sections") as IDictionary<string, object>;
            if (sec != null && sec.Any(kv => J.S(kv.Value, "ok") == "False")) rows.Add(Tuple.Create("All pages", "Part of the last update didn't come through: the last good copy is in use", "", 1, true));
            return rows;
        }
        static object LoadJsonFile(string f) { try { return File.Exists(f) ? new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f)) : null; } catch { return null; } }
        void ShowUpdates()
        {
            StackPanel sp; var w = MakeDialog(this, "Updates", "This app's version, and how old each part of your data is", 640, out sp);
            // (b) the app
            var ah = U.H("This app", 15, P.Yellow); ah.Margin = new Thickness(0, 4, 0, 4); sp.Children.Add(ah);
            var appLine = U.T("You have " + AppName() + " " + VerText + ". Checking GitHub for a newer one…", 13, P.Text); appLine.TextWrapping = TextWrapping.Wrap; sp.Children.Add(appLine);
            var install = U.Button("Install " + (pendingUpdate != null ? pendingUpdate.Ver : "") + " now", () => { w.Close(); ShowUpdateToast(); UpdateNow(); }, true);
            install.Tag = "updates:install"; install.HorizontalAlignment = HorizontalAlignment.Left; install.Margin = new Thickness(0, 8, 0, 0); install.Visibility = Visibility.Collapsed; sp.Children.Add(install);
            Action<string> appDone = msg =>
            {
                appLine.Text = pendingUpdate != null ? "A newer version is out: " + AppName() + " " + pendingUpdate.Ver + " (you have " + AppVer + "). It downloads, installs over this copy and reopens by itself; your player and settings stay." : msg;
                appLine.Foreground = pendingUpdate != null ? P.Green : P.Text;
                install.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed;
                if (pendingUpdate != null) foreach (var tb in LogicalTreeHelper.GetChildren(install).OfType<DependencyObject>().SelectMany(d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())).OfType<TextBlock>()) tb.Text = "Install " + pendingUpdate.Ver + " now";
            };
            if (!SelfTest) CheckForUpdate(true, appDone); else appDone("You have the newest version (" + AppVer + ").");
            // (a) the data
            var dh = U.H("Your data", 15, P.Yellow); dh.Margin = new Thickness(0, 18, 0, 2); sp.Children.Add(dh);
            var dn = U.T("When Timestream last read each source. Old means it should have been renewed by now: press the button below to fetch it again.", 12, P.Dim); dn.TextWrapping = TextWrapping.Wrap; dn.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(dn);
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
            bool needFull = rows.Any(r => r.Item4 > 0 && !r.Item5 && !r.Item2.StartsWith("Map layout"));
            bool needQuick = rows.Any(r => r.Item4 > 0 && r.Item5);
            bool busy = updater != null && !updater.HasExited;
            var summary = U.T(busy ? "An update is running now (see the bar at the bottom)." : needFull || needQuick ? "Some data is old. Timestream renews it by itself; the button does it now (a few minutes)." : "Everything is up to date.", 13, busy || needFull || needQuick ? P.Orange : P.Green, FontWeights.SemiBold);
            summary.TextWrapping = TextWrapping.Wrap; summary.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(summary);
            var br = U.Wrap(); br.Margin = new Thickness(0, 10, 0, 0);
            var full = U.Button("⟳ Update everything", () => { w.Close(); UpdateEverything206(); }, needFull || needQuick); full.Margin = new Thickness(0, 0, 8, 6); full.Tag = "updates:full";
            if (busy) full.IsEnabled = false;
            br.Children.Add(full);
            if (rows.Any(r => r.Item2.StartsWith("Map layout") && r.Item4 > 0)) { var mp = U.Button("Why no map pictures?", () => { w.Close(); Show("maps"); }); mp.Margin = new Thickness(0, 0, 8, 6); br.Children.Add(mp); }
            sp.Children.Add(br);
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        Func<bool> settingsDirty;   // self-test: are there unsaved changes in the open Settings pop-up?
        void ShowSettings()
        {
            StackPanel sp; var w = MakeDialog(this, "Settings", AppName() + " " + VerText + " · changes apply when you press Save", 640, out sp);
            var v = new Dictionary<string, object>();
            foreach (var kv in SettingDefaults) v[kv.Key] = cfg.ContainsKey(kv.Key) && cfg[kv.Key] != null ? cfg[kv.Key] : kv.Value;
            v["external_ingest"] = CollectorOn205; v["collector_prompt_done"] = J.S(cfg, "collector_prompt_done") == "True";   // 2.0.5: not in SettingDefaults either (opt-in, never reset on)
            v["record_folder"] = J.S(cfg, "record_folder"); v["clips_folder"] = J.S(cfg, "clips_folder");   // folders: not in SettingDefaults, a reset keeps them
            v["web_updates"] = WebOn;   // 2.0.1: not in SettingDefaults, so RESET TO DEFAULTS never turns web pages on or off
            bool newTop = topmost; double newScale = scaleWide;
            bool startWas = StartsWithWindows206, menuWas = File.Exists(ShortcutPath(Environment.SpecialFolder.Programs)), newStart = startWas, newMenu = menuWas;   // both wait for Save, like the rest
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
                    var b = U.Slant(U.H(names[i], 12.5, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(10, 3, 10, 3), -12);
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
            section("Window and keys", "How " + AppName() + " shows up over the game.");
            sec.Children.Add(KeyRow303("Show / hide " + AppName(), "hotkey", "F8", v, "Shows or hides the window, also over the game."));
            sec.Children.Add(KeyRow303("Read the end scoreboard", "match_hotkey", "F9", v, "Reads the end-of-match scoreboard off your screen."));
            sec.Children.Add(KeyRow303("Stop recording a replay", "record_hotkey", "F10", v, "Only taken while Timestream records a replay."));
            sec.Children.Add(tog("Keep " + AppName() + " on top of other windows", newTop, b => newTop = b));
            sec.Children.Add(tog("After the hotkey brings it up, hide it again when I click back into the game", str(v["hide_when_game_focused"]) != "False", b => v["hide_when_game_focused"] = b));
            sec.Children.Add(tog("Minimize to the tray (the ^ by the clock) instead of the taskbar", str(v["minimize_to_tray"]) != "False", b => v["minimize_to_tray"] = b));
            sec.Children.Add(tog("Start " + AppName() + " with Windows, in the tray (so your matches are saved without opening it)", newStart, b => newStart = b));
            // Start menu shortcut (user, 2026-12-12): goes in your Start menu's Programs folder, where Windows lists apps A to Z
            sec.Children.Add(tog("Show " + AppName() + " in the Start menu (with your other apps, A to Z)", newMenu, b => newMenu = b));

            // ---- LOOK
            var sizes = new[] { 0.9, 1.0, 1.1, 1.25, 1.4 };
            double nearest = sizes.OrderBy(x => Math.Abs(x - scaleWide)).First();
            section("Look", "Text size and how much detail the pages show.");
            sec.Children.Add(pills("Text size", new[] { "Small", "Normal", "Large", "Larger", "Huge" }, sizes.Cast<object>().ToArray(), str(nearest), o => newScale = Convert.ToDouble(o)));
            sec.Children.Add(tog("Show where every number comes from (the small \"Source:\" lines)", str(v["show_sources"]) == "True", b => v["show_sources"] = b));
            sec.Children.Add(note("Off: each card gets a small ⓘ instead. Point at it to read where its numbers come from. Warnings about old data always show."));

            // ---- WEB (2.0.1): one switch for every outside page
            section("Web", "Off: " + AppName() + " runs only on what's saved on this PC.");
            sec.Children.Add(tog("Web updates: read public pages (rivalstracker.com, marvelrivals.com, counterwatch.gg) to refresh hero data and your rank", str(v["web_updates"]) == "True", b => v["web_updates"] = b));
            sec.Children.Add(note("Off: Update works from your saved games only, and nothing is downloaded. Everything you saved stays."));

            // ---- COLLECTOR (2.0.5): the optional companion, off by default
            section("Collector (optional)", "Saves you from adding games by hand. Off: Timestream never looks in its folder.");
            CollectorSettings205(sec, v, tog);

            // ---- MATCH
            section("End-of-match screen", "Timestream's own screen reader. With the collector on you don't need it.");
            sec.Children.Add(tog("Read the end-of-match screen automatically", str(v["match_auto"]) == "True", b => v["match_auto"] = b));
            sec.Children.Add(tog("When an automatic read is clean (all 12 players, nothing to check), save it by itself and show a small \"Match saved\" notice with Undo", str(v["match_autosave"]) != "False", b => v["match_autosave"] = b));
            sec.Children.Add(note("Off: every automatic read waits in Matches for you to check it and press Save this game."));

            // ---- RECORDING (3.0.3)
            section("Recording", "For Save this replay on a match. Nothing is recorded until you press that.");
            RecSettings303(sec, v, tog, pills, note);

            // ---- UPDATES
            section("Updates", "New versions of " + AppName() + ". Hero data updates on its own either way.");
            sec.Children.Add(tog("Tell me about every new version", str(v["check_updates"]) != "False", b => v["check_updates"] = b));
            sec.Children.Add(note("Asks GitHub for the newest version a few times a day. Nothing about you is sent. " + (Beta ? "During the beta, an update marked as needed installs by itself even with this off, never while Marvel Rivals is open." : "An update marked as needed installs by itself even with this off.")));
            var upRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var upStatus = U.T("You have version " + VerText + ".", 12.5, P.Dim); upStatus.VerticalAlignment = VerticalAlignment.Center; upStatus.Margin = new Thickness(10, 0, 0, 0); upStatus.TextWrapping = TextWrapping.Wrap; upStatus.MaxWidth = 420;
            Border upNow = null;
            upNow = U.Button("Update now", () => { leave = true; w.Close(); UpdateNow(); }, true); upNow.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed; upNow.Margin = new Thickness(6, 0, 0, 0);
            upRow.Children.Add(U.Button("Check now", () => { upStatus.Text = "Checking…"; CheckForUpdate(true, msg => { upStatus.Text = msg; upNow.Visibility = pendingUpdate != null ? Visibility.Visible : Visibility.Collapsed; }); }));
            upRow.Children.Add(upNow);
            upRow.Children.Add(upStatus);
            if (pendingUpdate != null) upStatus.Text = AppName() + " " + pendingUpdate.Ver + " is ready to install.";
            sec.Children.Add(upRow);

            // ---- ADVANCED (folded): data refresh, pool rules, points per win
            section("Advanced", "Most people never need these.");
            var adv = new StackPanel { Visibility = Visibility.Collapsed };
            Border advBtn = null;
            advBtn = U.Button("▸ Show data refresh and pool rules", () => { adv.Visibility = Visibility.Visible; advBtn.Visibility = Visibility.Collapsed; });
            advBtn.HorizontalAlignment = HorizontalAlignment.Left; sec.Children.Add(advBtn); sec.Children.Add(adv);
            var advHead = U.T("How often data refreshes", 12, P.Dim, FontWeights.Bold); advHead.Margin = new Thickness(0, 10, 0, 2); adv.Children.Add(advHead);
            adv.Children.Add(pills("Win rates and tier list", new[] { "30 Min", "1 Hour", "2 Hours", "Off" }, new object[] { 30, 60, 120, 0 }, str(v["quick_refresh_minutes"]), o => v["quick_refresh_minutes"] = o));
            adv.Children.Add(pills("Full update (every hero + art)", new[] { "6 Hours", "12 Hours", "Daily", "Off" }, new object[] { 6, 12, 24, 0 }, str(v["full_refresh_hours"]), o => v["full_refresh_hours"] = o));
            var offNote = note("Off means it only updates when you press Update at the top."); offNote.Margin = new Thickness(0, 0, 0, 6); adv.Children.Add(offNote);
            var pp = U.T("Your hero pool: a hero counts when you have played it in", 12, P.Dim, FontWeights.Bold); pp.Margin = new Thickness(0, 10, 0, 2); adv.Children.Add(pp);
            adv.Children.Add(pills("at least this many games", new[] { "1", "2", "3", "5", "10" }, new object[] { 1, 2, 3, 5, 10 }, str(v["pool_min_games"]), o => v["pool_min_games"] = o));
            adv.Children.Add(pills("and won at least", new[] { "40%", "45%", "50%", "55%" }, new object[] { 40, 45, 50, 55 }, str(v["pool_min_winrate"]), o => v["pool_min_winrate"] = o));
            adv.Children.Add(pills("or have a KDA of at least", new[] { "2.5", "3", "3.5", "4", "5" }, new object[] { 2.5, 3, 3.5, 4, 5 }, str(v["pool_min_kda"]), o => v["pool_min_kda"] = o));
            adv.Children.Add(pills("Points per win until your own are known", new[] { "25", "30", "35" }, new object[] { 25, 30, 35 }, str(v["points_per_win"]), o => v["points_per_win"] = o));

            // ---- MORE
            section("More", "Your player, your files, and starting over.");
            var more = U.Wrap();
            Action<Border> addMore = b => { b.Margin = new Thickness(0, 0, 6, 6); more.Children.Add(b); };
            addMore(U.Button("👤 Player and rank goal", () => { leave = true; w.Close(); ShowSetup(false); }));
            addMore(U.Button("Open data folder", () => Open(System.IO.Path.Combine(root, "data"))));
            addMore(U.Button("Stream overlay…", () => OpenOverlay206()));   // 2.1 (Extra206.cs)
            addMore(U.Button("Back up my files…", () => ExportBackup()));   // 1.6.5: data\ and notes\ as a zip, on this PC
            // 1.6.8 Phase 7: share files you move yourself (no upload, no sync); import checks, previews and only adds
            var shareB = U.Button("Share / import…", () =>
            {
                if (SelfTest) { shareClicked++; return; }   // like BACK UP / RESTORE: never a dialog during --selftest
                StackPanel bsp; var bw = MakeDialog(this, "Share files", "Files you save and move yourself. Nothing is uploaded or synced.", 560, out bsp);
                Action<string, string, string> opt = (title, sub, kind) =>
                {
                    var r = U.Row(U.Button(title, () => { bw.Close(); if (kind == "import") ImportBundle(); else ExportBundle(kind); }));
                    var st = U.T("  " + sub, 12, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(st); r.Margin = new Thickness(-5, 0, 0, 6); bsp.Children.Add(r);
                };
                opt("My map markers", "your markers and route notes, every map", "markers");
                opt("My coaching cues", "your pinned focus and one-game habit (text only)", "coaching");
                opt("My snapshot", "your rank, Impact Score, results by hero and map, and how you die. No ID, name, replay codes or other players", "snapshot");
                opt("Import a file…", "checked and previewed first; a merge only adds, never overwrites yours", "import");
                bw.ShowDialog();
            });
            shareB.ToolTip = "Export your markers, coaching cues or a snapshot of your numbers to a file you move yourself, or import one. Nothing is uploaded.";
            addMore(shareB);
            addMore(U.Button("Restore a backup…", () => ImportBackup()));
            bool installed = root.TrimEnd('\\').Equals(InstallDir, StringComparison.OrdinalIgnoreCase);
            if (installed) addMore(U.Button("Uninstall…", () => Open("ms-settings:appsfeatures")));
            addMore(U.Button("Reset to defaults", () =>
            {
                if (!Notice("Reset settings", "Put every setting on this page back to how it was when you installed " + AppName() + "? Your player, rank goal and pool stay.", "Reset", "Cancel")) return;
                string mk = ChangeMatchHotkey303("F9"); foreach (var kv in SettingDefaults) if (kv.Key != "match_hotkey" || mk == null) cfg[kv.Key] = kv.Value;
                topmost = false; Topmost = false; scaleWide = 1.0; scaleTall = 1.3; CheckNarrow();
                try { WriteCfg(); } catch { }
                ChangeHotkey("F8"); leave = true; w.Close(); BuildShell(); Show(page); UpdateData(true);
            }));
            sec.Children.Add(more);

            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            btns.Children.Add(U.Button("Cancel", () => { leave = true; w.Close(); }));
            bool poolChanged = false;
            // saves without closing; false = not saved (status says why)
            Func<bool> apply = () =>
            {
                string herr = KeysClash303(str(v["hotkey"]), str(v["match_hotkey"]), str(v["record_hotkey"])) ?? ChangeHotkey(str(v["hotkey"])) ?? ChangeMatchHotkey303(str(v["match_hotkey"]));
                if (herr != null) { status.Text = herr; status.Foreground = P.Yellow; return false; }
                if (!SelfTest)   // the self-test never touches the real shortcuts
                {
                    string serr = newStart == startWas ? null : StartWithWindows206(newStart, root); if (serr == null) startWas = newStart;
                    string merr = newMenu == menuWas ? null : newMenu ? StartMenuAdd(System.Reflection.Assembly.GetExecutingAssembly().Location, root) : StartMenuRemove(); if (merr == null) menuWas = newMenu;
                    if (serr != null || merr != null) { status.Text = serr ?? merr; status.Foreground = P.Red; return false; }
                }
                poolChanged = new[] { "pool_min_games", "pool_min_winrate", "pool_min_kda" }.Any(k => str(J.G(cfg, k)) != str(v[k]));
                foreach (var kv in v) cfg[kv.Key] = kv.Value; clips303 = null;
                try { WriteCfg(); } catch (Exception ex) { status.Text = "Couldn't save: " + ex.Message; status.Foreground = P.Red; return false; }
                SyncIngest205();   // 2.0.5: the collector switch starts / stops the inbox watcher at once
                topmost = newTop; Topmost = topmost;
                if (Math.Abs(newScale - nearest) > 0.001) { scaleTall = Math.Round(1.3 * newScale, 2); scaleWide = newScale; CheckNarrow(); }
                SaveState(); saved = true;
                return true;
            };
            Action after = () => { BuildShell(); Show(page); if (poolChanged) { SetStatus("Rebuilding your pool with the new rules…"); UpdateData(true); } };
            btns.Children.Add(U.Button("Save", () => { if (apply()) { w.Close(); after(); } }, true));
            sp.Children.Add(btns);
            // 1.5.0: closed any other way (✕, Esc, a click on the app behind it) with changes not saved: Save or Discard
            settingsDirty = () => v.Any(kv => v0[kv.Key] != str(kv.Value)) || newTop != topmost || newStart != startWas || newMenu != menuWas || (Math.Abs(newScale - scaleWide) > 0.001 && Math.Abs(newScale - nearest) > 0.001);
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
        class UpdateInfo { public string Ver, Page, Setup, Sha; public long Size; public bool Must; }
        UpdateInfo pendingUpdate; Grid shell; Border updateToast;

        void MaybeCheckForUpdate()
        {
            if (UpdateRepo == "" || pendingUpdate != null && pendingUpdate.Must) return;
            double last = Num(state, "updateCheck", 0);   // 3.0.3: every 3 hours, and at once when a needed update is known
            if (!MustKnown303 && DateTime.UtcNow.Ticks - last < TimeSpan.FromHours(3).Ticks) return;
            state["updateCheck"] = (double)DateTime.UtcNow.Ticks; SaveState();
            CheckForUpdate(false, null);
        }

        void CheckForUpdate(bool manual, Action<string> done)
        {
            if (UpdateRepo.Length == 0) { if (done != null) done("Update checks aren't set up in this copy."); return; }
            string skip = J.S(state, "skipVersion"); bool tell = manual || J.S(cfg, "check_updates") != "False";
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
                        u = new UpdateInfo { Ver = tag, Page = J.S(d, "html_url"), Must = UpdateKind303(J.S(d, "body"), tag, AppVer) == "required" };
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
                        if (!u.Must && (!tell || !manual && tag == skip)) u = null;
                    }
                    else msg = "You have the newest version (" + AppVer + ").";
                }
                catch (System.Net.WebException ex)
                {
                    var r = ex.Response as System.Net.HttpWebResponse;
                    msg = r != null && (int)r.StatusCode == 404 ? "No versions have been published yet. You're up to date." : "Couldn't reach GitHub to check. Try again later.";
                }
                catch (Exception) { msg = "Couldn't read the update info. Try again later."; }
                Dispatcher.BeginInvoke(new Action(() => { if (u != null) { pendingUpdate = u; if (u.Must) { state["mustVersion"] = u.Ver; SaveState(); if (manual) mustHold303 = DateTime.MinValue; } ShowUpdateToast(); } if (done != null) done(msg); }));
            }) { IsBackground = true }.Start();
        }

        void ShowUpdateToast()
        {
            if (shell == null || pendingUpdate == null) return; if (pendingUpdate.Must) { ShowMust303(); return; }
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
            var dl = U.Button("Update now", () => { track.Visibility = Visibility.Visible; UpdateNow(); }, true);
            dl.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(dl);
            var wn = U.Button("What's new", () => Open(u.Page)); wn.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(wn);
            var later = U.Button("Later", close); later.Margin = new Thickness(0, 0, 6, 0); row.Children.Add(later);
            row.Children.Add(U.Button("Skip", () => { state["skipVersion"] = u.Ver; SaveState(); close(); }));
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
            var u = pendingUpdate; if (u == null || updating || !UpdateMayStart303()) return;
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
                        say("Update didn't download (" + err + "). Try again, or click What's new to get it from the website.", P.Yellow); UpdateFailed303();
                        return;
                    }
                    if (!MayInstall303()) return;
                    say("Installing… " + AppName() + " closes now and opens again by itself in a few seconds.", P.Green);
                    try
                    {
                        SaveState();
                        Process.Start(new ProcessStartInfo(file, (IsVisible ? "/SILENT" : "/VERYSILENT /OPENARGS=--tray") + " /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=\"" + root.TrimEnd('\\') + "\"") { UseShellExecute = true });
                        var bye = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                        bye.Tick += (s0, e0) => { bye.Stop(); Application.Current.Shutdown(); };
                        bye.Start();
                    }
                    catch (Exception ex)
                    {
                        updating = false; if (toastRow != null) toastRow.IsEnabled = true;
                        say("Couldn't start the installer (" + ex.Message + "). It's saved in " + dir + ".", P.Yellow); UpdateFailed303();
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
            if (no != null) row.Children.Add(U.Button(no, () => w.Close()));
            row.Children.Add(U.Button(yes, () => { result = true; w.Close(); }, true));
            body.Children.Add(row);
            w.Topmost = true;
            w.ShowDialog();
            return result;
        }

        // Self-test: click every pill/button in a dialog except the ones that send, save or open a browser.
        int ClickAllPills(Window w)
        {
            var skip = new[] { "Send", "Let's go", "Save", "Check", "Find my UID ↗", "Cancel", "Check now", "Update now", "⟳ Update everything", "Open data folder", "Uninstall…", "Reset to defaults", "👤 Player and rank goal" };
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

        static string OrdinalSuffix(double n) { int i = (int)Math.Round(n); if (i % 100 >= 11 && i % 100 <= 13) return "th"; switch (i % 10) { case 1: return "st"; case 2: return "nd"; case 3: return "rd"; default: return "th"; } }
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

        // Looks the UID up on its public rivalstracker page: your name, or null.
        static string LookupPlayer(string uid, out string err)
        {
            err = null;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://rivalstracker.com/profile/" + uid);
                req.UserAgent = "Timestream"; req.Timeout = 20000;
                string html; using (var r = req.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream(), System.Text.Encoding.UTF8)) html = sr.ReadToEnd();
                string name = NameFromPage(html); if (name == "") err = "rivalstracker has no player with that UID yet"; return name == "" ? null : name;
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }

        void ShowSetup(bool first, bool upgrade = false)
        {
            StackPanel sp; var w = MakeDialog(this, first ? "Welcome to " + AppName() : upgrade ? "Welcome back: new in " + AppVer : "Player and rank goal", first ? "A few quick questions and you're in" : upgrade ? "Look at what's new and choose what you want" : "Your UID, rank goal, shortcuts and the screen reader", 620, out sp);
            Func<string, TextBlock> para = t => { var x = U.T(t, 13, P.Dim); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 4, 0, 8); return x; };
            Func<string, TextBlock> lab = t => { var l = U.T(t, 12, P.Yellow, FontWeights.Bold); l.Margin = new Thickness(0, 12, 0, 4); return l; };
            if (first) sp.Children.Add(para("Hero guides, counters and ranked tips for Marvel Rivals. You can change all of this later with the player icon at the top."));

            CheckBox matchBox = null;
            if (upgrade) matchBox = AddMatchFeature(sp, para, lab, true);
            // 1. UID
            sp.Children.Add(lab("1.  Your Marvel Rivals UID (optional)"));
            sp.Children.Add(para("Find it in game: open your Profile; the UID is the number under your name. You can skip this: the hero pages, Counter pick and the tier list work without it. Your rank needs it; your games come from the collector, the screen reader or replay files."));
            var uidBox = new TextBox { Text = J.S(cfg, "player_id"), FontSize = 15 };
            var found = U.T("", 13, P.Dim); found.TextWrapping = TextWrapping.Wrap; found.Margin = new Thickness(0, 6, 0, 0);
            string checkedUid = ""; string checkedName = "";
            Action check = null;
            var checkBtn = U.Button("Check", () => check());
            var urow = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(checkBtn, Dock.Right); checkBtn.Margin = new Thickness(8, 0, 0, 0);
            var uidField = U.Field(uidBox); uidField.VerticalAlignment = VerticalAlignment.Center;
            urow.Children.Add(checkBtn); urow.Children.Add(uidField);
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
                        else { found.Text = "Couldn't look that UID up (" + err + "). If the number is right, save it anyway: your games and stats work without this."; found.Foreground = P.Red; }
                    }));
                }) { IsBackground = true }.Start();
            };
            uidBox.KeyDown += (s0, e0) => { if (e0.Key == Key.Enter) check(); };
            var importBox = ImportBox303(sp);   // 3.0.3: your past games, once (Import303.cs)

            // 2. Rank goal
            sp.Children.Add(lab("2.  Your rank goal this season"));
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
            sp.Children.Add(lab("3.  This PC"));
            bool installed = root.TrimEnd('\\').Equals(InstallDir, StringComparison.OrdinalIgnoreCase);
            var install = U.Toggle(new CheckBox { IsChecked = true, Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4),
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = P.Text, FontSize = 13, Text = "Install " + AppName() + " on this PC (recommended): adds Desktop and Start menu shortcuts, and you can remove it later in Windows Settings > Apps." } });
            var shortcut = U.Toggle(new CheckBox { IsChecked = first && !ShortcutExists(), Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4), Content = new TextBlock { Text = "Add " + AppName() + " to my Desktop and Start menu", Foreground = P.Text, FontSize = 13 } });
            if (first && !installed && J.S(cfg, "player_id") == "") sp.Children.Add(install);
            else if (!ShortcutExists() || !first) sp.Children.Add(shortcut);
            if (!upgrade) matchBox = AddMatchFeature(sp, para, lab, false);
            var webBox = U.Toggle(new CheckBox { IsChecked = WebOn, Foreground = P.Text, Margin = new Thickness(0, 8, 0, 4), Tag = "setup:web", Content = new TextBlock { Text = "Web updates: read public pages to refresh hero data and my rank (off: only what's saved on this PC)", Foreground = P.Text, TextWrapping = TextWrapping.Wrap } });
            sp.Children.Add(webBox);   // 2.0.1 (user: option A): new installs start with this unticked
            var priv = para("When web updates are on, Timestream only downloads public pages: rivalstracker.com (win rates, and your rank if you gave your UID), marvelrivals.com (heroes and art), counterwatch.gg (counters and maps), the picture of the new season's official trailer (YouTube), plus a daily GitHub check for the newest version. Nothing about you is sent, except a message you send yourself as feedback.");
            priv.FontSize = 11.5; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);

            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var go = U.Button(first ? "Let's go" : "Save", () =>
            {
                string uid = UidFrom(uidBox.Text);
                if (uidBox.Text.Trim() != "" && uid == "") { status.Text = "The UID should be a number. Clear the box to skip it."; status.Foreground = P.Yellow; return; }
                string old = J.S(cfg, "player_id");
                cfg["player_id"] = uid; cfg["rank_goal"] = goal; cfg.Remove("read_game_settings"); cfg["setup_done"] = true; cfg["setup_version"] = SetupVersion; state["seenVersion"] = AppVer; cfg["match_auto"] = matchBox != null && matchBox.IsChecked == true; cfg["web_updates"] = webBox.IsChecked == true;
                if (uid != old) { cfg.Remove("tracker_url"); cfg["my_pool"] = new string[0]; }
                rankGoal = goal;
                ImportAnswer303(importBox, uid);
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
                StartImport303();
            }, true);
            if (!first) btns.Children.Add(U.Button("Cancel", () => w.Close()));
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
                    if (lower.StartsWith("data\\feedback") || lower == "data\\error.log" || lower == "data\\selftest.log" || lower == "data\\selftest-only.log") continue;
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
    }
}
