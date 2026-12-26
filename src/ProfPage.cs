// Timestream: YOU > Hero pool and Proficiency, with levels typed by hand or pasted.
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
        // ------------------------------------------------------------ manual proficiency levels
        // the old profile page's proficiency can be days old. A level typed here (state.json "profManual": hero id -> {lv, at}) is shown instead of the
        // source level until the old profile page's own level reaches it. It is merged into the loaded data in memory only: data.json is never changed.
        int ProfMaxLv()
        {
            int m = 70;
            var t = J.A(D, "profTiers");
            if (t.Length > 0) { var last = J.Arr(t[t.Length - 1]); if (last.Length >= 3) { double v; if (double.TryParse(Convert.ToString(last[2], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 1) m = (int)v; } }
            return m;
        }
        string TierOfLevel(int lv)
        {
            foreach (var t in J.A(D, "profTiers"))
            {
                var a = J.Arr(t); if (a.Length < 3) continue;
                double lo, hi;
                if (double.TryParse(Convert.ToString(a[1], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out lo) && double.TryParse(Convert.ToString(a[2], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out hi) && lv >= lo && lv <= hi) return Convert.ToString(a[0]);
            }
            return "";
        }
        Dictionary<string, object> ManualProf()
        {
            return state.ContainsKey("profManual") ? state["profManual"] as Dictionary<string, object> : null;
        }
        int ManualCount() { var m = ManualProf(); return m == null ? 0 : m.Count; }
        void ApplyManualProf()
        {
            var man = ManualProf(); var pl = J.O(J.G(D, "player"));
            if (man == null || man.Count == 0 || pl == null) return;
            var list = J.A(pl, "prof").ToList(); bool dropped = false;
            foreach (var id in man.Keys.ToList())
            {
                double ml = J.N(man[id], "lv");
                if (double.IsNaN(ml) || ml < 1) { man.Remove(id); dropped = true; continue; }
                var x = list.FirstOrDefault(e => J.S(e, "id") == id) as Dictionary<string, object>;
                double src = x == null ? 0 : J.N(x, "lv"); if (double.IsNaN(src)) src = 0;
                if (src >= ml) { man.Remove(id); dropped = true; continue; }   // the read level caught up: it wins again
                int lv = (int)Math.Min(ml, ProfMaxLv()); string tier = TierOfLevel(lv);
                if (x == null) { x = new Dictionary<string, object> { { "id", id } }; list.Add(x); }
                x["srcLv"] = src; x["lv"] = lv; x["t"] = tier == "" ? J.S(x, "t") : tier; x["man"] = true;
            }
            pl["prof"] = list.ToArray();
            if (dropped) { if (man.Count == 0) state.Remove("profManual"); SaveState(); }
        }
        // Sets (or, for a level at or below the old profile page's own, removes) one manual level. Invalid input is ignored. Returns true when something changed.
        bool SetManualProf(string id, string text)
        {
            int lv; if (!int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return false;
            if (!SetManualProfNoSave(id, lv)) return false;
            CommitManualProf();
            return true;
        }
        // The same without saving, so a pasted list can set many heroes and save once. The level is clamped to 1..max.
        bool SetManualProfNoSave(string id, int lv)
        {
            if (Get(id) == null) return false;
            lv = Math.Max(1, Math.Min(ProfMaxLv(), lv));
            var cur = J.A(J.G(D, "player"), "prof").FirstOrDefault(e => J.S(e, "id") == id);
            double src = cur == null ? 0 : (J.G(cur, "srcLv") != null ? J.N(cur, "srcLv") : J.N(cur, "lv")); if (double.IsNaN(src)) src = 0;
            var man = ManualProf();
            if (lv <= src) { if (man == null || !man.Remove(id)) return false; if (man.Count == 0) state.Remove("profManual"); }
            else
            {
                if (man == null) { man = new Dictionary<string, object>(); state["profManual"] = man; }
                man[id] = new Dictionary<string, object> { { "lv", lv }, { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm") } };
            }
            return true;
        }

        // ------------------------------------------------------------ "Paste from RivalsData" (proficiency)
        // The user copies their proficiency list from their OWN browser tab and pastes the text. Timestream never opens, fetches or reads
        // RivalsData for this: it only parses the pasted text. Hero names + levels become a preview; nothing changes until APPLY.
        // Unknown names are skipped and listed; levels are clamped to 1..max; saving goes through SetManualProfNoSave + CommitManualProf.
        class ProfPasteRow { public Hero H; public int Raw, Lv, Cur, Src; public bool Changes { get { return Math.Max(Lv, Src) != Cur; } } }
        static readonly Dictionary<string, string[]> heroAliases = new Dictionary<string, string[]> {
            { "1011", new[] { "Bruce Banner" } }, { "1014", new[] { "Punisher" } }, { "1018", new[] { "Dr Strange", "Stephen Strange" } },
            { "1023", new[] { "Rocket" } }, { "1040", new[] { "Mr Fantastic" } }, { "1047", new[] { "Jeff" } }, { "1051", new[] { "Thing" } },
            { "1066", new[] { "Hood" } }, { "1067", new[] { "Gorr" } } };
        List<KeyValuePair<Regex, Hero>> pasteNames;
        static readonly Regex pasteLvTag = new Regex(@"(?<![A-Za-z])(?:lvl|lv|level)\s*[.:#]?\s*(\d{1,4})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // a plain number that is not part of a decimal, time, date, percentage, count or rank (#3)
        static readonly Regex pasteNum = new Regex(@"(?<![\dA-Za-z#])(?<!\d[.,:/])(\d{1,4})(?!\d|[.,:/]\d|\s*(?:%|h\b|hrs?\b|hours?\b|m\b|mins?\b|minutes?\b|s\b|secs?\b|matches\b|games\b|wins?\b|loss(?:es)?\b|kills?\b|deaths?\b|pts\b|points\b|xp\b|k\b|x\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex pasteNameLv = new Regex(@"^\s*([A-Za-z][A-Za-z .&'\-]{1,30}?)\s*[\t|,:\-]*\s*(?:(?:lvl|lv|level)\s*[.:#]?\s*)?(\d{1,4})\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        List<KeyValuePair<Regex, Hero>> PasteNames()
        {
            if (pasteNames != null) return pasteNames;
            var l = new List<KeyValuePair<Regex, Hero>>();
            foreach (var h in heroes)
            {
                var names = new List<string> { h.Name }; string[] al; if (heroAliases.TryGetValue(h.Id, out al)) names.AddRange(al);
                foreach (var n in names)
                {
                    var words = Regex.Matches(n, @"[A-Za-z0-9]+|&").Cast<Match>().Select(m => m.Value == "&" ? "(?:&|and)" : Regex.Escape(m.Value)).ToArray();
                    if (words.Length == 0) continue;
                    l.Add(new KeyValuePair<Regex, Hero>(new Regex(@"(?<![A-Za-z0-9])" + string.Join(@"[\s\-_.]*", words) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), h));
                }
            }
            return pasteNames = l;
        }
        static int PasteLevel(string seg)
        {
            if (string.IsNullOrEmpty(seg)) return -1;
            var m = pasteLvTag.Match(seg); if (!m.Success) m = pasteNum.Match(seg);
            int v; return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1;
        }
        // RivalsData's proficiency list shows each hero only as a picture: <li><img alt="Star-Lord" src="/assets/heroes/star-lord.webp">
        // <bar><img alt="" title="Champion"><span>Level 50</span></li>. Copied as plain text that is just "Level 50" with no name, so the
        // paste box reads the HTML copy the browser also puts on the clipboard and turns each row into "Star-Lord Level 50".
        // Only the pasted clipboard data is read; nothing is fetched. Rows that hold a hero picture and "Level N" win; if there are none,
        // the whole fragment is turned into text (image alt text kept) and parsed as usual.
        static readonly Regex htmlImg = new Regex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex htmlLi = new Regex(@"<li\b[^>]*>([\s\S]*?)</li\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string HtmlAttr(string tag, string name)
        {
            var m = Regex.Match(tag, @"\s" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value).Trim() : "";
        }
        static string HtmlImgName(string tag)
        {
            string alt = HtmlAttr(tag, "alt"); if (alt != "") return alt;
            var f = Regex.Match(HtmlAttr(tag, "src"), @"/heroes?/([A-Za-z0-9\-_]+)\.[A-Za-z0-9]+(?:\?|$)", RegexOptions.IgnoreCase);
            return f.Success ? f.Groups[1].Value.Replace('-', ' ').Replace('_', ' ') : "";
        }
        static string HtmlToLines(string html)
        {
            html = Regex.Replace(html, @"<(script|style)\b[\s\S]*?</\1\s*>", " ", RegexOptions.IgnoreCase);
            html = htmlImg.Replace(html, m => { var n = HtmlImgName(m.Value); return n == "" ? " " : " " + n + " "; });
            html = Regex.Replace(html, @"<\s*/?\s*(?:br|li|tr|p|div|h[1-6]|ul|ol|table)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
            html = Regex.Replace(html, @"<[^>]*>", " ");
            html = System.Net.WebUtility.HtmlDecode(html).Replace('\u00a0', ' ');
            return string.Join("\n", html.Split('\n').Select(l => Regex.Replace(l, @"[ \t]+", " ").Trim()).Where(l => l != ""));
        }
        static string PasteHtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            int a = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase), b = html.LastIndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
            if (a >= 0 && b > a) html = html.Substring(a + 20, b - a - 20);
            else { int h = html.IndexOf('<'); if (h > 0) html = html.Substring(h); }   // drop the CF_HTML "Version:0.9 StartHTML:..." header
            var rows = new List<string>();
            foreach (Match m in htmlLi.Matches(html))
            {
                var imgs = htmlImg.Matches(m.Groups[1].Value).Cast<Match>().Select(i => HtmlImgName(i.Value)).Where(n => n != "").ToList();
                var txt = HtmlToLines(htmlImg.Replace(m.Groups[1].Value, " ")).Replace("\n", " ");
                if (imgs.Count > 0 && pasteLvTag.IsMatch(txt)) rows.Add(imgs[0] + " " + txt);
            }
            return rows.Count > 0 ? string.Join("\n", rows) : HtmlToLines(html);
        }
        List<ProfPasteRow> ParseProfPaste(string text, List<string> skipped)
        {
            var rows = new List<ProfPasteRow>(); var seen = new HashSet<string>();
            var tierWords = new HashSet<string>(J.A(D, "profTiers").Select(t => { var a = J.Arr(t); return a.Length > 0 ? Convert.ToString(a[0]).ToLowerInvariant() : ""; }));
            Hero pending = null; int pendingAge = 0;
            Action<Hero, int> add = (h, raw) =>
            {
                if (raw < 1) { skipped.Add(h.Name + (raw == 0 ? " (level 0)" : " (no level found)")); return; }
                if (!seen.Add(h.Id)) { if (rows.First(r => r.H.Id == h.Id).Raw != raw) skipped.Add(h.Name + " " + raw + " (listed twice, kept the first)"); return; }
                var cur = J.A(J.G(D, "player"), "prof").FirstOrDefault(e => J.S(e, "id") == h.Id);
                double c = cur == null ? 0 : J.N(cur, "lv"), s = cur == null ? 0 : (J.G(cur, "srcLv") != null ? J.N(cur, "srcLv") : c);
                rows.Add(new ProfPasteRow { H = h, Raw = raw, Lv = Math.Max(1, Math.Min(ProfMaxLv(), raw)), Cur = double.IsNaN(c) ? 0 : (int)c, Src = double.IsNaN(s) ? 0 : (int)s });
            };
            Action flush = () => { if (pending != null) add(pending, -1); pending = null; };
            foreach (var line0 in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = line0.Replace(' ', ' ');
                if (line.Trim() == "") continue;
                // every hero name on the line, longest first, no overlaps
                var hits = new List<Tuple<int, int, Hero>>();
                foreach (var kv in PasteNames())
                    foreach (Match m in kv.Key.Matches(line))
                        hits.Add(Tuple.Create(m.Index, m.Length, kv.Value));
                var keep = new List<Tuple<int, int, Hero>>();
                foreach (var t in hits.OrderByDescending(t => t.Item2).ThenBy(t => t.Item1))
                    if (!keep.Any(k => t.Item1 < k.Item1 + k.Item2 && k.Item1 < t.Item1 + t.Item2)) keep.Add(t);
                keep = keep.OrderBy(t => t.Item1).ToList();
                if (keep.Count == 0)
                {
                    if (pending != null)
                    {
                        int v = PasteLevel(line);
                        if (v >= 0) { var p = pending; pending = null; add(p, v); }
                        else if (++pendingAge > 4) flush();
                        continue;
                    }
                    var nm = pasteNameLv.Match(line);
                    if (nm.Success)
                    {
                        string name = nm.Groups[1].Value.Trim(' ', '-', '.', '\'');
                        if (name.Length >= 2 && !tierWords.Contains(name.ToLowerInvariant()) && !Regex.IsMatch(name, @"^(?:lvl|lv|level|rank|top|season|s)$", RegexOptions.IgnoreCase)) skipped.Add(name + " (not a hero Timestream knows)");
                    }
                    continue;
                }
                flush();
                for (int i = 0; i < keep.Count; i++)
                {
                    int from = keep[i].Item1 + keep[i].Item2, to = i + 1 < keep.Count ? keep[i + 1].Item1 : line.Length;
                    int v = PasteLevel(line.Substring(from, to - from));
                    if (v < 0 && keep.Count == 1) v = PasteLevel(line.Substring(0, keep[i].Item1));   // "23  Hela": the level before the name
                    if (v >= 0) add(keep[i].Item3, v);
                    else if (i == keep.Count - 1) { pending = keep[i].Item3; pendingAge = 0; }   // the level may be on the next lines
                    else add(keep[i].Item3, -1);
                }
            }
            flush();
            return rows;
        }
        int ApplyProfPaste(IEnumerable<ProfPasteRow> rows)
        {
            int n = 0;
            foreach (var r in rows.Where(r => r.Changes)) if (SetManualProfNoSave(r.H.Id, r.Lv)) n++;
            if (n > 0) CommitManualProf();
            return n;
        }
        void ClearManualProf(string id)
        {
            var man = ManualProf(); if (man == null) return;
            if (id == null) man.Clear(); else man.Remove(id);
            if (man.Count == 0) state.Remove("profManual");
            CommitManualProf();
        }
        void CommitManualProf()
        {
            try { if (!SelfTest && File.Exists(statePath)) File.Copy(statePath, statePath + ".bak", true); } catch (Exception ex_) { HookError("state.json backup", ex_); }   // keep the last good state next to it
            SaveState();                // atomic write; refused while state.json is one we could not read
            try { SaveManualProfFile(); } catch (Exception ex_) { HookError("manual-proficiency.json", ex_); }   // 2.0.1: the levels' own file (.tmp + replace)
            LoadData();                 // source levels again, then the manual ones on top
        }

        Hero Get(string id)
        {
            Hero h;
            if (byId.TryGetValue(id, out h)) return h;
            if (id.Length > 4 && byId.TryGetValue(id.Substring(0, 4), out h)) return h;
            return null;
        }

        // ------------------------------------------------------------ MY POOL
        FrameworkElement PoolPage()
        {
            var sp = new StackPanel();
            var pd = J.G(D, "pool");
            var seasons = J.A(pd, "seasons");
            var head = new StackPanel();
            // 1.6.9: the refresh buttons dock right at their own width (a fixed 140 px column cut REFRESH ON RIVALSVISION off)
            var poolTop = new DockPanel { Tag = "pool:refresh", LastChildFill = true };
            var ptl = U.Col(U.Section("My pool"), SourceAge(false)); poolTop.Children.Add(ptl);
            head.Children.Add(poolTop);
            var rule = U.T("A hero joins your pool once you have " + J.S(pd, "rule").Replace(" or ", ", or ") + (J.S(pd, "from") != "" ? " in " + J.S(pd, "from") + " ranked" : " in ranked") + ". Play these when you can; learn others when the pool runs out (bans, counters).", 13.5, P.Dim);
            rule.TextWrapping = TextWrapping.Wrap;
            rule.ToolTip = "Built from your own results and updated with every stats refresh. A hero joins when you have " + J.S(pd, "rule") + ". Your current pool comes from " + (J.S(pd, "from") != "" ? J.S(pd, "from") + " " : "") + "ranked, plus any hero you pinned yourself (shown with a pin). Change the rule in Settings > Advanced.";
            rule.Cursor = Cursors.Help; head.Children.Add(rule);
            var pinned = J.SL(pd, "pinned");
            var cg = U.Cols(1, 1, 1); int ci = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel { Margin = new Thickness(0, 10, 12, 0) };
                col.Children.Add(U.H(role.ToUpperInvariant(), 15, P.RoleB(role)));
                var w = U.Wrap();
                foreach (var id in pool)
                {
                    var h = Get(id); if (h == null) continue;
                    var played = J.SL(J.G(pd, "roles"), id); // Deadpool: the role(s) you played him as
                    if (played.Count > 0 ? played.Contains(role) : h.Is(role)) w.Children.Add(HeroPill(h, pinned.Contains(id) ? "  📌" : ""));
                }
                if (w.Children.Count == 0) w.Children.Add(U.T("Nobody yet", 13, P.Dim2));
                col.Children.Add(w);
                cg.Children.Add(U.At(col, ci++));
            }
            head.Children.Add(R(cg));
            sp.Children.Add(U.Card(head));
            if (seasons.Length == 0) { sp.Children.Add(NoProfileCard("No match history yet. Press Update at the top after your next game.")); return U.Scroll(sp); }

            if (poolSeason == "" || !seasons.Any(x => J.S(x, "scope") == poolSeason))
            {
                var firstRanked = seasons.FirstOrDefault(x => J.N(x, "rankedGames") > 0);
                poolSeason = J.S(firstRanked ?? seasons[0], "scope");
            }
            var cur = seasons.First(x => J.S(x, "scope") == poolSeason);
            var pills = U.Wrap(); pills.Margin = new Thickness(7, 4, 7, 4);
            foreach (var x in seasons)
            {
                bool on = J.S(x, "scope") == poolSeason;
                var b = U.Slant(U.Col(U.H(J.S(x, "name").ToUpperInvariant(), 15, on ? P.Text : P.Text), U.T(J.S(x, "rankedGames") + " ranked · " + J.S(x, "qpGames") + " quick play", 10.5, on ? P.Text : P.Dim)),
                    on ? (Brush)P.Sel : P.Panel2, new Thickness(14, 5, 14, 5), -12);
                b.Margin = new Thickness(0, 0, 8, 6);
                string sc = J.S(x, "scope");
                U.Click(b, () => { poolSeason = sc; YouRedraw("pool"); });
                pills.Children.Add(b);
            }
            // sub-tabs: RANKED, QUICK PLAY, and (1.5.0) ♥ FAVORITES: your hearted heroes, laid out the same way
            foreach (var m in new[] { "ranked", "qp", "all", "fav" })   // v1.7: QP + RANKED, the same three scopes as STATS
            {
                bool on = m == "fav" ? poolFav : m == "all" ? !poolFav && poolAll : !poolFav && !poolAll && poolQp == (m == "qp"); string mm = m;
                var b = U.Slant(U.H(m == "qp" ? "QUICK PLAY" : m == "all" ? "QP + Ranked" : m == "fav" ? "♥ Favorites" : "RANKED", 14, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(12, 8, 12, 8), -12);
                b.Margin = new Thickness(m == "ranked" ? 18 : 4, 0, 4, 6); b.Tag = "pool:tab:" + m;
                U.Click(b, () => { poolFav = mm == "fav"; if (mm != "fav") { poolQp = mm == "qp"; poolAll = mm == "all"; } YouRedraw("pool"); });
                pills.Children.Add(b);
            }
            sp.Children.Add(pills);

            var list = poolAll ? MergePoolLists(J.A(cur, "ranked"), J.A(cur, "qp")) : J.A(cur, poolQp ? "qp" : "ranked");
            if (poolFav)
            {
                // each ♥ hero with this season's ranked numbers (else quick play, else "no games")
                var favs = Favs().Select(Get).Where(x => x != null).ToList();
                if (favs.Count == 0) { sp.Children.Add(U.Card(U.T("No favorites yet. Press the ♥ on a hero's page and they show up here.", 14, P.Dim))); return U.Scroll(sp); }
                var rk = J.A(cur, "ranked"); var qpl = J.A(cur, "qp");
                list = favs.Select(fh =>
                {
                    var e = rk.FirstOrDefault(x => J.S(x, "id") == fh.Id) ?? qpl.FirstOrDefault(x => J.S(x, "id") == fh.Id);
                    var d = new Dictionary<string, object> { { "id", fh.Id }, { "role", e != null ? J.S(e, "role") : fh.Role }, { "fav", true } };
                    if (e != null) foreach (var k in new[] { "wr", "kda", "g", "pool" }) d[k] = J.G(e, k);
                    d["mode"] = e == null ? "" : rk.Contains(e) ? "ranked" : "quick play";
                    return (object)d;
                }).ToArray();
            }
            if (list.Length == 0) { sp.Children.Add(U.Card(U.T("No " + (poolAll ? "quick play or ranked" : poolQp ? "quick play" : "ranked") + " games recorded for " + J.S(cur, "name") + " yet.", 14, P.Dim))); return U.Scroll(sp); }
            // 1.6.9: a role with no games under this filter gets a narrow, short card (no tall blank box beside the full ones)
            var roleNames = new[] { "Vanguard", "Duelist", "Strategist" };
            var roleHas = roleNames.Select(rn => list.Any(e => J.S(e, "role") == rn)).ToArray();
            bool anyHas = roleHas.Any(x => x);
            var rg = narrow ? U.Cols(1, 1, 1) : U.Cols(roleNames.Select((rn, i) => anyHas && !roleHas[i] ? 0.55 : 1.0).ToArray()); int ri = 0;
            foreach (var role in roleNames)
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role, P.G(90, P.RoleHex(role), P.RoleHex(role))));
                var rows = list.Where(e => J.S(e, "role") == role).ToList();
                if (rows.Count == 0) { var nt0 = U.T("No " + (poolFav ? "favorites" : poolQp ? "quick play games" : "ranked games") + " on " + role.ToLowerInvariant() + "s here", 12.5, P.Dim2); nt0.TextWrapping = TextWrapping.Wrap; nt0.Margin = new Thickness(0, -4, 0, 0); col.Children.Add(nt0); }
                foreach (var e in rows)
                {
                    var h = Get(J.S(e, "id")); if (h == null) continue;
                    bool inPool = J.S(e, "pool") == "True", fav = J.S(e, "fav") == "True";
                    double wr = J.N(e, "wr"), kda = J.N(e, "kda"), games = J.N(e, "g");
                    var row = U.Cols(-52, 1);
                    row.Children.Add(U.At(U.Avatar(h, 42), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
                    var nameRow = U.Row(U.H(h.Name, 17, inPool ? P.Text : P.Dim));
                    if (inPool) { var badge = U.Slant(U.H("IN POOL", 11, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12); badge.Margin = new Thickness(10, 0, 0, 0); nameRow.Children.Add(badge); }
                    info.Children.Add(nameRow);
                    // 1.5.0: proficiency and the time to Lord (or the next tier after Lord), same estimate as STATS' PROFICIENCY GOAL
                    string pl = ProfLabel(h);
                    if (pl != "") { var plt = U.T(pl, 11.5, P.Orange, FontWeights.SemiBold); plt.Tag = "pool:prof"; plt.ToolTip = "Proficiency level and tier, and about how long to the next big tier on " + h.Name + ", from your own numbers where Timestream has them. Open the hero under You > Stats to change the goal or type your points."; info.Children.Add(plt); }
                    if (fav && double.IsNaN(games)) info.Children.Add(U.T("No games in " + J.S(cur, "name") + " yet", 12.5, P.Dim2));
                    else
                    {
                        info.Children.Add(U.Row(U.T(games + (games == 1 ? " game" : " games") + (fav ? " (" + J.S(e, "mode") + ")" : ""), 12.5, P.Dim), (games < MinRateGames ? U.T("   " + RateNeed(games), 12.5, P.Dim2) : U.T("   " + wr + "% WR", 12.5, wr >= 50 ? P.Green : P.Red, FontWeights.SemiBold)), U.T("   KDA " + kda.ToString("0.0", CultureInfo.InvariantCulture), 12.5, kda >= 3.5 ? P.Green : P.Dim, FontWeights.SemiBold)));
                        info.Children.Add(U.Bar(games < MinRateGames ? 0 : wr / 100, wr >= 50 ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), 5));
                    }
                    row.Children.Add(U.At(info, 1));
                    var rb = new Border { Child = row, Background = inPool ? P.B("#E9BE62", 0.07) : Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 2), Opacity = inPool || fav ? 1 : 0.75 };
                    string id = h.Id;
                    U.Click(rb, () => SelectHero(id));
                    col.Children.Add(rb);
                }
                var rcard = U.Card(col, rows.Count == 0 ? 14 : 18); rcard.VerticalAlignment = VerticalAlignment.Top; rcard.Tag = "pool:rolecard";
                rg.Children.Add(U.At(rcard, ri++));
            }
            sp.Children.Add(R(rg));
            { var lc = Safe("ledger heroes", () => LedgerCard("heroes")); if (lc != null) sp.Children.Add(lc); }   // 1.6.5 personal ledger
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ PROFICIENCY
        bool profPasteOpen; string profPasteText = "", profPasteDone = "";

        // ---- "watch for the copy": after OPEN MY RIVALSDATA (or a pasted rivalsdata.com address), Timestream listens to clipboard
        // changes for up to 10 minutes. The first copy that holds 3+ hero levels fills the paste box (preview only: nothing changes
        // until APPLY) and the watch stops. Anything else on the clipboard is ignored and never kept. Timestream still never opens,
        // downloads or reads RivalsData itself: your browser shows the page, you copy it.
        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        DateTime rdWatchUntil = DateTime.MinValue; bool clipHooked; string rdOpenedUrl = "";
        bool RdWatching { get { return DateTime.Now < rdWatchUntil; } }
        void OpenRivalsDataAndWatch(string url)
        {
            rdOpenedUrl = url; rdWatchUntil = DateTime.Now.AddMinutes(10);
            if (!clipHooked && !SelfTest)
            {
                var h = new WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero && AddClipboardFormatListener(h))
                {
                    HwndSource.FromHwnd(h).AddHook((IntPtr hw, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                    {
                        if (msg == 0x031D && RdWatching) Dispatcher.BeginInvoke(new Action(OnClipForRd));   // WM_CLIPBOARDUPDATE
                        return IntPtr.Zero;
                    });
                    clipHooked = true;
                }
            }
            if (!SelfTest) Open(url);
            if (OnYou) Show(page);
        }
        void OnClipForRd()
        {
            if (!RdWatching) return;
            string html = null, plain = "";
            try
            {
                var d = Clipboard.GetDataObject(); if (d == null) return;
                if (d.GetDataPresent(DataFormats.Html)) html = d.GetData(DataFormats.Html) as string;
                if (d.GetDataPresent(DataFormats.UnicodeText)) plain = d.GetData(DataFormats.UnicodeText) as string ?? "";
            }
            catch { return; }   // clipboard busy: the next copy tries again
            string best; int n = BestProfText(html, plain, out best);
            if (n < 3)
            {
                if (pasteLvTag.IsMatch(plain ?? "") && html == null) SetStatus("That copy had levels but no hero names. Copy from the Proficiency tab in Chrome, Edge or Firefox (they include the hero pictures' names).");
                return;
            }
            rdWatchUntil = DateTime.MinValue;
            profPasteText = best; profPasteOpen = true; profPasteDone = "";
            Show("prof"); BringUp();
            SetStatus("Got " + n + " hero levels from your RivalsData copy: check them on Proficiency and press Apply.");
        }
        // The better of the HTML copy (hero names from the pictures) and the plain text, and how many heroes it gives.
        int BestProfText(string html, string plain, out string best)
        {
            string conv = html == null ? "" : PasteHtmlToText(html);
            int a = conv == "" ? 0 : ParseProfPaste(conv, new List<string>()).Count, b = ParseProfPaste(plain ?? "", new List<string>()).Count;
            best = a > b ? conv : plain ?? ""; return Math.Max(a, b);
        }

        UIElement ProfPasteCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Paste from RivalsData"));
            string uid = J.S(cfg, "player_id");
            string rdUrl = "https://rivalsdata.com/player/" + uid;
            // four plain steps, one per line, each with a big number (2026-12-12: people pasted the link and stopped there)
            var steps = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            Func<int, UIElement[], UIElement> stepRow = (num, parts) =>
            {
                var r = U.Row(); r.Margin = new Thickness(0, 3, 0, 3);
                var nb = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = P.Hot, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = num.ToString(), FontWeight = FontWeights.Bold, FontSize = 14, Foreground = P.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                r.Children.Add(nb);
                foreach (var x in parts) { var fe = x as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(x); }
                return r;
            };
            Func<string, TextBlock> say = t => U.T(t, 14, P.Text);
            Func<string, UIElement> key = k => { var kb = U.Key(k); kb.Margin = new Thickness(4, 0, 4, 0); return kb; };
            if (uidOk.IsMatch(uid))
            {
                var ob = U.Button(RdWatching ? "Open my RivalsData again ↗" : "Open my RivalsData ↗", () => OpenRivalsDataAndWatch(rdUrl), !RdWatching);
                ob.ToolTip = "Opens " + rdUrl + " in your browser and watches for you to copy its Proficiency tab (10 minutes).";
                steps.Children.Add(stepRow(1, new UIElement[] { ob, say("   your RivalsData page opens in your web browser (Chrome, Edge…)") }));
            }
            else steps.Children.Add(stepRow(1, new UIElement[] { say("Open your RivalsData page in your web browser (go to rivalsdata.com and search your name)") }));
            steps.Children.Add(stepRow(2, new UIElement[] { say("On that page, click the word "), U.T("Proficiency", 14, P.Yellow, FontWeights.Bold), say(" (under your name, next to Live Game). Your heroes and levels show.") }));
            steps.Children.Add(stepRow(3, new UIElement[] { say("Click once on an empty part of that page, so the page is selected.") }));
            steps.Children.Add(stepRow(4, new UIElement[] { say("Hold"), key("Ctrl"), say("and press"), key("A"), say(": the whole page turns blue (that's \"select all\").") }));
            steps.Children.Add(stepRow(5, new UIElement[] { say("Hold"), key("Ctrl"), say("and press"), key("C"), say(": that copies it. Nothing seems to happen, that's normal.") }));
            steps.Children.Add(stepRow(6, new UIElement[] { say("Come back to Timestream: your levels show up below by themselves. Check them and press "), U.T("Apply", 14, P.Yellow, FontWeights.Bold) }));
            var stuck = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(40, 2, 0, 0) };
            foreach (var x in new UIElement[] { U.T("Nothing showed up? Click inside the big box below, then hold", 12.5, P.Dim), key("Ctrl"), U.T("and press", 12.5, P.Dim), key("V"), U.T("to paste it in.", 12.5, P.Dim) })
            { var fe = x as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; stuck.Children.Add(x); }
            steps.Children.Add(stuck);
            var dont = U.T("Pasting the page's link doesn't work: RivalsData doesn't allow apps to read its pages, so Timestream needs the copy from steps 4 and 5.", 12, P.Orange);
            dont.TextWrapping = TextWrapping.Wrap; dont.Margin = new Thickness(40, 2, 0, 0); steps.Children.Add(dont);
            sp.Children.Add(steps);
            if (RdWatching)
            {
                var w = U.T("● Watching for your copy (until " + Clk12(rdWatchUntil) + "). Only a copy with hero levels is used; anything else you copy is ignored and not kept.", 12, P.Green, FontWeights.SemiBold);
                w.TextWrapping = TextWrapping.Wrap; w.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(w);
            }
            var how = U.T("Or paste it yourself: click the box below and press Ctrl+V. Timestream never opens or downloads anything from RivalsData itself: your browser shows the page and you copy it. Nothing changes until you press Apply. "
                + "Levels higher than your last profile reading are saved as manual levels (they drop on their own once a newer reading catches up).", 11.5, P.Dim2);
            how.TextWrapping = TextWrapping.Wrap; how.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(how);
            var box = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Height = 110, MaxLength = 200000, FontSize = 13,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Text = profPasteText };
            // Use the HTML copy when it finds more heroes than the plain text (RivalsData's plain text has the levels but not the names).
            DataObject.AddPastingHandler(box, (s, e) =>
            {
                try
                {
                    if (!e.DataObject.GetDataPresent(DataFormats.Html)) return;
                    string conv = PasteHtmlToText(e.DataObject.GetData(DataFormats.Html) as string);
                    string plain = e.DataObject.GetDataPresent(DataFormats.UnicodeText) ? e.DataObject.GetData(DataFormats.UnicodeText) as string : "";
                    if (conv != "" && ParseProfPaste(conv, new List<string>()).Count > ParseProfPaste(plain, new List<string>()).Count)
                        e.DataObject = new DataObject(DataFormats.UnicodeText, conv);
                }
                catch { }   // a broken clipboard just pastes as normal
            });
            sp.Children.Add(U.Field(box));
            // START OVER: empties the box (and the preview with it) so a wrong paste can be redone; nothing saved is touched
            var reset = U.Button("↺ Start over (empty the box)", () => { box.Text = ""; profPasteText = ""; profPasteDone = ""; box.Focus(); });
            reset.ToolTip = "Empties the box so you can paste again. Levels you already applied stay as they are.";
            // APPLY sits right beside START OVER, always visible: greyed out until a paste has levels to change (user, 2026-12-12)
            var applySlot = new Border();
            var topBtns = U.Wrap(); topBtns.Margin = new Thickness(-5, 8, 0, 0);
            topBtns.Children.Add(applySlot); topBtns.Children.Add(reset);
            sp.Children.Add(topBtns);
            var prev = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            sp.Children.Add(prev);
            Action render = null;
            render = () =>
            {
                prev.Children.Clear();
                Action<string> applyOff = why => { var ab = U.Button("Apply", () => { }); ab.Opacity = 0.4; ab.IsHitTestVisible = false; applySlot.Child = ab; applySlot.ToolTip = why; };
                if (profPasteText.Trim() == "") { applyOff("Paste your RivalsData proficiency list first."); prev.Children.Add(U.T("Waiting for your paste.", 12, P.Dim2)); return; }
                var skipped = new List<string>();
                var rows = ParseProfPaste(profPasteText, skipped);
                var changes = rows.Where(r => r.Changes).ToList();
                if (rows.Count == 0)
                {
                    string t0 = profPasteText.Trim();
                    var rdAddr = Regex.Match(t0, @"^(?:https?://)?(?:www\.)?rivalsdata\.com/player/(\d{5,12})\S*$", RegexOptions.IgnoreCase);
                    if (rdAddr.Success)
                    {
                        string u2 = "https://rivalsdata.com/player/" + rdAddr.Groups[1].Value;
                        if (u2 != rdOpenedUrl) { Dispatcher.BeginInvoke(new Action(() => { profPasteText = ""; OpenRivalsDataAndWatch(u2); })); return; }
                    }
                    string hint = Regex.IsMatch(t0, @"^\S*rivalsdata\.com\S*$", RegexOptions.IgnoreCase) ? "That's the link, not the list. The page is open in your browser now: do steps 2 to 5 there (click Proficiency, click the page, hold Ctrl and press A, then hold Ctrl and press C). Your levels then show up here by themselves."
                        : pasteLvTag.IsMatch(t0) ? "That text has levels but no hero names. Clear the box and paste again with Ctrl+V straight from your browser (the names come from the hero pictures), or set levels with − / + below."
                        : "";
                    if (hint != "") { var ht = U.T(hint, 12, P.Dim); ht.Margin = new Thickness(0, 0, 0, 4); prev.Children.Add(ht); }
                }
                prev.Children.Add(U.T(rows.Count == 0 ? "No hero names with a level found in that text." : "Found " + rows.Count + " hero" + (rows.Count == 1 ? "" : "es") + (changes.Count == 0 ? ", nothing to change:" : ", " + changes.Count + " to change. Check them before you apply:"), 12.5, rows.Count == 0 ? P.Orange : P.Text, FontWeights.Bold));
                var wrap = U.Wrap(); wrap.Margin = new Thickness(0, 6, 0, 0);
                foreach (var r in rows.OrderByDescending(r => r.Changes).ThenBy(r => r.H.Name))
                {
                    int nw = Math.Max(r.Lv, r.Src);
                    string note = !r.Changes ? "no change" : r.Lv < r.Src ? "already read as LV " + r.Src : nw < r.Cur ? "lower than your manual level" : "";
                    if (r.Raw != r.Lv) note = (note == "" ? "" : note + " · ") + "pasted " + r.Raw + ", max is " + ProfMaxLv();
                    var line = U.Row(U.Avatar(r.H, 24), U.T("  " + r.H.Name + "  ", 12.5, r.Changes ? P.Text : P.Dim),
                        U.T((r.Cur > 0 ? "LV " + r.Cur : "—") + " → LV " + nw, 12.5, r.Changes ? P.Orange : P.Dim, FontWeights.Bold));
                    var cell = U.Col(line); if (note != "") cell.Children.Add(U.T("      " + note, 10.5, P.Dim2));
                    cell.Width = 270; cell.Margin = new Thickness(0, 2, 8, 2); cell.Opacity = r.Changes ? 1 : 0.7;
                    wrap.Children.Add(cell);
                }
                prev.Children.Add(wrap);
                if (skipped.Count > 0)
                {
                    var sk = U.T("Skipped: " + string.Join(", ", skipped.Distinct().Take(30)) + (skipped.Distinct().Count() > 30 ? " …" : ""), 11.5, P.Dim2);
                    sk.Margin = new Thickness(0, 6, 0, 0); prev.Children.Add(sk);
                }
                if (changes.Count > 0)
                {
                    applySlot.ToolTip = null;
                    applySlot.Child = U.Button("Apply " + changes.Count + " level" + (changes.Count == 1 ? "" : "s"), () =>
                    {
                        int n = ApplyProfPaste(changes);
                        profPasteText = ""; profPasteOpen = false;
                        profPasteDone = n > 0 ? "✓ Set " + n + " level" + (n == 1 ? "" : "s") + " from your paste." : "Nothing changed.";
                        Show("prof");
                    }, true);
                }
                else if (rows.Count == 0) applyOff("No hero levels found in the box yet.");
                else
                {
                    // nothing differs: say so plainly instead of a greyed APPLY that looks broken (user's friend, 2026-12-12)
                    var ok = U.Slant(U.H(rows.Count == 1 ? "✓ Already up to date" : "✓ All " + rows.Count + " levels already up to date", 13, P.Black), P.Green, new Thickness(12, 5, 12, 5), -12);
                    ok.Margin = new Thickness(5, 0, 5, 0); ok.VerticalAlignment = VerticalAlignment.Center;
                    ok.ToolTip = "Every level in your paste is the same as Timestream already has, so there is nothing to apply. Play more and paste again later.";
                    applySlot.ToolTip = null; applySlot.Child = ok;
                    var upToDate = U.T("Nothing to apply: every hero's level in your paste already matches Timestream. Levels only change after you level a hero up in game.", 12.5, P.Green);
                    upToDate.TextWrapping = TextWrapping.Wrap; upToDate.Margin = new Thickness(0, 0, 0, 6); prev.Children.Insert(0, upToDate);
                }
            };
            box.TextChanged += (s, e) => { profPasteText = box.Text; render(); };
            render();
            var c = U.Card(sp); return c;   // default margin: lines up with the other cards
        }
        // Heroes your proficiency list doesn't have (2026-12-12: Dracula, out Dec 11, list last read Dec 8). Says why, and lets you type a level.
        UIElement MissingProfCard(object[] prof)
        {
            var have = new HashSet<string>(prof.Select(x => J.S(x, "id")));
            var miss = heroes.Where(h => !have.Contains(h.Id) && !h.Multi).ToList();
            if (miss.Count == 0) return null;
            var sa = J.G(J.G(D, "player"), "srcAt"); double pr = J.N(sa, "prof");
            DateTime? read = !DateOk303(pr) || pr <= 0 ? (DateTime?)null : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(pr).ToLocalTime();
            object cur, next; SeasonNow(out cur, out next, DateTime.UtcNow);
            var cStart = SeasonDate(cur, "start"); string newHero = J.S(cur, "hero");
            var c = new StackPanel();
            c.Children.Add(U.Section("Not in your proficiency data yet"));
            string why = "Your saved proficiency list doesn't have " + (miss.Count == 1 ? miss[0].Name : miss.Count + " heroes") + ".";
            if (read.HasValue && cStart.HasValue && read.Value < cStart.Value.ToLocalTime() && miss.Any(h => h.Name.Equals(newHero, StringComparison.OrdinalIgnoreCase)))
                why += " It was last read " + read.Value.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) + ", before " + newHero + " came out, so " + newHero + " can't be in it yet.";
            else why += " Usually that means you haven't played them yet, or your profile hasn't been read since.";
            why += " Played them? Set your level here, or read the game's proficiency screen.";
            var wt = U.T(why, 13, P.Text); wt.TextWrapping = TextWrapping.Wrap; wt.Margin = new Thickness(0, 0, 0, 8); c.Children.Add(wt);
            var wp = U.Wrap();
            foreach (var h in miss)
            {
                var box = new TextBox { Width = 46, FontSize = 13, MaxLength = 3, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Your level on " + h.Name };
                string id = h.Id;
                Action go = () => { if (SetManualProf(id, box.Text)) Show("prof"); else box.BorderBrush = P.Red; };
                box.KeyDown += (s0, e0) => { if (e0.Key == Key.Enter) { go(); e0.Handled = true; } };
                var set = U.Button("SET", go); set.Margin = new Thickness(6, 0, 0, 0);
                var lab = U.T("  " + h.Name + "  ", 13.5, P.Text, FontWeights.SemiBold); lab.VerticalAlignment = VerticalAlignment.Center;
                var row = U.Row(U.Avatar(h, 30), lab, U.Field(box), set);
                var cb = new Border { Child = row, Background = P.Panel2, CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 3, 8, 3), Margin = new Thickness(0, 0, 10, 6) };
                wp.Children.Add(cb);
            }
            c.Children.Add(wp);
            return U.Card(c);
        }

        FrameworkElement ProfPage()
        {
            var sp = new StackPanel();
            var prof = J.A(J.G(D, "player"), "prof");
            var head = new StackPanel();
            head.Children.Add(U.Section("Proficiency"));
            var intro = U.T("Your in-game hero levels, kept on this PC. Each level says where it came from: your last saved profile, the game's proficiency screen, or typed by you. Games and time come from the games saved on this PC.", 13.5, P.Dim);
            intro.TextWrapping = TextWrapping.Wrap; intro.Tag = "prof:intro"; head.Children.Add(intro);
            // 2.0.2: where these come from, and why they're not the Impact Score
            head.Children.Add(ProvChip("Levels: your last profile reading, the screen reader and what you typed (" + FileTimeText(ManualProfPath) + ") · games and time: every saved game" + ProfCountSources204() + " · " + BuiltText(), "prov:prof"));
            var pdiff = U.T("A level says how much you played a hero. The Impact Score says how your last 30 games went. A high level with a low Impact Score isn't a mistake.", 11.5, P.Dim2);
            pdiff.TextWrapping = TextWrapping.Wrap; pdiff.Tag = "prof:why"; head.Children.Add(pdiff);
            head.Children.Add(ProfScopeRow());   // 2.0.1: ALL MODES / QP + RANKED / RANKED / 18v18
            var hint = U.T("Level out of date? Click − / + or the level to set it by hand, or read the game's proficiency screen.", 11.5, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(hint);
            if (ManualCount() > 0)
            {
                var mr = U.Wrap(); mr.Margin = new Thickness(0, 2, 0, 0);
                var inuse = U.T("manual levels in use: " + ManualCount() + "   ", 11.5, P.Orange); mr.Children.Add(inuse);
                var clr = U.T("Clear all manual levels", 11.5, P.Orange, FontWeights.Bold);
                U.Click(clr, () => { ClearManualProf(null); Show("prof"); });
                mr.Children.Add(clr); head.Children.Add(mr);
            }
            bool hasPlayer = J.O(J.G(D, "player")) != null;
            if (profPasteDone != "") { var dn = U.T(profPasteDone, 12, P.Green, FontWeights.Bold); dn.Margin = new Thickness(0, 4, 0, 0); head.Children.Add(dn); profPasteDone = ""; }
            sp.Children.Add(U.Card(head));
            if (profScope == "g18") sp.Children.Add(Safe("18v18", () => GrindCard(false)));   // 2.0.1
            if (hasPlayer && prof.Length > 0) { var miss = MissingProfCard(prof); if (miss != null) sp.Children.Add(miss); }
            if (prof.Length == 0) { sp.Children.Add(NoProfileCard("No proficiency data yet. Press Update at the top.")); return U.Scroll(sp); }
            double max = Math.Max(1, prof.Max(x => J.N(x, "lv")));
            var rg = U.Cols(1, 1, 1); int ri = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role, P.G(90, P.RoleHex(role), P.RoleHex(role))));
                foreach (var x in prof.Where(x => { var hh = Get(J.S(x, "id")); return hh != null && hh.Is(role); }).OrderByDescending(x => J.N(x, "lv")))
                {
                    var h = Get(J.S(x, "id")); double lv = J.N(x, "lv"); string tier = J.S(x, "t");
                    var row = U.Cols(-50, 1, -128);
                    row.Children.Add(U.At(U.Avatar(h, 40), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    var nr = U.Row(U.H(h.Name, 16, P.Text));
                    if (pool.Contains(h.Id)) { var bd = U.Slant(U.H("POOL", 10, P.Black), P.Hot, new Thickness(6, 1, 6, 1), -12); bd.Margin = new Thickness(8, 0, 0, 0); nr.Children.Add(bd); }
                    info.Children.Add(nr);
                    info.Children.Add(U.Bar(lv / max, P.G(0, "#E9BE62", "#C9973F"), 5));
                    row.Children.Add(U.At(info, 1));
                    string hid0 = h.Id; bool isMan = J.G(x, "man") is bool && (bool)J.G(x, "man"); int lvI = (int)lv;
                    Func<string, string, Action, Border> mini = (t0, tip, act) => { var tb0 = U.H(t0, 15, P.Text); tb0.HorizontalAlignment = HorizontalAlignment.Center; tb0.VerticalAlignment = VerticalAlignment.Center; var b0 = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = P.Panel2, Child = tb0, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center }; U.Click(b0, act); return b0; };
                    var lvHold = new Border { MinWidth = 54, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center };
                    var lvTxt = U.H("LV " + lvI, 16, isMan ? P.Orange : ProfColor(tier)); lvTxt.HorizontalAlignment = HorizontalAlignment.Center; lvTxt.ToolTip = "Click to type your level by hand";
                    lvHold.Child = lvTxt;
                    U.Click(lvHold, () =>
                    {
                        var box = new TextBox { Text = lvI.ToString(), FontSize = 15, Width = 48, MaxLength = 3, Padding = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Center, Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.B("#F0934E") };
                        box.MouseLeftButtonUp += (s9, e9) => e9.Handled = true;
                        bool done = false;
                        Action commit = () => { if (done) return; done = true; SetManualProf(hid0, box.Text); Show(page); };
                        box.KeyDown += (s9, e9) => { if (e9.Key == Key.Enter) { commit(); e9.Handled = true; } else if (e9.Key == Key.Escape) { done = true; Show(page); e9.Handled = true; } };
                        box.LostKeyboardFocus += (s9, e9) => commit();
                        lvHold.Child = box; box.Focus(); box.SelectAll();
                    });
                    var lvLine = U.Row(mini("−", "One level lower", () => { if (SetManualProf(hid0, (lvI - 1).ToString())) Show(page); }), lvHold, mini("+", "One level higher (when the saved level is behind the game)", () => { if (SetManualProf(hid0, (lvI + 1).ToString())) Show(page); }));
                    var lvBox = U.Col(lvLine, U.T(tier.ToUpperInvariant(), 10, ProfColor(tier), FontWeights.Bold));
                    if (isMan)
                    {
                        var rs = U.T("↺ Reset · saved LV " + (int)J.N(x, "srcLv"), 10.5, P.Orange, FontWeights.Bold); rs.Tag = "prof:reset";
                        rs.ToolTip = "Go back to the saved level. A manual level also drops by itself once the saved level reaches it.";
                        U.Click(rs, () => { ClearManualProf(hid0); Show(page); });
                        lvBox.Children.Add(rs);
                    }
                    {   // 2.0.1: where the level comes from, and the games / time on this PC for the chosen scope
                        string bdg = ProfBadge(x);
                        var mk = U.Slant(U.H(bdg == "MANUAL" ? "TYPED BY YOU" : bdg == "OCR" ? "FROM SCREEN" : "SAVED", 10, P.Black), bdg == "MANUAL" ? (Brush)P.Orange : bdg == "OCR" ? P.Green : P.B("#A0A4AE"), new Thickness(6, 1, 6, 1), -12); mk.Margin = new Thickness(8, 0, 0, 0); mk.Tag = "prof:badge:" + bdg;
                        mk.ToolTip = bdg == "MANUAL" ? "You typed this level" : bdg == "OCR" ? "Read off the game's proficiency screen" : "Your last saved profile reading, kept on this PC";
                        nr.Children.Add(mk);
                        var use = LocalHeroUse(hid0, profScope ?? "all");
                        var ut = U.T(use.Item1 > 0 ? use.Item1 + (use.Item1 == 1 ? " game · " : " games · ") + UseHours(use.Item2) + (profScope == "g18" ? " · 18v18" : "") : (profScope == "g18" ? "no 18v18 games" : "no games saved here"), 10.5, P.Dim2);
                        ut.Tag = "prof:use"; info.Children.Add(ut);
                    }
                    lvBox.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(U.At(lvBox, 2));
                    var rb = new Border { Child = row, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 2, 0, 2), Background = P.B("#181B20", 0.5) };
                    string id = h.Id; U.Click(rb, () => OpenStatsHero(id));
                    rb.ToolTip = "Open your " + h.Name + " stats and time to your proficiency goal";
                    col.Children.Add(rb);
                }
                rg.Children.Add(U.At(U.Card(col), ri++));
            }
            sp.Children.Add(R(rg));
            return U.Scroll(sp);
        }
    }
}
