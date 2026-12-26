// 3.0.3 Import303: your past games, brought in once. The collector asks rivalstracker and RivalsData about your own player ID one time and writes
// state\baseline.json in its own folder (docs/INGEST_CONTRACT.md, last section); build.py reads that file. After that everything comes from
// your screen. Asked on the first launch window, and on HOME after an update until it is answered. Where the file is there already, nothing is asked.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Security.Cryptography; using System.Text;
using System.Web.Script.Serialization; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal const string ImportWhat303 = "Bring in my past games, once (needs my UID)";
        internal const string ImportHow303 = "Asks rivalstracker.com and rivalsdata.com one time about your UID only: your last 100 or so games, your ranks and your usual numbers. Nothing about other players is kept. "
            + "It uses the collector, a second program of about 20 MB that is installed for this if you don't have it. It stays off unless you turn it on, and new games are only added while it is on.";

        // the mark the collector puts in the file instead of your UID
        internal static string Who303(string uid)
        {
            using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes("timestream:" + uid)).Take(6).Select(b => b.ToString("x2")));
        }
        internal static bool HasBaseline303(string dir, string uid)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(uid)) return false;
            try { string f = Path.Combine(dir, "state", "baseline.json"); return File.Exists(f) && J.S(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(f)), "who") == Who303(uid); } catch { return false; }
        }
        static bool CanImport303(string dir) { return CollectorPy206(dir) != "" && File.Exists(Path.Combine(dir, "timestream_collector", "baseline.py")); }
        // still to ask? done = the answer saved in config.json ("no" to the question counts for that UID only)
        internal static bool ImportDue303(string dir, string uid, string done) { return !HasBaseline303(dir, uid) && done != Who303(uid); }
        bool ImportAsk303 { get { return ImportDue303(CollectorDir206, J.S(cfg, "player_id"), J.S(cfg, "import_answer")); } }

        // the first launch window: a ticked box under the UID
        CheckBox ImportBox303(StackPanel sp)
        {
            var c = U.Toggle(new CheckBox { IsChecked = true, Foreground = P.Text, Margin = new Thickness(0, 10, 0, 2), Tag = "setup:import303", Content = new TextBlock { Text = ImportWhat303, Foreground = P.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap } });
            if (!ImportAsk303) return c;   // not on the window: nothing to ask
            sp.Children.Add(c); var t = U.T(ImportHow303, 11.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 4); sp.Children.Add(t); return c;
        }
        // its answer, before config.json is written
        void ImportAnswer303(CheckBox c, string uid)
        {
            if (c.Parent == null) return;
            if (c.IsChecked != true) { cfg["import_answer"] = Who303(uid); cfg.Remove("import_due"); }
            else if (uid != "" && !HasBaseline303(CollectorDir206, uid)) cfg["import_due"] = true;
        }

        // ------------------------------------------------------------ the import itself
        DispatcherTimer import303; Process importRun303; bool importInstalled303, importRead303; string importMsg303 = "", importErr303 = "", importDone303 = ""; DateTime importStart303;
        void StartImport303()
        {
            if (SelfTest) { lastResolver = "import303"; return; }
            if (import303 != null || J.S(cfg, "import_due") != "True") return;
            if (!uidOk.IsMatch(J.S(cfg, "player_id"))) { ImportEnd303(""); return; }
            importInstalled303 = importRead303 = false; importErr303 = importDone303 = ""; ImportSay303("Bringing in your past games…");
            import303 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            import303.Tick += (s, e) => { try { ImportTick303(); } catch (Exception ex) { HookError("import", ex); ImportEnd303("Couldn't bring in your games: " + ex.Message); } };
            import303.Start();
        }
        void ImportTick303()
        {
            if (installing206) { ImportSay303("Installing the collector… " + installMsg206); return; }
            string dir = CollectorDir206, uid = J.S(cfg, "player_id");
            if (importRun303 != null)
            {
                if ((DateTime.Now - importStart303).TotalSeconds > 180) { try { importRun303.Kill(); } catch { } importRun303 = null; ImportEnd303("The sites took too long to answer."); }
                return;
            }
            if (!importRead303)
            {
                if (HasBaseline303(dir, uid)) { importRead303 = true; return; }
                if (CanImport303(dir)) { ImportRun303(dir, uid); return; }
                if (dir != "" && dir != CollectorHome206) { ImportEnd303("Your copy of the collector is too old for this: update it, then try again."); return; }
                if (importInstalled303) { ImportEnd303(installMsg206 != "" ? installMsg206 : "The newest collector can't do this yet."); return; }
                importInstalled303 = true; InstallCollector206(false, null); return;
            }
            if (updater != null && !updater.HasExited) { ImportSay303("Your past games are here. They show up when the update is done."); return; }
            string done = importDone303 == "" ? "Your past games are in." : importDone303; string off = NoSource303(CollectorOn205, MatchAutoOn); if (off != "") done += " " + off + "."; ImportEnd303(""); UpdateData(true, false, true, done);
        }
        void ImportRun303(string dir, string uid)
        {
            var psi = new ProcessStartInfo(CollectorPy206(dir), "collector.py --import-me") { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.EnvironmentVariables["TIMESTREAM_COLLECTOR_UID"] = uid; psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";   // not on the command line, where other programs could read it
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true }; var said = new List<string>();
            DataReceivedEventHandler take = (s, e) => { if (!string.IsNullOrEmpty(e.Data)) lock (said) said.Add(e.Data); };
            p.OutputDataReceived += take; p.ErrorDataReceived += take;
            p.Exited += (s, e) => { try { p.WaitForExit(); } catch { } Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!ReferenceEquals(p, importRun303)) return; importRun303 = null; string msg; bool ok; lock (said) ok = ImportSaid303(said, out msg);
                if (ok) { importDone303 = msg; importRead303 = true; } else ImportEnd303(msg);
            })); };
            importStart303 = DateTime.Now; importRun303 = p; ImportSay303("Reading your past games…"); p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
        }
        // what the collector answered: {"ok":true,"games":n,…} on its last line, or "error: why"
        internal static bool ImportSaid303(List<string> lines, out string msg)
        {
            foreach (var l in Enumerable.Reverse(lines))
            {
                if (!l.StartsWith("{")) continue; object d = null; try { d = new JavaScriptSerializer().DeserializeObject(l); } catch { }
                if (J.S(d, "ok") != "True") continue; double g = J.N(d, "games"), n = J.N(d, "seasons");
                msg = "Your past is in: " + g + (g == 1 ? " game" : " games") + " and " + n + (n == 1 ? " season." : " seasons."); return true;
            }
            string er = lines.LastOrDefault(x => x.StartsWith("error: ")); msg = er == null ? "Couldn't bring in your games." : "Couldn't bring in your games: " + er.Substring(7).TrimEnd('.') + "."; return false;
        }
        // err "" = finished. After a failure HOME keeps the card, with the reason and one button
        void ImportEnd303(string err)
        {
            if (import303 != null) import303.Stop(); import303 = null; importErr303 = err; importMsg303 = ""; cfg.Remove("import_due"); if (!SelfTest) try { WriteCfg(); } catch (Exception ex) { HookError("import", ex); }
            if (err != "") SetStatus(err); if (page == "home" && !(search.IsKeyboardFocused && search.Text.Length > 0)) Show(page);
        }
        void ImportSay303(string t) { importMsg303 = t; if (importText303 != null) importText303.Text = t; }

        // ------------------------------------------------------------ HOME: asked once after an update
        TextBlock importText303;
        FrameworkElement ImportCard303()
        {
            bool busy = importMsg303 != ""; if (!busy && !ImportAsk303) return null;
            var s = new StackPanel { Tag = "home:import303" }; s.Children.Add(U.Section("Your past games"));
            var t = U.T(busy ? importMsg303 : importErr303 != "" ? importErr303 : "Start with your own history: your last 100 or so games, your ranks and your usual numbers.", 13, !busy && importErr303 != "" ? P.Orange : P.Text); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
            importText303 = busy ? t : null; if (busy) return U.Card(s);
            var h = U.T(ImportHow303, 12, P.Dim); h.TextWrapping = TextWrapping.Wrap; h.Margin = new Thickness(0, 4, 0, 4); s.Children.Add(h);
            bool has = uidOk.IsMatch(J.S(cfg, "player_id")); var row = U.Wrap(); row.Margin = new Thickness(0, 4, 0, 0);
            var on = U.Button(!has ? "Add my UID" : importErr303 != "" ? "Try again" : "Bring them in", () => { if (!has) { ShowSetup(false); return; } cfg["import_due"] = true; if (!SelfTest) WriteCfg(); StartImport303(); Show("home"); }, true); on.Tag = "home:import303:on"; on.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(on);
            var no = U.Button("No thanks", () => { cfg["import_answer"] = Who303(J.S(cfg, "player_id")); importErr303 = ""; if (!SelfTest) WriteCfg(); Show("home"); }); no.Tag = "home:import303:no"; row.Children.Add(no);
            s.Children.Add(row); return U.Card(s);
        }

        void Import303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a) != Convert.ToString(b)) throw new Exception(n + ": " + a + ", expected " + b); };
            step("3.0.3 past games: asked until answered, per UID, never where the import is already there", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "ts-imp-" + Guid.NewGuid().ToString("N")), u = "100000001";
                try
                {
                    eq("the collector's mark", Who303(u), "577faacec0e5"); string st = Path.Combine(d, "state"); Directory.CreateDirectory(st);
                    eq("new", ImportDue303(d, u, ""), true); eq("no collector", ImportDue303("", u, ""), true); eq("no UID yet", ImportDue303(d, "", ""), true);
                    eq("said no", ImportDue303(d, u, Who303(u)), false); eq("said no for another UID", ImportDue303(d, u, Who303("100000002")), true);
                    File.WriteAllText(Path.Combine(st, "baseline.json"), "{\"v\":1,\"who\":\"" + Who303(u) + "\",\"games\":[]}"); eq("done", ImportDue303(d, u, ""), false); eq("another account", ImportDue303(d, "100000002", ""), true);
                    File.WriteAllText(Path.Combine(st, "baseline.json"), "{broken"); eq("a broken file", ImportDue303(d, u, ""), true);
                    string m; eq("answer", ImportSaid303(new List<string> { "RivalsData: stopped", "{\"ok\": true, \"fresh\": true, \"games\": 151, \"seasons\": 14}" }, out m), true); eq("said", m, "Your past is in: 151 games and 14 seasons.");
                    eq("refused", ImportSaid303(new List<string> { "error: rivalstracker didn't answer (timed out): try again later" }, out m), false); eq("why", m, "Couldn't bring in your games: rivalstracker didn't answer (timed out): try again later."); eq("nothing", ImportSaid303(new List<string>(), out m), false);
                }
                finally { try { Directory.Delete(d, true); } catch { } }
            });
            step("3.0.3 past games: the box on the first window and the card on HOME, which goes away once answered", () =>
            {
                var keep = cfg.ToDictionary(k => k.Key, k => k.Value); string u = "100000001"; Func<DependencyObject, string, bool> has = (r, tag) => AllVisualsLogical(r).OfType<FrameworkElement>().Any(x => Equals(x.Tag, tag));
                Action<DependencyObject, string> press = (r, tag) => { var b = AllVisualsLogical(r).OfType<Border>().First(x => Equals(x.Tag, tag)); b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = b }); };
                try
                {
                    cfg.Remove("import_answer"); cfg.Remove("import_due"); cfg["player_id"] = u; importMsg303 = importErr303 = "";
                    var sp = new StackPanel(); var c = ImportBox303(sp); eq("on the window", c.Parent != null && c.IsChecked == true, true); ImportAnswer303(c, ""); eq("no UID: asked later", cfg.ContainsKey("import_due"), false);
                    ImportAnswer303(c, u); eq("ticked", cfg["import_due"], true); c.IsChecked = false; ImportAnswer303(c, u); eq("not ticked", ImportAsk303 || cfg.ContainsKey("import_due"), false); eq("nothing on HOME", has(HomePage(), "home:import303"), false);
                    cfg.Remove("import_answer"); var card = HomePage(); if (!has(card, "home:import303")) throw new Exception("HOME doesn't ask"); lastResolver = ""; press(card, "home:import303:on"); eq("starts", lastResolver, "import303"); eq("remembered", cfg["import_due"], true);
                    importMsg303 = "Reading your past games…"; card = HomePage(); eq("busy: no buttons", has(card, "home:import303") && !has(card, "home:import303:on"), true);
                    ImportEnd303("The sites took too long to answer."); card = HomePage(); if (!AllVisualsLogical(card).OfType<TextBlock>().Any(t => t.Text == "Try again") || !AllVisualsLogical(card).OfType<TextBlock>().Any(t => t.Text == "The sites took too long to answer.")) throw new Exception("no reason or no second try");
                    press(card, "home:import303:no"); eq("gone", has(HomePage(), "home:import303"), false);
                    cfg.Remove("import_answer"); cfg["player_id"] = ""; if (!AllVisualsLogical(ImportCard303()).OfType<TextBlock>().Any(t => t.Text == "Add my UID")) throw new Exception("no UID: no way to add it");
                }
                finally { importMsg303 = importErr303 = ""; cfg.Clear(); foreach (var k in keep) cfg[k.Key] = k.Value; Show("home"); }
            });
        }
    }
}
