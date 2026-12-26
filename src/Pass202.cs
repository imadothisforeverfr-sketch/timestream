// Timestream 2.0.2 engineering pass (user GO 2026-12-18). Local only: no scraping, no API calls, no Overwolf, no collector code.
// - Collector as a data source (user: "i dont want it bundled into the app but i want it to read that collector for all its info"):
//   every accepted inbox file (match-ingest.v1) is saved, your own line only, in data\inbox-matches.json. build.py adds those games
//   to your saved games for each build (inbox_games), unless a saved game already covers them: what's already saved wins.
// - IMPACT SCORE bars: a tooltip per bar (when, map, mode, hero, result, K/D/A, score, against 50), from build.py's ie.seqInfo.
// - Provenance chips on the score cards (what window, which file, when it was worked out) and FORCE UPDATE (Ctrl+F5).
// - One scroll memory for every page: kept per page + sub-tab / filter, and across redraws, sorts and refreshes.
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
        // ------------------------------------------------------------ inbox matches -> your games
        internal static string inboxMatchesTest;   // self-test only
        string InboxMatchesPath { get { return inboxMatchesTest ?? Path.Combine(root, "data", "inbox-matches.json"); } }
        Dictionary<string, object> InboxMatches()
        {
            try { var d = ReadJson(InboxMatchesPath) as Dictionary<string, object>; if (d != null) return TakenOnly(d); } catch { }
            return new Dictionary<string, object>();
        }
        // Until 2026-12-24 the scoreboard's "blocked" number was kept as "blk". It is the damage you took (the same number a replay file and
        // the old profile page give), so games saved before get the one name too: your line, how sure it is, and all twelve rows.
        internal static Dictionary<string, object> TakenOnly(Dictionary<string, object> all)
        {
            Action<object> one = x => { var d = x as Dictionary<string, object>; object v; if (d == null || !d.TryGetValue("blk", out v)) return; d.Remove("blk"); if (!d.ContainsKey("tk")) d["tk"] = v; };
            foreach (var e in all.Values) { one(J.G(e, "ln")); one(J.G(e, "cf")); foreach (var x in J.A(e, "lob")) one(x); var g = e as Dictionary<string, object>; if (g != null) WholeGameAcc(g); }
            return all;
        }
        // 2.0.3: read-only callers (COACH'S READ per game, RANKED PLAN tiles, STATS) share one parsed copy until the file changes
        // (path + size + write time), instead of reading and parsing the whole file for every row. Writers use InboxMatches().
        Dictionary<string, object> inboxCache; string inboxCacheKey;
        internal int inboxCacheReads;   // self-test: how many real reads
        Dictionary<string, object> InboxMatchesRead()
        {
            string key = "";
            try { var fi = new FileInfo(InboxMatchesPath); key = fi.Exists ? InboxMatchesPath + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks : InboxMatchesPath + "|none"; } catch { }
            if (inboxCache != null && key != "" && key == inboxCacheKey) return inboxCache;
            inboxCacheReads++; inboxCache = InboxMatches(); inboxCacheKey = key; return inboxCache;
        }
        static bool NumOk(Dictionary<string, object> d, string k, out double v) { v = double.NaN; object o; return d != null && d.TryGetValue(k, out o) && o != null && ExternalIngestSource.Num(o, out v) && v >= 0; }
        // how good a record is: reviewed beats needs_review, a typed / looked-up line beats a screen read, then confidence
        internal static double RecordQuality(string kind, bool needsReview, double conf)
        {
            int kr = kind == Replay206.Kind ? 3 : kind == "ocr" || kind == "screen-capture" ? 1 : 2;
            return (needsReview ? 0 : 10) + kr * 2 + (double.IsNaN(conf) ? 0.5 : conf);
        }
        // "saved" | "upgraded" (a better record for a game already saved: updated in place) | "dup" (same or weaker: kept as it was)
        // | "nostats" (no K/D/A or length: not a game you can count) | anything else = why not
        internal string SaveInboxMatch(IngestResult r)
        {
            if (r == null || !r.Ok || r.Match == null || r.Me == null) return "not a checked file";
            if (IsSampleSource(r.Source)) return "sample";   // the collector's --sample / test files are made up: never one of your games
            DateTimeOffset end; if (!DateTimeOffset.TryParse(ExternalIngestSource.Str(r.Match, "endedAt"), CultureInfo.InvariantCulture, DateTimeStyles.None, out end)) return "no end time";
            var hs = J.A(r.Me, "heroIds"); string hero = hs.Length > 0 ? hs[0] as string ?? "" : "";
            double k, d, a, dur;
            bool nk = !NumOk(r.Me, "kills", out k) | !NumOk(r.Me, "deaths", out d) | !NumOk(r.Me, "assists", out a);
            if (!NumOk(r.Match, "durationSec", out dur) || dur <= 0 || nk && (r.Kind != "screen-capture" || r.Grind)) return "nostats";   // 3.0.2: a match the collector watched is listed without them
            string mid = ExternalIngestSource.Str(r.Match, "matchId"), rid = ExternalIngestSource.Str(r.Match, "replayId");
            string mode = ExternalIngestSource.Str(r.Match, "mode"), mname = ExternalIngestSource.Str(r.Match, "modeName");
            if (r.Grind) mode = "18v18"; else if (mode == "Other" && mname != "") mode = mname;
            long t = end.ToUnixTimeSeconds();
            double q = nk ? 0 : RecordQuality(r.Kind, r.NeedsReview, r.Confidence);   // any record with numbers beats one without
            var all = InboxMatches();
            // the same game: same matchId, same replay code, or the same hero ending within 120 s
            string key = all.Keys.FirstOrDefault(x =>
            {
                var o = all[x];
                return (mid != "" && J.S(o, "matchId") == mid) || (rid != "" && J.S(o, "replayId") == rid)
                    || (J.S(o, "hero") == hero && Math.Abs(J.N(o, "t") - t) <= 120 && !(mid != "" && J.S(o, "matchId") != "" && J.S(o, "matchId") != mid));   // two different matchIds are two games
            });
            bool upgrade = false;
            if (key != null)
            {
                double oq = J.N(all[key], "q"); if (double.IsNaN(oq)) oq = 0;
                bool more = r.Kind == Replay206.Kind && r.Replay != null && J.S(all[key], "kind") == r.Kind && !(J.N(all[key], "rv") >= Replay206.Format);   // the same replay, read by a newer Timestream
                if (q <= oq && !more)
                {   // 2.0.2: an equal / weaker record still fills what the kept one lacks (field by field, the contract), nothing it has changes
                    var probe = new Dictionary<string, object>(); AddCaptureParts(probe, r);
                    var kept = all[key] as Dictionary<string, object>;
                    if (kept == null) return "dup"; bool fill = FillMissing(kept, probe);
                    if (rid != "" && J.S(kept, "replayId") == "") { kept["replayId"] = rid; fill = true; } if (mid != "" && J.S(kept, "matchId") == "") { kept["matchId"] = mid; fill = true; }   // 3.0.3: the codes too
                    if (!fill) return "dup";
                    if (SelfTest && inboxMatchesTest == null) return "filled";
                    try { WriteJsonFile(InboxMatchesPath, all, false, true); } catch (Exception ex) { return "couldn't save: " + ex.Message; }
                    return "filled";
                }
                upgrade = true;
            }
            else key = mid != "" ? "m:" + mid : rid != "" ? "r:" + rid : "t:" + t + ":" + hero;
            var e = new Dictionary<string, object> {
                { "t", t }, { "mode", mode }, { "map", ExternalIngestSource.Str(r.Match, "map") }, { "hero", hero }, { "out", ExternalIngestSource.Str(r.Match, "result") },
                { "k", nk ? null : (object)(long)k }, { "d", nk ? null : (object)(long)d }, { "a", nk ? null : (object)(long)a }, { "dur", Math.Round(dur) }, { "kind", r.Kind }, { "name", r.Source }, { "q", Math.Round(q, 3) },
                { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) } };
            if (mid != "") e["matchId"] = mid; if (rid != "") e["replayId"] = rid;
            if (r.NeedsReview) e["needsReview"] = true; if (nk) e["nk"] = true;
            AddCaptureParts(e, r);   // 2.0.2: stat line, abilities, event digest (Capture202.cs)
            if (upgrade) { FillMissing(e, all[key] as Dictionary<string, object>); if (mid == "" && J.S(all[key], "matchId") != "") e["matchId"] = J.S(all[key], "matchId"); if (rid == "" && J.S(all[key], "replayId") != "") e["replayId"] = J.S(all[key], "replayId"); }
            if (upgrade) { object up; e["upgrades"] = (all[key] is Dictionary<string, object> && ((Dictionary<string, object>)all[key]).TryGetValue("upgrades", out up) ? Convert.ToInt32(up) : 0) + 1; }
            all[key] = e;
            if (SelfTest && inboxMatchesTest == null) return upgrade ? "upgraded" : "saved";
            try { Directory.CreateDirectory(Path.GetDirectoryName(InboxMatchesPath)); WriteJsonFile(InboxMatchesPath, all, false, true); }
            catch (Exception ex) { return "couldn't save: " + ex.Message; }
            return upgrade ? "upgraded" : "saved";
        }
        internal static bool IsSampleSource(string name) { name = (name ?? "").ToLowerInvariant(); return name.Contains("sample") || name.Contains("selftest") || name.Contains("smoke"); }
        // what the app says when a file is accepted (Ingest17's watcher calls this on the UI thread)
        internal string IngestAccepted(IngestResult r) { string code; return IngestAccepted(r, out code); }
        internal string IngestAccepted(IngestResult r, out string code)
        {
            string saved; try { saved = SaveInboxMatch(r); } catch (Exception ex) { saved = ex.Message; }
            int prof = 0; try { prof = SaveInboxProficiency(r); } catch { }
            if (saved == "filled") saved = "upgraded";   // counted with the updates: the saved game gained parts
            string profNote = prof > 0 ? " Proficiency: " + prof + " hero" + (prof == 1 ? "" : "es") + " read." : "";
            if (prof > 0 && saved != "saved" && saved != "upgraded") ScheduleLocalRebuild(FastRebuildSecs, "Proficiency from your collector is in ✔");
            code = saved; lastInboxFile = r.File; lastInboxAt = DateTime.Now;
            if (saved == "saved") NewGameIn206();
            if (saved == "saved" || saved == "upgraded") ScheduleLocalRebuild(FastRebuildSecs, "Your new game is in ✔");   // non-blocking build.py --build in a few seconds; pages keep their scroll
            if (r.Grind)
                return saved == "saved" ? "18v18 game from " + r.Source + " saved to your 18v18 log (never counted in ranked, Tilt Guard or Impact)."
                     : saved == "upgraded" ? "18v18 game from " + r.Source + " updated with a better record."
                     : saved == "dup" ? "18v18 game from " + r.Source + " is already saved with an equal or better record."
                     : IngestGrind(r);   // no K/D/A or length: logged as one game (and its time when known)
            string what = saved == "saved" && (r.Me == null || !r.Me.ContainsKey("kills") || r.Me["kills"] == null) ? "saved without your kills, deaths and assists (the scoreboard wasn't seen)" : saved == "saved" ? "saved as one of your games" : saved == "upgraded" ? "updated a saved game with a better record"
                : saved == "dup" ? "already saved with an equal or better record"
                : saved == "sample" ? "received (a sample / test file, so it isn't counted as one of your games)"
                : saved == "nostats" ? "received (no kills / deaths / assists or length, so it isn't counted as a game)" : "not saved: " + saved;
            return "Match file from " + r.Source + " " + what + IngestMarkNote(r) + "." + TimelineNote206(r) + profNote;
        }
        internal static string TimelineNote206(IngestResult r) { return r.TimelineWhy == "" ? "" : " The part for the full match page doesn't fit (" + r.TimelineWhy + "), so only your own numbers were kept."; }
        internal string lastInboxFile = ""; internal DateTime lastInboxAt = DateTime.MinValue;

        // ------------------------------------------------------------ collector inbox status (STATS, FORCE UPDATE)
        internal static string inboxDirTest;   // self-test only
        string InboxDir { get { return inboxDirTest ?? ExternalIngestSource.DefaultInbox; } }
        internal string InboxStatus()
        {
            bool on = J.S(cfg, "external_ingest") == "True" || inboxDirTest != null;
            if (!on) return "The collector is off (Settings > Collector turns it on).";
            int pend = 0, done = 0, rej = 0; string last = ""; DateTime lastT = DateTime.MinValue;
            try
            {
                if (Directory.Exists(InboxDir)) pend = Directory.GetFiles(InboxDir, "*.json").Length;
                string dd = Path.Combine(InboxDir, "done"), rd = Path.Combine(InboxDir, "rejected");
                if (Directory.Exists(dd)) { var fs = Directory.GetFiles(dd, "*.json"); done = fs.Length; foreach (var f in fs) { var w = File.GetLastWriteTime(f); if (w > lastT) { lastT = w; last = Path.GetFileName(f); } } }
                if (Directory.Exists(rd)) rej = Directory.GetFiles(rd, "*.json").Length;
            }
            catch { }
            if (lastInboxAt > lastT && lastInboxFile != "") { lastT = lastInboxAt; last = lastInboxFile; }
            string auto = inboxDirTest == null ? CollectorState206() : "";
            return "Collector: " + (ingest != null || inboxDirTest != null ? "watching" : "on, not running") + " · " + InboxMatchesRead().Count + " games saved from it · "
                + pend + " waiting · " + done + " done · " + rej + " rejected" + (last != "" ? " · last: " + last + " (" + lastT.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) + ")" : "") + (auto != "" ? "\n" + auto : "");
        }
        // FORCE UPDATE's handshake: read every waiting file now, count what happened
        internal string RescanInbox()
        {
            bool on = J.S(cfg, "external_ingest") == "True" || inboxDirTest != null;
            if (!on) return "inbox off";
            int nw = 0, up = 0, same = 0, rej = 0;
            var src = ingest ?? (inboxDirTest != null ? new ExternalIngestSource(InboxDir, null) : null);
            if (src == null) return "inbox not running";
            if (src.OwnUid == null) src.OwnUid = () => J.S(cfg, "player_id");
            foreach (var f in src.Pending().ToList())
            {
                IngestResult r = null; try { r = src.Process(f); } catch { }
                if (r == null) continue;
                if (!r.Ok) { rej++; continue; }
                string code; IngestAccepted(r, out code);
                if (code == "saved") nw++; else if (code == "upgraded") up++; else same++;
            }
            // files accepted before 2.0.2 (or while saving failed) sit in done\ unsaved: read them again, nothing is moved
            int back = 0;
            try
            {
                string dd = Path.Combine(InboxDir, "done");
                if (Directory.Exists(dd))
                    foreach (var f in Directory.GetFiles(dd, "*.json"))
                    {
                        IngestResult r = null; try { r = ExternalIngestSource.Validate(File.ReadAllText(f), J.S(cfg, "player_id")); } catch { }
                        if (r == null || !r.Ok) continue;
                        r.File = Path.GetFileName(f);
                        string code; try { code = SaveInboxMatch(r); } catch { code = ""; }
                        if (code == "saved" || code == "upgraded") back++;
                    }
            }
            catch { }
            if (back > 0) ScheduleLocalRebuild();
            return nw + " new, " + up + " updated, " + same + " already saved, " + rej + " rejected" + (back > 0 ? ", " + back + " picked up from done" : "");
        }

        // ------------------------------------------------------------ IMPACT SCORE bar tooltips
        internal string IeBarTip(object info, double v)
        {
            string sc = double.IsNaN(v) ? "—" : Math.Round(v).ToString(CultureInfo.InvariantCulture);
            if (info == null) return sc + " / 100";
            var lines = new List<string>();
            double t = J.N(info, "t");
            if (DateOk303(t) && t > 0) lines.Add(DateTimeOffset.FromUnixTimeSeconds((long)t).LocalDateTime.ToString("ddd MMM d · h:mm tt", CultureInfo.InvariantCulture));
            var h = Get(J.S(info, "h"));
            string where = string.Join(" · ", new[] { MapName(J.S(info, "map")), ModeName(J.S(info, "mode")) }.Where(x => x != ""));
            if (where != "") lines.Add(where);
            string o = J.S(info, "out"), res = o == "win" ? "WIN" : o == "draw" ? "DRAW" : o == "loss" ? "LOSS" : "";
            double k = J.N(info, "k"), d = J.N(info, "d"), a = J.N(info, "a");
            string kda = double.IsNaN(k) || double.IsNaN(d) || double.IsNaN(a) ? "" : "K/D/A " + k + "/" + d + "/" + a;
            lines.Add(string.Join(" · ", new[] { h != null ? h.Name : "", res, kda }.Where(x => x != "")));
            string delta = double.IsNaN(v) ? "" : " (" + (v >= 50 ? "+" : "−") + Math.Abs(Math.Round(v - 50)).ToString(CultureInfo.InvariantCulture) + " vs 50)";
            lines.Add("Impact " + sc + " / 100" + delta);
            return string.Join("\n", lines.Where(x => x != ""));
        }

        // ------------------------------------------------------------ provenance chips
        internal static FrameworkElement ProvChip(string text, string tag)
        {
            var tb = U.T(text, 11.5, P.Dim); tb.TextWrapping = TextWrapping.Wrap;
            var c = new Border { Child = tb, Background = P.Panel2, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Tag = tag, Margin = new Thickness(0, 2, 6, 4), HorizontalAlignment = HorizontalAlignment.Left };
            c.ToolTip = "Where these numbers come from and when they were worked out. Ctrl+F5 works them out again from what's saved on this PC.";
            return c;
        }
        // one clock everywhere: 9:05 PM. Clk12 for a time, At12 for a saved "2026-12-24 21:05"
        internal static string Clk12(DateTime t) { return t.ToString("h:mm tt", CultureInfo.InvariantCulture); }
        internal static string At12(string s) { return System.Text.RegularExpressions.Regex.Replace(s ?? "", @"(?<=^|\D)(\d{4}-\d\d-\d\d) (\d\d):(\d\d)(?!\d)", m => { DateTime t; return DateTime.TryParseExact(m.Groups[2].Value + ":" + m.Groups[3].Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? m.Groups[1].Value + " " + Clk12(t) : m.Value; }); }
        internal string BuiltText() { string b = At12(J.S(D, "built")); return b == "" ? "not built yet" : "computed " + b; }
        internal static string FileTimeText(string path)
        {
            try { if (File.Exists(path)) return "saved " + File.GetLastWriteTime(path).ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture); } catch { }
            return "no file yet";
        }

        // ------------------------------------------------------------ FORCE UPDATE (Ctrl+F5)
        // (a) restarts the refresh timers, (b) drops cached reads, (c) re-runs build.py on what's saved here (no downloads),
        // (d) re-reads the inbox when it's on, (e) shows it in the status bar at once.
        internal DateTime lastForce = DateTime.MinValue;
        internal int forceCount; internal string lastForceInbox = "";
        internal void ForceUpdate()
        {
            forceCount++; lastForce = DateTime.Now;
            subrolesCache = null; seasonCache = null;
            if (!SelfTest)
            {
                if (refreshTimer != null) { refreshTimer.Stop(); refreshTimer = null; }
                StartRefreshTimer();
            }
            string inbox = ""; try { inbox = RescanInbox(); } catch (Exception ex) { inbox = "inbox: " + ex.Message; }
            lastForceInbox = inbox;
            string msg = "Force update ✔ worked out again from what's saved on this PC (" + DateTime.Now.ToString("h:mm tt", CultureInfo.InvariantCulture) + ")" + (inbox.Contains(",") ? " · inbox: " + inbox : "") + ".";
            if (!SelfTest) UpdateData(true, false, true, msg);
            SetStatus("Force update: working everything out again from what's saved on this PC… " + (inbox.Contains(",") ? "Inbox: " + inbox + "." : ""));
        }

        // ------------------------------------------------------------ scroll memory for every page
        // Key: page + its sub-tab / filter; plus one per page as the fallback. A redraw of the same page (sort, filter, refresh,
        // a data update) keeps where you were; coming back to a page puts you where you left it. Only a "go to" (ShowAt, a hero
        // click) scrolls on purpose, and it says so with scrollIntent.
        readonly Dictionary<string, double> scrollMem = new Dictionary<string, double>();
        internal bool scrollIntent;     // the next Show is a jump to something: don't restore
        string shownKey = "";
        internal string ScrollKey(string p)
        {
            string sub = "";
            switch (p)
            {
                case "you": case "stats": case "pool": case "prof": return YouKey;   // 2.1: one page
                case "match": sub = inspectTab ?? ""; break;
                case "heroes": sub = sel ?? ""; break;
                case "maps": sub = mapSel ?? ""; break;
                case "meta": sub = statRank ?? ""; break;
            }
            return p + ":" + sub;
        }
        static ScrollViewer PageScrollOf(FrameworkElement el) { return FirstScroll(el); }
        // called by Show before the old page goes and after the new one is in
        internal double ScrollBefore(FrameworkElement old, bool samePage)
        {
            var sv = PageScrollOf(old);
            if (sv == null) return -1;
            if (shownKey != "") { scrollMem[shownKey] = sv.VerticalOffset; scrollMem[shownKey.Split(':')[0] + ":*"] = sv.VerticalOffset; }
            return samePage ? sv.VerticalOffset : -1;
        }
        internal double lastRestore = double.NaN;   // self-test: where the last restore put the page
        internal void ScrollAfter(FrameworkElement el, string p, double sameY)
        {
            string key = ScrollKey(p); shownKey = key;
            if (scrollIntent) { scrollIntent = false; return; }
            double y; if (!scrollMem.TryGetValue(key, out y)) { if (sameY >= 0) y = sameY; else if (!scrollMem.TryGetValue(p + ":*", out y)) return; }
            if (y <= 0) return;
            var sv = PageScrollOf(el); if (sv == null) return;
            double want = y;
            Action go = () => { sv.ScrollToVerticalOffset(want); lastRestore = want; };
            RoutedEventHandler h = null;
            h = (s, e) =>
            {
                sv.Loaded -= h;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, go);
                // again once pictures and late layout have settled, if the page was too short the first time
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => { if (Math.Abs(sv.VerticalOffset - want) > 1 && sv.ScrollableHeight >= want - 1) go(); }));
            };
            if (sv.IsLoaded) h(null, null); else sv.Loaded += h;
            sv.ScrollChanged += (s, e) => { if (shownKey == key && sv.IsLoaded) { scrollMem[key] = sv.VerticalOffset; scrollMem[p + ":*"] = sv.VerticalOffset; } };
        }

        // ------------------------------------------------------------ self-tests (2.0.2)
        void Pass202SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<DependencyObject, List<FrameworkElement>> els = r => all(r).OfType<FrameworkElement>().ToList();
            Action flush = () => { Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout(); Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle); };
            Func<ScrollViewer> pageSv = () => FirstScroll(content.Children.Count > 0 ? content.Children[content.Children.Count - 1] : null);
            string tmpDir = Path.Combine(Path.GetTempPath(), "timestream-selftest-202-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            step("2.0.2 IMPACT SCORE bars: a tooltip per game (when, map, mode, hero, result, K/D/A, score vs 50); empty, one game, no 18v18", () =>
            {
                var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                var info = new Dictionary<string, object> { { "t", 1797570127.0 }, { "map", "Krakoa" }, { "mode", "Competitive" }, { "h", h0.Id }, { "out", "win" }, { "k", 12.0 }, { "d", 3.0 }, { "a", 4.0 } };
                string tip = IeBarTip(info, 72);
                if (!tip.Contains("Krakoa · Ranked") || !tip.Contains(h0.Name + " · WIN · K/D/A 12/3/4") || !tip.Contains("Impact 72 / 100 (+22 vs 50)") || !tip.Contains(":")) throw new Exception("tip: " + tip);
                if (!IeBarTip(info, 31).Contains("(−19 vs 50)") || IeBarTip(null, 50) != "50 / 100" || IeBarTip(new Dictionary<string, object>(), double.NaN).Contains("NaN")) throw new Exception("tip edge cases");
                // empty series: the "no scored games" card, no bars
                var none = ImpactScoreCard(new Dictionary<string, object> { { "n", 0.0 } }) as FrameworkElement;
                if (!Equals(none.Tag, "impact:card:none") || els(none).Any(x => Equals(x.Tag, "impact:bar"))) throw new Exception("empty series");
                // one game: one bar with its tooltip
                var one = ImpactScoreCard(new Dictionary<string, object> { { "n", 1.0 }, { "avg", 60.0 }, { "seq", new object[] { 60.0 } }, { "seqInfo", new object[] { info } } }) as FrameworkElement;
                var bars = els(one).Where(x => Equals(x.Tag, "impact:bar")).ToList();
                if (bars.Count != 1 || !(bars[0].ToolTip as string ?? "").Contains("Impact 60 / 100")) throw new Exception("one-game series");
                if (!els(one).Any(x => Equals(x.Tag, "prov:impact"))) throw new Exception("no provenance chip on the Impact card");
                // the real data: one tooltip per bar, and no 18v18 game behind any bar
                var ie = J.G(J.G(D, "player"), "ie");
                if (ie != null && J.A(ie, "seq").Length > 0)
                {
                    if (J.A(ie, "seqInfo").Length != J.A(ie, "seq").Length) throw new Exception("seqInfo doesn't match seq");
                    if (J.A(ie, "seqInfo").Any(x => IsGrindMode(J.S(x, "mode")))) throw new Exception("an 18v18 game is in the Impact bars");
                    var real = ImpactScoreCard(ie) as FrameworkElement; var rb = els(real).Where(x => Equals(x.Tag, "impact:bar")).ToList();
                    if (rb.Count != J.A(ie, "seq").Length || rb.Any(x => !(x.ToolTip as string ?? "").Contains("Impact "))) throw new Exception("real bars without tooltips");
                }
            });
            step("2.0.2 collector files become your games: data\\inbox-matches.json, same game updated in place by a better record, 18v18 kept apart", () =>
            {
                string f = Path.Combine(tmpDir, "inbox-matches.json"); Directory.CreateDirectory(tmpDir);
                try
                {
                    inboxMatchesTest = f;
                    var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                    string end = DateTimeOffset.Now.AddMinutes(-30).ToString("o");
                    Func<string, string, string, string> file = (kind, extra, me) => "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"" + kind + "\"" + extra + "},\"match\":{\"matchId\":\"g1\",\"endedAt\":\"" + end + "\",\"mode\":\"Quick Play\",\"result\":\"win\",\"durationSec\":600},\"me\":{\"heroIds\":[\"" + h0.Id + "\"]" + me + "}}";
                    Func<string, IngestResult> V = j => { var r = ExternalIngestSource.Validate(j); if (!r.Ok) throw new Exception("test file refused: " + r.Why); return r; };
                    string kda = ",\"kills\":10,\"deaths\":4,\"assists\":6";
                    if (SaveInboxMatch(V(file("ocr", ",\"confidence\":0.6,\"needs_review\":true", kda))) != "saved") throw new Exception("draft not saved");
                    if (SaveInboxMatch(V(file("ocr", ",\"confidence\":0.5,\"needs_review\":true", kda))) != "dup") throw new Exception("a weaker copy changed it");
                    if (SaveInboxMatch(V(file("external_adapter", "", ",\"kills\":11,\"deaths\":4,\"assists\":6"))) != "upgraded") throw new Exception("a better record didn't update the draft");
                    var all0 = InboxMatches(); if (all0.Count != 1 || J.N(all0.Values.First(), "k") != 11 || J.N(all0.Values.First(), "upgrades") != 1) throw new Exception("not updated in place: " + js.Serialize(all0));
                    if (SaveInboxMatch(V(file("ocr", "", kda))) != "dup") throw new Exception("a screen read replaced a looked-up record");
                    if (SaveInboxMatch(V(file("other", "", kda).Replace("\"collector\"", "\"timestream-collector-sample\"").Replace("\"g1\"", "\"s1\""))) != "sample") throw new Exception("a sample file was saved as a game");
                    if (SaveInboxMatch(V(file("manual", "", "").Replace("\"g1\"", "\"g2\""))) != "nostats") throw new Exception("a file without K/D/A was counted");
                    {   // 3.0.2: a match the collector watched, left before the scoreboard: listed, then replaced by one with numbers; hero times become shares
                        string sec = ",\"heroSeconds\":{\"" + h0.Id + "\":450,\"1099\":150}"; Func<string, string> w = m => file("screen-capture", "", m).Replace("\"g1\"", "\"g9\"").Replace("[\"" + h0.Id + "\"]", "[\"" + h0.Id + "\",\"1099\"]").Replace(end, DateTimeOffset.Now.AddMinutes(-200).ToString("o"));
                        if (SaveInboxMatch(V(w(sec))) != "saved" || !NoNumbers302(InboxMatches()["m:g9"]) || !double.IsNaN(J.N(InboxMatches()["m:g9"], "k"))) throw new Exception("a watched match without numbers isn't kept");
                        if (SaveInboxMatch(V(w(kda))) != "upgraded" || NoNumbers302(InboxMatches()["m:g9"]) || J.N(InboxMatches()["m:g9"], "k") != 10) throw new Exception("the numbers didn't come in later");
                        var hs = J.A(InboxMatches()["m:g9"], "hs"); if (hs.Length != 2 || J.S(hs[0], "id") != h0.Id || J.N(hs[0], "w") != 0.75) throw new Exception("hero shares: " + js.Serialize(hs));
                        if (SaveInboxMatch(V(w(""))) != "dup") throw new Exception("a copy without numbers replaced a full one");
                        Func<double, bool, bool> kept = (acc, swap) => { var x = new Dictionary<string, object> { { "ln", new Dictionary<string, object> { { "dmg", 9000.0 }, { "acc", acc } } } }; if (swap) x["hs"] = hs; WholeGameAcc(x); return J.G(x, "ln") is Dictionary<string, object> && !double.IsNaN(J.N(J.G(x, "ln"), "acc")); };
                        Func<string, string, string> won = (s, o) => { var x = TeamScore(s, o); return x == null ? "" : x[0] + ":" + x[1]; }; if (won("2-1", "win") + won("0-2", "loss") + won("2-1", "loss") + won("12-1", "win") + won("", "win") != "2:10:2") throw new Exception("rounds won");
                        if (!kept(35, false) || kept(35, true) || kept(0, false)) throw new Exception("accuracy after a hero swap");
                    }
                    var g = V(file("manual", "", kda).Replace("\"g1\"", "\"g3\"").Replace("\"Quick Play\"", "\"Other\",\"modeName\":\"18 vs 18\""));
                    if (SaveInboxMatch(g) != "saved" || J.S(InboxMatches()["m:g3"], "mode") != "18v18") throw new Exception("18v18 not saved as 18v18");
                    string msg = IngestAccepted(V(file("manual", "", kda).Replace("\"g1\"", "\"g4\"").Replace(end, DateTimeOffset.Now.AddMinutes(-90).ToString("o"))));
                    if (!msg.Contains("saved as one of your games")) throw new Exception("message: " + msg);
                }
                finally { inboxMatchesTest = null; }
            });
            step("2.0.2 FORCE UPDATE: re-reads the inbox (new / updated / rejected counts), drops caches, shows it at once; inbox status line", () =>
            {
                string ib = Path.Combine(tmpDir, "inbox"); Directory.CreateDirectory(ib);
                var keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                try
                {
                    inboxDirTest = ib; inboxMatchesTest = Path.Combine(tmpDir, "force-matches.json"); cfg["player_id"] = "1111111111";   // made-up, memory only
                    var h0 = heroes.FirstOrDefault(x => !x.Multi); if (h0 == null) return;
                    string endA = DateTimeOffset.Now.AddMinutes(-20).ToString("o"), endOld = DateTimeOffset.Now.AddHours(-5).ToString("o");
                    string ok = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"ocr\"},\"match\":{\"matchId\":\"f1\",\"endedAt\":\"" + endA + "\",\"mode\":\"Competitive\",\"result\":\"loss\",\"durationSec\":700},\"me\":{\"player_uid\":\"1111111111\",\"heroIds\":[\"" + h0.Id + "\"],\"kills\":7,\"deaths\":9,\"assists\":2}}";
                    File.WriteAllText(Path.Combine(ib, "a.json"), ok);
                    File.WriteAllText(Path.Combine(ib, "b.json"), "not json");
                    File.WriteAllText(Path.Combine(ib, "c.json"), ok.Replace("1111111111", "2222222222").Replace("f1", "f2"));
                    File.WriteAllText(Path.Combine(ib, "d.json.tmp"), ok);
                    Directory.CreateDirectory(Path.Combine(ib, "done"));   // accepted before 2.0.2, never saved: picked up
                    File.WriteAllText(Path.Combine(ib, "done", "old.json"), ok.Replace("f1", "f3").Replace(endA, endOld));
                    subrolesCache = new Dictionary<string, object>(); int n0 = forceCount;
                    ForceUpdate();
                    if (forceCount != n0 + 1 || subrolesCache != null) throw new Exception("caches not dropped");
                    if (lastForceInbox != "1 new, 0 updated, 0 already saved, 2 rejected, 1 picked up from done") throw new Exception("rescan: " + lastForceInbox);
                    if (!File.Exists(Path.Combine(ib, "done", "a.json")) || !File.Exists(Path.Combine(ib, "rejected", "c.json")) || !File.Exists(Path.Combine(ib, "d.json.tmp"))) throw new Exception("files not where they belong");
                    string st = InboxStatus(); if (!st.Contains("2 games saved from it") || !st.Contains("0 waiting") || !st.Contains("2 done") || !st.Contains("2 rejected") || !st.Contains("last: a.json")) throw new Exception("status: " + st);
                    Show("stats"); var tg = els((DependencyObject)Content).Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (J.G(D, "player") != null && J.A(J.G(D, "player"), "prof").Length > 0 && (!tg.Contains("stats:forcebtn") || !tg.Contains("stats:inbox") || !tg.Contains("prov:stats"))) throw new Exception("STATS has no FORCE UPDATE / inbox line");
                    webTest = false; var sa = SourceAge(true) as TextBlock; webTest = null;
                    if (sa == null || !(sa.Text ?? "").StartsWith("From what's saved on this PC")) throw new Exception("web off still shows the tracker read line");
                    Show("prof"); tg = els((DependencyObject)Content).Select(x => x.Tag as string).Where(x => x != null).ToList();
                    if (J.A(J.G(D, "player"), "prof").Length > 0 && (!tg.Contains("prov:prof") || !tg.Contains("prof:why"))) throw new Exception("PROFICIENCY has no provenance / why line");
                }
                finally { inboxDirTest = null; inboxMatchesTest = null; webTest = null; if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; Show("home"); }
            });
            step("2.0.2 scroll memory: every page keeps its place across redraws, sorts and filters, and gets it back when you return; jumps still jump", () =>
            {
                var keepSort = statsSort; var problems = new List<string>();
                try
                {
                    foreach (var pg in new[] { "home", "heroes", "counter", "meta", "you", "plan", "match", "guide" })
                    {
                        Show(pg); flush(); var sv = pageSv(); if (sv == null || sv.ScrollableHeight < 200) continue;
                        double y = Math.Min(300, sv.ScrollableHeight - 10); sv.ScrollToVerticalOffset(y); flush();
                        Show(pg); flush();   // a redraw (refresh / data update)
                        var sv2 = pageSv(); if (sv2 == null || Math.Abs(sv2.VerticalOffset - y) > 2) problems.Add(pg + " redraw: " + (sv2 == null ? "-" : sv2.VerticalOffset.ToString("0")) + " (want " + y.ToString("0") + ")");
                        if (pg == "stats") { statsSort = statsSort == "played" ? "impact" : "played"; Show("stats"); flush(); var sv3 = pageSv(); if (sv3 == null || Math.Abs(sv3.VerticalOffset - y) > 2) problems.Add("stats sort: " + (sv3 == null ? "-" : sv3.VerticalOffset.ToString("0"))); }
                        Show(pg == "home" ? "guide" : "home"); flush(); youReturn = pg == "you"; Show(pg); flush();   // away and back
                        var sv4 = pageSv(); if (pg != "counter" && (sv4 == null || Math.Abs(sv4.VerticalOffset - y) > 2)) problems.Add(pg + " back: " + (sv4 == null ? "-" : sv4.VerticalOffset.ToString("0")) + " (want " + y.ToString("0") + ")");
                    }
                    if (problems.Count > 0) throw new Exception(string.Join("; ", problems));
                    // a jump goes where it's told, not back to the remembered spot
                    Show("stats"); flush(); var s0 = pageSv(); if (s0 != null && s0.ScrollableHeight > 400) { s0.ScrollToVerticalOffset(s0.ScrollableHeight); flush(); Show("home"); flush(); ShowAt("stats", "stats:modes"); flush(); flush(); var s1 = pageSv(); if (s1 != null && s1.VerticalOffset >= s1.ScrollableHeight - 2 && s1.ScrollableHeight > 400) throw new Exception("ShowAt landed on the remembered spot, not its target"); }
                }
                finally { statsSort = keepSort; Show("home"); }
            });
            step("2.0.2 cleanup", () => { try { Directory.Delete(tmpDir, true); } catch { } });
        }
    }
}
