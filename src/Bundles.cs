// Timestream - 1.6.8 Phase 7: local, opt-in sharing bundles (Social Aspect).
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   A bundle is ONE json file you save and move yourself (USB stick, a chat you choose). Timestream never uploads, syncs or fetches one.
//     { "timestream_bundle": 1, "kind": "markers" | "coaching" | "snapshot", "made": "2026-12-17", "app": "1.6.8", "data": { ... } }
//   markers  = your map markers + route notes (data\my-markers.json), all maps or the ones you tick
//   coaching = your pinned focus (config focus_directive) + your one-game habit (data\drills.json "active"): text only
//   snapshot = a summary of YOUR numbers (rank, Impact, ledger by hero / map, roles, party split, how you die, local grades).
//              Never your player id, name, replay codes or match ids, and nothing about other players (no enemy table).
//   Import: size + schema check first, every bad entry dropped and counted, then a preview. Nothing is written before you press
//   MERGE, and a merge only ADDS: maps / points / notes you don't have; your coaching cues are only replaced where you tick it.
//   Your my-markers.json is copied to data\backups first. A snapshot is only shown, never written.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal const int BundleMaxBytes = 2 * 1024 * 1024;
        static readonly Regex slugOk = new Regex(@"^[a-z0-9][a-z0-9-]{1,59}$");
        internal string drillsPathTest;   // self-test only
        internal int shareClicked;   // self-test: SHARE / IMPORT was pressed (no dialog in the self-test)

        // ---------------------------------------------------------------- export (pure: returns the bundle)
        internal Dictionary<string, object> MakeBundle(string kind, IEnumerable<string> maps)
        {
            object data;
            if (kind == "markers")
            {
                var src = MyMarksAll(); var pick = maps == null ? null : new HashSet<string>(maps);
                var mm = new Dictionary<string, object>(); var nn = new Dictionary<string, object>();
                foreach (var kv in src) { if (kv.Key == "_notes" || (pick != null && !pick.Contains(kv.Key))) continue; mm[kv.Key] = kv.Value; }
                foreach (var kv in (J.G(src, "_notes") as Dictionary<string, object>) ?? new Dictionary<string, object>()) if (pick == null || pick.Contains(kv.Key)) nn[kv.Key] = kv.Value;
                data = new Dictionary<string, object> { { "maps", mm }, { "notes", nn } };
            }
            else if (kind == "coaching")
                data = new Dictionary<string, object> { { "focus", J.S(cfg, "focus_directive") }, { "habit", J.S(J.G(LoadDrillsAt(), "active"), "t") } };
            else if (kind == "snapshot") data = SnapshotData();
            else return null;
            return new Dictionary<string, object> { { "timestream_bundle", 1 }, { "kind", kind }, { "made", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "app", AppVer }, { "data", data } };
        }
        // YOUR numbers only, by an allow-list (nothing is copied wholesale)
        Dictionary<string, object> SnapshotData()
        {
            var pl = J.G(D, "player"); var ie = J.G(pl, "ie"); var mi = J.G(D, "mine"); var L = J.G(pl, "ledger");
            Func<object, string[], Dictionary<string, object>> pickKeys = (o, ks) => { var d = new Dictionary<string, object>(); foreach (var k in ks) { var v = J.G(o, k); if (v != null) d[k] = v; } return d; };
            Func<IEnumerable<object>, string[], object[]> rows = (xs, ks) => xs.Select(x => (object)pickKeys(x, ks)).ToArray();
            return new Dictionary<string, object> {
                { "rank", J.S(pl, "rank") },
                { "impact", new Dictionary<string, object> { { "avg", J.G(ie, "avg") }, { "n", J.G(ie, "n") }, { "win", J.G(ie, "win") }, { "loss", J.G(ie, "loss") },
                    { "heroes", rows(J.A(ie, "heroes"), new[] { "id", "g", "v" }) } } },
                { "ledgerHeroes", rows(J.A(L, "heroes"), new[] { "h", "g", "w", "wr", "ie", "v" }) },
                { "ledgerMaps", rows(J.A(L, "maps"), new[] { "m", "g", "w", "wr", "ie", "v" }) },
                { "party", rows(J.A(J.G(mi, "party"), "groups"), new[] { "p", "n", "wr", "ie", "rp" }) },
                { "deaths", rows(J.A(J.G(mi, "deaths"), "causes"), new[] { "k", "c", "pct" }) },
                { "grades", rows(J.A(J.G(pl, "grades"), "areas"), new[] { "k", "l", "score", "grade", "n" }) } };
        }
        // a last guard on anything that leaves this PC: no id, name, replay code or match id of yours
        internal string BundleLeak(string json)
        {
            var needles = new List<string> { J.S(cfg, "player_id"), J.S(J.G(D, "player"), "name"), J.S(cfg, "player_name") };
            needles.AddRange(ReplayCodes.Values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
            foreach (var n in needles.Where(x => !string.IsNullOrEmpty(x) && x.Length >= 3)) if (json.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return "it holds your player id, name or a replay code";
            if (Regex.IsMatch(json, @"\d{5,}_\d{5,}")) return "it holds a match id";
            return "";
        }
        void ExportBundle(string kind)
        {
            if (SelfTest) return;   // no file dialogs during --selftest
            IEnumerable<string> maps = null;
            if (kind == "markers")
            {
                var have = MyMarksAll().Keys.Where(k => k != "_notes").ToList();
                if (have.Count == 0 && ((J.G(MyMarksAll(), "_notes") as Dictionary<string, object>) ?? new Dictionary<string, object>()).Count == 0) { Notice("Nothing to export", "You have no markers or route notes of your own yet (MAPS > EDIT MARKERS).", "OK", null); return; }
            }
            var b = MakeBundle(kind, maps); if (b == null) return;
            string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(b);
            string leak = BundleLeak(json);
            if (leak != "") { Notice("Not exported", "Timestream stopped this file because " + leak + ".", "OK", null); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save the bundle (a file you move yourself)", Filter = "Timestream bundle (*.json)|*.json",
                FileName = "timestream-" + kind + "-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            if (dlg.ShowDialog(this) != true) return;
            try { System.IO.File.WriteAllText(dlg.FileName, json, new System.Text.UTF8Encoding(false)); Notice("Bundle saved", System.IO.Path.GetFileName(dlg.FileName) + " is on this PC. Nothing was sent anywhere: move it yourself if you want to share it.", "OK", null); }
            catch (Exception ex) { Notice("Couldn't save", ex.Message, "OK", null); }
        }

        // ---------------------------------------------------------------- import: check, preview, merge (adds only)
        internal class BundlePlan
        {
            public string Kind = "", Made = "", App = ""; public int Dropped;
            public Dictionary<string, object> NewMaps = new Dictionary<string, object>();                   // maps you don't have
            public Dictionary<string, List<object>> AddPoints = new Dictionary<string, List<object>>();    // "slug|kind" -> points you don't have
            public Dictionary<string, List<object>> AddLines = new Dictionary<string, List<object>>();     // slug -> lines you don't have
            public Dictionary<string, Dictionary<string, object>> AddNotes = new Dictionary<string, Dictionary<string, object>>();   // slug -> phase -> text, where yours is empty
            public string Focus = "", Habit = "", MyFocus = "", MyHabit = "";
            public Dictionary<string, object> Snapshot;
            public int Changes { get { return NewMaps.Count + AddPoints.Values.Sum(l => l.Count) + AddLines.Values.Sum(l => l.Count) + AddNotes.Values.Sum(d => d.Count) + (Focus != "" ? 1 : 0) + (Habit != "" ? 1 : 0); } }
        }
        static bool NumOk(object o, double lo, double hi) { double v; try { v = Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return false; } return !double.IsNaN(v) && !double.IsInfinity(v) && v >= lo && v <= hi; }
        static IEnumerable<object> Arr(object o) { var a = o as object[]; if (a != null) return a; var l = o as System.Collections.IEnumerable; return l != null && !(o is string) ? l.Cast<object>() : new object[0]; }
        static string PtKey(object x, object y) { return string.Format(CultureInfo.InvariantCulture, "{0},{1}", Math.Round(Convert.ToDouble(x, CultureInfo.InvariantCulture), 1), Math.Round(Convert.ToDouble(y, CultureInfo.InvariantCulture), 1)); }
        static string ClipText(string s, int n) { s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); return s.Length > n ? s.Substring(0, n) : s; }
        // pure apart from reading your current files: why it was refused, or the plan
        internal BundlePlan PlanBundle(string text, out string why)
        {
            why = "";
            if (text == null || text.Length == 0) { why = "The file is empty."; return null; }
            if (System.Text.Encoding.UTF8.GetByteCount(text) > BundleMaxBytes) { why = "The file is bigger than 2 MB: not a Timestream bundle."; return null; }
            Dictionary<string, object> b;
            try { b = new JavaScriptSerializer { MaxJsonLength = BundleMaxBytes * 2 }.DeserializeObject(text) as Dictionary<string, object>; } catch { b = null; }
            if (b == null || J.N(b, "timestream_bundle") != 1) { why = "This isn't a Timestream bundle (no \"timestream_bundle\": 1)."; return null; }
            var p = new BundlePlan { Kind = J.S(b, "kind"), Made = ClipText(J.S(b, "made"), 20), App = ClipText(J.S(b, "app"), 20) };
            var data = J.G(b, "data") as Dictionary<string, object>;
            if (data == null) { why = "The bundle has no data."; return null; }
            if (p.Kind == "markers")
            {
                var mine = MyMarksAll();
                foreach (var kv in (J.G(data, "maps") as Dictionary<string, object>) ?? new Dictionary<string, object>())
                {
                    if (!slugOk.IsMatch(kv.Key) || !NumOk(J.G(kv.Value, "a"), 0.2, 5)) { p.Dropped++; continue; }
                    var m = new Dictionary<string, object>();
                    foreach (var pk in (J.G(kv.Value, "m") as Dictionary<string, object>) ?? new Dictionary<string, object>())
                    {
                        if (!Regex.IsMatch(pk.Key, @"^[a-z_]{1,24}$")) { p.Dropped++; continue; }
                        var pts = new List<object>();
                        foreach (var pt in Arr(pk.Value))
                        {
                            var a = Arr(pt).ToList();
                            if (a.Count < 2 || a.Count > 3 || !NumOk(a[0], -5, 105) || !NumOk(a[1], -5, 105) || (a.Count == 3 && !(a[2] is string))) { p.Dropped++; continue; }
                            var clean = new List<object> { Math.Round(Convert.ToDouble(a[0], CultureInfo.InvariantCulture), 1), Math.Round(Convert.ToDouble(a[1], CultureInfo.InvariantCulture), 1) };
                            if (a.Count == 3 && ClipText((string)a[2], 120) != "") clean.Add(ClipText((string)a[2], 120));
                            pts.Add(clean.ToArray());
                        }
                        if (pts.Count > 0) m[pk.Key] = pts.Take(400).ToArray();
                    }
                    var lines = new List<object>();
                    foreach (var ln in Arr(J.G(kv.Value, "L")))
                    {
                        var a = Arr(ln).ToList();
                        if (a.Count < 5 || a.Count > 401 || !(a[0] is string) || !Regex.IsMatch((string)a[0], @"^[a-z_]{1,24}$") || (a.Count - 1) % 2 != 0 || a.Skip(1).Any(x => !NumOk(x, -5, 105))) { p.Dropped++; continue; }
                        lines.Add(new object[] { a[0] }.Concat(a.Skip(1).Select(x => (object)Math.Round(Convert.ToDouble(x, CultureInfo.InvariantCulture), 1))).ToArray());
                    }
                    var have = J.G(mine, kv.Key);
                    if (have == null) { if (m.Count + lines.Count > 0) p.NewMaps[kv.Key] = new Dictionary<string, object> { { "a", Math.Round(Convert.ToDouble(J.G(kv.Value, "a"), CultureInfo.InvariantCulture), 4) }, { "m", m }, { "L", lines.ToArray() } }; continue; }
                    // a map you have: only points and lines you don't have yet
                    var ser = new JavaScriptSerializer();
                    foreach (var pk in m)
                    {
                        var mineP = new HashSet<string>(Arr(J.G(J.G(have, "m"), pk.Key)).Select(x => { var q = Arr(x).ToList(); return q.Count >= 2 && NumOk(q[0], -1e9, 1e9) && NumOk(q[1], -1e9, 1e9) ? PtKey(q[0], q[1]) : ""; }));
                        var add = ((object[])pk.Value).Where(x => { var q = (object[])x; return !mineP.Contains(PtKey(q[0], q[1])); }).ToList();
                        if (add.Count > 0) p.AddPoints[kv.Key + "|" + pk.Key] = add;
                    }
                    var mineL = new HashSet<string>(Arr(J.G(have, "L")).Select(x => ser.Serialize(Arr(x).Select(v => v is string ? v : (object)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture), 1)).ToArray())));
                    var addL = lines.Where(x => !mineL.Contains(ser.Serialize(x))).ToList();
                    if (addL.Count > 0) p.AddLines[kv.Key] = addL;
                }
                foreach (var kv in (J.G(data, "notes") as Dictionary<string, object>) ?? new Dictionary<string, object>())
                {
                    if (!slugOk.IsMatch(kv.Key) || !(kv.Value is Dictionary<string, object>)) { p.Dropped++; continue; }
                    foreach (var ph in (Dictionary<string, object>)kv.Value)
                    {
                        string t = ph.Value as string; if (t == null || !Regex.IsMatch(ph.Key, @"^[A-Za-z0-9 _-]{1,40}$")) { p.Dropped++; continue; }
                        t = (t.Length > 1000 ? t.Substring(0, 1000) : t).Trim(); if (t == "") continue;
                        if (J.S(J.G(J.G(mine, "_notes"), kv.Key), ph.Key).Trim() != "") continue;   // yours stays
                        if (!p.AddNotes.ContainsKey(kv.Key)) p.AddNotes[kv.Key] = new Dictionary<string, object>();
                        p.AddNotes[kv.Key][ph.Key] = t;
                    }
                }
            }
            else if (p.Kind == "coaching")
            {
                p.Focus = ClipText(J.S(data, "focus"), 200); p.Habit = ClipText(J.S(data, "habit"), 120);
                p.MyFocus = J.S(cfg, "focus_directive"); p.MyHabit = J.S(J.G(LoadDrillsAt(), "active"), "t");
                if (p.Focus == p.MyFocus) p.Focus = ""; if (p.Habit == p.MyHabit) p.Habit = "";
            }
            else if (p.Kind == "snapshot") p.Snapshot = data;
            else { why = "Unknown bundle kind \"" + ClipText(p.Kind, 20) + "\"."; return null; }
            return p;
        }
        // adds only; replaceFocus / replaceHabit = you ticked "use theirs" where you already have one
        internal int ApplyBundle(BundlePlan p, bool replaceFocus, bool replaceHabit)
        {
            int n = 0;
            if (p.Kind == "markers")
            {
                var mine = MyMarksAll();
                if (!SelfTest)   // the self-test never writes into your data\backups
                    try { if (System.IO.File.Exists(MyMarksFile)) { var bk = System.IO.Path.Combine(root, "data", "backups"); System.IO.Directory.CreateDirectory(bk); System.IO.File.Copy(MyMarksFile, System.IO.Path.Combine(bk, "my-markers-before-import-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".json"), true); } } catch { }
                foreach (var kv in p.NewMaps) { mine[kv.Key] = kv.Value; n++; }
                foreach (var kv in p.AddPoints)
                {
                    var parts = kv.Key.Split('|'); var map = J.G(mine, parts[0]) as Dictionary<string, object>; if (map == null) continue;
                    var m = J.G(map, "m") as Dictionary<string, object>; if (m == null) { m = new Dictionary<string, object>(); map["m"] = m; }
                    m[parts[1]] = Arr(J.G(m, parts[1])).Concat(kv.Value).ToArray(); n += kv.Value.Count;
                }
                foreach (var kv in p.AddLines) { var map = J.G(mine, kv.Key) as Dictionary<string, object>; if (map == null) continue; map["L"] = Arr(J.G(map, "L")).Concat(kv.Value).ToArray(); n += kv.Value.Count; }
                if (p.AddNotes.Count > 0)
                {
                    var notes = J.G(mine, "_notes") as Dictionary<string, object>; if (notes == null) { notes = new Dictionary<string, object>(); mine["_notes"] = notes; }
                    foreach (var kv in p.AddNotes)
                    {
                        var d = J.G(notes, kv.Key) as Dictionary<string, object>; if (d == null) { d = new Dictionary<string, object>(); notes[kv.Key] = d; }
                        foreach (var ph in kv.Value) if (J.S(d, ph.Key).Trim() == "") { d[ph.Key] = ph.Value; n++; }
                    }
                }
                if (n > 0 && (!SelfTest || MapsPageMarksTest())) SaveMyMarksAll();
            }
            else if (p.Kind == "coaching")
            {
                if (p.Focus != "" && (p.MyFocus == "" || replaceFocus)) { cfg["focus_directive"] = p.Focus; n++; if (!SelfTest) try { WriteCfg(); } catch { } }
                if (p.Habit != "" && (p.MyHabit == "" || replaceHabit))
                {
                    var d = LoadDrillsAt(); d["active"] = new Dictionary<string, object> { { "t", p.Habit }, { "since", UnixNow() } }; d["log"] = new object[0]; n++;
                    if (!SelfTest || drillsPathTest != null) try { WriteJsonFile(drillsPathTest ?? DrillsPath, d, false, true); } catch (Exception ex) { HookError("drills.json import", ex); }
                }
            }
            return n;
        }
        Dictionary<string, object> LoadDrillsAt()
        {
            string path = drillsPathTest ?? DrillsPath;
            if (SelfTest && drillsPathTest == null) return new Dictionary<string, object>();
            try { return System.IO.File.Exists(path) ? (ReadJson(path) ?? new Dictionary<string, object>()) : new Dictionary<string, object>(); } catch { return new Dictionary<string, object>(); }
        }

        void ImportBundle()
        {
            if (SelfTest) return;   // no file dialogs during --selftest
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Open a Timestream bundle (a file you were given or saved)", Filter = "Timestream bundle (*.json)|*.json", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            if (dlg.ShowDialog(this) != true) return;
            string text, why;
            try { var fi = new System.IO.FileInfo(dlg.FileName); if (fi.Length > BundleMaxBytes) { Notice("Not imported", "The file is bigger than 2 MB: not a Timestream bundle.", "OK", null); return; } text = System.IO.File.ReadAllText(dlg.FileName); }
            catch (Exception ex) { Notice("Not imported", ex.Message, "OK", null); return; }
            var p = PlanBundle(text, out why);
            if (p == null) { Notice("Not imported", why + " Nothing was changed.", "OK", null); return; }
            StackPanel sp; var w = MakeDialog(this, "Import preview", System.IO.Path.GetFileName(dlg.FileName) + (p.Made != "" ? " · made " + p.Made : "") + " · nothing changes until you press MERGE", 620, out sp);
            Action<string, Brush0> line = (t, br) => { var tb = U.T(t, 13, br == Brush0.Dim ? P.Dim : br == Brush0.Green ? P.Green : P.Text); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 0, 0, 4); sp.Children.Add(tb); };
            CheckBox rf = null, rh = null;
            if (p.Kind == "snapshot")
            {
                var s = p.Snapshot;
                line("A snapshot of someone's own numbers (shown only; nothing is saved).", Brush0.Dim);
                if (J.S(s, "rank") != "") line("Rank: " + ClipText(J.S(s, "rank"), 40), Brush0.Text);
                var ie = J.G(s, "impact"); if (!double.IsNaN(J.N(ie, "avg"))) line("Impact: average " + J.N(ie, "avg") + " over " + J.N(ie, "n") + " games (wins " + J.N(ie, "win") + ", losses " + J.N(ie, "loss") + ")", Brush0.Text);
                foreach (var h in J.A(s, "ledgerHeroes").Take(8)) { var hh = Get(J.S(h, "h")); line((hh != null ? hh.Name : "?") + ": " + J.N(h, "g") + " games, " + J.N(h, "wr") + "% won" + (double.IsNaN(J.N(h, "ie")) ? "" : ", Impact " + J.N(h, "ie")), Brush0.Text); }
                foreach (var d in J.A(s, "deaths").Take(3)) line("Dies most: " + MomentLabel(J.S(d, "k")).Replace("Death: ", "") + " (" + J.N(d, "pct") + "%)", Brush0.Text);
            }
            else if (p.Kind == "markers")
            {
                line(p.NewMaps.Count + " map(s) you have no markers for: " + (p.NewMaps.Count == 0 ? "none" : string.Join(", ", p.NewMaps.Keys.Take(8))), Brush0.Text);
                line(p.AddPoints.Values.Sum(l => l.Count) + " marker(s) and " + p.AddLines.Values.Sum(l => l.Count) + " line(s) added to maps you already marked (yours stay as they are)", Brush0.Text);
                line(p.AddNotes.Values.Sum(d => d.Count) + " route note(s) where yours is empty", Brush0.Text);
            }
            else
            {
                if (p.Focus != "") { line("Pinned focus: " + p.Focus, Brush0.Text); if (p.MyFocus != "") { rf = new CheckBox { Content = "Use it instead of mine (\"" + ClipText(p.MyFocus, 60) + "\")", Foreground = P.Text, Margin = new Thickness(0, 0, 0, 6) }; sp.Children.Add(rf); } }
                if (p.Habit != "") { line("One-game habit: " + p.Habit, Brush0.Text); if (p.MyHabit != "") { rh = new CheckBox { Content = "Use it instead of mine (\"" + ClipText(p.MyHabit, 60) + "\")", Foreground = P.Text, Margin = new Thickness(0, 0, 0, 6) }; sp.Children.Add(rh); } }
                if (p.Focus + p.Habit == "") line("Nothing new: the same cues as yours.", Brush0.Dim);
            }
            if (p.Dropped > 0) line(p.Dropped + " broken or unsafe entr" + (p.Dropped == 1 ? "y was" : "ies were") + " left out.", Brush0.Dim);
            var acts = U.Row(); acts.Margin = new Thickness(-5, 8, 0, 0);
            if (p.Kind != "snapshot" && p.Changes > 0)
                acts.Children.Add(U.Button("MERGE", () =>
                {
                    int n = ApplyBundle(p, rf != null && rf.IsChecked == true, rh != null && rh.IsChecked == true); w.Close();
                    Notice("Imported", n + " item(s) added." + (p.Kind == "markers" ? " Your earlier markers were copied to data\\backups first." : ""), "OK", null);
                    if (p.Kind == "markers") ReloadMyMarks(); Show(page);
                }, true));
            acts.Children.Add(U.Button(p.Kind == "snapshot" || p.Changes == 0 ? "CLOSE" : "CANCEL", () => w.Close()));
            sp.Children.Add(acts);
            w.ShowDialog();
        }
        enum Brush0 { Text, Dim, Green }
    }
}
