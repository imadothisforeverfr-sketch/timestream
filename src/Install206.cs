// 2.0.6: the collector with one click (user, 2026-12-23: "make sure they can quickly install it using the app").
// The collector stays its own project and its own download: this fetches the ready-made zip from its newest GitHub release (it brings
// its own small Python), checks it is the exact file GitHub lists (size and SHA-256), unpacks it to %LocalAppData%\Timestream-Collector
// and turns the inbox on. Nothing is downloaded until you press the button. A copy installed this way updates itself about once a day
// while the game is closed (not when update checks are off). Your settings and its learned pictures are kept.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        const string CollectorRepo206 = "imadothisforeverfr-sketch/timestream-collector", CollectorZip206 = "Timestream-Collector-win64.zip";
        static readonly string[] CollectorKeep206 = { "state", "imports", "calibration", "collector.json" };   // yours: carried over to a new version
        internal static string CollectorHomeTest206;   // self-test only
        internal static string CollectorHome206 { get { return CollectorHomeTest206 ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Timestream-Collector"); } }
        bool installing206; string installMsg206 = ""; double installPart206; event Action InstallMoved206;

        // the program that runs it: the Python in the download, or the .venv of a copy you set up yourself. "" = not complete
        internal static string CollectorPy206(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "collector.py"))) return "";
            return new[] { Path.Combine(dir, ".venv", "Scripts", "pythonw.exe"), Path.Combine(dir, "python", "pythonw.exe") }.FirstOrDefault(File.Exists) ?? "";
        }
        internal static string CollectorVer206(string dir) { try { return File.ReadAllText(Path.Combine(dir, "version.txt")).Trim(); } catch { return ""; } }
        internal static bool Newer206(string a, string b) { Version x, y; return Version.TryParse(a, out x) && (!Version.TryParse(b, out y) || x > y); }

        internal class CollectorRelease206 { public string Ver, Url, Sha; public long Size; }
        // the zip in GitHub's answer; an exception says why it can't be used
        internal static CollectorRelease206 ReadRelease206(string json)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var list = J.G(d, "assets") as IEnumerable;
            if (list != null) foreach (var a in list)
            {
                var x = a as Dictionary<string, object>; if (x == null || J.S(x, "name") != CollectorZip206) continue;
                double sz = J.N(x, "size"); string dg = J.S(x, "digest");
                var r = new CollectorRelease206 { Ver = J.S(d, "tag_name").TrimStart('v', 'V'), Url = J.S(x, "browser_download_url"), Size = double.IsNaN(sz) ? 0 : (long)sz, Sha = dg.StartsWith("sha256:") ? dg.Substring(7).ToLowerInvariant() : "" };
                if (!r.Url.StartsWith("https://github.com/" + CollectorRepo206 + "/")) throw new Exception("unexpected download address");
                if (r.Sha.Length != 64 || r.Size <= 0) throw new Exception("the release lists no checksum, so it can't be verified");
                return r;
            }
            throw new Exception("the newest release has no download");
        }
        static CollectorRelease206 NewestCollector206()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + CollectorRepo206 + "/releases/latest");
            req.UserAgent = "Timestream-update-check"; req.Accept = "application/vnd.github+json"; req.Timeout = 15000;
            using (var resp = req.GetResponse()) using (var rd = new StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8)) return ReadRelease206(rd.ReadToEnd());
        }
        static void Download206(CollectorRelease206 r, string file, Action<double> part)
        {
            var req = (HttpWebRequest)WebRequest.Create(r.Url); req.UserAgent = "Timestream-updater"; req.Timeout = 30000; req.ReadWriteTimeout = 30000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                var u = resp.ResponseUri; string h = u.Host.ToLowerInvariant();
                if (u.Scheme != Uri.UriSchemeHttps || !(h == "github.com" || h.EndsWith(".github.com") || h == "objects.githubusercontent.com" || h == "release-assets.githubusercontent.com")) throw new Exception("unexpected download address");
                using (var inp = resp.GetResponseStream()) using (var outp = File.Create(file))
                {
                    var buf = new byte[65536]; int n; long got = 0;
                    while ((n = inp.Read(buf, 0, buf.Length)) > 0) { outp.Write(buf, 0, n); got += n; if (got > r.Size) throw new Exception("the file is larger than the release says"); part((double)got / r.Size); }
                }
            }
            if (new FileInfo(file).Length != r.Size) throw new Exception("the download was incomplete");
            string sum; using (var sha = System.Security.Cryptography.SHA256.Create()) using (var fs = File.OpenRead(file)) sum = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            if (sum != r.Sha) throw new Exception("the file doesn't match the release");
        }
        static void CopyOver206(string from, string to)
        {
            if (File.Exists(from)) { File.Copy(from, to, true); return; }
            if (!Directory.Exists(from)) return; Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(from)) CopyOver206(d, Path.Combine(to, Path.GetFileName(d)));
        }
        // Unpacks next to the old copy, checks it is complete, brings your own files over and only then swaps the folders: a failure
        // at any point leaves the old copy as it was.
        internal static void Unpack206(string zip, string home)
        {
            string fresh = home + ".new", old = home + ".old", top = Path.GetFullPath(fresh) + Path.DirectorySeparatorChar;
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            if (Directory.Exists(old)) { if (Directory.Exists(home)) Directory.Delete(old, true); else Directory.Move(old, home); }   // a swap that was cut off
            try
            {
                Directory.CreateDirectory(fresh); long all = 0;
                using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries)
                {
                    string to = Path.GetFullPath(Path.Combine(fresh, e.FullName)); if (!to.StartsWith(top, StringComparison.OrdinalIgnoreCase)) throw new Exception("a file in the download points outside its folder");
                    if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(to); continue; }
                    if ((all += e.Length) > 500000000) throw new Exception("the download unpacks to far more than it should");
                    Directory.CreateDirectory(Path.GetDirectoryName(to)); e.ExtractToFile(to, true);
                }
                if (CollectorPy206(fresh) == "" || CollectorVer206(fresh) == "") throw new Exception("the download is missing parts");
                foreach (var k in CollectorKeep206) CopyOver206(Path.Combine(home, k), Path.Combine(fresh, k));
                if (Directory.Exists(home)) Directory.Move(home, old);
                try { Directory.Move(fresh, home); } catch { if (Directory.Exists(old)) Directory.Move(old, home); throw; }
            }
            catch { try { Directory.Delete(fresh, true); } catch { } throw; }
            try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch { }
        }
        // everything but the window: returns the version that is there now. update = only when a newer one is out
        internal static string InstallCore206(string home, bool update, Action<string, double> say)
        {
            string dir = Path.Combine(Path.GetTempPath(), "Timestream-collector-" + Guid.NewGuid().ToString("N"));
            try
            {
                var r = NewestCollector206(); if (update && !Newer206(r.Ver, CollectorVer206(home))) return CollectorVer206(home);
                Directory.CreateDirectory(dir); string f = Path.Combine(dir, CollectorZip206); int last = -1;
                Download206(r, f, p => { int i = (int)(p * 100); if (i != last) { last = i; say("Downloading the collector… " + i + "%", p); } });
                say("Unpacking…", 1); Unpack206(f, home); return CollectorVer206(home);
            }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        }
        void InstallSay206(string m, double part) { installMsg206 = m; installPart206 = part; var h = InstallMoved206; if (h != null) h(); }

        // the button (and, with quiet, the daily look for a newer one)
        void InstallCollector206(bool quiet, Action done)
        {
            if (installing206) return;
            if (SelfTest) { lastResolver = "installCollector206"; return; }
            if (collector206 != null || GameUp() && CollectorDir206 != "") { if (!quiet) InstallSay206("Close Marvel Rivals first: the collector is in use.", 0); return; }
            string home = CollectorHome206, had = CollectorVer206(home); bool update = CollectorPy206(home) != ""; installing206 = true; if (!quiet) InstallSay206("Looking for the newest one…", 0);
            new Thread(() =>
            {
                string err = null, ver = "";
                try { ver = InstallCore206(home, update, (m, p) => { if (!quiet) Dispatcher.BeginInvoke(new Action(() => InstallSay206(m, p))); }); }
                catch (WebException ex) { var r = ex.Response as HttpWebResponse; err = r != null ? "GitHub answered " + (int)r.StatusCode : "couldn't reach GitHub"; }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    installing206 = false;
                    if (err != null) { if (quiet) { CollectorLooked301(RetryMin301); HookError("collector update", new Exception(err)); } else InstallSay206("Not installed: " + err + ". Try again in a moment.", 0); return; }
                    if (quiet) { if (ver != had) SetStatus("The collector was updated to " + ver + "."); return; }
                    collectorFails206 = 0;
                    if (done != null) done();
                    InstallSay206(update && ver == had ? "You have the newest one (" + ver + ")." : "Installed (" + ver + "). It starts by itself when Marvel Rivals opens.", 0);
                }));
            }) { IsBackground = true }.Start();
        }
        // 3.0.1: while the collector is on, a copy the app installed keeps itself current: looked for when Timestream starts, right after
        // a game, and every few hours in between. Never during a game. A folder of your own is never touched.
        internal const int EveryMin301 = 240, SoonMin301 = 10, RetryMin301 = 30;
        bool collectorLook301 = true;   // look soon: Timestream just started, or the game just closed
        internal bool CollectorUpdates301 { get { return CollectorOn205 && J.S(cfg, "collector_update") != "False"; } }
        internal static bool UpdateDue301(bool on, bool gameUp, bool busy, bool soon, double minsSinceLook) { return on && !gameUp && !busy && (minsSinceLook < 0 || minsSinceLook >= (soon ? SoonMin301 : EveryMin301)); }
        // now, or so that the next look comes in `again` minutes
        void CollectorLooked301(int again) { state["collectorCheck"] = (double)DateTime.UtcNow.AddMinutes(again - EveryMin301).Ticks; SaveState(); }
        void UpdateCollector206()
        {
            if (SelfTest || CollectorDir206 != CollectorHome206) return;
            double mins = (DateTime.UtcNow.Ticks - Num(state, "collectorCheck", 0)) / TimeSpan.TicksPerMinute;
            if (!UpdateDue301(CollectorUpdates301, GameUp(), installing206 || collector206 != null, collectorLook301, mins)) { if (mins >= 0 && mins < SoonMin301) collectorLook301 = false; return; }
            collectorLook301 = false; CollectorLooked301(EveryMin301); InstallCollector206(true, null);
        }

        // the button with its progress line. done = what else happens once it is installed (Settings ticks its box)
        FrameworkElement InstallRow206(Action done)
        {
            var s = new StackPanel { Tag = "collector206:install" }; string dir = CollectorDir206; bool ours = dir != "" && dir == CollectorHome206;
            if (dir != "" && !ours) return s;   // your own copy next to Timestream: nothing to install
            var row = U.Wrap(); row.Margin = new Thickness(0, 6, 0, 2); Border b = null;
            b = U.Button(ours ? "Check for a newer collector" : "Install the collector", () => InstallCollector206(false, () => { SetCollector205(true, true); if (done != null) done(); b.Visibility = Visibility.Collapsed; }), !ours);
            b.Tag = "collector206:button"; b.Margin = new Thickness(0, 0, 10, 0); b.ToolTip = "Downloads it from its GitHub page (about 20 MB), checks the file and turns it on. Nothing else to set up."; row.Children.Add(b);
            var t = U.T("", 12, P.Text); t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t); s.Children.Add(row);
            var bar = new Border { Height = 5, Background = P.Hot, CornerRadius = new CornerRadius(2.5), RenderTransform = new ScaleTransform(0, 1) };
            var track = new Border { Height = 5, Background = P.Line, CornerRadius = new CornerRadius(2.5), Child = bar, Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed }; s.Children.Add(track);
            Action show = () =>
            {
                t.Text = installMsg206 != "" ? installMsg206 : ours ? "Installed: " + CollectorVer206(dir) + (CollectorUpdates301 ? ". It keeps itself up to date." : ".") : "About 20 MB. Nothing else to set up.";
                b.IsEnabled = !installing206; track.Visibility = installing206 ? Visibility.Visible : Visibility.Collapsed; ((ScaleTransform)bar.RenderTransform).ScaleX = Math.Max(0, Math.Min(1, installPart206));
            };
            show(); s.Loaded += (o, e) => { InstallMoved206 -= show; InstallMoved206 += show; show(); }; s.Unloaded += (o, e) => { InstallMoved206 -= show; if (!installing206) installMsg206 = ""; };
            return s;
        }

        void Install206SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a) != Convert.ToString(b)) throw new Exception(n + ": " + a + ", not " + b); };
            step("3.0.1 collector updates: whenever the collector is on, soon after a start or a game, never during one", () =>
            {
                eq("first time", UpdateDue301(true, false, false, false, 1e9), true); eq("after a game", UpdateDue301(true, false, false, true, 60), true); eq("just looked", UpdateDue301(true, false, false, true, 3), false);
                eq("an hour later", UpdateDue301(true, false, false, false, 60), false); eq("four hours later", UpdateDue301(true, false, false, false, 241), true); eq("the clock went back", UpdateDue301(true, false, false, false, -5), true);
                eq("in a game", UpdateDue301(true, true, false, true, 1e9), false); eq("in use", UpdateDue301(true, false, true, true, 1e9), false); eq("off", UpdateDue301(false, false, false, true, 1e9), false);
                var keep = new Dictionary<string, object>(cfg); object st; bool had = state.TryGetValue("collectorCheck", out st);
                try
                {
                    cfg["external_ingest"] = true; cfg.Remove("collector_update"); cfg["check_updates"] = false; cfg["collector_auto"] = false; eq("on by itself", CollectorUpdates301, true);
                    cfg["collector_update"] = false; eq("switched off", CollectorUpdates301, false); cfg["collector_update"] = true; cfg["external_ingest"] = false; eq("collector off", CollectorUpdates301, false);
                    CollectorLooked301(RetryMin301); double m = (DateTime.UtcNow.Ticks - Num(state, "collectorCheck", 0)) / TimeSpan.TicksPerMinute; eq("after a failure", UpdateDue301(true, false, false, false, m + RetryMin301 + 1), true); eq("not at once", UpdateDue301(true, false, false, false, m), false);
                }
                finally { cfg.Clear(); foreach (var k in keep) cfg[k.Key] = k.Value; if (had) state["collectorCheck"] = st; else state.Remove("collectorCheck"); SaveState(); }
            });
            Func<Action, string> fails = f => { try { f(); return ""; } catch (Exception ex) { return ex.Message; } };
            step("2.0.6 collector install: only the listed zip with a checksum from its own GitHub page is taken", () =>
            {
                string sha = new string('a', 64); Func<string, string, string, string> js = (n, url, dg) => "{\"tag_name\":\"v1.2.3\",\"assets\":[{\"name\":\"other.zip\"},{\"name\":\"" + n + "\",\"size\":10,\"digest\":\"" + dg + "\",\"browser_download_url\":\"" + url + "\"}]}";
                string good = "https://github.com/" + CollectorRepo206 + "/releases/download/v1.2.3/" + CollectorZip206;
                var r = ReadRelease206(js(CollectorZip206, good, "sha256:" + sha)); eq("version", r.Ver, "1.2.3"); eq("sum", r.Sha, sha); eq("size", r.Size, 10);
                foreach (var bad in new[] { js("x.zip", good, "sha256:" + sha), js(CollectorZip206, "https://example.com/a.zip", "sha256:" + sha), js(CollectorZip206, good, ""), "{}" }) if (fails(() => ReadRelease206(bad)) == "") throw new Exception("taken: " + bad);
                eq("newer", Newer206("0.10.0", "0.9.1"), true); eq("same", Newer206("0.9.1", "0.9.1"), false); eq("nothing there", Newer206("0.9.1", ""), true); eq("no version", Newer206("x", "0.1"), false);
            });
            step("2.0.6 collector install: unpacks whole or not at all, keeps your settings, and is found and used", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "ts-inst-" + Guid.NewGuid().ToString("N")), home = Path.Combine(d, "home");
                Func<string, string[], string> zip = (n, files) => { string f = Path.Combine(d, n); using (var z = ZipFile.Open(f, ZipArchiveMode.Create)) foreach (var x in files) using (var w = new StreamWriter(z.CreateEntry(x.Split('|')[0]).Open())) w.Write(x.Split('|')[1]); return f; };
                try
                {
                    Directory.CreateDirectory(Path.Combine(d, "app")); CollectorHomeTest206 = home; eq("nothing yet", FindCollector206("", Path.Combine(d, "app")), "");
                    Unpack206(zip("1.zip", new[] { "collector.py|1", "python/pythonw.exe|1", "version.txt|1.0.0", "collector.json|fresh" }), home);
                    eq("found", FindCollector206("", Path.Combine(d, "app")), home); eq("its Python", CollectorPy206(home), Path.Combine(home, "python", "pythonw.exe")); eq("version", CollectorVer206(home), "1.0.0"); eq("its settings", File.ReadAllText(Path.Combine(home, "collector.json")), "fresh");
                    File.WriteAllText(Path.Combine(home, "collector.json"), "mine"); Directory.CreateDirectory(Path.Combine(home, "state", "learned")); File.WriteAllText(Path.Combine(home, "state", "learned", "a"), "x"); File.WriteAllText(Path.Combine(home, "gone.py"), "");
                    if (fails(() => Unpack206(zip("2.zip", new[] { "collector.py|2" }), home)) == "" || fails(() => Unpack206(zip("3.zip", new[] { "../evil.txt|2", "collector.py|2" }), home)) == "") throw new Exception("a bad zip was taken");
                    eq("the old one stays", CollectorVer206(home), "1.0.0"); eq("nothing outside", File.Exists(Path.Combine(d, "evil.txt")), false); eq("no leftovers", Directory.Exists(home + ".new"), false);
                    Unpack206(zip("4.zip", new[] { "collector.py|2", "python/pythonw.exe|2", "version.txt|1.1.0", "collector.json|fresh" }), home);
                    eq("updated", CollectorVer206(home), "1.1.0"); eq("your settings", File.ReadAllText(Path.Combine(home, "collector.json")), "mine"); eq("what it learned", File.Exists(Path.Combine(home, "state", "learned", "a")), true); eq("old files go", File.Exists(Path.Combine(home, "gone.py")), false); eq("no old copy", Directory.Exists(home + ".old"), false);
                }
                finally { CollectorHomeTest206 = null; try { Directory.Delete(d, true); } catch { } }
            });
            step("2.0.6 collector install: one button on HOME and in Settings, none when you have your own copy", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "ts-inst-" + Guid.NewGuid().ToString("N")); object had; bool was = cfg.TryGetValue("collector_path", out had); string keepRoot = root;
                try
                {
                    CollectorHomeTest206 = Path.Combine(d, "home"); root = Path.Combine(d, "app"); cfg.Remove("collector_path");
                    var b = AllVisualsLogical(InstallRow206(null)).OfType<Border>().FirstOrDefault(x => Equals(x.Tag, "collector206:button")); if (b == null) throw new Exception("no button");
                    lastResolver = ""; b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = b }); eq("pressed", lastResolver, "installCollector206"); if (!CollectorState206().Contains("Install") && CollectorOn205) throw new Exception(CollectorState206());
                    string own = Path.Combine(d, "own"); Directory.CreateDirectory(Path.Combine(own, ".venv", "Scripts")); File.WriteAllText(Path.Combine(own, "collector.py"), ""); File.WriteAllText(Path.Combine(own, ".venv", "Scripts", "pythonw.exe"), ""); cfg["collector_path"] = own;
                    if (AllVisualsLogical(InstallRow206(null)).OfType<Border>().Any(x => Equals(x.Tag, "collector206:button"))) throw new Exception("offers to install over your own copy");
                }
                finally { root = keepRoot; CollectorHomeTest206 = null; if (was) cfg["collector_path"] = had; else cfg.Remove("collector_path"); try { Directory.Delete(d, true); } catch { } }
            });
        }
    }
}
