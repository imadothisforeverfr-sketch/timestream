// Timestream 2.0.2 capture pass (user GO 2026-12-18): every "Not captured locally" gets a concrete way to fill it.
// - The collector's accepted files keep more than K/D/A: your own stat line (damage, healing, taken, blocked, final hits,
//   accuracy, and healing / damage boost received when its source really has them), your abilities, and a digest of its
//   events (who you killed / who killed you by HERO, opening kills / deaths, fights, ults, how many positions). Stored in
//   data\inbox-matches.json next to the game, read here and by build.py (inbox_lines). Never other players: hero IDs only.
// - Proficiency rows in a collector file (your own proficiency screen) become PROFICIENCY readings (data\prof-readings.json).
// - CAPTURE PATHS (STATS): one row per missing stat with what fills it, where the collector reads it, and how many saved games
//   have it. Every "Not captured locally" line carries the same text as its tooltip.
// Local only: no scraping, no API calls, no collector code. ImpactEngine / RankedImpact math untouched.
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
        // ------------------------------------------------------------ what fills each missing stat
        internal class CapturePath { public string Key, Label, Field, How, Derive; }
        internal static readonly CapturePath[] CapturePaths = {
            new CapturePath { Key = "pos", Label = "Where you were on the map", Field = "events[].pos {x, y, space: \"minimap\"}",
                How = "The collector reads your own arrow on the minimap. A replay file has it too.", Derive = "You can pin your deaths on the map by hand." },
            new CapturePath { Key = "km", Label = "Who you killed and who killed you", Field = "events[] kill {victimHeroId} / death {killerHeroId}",
                How = "The collector reads the kill feed, only the lines with you in them. A replay file has it too. No player names are kept.", Derive = "Death markers you add under Coach & map give the causes." },
            new CapturePath { Key = "open", Label = "Opening kills / deaths", Field = "derived from kill / death events (+ optional fight events)",
                How = "Worked out from the kills and deaths of each fight.", Derive = "It stays empty." },
            new CapturePath { Key = "fight", Label = "Fights won and lost", Field = "events[] fight {end, result} (2.0.2)",
                How = "The collector counts kills on both sides, or reads the round banner. A replay file has it too.", Derive = "Fights are grouped from kill and death times, without a result." },
            new CapturePath { Key = "ult", Label = "When you used your ult", Field = "events[] ult {state: ready | used}",
                How = "The collector watches your ult charge. A replay file has it too.", Derive = "Add ult markers by hand under Coach & map." },
            new CapturePath { Key = "abilities", Label = "Damage and healing by ability", Field = "me.abilities [{name, uses, damage, healing}]",
                How = "The collector, when your own in-game match details show it.", Derive = "It stays empty." },
            new CapturePath { Key = "hr", Label = "Healing received", Field = "me.healingReceived",
                How = "A replay file, or the collector when your own match details show it. Never guessed.", Derive = "It stays empty." },
            new CapturePath { Key = "br", Label = "Damage boost received", Field = "me.damageBoostReceived",
                How = "A replay file, or the collector when your own match details show it. Never guessed.", Derive = "It stays empty." },
            new CapturePath { Key = "line", Label = "Damage, healing, blocked, final hits", Field = "me.damageDealt, healingGiven, damageTaken, damageBlocked, finalHits, accuracy",
                How = "The end-of-match scoreboard, read by the collector or with Read my screen. A replay file has it too.", Derive = "The Impact Score then uses kills, deaths and assists alone." },
            new CapturePath { Key = "prof", Label = "Proficiency level", Field = "proficiency [{heroId, level, points, pointsToNext}] (2.0.2)",
                How = "Read my screen, or the collector, on the hero's proficiency screen in the game.", Derive = "Set your level by hand under Proficiency." },
        };
        internal static CapturePath CaptureOf(string key) { return CapturePaths.FirstOrDefault(x => x.Key == key); }
        internal static string CaptureTip(params string[] keys)
        {
            return string.Join("\n", keys.Select(CaptureOf).Where(x => x != null).Select(x => x.Label + ": " + x.How));
        }

        // ------------------------------------------------------------ what a collector file adds to its saved game
        static readonly string[][] LineMap = {
            new[] { "damageDealt", "dmg" }, new[] { "healingGiven", "heal" }, new[] { "damageTaken", "tk" }, new[] { "damageBlocked", "blk" },
            new[] { "finalHits", "fh" }, new[] { "accuracy", "acc" }, new[] { "healingReceived", "hr" }, new[] { "damageBoostReceived", "br" }, new[] { "rankPointsDelta", "rpd" } };
        internal static Dictionary<string, object> InboxLine(Dictionary<string, object> me)
        {
            var o = new Dictionary<string, object>();
            foreach (var p in LineMap)
            {
                object v; double d; if (me == null || !me.TryGetValue(p[0], out v) || v == null || !ExternalIngestSource.Num(v, out d)) continue;
                if (d < 0 && p[1] != "rpd") continue; o[p[1]] = Math.Round(d, p[1] == "acc" ? 1 : 0);
            }
            return o;
        }
        internal static object[] InboxAbilities(Dictionary<string, object> me)
        {
            object v; if (me == null || !me.TryGetValue("abilities", out v)) return null;
            var a = v as object[]; if (a == null) return null;
            var o = new List<object>();
            foreach (var x in a.Take(24))
            {
                var d = x as Dictionary<string, object>; string n = ExternalIngestSource.Str(d, "name").Trim(); if (n == "") continue;
                var e = new Dictionary<string, object> { { "n", n.Length > 40 ? n.Substring(0, 40) : n } };
                foreach (var k in new[] { "uses", "damage", "healing" }) { object q; double dq; if (d.TryGetValue(k, out q) && q != null && ExternalIngestSource.Num(q, out dq) && dq >= 0) e[k] = Math.Round(dq); }
                if (e.Count > 1) o.Add(e);
            }
            return o.Count > 0 ? o.ToArray() : null;
        }
        internal const double UltWindow = 8;   // seconds after Ult used that count as the ult's kills
        // the events, boiled down: km / dm (hero ID -> count), fights, opening kills / deaths, explicit fight results, ults, positions
        internal static Dictionary<string, object> EventDigest(object[] events)
        {
            if (events == null || events.Length == 0) return null;
            var km = new Dictionary<string, object>(); var dm = new Dictionary<string, object>();
            var kd = new List<KeyValuePair<double, string>>(); var fights = new List<double[]>();   // explicit fight: {start, end, won 1 / lost 0}
            int ultU = 0, ultR = 0, pos = 0; var ultAt = new List<double>();
            foreach (var x in events)
            {
                var e = x as Dictionary<string, object>; double at; if (e == null || !e.ContainsKey("at") || !ExternalIngestSource.Num(e["at"], out at)) continue;
                string ty = ExternalIngestSource.Str(e, "type"); var d = e.ContainsKey("data") ? e["data"] as Dictionary<string, object> : null;
                if (e.ContainsKey("pos") && e["pos"] is Dictionary<string, object>) pos++;
                if (ty == "kill" || ty == "death")
                {
                    kd.Add(new KeyValuePair<double, string>(at, ty));
                    string h = ExternalIngestSource.Str(d, ty == "kill" ? "victimHeroId" : "killerHeroId");
                    if (h.Length >= 4 && h.Substring(0, 4).All(char.IsDigit)) { var m = ty == "kill" ? km : dm; string k4 = h.Substring(0, 4); m[k4] = (m.ContainsKey(k4) ? Convert.ToInt32(m[k4]) : 0) + 1; }
                }
                else if (ty == "ult") { string st = ExternalIngestSource.Str(d, "state"); if (st == "used") { ultU++; ultAt.Add(at); } else if (st == "ready") ultR++; }
                else if (ty == "fight")
                {
                    object ev; double end; string res = ExternalIngestSource.Str(d, "result");
                    if (d != null && d.TryGetValue("end", out ev) && ExternalIngestSource.Num(ev, out end) && end >= at && (res == "win" || res == "loss")) fights.Add(new[] { at, end, res == "win" ? 1.0 : 0.0 });
                }
            }
            kd = kd.OrderBy(p => p.Key).ToList();
            // fights grouped from kill / death times; the first one in each group is the opening
            int nF = 0, ok = 0, od = 0; double last = double.NegativeInfinity;
            var openings = new List<KeyValuePair<double, string>>();
            foreach (var p in kd) { if (p.Key - last > FightGap) { nF++; openings.Add(p); if (p.Value == "kill") ok++; else od++; } last = p.Key; }
            // with explicit fight windows: the opening is the first kill / death inside the window, the result is the collector's
            int fr = fights.Count, fw = fights.Count(f => f[2] == 1), okr = 0, okw = 0, odr = 0, odw = 0;
            foreach (var f in fights)
            {
                var first = kd.Where(p => p.Key >= f[0] - 1 && p.Key <= f[1] + 1).Select(p => p.Value).FirstOrDefault();
                if (first == "kill") { okr++; if (f[2] == 1) okw++; } else if (first == "death") { odr++; if (f[2] == 1) odw++; }
            }
            var o = new Dictionary<string, object>();
            if (km.Count > 0) o["km"] = km; if (dm.Count > 0) o["dm"] = dm;
            if (kd.Count > 0) { o["fights"] = fr > 0 ? fr : nF; o["ok"] = fr > 0 ? okr : ok; o["od"] = fr > 0 ? odr : od; }
            if (fr > 0) { o["fr"] = fr; o["fw"] = fw; o["okw"] = okw; o["odw"] = odw; }
            if (ultU + ultR > 0) { o["ultU"] = ultU; o["ultR"] = ultR; }
            // what an ult got: your kills in the 8 s after each Ult used (a local read of your own kill feed, nothing else)
            if (ultU > 0 && kd.Count > 0)
            {
                int hit = 0, uk = 0;
                foreach (var u in ultAt) { int n = kd.Count(p => p.Value == "kill" && p.Key > u && p.Key <= u + UltWindow); if (n > 0) hit++; uk += n; }
                o["ultHit"] = hit; o["ultK"] = uk;
            }
            if (pos > 0) o["pos"] = pos;
            return o.Count > 0 ? o : null;
        }
        // field-by-field fill (the contract): parts the kept record doesn't have are taken from the other one. true = something added.
        internal static bool FillMissing(Dictionary<string, object> keep, Dictionary<string, object> other)
        {
            if (keep == null || other == null) return false; bool any = false;
            foreach (var k in new[] { "hs", "ab", "ev", "evs", "tm", "rounds", "pos", "left", "uc", "ob", "obk", "ot", "ul", "rv" }) if (!keep.ContainsKey(k) && other.ContainsKey(k)) { keep[k] = other[k]; any = true; }
            if (!keep.ContainsKey("kl") && !keep.ContainsKey("ft") && Timeline206.BoardOnly(keep) && other.ContainsKey("kl")) foreach (var k in Timeline206.Together) keep.Remove(k);   // a whole match beats its end scoreboard
            if (!Timeline206.Together.Any(keep.ContainsKey)) foreach (var k in Timeline206.Together) if (other.ContainsKey(k)) { keep[k] = other[k]; any = true; }
            var kl = keep.ContainsKey("ln") ? keep["ln"] as Dictionary<string, object> : null; if (keep.ContainsKey("tm") && other.ContainsKey("tm")) { var t0 = keep["tm"] as Dictionary<string, object>; var t1 = other["tm"] as Dictionary<string, object>; if (t0 != null && t1 != null) foreach (var kv in t1) if (!t0.ContainsKey(kv.Key)) { t0[kv.Key] = kv.Value; any = true; } }   // a replay imported before 2.0.6 knew more
            var ol = other.ContainsKey("ln") ? other["ln"] as Dictionary<string, object> : null;
            if (ol != null)
            {
                if (kl == null) { keep["ln"] = new Dictionary<string, object>(ol); any = true; }
                else foreach (var kv in ol) if (!kl.ContainsKey(kv.Key)) { kl[kv.Key] = kv.Value; any = true; }
            }
            if (!keep.ContainsKey("map") || J.S(keep, "map") == "") { if (J.S(other, "map") != "") { keep["map"] = other["map"]; any = true; } }
            string om = J.S(other, "mode"); if (J.S(keep, "mode") == "Other" && om != "" && om != "Other") { keep["mode"] = om; any = true; }   // 2.0.6: "Other" = nobody could read it
            return any;
        }
        // 3.0.2: the collector's seconds per hero as shares of the game, the same shape as your own fixes; null with one hero or none timed
        internal static object[] HeroShares302(object me)
        {
            var sec = J.G(me, "heroSeconds") as Dictionary<string, object>; if (sec == null) return null;
            var l = NormSegs(sec.Where(kv => J.N(sec, kv.Key) > 0).Select(kv => (object)new Dictionary<string, object> { { "id", kv.Key }, { "w", J.N(sec, kv.Key) } }));
            return l.Count < 2 ? null : l.Select(x => (object)new Dictionary<string, object> { { "id", x.Id }, { "w", x.W } }).ToArray();
        }
        internal static void AddCaptureParts(Dictionary<string, object> e, IngestResult r)
        {
            var ln = InboxLine(r.Me); if (ln.Count > 0) e["ln"] = ln;
            var hs = HeroShares302(r.Me); if (hs != null) e["hs"] = hs;
            var ab = InboxAbilities(r.Me); if (ab != null) e["ab"] = ab;
            var ev = EventDigest(r.EventList); if (ev != null) e["ev"] = ev;
            var evs = KeepEvents206(r.EventList); if (evs != null) e["evs"] = evs; if (r.Replay != null) foreach (var kv in r.Replay) e[kv.Key] = kv.Value;   // 2.0.6: the events themselves, for the fight engine (Pass206.cs)
        }

        // ------------------------------------------------------------ proficiency from a collector file
        internal int profInboxTest = -1;   // self-test: counts instead of writing data\prof-readings.json
        internal int SaveInboxProficiency(IngestResult r)
        {
            if (r == null || !r.Ok || r.Proficiency == null || r.Proficiency.Count == 0 || IsSampleSource(r.Source)) return 0;
            int n = 0;
            foreach (var p in r.Proficiency)
            {
                if (SelfTest) { n++; continue; }
                try { if (AddProfReading(p.HeroId, p.Level, double.IsNaN(p.Points) ? 0 : p.Points)) n++; } catch { }
            }
            if (SelfTest) profInboxTest = n;
            return n;
        }

        // ------------------------------------------------------------ the saved collector record for a game
        internal object InboxEntryFor(string matchId, string hero, double t)
        {
            var all = InboxMatchesRead(); if (all.Count == 0) return null;
            hero = (hero ?? "").Length >= 4 ? hero.Substring(0, 4) : hero ?? "";
            if (!string.IsNullOrEmpty(matchId) && matchId.StartsWith("inbox:")) { object o; return all.TryGetValue(matchId.Substring(6), out o) ? o : null; }
            if (!string.IsNullOrEmpty(matchId)) { var byId = all.Values.FirstOrDefault(o => J.S(o, "matchId") == matchId); if (byId != null) return byId; object direct; if (all.TryGetValue("m:" + matchId, out direct)) return direct; }
            if (hero == "" || double.IsNaN(t)) return null;
            return all.Values.Where(o => J.S(o, "hero") == hero && Math.Abs(J.N(o, "t") - t) <= 120).OrderBy(o => Math.Abs(J.N(o, "t") - t)).FirstOrDefault();
        }
        internal object InboxEntryFor(LocalTimelineRecord rec)
        {
            if (rec == null) return null;
            string mk = rec.MatchKey ?? "";
            var e = mk.StartsWith("inbox:") ? InboxEntryFor(mk, "", double.NaN) : null;
            return e ?? InboxEntryFor(mk.StartsWith("t:") || mk.StartsWith("inbox:") ? "" : mk, rec.HeroId, rec.CtxOr("t"));
        }
        string HeroNameOf(string id) { var h = heroes.FirstOrDefault(x => x.Id == id); return h != null ? h.Name : id; }
        string MatrixText(object m)
        {
            var d = m as Dictionary<string, object>; if (d == null || d.Count == 0) return "";
            return string.Join(", ", d.OrderByDescending(kv => Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture)).Take(4).Select(kv => HeroNameOf(kv.Key) + " " + Convert.ToString(kv.Value, CultureInfo.InvariantCulture)));
        }
        // the four server-side items, filled from the game's collector record where it has them; the rest stays Not captured locally
        internal string ServerItemsText(object entry, out bool anyCaptured)
        {
            anyCaptured = false; var got = new List<string>(); var miss = new List<string>();
            var ev = J.G(entry, "ev"); var ln = J.G(entry, "ln");
            string kmT = MatrixText(J.G(ev, "km")), dmT = MatrixText(J.G(ev, "dm"));
            if (kmT != "" || dmT != "") got.Add("Who killed whom: " + (kmT != "" ? "you killed " + kmT : "") + (kmT != "" && dmT != "" ? "; " : "") + (dmT != "" ? "killed by " + dmT : "")); else miss.Add("Who killed whom");
            var ab = J.A(entry, "ab").Where(x => !double.IsNaN(J.N(x, "damage")) || !double.IsNaN(J.N(x, "healing"))).OrderByDescending(x => NZ(J.N(x, "damage")) + NZ(J.N(x, "healing"))).Take(3).ToList();
            if (ab.Count > 0) got.Add("Top abilities: " + string.Join(", ", ab.Select(x => J.S(x, "n") + " " + N0(NZ(J.N(x, "damage")) + NZ(J.N(x, "healing")))))); else miss.Add("Damage by ability");
            double hr = J.N(ln, "hr"), br = J.N(ln, "br");
            if (!double.IsNaN(hr)) got.Add("Healing received " + N0(hr)); else miss.Add("Healing received");
            if (!double.IsNaN(br)) got.Add("Damage boost received " + N0(br)); else miss.Add("Damage boost received");
            anyCaptured = got.Count > 0;
            string g = got.Count > 0 ? "From your collector file: " + string.Join(" · ", got) : "";
            string m = miss.Count > 0 ? string.Join(" · ", miss) + ": " + LocalTimelineRecord.NotCaptured : "";
            return g == "" ? m : m == "" ? g : g + "\n" + m;
        }
        // names of the server-side items a collector record has (static, for the copied summary)
        internal static List<string> CapturedItems(object entry)
        {
            var o = new List<string>(); if (entry == null) return o; var ev = J.G(entry, "ev"); var ln = J.G(entry, "ln");
            if (J.G(ev, "km") != null || J.G(ev, "dm") != null) o.Add("who killed whom"); if (J.A(entry, "ab").Length > 0) o.Add("ability use");
            if (!double.IsNaN(J.N(ln, "hr"))) o.Add("healing received"); if (!double.IsNaN(J.N(ln, "br"))) o.Add("damage boost");
            return o;
        }
        internal static string UltValueText(IEnumerable<object> entries)
        {
            int u = 0, hit = 0, k = 0;
            foreach (var e in entries ?? new object[0]) { var ev = J.G(e, "ev"); if (ev == null || double.IsNaN(J.N(ev, "ultHit"))) continue; u += (int)NZ(J.N(ev, "ultU")); hit += (int)NZ(J.N(ev, "ultHit")); k += (int)NZ(J.N(ev, "ultK")); }
            return u == 0 ? "" : hit + " of " + u + " ults got a kill (" + k + " kills in " + (int)UltWindow + " s)";
        }
        // the shared line for COACH'S READ / ANALYSIS / diagnostics: same text as before when nothing was captured, plus the capture paths as a tooltip
        internal TextBlock ServerLine(string fallback, object entry, string tag, double size)
        {
            bool any = false; string t = entry != null ? ServerItemsText(entry, out any) : fallback;
            if (entry != null && !any) t = fallback;
            var tb = U.T(t, size, P.Dim2); tb.TextWrapping = TextWrapping.Wrap; tb.Tag = tag;
            tb.ToolTip = "How each of these gets filled:\n" + CaptureTip("km", "abilities", "hr", "br");
            return tb;
        }

        // ------------------------------------------------------------ RANKED PLAN: opening kills from collector fight logs
        internal class OpeningRead { public string Value = "—", Sub = NeedsCapture; public double Frac = double.NaN; public int Fights; }
        internal static OpeningRead OpeningFrom(IEnumerable<object> entries)
        {
            int fights = 0, ok = 0, okr = 0, okw = 0, fr = 0;
            foreach (var e in entries ?? new object[0])
            {
                var ev = J.G(e, "ev"); if (ev == null) continue;
                fights += (int)NZ(J.N(ev, "fights")); ok += (int)NZ(J.N(ev, "ok"));
                int efr = (int)NZ(J.N(ev, "fr")); if (efr > 0) { fr += efr; okr += (int)NZ(J.N(ev, "ok")); okw += (int)NZ(J.N(ev, "okw")); }
            }
            var o = new OpeningRead { Fights = fights };
            if (fr > 0 && okr > 0) { o.Value = okw + " of " + okr; o.Sub = "fights won after your opening kill"; o.Frac = (double)okw / okr; }
            else if (fights > 0) { o.Value = ok + " of " + fights; o.Sub = "fights you opened with a kill (fight result not captured)"; o.Frac = (double)ok / fights; }
            return o;
        }
        internal string UltValueLocal() { return UltValueText(InboxMatchesRead().Values.Where(x => !IsGrindMode(J.S(x, "mode")))); }
        internal OpeningRead OpeningLocal() { var all = InboxMatchesRead(); return OpeningFrom(all.Values.Where(x => !IsGrindMode(J.S(x, "mode")))); }

        // ------------------------------------------------------------ STATS: CAPTURE PATHS
        internal int CapturedCount(string key, IEnumerable<object> entries)
        {
            int n = 0;
            foreach (var e in entries)
            {
                var ev = J.G(e, "ev"); var ln = J.G(e, "ln");
                bool has = key == "pos" ? NZ(J.N(ev, "pos")) > 0 : key == "km" ? J.G(ev, "km") != null || J.G(ev, "dm") != null
                    : key == "open" ? NZ(J.N(ev, "fights")) > 0 : key == "fight" ? NZ(J.N(ev, "fr")) > 0 : key == "ult" ? NZ(J.N(ev, "ultU")) + NZ(J.N(ev, "ultR")) > 0
                    : key == "abilities" ? J.A(e, "ab").Length > 0 : key == "hr" ? !double.IsNaN(J.N(ln, "hr")) : key == "br" ? !double.IsNaN(J.N(ln, "br"))
                    : key == "line" ? !double.IsNaN(J.N(ln, "dmg")) || !double.IsNaN(J.N(ln, "heal")) : false;
                if (has) n++;
            }
            return n;
        }
        internal int ProfReadingCount()
        {
            try { var d = ReadJson(Path.Combine(root, "data", "prof-readings.json")) as Dictionary<string, object>; return d == null ? 0 : d.Count; } catch { return 0; }
        }
        internal FrameworkElement CapturePathsCard()
        {
            var s = new StackPanel { Tag = "stats:capture", Margin = new Thickness(0, 0, 0, 10) };
            var all = InboxMatchesRead().Values.ToList();
            var hd = U.T("WHAT EACH NUMBER NEEDS", 11, P.Dim2, FontWeights.Bold); s.Children.Add(hd);
            foreach (var c in CapturePaths)
            {
                int n = c.Key == "prof" ? ProfReadingCount() : CapturedCount(c.Key, all);
                string st = c.Key == "prof" ? (n > 0 ? n + " hero" + (n == 1 ? "" : "es") + " with a reading" : LocalTimelineRecord.NotCaptured)
                    : n > 0 ? n + " of " + all.Count + " collector game" + (all.Count == 1 ? "" : "s") : LocalTimelineRecord.NotCaptured;
                var g = U.Cols(1, -190); g.Margin = new Thickness(0, 2, 0, 0); g.Tag = "stats:capture:row";
                var l = U.T(c.Label, 12, P.Dim); l.TextWrapping = TextWrapping.Wrap; g.Children.Add(U.At(l, 0));
                var v = U.T(st, 12, n > 0 ? (Brush)P.Green : P.Dim2); v.HorizontalAlignment = HorizontalAlignment.Right; v.TextWrapping = TextWrapping.Wrap; g.Children.Add(U.At(v, 1));
                g.ToolTip = c.How + "\nWithout it: " + c.Derive;
                s.Children.Add(g);
            }
            return s;
        }

        // ------------------------------------------------------------ self-tests
        void Capture202SelfTests(Action<string, Action> step)
        {
            step("2.0.3 fast refresh: saved collector games are parsed once per file change, a collector game rebuilds after " + FastRebuildSecs + " s", () =>
            {
                if (FastRebuildSecs > 1) throw new Exception("collector rebuild wait is " + FastRebuildSecs + " s");
                string old = inboxMatchesTest, tmp = Path.Combine(Path.GetTempPath(), "ts-cache-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    inboxMatchesTest = tmp; inboxCache = null; int r0 = inboxCacheReads;
                    File.WriteAllText(tmp, "{\"m:a\":{\"hero\":\"1036\",\"t\":100}}");
                    var a1 = InboxMatchesRead(); var a2 = InboxMatchesRead(); InboxEntryFor("inbox:m:a", "", double.NaN);
                    if (inboxCacheReads - r0 != 1 || !ReferenceEquals(a1, a2) || a1.Count != 1) throw new Exception("not cached: " + (inboxCacheReads - r0) + " reads");
                    File.WriteAllText(tmp, "{\"m:a\":{\"hero\":\"1036\",\"t\":100},\"m:b\":{\"hero\":\"1048\",\"t\":200}}");
                    if (InboxMatchesRead().Count != 2 || inboxCacheReads - r0 != 2) throw new Exception("a changed file was not read again");
                    File.Delete(tmp); if (InboxMatchesRead().Count != 0) throw new Exception("a removed file still shows games");
                }
                finally { inboxMatchesTest = old; inboxCache = null; try { File.Delete(tmp); } catch { } }
            });
            step("2.0.2 capture paths: event digest (kill matrix by hero, openings, fights, ults, positions), stat line + abilities kept, proficiency rows, field-by-field fill", () =>
            {
                Func<double, string, Dictionary<string, object>, Dictionary<string, object>> ev = (at, ty, d) => new Dictionary<string, object> { { "at", at }, { "type", ty }, { "data", d } };
                var evs = new object[] {
                    ev(30, "kill", new Dictionary<string, object> { { "victimHeroId", "1036" } }), ev(34, "death", new Dictionary<string, object> { { "killerHeroId", "1048" } }),
                    ev(90, "death", new Dictionary<string, object> { { "killerHeroId", "1048" } }), ev(95, "kill", new Dictionary<string, object> { { "victimHeroId", "1036" } }),
                    ev(120, "ult", new Dictionary<string, object> { { "state", "used" } }), ev(10, "ult", new Dictionary<string, object> { { "state", "ready" } }),
                    new Dictionary<string, object> { { "at", 40.0 }, { "type", "note" }, { "pos", new Dictionary<string, object> { { "x", 0.5 }, { "y", 0.5 } } } } };
                var dg = EventDigest(evs);
                if (dg == null || !dg.ContainsKey("km") || !dg.ContainsKey("dm") || Convert.ToInt32(((Dictionary<string, object>)dg["km"])["1036"]) != 2 || Convert.ToInt32(((Dictionary<string, object>)dg["dm"])["1048"]) != 2) throw new Exception("kill matrix");
                if (J.N(dg, "ultHit") != 0 || UltValueText(new object[] { new Dictionary<string, object> { { "ev", dg } } }) != "0 of 1 ults got a kill (0 kills in 8 s)") throw new Exception("ult value");
                if (J.N(dg, "fights") != 2 || J.N(dg, "ok") != 1 || J.N(dg, "od") != 1 || J.N(dg, "ultU") != 1 || J.N(dg, "ultR") != 1 || J.N(dg, "pos") != 1 || dg.ContainsKey("fr")) throw new Exception("digest counts: " + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(dg));
                // explicit fight windows: the opening inside each window, the collector's result
                var evs2 = evs.Concat(new object[] { ev(28, "fight", new Dictionary<string, object> { { "end", 40.0 }, { "result", "win" } }), ev(88, "fight", new Dictionary<string, object> { { "end", 100.0 }, { "result", "loss" } }) }).ToArray();
                var dg2 = EventDigest(evs2);
                if (J.N(dg2, "fr") != 2 || J.N(dg2, "fw") != 1 || J.N(dg2, "okw") != 1 || J.N(dg2, "ok") != 1) throw new Exception("fight windows");
                if (EventDigest(null) != null || EventDigest(new object[0]) != null || EventDigest(new object[] { ev(5, "assist", null) }) != null) throw new Exception("empty digest");
                var op = OpeningFrom(new object[] { new Dictionary<string, object> { { "ev", dg2 } } });
                if (op.Value != "1 of 1" || !op.Sub.Contains("won")) throw new Exception("opening (fight results): " + op.Value);
                op = OpeningFrom(new object[] { new Dictionary<string, object> { { "ev", dg } } });
                if (op.Value != "1 of 2" || !op.Sub.Contains("not captured")) throw new Exception("opening (no results): " + op.Value);
                if (OpeningFrom(new object[0]).Value != "—" || OpeningFrom(null).Sub != NeedsCapture) throw new Exception("opening empty");
                // stat line: nulls stay out, 0 is kept, negatives refused (except rank points)
                var me = new Dictionary<string, object> { { "damageDealt", 12000 }, { "healingGiven", 0 }, { "healingReceived", null }, { "damageTaken", -3 }, { "rankPointsDelta", -18 }, { "accuracy", 41.26 },
                    { "abilities", new object[] { new Dictionary<string, object> { { "name", "Web Cluster" }, { "uses", 30 }, { "damage", 5200 } }, new Dictionary<string, object> { { "name", "" } } } } };
                var ln = InboxLine(me);
                if (J.N(ln, "dmg") != 12000 || J.N(ln, "heal") != 0 || ln.ContainsKey("hr") || ln.ContainsKey("tk") || J.N(ln, "rpd") != -18 || J.N(ln, "acc") != 41.3) throw new Exception("line");
                var ab = InboxAbilities(me); if (ab == null || ab.Length != 1 || J.N(ab[0], "damage") != 5200) throw new Exception("abilities");
                // the shared line: nothing captured -> the old text (ends with Not captured locally); captured -> named values, never NaN
                bool any; var e0 = new Dictionary<string, object> { { "ln", ln } };
                if (ServerItemsText(e0, out any).Contains("From your collector") || any) throw new Exception("nothing captured should say so");
                var e1 = new Dictionary<string, object> { { "ln", new Dictionary<string, object> { { "hr", 4210.0 } } }, { "ab", ab }, { "ev", dg } };
                string st = ServerItemsText(e1, out any);
                if (!any || !st.Contains("Healing received 4,210") || !st.Contains("Web Cluster 5,200") || !st.Contains("you killed") || !st.EndsWith("Damage boost received: " + LocalTimelineRecord.NotCaptured) || st.Contains("NaN")) throw new Exception("captured line: " + st);
                var tb = ServerLine("x: " + LocalTimelineRecord.NotCaptured, null, "t", 11);
                if (tb.Text != "x: " + LocalTimelineRecord.NotCaptured || !(tb.ToolTip as string ?? "").Contains("kill feed")) throw new Exception("fallback line / tooltip");
                // fill: a weaker file's parts the kept record lacks are added; nothing it has is changed
                var keep = new Dictionary<string, object> { { "ln", new Dictionary<string, object> { { "dmg", 1.0 } } } };
                if (!FillMissing(keep, e1) || J.N(J.G(keep, "ln"), "dmg") != 1 || J.N(J.G(keep, "ln"), "hr") != 4210 || J.G(keep, "ev") == null || FillMissing(keep, e1)) throw new Exception("fill");
                // every path has a label, a contract field and a how
                if (CapturePaths.Length < 10 || CapturePaths.Any(c => string.IsNullOrEmpty(c.How) || string.IsNullOrEmpty(c.Field) || string.IsNullOrEmpty(c.Label))) throw new Exception("capture registry");
                // proficiency rows: good ones read, bad ones skipped (never a rejection)
                string ownUid = "1234567890";
                string js = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"ocr\"},\"match\":{\"endedAt\":\"2026-12-18T10:00:00-05:00\",\"mode\":\"Quick Play\",\"result\":\"win\"},\"me\":{\"heroIds\":[\"1036\"]},"
                    + "\"proficiency\":[{\"heroId\":\"1036\",\"level\":12,\"points\":340,\"pointsToNext\":60},{\"heroId\":\"10\",\"level\":3},{\"heroId\":\"1048\",\"level\":0},{\"heroId\":\"1061\",\"level\":4,\"points\":-1}]}";
                var r = ExternalIngestSource.Validate(js, ownUid);
                if (!r.Ok || r.Proficiency.Count != 1 || r.ProfSkipped != 3 || r.Proficiency[0].Level != 12 || r.Proficiency[0].Points != 340 || r.Proficiency[0].ToNext != 60) throw new Exception("proficiency rows: " + r.Why + " " + r.Proficiency.Count + "/" + r.ProfSkipped);
                profInboxTest = -1; if (SaveInboxProficiency(r) != 1 || profInboxTest != 1) throw new Exception("proficiency save count");
                r.Source = "collector-sample"; if (SaveInboxProficiency(r) != 0) throw new Exception("a sample file's proficiency was saved");
            });
            step("2.0.2 capture paths on screen: STATS CAPTURE PATHS rows with tooltips; collector record fills Coach & map / ANALYSIS lines; RANKED PLAN opening tile", () =>
            {
                var keepT = inboxMatchesTest; string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-cap-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
                try
                {
                    inboxMatchesTest = tmp;
                    var card = CapturePathsCard();
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var rows = all(card).OfType<FrameworkElement>().Where(x => Equals(x.Tag, "stats:capture:row")).ToList();
                    if (rows.Count != CapturePaths.Length || rows.Any(x => !(x.ToolTip as string ?? "").Contains("Without it:"))) throw new Exception("capture rows");
                    // one saved collector game with a fight log: counts show, the opening tile has a number
                    var dg = EventDigest(new object[] { new Dictionary<string, object> { { "at", 30.0 }, { "type", "kill" }, { "data", new Dictionary<string, object> { { "victimHeroId", "1036" } } } } });
                    var e = new Dictionary<string, object> { { "t", 1797570127L }, { "hero", "1036" }, { "mode", "Competitive" }, { "matchId", "abc" }, { "ev", dg }, { "ln", new Dictionary<string, object> { { "dmg", 9000.0 }, { "hr", 300.0 } } } };
                    WriteJsonFile(tmp, new Dictionary<string, object> { { "m:abc", e } }, false, true);
                    card = CapturePathsCard();
                    var txt = all(card).OfType<TextBlock>().Select(x => x.Text).ToList();
                    if (!txt.Contains("1 of 1 collector game")) throw new Exception("captured count: " + string.Join(" | ", txt));
                    if (OpeningLocal().Value != "1 of 1") throw new Exception("opening tile from the inbox: " + OpeningLocal().Value);
                    if (InboxEntryFor("abc", "", double.NaN) == null || InboxEntryFor("", "1036", 1797570127 + 100) == null || InboxEntryFor("", "1036", 1797570127 + 500) != null || InboxEntryFor("", "1048", 1797570127) != null) throw new Exception("entry lookup");
                    var rec = new LocalTimelineRecord { MatchKey = "abc", HeroId = "1036" };
                    var line = ServerLine(NotCapturedLine, InboxEntryFor(rec), "coach:server", 11);
                    if (!line.Text.StartsWith("From your collector file:") || !line.Text.Contains("Healing received 300") || line.Text.Contains("NaN")) throw new Exception("coach line: " + line.Text);
                }
                finally { inboxMatchesTest = keepT; try { File.Delete(tmp); File.Delete(tmp + ".bak"); } catch { } }
            });
        }
    }
}
