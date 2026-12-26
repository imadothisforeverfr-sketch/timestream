// Timestream - 3.0.3: the beta label, updates that must be installed, and the settings for keys and recording.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   A required update: release.py puts <!-- timestream:min=3.0.4 --> in the release text on GitHub. A copy older than that shows the update over its
//   pages and installs it after 20 seconds. Never while Marvel Rivals runs, while a replay is recorded or while a window is open to type in. It can be put off for 10 minutes.
//   After two tries that didn't work for the same version it no longer starts by itself and Timestream stays usable, so a bad release can't lock anyone out.
//   Without internet nothing is asked and nothing is blocked.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal const bool Beta = true;   // release.py reads this too: the release is called "Beta" and has to be installed
        internal static string VerText { get { return AppVer + (Beta ? " beta" : ""); } }
        static FrameworkElement BetaChip303() { var c = U.Chip("BETA", P.Black, P.Yellow, null, 10); c.Tag = "app:beta"; c.VerticalAlignment = VerticalAlignment.Center; c.Margin = new Thickness(8, 1, 0, 0); c.ToolTip = "An early version. Some parts are new and not tried by many people yet. The envelope at the top sends feedback."; return c; }

        // ------------------------------------------------------------ required updates
        // "" = nothing newer, "optional" or "required"
        internal static string UpdateKind303(string body, string tag, string mine)
        {
            Version t, m, min; if (!Version.TryParse(tag ?? "", out t) || !Version.TryParse(mine ?? "", out m) || t <= m) return "";
            var x = Regex.Match(body ?? "", @"timestream:min=(\d+\.\d+\.\d+)"); return x.Success && Version.TryParse(x.Groups[1].Value, out min) && m < min && min <= t ? "required" : "optional";
        }
        bool MustKnown303 { get { return UpdateKind303("timestream:min=" + J.S(state, "mustVersion"), J.S(state, "mustVersion"), AppVer) == "required"; } }
        int MustTries303(string ver) { var p = J.S(state, "mustTried").Split('|'); int n; return p.Length == 2 && p[0] == ver && int.TryParse(p[1], out n) ? n : 0; }
        void MustTried303(string ver) { state["mustTried"] = ver + "|" + (MustTries303(ver) + 1); SaveState(); }
        // "game" / "record" / "window" = wait for that to end, "" = go on
        internal static string MustWait303(bool game, bool recording, bool window) { return game ? "game" : recording ? "record" : window ? "window" : ""; }
        string MustWaitNow303() { return MustWait303(!SelfTest && GameUp(), rec303 != null, !SelfTest && OwnedWindows.Count > 0); }

        DispatcherTimer mustTick303; int mustLeft303 = 20; DateTime mustHold303 = DateTime.MinValue; TextBlock mustCount303; bool mustOff303;
        void ShowMust303()
        {
            var u = pendingUpdate; if (u == null || shell == null || updating) return; if (updateToast != null) { shell.Children.Remove(updateToast); updateToast = null; }
            if (!SelfTest && mustTick303 == null) { mustTick303 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; mustTick303.Tick += (s, e) => { try { MustTick303(); } catch (Exception ex) { HookError("required update", ex); } }; mustTick303.Start(); }
            string wait = MustWaitNow303(); if (wait == "window" || DateTime.UtcNow < mustHold303 || wait != "" && wait == mustQuiet303) return; bool auto = MustTries303(u.Ver) < 2; mustCount303 = null;
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) }; sp.Children.Add(U.H(wait == "" ? "This update is needed" : "An update is waiting", 20, P.Text));
            var t = U.T(wait == "game" ? AppName() + " " + u.Ver + " installs by itself after you close Marvel Rivals." : wait == "record" ? AppName() + " " + u.Ver + " installs by itself when the recording is done."
                : auto ? AppName() + " " + u.Ver + " replaces the version you have (" + VerText + "). It downloads, closes, updates and opens again by itself. Your player, games and settings stay."
                : AppName() + " " + u.Ver + " is out, but installing it didn't work here. Try once more, or get the installer from the website. You can go on using this version meanwhile.", 13, P.Dim);
            t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 6, 0, 12); sp.Children.Add(t); toastText = t;
            toastBar = new Border { Background = P.Hot, CornerRadius = new CornerRadius(3), RenderTransform = new ScaleTransform(0, 1) }; var track = new Border { Height = 6, Background = P.Line, CornerRadius = new CornerRadius(3), Child = toastBar, Margin = new Thickness(0, 0, 0, 12), Visibility = Visibility.Collapsed }; mustTrack303 = track; sp.Children.Add(track);
            var row = U.Wrap(); toastRow = row; Action<string, string, Action, bool> add = (n, tag, a, main) => { var b = U.Button(n, a, main); b.Tag = tag; b.Margin = new Thickness(0, 0, 8, 4); row.Children.Add(b); };
            if (wait == "")
            {
                add("Update now", "must:now", () => { mustOff303 = true; UpdateNow(); }, true); add("What's new", "must:page", () => Open(u.Page), false);
                if (auto) add("In 10 minutes", "must:wait", () => HoldMust303(10), false); else add("Use this version for now", "must:skip", () => HoldMust303(6 * 60), false);
                if (auto) { mustLeft303 = 20; mustOff303 = false; mustCount303 = U.T("Starts in 20 seconds", 12, P.Dim2); mustCount303.Margin = new Thickness(0, 6, 0, 0); }
            }
            else add("OK", "must:ok", () => { mustQuiet303 = wait; HoldMust303(0); }, true);   // once per game or recording
            sp.Children.Add(row); if (mustCount303 != null) sp.Children.Add(mustCount303);
            var card = new Border { Child = sp, Background = P.Panel, BorderBrush = P.Hot, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(12), MaxWidth = 460, Margin = new Thickness(24), Tag = "must:card", HorizontalAlignment = wait == "" ? HorizontalAlignment.Center : HorizontalAlignment.Right, VerticalAlignment = wait == "" ? VerticalAlignment.Center : VerticalAlignment.Bottom };
            // over the pages when it's time, a small notice while it waits; the title bar stays free either way
            updateToast = wait == "" ? new Border { Background = P.B("#0B0C10", 0.82), Child = card, Tag = "must:cover" } : card; mustShown303 = wait; Grid.SetRow(updateToast, 1); if (wait == "") Grid.SetRowSpan(updateToast, 2); shell.Children.Add(updateToast);
        }
        string mustShown303 = "", mustQuiet303 = ""; Border mustTrack303;
        void HoldMust303(int minutes) { mustHold303 = DateTime.UtcNow.AddMinutes(minutes); if (updateToast != null && shell != null) shell.Children.Remove(updateToast); updateToast = null; }
        void MustTick303()
        {
            if (updating) return; if (pendingUpdate == null || !pendingUpdate.Must) { mustTick303.Stop(); mustTick303 = null; return; } if (DateTime.UtcNow < mustHold303) return;
            string wait = MustWaitNow303(); if (wait == "") mustQuiet303 = ""; else if (wait == mustQuiet303) return; if (updateToast == null || wait != "window" && wait != mustShown303) { ShowMust303(); return; }
            if (wait != "" || mustCount303 == null || mustOff303) return; mustLeft303--; mustCount303.Text = "Starts in " + mustLeft303 + (mustLeft303 == 1 ? " second" : " seconds"); if (mustLeft303 <= 0) { mustOff303 = true; UpdateNow(); }
        }
        // called by UpdateNow: false = not now
        bool UpdateMayStart303()
        {
            string w = MustWaitNow303(); if (w == "record") { PartyToast("Stop the recording first, then update.", P.Orange); return false; }
            if (mustCount303 != null) mustCount303.Text = ""; if (pendingUpdate != null && pendingUpdate.Must && mustTrack303 != null) mustTrack303.Visibility = Visibility.Visible; return true;
        }
        // downloaded: true = install now. A needed update waits when the game was opened or a recording started meanwhile
        bool MayInstall303()
        {
            if (pendingUpdate == null) return true; string w = MustWaitNow303(); if (w == "record" || pendingUpdate.Must && w != "") { updating = false; mustHold303 = DateTime.MinValue; ShowUpdateToast(); return false; }
            if (pendingUpdate.Must) MustTried303(pendingUpdate.Ver); StopData303(); return true;
        }
        // The data update runs on the Python in this folder. Left running, its files can't be replaced and the installer gives up. Every file it writes
        // is swapped in whole, so stopping it loses nothing: the next start does it again.
        internal void StopData303()
        {
            var p = updater; if (SelfTest || p == null) return;
            try { if (p.HasExited) return; using (var k = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskkill.exe", "/PID " + p.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(5000); p.WaitForExit(3000); } catch (Exception ex) { HookError("stop data update", ex); }
        }
        // an update that failed: Timestream stays usable
        void UpdateFailed303()
        {
            if (pendingUpdate == null || !pendingUpdate.Must || toastRow == null) return; mustOff303 = true; if (toastRow.Children.OfType<FrameworkElement>().Any(x => Equals(x.Tag, "must:skip"))) return;
            foreach (var x in toastRow.Children.OfType<FrameworkElement>().Where(x => Equals(x.Tag, "must:wait")).ToList()) toastRow.Children.Remove(x); var b = U.Button("Use this version for now", () => HoldMust303(6 * 60)); b.Tag = "must:skip"; toastRow.Children.Add(b);
        }

        // ------------------------------------------------------------ Settings: keys
        // null when the three keys can go together, else why not
        internal static string KeysClash303(string show, string read, string record)
        {
            var k = new[] { show, read, record }.Select(x => (x ?? "").Replace(" ", "").ToUpperInvariant()).ToArray(); return k.Distinct().Count() == 3 ? null : "Two of the keys are the same. Pick a different key for each.";
        }
        string ChangeMatchHotkey303(string text)
        {
            if (text == "" || text == MatchHotkeyText() && matchHotkeyOk) return null; var h = new WindowInteropHelper(this).Handle; try { UnregisterHotKey(h, MATCH_HOTKEY_ID); } catch { }
            if (RegisterHotkeyText(h, text, MATCH_HOTKEY_ID)) { cfg["match_hotkey"] = text; matchHotkeyOk = true; return null; }
            matchHotkeyOk = RegisterHotkeyText(h, MatchHotkeyText(), MATCH_HOTKEY_ID); return text + " is already used by another program. Pick a different key.";
        }
        FrameworkElement KeyRow303(string label, string key, string def, Dictionary<string, object> v, string tip)
        {
            var row = new Grid { Margin = new Thickness(0, 6, 0, 2) }; row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); row.ColumnDefinitions.Add(new ColumnDefinition());
            var l = U.T(label, 13, P.Text); l.TextWrapping = TextWrapping.Wrap; l.VerticalAlignment = VerticalAlignment.Center; l.ToolTip = tip; row.Children.Add(l);
            var box = new TextBox { Text = Convert.ToString(v[key], CultureInfo.InvariantCulture), IsReadOnly = true, FontSize = 14, Cursor = Cursors.Hand, IsReadOnlyCaretVisible = false, Tag = "settings:key:" + key, ToolTip = tip + " Click, then press the key (with Ctrl / Alt / Shift if you like). Backspace puts " + def + " back." };
            var f = U.Field(box); Grid.SetColumn(f, 1); row.Children.Add(f); var hint = U.T("click, then press a key", 11.5, P.Dim2); hint.TextWrapping = TextWrapping.Wrap; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(hint, 2); row.Children.Add(hint);
            box.GotKeyboardFocus += (s, e) => hint.Text = "press the new key now…"; box.LostKeyboardFocus += (s, e) => hint.Text = "click, then press a key";
            box.PreviewKeyDown += (s, e) =>
            {
                var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k == Key.Escape || k == Key.Tab) return; e.Handled = true; if (k == Key.Back || k == Key.Delete) { box.Text = def; v[key] = def; return; }
                if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return;
                var m = Keyboard.Modifiers; var parts = new List<string>(); if ((m & ModifierKeys.Control) != 0) parts.Add("Ctrl"); if ((m & ModifierKeys.Alt) != 0) parts.Add("Alt"); if ((m & ModifierKeys.Shift) != 0) parts.Add("Shift");
                bool fkey = k >= Key.F1 && k <= Key.F24; if (parts.Count == 0 && !fkey && !(k >= Key.Insert && k <= Key.Down) && k != Key.Pause && k != Key.Scroll) { hint.Text = "a plain letter would block typing: add Ctrl or Alt"; return; }
                parts.Add(k.ToString()); box.Text = string.Join("+", parts); v[key] = box.Text; hint.Text = "saved when you press Save";
            };
            return row;
        }

        // ------------------------------------------------------------ Settings: recording
        // lines and pictures a second of "1080p60", "1080p30", "720p30"; anything else is the default
        internal static int[] RecQuality303(string q) { return q == "1080p30" ? new[] { 1080, 30 } : q == "720p30" ? new[] { 720, 30 } : new[] { 1080, 60 }; }
        static string RecHome303 { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Timestream"); } }
        string RecDir303 { get { string d = J.S(cfg, "record_folder"); return d != "" && Path.IsPathRooted(d) ? d : RecHome303; } }
        void RecSettings303(StackPanel sec, Dictionary<string, object> v, Func<string, bool, Action<bool>, CheckBox> tog, Func<string, string[], object[], string, Action<object>, UIElement> pills, Func<string, TextBlock> note)
        {
            if (!Rec303.Supported) { sec.Children.Add(note("This Windows version can't record a window (Windows 10, version 1903 or newer is needed). Your own recorder still works: Save this replay takes its video.")); return; }
            sec.Children.Add(pills("Video quality", new[] { "1080p, 60 fps", "1080p, 30 fps", "720p, 30 fps" }, new object[] { "1080p60", "1080p30", "720p30" }, Convert.ToString(v["record_quality"]), o => v["record_quality"] = o));
            sec.Children.Add(note("10 minutes take up to about 750 MB, 380 MB or 170 MB. A lower one is lighter on your PC."));
            var snd = tog("Record the game's sound (never your microphone or voice chat)", Convert.ToString(v["record_sound"]) != "False", b => v["record_sound"] = b); snd.Tag = "settings:recordSound"; sec.Children.Add(snd);
            Action<string, string, string, string> folder = (label, key, empty, pick) =>
            {
                var g = new Grid { Margin = new Thickness(0, 6, 0, 2), Tag = "settings:folder:" + key }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                var l = U.T(label, 13, P.Text); l.TextWrapping = TextWrapping.Wrap; l.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(l); var right = new StackPanel(); Grid.SetColumn(right, 1); g.Children.Add(right);
                Func<string> cur = () => Convert.ToString(v[key]); var path = U.T(cur() == "" ? empty : cur(), 12.5, P.Dim); path.TextWrapping = TextWrapping.Wrap; right.Children.Add(path); var r = U.Wrap(); r.Margin = new Thickness(0, 4, 0, 0);
                var ch = U.Button("Choose…", () => { if (SelfTest) return; using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = pick, SelectedPath = cur() != "" ? cur() : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) { if (!Fight303.ClipOk(d.SelectedPath + "\\", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))) { path.Text = "That folder belongs to a game or launcher. Pick another one."; path.Foreground = P.Orange; return; } v[key] = d.SelectedPath; path.Text = d.SelectedPath; path.Foreground = P.Dim; } });
                ch.Margin = new Thickness(0, 0, 6, 0); r.Children.Add(ch); r.Children.Add(U.Button(key == "record_folder" ? "Use the default" : "None", () => { v[key] = ""; path.Text = empty; path.Foreground = P.Dim; })); right.Children.Add(r); sec.Children.Add(g);
            };
            folder("Saved replays go to", "record_folder", RecHome303, "Where Timestream saves the replays it records."); folder("Recordings of your own recorder", "clips_folder", "None picked", "The folder your recorder saves to. Timestream looks at names and dates in it, nothing else.");
            sec.Children.Add(note("With a folder picked, each game shows the recordings made while it was played."));
        }

        void Release303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", not " + b); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(all));
            step("3.0.3 required update: which versions, when it waits, and never a dead end", () =>
            {
                string min = "Notes\n<!-- timestream:min=3.0.4 -->"; eq("older", UpdateKind303(min, "3.0.5", "3.0.3"), "required"); eq("new enough", UpdateKind303(min, "3.0.5", "3.0.4"), "optional"); eq("no mark", UpdateKind303("Notes", "3.0.5", "3.0.3"), "optional"); eq("same", UpdateKind303(min, "3.0.4", "3.0.4"), "");
                eq("asks for more than there is", UpdateKind303("timestream:min=9.0.0", "3.0.5", "3.0.3"), "optional"); eq("broken", UpdateKind303("timestream:min=x", "3.0.5", "3.0.3") + UpdateKind303(null, "x", "3.0.3"), "optional"); eq("waits", MustWait303(true, true, true) + " " + MustWait303(false, true, true) + " " + MustWait303(false, false, true) + "|" + MustWait303(false, false, false), "game record window|");
                var kp = pendingUpdate; var kh = mustHold303; object kt = J.G(state, "mustTried"); var kc = updateToast; try
                {
                    pendingUpdate = new UpdateInfo { Ver = "99.0.0", Page = "https://github.com/", Must = true }; mustHold303 = DateTime.MinValue; state.Remove("mustTried"); Func<string, int> tags = t => updateToast == null ? 0 : all(updateToast).OfType<FrameworkElement>().Count(x => Equals(x.Tag, t));
                    ShowUpdateToast(); eq("over the pages", updateToast.Tag, "must:cover"); eq("buttons", tags("must:now") + " " + tags("must:wait") + " " + tags("must:skip"), "1 1 0"); UpdateFailed303(); eq("after a failure", tags("must:now") + " " + tags("must:wait") + " " + tags("must:skip"), "1 0 1");
                    MustTried303("99.0.0"); MustTried303("99.0.0"); eq("tries", MustTries303("99.0.0") + " " + MustTries303("99.0.1"), "2 0"); ShowUpdateToast(); eq("no longer by itself", tags("must:skip") + " " + (mustCount303 == null), "1 True"); HoldMust303(10); eq("put off", updateToast == null, true); ShowUpdateToast(); eq("stays off", updateToast == null, true); int k0 = MustTries303("99.0.0"); eq("installs", MayInstall303() + " " + (MustTries303("99.0.0") - k0), "True 1");
                }
                finally { if (updateToast != null) shell.Children.Remove(updateToast); updateToast = kc; pendingUpdate = kp; mustHold303 = kh; if (kt == null) state.Remove("mustTried"); else state["mustTried"] = kt; SaveState(); }
            });
            step("3.0.3 settings: three keys, recording quality and folders", () =>
            {
                eq("fine", KeysClash303("F8", "F9", "F10"), ""); eq("same", KeysClash303("F8", "f8", "F10") != null && KeysClash303("Ctrl+K", "F9", "ctrl + k") != null, true); eq("quality", string.Join(",", RecQuality303("720p30")) + " " + string.Join(",", RecQuality303("1080p30")) + " " + string.Join(",", RecQuality303("?")), "720,30 1080,30 1080,60");
                eq("leftovers", RecLeft303("2026-12-24 21-05 Hela.mp4.part", 30) + " " + RecLeft303("2026-12-24 21-05 Hela.mp4.part", 2) + " " + RecLeft303("holiday.mp4.part", 99), "True False False");
                eq("size 720", string.Join("x", Rec303.SizeFor(1680, 1050, 720)), "1152x720"); ShowSettings(); try { var l = all(lastDialog).OfType<FrameworkElement>().Select(x => Convert.ToString(x.Tag)).ToList(); foreach (var t in new[] { "settings:key:hotkey", "settings:key:match_hotkey", "settings:key:record_hotkey" }.Concat(Rec303.Supported ? new[] { "settings:recordSound", "settings:folder:record_folder", "settings:folder:clips_folder" } : new string[0])) if (!l.Contains(t)) throw new Exception("missing in Settings: " + t); eq("nothing changed yet", settingsDirty(), false); } finally { lastDialog.Close(); }
            });
        }
    }
}
