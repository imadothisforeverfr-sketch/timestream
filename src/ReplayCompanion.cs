// Timestream - 1.6.8 Phase 3: Replay Companion View.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   Your own recording of a game (optional): replays.json saved[id].videoPath, a path YOU pick in a file dialog. Timestream never
//   copies the video, and refuses any file inside a game, Steam or launcher folder. BACK UP keeps the path only.
//   Times in your replay notes (3:40, 1:02:03) are links: with a video attached they open it at that time in a small player;
//   without one they copy "3:40 · Replay ID <code>" for the in-game replay (Career → Replays) and highlight that note.
//   MATCH: ⏱ on a game row opens a quick note box (time + what happened). Adding a note saves the replay to your list (★):
//   notes live with the saved replay, so the code is kept with them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        static readonly Regex stampRx = new Regex(@"(?<![\d:])(?:\d{1,2}:)?\d{1,2}:[0-5]\d(?![\d:])");
        static readonly string[] videoExt = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm" };
        string markAdd = "", markHi = "";
        internal string stampLast = "";   // self-test: what the last time click did ("seek:220" / "copy:3:40 · Replay ID …")

        internal static List<string> StampsIn(string text) { return stampRx.Matches(text ?? "").Cast<Match>().Select(m => m.Value).ToList(); }

        // "" when the file can be attached, else why not (pure apart from File.Exists)
        internal static string ReplayVideoRefused(string path)
        {
            path = (path ?? "").Trim();
            if (path == "" || !System.IO.Path.IsPathRooted(path)) return "Pick a video file.";
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (!videoExt.Contains(ext)) return "That isn't a video file (mp4, m4v, mov, wmv, avi, mkv, webm).";
            // folders that belong to the game or a launcher are never used; recorders name a folder in Videos after the game, and that one is fine
            if (!Fight303.ClipOk((System.IO.Path.GetDirectoryName(path) ?? "") + "\\", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)))
                return "That folder belongs to a game or launcher. Timestream never uses files there: pick a recording you saved yourself (for example in Videos).";
            if (!System.IO.File.Exists(path)) return "That file isn't there any more.";
            return "";
        }
        string VideoOf(string id) { return J.S(J.G(ReplaySaved, id), "videoPath"); }

        // the saved entry for a game (saves the replay to your list when it isn't saved yet)
        Dictionary<string, object> SavedEntry(string id)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>;
            if (v != null) return v;
            var r = LiveList().FirstOrDefault(x => x.Id == id);
            if (r == null)   // 3.0.3: an older game of yours, no longer in the short list
            {
                var g = OwnGame206(id); if (g == null) return null; Func<string, int> n = k => { double x = g.Num(k); return double.IsNaN(x) ? 0 : (int)x; };
                r = new LiveMatchRow { Id = id, T = g.T, Dur = g.Dur, Map = g.Map, Mode = g.Mode, Hero = g.Hero, Out = g.Won == true ? "win" : g.Won == false ? "loss" : "", K = n("k"), D = n("d"), A = n("a") };
            }
            ToggleSavedQuiet(r);
            return J.G(ReplaySaved, id) as Dictionary<string, object>;
        }
        void ToggleSavedQuiet(LiveMatchRow r)
        {
            ReplaySaved[r.Id] = new Dictionary<string, object> { { "code", CodeFor(r.Id) }, { "t", r.T }, { "map", r.Map }, { "mode", r.Mode }, { "hero", r.Hero }, { "out", r.Out }, { "k", r.K }, { "d", r.D }, { "a", r.A }, { "note", "" }, { "tags", new object[0] } };
        }

        internal bool AttachVideo(string id, string path, out string why)
        {
            why = ReplayVideoRefused(path);
            if (why != "") return false;
            var v = SavedEntry(id); if (v == null) { why = "That game isn't in your list."; return false; }
            v["videoPath"] = System.IO.Path.GetFullPath(path.Trim()); v.Remove("videoStart");
            SaveReplays(); return true;
        }
        void PickVideo(string id)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick your own recording of this game", CheckFileExists = true,
                Filter = "Videos|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|All files|*.*", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) };
            if (dlg.ShowDialog(this) != true) return;
            string why;
            if (AttachVideo(id, dlg.FileName, out why)) { PartyToast("Video attached: " + System.IO.Path.GetFileName(dlg.FileName)); RenderLive(); }
            else SetLiveNote(why, P.Orange);
        }
        void RemoveVideo(string id)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            v.Remove("videoPath"); v.Remove("videoStart"); SaveReplays(); RenderLive();
        }

        // ------------------------------------------------------------ 3.0.3: save a replay for good. The game keeps its replays for the season only. Press the button,
        // go to the game and play the replay: Rec303 records the game's window from the moment it is in front until F10, Stop, the game closes or 45 minutes.
        // It starts within 15 minutes of the press, never later, so a match you play afterwards isn't recorded.
        // Your own recorder works too: the first new recording of a minute or more that is finished within 4 hours is attached. One game at a time.
        const double keepWait303 = 4 * 3600; bool keepBusy303;
        string KeepFor303 { get { double f = J.N(cfg, "keep_from"); return f > 0 && UnixNow() - f < keepWait303 ? J.S(cfg, "keep_id") : ""; } }
        void SetKeep303(string id) { if (id == "") { cfg.Remove("keep_id"); cfg.Remove("keep_from"); } else { cfg["keep_id"] = id; cfg["keep_from"] = UnixNow(); } if (!SelfTest) try { WriteCfg(); } catch (Exception ex) { HookError("save a replay", ex); } }
        void StartKeep303(string id)
        {
            if (SavedEntry(id) == null) { SetLiveNote("That game isn't in your list.", P.Orange); return; }
            SaveReplays(); SetKeep303(id); string code = CodeFor(id); if (code == "") code = J.S(J.G(ReplaySaved, id), "code");
            if (code != "" && !SelfTest) try { Clipboard.SetText(code); } catch { code = ""; }
            SetLiveNote(Rec303.Supported ? "Now go to the game and play the replay" + (code != "" ? " (its Replay ID is copied)" : "") + ". Recording starts there by itself; " + RecKey303 + " stops it."
                : "Play the replay in the game and record it with your recorder" + (code != "" ? " (its Replay ID is copied)" : "") + ". When you stop, the video is attached to this game.", P.Green);
            RecTimer303();
        }

        const double recWait303 = 15 * 60, recMax303 = 45 * 60; const int REC_HOTKEY_ID = 0x5245; Rec303 rec303; string recId303 = ""; DispatcherTimer recTick303; TextBlock recText303; bool recHook303;
        string RecKey303 { get { var t = J.S(cfg, "record_hotkey"); return t == "" ? "F10" : t; } }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        // the game itself: its whole title, not a web page or a folder with that name
        internal static bool RecWindow303(string title, string cls) { return string.Equals((title ?? "").Replace(" ", ""), "MarvelRivals", StringComparison.OrdinalIgnoreCase) && cls != "CabinetWClass" && cls != "ExploreWClass" && !(cls ?? "").StartsWith("Chrome_", StringComparison.Ordinal) && !(cls ?? "").StartsWith("Mozilla", StringComparison.Ordinal); }
        static string ClassOf303(IntPtr h) { var s = new System.Text.StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }
        // "record" now, "wait" for the game's window, or "" = nothing to do
        internal static string RecDue303(double secsSincePress, bool gameInFront, bool recording) { return recording || double.IsNaN(secsSincePress) || secsSincePress < 0 || secsSincePress > recWait303 ? "" : gameInFront ? "record" : "wait"; }
        internal static string RecName303(DateTime t, string hero, string map) { string n = t.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture) + " " + (hero + " " + map).Trim(); foreach (char c in System.IO.Path.GetInvalidFileNameChars()) n = n.Replace(c, ' '); return Regex.Replace(n, " +", " ").Trim(); }
        // an unfinished recording of ours, left by a crash or a power cut: it can't be played. Never another program's file
        internal static bool RecLeft303(string name, double hours) { return hours > 24 && Regex.IsMatch(name, @"^\d{4}-\d\d-\d\d \d\d-\d\d( .*)?\.mp4\.part$"); }
        static string RecClock303(double s) { return (int)(s / 60) + ":" + ((int)s % 60).ToString("00"); }

        void RecTimer303()
        {
            if (SelfTest || recTick303 != null || !Rec303.Supported) return; recTick303 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            recTick303.Tick += (s, e) => { try { RecTick303(); } catch (Exception ex) { HookError("recorder", ex); } }; recTick303.Start();
        }
        void RecTick303()
        {
            if (rec303 != null) { if (recText303 != null) recText303.Text = "● Recording " + RecClock303(rec303.Seconds); if (rec303.Seconds > recMax303) rec303.Stop(); return; }
            string id = KeepFor303; var fg = GetForegroundWindow(); string due = id == "" ? "" : RecDue303(UnixNow() - J.N(cfg, "keep_from"), GameUp() && RecWindow303(WindowTitle(fg), ClassOf303(fg)), false);
            if (due == "") { recTick303.Stop(); recTick303 = null; RenderLive(); } else if (due == "record") StartRec303(id, fg);
        }
        void StartRec303(string id, IntPtr window)
        {
            string dir = RecDir303; SetKeep303("");
            try { System.IO.Directory.CreateDirectory(dir); if (new System.IO.DriveInfo(System.IO.Path.GetPathRoot(dir)).AvailableFreeSpace < 5L << 30) { SetLiveNote("Not recorded: less than 5 GB are free on that disk.", P.Orange); return; } }
            catch (Exception ex) { SetLiveNote("Not recorded: " + ex.Message, P.Orange); return; }
            try { foreach (var f in System.IO.Directory.GetFiles(dir, "*.mp4.part")) if (RecLeft303(System.IO.Path.GetFileName(f), (DateTime.Now - System.IO.File.GetLastWriteTime(f)).TotalHours)) System.IO.File.Delete(f); } catch (Exception ex) { HookError("recorder", ex); }
            var v = J.G(ReplaySaved, id); double t = J.N(v, "t"); var when = t > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime() : DateTime.Now; string hero = J.S(v, "hero"), nm = RecName303(when, hero == "" ? "" : HeroNameOf(hero), MapName(J.S(v, "map"))), path = System.IO.Path.Combine(dir, nm + ".mp4");
            for (int i = 2; System.IO.File.Exists(path); i++) path = System.IO.Path.Combine(dir, nm + " (" + i + ").mp4");
            var hw = new WindowInteropHelper(this).Handle; if (!recHook303) { recHook303 = true; HwndSource.FromHwnd(hw).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) => { if (msg == 0x0312 && w.ToInt64() == REC_HOTKEY_ID) { handled = true; StopRec303(); } return IntPtr.Zero; }); }
            RegisterHotkeyText(hw, RecKey303, REC_HOTKEY_ID); recId303 = id; var q = RecQuality303(J.S(cfg, "record_quality")); var r = rec303 = new Rec303 { Lines = q[0], WantSound = J.S(cfg, "record_sound") != "False" }; r.Done += x => Dispatcher.BeginInvoke(new Action(() => EndRec303(x, path))); r.Start(window, path + ".part", q[1]); RenderLive();
        }
        void StopRec303() { if (rec303 != null) rec303.Stop(); }
        // finished: the video gets its name only now, so a broken one is never taken for a good one
        void EndRec303(Rec303 r, string path)
        {
            if (rec303 != r) return; rec303 = null; string id = recId303, part = path + ".part"; recId303 = ""; recText303 = null; try { UnregisterHotKey(new WindowInteropHelper(this).Handle, REC_HOTKEY_ID); } catch { }
            try
            {
                if (r.Error != null || r.Seconds < 5) { if (System.IO.File.Exists(part)) System.IO.File.Delete(part); SetLiveNote(r.Error != null ? "The recording didn't work: " + r.Error : "Stopped right away, so nothing was kept.", P.Orange); return; }
                System.IO.File.Move(part, path); TakeKeep303(id, path); if (r.WantSound && !r.Sound) PartyToast("Saved without sound: Windows didn't let Timestream record the game's sound.", P.Orange);
            }
            catch (Exception ex) { HookError("recorder", ex); SetLiveNote("The recording couldn't be saved: " + ex.Message, P.Orange); }
        }
        // closing Timestream while it records: the video is finished first
        void QuitRec303() { var r = rec303; if (r == null) return; string p = r.Path; r.Stop(); if (r.Wait(8000)) EndRec303(r, p.Substring(0, p.Length - 5)); }
        // the finished recording to take, or null: started at most 15 minutes before the button, a minute or longer, and untouched for 20 seconds
        internal static Fight303.Clip KeepPick303(IEnumerable<Fight303.Clip> all, double from, double now, ICollection<string> used)
        {
            return all.Where(c => !double.IsNaN(c.From) && c.From > from - 900 && c.To > from && c.To - c.From >= 60 && now - c.To >= 20 && !used.Contains(c.Path)).OrderBy(c => c.To).FirstOrDefault();
        }
        // a recorder still has it open for writing: not finished
        static bool Finished303(string path) { try { using (new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read)) return true; } catch (System.IO.IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        void KeepTick303()
        {
            if (rec303 != null || keepBusy303 || J.S(cfg, "keep_id") == "") return; RecTimer303(); string id = KeepFor303; if (id == "") { SetKeep303(""); RenderLive(); return; }
            double from = J.N(cfg, "keep_from"); string own = ClipsDir303, vid = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            var used = new HashSet<string>(ReplaySaved.Values.Select(x => J.S(x, "videoPath")).Where(x => x != ""), StringComparer.OrdinalIgnoreCase); keepBusy303 = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                Fight303.Clip c = null; try { var l = Fight303.Scan(vid, vid, videoExt); if (own != "") l.AddRange(Fight303.Scan(own, vid, videoExt)); c = KeepPick303(l, from, UnixNow(), used); if (c != null && !Finished303(c.Path)) c = null; } catch (Exception ex) { HookError("save a replay", ex); }
                Dispatcher.BeginInvoke(new Action(() => { keepBusy303 = false; if (c != null && KeepFor303 == id) TakeKeep303(id, c.Path); }));
            });
        }
        void TakeKeep303(string id, string path)
        {
            string why; SetKeep303(""); if (AttachVideo(id, path, out why)) SetLiveNote("Replay saved with its game: " + System.IO.Path.GetFileName(path) + ". Keep the file where it is.", P.Green); else SetLiveNote(why, P.Orange);
        }
        // where the game starts in the attached video: the loading screen and the menus before it
        double VideoStart303(string id, string path) { if (!string.Equals(path, VideoOf(id), StringComparison.OrdinalIgnoreCase)) return 0; double s = J.N(J.G(ReplaySaved, id), "videoStart"); return s > 0 ? s : 0; }

        // a time was clicked: seek your video, else copy the time + Replay ID for the in-game replay
        internal void ClickStamp(string id, string at)
        {
            string st = NormalizeStamp(at); if (st == "") return;
            int sec = StampSec(st); string vid = VideoOf(id);
            if (vid != "" && System.IO.File.Exists(vid))
            {
                stampLast = "seek:" + sec; markHi = id + "|" + st;
                if (!SelfTest) OpenReplayPlayer(id, vid, sec + (int)VideoStart303(id, vid));
                return;
            }
            double inClip; var clip = vid == "" ? ClipAt303(id, sec, out inClip) : null; if (clip != null) { ClipAt303(id, sec, out inClip); stampLast = "clip:" + (int)inClip; markHi = id + "|" + st; if (!SelfTest) OpenReplayPlayer(id, clip.Path, (int)inClip); return; }   // 3.0.3: a recording from the folder you picked
            string code = CodeFor(id); if (code == "") code = J.S(J.G(ReplaySaved, id), "code");
            string text = st + (code != "" ? " · Replay ID " + code : "");
            stampLast = "copy:" + text; markHi = id + "|" + st;
            if (!SelfTest)
            {
                try { Clipboard.SetText(text); SetLiveNote("Copied " + text + (vid != "" ? " (the attached video isn't there any more)" : "") + ". In Marvel Rivals: Career → Replays → enter the code, then jump to " + st + ".", P.Green); }
                catch { SetLiveNote("Couldn't copy, the clipboard is busy. Try again.", P.Orange); }
            }
            RenderLive();
        }

        // note text with its times as links
        TextBlock StampText(string text, string id, double size, Brush fg)
        {
            var tb = new TextBlock { FontSize = size, Foreground = fg, TextWrapping = TextWrapping.Wrap, Tag = "marks:text" };
            int at = 0; text = text ?? "";
            if (!stampRx.IsMatch(text)) { tb.Text = text; return tb; }   // plain text keeps TextBlock.Text (the self-test and search read it)
            foreach (Match m in stampRx.Matches(text))
            {
                if (m.Index > at) tb.Inlines.Add(new Run(text.Substring(at, m.Index - at)));
                string st = m.Value;
                var hl = new Hyperlink(new Run(st)) { Foreground = P.Yellow, ToolTip = VideoOf(id) != "" ? "Play your video from " + st : "Copy " + st + " + the Replay ID for the in-game replay" };
                hl.Click += (s, e) => ClickStamp(id, st);
                tb.Inlines.Add(hl); at = m.Index + m.Length;
            }
            if (at < text.Length) tb.Inlines.Add(new Run(text.Substring(at)));
            return tb;
        }
        FrameworkElement StampChip(string id, string st)
        {
            bool hi = markHi == id + "|" + st;
            var t = U.T("⏱ " + st, 12, hi ? P.Black : P.Yellow, FontWeights.SemiBold);
            var b = new Border { Child = t, Background = hi ? (Brush)P.Yellow : Brushes.Transparent, CornerRadius = new CornerRadius(3), Padding = new Thickness(3, 0, 3, 0),
                Cursor = Cursors.Hand, Tag = hi ? "marks:hi" : "marks:at:" + st, VerticalAlignment = VerticalAlignment.Top,
                ToolTip = VideoOf(id) != "" ? "Play your video from " + st : "Copy " + st + " + the Replay ID for the in-game replay" };
            U.Click(b, () => ClickStamp(id, st));
            return b;
        }

        UIElement VideoLine(string id)
        {
            var row = U.Wrap(); row.Tag = "replay:video"; row.Margin = new Thickness(0, 2, 0, 2);
            string vid = VideoOf(id);
            if (vid == "")
            {
                var b = U.Button("▶ Attach my video", () => PickVideo(id)); b.Tag = "replay:attach";
                b.ToolTip = "Your own recording of this game (for example from your recorder or Windows Game Bar). Only its path is kept; Timestream never copies it.";
                row.Children.Add(b);
                if (rec303 != null && recId303 == id)
                {
                    var w = recText303 = U.T("● Recording " + RecClock303(rec303.Seconds), 12, P.Red, FontWeights.SemiBold); w.Tag = "replay:recording"; w.VerticalAlignment = VerticalAlignment.Center; w.Margin = new Thickness(8, 0, 6, 0); row.Children.Add(w);
                    row.Children.Add(U.Button("■ Stop (" + RecKey303 + ")", StopRec303));
                }
                else if (KeepFor303 == id)
                {
                    bool soon = Rec303.Supported && UnixNow() - J.N(cfg, "keep_from") <= recWait303;
                    var w = U.T(soon ? "Play the replay in the game: recording starts when the game is in front, " + RecKey303 + " stops it." : "Waiting for your own recording of this replay…", 12, P.Yellow); w.TextWrapping = TextWrapping.Wrap; w.Tag = "replay:keeping"; w.VerticalAlignment = VerticalAlignment.Center; w.Margin = new Thickness(8, 0, 6, 0); row.Children.Add(w);
                    row.Children.Add(U.Button("Cancel", () => { SetKeep303(""); RenderLive(); }));
                }
                else
                {
                    var k = U.Button("● Save this replay", () => StartKeep303(id)); k.Tag = "replay:keep"; k.Margin = new Thickness(8, 0, 0, 0);
                    k.ToolTip = "The game keeps replays for the season only. Press this and play the replay in the game. Timestream records the game's window and sound, nothing else, into the folder set in Settings > Recording. Your own recorder works too: its finished video, a minute or longer, is attached."; row.Children.Add(k);
                }
            }
            else
            {
                bool there = System.IO.File.Exists(vid);
                var t = U.T((there ? "▶ " : "⚠ ") + System.IO.Path.GetFileName(vid) + (there ? "" : "  (not there any more)"), 12, there ? P.Text : P.Orange);
                t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 8, 0); t.ToolTip = vid; row.Children.Add(t);
                if (there) row.Children.Add(U.Button("PLAY", () => OpenReplayPlayer(id, vid, 0)));
                row.Children.Add(U.Button("Change", () => PickVideo(id)));
                var rm = U.Button("Remove", () => RemoveVideo(id)); rm.Tag = "replay:unattach"; row.Children.Add(rm);
            }
            return row;
        }

        // MATCH: the quick note box under a game row
        FrameworkElement QuickMarkButton(string id)
        {
            var b = U.T(markAdd == id ? " ⏱▾" : " ⏱", 12, P.Dim2); b.VerticalAlignment = VerticalAlignment.Center;
            var w = new Border { Child = b, Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = "marks:add:" + id, Padding = new Thickness(2, 0, 2, 0),
                ToolTip = "Timestamped notes for this game: time in the replay + what happened. Times become links to your video or the in-game replay." };
            U.Click(w, () => { markAdd = markAdd == id ? "" : id; RenderLive(); });
            return w;
        }
        UIElement QuickMarks(string id)
        {
            var box = new StackPanel { Margin = new Thickness(34, 2, 0, 6), Tag = "marks:quick:" + id };
            var v = J.G(ReplaySaved, id);
            foreach (var x in J.A(v, "marks").OrderBy(x => StampSec(J.S(x, "at"))))
            {
                var r = U.Row(StampChip(id, J.S(x, "at")), DeathChip(J.S(x, "dc")), StampText("  " + J.S(x, "n"), id, 12, P.Text)); r.Margin = new Thickness(-3, 0, 0, 1); box.Children.Add(r);
            }
            var at = new TextBox { Width = 72, FontSize = 13, ToolTip = "Time in the replay, like 3:40 or 1:02:03", Tag = "marks:quick:at" };
            var nt = new TextBox { Width = 300, FontSize = 13, MaxLength = 160, Tag = "marks:quick:n", ToolTip = "What happened (times you type, like 6:10, become links too)" };
            var dc = new ComboBox { FontSize = 13, MinWidth = 180, Tag = "marks:quick:dc", ToolTip = "Optional: if this note is a death, why you died. It counts in your Impact Score and shows on Ranked, under Why you died." };   // 1.6.8 Phase 5
            dc.Items.Add(new ComboBoxItem { Content = "(not a death)", Tag = "" });
            foreach (var k in DeathKinds) dc.Items.Add(new ComboBoxItem { Content = MomentLabel(k), Tag = k });
            dc.SelectedIndex = 0;
            Action add = () =>
            {
                string st = NormalizeStamp(at.Text), n = (nt.Text ?? "").Trim();
                if (st == "" || n == "") { SetLiveNote("Type a time like 3:40 and a note.", P.Orange); return; }
                bool was = ReplaySaved.ContainsKey(id);
                var e = SavedEntry(id); if (e == null) return;
                var mk = new Dictionary<string, object> { { "at", st }, { "n", n } };
                string dk = (string)((ComboBoxItem)dc.SelectedItem).Tag; if (dk != "") mk["dc"] = dk;
                var l = J.A(e, "marks").ToList(); l.Add(mk); e["marks"] = l.Take(50).ToArray();
                SaveReplays(); if (dk != "") ScheduleLocalRebuild();   // a death cause moves the Impact Score and HOW YOU DIE
                if (!was) PartyToast("Note added. The replay is saved to your list (★) with it.");
                RenderLive();
            };
            nt.KeyDown += (s, e) => { if (e.Key == Key.Enter) { add(); e.Handled = true; } };
            at.KeyDown += (s, e) => { if (e.Key == Key.Enter) { nt.Focus(); e.Handled = true; } };
            var row = U.Wrap(); row.Margin = new Thickness(-5, 4, 0, 0);
            var addB = U.Button("+ Add", add); addB.Tag = "marks:quick:save";
            foreach (var el in new FrameworkElement[] { U.Field(at), U.Field(nt), dc, addB, U.Button("Close", () => { markAdd = ""; RenderLive(); }) }) { el.Margin = new Thickness(5, 0, 1, 4); row.Children.Add(el); }
            box.Children.Add(row);
            var vl = (FrameworkElement)VideoLine(id); vl.Margin = new Thickness(-5, 0, 0, 2); box.Children.Add(vl);
            box.Children.Add(EventsBox(id));   // 1.6.8 Phase 6: pasted / typed event list with win swing
            var hint = U.T(ReplaySaved.ContainsKey(id) ? "Click a time to " + (VideoOf(id) != "" ? "play your video from there." : "copy it with the Replay ID for the in-game replay.")
                : "Adding a note saves this replay to your list (★), so the code stays with your notes.", 11.5, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; box.Children.Add(hint);
            return box;
        }

        FrameworkElement DeathChip(string dc)
        {
            if (string.IsNullOrEmpty(dc) || !DeathKinds.Contains(dc)) return new Border();
            var c = U.Chip("☠ " + MomentLabel(dc).Replace("Death: ", ""), P.Red, P.Panel2, null, 11); c.Margin = new Thickness(4, 0, 0, 0); c.Tag = "marks:dc:" + dc; return c;
        }

        // a small player for YOUR recording: opens at the clicked time; your notes on the side jump inside it
        Window replayPlayer; MediaElement replayMedia;
        void OpenReplayPlayer(string id, string path, int sec)
        {
            if (replayPlayer != null && replayPlayer.IsLoaded && replayMedia != null && replayMedia.Source != null && string.Equals(replayMedia.Source.LocalPath, path, StringComparison.OrdinalIgnoreCase))
            {
                replayMedia.Position = TimeSpan.FromSeconds(sec); replayMedia.Play(); replayPlayer.Activate(); return;
            }
            if (replayPlayer != null) try { replayPlayer.Close(); } catch { }
            StackPanel sp; var w = MakeDialog(this, "Replay", System.IO.Path.GetFileName(path) + " · your own file, played here only", 900, out sp);
            var me = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true, Height = 480, Stretch = Stretch.Uniform, Source = new Uri(path) };
            var clock = U.T("0:00", 13, P.Text, FontWeights.SemiBold); clock.FontFamily = P.Mono; clock.VerticalAlignment = VerticalAlignment.Center;
            var bar = new Slider { Minimum = 0, Maximum = 1, Width = 420, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            bool dragging = false, playing = true;
            bar.PreviewMouseDown += (s, e) => dragging = true;
            bar.PreviewMouseUp += (s, e) => { dragging = false; me.Position = TimeSpan.FromSeconds(bar.Value); };
            Func<double, string> fmt = s => { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00"); };
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            tick.Tick += (s, e) => { if (!dragging) bar.Value = Math.Min(bar.Maximum, me.Position.TotalSeconds); clock.Text = fmt(me.Position.TotalSeconds); };
            me.MediaOpened += (s, e) => { if (me.NaturalDuration.HasTimeSpan) bar.Maximum = me.NaturalDuration.TimeSpan.TotalSeconds; me.Position = TimeSpan.FromSeconds(sec); tick.Start(); };
            me.MediaFailed += (s, e) =>
            {
                tick.Stop(); w.Close();
                SetLiveNote("Windows can't play this file inside Timestream, so it opens in your own video player: jump to " + fmt(sec) + " there.", P.Orange);
                try { System.Diagnostics.Process.Start(path); } catch { }
            };
            Button0 playB = null;
            playB = new Button0(U.Button("❚❚", () => { if (playing) me.Pause(); else me.Play(); playing = !playing; ((TextBlock)FindText(playB.B)).Text = playing ? "❚❚" : "▶"; }));
            var ctl = U.Row(U.Button("−10 s", () => me.Position = me.Position - TimeSpan.FromSeconds(10)), playB.B, U.Button("+10 s", () => me.Position = me.Position + TimeSpan.FromSeconds(10)), bar, clock);
            ctl.Margin = new Thickness(-5, 8, 0, 6);
            if (string.Equals(path, VideoOf(id), StringComparison.OrdinalIgnoreCase))
            {
                var sb = U.Button("Game starts here", () => { var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return; v["videoStart"] = Math.Round(me.Position.TotalSeconds, 1); SaveReplays(); PartyToast("Set: the game starts at " + fmt(me.Position.TotalSeconds) + " in this video."); });
                sb.ToolTip = "Press this when the match clock starts. The times in your notes then open the right moment."; ctl.Children.Add(sb);
            }
            sp.Children.Add(new Border { Child = me, Background = Brushes.Black });
            sp.Children.Add(ctl);
            var marks = J.A(J.G(ReplaySaved, id), "marks").OrderBy(x => StampSec(J.S(x, "at"))).ToList();
            if (marks.Count > 0)
            {
                var ml = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                foreach (var x in marks)
                {
                    string st = J.S(x, "at"), n = J.S(x, "n");
                    var c = U.Chip("⏱ " + st + "  " + (n.Length > 40 ? n.Substring(0, 40) + "…" : n), P.Text, P.Panel2, null, 11.5); c.Cursor = Cursors.Hand; c.Margin = new Thickness(0, 0, 6, 4);
                    U.Click(c, () => { me.Position = TimeSpan.FromSeconds(StampSec(st) + VideoStart303(id, path)); me.Play(); playing = true; });
                    ml.Children.Add(c);
                }
                sp.Children.Add(ml);
            }
            w.Closed += (s, e) => { tick.Stop(); try { me.Stop(); me.Close(); } catch { } if (replayPlayer == w) { replayPlayer = null; replayMedia = null; } };
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); else if (e.Key == Key.Space) { if (playing) me.Pause(); else me.Play(); playing = !playing; e.Handled = true; } };
            replayPlayer = w; replayMedia = me;
            w.Show(); me.Play();
        }
        class Button0 { public Border B; public Button0(Border b) { B = b; } }
        static TextBlock FindText(DependencyObject d)
        {
            if (d is TextBlock) return (TextBlock)d;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { var t = FindText(c); if (t != null) return t; }
            return null;
        }
    }
}
