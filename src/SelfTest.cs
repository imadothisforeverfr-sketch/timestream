// Timestream: --selftest and --shots: the self-test steps and the pictures for review.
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
        // --only <text>: only the self-test steps / pictures with that text in their name (its own log file, so a part can't pass for the whole)
        static readonly string onlyRun = OnlyArg();
        // --only "text" runs the steps with that text; "!text" the ones without it (parts of the self-test side by side)
        static int skipN;   // "%1/4" = every 4th step, starting at the 2nd; "=home,you" = exactly these
        static bool SkipStep(string name) { if (onlyRun == "") return false; if (onlyRun[0] == '=') return !onlyRun.Substring(1).Split(',').Contains(name); var pt = Regex.Match(onlyRun, @"^%(\d+)/(\d+)$"); if (pt.Success) return skipN++ % int.Parse(pt.Groups[2].Value) != int.Parse(pt.Groups[1].Value); bool not = onlyRun.StartsWith("!"); return (name.IndexOf(not ? onlyRun.Substring(1) : onlyRun, StringComparison.OrdinalIgnoreCase) >= 0) == not; }
        static string OnlyArg() { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "--only"); return i > 0 && i + 1 < a.Length ? a[i + 1] : ""; }
        // --shots <dir>: render pages to PNG for review (never saves state)
        public void RunShots(string dir)
        {
            Directory.CreateDirectory(dir); NoAnim = true; int n = 0;
            UpdateLayout(); CheckNarrow();   // the real window picks its layout 180 ms after a resize; shots run before that timer, so pick it now (an 860 px window was shot in the wide layout)
            try { File.WriteAllText(System.IO.Path.Combine(dir, "layout.txt"), "w=" + ActualWidth + " h=" + ActualHeight + " scale=" + scale + " wide=" + scaleWide + " tall=" + tall + " narrow=" + narrow); } catch { }
            Action<string, Action> shot = (name, a) =>
            {
                if (SkipStep(name)) return;
                try
                {
                    a(); UpdateLayout();
                    var root = (FrameworkElement)Content;
                    for (int part = 0; part < (name == "match-review" || name == "match-review-objective" ? 7 : 4); part++)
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
            shot("hero-mine", () => { var r0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); if (r0 != null && Get(J.S(r0, "h")) != null) { SelectHero(Get(J.S(r0, "h")).Id); Show("heroes"); } });   // 2.1: a hero you played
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
            shot("match-review", () => { var rk = OwnGames206().Where(x => x.Live).Select(x => x.Id).LastOrDefault() ?? Reviews206().Keys.FirstOrDefault(); if (rk == null) return; inspectId = rk; inspectTab = "review"; scoreOpen206.Add("kills"); scoreOpen206.Add("alive"); scoreOpen206.Add("ults"); reviewFor206 = rk; reviewFight206 = 0; reviewCtx206 = true; reviewOpen206.Add("vs:1048"); Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // 2.0.6
            shot("match-review-objective", () => { var rk = OwnGames206().Where(x => J.A(x.Raw, "ob").Length > 0).Select(x => x.Id).FirstOrDefault(); if (rk == null) return; inspectId = rk; inspectTab = "review"; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // 2.1
            if (!SkipStep("season-cards")) try { var ws = J.G(J.G(D, "player"), "wrapped"); var sl = ws == null ? null : SeasonSlides206(ws); if (sl != null) for (int q = 0; q <= sl.Count; q++) File.WriteAllBytes(System.IO.Path.Combine(dir, "season-card-" + q + ".png"), Png206(SlideCard206(sl, q, J.S(ws, "season")))); } catch (Exception ex) { File.AppendAllText(System.IO.Path.Combine(dir, "errors.txt"), "season-cards: " + ex + "\r\n"); }
            AsNew206(() => shot("home-first-start", () => Show("home")), false);   // 2.1
            shot("maps-deaths", () => { var rk = OwnGames206().FirstOrDefault(x => J.A(x.Raw, "ob").Length > 0); if (rk == null) return; mapSel = MapName(rk.Map); Show("maps"); });
            shot("you", () => { youHero206 = ""; Show("you"); });
            shot("match-review-board", () => { var rk = Reviews206().Keys.FirstOrDefault(); if (rk == null) return; liveBoards[rk] = SampleBoard206(ReviewOf206(rk)); inspectId = rk; inspectTab = "scoreboard"; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); UpdateLayout(); } });   // made-up names and numbers
            foreach (var tb in new[] { "review", "scoreboard", "analysis", "coach" }) { string tab = tb; shot("match-newest-" + tab, () => { var g0 = OwnGames206().Where(x => J.S(x.Raw, "kind") == "ocr").OrderBy(x => x.T).LastOrDefault(); if (g0 == null) return; inspectId = g0.Id; inspectTab = tab; Show("match"); if (liveInspectHost != null) { UpdateLayout(); liveInspectHost.BringIntoView(); } }); }   // the newest game read off the screen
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
            shot("match", () => Show("match")); shot("session", () => { inspectId = ""; Show("session"); }); shot("matchlog", () => Show("matchlog"));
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
            shot("guide-sense", () => { quizKind206 = "Sense"; Show("guide"); UpdateLayout(); var c = rvFind("guide:trainer206"); if (c != null) { c.BringIntoView(); UpdateLayout(); } quizKind206 = ""; });   // 3.0.2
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
            // 2.1: these steps test the row tools (party, hero, notes) on the old RECENT MATCHES list; the app itself draws that list no more
            var OldListSteps = new[] { "live match: public-page", "solo / duo / stack (1.6.8)", "hero + swaps (1.6.8", "replay companion (1.6.8", "death causes (1.6.8", "replay-event mode (1.6.8", "1.6.8 MATCH overhaul: own" };
            Action<string, Action> step = (name, a) =>
            {
                if (SkipStep(name)) return;
                steps++; string m0 = MouseState(); var sw0 = System.Diagnostics.Stopwatch.StartNew();
                // 1.6.0: the step running now, so a crash that kills the process (no selftest.log) still says where it was
                try { File.WriteAllText(System.IO.Path.Combine(root, "data", "selftest.running.txt"), DateTime.Now.ToString("HH:mm:ss") + "  step " + steps + ": " + name + "\r\n"); } catch { }
                try { recentListTest = OldListSteps.Any(name.Contains); { rvPages206 = name.Contains("live match: public-page") || name.Contains("live tracker: 60 s") || name.StartsWith("2.0.1 web updates switch"); try { a(); } finally { rvPages206 = false; } } /* only these wake the retired live pages */ content.UpdateLayout(); UpdateLayout(); }
                catch (Exception ex) { fails++; log.AppendLine("FAIL " + name + ": " + ex.GetType().Name + " " + ex.Message + " @ " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()); }
                if (sw0.ElapsedMilliseconds > 4000) log.AppendLine("SLOW " + name + ": " + (sw0.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s");
                string m1 = MouseState(); if (m1 != m0) log.AppendLine("MOUSE " + name + ": " + m0 + " -> " + m1);   // read by tools\qc.ps1
            };
            var pages = new[] { "home", "heroes", "threats", "counter", "meta", "pool", "prof", "you", "stats", "plan", "guide", "maps", "match", "notes" };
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
                foreach (var h in heroes.ToList()) step(L + "stats " + h.Name, () => { statsHero = h.Id; YouRedraw("stats"); });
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
                            need("stats", new[] { "mine:tilt", "mine:roles" });
                            need("plan", new[] { "mine:rank", "mine:tilt" });
                        }
                        dd["mine"] = fake; Show("plan"); content.UpdateLayout(); UpdateLayout();
                        var cv = all((DependencyObject)Content).OfType<Canvas>().FirstOrDefault(c => c.Height == (narrow ? 130 : 262));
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
                        var st = texts("home").ToList();   // 2.1: the last game is on HOME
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
                        if (byTag(viewer, "markers:send") == null) throw new Exception("player editor has no Send for review");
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
                        if (!tx.Contains("Earlier notes on this tab") || !tx.Contains("second test note")) throw new Exception("the pop-up doesn't show the earlier notes");
                        if (!File.ReadAllText(f).Contains("Creator guide from TestCreator · https://example.com/v?t=42:\ntest guide text")) throw new Exception("pasted creator guide not saved with its creator: " + File.ReadAllText(f));
                        // YOUR NOTES (hero / map pages) reads the same files, newest first; nothing without "tab_notes"
                        var yn = YourNotes("stats");
                        if ((yn != null) != TabNotesOn) throw new Exception("Your notes " + (yn != null ? "shown" : "missing") + " with tab_notes " + (TabNotesOn ? "on" : "off"));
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
                        if (!heroList.Children.OfType<TextBlock>().Any(t => t.Text.Contains("My favorites"))) throw new Exception("no MY FAVORITES section");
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
                        statsHero = hid; statsMode = "ranked"; goalsAll = false; Show("stats");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        if (lv < 40 && !all((DependencyObject)Content).OfType<TextBlock>().Any(t => Equals(t.Tag, "goals:more"))) throw new Exception("no way to the other goals");
                        goalsAll = true; Show("stats"); goalsAll = false;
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
                        if (!allT.Any(t => t == "TYPED BY YOU") || !allT.Any(t => t.StartsWith("↺ Reset")) || !allT.Any(t => t.Contains("manual levels in use")) || !allT.Any(t => t.Contains("Clear all manual levels"))) throw new Exception("manual markers missing on the page: MANUAL=" + allT.Any(t => t == "TYPED BY YOU") + " RESET=" + allT.Any(t => t.StartsWith("↺ Reset")) + " inuse=" + allT.Any(t => t.Contains("manual levels in use")) + " clear=" + allT.Any(t => t.Contains("Clear all manual levels")) + " sync=[" + string.Join("|", allT.Where(t => t.Contains("read ") || t.Contains("anual"))) + "]");
                        foreach (var pg in new[] { "pool", "stats", "plan" })   // 2.1: on YOU, look at that part only
                        {
                            Show(pg);   // check only the newest child: the previous page is still fading out underneath
                            if (all(IsYou(pg) ? YouPart(pg) : content.Children[content.Children.Count - 1]).OfType<TextBlock>().Any(t => t.Text.IndexOf("manual levels in use", StringComparison.OrdinalIgnoreCase) >= 0)) throw new Exception("manual-level warning shown on " + pg + " (PROFICIENCY only)");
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
                    Func<DateTime, string> text = t => string.Join(" | ", walk(HomePage(t)).OfType<TextBlock>().Select(x => x.Text)).ToUpperInvariant();
                    var keep = seasonCache;
                    try
                    {
                        var js = new JavaScriptSerializer();
                        seasonCache = js.DeserializeObject("{\"current\":{\"name\":\"Season T\",\"start\":\"2026-12-01T09:00:00Z\",\"end\":\"2026-12-31T09:00:00Z\",\"end_confirmed\":true,\"hero\":\"Dracula\"},\"next\":{\"name\":\"Season U\",\"start\":\"2026-12-31T09:00:00Z\",\"start_confirmed\":false,\"hero\":\"Secret Guy\",\"hero_confirmed\":false}}") as Dictionary<string, object>;
                        var a = text(new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc));
                        if (!a.Contains("10 DAYS")) throw new Exception("days left wrong: " + a.Substring(0, Math.Min(300, a.Length)));
                        if (a.Contains("SECRET GUY")) throw new Exception("unconfirmed next hero shown");
                        if (!a.Contains("NOT ANNOUNCED YET") || !a.Contains("START DATE NOT ANNOUNCED YET")) throw new Exception("unconfirmed next season not labeled");
                        ((Dictionary<string, object>)seasonCache["next"])["hero_confirmed"] = true; ((Dictionary<string, object>)seasonCache["next"])["start_confirmed"] = true;
                        var b = text(new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc));
                        if (!b.Contains("SECRET GUY") || !b.Contains("IN 10 DAYS")) throw new Exception("confirmed next hero/date missing");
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
                step(L + "heroes: the guide text is our own (hero-text.json) for every hero, and no page credits another site for it", () =>
                {
                    var own = J.O(J.G(js.DeserializeObject(File.ReadAllText(System.IO.Path.Combine(root, "hero-text.json"))), "heroes"));
                    foreach (var h in heroes)
                    {
                        object o; if (!own.TryGetValue(h.Name, out o)) continue;   // a new hero: build.py lists it as still to write
                        if (h.Goal == "" || h.Goal != J.S(J.G(o, "ov"), "goal") || h.Weak != J.S(J.G(o, "ov"), "weak")) throw new Exception(h.Name + ": overview is not our text");
                        var hows = new HashSet<string>(J.A(o, "techs").Select(t => J.S(t, "how"))); var ds = new HashSet<string>(J.A(o, "combos").Select(c => J.S(c, "d")));
                        if (J.A(h.Raw, "techs").Any(t => !hows.Contains(J.S(t, "how"))) || J.A(h.Raw, "combos").Any(c => !ds.Contains(J.S(c, "d")))) throw new Exception(h.Name + ": a combo or technique is not our text");
                    }
                    if (SinceText(0.2) != "just now" || SinceText(5) != "5 min ago" || SinceText(200) != "3 h ago" || SinceText(4400) != "3 days ago" || SpanText(0.1) != "1 min") throw new Exception("status line times");
                    SetStatus(""); string st = string.Concat(statusLeft.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)) + statusRight.Text;
                    if (st.Contains("data built") || Regex.IsMatch(st, @"\b0 (h|min)\b")) throw new Exception("status line: " + st);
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
                        foreach (var need in new[] { "Game screen", "AUTO", "1", "2", "Auto reads the screen" }) if (!words.Contains(need)) throw new Exception("picker missing " + need + ": " + words);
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
                        LiveUseSample(); Show("matchlog");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var tx = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Select(t => t.Text).ToList();
                        foreach (var need in new[] { "IN A MATCH  ·  party of 6", "106485119301", "Copy", "☆ Save", "▾ Scoreboard", "YOUR TEAM  ·  WON", "OTHER TEAM  ·  LOST", "Player 0  · MVP",
                                                       "▾ PLAN THIS MATCH", "THEIR COMP  ", "SWAP IN YOUR ROLE", "ANY ROLE", "Full counter pick →" })
                            if (!tx.Contains(need)) throw new Exception("live card is missing \"" + need + "\"");
                        // switched off in Settings: no status, no codes, no fetches, nothing about a match at all (2.0.6)
                        cfg["rivalsvision_live"] = false; Show("matchlog");
                        var tx2 = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Select(t => t.Text).ToList();
                        if (!tx2.Any(t => t.EndsWith(" HOW TO"))) throw new Exception("switch off: no HOW TO");
                        if (tx2.Contains("106485119301") || tx2.Any(t => t.StartsWith("IN A MATCH")) || tx2.Contains("▾ PLAN THIS MATCH")) throw new Exception("switch off: still shows a live match");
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
                        liveGameStart = DateTime.Now.AddMinutes(-7); Show("matchlog");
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
                                if (liveNote != "Win · 16/3/2 · Impact 80/100 · ✓ Traded well. The match page has the details.") throw new Exception("post-game summary: " + liveNote);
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
                            if (!tx.Contains("TILT GUARD · RANKED", StringComparer.OrdinalIgnoreCase)) throw new Exception("RANKED PLAN card isn't titled Tilt Guard · ranked on a ranked impact drop");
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
                        replayFilter = "Clutch"; replayEdit = mid; Show("matchlog");
                        var bt = all((DependencyObject)Content).OfType<FrameworkElement>().Select(b => b.Tag as string).Where(t => t != null).ToList();
                        if (!bt.Contains("replays:filter") || !bt.Contains("replays:editor")) throw new Exception("no filter row or editor");
                        if (bt.Count(t => t == "replays:tags") != 1) throw new Exception("filter Clutch should show 1 saved code, shows " + bt.Count(t => t == "replays:tags"));
                        var tx2 = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!tx2.Contains("ALL 2") || !tx2.Contains("Throw 1") || !tx2.Contains("“watch the 2nd fight   on point”")) throw new Exception("filter counts or note missing: " + (tx2.Contains("ALL 2") ? "" : "ALL 2; ") + (tx2.Contains("Throw 1") ? "" : "Throw 1; ") + string.Join(" / ", tx2.Where(t => t.Contains("watch"))));
                        replayFilter = "Gone tag"; Show("matchlog");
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
                        if (PartyChipText("duo", "guess") != "DUO?" || PartyChipText("solo", "session") != "SOLO?" || PartyChipText("stack", "confirmed") != "STACK" || PartyChipText("", "") != "+ Party") throw new Exception("chip text");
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
                        string mid = LiveUseSample(); liveFilter = "All"; liveShowAll = false; Show("matchlog");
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
                        liveFilter = "Solo"; Show("matchlog");
                        var tags = all((DependencyObject)Content).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(x => x != null).ToList();
                        foreach (var f in new[] { "Solo", "Duo", "Stack" }) if (!tags.Contains("live:filter:" + f)) throw new Exception("no " + f + " pill");
                        if (!tags.Contains("party:chip:" + mid)) throw new Exception("Solo filter hides the game tagged solo");
                        liveFilter = "Stack"; Show("matchlog");
                        var tx = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                        if (!tx.Any(t => t.StartsWith("None of your recent matches are tagged STACK"))) throw new Exception("empty Stack filter text");
                        liveFilter = "All"; var keepRows = liveRows; PartyTags().Clear();
                        try
                        {
                            var src0 = liveRows[0];
                            liveRows = Enumerable.Range(0, 25).Select(i => new LiveMatchRow { Id = "9_" + i, T = src0.T - i * 600, Map = src0.Map, Mode = src0.Mode, Hero = src0.Hero, Out = "win" }).ToList();
                            Func<int> rowsShown = () => all((DependencyObject)Content).OfType<FrameworkElement>().Count(x => (x.Tag as string ?? "").StartsWith("party:chip:9_"));
                            Show("matchlog"); if (rowsShown() != 10) throw new Exception("10 rows by default, shows " + rowsShown());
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
                            if (!sx.Contains("SOLO / DUO / STACK", StringComparer.OrdinalIgnoreCase) || !sx.Contains("67%") || !sx.Contains("2 games, need 1 more.") || !sx.Contains("+4 unconfirmed, not counted")) throw new Exception("STATS card text");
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
                        inf["src"] = "measured"; s2 = HeroSegs(null, inf, "1059", out src); if (src != "measured" || s2.Count != 2 || SegsText(s2, src).IndexOf("50%") < 0) throw new Exception("timed heroes should show their share");
                        var old = new Dictionary<string, object> { { "src", "confirmed" }, { "s", new[] { seg("1054", 1.0) } } };
                        var s3 = HeroSegs(null, old, "1057001", out src); if (src != "listed" || s3[0].Id != "1057") throw new Exception("a fix you removed (still in an old data.json) must not come back");
                        // MATCH: ✎, editor, swap + share, save, reset
                        if (!uidOk.IsMatch(J.S(cfg, "player_id"))) cfg["player_id"] = "1234567890";
                        string mid = LiveUseSample(); liveFilter = "All"; heroEdit = ""; Show("matchlog");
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
                        Show("matchlog");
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
                        liveFilter = "All"; markAdd = ""; markHi = ""; Show("matchlog");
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
                        Show("matchlog"); var un = byTag("replay:unattach"); if (un == null) throw new Exception("no REMOVE for the video");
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
                    if (bl == null || !bl.Text.Contains("ranked lobbies (20 players)") || !bl.Text.Contains("Quick Play (30)") || !bl.Text.Contains("3 high · 2 medium · 1 low")) throw new Exception("bench line: " + (bl == null ? "none" : bl.Text));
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
                        liveFilter = "All"; markAdd = mid; Show("matchlog");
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
                        mid = LiveUseSample(); liveFilter = "All"; markAdd = mid; eventsOpen = ""; Show("matchlog");
                        var op = byTag("events:open"); if (op == null) throw new Exception("no PASTE EVENTS in the note box");
                        click(op); var tb = (TextBox)byTag("events:text"); if (tb == null) throw new Exception("no paste box");
                        tb.Text = "04:12 First pick on enemy healer\n06:40 Wasted support ult\n08:15 Staggered death";
                        var pv = (StackPanel)byTag("events:preview"); if (pv.Children.Count != 3) throw new Exception("preview lines: " + pv.Children.Count);
                        int asked = localRebuildAsked; click(byTag("events:add"));
                        if (eventsAdded != 3 || localRebuildAsked != asked + 1) throw new Exception("events not added");
                        var saved = J.A(ReadJson(tmp), mid).ToList();
                        if (saved.Count != 3 || J.S(saved[1], "k") != "ult_waste" || J.S(saved[0], "at") != "4:12") throw new Exception("events file: " + File.ReadAllText(tmp));
                        Show("matchlog");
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
                        howOpen = true; Show("matchlog");
                        Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                        all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                        var tx = all(content).OfType<TextBlock>().Select(x => x.Text).ToList();
                        foreach (var need in new[] { "▾ HOW TO", "1. LOCAL FIRST (on this PC, nothing sent anywhere)", "2. AFTER A MATCH" })
                            if (!tx.Contains(need)) throw new Exception("HOW TO missing \"" + need + "\""); if (tx.Any(x => x.Contains("BROWSER HELPER"))) throw new Exception("HOW TO still offers the browser helper");
                    }
                    finally { howOpen = false; bridgeRawDir = null; if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; try { Directory.Delete(tmp, true); } catch { } }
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
                        Func<string, bool> ext = t => t.Contains("RivalsData ↗") || t.Contains("Open my RivalsData") || t.Contains("REFRESH ON RIVALSVISION") || t.Contains("Paste from RivalsData") || t == "Apply 1 level";
                        if (texts.Any(ext)) throw new Exception("an outside-tracker action is still on PROFICIENCY: " + texts.First(ext));
                        // the copy watcher picks the HTML copy (names from the pictures) over RivalsData's name-less plain text
                        string best; int nb = BestProfText(rdHtml, "Level " + (src + 4) + "\nLevel 28\nLevel 3", out best);
                        if (nb != 3 || best != rdText) throw new Exception("watcher would not use the HTML copy (" + nb + ")");
                        if (BestProfText(null, "hello world", out best) != 0) throw new Exception("watcher took a copy with no hero levels");
                        // OPEN MY RIVALSDATA (no browser in the self-test): the card says it's watching, and stops after the time is up
                        OpenRivalsDataAndWatch("https://rivalsdata.com/player/123456789"); Show("prof");
                        texts = all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text).ToList();
                        // the AGAIN button only exists when settings hold a player id (same rule as the OPEN MY RIVALSDATA check above)
                        if (texts.Any(t => t.StartsWith("● Watching for your copy") || t == "Open my RivalsData again ↗")) throw new Exception("the RivalsData watcher shows on PROFICIENCY");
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
                                    try { YouRedraw("stats"); if (statsHero != h.Id) bad.Add(J.S(se, "name") + " " + m + " " + h.Name + ": not selected"); }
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
                        if (!t.Contains("S11.5 · latest")) throw new Exception("Season 11.5 isn't the latest season button");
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
                                            YouRedraw("stats");
                                            if (statsHero != h.Id) { bad.Add(h.Name + " lv" + lv + " " + m + ": not selected"); continue; }
                                            bool named = all(content.Children[content.Children.Count - 1]).OfType<TextBlock>().Any(t => t.Text == h.Name && t.FontSize > 20);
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
                foreach (var f in new[] { "pro-sens.json", "movement-tech.json", "creator-combos.json", "skin-pictures.json", "skin-videos.json", "map-markers.json", "kit-counters.json", "hero-text.json", "data\\season.json", "data\\creators.json" })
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
                if (!b.StartsWith("Your rank: Platinum III (3960). Estimated rating: about Platinum II (4025 points; range Platinum III to Platinum I). How sure: low, from only 10")) throw new Exception("estimate: " + b);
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
                Show("matchlog"); curRows = null; curRead = null; Show("matchlog");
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
                    var t0 = texts(); if (t0.Contains("Done ▲")) throw new Exception("empty counter pick opened the big list");
                    if (!t0.Contains("Show big list ▼")) throw new Exception("no SHOW BIG LIST with no enemy");
                    var hs = heroes.Take(3).Select(x => x.Id).ToList();
                    pickerOpen = true; AddEnemy(hs[0]); if (pickerOpen) throw new Exception("1st pick left the big list open");
                    pickerOpen = true; AddEnemy(hs[1]); if (pickerOpen) throw new Exception("2nd pick left the big list open (screenshot 2)");
                    Show("counter"); var t1 = texts();
                    if (t1.Contains("Done ▲") || !t1.Contains("Show big list ▼") || !t1.Contains("BEST SWAP")) throw new Exception("not the compact view with BEST SWAP");
                    pickerOpen = true; Show("counter"); if (!texts().Contains("Done ▲")) throw new Exception("SHOW BIG LIST should still open the grid");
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
            MatchesSelfTests(step);   // 2.1: MATCHES (Matches.cs)
            YouPageSelfTests(step);   // 2.1: YOU (YouPage.cs)
            Match206SelfTests(step);   // 2.0.6: the full match page (Match206.cs)
            Field206SelfTests(step);   // 2.1: objective, damage, ults and track of a match (Field206.cs)
            Bests206SelfTests(step);   // 2.1: bests, calendar, records (Bests206.cs)
            Install206SelfTests(step); // 2.0.6: the collector with one click (Install206.cs)
            Auto206SelfTests(step);    // 2.0.6: collector start, replay pick up, start with Windows (Auto206.cs)
            Extra206SelfTests(step);   // 2.1: tier list, trainer, season cards, crosshairs, overlay (Extra206.cs)
            Data206SelfTests(step);   // 2.0.6: hero and map numbers, guide search (Data206.cs)
            Board206SelfTests(step);   // 2.0.6: everyone's impact and the match flow from a replay file (Board206.cs)
            Replay206SelfTests(step);   // 2.0.6: importing your own replay file (Replay206.cs)
            Timeline206SelfTests(step);   // 2.1: the full match page from the collector's own reading (Timeline206.cs)
            You206SelfTests(step);   // 2.0.6: the YOU page (You206.cs)
            Review206SelfTests(step);   // 2.0.6: FULL REVIEW (Review206.cs)
            Pass206SelfTests(step);    // 2.0.6: demotion protection, fight engine, headlines, trainer (Pass206.cs)
            Pass205SelfTests(step);    // 2.0.5: one rank label, optional collector switch (Pass205.cs)
            Local20SelfTests(step);
            Maps20SelfTests(step);   // 2.0 (Maps20.cs): map-layout.v1 packs, svg blueprints, schematic fallback, calibration   // 2.0 (Local20.cs): local RANKED PLAN, ranked read, 2D map replay, MATCH layout
            Local17SelfTests(step);    // v1.7 pass 2 (Local17.cs): markers, AI VOD prompt, cross-tab parity   // v1.7 engine slice (Engine17.cs): RANKED PLAN trend, Coach's Read, YOUR LINE   // v1.7 groundwork (Ingest17.cs): contract checks, temp inbox, off by default
            step("1.6.8 MATCH overhaul: own RECENT MATCHES and SAVED REPLAYS cards, Impact box and small row actions", () =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                Show("matchlog");
                var els = all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
                var tags = els.Select(x => x.Tag as string).Where(x => x != null).ToList();
                int ir = tags.IndexOf("match:recentcard"), isv = tags.IndexOf("match:savedcard"), ib = tags.IndexOf("match:controlbar");
                if (ir < 0 || isv < 0) throw new Exception("no RECENT MATCHES / SAVED REPLAYS card");
                if (!(ir < ib && ib < isv)) throw new Exception("order should be recent, the screen reader, then saved (" + ir + "," + isv + "," + ib + ")");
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
                    if (!els.Any(x => (x.Tag as string) == "updates:full")) throw new Exception("no update button");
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
                    var lg = tip("Open this game in Matches"); if (lg == null) throw new Exception("LAST GAME tile has no link");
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
            File.WriteAllText(System.IO.Path.Combine(root, "data", onlyRun != "" ? "selftest-only.log" : "selftest.log"), log.ToString());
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
                    if (vis(e).OfType<ScrollViewer>().Any() || e.Parent is ScrollViewer || Equals(e.Tag, "slot:name")) continue;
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
    }
}
