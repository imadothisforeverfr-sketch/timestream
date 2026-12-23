// Timestream 2.0.5 (user GO 2026-12-19): one rank label everywhere + an opt-in switch for the optional collector.
// - HOME's subtitle and rank crest, RANKED PLAN's crest and the tier list's rank bucket now use the same points-based rank
//   as RANKED PLAN (RankFromScore204): 3876 points = Gold I, even when the profile's division label says something else.
// - Settings > COLLECTOR (OPTIONAL) and a one-time HOME prompt: "Use the collector (optional)". Off by default,
//   the prompt never comes back once answered or dismissed. The switch only starts / stops the inbox watcher
//   (%AppData%\Timestream\inbox, docs\INGEST_CONTRACT.md). No collector code is in Timestream: it never reads game memory,
//   injects anything. 2.0.6: a button downloads and installs it (Install206.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ one rank name for every page
        // your points decide the division (100 points a division from 3000); the profile's label only when no points are known
        internal string RankNow205()
        {
            var p = J.G(D, "player"); if (p == null) return "";
            var cp = J.G(p, "comp"); string byPts = RankFromScore204(J.N(cp, "score"));
            if (RankProtected206(J.N(cp, "score"), J.S(cp, "name"))) return J.S(cp, "name");   // 2.0.6: demotion protection keeps the division
            if (byPts != "") return byPts;
            return J.S(cp, "name") != "" ? J.S(cp, "name") : J.S(p, "rank");
        }
        // "Gold I (3876 pts)": the same text as YOUR SEASON and ROAD TO ...
        internal string RankNowLabel205()
        {
            var p = J.G(D, "player"); string n = RankNow205(); if (n == "") return "";
            double sc = J.N(J.G(p, "comp"), "score");
            return double.IsNaN(sc) || sc < 3000 ? n : n + " (" + Math.Floor(sc).ToString("0", CultureInfo.InvariantCulture) + " pts" + (RankProtected206(sc, J.S(J.G(p, "comp"), "name")) ? ", demotion protection" : "") + ")";
        }

        // ------------------------------------------------------------ the optional collector (inbox mode)
        internal bool CollectorOn205 { get { return J.S(cfg, "external_ingest") == "True"; } }
        // the HOME prompt shows once: until you answer or dismiss it (or the inbox is already on)
        internal bool CollectorPromptDue205 { get { return J.S(cfg, "collector_prompt_done") != "True" && !CollectorOn205; } }
        internal const string CollectorWhat205 = "A separate, optional program that reads your screen while you play and saves a file after each match in %AppData%\\Timestream\\inbox. Timestream picks it up by itself, so your stats and match pages fill in without a click.";
        internal const string CollectorNot205 = "It never reads game memory, never adds anything to the game and never draws over it. It is its own project on GitHub, not part of Timestream's download.";
        internal const string CollectorHow205 = "To use it, press Install the collector. It then starts with the game and stops when you close it, and keeps itself up to date. A file that doesn't follow INGEST_CONTRACT.md is set aside with the reason.";
        internal const string ContractUrl205 = "https://github.com/imadothisforeverfr-sketch/timestream/blob/main/docs/INGEST_CONTRACT.md";

        // starts or stops the inbox watcher to match config.json (Settings SAVE and the HOME prompt call this)
        internal void SyncIngest205()
        {
            if (CollectorOn205) { StartIngestIfOn(); return; }
            var i = ingest; ingest = null;
            if (i != null) { try { i.Dispose(); } catch { } }
        }
        // the HOME prompt's buttons: saved at once (Settings saves on SAVE)
        internal void SetCollector205(bool on, bool fromPrompt)
        {
            cfg["external_ingest"] = on; cfg["collector_prompt_done"] = true;
            if (!SelfTest) { try { WriteCfg(); } catch (Exception ex) { HookError("collector switch", ex); } }
            SyncIngest205();
        }

        void OpenInbox205()
        {
            lastResolver = "inbox205";
            if (SelfTest) return;
            try { Directory.CreateDirectory(ExternalIngestSource.DefaultInbox); System.Diagnostics.Process.Start("explorer.exe", "\"" + ExternalIngestSource.DefaultInbox + "\""); } catch { }
        }
        void OpenContract205()
        {
            lastResolver = "contract205";
            if (SelfTest) return;
            string f = Path.Combine(root, "docs", "INGEST_CONTRACT.md");
            if (File.Exists(f)) { try { System.Diagnostics.Process.Start(f); } catch { } }
            else Open(ContractUrl205);   // the public zip has no docs folder: the same file on the project's GitHub page
        }

        // the explainer + buttons + live status (Settings card and HOME prompt share it)
        FrameworkElement CollectorBody205(bool withStatus)
        {
            var s = new StackPanel();
            foreach (var t in new[] { CollectorWhat205, CollectorNot205, CollectorHow205 })
            {
                var x = U.T(t, 12, P.Dim); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 3, 0, 3); s.Children.Add(x);
            }
            var row = U.Wrap(); row.Margin = new Thickness(0, 6, 0, 4);
            var ob = U.Button("Open inbox folder", OpenInbox205); ob.Tag = "collector205:inbox"; ob.Margin = new Thickness(0, 0, 8, 4); ob.ToolTip = ExternalIngestSource.DefaultInbox; row.Children.Add(ob);
            var cb = U.Button("File format (for developers)", OpenContract205); cb.Tag = "collector205:contract"; cb.Margin = new Thickness(0, 0, 8, 4); cb.ToolTip = "What a collector file may hold, and how it must be written (.tmp, then renamed to .json)"; row.Children.Add(cb);
            s.Children.Add(row);
            if (withStatus)
            {
                var st = U.T(InboxStatus(), 11.5, P.Dim2); st.TextWrapping = TextWrapping.Wrap; st.Tag = "collector205:status"; s.Children.Add(st);
                // live: re-read every 5 s while it's on screen
                var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                tm.Tick += (o, e) => { try { st.Text = InboxStatus(); } catch { } };
                st.Loaded += (o, e) => tm.Start(); st.Unloaded += (o, e) => tm.Stop();
            }
            return s;
        }

        // Settings > COLLECTOR (OPTIONAL): v is the Settings page's pending values (saved on SAVE)
        void CollectorSettings205(StackPanel sec, Dictionary<string, object> v, Func<string, bool, Action<bool>, CheckBox> tog)
        {
            var c = tog("Use the collector (optional)", Convert.ToString(v["external_ingest"], CultureInfo.InvariantCulture) == "True", b => { v["external_ingest"] = b; v["collector_prompt_done"] = true; });
            c.Tag = "settings:collector205"; sec.Children.Add(c);
            sec.Children.Add(InstallRow206(() => { v["external_ingest"] = true; v["collector_prompt_done"] = true; c.IsChecked = true; }));
            AutoSettings206(sec, v, tog);
            sec.Children.Add(CollectorBody205(true));
        }

        // HOME: the one-time prompt (first run, or the first start after updating); gone for good once answered
        FrameworkElement CollectorPrompt205()
        {
            if (!CollectorPromptDue205) return null;
            var s = new StackPanel { Tag = "home:collector205" };
            var head = new DockPanel();
            var x = U.Button("✕", () => { SetCollector205(false, true); Show("home"); }); x.Tag = "home:collector205:dismiss"; x.ToolTip = "Not now: hide this for good (Settings > Collector can turn it on later)";
            DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
            head.Children.Add(U.Section("Save your matches by themselves"));
            s.Children.Add(head);
            bool need = CollectorDir206 == "";   // 2.0.6: one button for new users; the inbox and the file format are in Settings
            foreach (var x1 in new[] { "The collector is an optional second program. It reads your screen while you play and fills in every game: scoreboard, fights, deaths and ults. Off unless you turn it on.",
                                       "It never reads game memory, never adds anything to the game and never draws over it." })
            { var l = U.T(x1, 12.5, x1.StartsWith("The") ? P.Text : P.Dim); l.TextWrapping = TextWrapping.Wrap; l.Margin = new Thickness(0, 2, 0, 2); s.Children.Add(l); }
            if (need) s.Children.Add(InstallRow206(null));
            var row = U.Wrap(); row.Margin = new Thickness(0, 4, 0, 0);
            var on = U.Button(need ? "I set it up myself" : "Use the collector", () => { SetCollector205(true, true); Show("home"); }, !need); on.Tag = "home:collector205:on"; on.Margin = new Thickness(0, 0, 8, 0);
            var no = U.Button("Not now", () => { SetCollector205(false, true); Show("home"); }); no.Tag = "home:collector205:no"; no.Margin = new Thickness(0, 0, 8, 0);
            if (need) { row.Children.Add(no); row.Children.Add(on); } else { row.Children.Add(on); row.Children.Add(no); }
            s.Children.Add(row);
            return U.Card(s);
        }

        void Pass205SelfTests(Action<string, Action> step)
        {
            step("2.0.5 one rank everywhere: HOME subtitle and crest agree (3876 points labelled Platinum III = demotion protection)", () =>
            {
                var dd = D as Dictionary<string, object>; if (dd == null) throw new Exception("no data");
                object keep; dd.TryGetValue("player", out keep);
                object uid0; bool hadUid = cfg.TryGetValue("player_id", out uid0);   // the public copy has no player ID: HOME then shows "Add your UID"
                try
                {
                    cfg["player_id"] = "100000001";   // in memory only (never written in a self-test)
                    dd["player"] = new Dictionary<string, object> { { "name", "SelfTest" }, { "rank", "Platinum III" }, { "comp", new Dictionary<string, object> { { "name", "Platinum III" }, { "score", 3876.4 } } } };
                    if (RankNow205() != "Platinum III" || RankNowLabel205() != "Platinum III (3876 pts, demotion protection)") throw new Exception("label: " + RankNowLabel205());
                    if (MyRankSlug() != "platinum") throw new Exception("tier list bucket: " + MyRankSlug());
                    var home = HomePage(); var tx = AllVisualsLogical(home).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                    var sub = tx.FirstOrDefault(t => t.Contains("goal ") && t.Contains("Platinum III (3876 pts, demotion protection)"));
                    if (sub == null) throw new Exception("HOME subtitle: " + string.Join(" | ", tx.Where(t => t.Contains("goal")).Take(4)));
                    if (tx.Any(t => t.StartsWith("Gold I (") || t == "Gold I")) throw new Exception("HOME still says Gold I");
                    // no points: the profile's label is still used
                    dd["player"] = new Dictionary<string, object> { { "name", "SelfTest" }, { "comp", new Dictionary<string, object> { { "name", "Silver II" } } } };
                    if (RankNowLabel205() != "Silver II") throw new Exception("no points: " + RankNowLabel205());
                }
                finally { if (keep != null) dd["player"] = keep; else dd.Remove("player"); if (hadUid) cfg["player_id"] = uid0; else cfg.Remove("player_id"); }
            });
            step("2.0.5 collector switch: off by default, HOME prompt once, Settings card with inbox / contract buttons and live status", () =>
            {
                if (FreshConfigText.Contains("external_ingest") || FreshConfigText.Contains("collector_prompt_done")) throw new Exception("a fresh install turns the collector on or hides the prompt");
                string cfgFile = File.Exists(cfgPath) ? File.ReadAllText(cfgPath) : "";
                var keep = cfg.ToDictionary(k => k.Key, k => k.Value);
                try
                {
                    cfg.Remove("external_ingest"); cfg.Remove("collector_prompt_done");
                    if (CollectorOn205 || !CollectorPromptDue205) throw new Exception("fresh: on or no prompt");
                    var card = CollectorPrompt205(); if (card == null) throw new Exception("no HOME prompt");
                    var txt = string.Join(" ", AllVisualsLogical(card).OfType<TextBlock>().Select(t => t.Text));
                    foreach (var need in new[] { "never reads game memory", "reads your screen", "Off unless you turn it on" })
                        if (!txt.Contains(need)) throw new Exception("prompt lacks: " + need);
                    if (!AllVisualsLogical(HomePage()).OfType<FrameworkElement>().Any(e => Equals(e.Tag, "home:collector205"))) throw new Exception("HOME doesn't show the prompt");
                    // NOT NOW: stays off, the prompt is gone for good
                    SetCollector205(false, true);
                    if (CollectorOn205 || CollectorPromptDue205 || CollectorPrompt205() != null) throw new Exception("dismiss");
                    if (AllVisualsLogical(HomePage()).OfType<FrameworkElement>().Any(e => Equals(e.Tag, "home:collector205"))) throw new Exception("dismissed prompt came back");
                    // ON: config says so (what a restart reads), status says on; the watcher never runs in a self-test
                    SetCollector205(true, true);
                    if (!CollectorOn205 || !InboxStatus().StartsWith("Collector: on") && !InboxStatus().StartsWith("Collector: watching")) throw new Exception("on: " + InboxStatus());
                    if (ingest != null) throw new Exception("the watcher started in a self-test");
                    SetCollector205(false, false);
                    if (CollectorOn205 || !InboxStatus().Contains("Settings > Collector")) throw new Exception("off: " + InboxStatus());
                    // Settings card: the toggle writes the pending value only; buttons are there
                    var v = new Dictionary<string, object> { { "external_ingest", false }, { "collector_auto", true }, { "collector_update", true }, { "replay_downloads", true } };
                    var sec = new StackPanel();
                    CollectorSettings205(sec, v, (t, on, set) => { var c = new CheckBox { IsChecked = on, Content = t }; c.Checked += (s0, e0) => set(true); c.Unchecked += (s0, e0) => set(false); return c; });
                    var cbx = sec.Children.OfType<CheckBox>().First(); if (Convert.ToString(cbx.Content) != "Use the collector (optional)" || cbx.IsChecked == true) throw new Exception("toggle");
                    var stx = string.Join(" ", AllVisualsLogical(sec).OfType<TextBlock>().Select(x0 => x0.Text)); foreach (var need in new[] { "never reads game memory", "%AppData%\\Timestream\\inbox", "press Install the collector", "INGEST_CONTRACT.md" }) if (!stx.Contains(need)) throw new Exception("Settings lacks: " + need);
                    cbx.IsChecked = true; if (!(v["external_ingest"] is bool) || !(bool)v["external_ingest"] || CollectorOn205) throw new Exception("pending value");
                    var all = AllVisualsLogical(sec).OfType<FrameworkElement>().ToList();
                    foreach (var tg in new[] { "collector205:inbox", "collector205:contract", "collector205:status" }) if (!all.Any(e => Equals(e.Tag, tg))) throw new Exception("missing " + tg);
                    lastResolver = ""; OpenInbox205(); if (lastResolver != "inbox205") throw new Exception("inbox button");
                    OpenContract205(); if (lastResolver != "contract205") throw new Exception("contract button");
                }
                finally { cfg.Clear(); foreach (var kv in keep) cfg[kv.Key] = kv.Value; SyncIngest205(); }
                if ((File.Exists(cfgPath) ? File.ReadAllText(cfgPath) : "") != cfgFile) throw new Exception("the self-test wrote config.json");
            });
        }

        // the logical tree (works before a page is on screen, unlike the visual tree)
        static IEnumerable<DependencyObject> AllVisualsLogical(DependencyObject d)
        {
            if (d == null) yield break;
            yield return d;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var x in AllVisualsLogical(c)) yield return x;
        }
    }
}
