// Timestream 2.0.1 local-first fix pass (user GO 2026-12-18). ImpactEngine, RankedImpact and subroles.json untouched.
// - Manual proficiency levels live in data\manual-proficiency.json (atomic .tmp write), not in state.json. Adapted from a suggested
//   LocalProficiencyStore: Timestream doesn't invent a level from minutes played (the game's level comes from mission points, so a
//   minutes curve would be made up). A level is LOCAL ONLY (your last saved profile reading), OCR (READ MY SCREEN on the game's
//   proficiency screen) or MANUAL (typed by you); the games and time beside it are counted on this PC.
// - 18v18 ("Lord farming"): its own scope on PROFICIENCY and STATS. build.py keeps 18v18 games out of Tilt Guard, Ranked Read,
//   Impact and the Quick Play baselines (player.grind18); sessions you log by hand live in data\grind-18v18.json.
// - STATS: a sort for YOUR HEROES, a click that scrolls to the hero instead of the top, counts that add up with SEASON WRAPPED.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ manual levels: data\manual-proficiency.json
        internal static string manualProfTest, grindTest;   // self-test: temp files
        string ManualProfPath { get { return manualProfTest ?? Path.Combine(root, "data", "manual-proficiency.json"); } }
        bool manualProfSynced;
        // once at start: the file wins; an older state.json "profManual" moves into the file
        void SyncManualProfFile()
        {
            if (manualProfSynced || SelfTest) return; manualProfSynced = true;
            try
            {
                if (File.Exists(ManualProfPath))
                {
                    var d = js.DeserializeObject(File.ReadAllText(ManualProfPath)) as Dictionary<string, object>;
                    if (d != null) { if (d.Count > 0) state["profManual"] = d; else state.Remove("profManual"); }
                }
                else if (state.ContainsKey("profManual")) SaveManualProfFile();
            }
            catch (Exception ex) { HookError("manual-proficiency.json", ex); }
        }
        void SaveManualProfFile()
        {
            if (SelfTest && manualProfTest == null) return;
            var man = state.ContainsKey("profManual") ? state["profManual"] as Dictionary<string, object> : null;
            Directory.CreateDirectory(Path.GetDirectoryName(ManualProfPath));
            WriteJsonFile(ManualProfPath, man ?? new Dictionary<string, object>(), false, true);
        }

        // ------------------------------------------------------------ OCR levels: a READ MY SCREEN reading above the saved level wins
        void ApplyOcrProf()
        {
            var pl = J.O(J.G(D, "player")); if (pl == null) return;
            Dictionary<string, object> rd = null;
            try { if (File.Exists(ProfReadingsPath)) rd = js.DeserializeObject(File.ReadAllText(ProfReadingsPath)) as Dictionary<string, object>; } catch { rd = null; }
            if (rd == null) return;
            var list = J.A(pl, "prof").ToList(); bool any = false;
            foreach (var kv in rd)
            {
                var last = J.A(rd, kv.Key).LastOrDefault(); if (last == null) continue;
                double lv = J.N(last, "lv"); if (double.IsNaN(lv) || lv < 1) continue;
                var x = list.FirstOrDefault(e => J.S(e, "id") == kv.Key) as Dictionary<string, object>;
                if (x != null && (J.G(x, "man") is bool && (bool)J.G(x, "man"))) continue;   // a typed level stays on top
                double cur = x == null ? 0 : J.N(x, "lv"); if (double.IsNaN(cur)) cur = 0;
                if (lv <= cur) continue;
                if (Get(kv.Key) == null) continue;
                if (x == null) { x = new Dictionary<string, object> { { "id", kv.Key } }; list.Add(x); }
                int l = (int)Math.Min(lv, ProfMaxLv()); string tier = TierOfLevel(l);
                x["srcLv"] = cur; x["lv"] = l; x["t"] = tier == "" ? J.S(x, "t") : tier; x["ocr"] = true; any = true;
            }
            if (any) pl["prof"] = list.ToArray();
        }
        internal static string ProfBadge(object x)
        {
            if (J.G(x, "man") is bool && (bool)J.G(x, "man")) return "MANUAL";
            if (J.G(x, "ocr") is bool && (bool)J.G(x, "ocr")) return "OCR";
            return "LOCAL ONLY";
        }

        // ------------------------------------------------------------ 18v18 ("Lord farming")
        internal static readonly Regex GrindRe = new Regex(@"18\s*v(?:s\.?)?\s*18", RegexOptions.IgnoreCase);
        internal static bool IsGrindMode(string mode) { return !string.IsNullOrEmpty(mode) && GrindRe.IsMatch(mode); }
        string GrindPath { get { return grindTest ?? Path.Combine(root, "data", "grind-18v18.json"); } }
        List<object> GrindSessions()
        {
            try { if (File.Exists(GrindPath)) { var a = js.DeserializeObject(File.ReadAllText(GrindPath)) as object[]; if (a != null) return a.ToList(); } } catch { }
            return new List<object>();
        }
        // "" = saved; otherwise why not
        internal string AddGrindSession(string heroId, string games, string minutes, string note) { return AddGrindSession(heroId, games, minutes, note, "manual"); }
        // src "inbox": a collector's 18v18 file (its length may be unknown, so 0 minutes is allowed there)
        internal string AddGrindSession(string heroId, string games, string minutes, string note, string src) { return AddGrindSession(heroId, games, minutes, note, src, ""); }
        internal string AddGrindSession(string heroId, string games, string minutes, string note, string src, string key)
        {
            if (Get(heroId) == null) return "Pick a hero.";
            int g, m;
            if (!int.TryParse((games ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out g) || g < 1 || g > 200) return "Games: a number from 1 to 200.";
            if (!int.TryParse((minutes ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out m) || m < (src == "inbox" ? 0 : 1) || m > 1440) return "Minutes: a number from 1 to 1440.";
            note = (note ?? "").Trim(); if (note.Length > 120) note = note.Substring(0, 120);
            if (SelfTest && grindTest == null) return "";
            var l = GrindSessions();
            l.Add(new Dictionary<string, object> { { "hero", heroId }, { "g", g }, { "min", m }, { "note", note }, { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "src", src } });
            if (!string.IsNullOrEmpty(key)) ((Dictionary<string, object>)l[l.Count - 1])["key"] = key;
            if (l.Count > 500) l = l.Skip(l.Count - 500).ToList();
            try { Directory.CreateDirectory(Path.GetDirectoryName(GrindPath)); WriteJsonFile(GrindPath, l.ToArray(), false, true); }
            catch (Exception ex) { return "Couldn't save: " + ex.Message; }
            return "";
        }
        // per hero {g, w, l, pt, k, d, a, kda}: 18v18 games Timestream saved (build.py) + sessions you logged (games and time only)
        IDictionary<string, object> GrindHeroStats()
        {
            var r = new Dictionary<string, object>();
            var gh = J.G(J.G(J.G(D, "player"), "grind18"), "heroes") as IDictionary<string, object>;
            if (gh != null) foreach (var kv in gh) r[kv.Key] = new Dictionary<string, object>(kv.Value as IDictionary<string, object> ?? new Dictionary<string, object>());
            foreach (var s in GrindSessions())
            {
                string id = J.S(s, "hero"); if (id.Length > 4) id = id.Substring(0, 4); if (id == "") continue;
                Dictionary<string, object> e; object o;
                if (r.TryGetValue(id, out o) && o is Dictionary<string, object>) e = (Dictionary<string, object>)o; else { e = new Dictionary<string, object> { { "g", 0.0 }, { "pt", 0.0 } }; r[id] = e; }
                double g0 = J.N(e, "g"), pt0 = J.N(e, "pt");
                e["g"] = (double.IsNaN(g0) ? 0 : g0) + J.N(s, "g"); e["pt"] = (double.IsNaN(pt0) ? 0 : pt0) + J.N(s, "min") * 60; e["logged"] = true;
            }
            return r;
        }
        // games and seconds on one hero, by scope: "all" (every mode), "qpr" (Quick Play + ranked), "ranked", "g18"
        internal Tuple<double, double> LocalHeroUse(string id, string scope)
        {
            var p = J.G(D, "player");
            Func<IDictionary<string, object>, Tuple<double, double>> one = d =>
            {
                object e; if (d == null || !d.TryGetValue(id, out e)) return Tuple.Create(0.0, 0.0);
                double g = J.N(e, "g"), pt = J.N(e, "pt"); return Tuple.Create(double.IsNaN(g) ? 0 : g, double.IsNaN(pt) ? 0 : pt);
            };
            var q = one(J.G(p, "heroStatsQp") as IDictionary<string, object>); var r = one(J.G(p, "heroStats") as IDictionary<string, object>); var g18 = one(GrindHeroStats());
            if (scope == "ranked") return r;
            if (scope == "g18") return g18;
            if (scope == "qpr") return Tuple.Create(q.Item1 + r.Item1, q.Item2 + r.Item2);
            return Tuple.Create(q.Item1 + r.Item1 + g18.Item1, q.Item2 + r.Item2 + g18.Item2);
        }
        static string UseHours(double secs) { return secs <= 0 ? "0 h" : secs < 3600 ? Math.Round(secs / 60) + " min" : (secs / 3600).ToString(secs >= 36000 ? "0" : "0.#", CultureInfo.InvariantCulture) + " h"; }

        string profScope;
        static readonly string[][] ProfScopes = { new[] { "all", "All modes" }, new[] { "qpr", "QP + Ranked" }, new[] { "ranked", "RANKED" }, new[] { "g18", "18v18" } };
        UIElement ProfScopeRow()
        {
            if (profScope == null) { string s0 = J.S(state, "profScope"); profScope = ProfScopes.Any(x => x[0] == s0) ? s0 : "all"; }
            var w = U.Wrap(); w.Margin = new Thickness(0, 8, 0, 0); w.Tag = "prof:scopes";
            var lb = U.T("Games + time on this pc:", 11, P.Dim2, FontWeights.Bold); lb.VerticalAlignment = VerticalAlignment.Center; lb.Margin = new Thickness(0, 0, 8, 0); w.Children.Add(lb);
            foreach (var sc in ProfScopes)
            {
                string k = sc[0];
                var c = U.SubTab(sc[1], profScope == k, () => { profScope = k; state["profScope"] = k; SaveState(); YouRedraw("prof"); }, 11);
                c.Tag = "prof:scope:" + k; c.Margin = new Thickness(0, 0, 6, 3); w.Children.Add(c);
            }
            return w;
        }
        // the 18v18 card: logged + saved grind, pace, the form; never counted anywhere else
        UIElement GrindCard(bool onStats)
        {
            var s = new StackPanel { Tag = "grind:card" };
            var hd = U.Row(U.Section("18v18 Lord grind")); var bd = U.Slant(U.H("18v18 GRIND", 10, P.Black), P.Orange, new Thickness(6, 1, 6, 1), -12); bd.Margin = new Thickness(8, 0, 0, 0); bd.Tag = "grind:badge"; bd.VerticalAlignment = VerticalAlignment.Center; hd.Children.Add(bd);
            s.Children.Add(hd);
            s.Children.Add(ProvChip("18v18 log: saved 18v18 games + collector files + sessions you logged (" + FileTimeText(GrindPath) + ") · " + BuiltText(), "prov:grind"));
            var gs = GrindHeroStats();
            double g = gs.Values.Sum(e => { var v = J.N(e, "g"); return double.IsNaN(v) ? 0 : v; }), pt = gs.Values.Sum(e => { var v = J.N(e, "pt"); return double.IsNaN(v) ? 0 : v; });
            var iso = U.T("Counts toward proficiency only. 18v18 games never go into Tilt Guard, Ranked Read, Impact or your Quick Play and ranked numbers.", 12, P.Dim2);
            iso.TextWrapping = TextWrapping.Wrap; iso.Tag = "grind:isolated"; s.Children.Add(iso);
            if (g <= 0) { var e0 = U.T("No 18v18 games yet. Games whose mode says 18v18 are counted here when Timestream saves them; or log a session below.", 13, P.Dim); e0.TextWrapping = TextWrapping.Wrap; e0.Margin = new Thickness(0, 6, 0, 0); e0.Tag = "grind:empty"; s.Children.Add(e0); }
            else
            {
                var t = U.T(g + (g == 1 ? " game · " : " games · ") + UseHours(pt) + (g > 0 ? " · about " + Math.Round(pt / 60 / g) + " min a game" : ""), 14, P.Text, FontWeights.SemiBold); t.Margin = new Thickness(0, 6, 0, 4); t.Tag = "grind:total"; s.Children.Add(t);
                foreach (var kv in gs.OrderByDescending(x => J.N(x.Value, "pt")))
                {
                    var h = Get(kv.Key); if (h == null) continue;
                    var pr = J.A(J.G(D, "player"), "prof").FirstOrDefault(x => J.S(x, "id") == kv.Key);
                    var row = U.Row(U.Avatar(h, 26), U.T("  " + h.Name + "  ", 13, P.Text), U.T(J.N(kv.Value, "g") + " games · " + UseHours(J.N(kv.Value, "pt")) + (pr != null ? " · LV " + J.S(pr, "lv") : ""), 12, P.Dim));
                    row.Tag = "grind:hero"; row.Margin = new Thickness(0, 2, 0, 2); s.Children.Add(row);
                }
            }
            // log a session by hand (games + minutes; optional note such as a pace or a cap)
            var form = U.Wrap(); form.Margin = new Thickness(0, 8, 0, 0); form.Tag = "grind:form";
            var hb = new ComboBox { Width = 170, FontSize = 12.5, Margin = new Thickness(0, 0, 6, 4), ToolTip = "Hero" };
            foreach (var h in heroes.Where(x => !x.Multi)) hb.Items.Add(new ComboBoxItem { Content = h.Name, Tag = h.Id });
            string pick = statsHero ?? pool.FirstOrDefault();
            foreach (ComboBoxItem it in hb.Items) if (Equals(it.Tag, pick)) hb.SelectedItem = it;
            var gb = new TextBox { Width = 46, FontSize = 12.5, MaxLength = 3, ToolTip = "Games in the session" };
            var mb = new TextBox { Width = 52, FontSize = 12.5, MaxLength = 4, ToolTip = "Minutes played" };
            var nb = new TextBox { Width = 200, FontSize = 12.5, MaxLength = 120, ToolTip = "Optional note: pace, a daily cap, which missions" };
            var msg = U.T("", 12, P.Orange); msg.VerticalAlignment = VerticalAlignment.Center;
            var lg = U.Button("Log session", () =>
            {
                var it = hb.SelectedItem as ComboBoxItem;
                string why = AddGrindSession(it != null ? it.Tag as string : "", gb.Text, mb.Text, nb.Text);
                if (why != "") { msg.Text = why; return; }
                Show(page);
            });
            lg.Tag = "grind:log";
            form.Children.Add(hb); form.Children.Add(U.T("games", 11.5, P.Dim2)); form.Children.Add(U.Field(gb)); form.Children.Add(U.T(" min", 11.5, P.Dim2)); form.Children.Add(U.Field(mb));
            form.Children.Add(U.T(" note", 11.5, P.Dim2)); form.Children.Add(U.Field(nb)); form.Children.Add(lg); form.Children.Add(msg);
            foreach (FrameworkElement fe in form.Children) { if (fe is TextBlock) { ((TextBlock)fe).VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(3, 0, 3, 4); } }
            s.Children.Add(form);
            var last = GrindSessions().Skip(Math.Max(0, GrindSessions().Count - 3)).Reverse().ToList();
            foreach (var x in last) { var h = Get(J.S(x, "hero")); var ln = U.T("· " + J.S(x, "at") + "  " + (h != null ? h.Name : "?") + "  " + J.S(x, "g") + " games, " + J.S(x, "min") + " min" + (J.S(x, "note") != "" ? "  · " + J.S(x, "note") : ""), 11.5, P.Dim2); ln.Tag = "grind:session"; s.Children.Add(ln); }
            s.Children.Add(SrcLine("your saved 18v18 games and the sessions you log here; nothing is read from the game"));
            return U.Card(s);
        }

        // ------------------------------------------------------------ STATS: sort + smooth scroll to the hero
        static readonly string[][] HeroSorts = { new[] { "played", "Most played" }, new[] { "impact", "Highest impact" }, new[] { "prof", "Proficiency level" }, new[] { "wr", "Win rate" } };
        internal static List<string> SortHeroIds(IEnumerable<string> ids, string mode, Func<string, double> games, Func<string, double> impact, Func<string, double> level, Func<string, double> winRate, Func<string, string> name)
        {
            Func<double, double> z = v => double.IsNaN(v) ? double.NegativeInfinity : v;
            var l = ids.Distinct().ToList();
            IOrderedEnumerable<string> o;
            switch (mode)
            {
                case "impact": o = l.OrderByDescending(i => z(impact(i))).ThenByDescending(i => z(games(i))); break;
                case "prof": o = l.OrderByDescending(i => z(level(i))).ThenByDescending(i => z(games(i))); break;
                case "wr": o = l.OrderByDescending(i => games(i) >= 3 ? z(winRate(i)) : double.NegativeInfinity).ThenByDescending(i => z(games(i))); break;   // under 3 games: not ranked by win rate
                default: o = l.OrderByDescending(i => z(games(i))).ThenByDescending(i => z(impact(i))); break;
            }
            return o.ThenBy(i => name(i) ?? i, StringComparer.OrdinalIgnoreCase).ToList();
        }
        string statsSort;
        UIElement HeroSortRow()
        {
            if (statsSort == null) { string s0 = J.S(state, "statsSort"); statsSort = HeroSorts.Any(x => x[0] == s0) ? s0 : "played"; }
            var w = U.Wrap(); w.Margin = new Thickness(0, 0, 0, 6); w.Tag = "stats:sort";
            foreach (var sc in HeroSorts)
            {
                string k = sc[0];
                var c = U.SubTab(sc[1], statsSort == k, () => { statsSort = k; state["statsSort"] = k; SaveState(); YouRedraw("stats"); }, 9.5);
                c.Tag = "stats:sort:" + k; c.Margin = new Thickness(0, 0, 6, 3); w.Children.Add(c);
            }
            return w;
        }
        double HeroImpact(string id)
        {
            var e = J.A(J.G(J.G(D, "player"), "ledger"), "heroes").FirstOrDefault(x => J.S(x, "h") == id);
            return e == null ? double.NaN : J.N(e, "ie");
        }
        internal double lastScrollTarget = double.NaN;
        // after a re-render, glide the page to the element with this tag (about 0.25 s), instead of landing on the top
        void GlideTo(string tag)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                var el = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, tag));
                if (el == null) return;
                UpdateLayout(); DependencyObject sv0 = VisualTreeHelper.GetParent(el); while (sv0 != null && !(sv0 is ScrollViewer)) sv0 = VisualTreeHelper.GetParent(sv0);
                var sv = sv0 as ScrollViewer; if (sv == null) { el.BringIntoView(); return; }
                double target = Math.Max(0, sv.VerticalOffset + el.TransformToAncestor(sv).Transform(new Point(0, 0)).Y - 8);
                lastScrollTarget = target;
                if (SelfTest) { sv.ScrollToVerticalOffset(target); return; }
                double from = sv.VerticalOffset; var t0 = DateTime.Now;
                var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
                tm.Tick += (o, e) => { double k = Math.Min(1, (DateTime.Now - t0).TotalMilliseconds / 250); k = 1 - Math.Pow(1 - k, 3); sv.ScrollToVerticalOffset(from + (target - from) * k); if (k >= 1) tm.Stop(); };
                tm.Start();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        // the page's scroll position, kept across a re-render (so a click in the hero list doesn't start from the top)
        double PageScroll()
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            var sv = all((DependencyObject)Content).OfType<ScrollViewer>().FirstOrDefault();
            return sv == null ? 0 : sv.VerticalOffset;
        }
        void OpenStatsHero(string id)
        {
            statsHero = id; double keep = PageScroll(); scrollIntent = true; if (OnYou) { FillYouPart((StackPanel)YouPart("stats"), "stats", "Stats"); scrollIntent = false; } else Show("stats");
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                var sv = all((DependencyObject)Content).OfType<ScrollViewer>().FirstOrDefault(); if (sv != null) sv.ScrollToVerticalOffset(keep);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
            GlideTo("stats:hero");
        }

        // ------------------------------------------------------------ web updates switch (2.0.1, user: option A)
        // One switch for every outside page: update.py downloads, live match, the RivalsVision links. config.json "web_updates":
        // a fresh install writes false and the setup window asks; an older install without the setting keeps working as before.
        internal static bool? webTest;   // self-test only
        bool WebOn
        {
            get
            {
                if (webTest.HasValue) return webTest.Value;
                if (SelfTest) return true;   // the self-test never downloads anything either way
                var v = J.G(cfg, "web_updates"); if (v is bool) return (bool)v;
                return File.Exists(Path.Combine(root, "data", "last_full.txt"));
            }
        }

        // ------------------------------------------------------------ inbox: 18v18 files go to the Lord-grind log only
        string IngestGrind(IngestResult r)
        {
            var hs = J.A(r.Me, "heroIds"); string hero = hs.Length > 0 ? hs[0] as string ?? "" : "";
            double d; int mins = r.Match != null && r.Match.ContainsKey("durationSec") && ExternalIngestSource.Num(r.Match["durationSec"], out d) ? (int)Math.Round(d / 60) : 0;
            string key = r.Match != null ? (ExternalIngestSource.Str(r.Match, "matchId") != "" ? "m:" + ExternalIngestSource.Str(r.Match, "matchId") : "t:" + ExternalIngestSource.Str(r.Match, "endedAt")) : "";
            if (key != "" && GrindSessions().Any(x => J.S(x, "key") == key)) return "18v18 file " + r.File + " is a game already in your 18v18 log (first file wins).";
            string err = AddGrindSession(hero, "1", Math.Min(1440, Math.Max(0, mins)).ToString(CultureInfo.InvariantCulture), "inbox: " + r.Source, "inbox", key);
            return err == "" ? "18v18 game from " + r.Source + " added to your 18v18 grind (never counted in ranked, Tilt Guard or Impact)." : "18v18 file " + r.File + " not logged: " + err;
        }

        // ------------------------------------------------------------ inbox events -> that game's markers (2.0.1)
        // The accepted file's events become markers on the matching saved game (same matchId, or ended within 120 s of it).
        // First write wins: once a game has markers from the inbox, later files for it change nothing. Your own markers,
        // pins and edits are never touched; pinning by hand is only an optional fix on top.
        internal string FindGameFor(IngestResult r)
        {
            var recent = J.A(J.G(D, "player"), "recent");
            string mid = r.Match != null ? ExternalIngestSource.Str(r.Match, "matchId") : "";
            if (mid != "") { var g = recent.FirstOrDefault(x => J.S(x, "id") == mid); if (g != null) return mid; }
            DateTimeOffset end; if (r.Match == null || !DateTimeOffset.TryParse(ExternalIngestSource.Str(r.Match, "endedAt"), CultureInfo.InvariantCulture, DateTimeStyles.None, out end)) return null;
            double es = end.ToUnixTimeSeconds();
            var hs = J.A(r.Me, "heroIds").Select(x => x as string).Where(x => x != null).ToList();
            var best = recent.Where(x => !double.IsNaN(J.N(x, "t")) && Math.Abs(J.N(x, "t") - es) <= 120 && (hs.Count == 0 || hs.Contains(J.S(x, "h"))))
                .OrderBy(x => Math.Abs(J.N(x, "t") - es)).FirstOrDefault();
            return best != null ? J.S(best, "id") : null;
        }
        string IngestMarkNote(IngestResult r) { string m = ""; try { m = AutoMarkersFromIngest(r); } catch (Exception ex) { m = "markers not added: " + ex.Message; } return m == "" ? "" : ": " + m; }
        internal string AutoMarkersFromIngest(IngestResult r)
        {
            if (r == null || !r.Ok || r.Grind || r.EventList == null || r.EventList.Length == 0) return "";
            string id = FindGameFor(r); if (id == null) return "no saved game matches it yet";
            var e = SavedEntry(id); if (e == null) return "no saved game matches it yet";
            var l = J.A(e, "marks").ToList();
            if (l.Any(m => J.S(m, "src") == "inbox")) return "that game already has markers from an earlier file (first file wins)";
            int added = 0;
            foreach (var ev in r.EventList.OrderBy(x => J.N(x, "at")))
            {
                if (l.Count >= 50) break;
                double at = J.N(ev, "at"); if (double.IsNaN(at) || at < 0) continue;
                string type = J.S(ev, "type"); var data = J.G(ev, "data");
                string kind, note = "";
                if (type == "death") { kind = "death"; }
                else if (type == "ult") { kind = J.S(data, "state") == "ready" ? "ultready" : "ult"; }
                else if (type == "round") { kind = "round"; double n = J.N(data, "n"); note = double.IsNaN(n) ? "" : "Round " + n; }
                else if (type == "kill") { kind = "note"; note = "Kill"; }
                else if (type == "note" || type == "objective") { kind = "note"; note = J.S(data, "text"); if (note == "") note = J.S(ev, "note"); }
                else continue;   // assist and unknown types: kept in the file, not shown
                if (note.Length > 160) note = note.Substring(0, 160);
                var mk = new Dictionary<string, object> { { "at", Clock(at) }, { "n", note != "" ? note : MarkKindLabel(kind) }, { "k", kind }, { "src", "inbox" } };
                string dc = J.S(data, "cause"); if (kind == "death" && dc != "") mk["dc"] = dc;
                var pos = J.G(ev, "pos"); double px = J.N(pos, "x"), py = J.N(pos, "y");
                if (!double.IsNaN(px) && !double.IsNaN(py)) { mk["x"] = Math.Round(px, 4); mk["y"] = Math.Round(py, 4); if (J.S(pos, "space") == "minimap") mk["sp"] = "minimap"; }
                l.Add(mk); added++;
            }
            if (added == 0) return "";
            e["marks"] = l.Take(50).ToArray();
            if (!SaveReplays()) return "couldn't save replays.json";
            ScheduleLocalRebuild();
            return added + (added == 1 ? " marker" : " markers") + " added to that game's replay";
        }

        // ------------------------------------------------------------ READ MY SCREEN -> inbox (match-ingest.v1, source.kind "ocr")
        // Your own confirmed line only: no other player's name, row or UID. Server-only fields stay null.
        internal static string ocrInboxTest;   // self-test only: a temp inbox
        string OcrInbox { get { return ocrInboxTest ?? ExternalIngestSource.DefaultInbox; } }
        static string ContractMode(string mode, out string modeName)
        {
            modeName = null;
            if (mode == "Quick Play" || mode == "Competitive") return mode;
            if (IsGrindMode(mode)) return "18v18";
            modeName = string.IsNullOrEmpty(mode) ? null : (mode.Length > 40 ? mode.Substring(0, 40) : mode);
            return "Other";
        }
        internal string OcrSnapshotJson(LocalTimelineRecord rec, Dictionary<string, object> line, double confidence)
        {
            if (rec == null || line == null || !rec.EndedAt.HasValue) return null;
            string hero = J.S(line, "hero"); if (hero == "") hero = rec.HeroId;
            if (hero.Length != 4 || !hero.All(char.IsDigit)) return null;
            string mn; string mode = ContractMode(rec.Mode, out mn);
            string res = (rec.Result ?? "").ToLowerInvariant(); if (res != "win" && res != "loss" && res != "draw") return null;
            var match = new Dictionary<string, object> { { "endedAt", new DateTimeOffset(rec.EndedAt.Value).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) }, { "mode", mode }, { "result", res } };
            if (mn != null) match["modeName"] = mn;
            if (!double.IsNaN(rec.DurationSec)) match["durationSec"] = Math.Round(rec.DurationSec);
            if (rec.Map != "") match["map"] = rec.Map;
            var me = new Dictionary<string, object> { { "heroIds", new[] { hero } } };
            foreach (var k in new[] { "kills", "deaths", "assists", "damageDealt", "healingGiven", "damageBlocked" })
            { object v; me[k] = line.TryGetValue(k, out v) && v != null && !(v is string) ? v : null; }
            me["healingReceived"] = null; me["damageBoostReceived"] = null;   // server only: never on your screen
            string uid = J.S(cfg, "player_id"); if (uidOk.IsMatch(uid)) me["uid"] = uid;   // your own UID only
            var o = new Dictionary<string, object> {
                { "schema", ExternalIngestSource.Schema },
                { "source", new Dictionary<string, object> { { "name", "timestream" }, { "kind", "ocr" }, { "confidence", Math.Round(Math.Max(0, Math.Min(1, confidence)), 2) }, { "needs_review", confidence < 0.8 } } },
                { "match", match }, { "me", me }, { "events", new object[0] } };
            return js.Serialize(o);
        }
        // writes name.json.tmp, then renames it to name.json (the contract's atomic rule); "" when sent, else why not
        internal string ExportOcrSnapshot(string id)
        {
            if (J.S(cfg, "external_ingest") != "True" && ocrInboxTest == null) return "The collector switch is off (Settings > Collector turns it on).";
            var rec = BuildTimeline(id); double end = rec.EndedAt.HasValue ? (rec.EndedAt.Value.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds : double.NaN;
            var line = ScreenLineFor(id, end);
            if (line == null) return "Your line isn't confirmed for this game. Read its end-of-match screen and confirm your row first.";
            string json = OcrSnapshotJson(rec, line, 0.9);
            if (json == null) return "This game is missing its end time, result or hero.";
            var chk = ExternalIngestSource.Validate(json, J.S(cfg, "player_id")); if (!chk.Ok) return "Not sent: " + chk.Why;
            try
            {
                Directory.CreateDirectory(OcrInbox);
                string name = "ocr-" + Regex.Replace(id, "[^A-Za-z0-9_-]", "") + ".json", path = Path.Combine(OcrInbox, name);
                File.WriteAllText(path + ".tmp", json, new System.Text.UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".tmp", path);
            }
            catch (Exception ex) { return "Couldn't write: " + ex.Message; }
            return "";
        }

        // ------------------------------------------------------------ self-tests (2.0.1)
        void Fix201SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<List<FrameworkElement>> els = () => all((DependencyObject)Content).OfType<FrameworkElement>().ToList();
            Func<List<string>> tags = () => els().Select(x => x.Tag as string).Where(x => x != null).ToList();
            Func<List<string>> texts = () => els().OfType<TextBlock>().Select(x => x.Text ?? "").ToList();
            Action<FrameworkElement> click = el => el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = el });
            // STATS draws only an empty-profile card when there's no profile (the public copy): its own test covers that
            Func<bool> statsDrawn = () => { var pl = J.G(D, "player"); return pl != null && (J.G(pl, "heroStats") != null || J.G(pl, "heroStatsQp") != null || J.A(pl, "prof").Length > 0); };
            Action flush = () => Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle);
            step("2.0.1 PROFICIENCY local only: no outside-tracker action or UID, LOCAL ONLY / OCR / MANUAL badges, 4 scopes, manual levels in their own file", () =>
            {
                var keepS = profScope;
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-manual-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                var keepM = state.ContainsKey("profManual") ? state["profManual"] : null;
                try
                {
                    profScope = "all"; Show("prof"); var tx = texts(); var tg = tags();
                    var bad = tx.FirstOrDefault(t => Regex.IsMatch(t, "RIVALSDATA ↗|OPEN MY RIVALSDATA|REFRESH ON RIVALSVISION|Paste from RivalsData|RivalsVision says|from your public profile \\(UID"));
                    if (bad != null) throw new Exception("outside tracker on PROFICIENCY: " + bad);
                    string uid = J.S(cfg, "player_id"); if (uid.Length >= 5 && tx.Any(t => t.Contains(uid))) throw new Exception("the UID is shown on PROFICIENCY");
                    if (ProfScopes.Any(sc => !tg.Contains("prof:scope:" + sc[0]))) throw new Exception("scope chips");
                    var prof = J.A(J.G(D, "player"), "prof");
                    if (prof.Length > 0 && !tg.Any(t => t.StartsWith("prof:badge:"))) throw new Exception("no source badges");
                    if (prof.Length > 0 && !tg.Contains("prof:use")) throw new Exception("no games / time line");
                    if (ProfBadge(new Dictionary<string, object> { { "man", true } }) != "MANUAL" || ProfBadge(new Dictionary<string, object> { { "ocr", true } }) != "OCR" || ProfBadge(new Dictionary<string, object>()) != "LOCAL ONLY") throw new Exception("badge rule");
                    profScope = "g18"; Show("prof"); tg = tags();
                    if (!tg.Contains("grind:card") || !tg.Contains("grind:isolated") || !tg.Contains("grind:badge")) throw new Exception("18v18 scope has no grind card");
                    // the manual level file: written with .tmp + replace, cleared again
                    manualProfTest = tmp; var p0 = prof.FirstOrDefault(x => J.N(x, "lv") >= 1 && J.N(x, "lv") < ProfMaxLv() - 2 && !(J.G(x, "man") is bool));
                    if (p0 != null)
                    {
                        string hid = J.S(p0, "id"); int lv = (int)J.N(p0, "lv") + 2;
                        if (!SetManualProf(hid, lv.ToString())) throw new Exception("manual level not set");
                        var f = js.DeserializeObject(File.ReadAllText(tmp)) as Dictionary<string, object>;
                        if (f == null || J.N(J.G(f, hid), "lv") != lv || File.Exists(tmp + ".tmp")) throw new Exception("manual-proficiency.json not written");
                        Show("prof"); if (!tags().Contains("prof:badge:MANUAL")) throw new Exception("no MANUAL badge");
                        ClearManualProf(hid); f = js.DeserializeObject(File.ReadAllText(tmp)) as Dictionary<string, object>;
                        if (f == null || f.ContainsKey(hid)) throw new Exception("manual level not cleared in the file");
                    }
                }
                finally { manualProfTest = null; profScope = keepS; if (keepM == null) state.Remove("profManual"); else state["profManual"] = keepM; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { } LoadData(); Show("home"); }
            });
            step("2.0.1 18v18: own scope on STATS and PROFICIENCY, sessions logged by hand, kept out of Tilt Guard / Ranked Read / Impact", () =>
            {
                if (!IsGrindMode("18v18") || !IsGrindMode("Lord farm 18 vs 18") || IsGrindMode("Quick Play") || IsGrindMode("Competitive") || IsGrindMode("")) throw new Exception("mode rule");
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-grind-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                var keepM = statsMode; var keepH = statsHero;
                try
                {
                    grindTest = tmp;
                    var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                    if (AddGrindSession(h0.Id, "0", "30", "") == "" || AddGrindSession(h0.Id, "3", "x", "") == "" || AddGrindSession("nope", "3", "30", "") == "") throw new Exception("a bad session was saved");
                    var before = LocalHeroUse(h0.Id, "qpr");
                    if (AddGrindSession(h0.Id, "4", "60", "pace 15 min a level") != "") throw new Exception("session not saved");
                    var g = LocalHeroUse(h0.Id, "g18"); if (g.Item1 < 4 || g.Item2 < 3600) throw new Exception("grind not counted: " + g.Item1);
                    var after = LocalHeroUse(h0.Id, "qpr"); if (after.Item1 != before.Item1 || after.Item2 != before.Item2) throw new Exception("18v18 leaked into QP + RANKED");
                    var every = LocalHeroUse(h0.Id, "all"); if (every.Item1 != before.Item1 + g.Item1) throw new Exception("ALL MODES isn't QP + ranked + 18v18");
                    if (statsDrawn())
                    {
                        statsMode = "g18"; statsHero = h0.Id; Show("stats"); var tg = tags();
                        if (!tg.Contains("grind:card") || all(YouPart("stats")).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "impact:card")) || tg.Contains("wrapped:card") || tg.Any(t => t.StartsWith("tilt:"))) throw new Exception("18v18 STATS mixes in Impact / Wrapped / Tilt Guard");
                        if (!tags().Contains("stats:herorow:" + h0.Id)) throw new Exception("logged hero not in YOUR HEROES on 18v18");
                        statsMode = "every"; Show("stats"); if (!texts().Any(t => t.Contains("games, all modes"))) throw new Exception("ALL MODES rows");
                    }
                    // Ranked Read never sees 18v18: it reads mine.* only, and build.py sets 18v18 games aside before those are worked out
                    var mi = new Dictionary<string, object> { { "rankGraph", new object[] { new Dictionary<string, object> { { "rs", 4000.0 } }, new Dictionary<string, object> { { "rs", 4010.0 } } } } };
                    var r1 = BuildRankedRead(mi).Head; var pl = J.O(J.G(D, "player")); object kg = null; bool had = pl != null && pl.TryGetValue("grind18", out kg);
                    if (pl != null) pl["grind18"] = new Dictionary<string, object> { { "g", 99.0 } };
                    var r2 = BuildRankedRead(mi).Head; if (pl != null) { if (had) pl["grind18"] = kg; else pl.Remove("grind18"); }
                    if (r1 != r2) throw new Exception("Ranked Read changed with 18v18 data");
                }
                finally { grindTest = null; statsMode = keepM; statsHero = keepH; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { } Show("home"); }
            });
            step("2.0.1 STATS: sort (MOST PLAYED / HIGHEST IMPACT / PROFICIENCY / WIN RATE), names break ties, click glides to the hero, counts add up with SEASON WRAPPED", () =>
            {
                var nm = new Dictionary<string, string> { { "a", "Spider-Man" }, { "b", "Elsa Bloodstone" }, { "c", "Loki" } };
                Func<string, double> zero = i => 0, nan = i => double.NaN;
                if (string.Join(",", SortHeroIds(nm.Keys, "played", zero, nan, nan, nan, i => nm[i])) != "b,c,a") throw new Exception("ties not by name");
                var gm = new Dictionary<string, double> { { "a", 10 }, { "b", 2 }, { "c", 5 } }; var ie = new Dictionary<string, double> { { "a", 40 }, { "b", 70 }, { "c", double.NaN } };
                if (string.Join(",", SortHeroIds(nm.Keys, "played", i => gm[i], i => ie[i], nan, nan, i => nm[i])) != "a,c,b") throw new Exception("most played");
                if (string.Join(",", SortHeroIds(nm.Keys, "impact", i => gm[i], i => ie[i], nan, nan, i => nm[i])) != "b,a,c") throw new Exception("impact (no score last)");
                var wr = new Dictionary<string, double> { { "a", 50 }, { "b", 100 }, { "c", 60 } };
                if (string.Join(",", SortHeroIds(nm.Keys, "wr", i => gm[i], nan, nan, i => wr[i], i => nm[i])) != "c,a,b") throw new Exception("win rate (under 3 games last)");
                var keepM = statsMode; var keepH = statsHero; var keepS = statsSort;
                try
                {
                    if (!statsDrawn()) return;
                    statsMode = "all"; statsSort = "played"; statsHero = null; Show("stats"); var tg = tags();
                    if (HeroSorts.Any(x => !tg.Contains("stats:sort:" + x[0]))) throw new Exception("sort chips");
                    var rows = tg.Where(t => t.StartsWith("stats:herorow:")).Select(t => t.Substring(14)).ToList();
                    // parity: SEASON WRAPPED's games per hero = the QP + RANKED rows (both from the games saved this season)
                    foreach (var w in J.A(J.G(J.G(D, "player"), "wrapped"), "heroes"))
                    {
                        double q = J.N(w, "q"), r = J.N(w, "r"), g = J.N(w, "g");
                        if (!double.IsNaN(q) && q + r != g) throw new Exception("wrapped split doesn't add up for " + J.S(w, "id"));
                        var row = els().FirstOrDefault(x => Equals(x.Tag, "stats:herorow:" + J.S(w, "id")));
                        g += J.A(J.G(D, "player"), "recent").Count(m => J.S(m, "mode") == "Other" && J.S(m, "h") == J.S(w, "id"));   // a game whose mode nobody could read counts for the hero, not in the season cards
                        if (row != null && !all(row).OfType<TextBlock>().Any(t => (t.Text ?? "").StartsWith(g + " games"))) throw new Exception("YOUR HEROES vs SEASON WRAPPED for " + J.S(w, "id") + ": wrapped " + g + ", row " + string.Join("|", all(row).OfType<TextBlock>().Select(t => t.Text)));
                    }
                    if (rows.Count >= 2)
                    {
                        string target = rows[rows.Count - 1]; lastScrollTarget = double.NaN;
                        click(els().First(x => Equals(x.Tag, "stats:herorow:" + target))); flush(); flush();
                        if (statsHero != target) throw new Exception("click didn't pick the hero");
                        if (double.IsNaN(lastScrollTarget)) throw new Exception("no scroll to the hero after the click");
                        var hc = els().FirstOrDefault(x => Equals(x.Tag, "stats:hero")); UpdateLayout();
                        DependencyObject sv0 = hc; while (sv0 != null && !(sv0 is ScrollViewer)) sv0 = VisualTreeHelper.GetParent(sv0);
                        var sv = sv0 as ScrollViewer;
                        if (sv != null && lastScrollTarget > 1 && sv.VerticalOffset < 1) throw new Exception("the page jumped to the top");
                        if (sv != null) { double y = hc.TransformToAncestor(sv).Transform(new Point(0, 0)).Y; if (y < -2 || y > sv.ViewportHeight) throw new Exception("the hero isn't in view: " + y); }
                        statsSort = "impact"; Show("stats"); var ids = tags().Where(t => t.StartsWith("stats:herorow:")).Select(t => t.Substring(14)).ToList();
                        for (int i = 1; i < ids.Count; i++) { double a = HeroImpact(ids[i - 1]), b = HeroImpact(ids[i]); if (!double.IsNaN(b) && (double.IsNaN(a) || a < b)) throw new Exception("HIGHEST IMPACT order"); }
                    }
                }
                finally { statsMode = keepM; statsHero = keepH; statsSort = keepS; Show("home"); }
            });
            step("2.0.1 RANKED PLAN > NOT ON THIS PC: estimated vs not available, resolver buttons work; one sample label everywhere", () =>
            {
                if (J.G(D, "mine") == null || J.G(D, "player") == null) return;
                Show("plan"); var tg = tags();
                if (!tg.Contains("plan:nopc:estimated") || !tg.Contains("plan:nopc:unavailable") || tg.Count(t => t == "plan:nopc:est") != 4 || tg.Count(t => t == "plan:nopc:na") != 3) throw new Exception("not split");
                var bs = els().Where(x => Equals(x.Tag, "plan:resolve")).ToList(); if (bs.Count != 4) throw new Exception("resolver buttons: " + bs.Count);
                var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    lastResolver = ""; click(bs[2]); if (lastResolver != "inbox") throw new Exception("inbox button");
                    Show("plan"); bs = els().Where(x => Equals(x.Tag, "plan:resolve")).ToList(); click(bs[0]);
                    if (lastResolver != "coach" || (J.A(J.G(D, "player"), "recent").Length > 0 && (page != "match" || inspectTab != "coach"))) throw new Exception("markers button didn't open Coach & map");
                }
                finally { inspectId = keepI; inspectTab = keepT; Show("home"); }
                if (SampleLabel(57) != "last 10 of 57 games" || SampleLabel(4) != "4 games" || SampleLabel(double.NaN) != NeedsCapture) throw new Exception("sample label");
                Show("plan");
                var gl = els().Where(x => Equals(x.Tag, "plan:grades:n")).OfType<TextBlock>().Select(x => x.Text).ToList();
                if (gl.Any(t => !(t.StartsWith("last 10 of ") || Regex.IsMatch(t, @"^\d+ games?$") || t == "not graded yet"))) throw new Exception("YOUR 7 AREAS label: " + string.Join("|", gl));
                Show("home");
            });
            step("2.0.1 Coach & map diagnostics, phases in the AI prompt, map step / fight rings; MATCH order last game → breakdown → sessions", () =>
            {
                var rec = new LocalTimelineRecord { DurationSec = 600, Role = "Duelist", HeroName = "Test" };
                rec.Me["kills"] = 20.0; rec.Me["deaths"] = 10.0; rec.Me["assists"] = 4.0; rec.Me["finalHits"] = 6.0; rec.Me["damageDealt"] = 24000.0; rec.Ctx["usualD10"] = 5.0; rec.Ctx["lobbyKA10"] = 20.0;
                foreach (var e in new[] { Tuple.Create(30.0, "death", "staggered"), Tuple.Create(100.0, "ult", "ready"), Tuple.Create(110.0, "death", ""), Tuple.Create(200.0, "ult", "ready"), Tuple.Create(230.0, "ult", "used"), Tuple.Create(235.0, "death", "") })
                    rec.Events.Add(new TimelineEvent { At = e.Item1, Type = e.Item2, Data = e.Item3 });
                var dg = CoachDiagnostics(rec); var keys = string.Join(",", dg.Select(x => x.Key));
                if (keys != "opening,conversion,survival,ult,next".Replace("survival", "pacing")) throw new Exception("layers: " + keys);
                var op = dg[0]; if (op.Gap || !op.Value.StartsWith("2 of 4 fights") || !op.Read.Contains("staggered")) throw new Exception("opening: " + op.Value + " | " + op.Read);
                if (!dg[1].Value.StartsWith("4k damage per final hit") || !dg[1].Read.Contains("others took most of the kills")) throw new Exception("conversion: " + dg[1].Value);
                if (!dg[2].Read.Contains("over-committing")) throw new Exception("pacing: " + dg[2].Read);
                if (!dg[3].Value.Contains("1 lost holding it") || !dg[3].Read.Contains("followed by your death")) throw new Exception("ult: " + dg[3].Value + " | " + dg[3].Read);
                if (dg[4].Gap || dg[4].Read == "") throw new Exception("no prescription");
                var none = CoachDiagnostics(new LocalTimelineRecord());
                if (none.Take(4).Any(x => !x.Gap || !x.Read.StartsWith(NeedsCapture)) || none.Any(x => (x.Value + x.Read).Contains("NaN"))) throw new Exception("empty record");
                var ph = PhaseNotes(rec); if (ph.Count != 3 || (int)ph[0]["deaths"] != 2 || (int)ph[1]["deaths"] != 1) throw new Exception("phases");
                var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); if (g0 == null) return;
                string id = J.S(g0, "id");
                string pr = CoachVodPrompt(id, null, null, null);
                if (!pr.Contains("\"phases\":[") || !pr.Contains("\"diagnostics\":[") || !pr.Contains("\"layer\":\"opening\"")) throw new Exception("AI prompt has no phases / diagnostics");
                var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    inspectId = id; inspectTab = "coach"; Show("match"); var tg = tags();
                    if (!tg.Contains("coach:card:diag") || tg.Count(t => t.StartsWith("coach:diag:") && t != "coach:diag:todo" && t != "coach:diag:server") != 5) throw new Exception("diagnostics zone: " + string.Join(",", tg.Where(t => t.Contains("diag"))));
                    if (tg.Count(x => x == "coach:server") != 1) throw new Exception("one Not captured line");
                    inspectTab = "analysis"; Show("match"); if (!tags().Contains("coach:diag") && J.G(MatchStats(), id) != null) throw new Exception("ANALYSIS has no diagnostics");
                }
                finally { inspectId = keepI; inspectTab = keepT; Show("home"); }
            });
            step("2.0.1 web updates switch (off: no downloads, no live match, no RivalsVision links), inbox 18v18 to the grind log, Read my screen snapshot to the inbox", () =>
            {
                if (!MainWindow.FreshConfigText.Contains("\"web_updates\": false")) throw new Exception("a fresh install doesn't start with web updates off");
                var keepLive = cfg.ContainsKey("rivalsvision_live") ? cfg["rivalsvision_live"] : null;
                string g1 = Path.Combine(Path.GetTempPath(), "timestream-selftest-grind-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                string ib = Path.Combine(Path.GetTempPath(), "timestream-selftest-ocr-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                string hp = Path.Combine(Path.GetTempPath(), "timestream-selftest-screen-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                try
                {
                    cfg.Remove("rivalsvision_live");
                    webTest = false; if (RvLiveOn || BridgeOn) throw new Exception("live match / browser helper on with web updates off");
                    webTest = true; if (!RvLiveOn) throw new Exception("live match off with web updates on");
                    webTest = null;
                    string mn;
                    if (ContractMode("Quick Play", out mn) != "Quick Play" || ContractMode("18 vs 18 Lord farm", out mn) != "18v18" || ContractMode("Arcade", out mn) != "Other" || mn != "Arcade") throw new Exception("contract mode");
                    // an 18v18 inbox file lands in the grind log (with its length), nowhere else
                    grindTest = g1;
                    var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                    string end = DateTimeOffset.Now.AddMinutes(-5).ToString("o");
                    string f18 = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"ocr\",\"confidence\":0.6,\"needs_review\":true},\"match\":{\"endedAt\":\"" + end + "\",\"mode\":\"18v18\",\"result\":\"win\",\"durationSec\":720},\"me\":{\"heroIds\":[\"" + h0.Id + "\"],\"kills\":30,\"deaths\":4}}";
                    var vr = ExternalIngestSource.Validate(f18); if (!vr.Ok || !vr.Grind) throw new Exception("18v18 file refused: " + vr.Why);
                    var qpBefore = LocalHeroUse(h0.Id, "qpr");
                    string msg = IngestGrind(vr); if (!msg.StartsWith("18v18 game from collector")) throw new Exception(msg);
                    var gs = GrindSessions(); if (gs.Count != 1 || J.S(gs[0], "src") != "inbox" || J.N(gs[0], "min") != 12) throw new Exception("grind log entry");
                    var qpAfter = LocalHeroUse(h0.Id, "qpr"); if (qpAfter.Item1 != qpBefore.Item1) throw new Exception("inbox 18v18 leaked into QP + RANKED");
                    // READ MY SCREEN -> inbox: a confirmed line for a saved game becomes an "ocr" file, written .tmp then .json
                    var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(); if (g0 == null) return;
                    string id = J.S(g0, "id"); var rec = BuildTimeline(id); if (!rec.EndedAt.HasValue) return;
                    cfg["player_id"] = "1111111111";   // made-up, memory only
                    var line = new Dictionary<string, object> { { "hero", rec.HeroId != "" ? rec.HeroId : h0.Id }, { "kills", 9L }, { "deaths", 3L }, { "assists", 4L }, { "damageDealt", 12000L }, { "healingGiven", null }, { "damageBlocked", null } };
                    histPathTest = hp;
                    WriteJsonFile(hp, new Dictionary<string, object> { { "matches", new object[] { new Dictionary<string, object> { { "id", "t1" }, { "at", rec.EndedAt.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "result", rec.Result }, { "replay", "" }, { "meConfirmed", true }, { "myLine", line }, { "players", new object[0] } } } } }, false, false);
                    ocrInboxTest = ib;
                    string err = ExportOcrSnapshot(id); if (err != "") throw new Exception("export: " + err);
                    var sent = Directory.GetFiles(ib); if (sent.Length != 1 || !sent[0].EndsWith(".json")) throw new Exception("inbox files: " + string.Join(",", sent.Select(Path.GetFileName)));
                    string txt = File.ReadAllText(sent[0]);
                    var chk = ExternalIngestSource.Validate(txt, "1111111111"); if (!chk.Ok || chk.Kind != "ocr") throw new Exception("exported file fails the contract: " + chk.Why);
                    if (!txt.Contains("\"healingReceived\":null") || !txt.Contains("\"uid\":\"1111111111\"") || txt.Contains("\"players\"") || txt.Contains("\"lobby\"")) throw new Exception("exported file content");
                    if (ExternalIngestSource.Validate(txt, "2222222222").Ok) throw new Exception("the snapshot passes for another account");
                }
                finally
                {
                    webTest = null; grindTest = null; ocrInboxTest = null; histPathTest = null;
                    if (keepLive == null) cfg.Remove("rivalsvision_live"); else cfg["rivalsvision_live"] = keepLive;
                    if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    try { File.Delete(g1); File.Delete(g1 + ".bak"); File.Delete(hp); File.Delete(hp + ".bak"); Directory.Delete(ib, true); } catch { }
                }
            });
            step("2.0.1 inbox events become that game's replay markers (first file wins, your own markers stay); 18v18 log first file wins; wording has no collector nudge or MMR", () =>
            {
                if (NeedsCapture != "Not recorded") throw new Exception("RANKED PLAN still says: " + NeedsCapture);
                var g0 = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => !double.IsNaN(J.N(x, "t")) && J.S(x, "h") != "");
                if (g0 != null)
                {
                    string id = J.S(g0, "id"); object keep; bool had = ReplaySaved.TryGetValue(id, out keep);
                    try
                    {
                        ReplaySaved[id] = new Dictionary<string, object> { { "marks", new object[] { new Dictionary<string, object> { { "at", "0:20" }, { "n", "my own note" }, { "k", "note" } } } } };
                        string end = DateTimeOffset.FromUnixTimeSeconds((long)J.N(g0, "t")).ToString("o");
                        string f = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"ocr\"},\"match\":{\"endedAt\":\"" + end + "\",\"mode\":\"Quick Play\",\"result\":\"win\"},\"me\":{\"heroIds\":[\"" + J.S(g0, "h") + "\"]},"
                            + "\"events\":[{\"at\":40,\"type\":\"death\",\"data\":{\"cause\":\"staggered\"},\"pos\":{\"x\":0.4,\"y\":0.6}},{\"at\":95,\"type\":\"ult\",\"data\":{\"state\":\"ready\"}},{\"at\":120,\"type\":\"ult\",\"data\":{\"state\":\"used\"}},{\"at\":121,\"type\":\"assist\",\"data\":null}]}";
                        var v = ExternalIngestSource.Validate(f); if (!v.Ok) throw new Exception("test file refused: " + v.Why);
                        if (FindGameFor(v) != id) throw new Exception("the file didn't match its game");
                        string m1 = AutoMarkersFromIngest(v); if (!m1.StartsWith("3 markers")) throw new Exception("auto markers: " + m1);
                        var marks = J.A(ReplaySaved[id], "marks");
                        if (marks.Length != 4 || J.S(marks[0], "n") != "my own note" || J.S(marks[1], "dc") != "staggered" || J.N(marks[1], "x") != 0.4 || J.S(marks[2], "k") != "ultready" || J.S(marks[3], "k") != "ult") throw new Exception("markers: " + js.Serialize(marks));
                        string m2 = AutoMarkersFromIngest(v); if (!m2.Contains("first file wins") || J.A(ReplaySaved[id], "marks").Length != 4) throw new Exception("second file changed the markers: " + m2);
                        var rec = BuildTimeline(id); if (rec.Events.Count(x => x.Type == "death") < 1) throw new Exception("Coach & map doesn't see the auto markers");
                        var none = ExternalIngestSource.Validate(f.Replace(end, DateTimeOffset.FromUnixTimeSeconds((long)J.N(g0, "t") - 3600 * 24 * 300).ToString("o")));
                        if (none.Ok && FindGameFor(none) == id) throw new Exception("a file far from the game matched it");
                    }
                    finally { if (had) ReplaySaved[id] = keep; else ReplaySaved.Remove(id); }
                }
                string g1 = Path.Combine(Path.GetTempPath(), "timestream-selftest-grind-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                try
                {
                    grindTest = g1; var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                    string f18 = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"external_adapter\"},\"match\":{\"matchId\":\"x1\",\"endedAt\":\"" + DateTimeOffset.Now.AddMinutes(-3).ToString("o") + "\",\"mode\":\"Other\",\"modeName\":\"18v18\",\"result\":\"loss\",\"durationSec\":600},\"me\":{\"heroIds\":[\"" + h0.Id + "\"]}}";
                    var v = ExternalIngestSource.Validate(f18); if (!v.Ok || !v.Grind) throw new Exception("adapter 18v18 refused: " + v.Why);
                    IngestGrind(v); string again = IngestGrind(v);
                    if (GrindSessions().Count != 1 || !again.Contains("first file wins")) throw new Exception("the same 18v18 game was logged twice");
                }
                finally { grindTest = null; try { File.Delete(g1); File.Delete(g1 + ".bak"); } catch { } }
                Show("plan"); var tx = texts();
                var bad = tx.FirstOrDefault(t => t.Contains("Needs collector") || Regex.IsMatch(t, @"\bMMR\b") && !t.Contains("matchmaking"));
                if (bad != null) throw new Exception("RANKED PLAN still says: " + bad);
                Show("home");
            });
        }
    }
}
