// 2.0.6: everything that can happen by itself does (user, 2026-12-22: "everything should be automatic").
// - The optional collector starts when Marvel Rivals opens and ends by itself when the game closes (its --with-game). Timestream
//   only looks at which programs are running, by name.
// - Replay files you export from RivalsData's viewer are picked up from your Downloads folder: only files named replay*.json,
//   copied to the imports folder (your download stays where it is).
// - Start with Windows, in the tray: a shortcut in your Startup folder. Off until you turn it on in Settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ the collector
        internal const int CollectorAlready206 = 3;   // its exit code when another one is already watching
        Process collector206; DispatcherTimer auto206; DateTime collectorTry206 = DateTime.MinValue, dlScan206 = DateTime.MinValue, dlRetry206 = DateTime.MinValue;
        int collectorFails206; bool collectorOther206; string collectorErr206 = "";

        internal bool CollectorAuto206 { get { return CollectorOn205 && J.S(cfg, "collector_auto") != "False"; } }
        // the collector's folder: "collector_path" in config.json, else the folder next to this one, else the one the Install button made
        // (Install206.cs). "" = not on this PC
        internal static string FindCollector206(string set, string root)
        {
            foreach (var d in new[] { set, Path.Combine(root, "..", "Timestream-Collector"), CollectorHome206 })
                try { if (CollectorPy206(d) != "") return Path.GetFullPath(d); } catch { }
            return "";
        }
        string CollectorDir206 { get { return FindCollector206(J.S(cfg, "collector_path"), root); } }
        // start now? Not twice, not more than every 60 s, and after 3 failures not again until the game was closed
        internal static bool StartDue206(bool on, bool gameUp, bool running, int fails, double secsSinceTry) { return on && gameUp && !running && fails < 3 && secsSinceTry >= 60; }

        void StartAuto206()
        {
            if (SelfTest || auto206 != null) return;
            auto206 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            auto206.Tick += (s, e) => { try { CollectorTick206(); } catch (Exception ex) { HookError("collector start", ex); } try { RankTick303(); } catch (Exception ex) { HookError("rank reading", ex); } try { DownloadsTick206(); } catch (Exception ex) { HookError("replay pick up", ex); } try { KeepTick303(); } catch (Exception ex) { HookError("save a replay", ex); } };
            auto206.Start();
        }
        // "" = game closed, "open" = Marvel Rivals is running (its process name, nothing else), "in_game" = the collector sees a match on screen.
        // The collector writes state\live.json {"v":1,"t":unix seconds,"playing":true} every 10 seconds while a match is on; older than 45 s says nothing.
        internal static string MatchState206(bool up, object live, double now)
        {
            if (!up) return ""; double t = J.N(live, "t"); return J.S(live, "playing") == "True" && now - t < 45 && now - t > -45 ? "in_game" : "open";
        }
        void MatchStateTick206(bool up)
        {
            object live = null; string f = CollectorOn205 && CollectorDir206 != "" ? Path.Combine(CollectorDir206, "state", "live.json") : "";
            if (up && f != "" && File.Exists(f)) try { live = ReadJson(f); } catch { }
            string s = MatchState206(up, live, UnixNow()); if (s == liveStatus) return;
            bool was = liveWasInGame; liveStatus = s; liveWasInGame = s == "in_game"; if (!was && liveWasInGame) liveGameStart = DateTime.Now;
            if (progTrack == null || progTrack.Visibility != Visibility.Visible) SetStatus("");   // an update's own line stays
        }
        // 3.0.3: the collector reads your rank after the game is already in the list (state\rank.json, up to 90 s later): when that file is newer than
        // the numbers on screen they are built again, once per change, so the points show without an update. Also for a reading made while the app was closed.
        DateTime rankAsked303 = DateTime.MinValue;
        internal static bool RankDue303(DateTime rank, DateTime data, DateTime asked, DateTime now) { return rank > data && rank != asked && (now - rank).TotalSeconds >= 2; }
        void RankTick303()
        {
            if (!CollectorOn205 || CollectorDir206 == "") return; string f = Path.Combine(CollectorDir206, "state", "rank.json"), d = Path.Combine(root, "data", "data.json"); if (!File.Exists(f) || !File.Exists(d)) return;
            DateTime t = File.GetLastWriteTimeUtc(f); if (!RankDue303(t, File.GetLastWriteTimeUtc(d), rankAsked303, DateTime.UtcNow)) return;
            rankAsked303 = t; ScheduleLocalRebuild(FastRebuildSecs, "Your rank points are in ✔");
        }
        internal string MatchStateText206 { get { return liveStatus == "in_game" ? "In a match" : liveStatus == "open" ? "Marvel Rivals is open" : ""; } }
        void CollectorTick206()
        {
            bool up = GameUp(); MatchStateTick206(up); if (!CollectorOn205) return;
            if (up) collectorLook301 = true;   // look for a newer collector once the game is closed
            if (collector206 != null && collector206.HasExited)
            {
                int code = collector206.ExitCode; collector206.Dispose(); collector206 = null;
                collectorOther206 = code == CollectorAlready206;
                if (code != 0 && !collectorOther206) { collectorFails206++; collectorErr206 = LastLine206(Path.Combine(CollectorDir206, "state", "auto.log")); if (up && collectorFails206 == 3) SetStatus("The collector couldn't start: " + collectorErr206); }
            }
            if (!up) { collectorFails206 = 0; collectorErr206 = ""; collectorOther206 = false; if (collector206 == null) UpdateCollector206(); return; }
            if (installing206 || !CollectorAuto206) return;
            if (!StartDue206(true, up, collector206 != null, collectorFails206, (DateTime.Now - collectorTry206).TotalSeconds)) return;
            string dir = CollectorDir206; if (dir == "") return;
            collectorTry206 = DateTime.Now;
            collector206 = Process.Start(new ProcessStartInfo(CollectorPy206(dir), "collector.py --watch --with-game") { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true });
        }
        static string LastLine206(string f)
        {
            try { using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var r = new StreamReader(fs)) { var l = r.ReadToEnd().Split('\n').Select(x => x.Trim()).LastOrDefault(x => x != "") ?? ""; l = System.Text.RegularExpressions.Regex.Replace(l, @"^\d\d:\d\d:\d\d ", ""); return l.Length > 200 ? l.Substring(0, 200) : l; } } catch { return "no reason given"; }
        }
        internal string CollectorState206()
        {
            if (!CollectorOn205) return "";
            if (CollectorDir206 == "") return "The collector isn't on this PC yet. Press Install the collector.";
            if (!CollectorAuto206) return "You start the collector yourself.";
            if (collectorFails206 > 0) return "The collector stopped: " + collectorErr206;
            if (collector206 != null || collectorOther206) return liveStatus == "in_game" ? "In a match: reading it now." : "Marvel Rivals is open. Waiting for your next match.";
            return "Starts by itself when Marvel Rivals opens.";
        }

        // ------------------------------------------------------------ replay files from Downloads
        internal bool PickUpReplays206 { get { return J.S(cfg, "replay_downloads") != "False"; } }
        // Copies new replay*.json files (up to 14 days old, finished writing) to the imports folder under a name made of their time and
        // size, so each file is taken once. Returns how many.
        internal static int TakeDownloads206(string downloads, string imports, DateTime now)
        {
            if (!Directory.Exists(downloads)) return 0; int n = 0;
            foreach (var f in new DirectoryInfo(downloads).GetFiles("replay*.json"))
                try
                {
                    double age = (now - f.LastWriteTime).TotalSeconds; if (age < 3 || age > 14 * 86400 || f.Length == 0 || f.Length > Replay206.MaxBytes) continue;
                    string name = "replay-download-" + f.LastWriteTime.ToString("yyyyMMddHHmmss") + "-" + f.Length + ".json", to = Path.Combine(imports, name);
                    if (File.Exists(to) || File.Exists(Path.Combine(imports, "done", name))) continue;
                    Directory.CreateDirectory(imports); f.CopyTo(to); n++;
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            return n;
        }
        void DownloadsTick206()
        {
            if (!PickUpReplays206 || replayBusy206 || (DateTime.Now - dlScan206).TotalSeconds < 28) return; dlScan206 = DateTime.Now;
            string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            bool fresh = TakeDownloads206(dl, ImportsDir, DateTime.Now) > 0;
            // a replay that came before its game was listed: tried again every 10 minutes
            bool again = !fresh && (DateTime.Now - dlRetry206).TotalMinutes >= 10 && Directory.Exists(ImportsDir) && Directory.GetFiles(ImportsDir, "replay*.json").Length > 0;
            if (fresh || again) { dlRetry206 = DateTime.Now; ScanReplays206(); }
        }

        // ------------------------------------------------------------ the newest game is the one shown
        // a new game came in while you were elsewhere (in the match, on another page): Matches opens on it
        void NewGameIn206() { if (!OnMatches206 || !IsActive) inspectId = ""; }

        // ------------------------------------------------------------ start with Windows
        internal static bool TrayStart206 { get { return Environment.GetCommandLineArgs().Contains("--tray"); } }
        internal static string StartupTest206;   // self-test only
        static string StartupLink206 { get { return StartupTest206 ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Timestream.lnk"); } }
        internal static bool StartsWithWindows206 { get { return File.Exists(StartupLink206); } }
        internal static string StartWithWindows206(bool on, string root)
        {
            try
            {
                if (!on) { if (File.Exists(StartupLink206)) File.Delete(StartupLink206); return null; }
                string exe = Path.Combine(root, "Timestream.exe"); var t = Type.GetTypeFromProgID("WScript.Shell"); object sh = Activator.CreateInstance(t);
                object l = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { StartupLink206 });
                foreach (var kv in new Dictionary<string, object> { { "TargetPath", exe }, { "Arguments", "--tray" }, { "WorkingDirectory", root }, { "Description", "Timestream, in the tray" } })
                    l.GetType().InvokeMember(kv.Key, System.Reflection.BindingFlags.SetProperty, null, l, new object[] { kv.Value });
                l.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, l, null); return null;
            }
            catch (Exception ex) { return "Couldn't change the Windows start: " + ex.Message; }
        }
        // started with Windows: straight to the tray (or the taskbar when the tray is off), no window in your way
        void ToTrayAtStart206()
        {
            if (!TrayStart206 || SelfTest) return;
            ShowActivated = false; WindowState = WindowState.Minimized; if (J.S(state, "max") == "True") beforeTray = WindowState.Maximized;
            Loaded += (s, e) => { if (J.S(cfg, "minimize_to_tray") != "False") Hide(); };
        }

        // ------------------------------------------------------------ Settings
        void AutoSettings206(StackPanel sec, Dictionary<string, object> v, Func<string, bool, Action<bool>, CheckBox> tog)
        {
            var c = tog("Start the collector when Marvel Rivals opens (it stops by itself when the game closes)", Convert.ToString(v["collector_auto"]) != "False", b => v["collector_auto"] = b); c.Tag = "settings:collectorAuto206"; sec.Children.Add(c);
            var u = tog("Keep the collector up to date (looks on its GitHub page while the game is closed)", Convert.ToString(v["collector_update"]) != "False", b => v["collector_update"] = b); u.Tag = "settings:collectorUpdate301"; sec.Children.Add(u);
            var r = tog("Pick up replay files from my Downloads folder (only files named replay….json)", Convert.ToString(v["replay_downloads"]) != "False", b => v["replay_downloads"] = b); r.Tag = "settings:replayDownloads206"; sec.Children.Add(r);
        }

        void Auto206SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a) != Convert.ToString(b)) throw new Exception(n + ": " + a + ", not " + b); };
            step("2.0.6 automatic: the collector starts once with the game, waits between tries, gives up after three failures", () =>
            {
                eq("game opens", StartDue206(true, true, false, 0, 9999), true); eq("no game", StartDue206(true, false, false, 0, 9999), false); eq("running", StartDue206(true, true, true, 0, 9999), false);
                eq("switched off", StartDue206(false, true, false, 0, 9999), false); eq("too soon", StartDue206(true, true, false, 1, 20), false); eq("failed three times", StartDue206(true, true, false, 3, 9999), false);
                string d = Path.Combine(Path.GetTempPath(), "ts-auto-" + Guid.NewGuid().ToString("N")), app = Path.Combine(d, "Timestream"), col = Path.Combine(d, "Timestream-Collector");
                try
                {
                    Directory.CreateDirectory(app); CollectorHomeTest206 = Path.Combine(d, "none"); eq("not there", FindCollector206("", app), "");
                    Directory.CreateDirectory(Path.Combine(col, ".venv", "Scripts")); File.WriteAllText(Path.Combine(col, "collector.py"), ""); eq("half there", FindCollector206("", app), "");
                    File.WriteAllText(Path.Combine(col, ".venv", "Scripts", "pythonw.exe"), ""); eq("next to it", FindCollector206("", app), col); eq("a wrong path falls back", FindCollector206("Z:\\no", app), col);
                }
                finally { CollectorHomeTest206 = null; try { Directory.Delete(d, true); } catch { } }
            });
            step("in a match: game closed, game open, a match on screen, an old or broken note from the collector, and the words for each", () =>
            {
                Func<object, object, object> n = (p, t) => new Dictionary<string, object> { { "v", 1 }, { "playing", p }, { "t", t } };
                eq("closed", MatchState206(false, n(true, 1000.0), 1000), ""); eq("open", MatchState206(true, null, 1000), "open"); eq("match", MatchState206(true, n(true, 995.0), 1000), "in_game"); eq("over", MatchState206(true, n(false, 995.0), 1000), "open");
                eq("old", MatchState206(true, n(true, 900.0), 1000), "open"); eq("broken", MatchState206(true, n(true, "x"), 1000), "open"); eq("from the future", MatchState206(true, n(true, 2000.0), 1000), "open");
                string k = liveStatus; try { liveStatus = "in_game"; eq("words", MatchStateText206, "In a match"); SetStatus(""); eq("status bar", string.Concat(statusLeft.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)).Contains("In a match"), true); liveStatus = "open"; eq("words 2", MatchStateText206, "Marvel Rivals is open"); } finally { liveStatus = k; SetStatus(""); }
            });
            step("2.0.6 automatic: replay files are taken from Downloads once, other files never, and the download stays", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "ts-dl-" + Guid.NewGuid().ToString("N")), dl = Path.Combine(d, "dl"), im = Path.Combine(d, "imports");
                try
                {
                    Directory.CreateDirectory(dl); var now = DateTime.Now; Action<string, double> put = (n, ago) => { string f = Path.Combine(dl, n); File.WriteAllText(f, "{\"x\":\"" + n + "\"}"); File.SetLastWriteTime(f, now.AddSeconds(-ago)); };
                    put("replay-1.json", 60); put("replay 22.json", 90); put("config.json", 60); put("replay-old.json", 20 * 86400); put("replay-writing.json", 0);
                    eq("first look", TakeDownloads206(dl, im, now), 2); eq("second look", TakeDownloads206(dl, im, now), 0); eq("downloads stay", Directory.GetFiles(dl).Length, 5);
                    Directory.CreateDirectory(Path.Combine(im, "done")); foreach (var f in Directory.GetFiles(im)) File.Move(f, Path.Combine(im, "done", Path.GetFileName(f)));
                    eq("after the import", TakeDownloads206(dl, im, now), 0); eq("no such folder", TakeDownloads206(Path.Combine(d, "none"), im, now), 0);
                }
                finally { try { Directory.Delete(d, true); } catch { } }
            });
            step("2.0.6 automatic: start with Windows makes one shortcut to the tray and removes it again", () =>
            {
                string f = Path.Combine(Path.GetTempPath(), "ts-start-" + Guid.NewGuid().ToString("N") + ".lnk"); StartupTest206 = f;
                try { eq("on", StartWithWindows206(true, root), ""); eq("there", StartsWithWindows206, true); eq("off", StartWithWindows206(false, root), ""); eq("gone", StartsWithWindows206, false); }
                finally { StartupTest206 = null; try { File.Delete(f); } catch { } }
            });
        }
    }
}
