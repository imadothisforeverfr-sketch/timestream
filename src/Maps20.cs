// Timestream 2.0: self-mapping 2D map layer (user GO 2026-12-18). Local only; ImpactEngine, RankedImpact and subroles.json untouched.
// Resolve order for a map (docs/MAP_LAYOUT_PACKS.md):
//   1. assets\maps\<map-slug>.json      a map-layout.v1 pack (yours, or one you were given; licensed, all coordinates 0..1)
//   2. assets\maps\<map-slug>.svg/.png  a blueprint (svg: polylines / lines / circles become lanes and points; png: a picture)
//   3. map-markers.json + my-markers.json  Timestream's own hand-placed lanes and points (percent of the layout picture)
//   4. data\maps2d picture                 this PC's own download (never in the release zip), shown as is
//   5. a schematic generated from the map's mode (Domination / Convoy / Convergence), so an unmapped map still reads as a map
// Coordinates have a space: "picture" (the layout picture's 0..1, what map-markers.json / my-markers.json / old pins use),
// "minimap" (a collector's minimap / frame crop, 0..1) or the active layout's own id. A point is drawn only when it can be projected
// into the active layout (same space, or a pack's calibration); otherwise it's counted, never guessed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal const string MapPackSchema = "map-layout.v1";
        internal static readonly string[] PackLicenses = { "original", "cc0", "cc-by", "cc-by-sa" };
        internal static string mapPacksTest;   // self-test: a temp folder
        internal static string MapPacksDir { get { return mapPacksTest ?? Path.Combine(U.Root, "assets", "maps"); } }

        internal static string MapModeOf(string name)
        {
            string slug = MapSlug(name); if (slug == "") return "";
            try { foreach (var m in J.A(D_, "maps")) if (MapSlug(J.S(m, "n")) == slug && J.S(m, "mode") != "") return J.S(m, "mode"); } catch { }
            try { var k = OwnMarks().Keys.FirstOrDefault(x => x.StartsWith(slug + "-")); if (k != null) { string md = k.Substring(slug.Length + 1); return char.ToUpperInvariant(md[0]) + md.Substring(1); } } catch { }
            return "";
        }
        internal static object D_;   // the loaded data.json (set where D is set; static so the resolver stays static)

        static bool Num01(object o, out double v)
        {
            v = double.NaN; if (o == null || o is string || o is bool) return false;
            try { v = Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return false; }
            return !double.IsNaN(v) && v >= 0 && v <= 1;
        }
        static double[] NumArr(object o, int n)
        {
            var a = o as object[]; if (a == null || a.Length != n) return null;
            var r = new double[n];
            for (int i = 0; i < n; i++) { if (a[i] == null || a[i] is string || a[i] is bool) return null; try { r[i] = Convert.ToDouble(a[i], CultureInfo.InvariantCulture); } catch { return null; } if (double.IsNaN(r[i]) || double.IsInfinity(r[i])) return null; }
            return r;
        }

        // ---- 1. a map-layout.v1 pack; L == null and Why set when it's refused
        internal class PackResult { public MapLayout L; public string Why = ""; }
        internal static PackResult ReadMapPack(string json, string slug)
        {
            var r = new PackResult(); Dictionary<string, object> o;
            try { o = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.DeserializeObject(json) as Dictionary<string, object>; } catch (Exception ex) { r.Why = "not JSON: " + ex.Message; return r; }
            if (o == null) { r.Why = "not a JSON object"; return r; }
            if (J.S(o, "schema") != MapPackSchema) { r.Why = "schema must be \"" + MapPackSchema + "\""; return r; }
            if (!PackLicenses.Contains(J.S(o, "license"))) { r.Why = "license must be one of " + string.Join(", ", PackLicenses) + " (no ripped layouts)"; return r; }
            var L = new MapLayout { Slug = slug, Name = J.S(o, "map") != "" ? J.S(o, "map") : slug, Source = "pack", Space = "pack:" + slug };
            double a = J.N(o, "aspect"); if (!double.IsNaN(a)) { if (a < 0.2 || a > 3) { r.Why = "aspect must be between 0.2 and 3 (height / width)"; return r; } L.Aspect = a; }
            foreach (var ln in J.A(o, "lanes"))
            {
                var pts = J.A(ln, "points"); if (pts.Length < 2) { r.Why = "each lane needs 2 or more points"; return r; }
                var flat = new List<double>();
                foreach (var p in pts) { var xy = p as object[]; double x, y; if (xy == null || xy.Length != 2 || !Num01(xy[0], out x) || !Num01(xy[1], out y)) { r.Why = "lane points must be [x, y] between 0 and 1"; return r; } flat.Add(x); flat.Add(y); }
                L.Lines.Add(flat.ToArray()); L.LineKinds.Add(LaneKind(J.S(ln, "kind")));
            }
            foreach (var p in J.A(o, "points"))
            {
                double x, y; if (!Num01(J.G(p, "x"), out x) || !Num01(J.G(p, "y"), out y)) { r.Why = "points need x and y between 0 and 1"; return r; }
                L.Points.Add(Tuple.Create(PointLabel(J.S(p, "kind"), J.S(p, "label")), x, y));
            }
            if (L.Lines.Count + L.Points.Count == 0) { r.Why = "a pack needs lanes or points"; return r; }
            var cal = J.G(o, "calibration");
            if (cal != null)
            {
                if (J.G(cal, "picture") != null) { L.FromPicture = NumArr(J.G(cal, "picture"), 4); if (L.FromPicture == null) { r.Why = "calibration.picture must be [scaleX, scaleY, offsetX, offsetY]"; return r; } }
                if (J.G(cal, "minimap") != null)
                {
                    var mm = NumArr(J.G(cal, "minimap"), 4);
                    if (mm == null || mm.Any(v => v < 0 || v > 1) || mm[2] <= mm[0] || mm[3] <= mm[1]) { r.Why = "calibration.minimap must be [x0, y0, x1, y1] between 0 and 1"; return r; }
                    L.Minimap = mm;
                }
            }
            r.L = L; return r;
        }
        static string LaneKind(string k)
        {
            switch ((k ?? "").ToLowerInvariant()) { case "main": case "m": return "m"; case "flank": case "f": return "f"; case "route": case "payload": case "o": return "o"; case "spawn-blue": case "b": return "b"; case "spawn-red": case "r": return "r"; default: return "f"; }
        }
        static string PointLabel(string kind, string label)
        {
            if (!string.IsNullOrEmpty(label)) return label.Length > 2 ? label.Substring(0, 2) : label;
            switch ((kind ?? "").ToLowerInvariant()) { case "objective": return "C"; case "checkpoint": return "K"; case "spawn-blue": return "B"; case "spawn-red": return "R"; case "health": return "H"; case "choke": return "ch"; case "highground": return "hg"; default: return "•"; }
        }

        // ---- 2. an svg blueprint: viewBox-normalized polylines / polygons / lines (lanes) and circles (points); data-kind names them
        internal static MapLayout SvgBlueprint(string svg, string slug)
        {
            var doc = new System.Xml.XmlDocument { XmlResolver = null };
            var set = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using (var rd = System.Xml.XmlReader.Create(new StringReader(svg), set)) doc.Load(rd);
            var root = doc.DocumentElement; if (root == null || root.LocalName != "svg") return null;
            double vx = 0, vy = 0, vw = double.NaN, vh = double.NaN;
            var vb = (root.GetAttribute("viewBox") ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            Func<string, double> pd = t => { double d; return double.TryParse((t ?? "").Replace("px", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN; };
            if (vb.Length == 4) { vx = pd(vb[0]); vy = pd(vb[1]); vw = pd(vb[2]); vh = pd(vb[3]); }
            if (double.IsNaN(vw) || double.IsNaN(vh)) { vw = pd(root.GetAttribute("width")); vh = pd(root.GetAttribute("height")); }
            if (double.IsNaN(vw) || double.IsNaN(vh) || vw <= 0 || vh <= 0) return null;
            var L = new MapLayout { Slug = slug, Name = slug, Source = "blueprint", Space = "blueprint:" + slug, Aspect = Math.Max(0.2, Math.Min(3, vh / vw)) };
            Func<double, double> nx = x => Math.Max(0, Math.Min(1, (x - vx) / vw)); Func<double, double> ny = y => Math.Max(0, Math.Min(1, (y - vy) / vh));
            foreach (System.Xml.XmlElement e in root.GetElementsByTagName("*"))
            {
                string kind = e.GetAttribute("data-kind");
                if (e.LocalName == "polyline" || e.LocalName == "polygon")
                {
                    var ns = (e.GetAttribute("points") ?? "").Split(new[] { ' ', ',', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(pd).ToList();
                    if (ns.Count < 4 || ns.Count % 2 != 0 || ns.Any(double.IsNaN)) continue;
                    var flat = new List<double>(); for (int i = 0; i < ns.Count; i += 2) { flat.Add(nx(ns[i])); flat.Add(ny(ns[i + 1])); }
                    if (e.LocalName == "polygon") { flat.Add(flat[0]); flat.Add(flat[1]); }
                    L.Lines.Add(flat.ToArray()); L.LineKinds.Add(LaneKind(kind));
                }
                else if (e.LocalName == "line")
                {
                    double x1 = pd(e.GetAttribute("x1")), y1 = pd(e.GetAttribute("y1")), x2 = pd(e.GetAttribute("x2")), y2 = pd(e.GetAttribute("y2"));
                    if (new[] { x1, y1, x2, y2 }.Any(double.IsNaN)) continue;
                    L.Lines.Add(new[] { nx(x1), ny(y1), nx(x2), ny(y2) }); L.LineKinds.Add(LaneKind(kind));
                }
                else if (e.LocalName == "circle")
                {
                    double cx = pd(e.GetAttribute("cx")), cy = pd(e.GetAttribute("cy")); if (double.IsNaN(cx) || double.IsNaN(cy)) continue;
                    L.Points.Add(Tuple.Create(PointLabel(kind, e.GetAttribute("data-label")), nx(cx), ny(cy)));
                }
            }
            return L.Lines.Count + L.Points.Count > 0 ? L : null;
        }

        // ---- 5. the schematic generator: lanes and objectives from the map's mode, shaped a little by its name (stable per map)
        internal static MapLayout SchematicLayout(string name, string mode)
        {
            string slug = MapSlug(name);
            var L = new MapLayout { Slug = slug, Name = name ?? "", Source = "schematic", Space = "schematic:" + (slug == "" ? "none" : slug), Aspect = 0.62, Mode = mode ?? "" };
            int h = 17; foreach (char c in slug) h = unchecked(h * 31 + c);
            double j = ((h & 0xFF) / 255.0 - 0.5) * 0.12, k = (((h >> 8) & 0xFF) / 255.0 - 0.5) * 0.10;   // small, stable bends
            Action<string, double[]> lane = (kind, pts) => { L.Lines.Add(pts.Select(v => Math.Max(0.02, Math.Min(0.98, v))).ToArray()); L.LineKinds.Add(kind); };
            string md = (mode ?? "").ToLowerInvariant();
            if (md == "convoy")
            {
                lane("o", new[] { 0.08, 0.80, 0.25 + j, 0.72, 0.40, 0.55 + k, 0.60 - j, 0.45, 0.75, 0.30 - k, 0.92, 0.20 });
                lane("f", new[] { 0.20, 0.55 + k, 0.35, 0.35, 0.55 + j, 0.28 });
                lane("f", new[] { 0.35, 0.88, 0.60, 0.75 - k, 0.80, 0.50 });
                L.Points.Add(Tuple.Create("B", 0.06, 0.86)); L.Points.Add(Tuple.Create("R", 0.94, 0.14));
                L.Points.Add(Tuple.Create("K", 0.40, 0.55 + k)); L.Points.Add(Tuple.Create("K", 0.75, 0.30 - k));
            }
            else if (md == "convergence")
            {
                lane("m", new[] { 0.10, 0.85, 0.22 + j, 0.70, 0.35, 0.62 });
                lane("o", new[] { 0.35, 0.62, 0.55 - j, 0.45 + k, 0.72, 0.32, 0.90, 0.18 });
                lane("f", new[] { 0.12, 0.60, 0.25, 0.40 + k, 0.50, 0.30 });
                lane("f", new[] { 0.45, 0.85, 0.65, 0.70, 0.80, 0.45 - k });
                L.Points.Add(Tuple.Create("B", 0.08, 0.88)); L.Points.Add(Tuple.Create("R", 0.92, 0.12));
                L.Points.Add(Tuple.Create("C", 0.35, 0.62)); L.Points.Add(Tuple.Create("K", 0.72, 0.32));
            }
            else
            {   // Domination (and unknown modes): one central point, spawns at both ends, two flanks
                lane("m", new[] { 0.50, 0.92, 0.50 + j, 0.70, 0.50, 0.50 });
                lane("m", new[] { 0.50, 0.08, 0.50 - j, 0.30, 0.50, 0.50 });
                lane("f", new[] { 0.40, 0.15, 0.22 + k, 0.35, 0.18, 0.50, 0.22 + k, 0.65, 0.40, 0.85 });
                lane("f", new[] { 0.60, 0.15, 0.78 - k, 0.35, 0.82, 0.50, 0.78 - k, 0.65, 0.60, 0.85 });
                L.Points.Add(Tuple.Create("C", 0.50, 0.50)); L.Points.Add(Tuple.Create("B", 0.50, 0.95)); L.Points.Add(Tuple.Create("R", 0.50, 0.05));
            }
            return L;
        }

        // ---- projection into the active layout; null = can't place it there (counted, never guessed)
        internal static double[] ProjectTo(MapLayout L, double x, double y, string space)
        {
            if (L == null || double.IsNaN(x) || double.IsNaN(y)) return null;
            space = string.IsNullOrEmpty(space) ? "picture" : space;
            double[] p = null;
            if (space == L.Space) p = new[] { x, y };
            else if (space == "picture" && L.FromPicture != null) p = new[] { x * L.FromPicture[0] + L.FromPicture[2], y * L.FromPicture[1] + L.FromPicture[3] };
            else if (space == "minimap" && L.Minimap != null) p = new[] { L.Minimap[0] + x * (L.Minimap[2] - L.Minimap[0]), L.Minimap[1] + y * (L.Minimap[3] - L.Minimap[1]) };
            if (p == null || p[0] < 0 || p[0] > 1 || p[1] < 0 || p[1] > 1) return null;
            return p;
        }

        // the whole resolver (order at the top of this file); never throws
        internal static MapLayout ResolveMapLayout(string mapName)
        {
            try { return ResolveMapLayoutCore(mapName); }
            catch { var s = SchematicLayout(mapName, ""); s.Note = "the map's layout couldn't be read, so a schematic stands in"; return s; }
        }
        static MapLayout ResolveMapLayoutCore(string mapName)
        {
            if (string.IsNullOrEmpty(mapName)) { var none = SchematicLayout("", ""); none.Source = "none"; none.Space = "picture"; none.Lines.Clear(); none.LineKinds.Clear(); none.Points.Clear(); return none; }
            string slug = MapSlug(mapName), dir = MapPacksDir, why = "";
            if (Directory.Exists(dir))
            {
                string pj = Path.Combine(dir, slug + ".json");
                if (File.Exists(pj))
                {
                    var pr = ReadMapPack(File.ReadAllText(pj), slug);
                    if (pr.L != null) { pr.L.Name = mapName; if (pr.L.FromPicture != null && pr.L.FromPicture.SequenceEqual(new[] { 1.0, 1, 0, 0 })) { try { pr.L.Picture = Map2D(mapName); } catch { } }   /* drawn on this PC's own picture, when it has one */ return WithMyPins(pr.L, slug); }
                    why = slug + ".json was skipped: " + pr.Why;
                }
                string sv = Path.Combine(dir, slug + ".svg");
                if (File.Exists(sv))
                {
                    MapLayout b = null; try { b = SvgBlueprint(File.ReadAllText(sv), slug); } catch { b = null; }
                    if (b != null) { b.Name = mapName; b.Note = why; return b; }
                    why = (why != "" ? why + "; " : "") + slug + ".svg has no lanes or points it can read";
                }
                foreach (var ext in new[] { ".png", ".jpg" })
                {
                    string pf = Path.Combine(dir, slug + ext);
                    if (File.Exists(pf)) return new MapLayout { Slug = slug, Name = mapName, Source = "blueprint", Space = "blueprint:" + slug, Picture = pf, Aspect = 0.62, Note = why };
                }
            }
            // 3 + 4: Timestream's own markers and this PC's picture share the picture space
            var L = new MapLayout { Name = mapName, Slug = slug, Space = "picture", Note = why };
            Func<Dictionary<string, object>, object> find = d => { if (d == null) return null; var k = d.Keys.FirstOrDefault(x => x == slug || x.StartsWith(slug + "-")); return k != null ? d[k] : null; };
            var own = find(OwnMarks()); var mine = find(MyMarks());
            foreach (var e in new[] { own, mine })
            {
                if (e == null) continue;
                double a = J.N(e, "a"); if (!double.IsNaN(a) && a > 0.2 && a < 3) L.Aspect = a;
                foreach (var ln in J.A(e, "L"))
                {
                    var arr = ln as object[]; if (arr == null || arr.Length < 5) continue;
                    var pts = arr.Skip(1).Select(x => { try { return Convert.ToDouble(x, CultureInfo.InvariantCulture) / 100.0; } catch { return double.NaN; } }).ToArray();
                    if (pts.Any(double.IsNaN) || pts.Length % 2 != 0) continue;
                    L.Lines.Add(pts.Select(v => Math.Max(0, Math.Min(1, v))).ToArray()); L.LineKinds.Add(Convert.ToString(arr[0]));
                }
                AddPicturePoints(L, e, null);
            }
            string pic = null; try { pic = Map2D(mapName); } catch { pic = null; }
            if (L.Lines.Count + L.Points.Count > 0) { L.Picture = pic; L.Source = mine != null ? "markers+yours" : "markers"; return L; }
            if (pic != null) { L.Picture = pic; L.Source = "picture"; return L; }
            var sch = SchematicLayout(mapName, MapModeOf(mapName)); sch.Note = why; return sch;
        }
        // your my-markers.json pins (picture space) projected onto a pack, when its calibration allows
        static MapLayout WithMyPins(MapLayout L, string slug)
        {
            var d = MyMarks(); var k = d.Keys.FirstOrDefault(x => x == slug || x.StartsWith(slug + "-"));
            if (k != null) AddPicturePoints(L, d[k], L);
            return L;
        }
        static void AddPicturePoints(MapLayout L, object entry, MapLayout projectInto)
        {
            var md = J.G(entry, "m") as IDictionary<string, object>; if (md == null) return;
            foreach (var kv in md)
            {
                var list = kv.Value as object[]; if (list == null) continue;
                foreach (var it in list)
                {
                    var xy = it as object[]; if (xy == null || xy.Length < 2) continue;
                    double x, y; try { x = Convert.ToDouble(xy[0], CultureInfo.InvariantCulture) / 100.0; y = Convert.ToDouble(xy[1], CultureInfo.InvariantCulture) / 100.0; } catch { continue; }
                    if (projectInto == null) { if (x >= 0 && x <= 1 && y >= 0 && y <= 1) L.Points.Add(Tuple.Create(kv.Key, x, y)); continue; }
                    var p = ProjectTo(projectInto, x, y, "picture");
                    if (p != null) L.Points.Add(Tuple.Create(kv.Key, p[0], p[1])); else L.Unplaced++;
                }
            }
        }

        // ------------------------------------------------------------ self-tests (self-mapping layer)
        void Maps20SelfTests(Action<string, Action> step)
        {
            step("2.0 map layer: packs load and are checked, svg blueprints, schematic per mode, calibration projects pins, fresh install safe", () =>
            {
                D_ = D;
                string dir = Path.Combine(Path.GetTempPath(), "timestream-selftest-maps-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                var keep = mapPacksTest;
                try
                {
                    // fresh install: no assets\maps at all → never throws; unknown map → schematic with lanes
                    mapPacksTest = Path.Combine(dir, "missing");
                    var sc = ResolveMapLayout("Nowhere Land 9");
                    if (sc.Source != "schematic" || sc.Lines.Count < 3 || sc.Points.Count < 2) throw new Exception("schematic fallback: " + sc.Source + " " + sc.Lines.Count);
                    foreach (var md in new[] { "Domination", "Convoy", "Convergence", "" })
                    {
                        var a = SchematicLayout("Test Map", md); var b = SchematicLayout("Test Map", md);
                        if (a.Lines.Count < 3 || a.Lines.Any(l => l.Any(v => v < 0 || v > 1)) || a.Points.Any(q => q.Item2 < 0 || q.Item2 > 1 || q.Item3 < 0 || q.Item3 > 1)) throw new Exception("schematic " + md + " not normalized");
                        if (string.Join(",", a.Lines.SelectMany(l => l)) != string.Join(",", b.Lines.SelectMany(l => l))) throw new Exception("schematic " + md + " isn't stable");
                    }
                    if (SchematicLayout("x", "Convoy").Points.Count(q => q.Item1 == "K") != 2) throw new Exception("convoy schematic has no checkpoints");
                    var none = ResolveMapLayout(""); if (none.Source != "none" || none.Lines.Count + none.Points.Count != 0) throw new Exception("no map");
                    // a custom pack wins over everything else, with calibration
                    Directory.CreateDirectory(dir); mapPacksTest = dir;
                    string pack = "{\"schema\":\"map-layout.v1\",\"map\":\"Test Harbor\",\"license\":\"original\",\"aspect\":0.5,"
                        + "\"lanes\":[{\"kind\":\"main\",\"points\":[[0.1,0.5],[0.5,0.5],[0.9,0.5]]},{\"kind\":\"flank\",\"points\":[[0.2,0.2],[0.8,0.2]]}],"
                        + "\"points\":[{\"kind\":\"objective\",\"x\":0.5,\"y\":0.5}],"
                        + "\"calibration\":{\"picture\":[0.5,0.5,0.25,0.25],\"minimap\":[0.1,0.1,0.9,0.9]}}";
                    File.WriteAllText(Path.Combine(dir, "test-harbor.json"), pack);
                    var L = ResolveMapLayout("Test Harbor");
                    if (L.Source != "pack" || L.Lines.Count != 2 || L.LineKinds[0] != "m" || L.Points.Count != 1 || L.Points[0].Item1 != "C" || Math.Abs(L.Aspect - 0.5) > 1e-9) throw new Exception("pack not loaded: " + L.Source + " " + L.Note);
                    var p1 = ProjectTo(L, 0.5, 0.5, "picture"); if (p1 == null || Math.Abs(p1[0] - 0.5) > 1e-9) throw new Exception("picture calibration");
                    var p2 = ProjectTo(L, 1, 0, "minimap"); if (p2 == null || Math.Abs(p2[0] - 0.9) > 1e-9 || Math.Abs(p2[1] - 0.1) > 1e-9) throw new Exception("minimap calibration");
                    if (ProjectTo(L, 0.3, 0.3, "schematic:other") != null) throw new Exception("a point from another space was guessed");
                    if (ProjectTo(SchematicLayout("y", ""), 0.3, 0.3, "picture") != null) throw new Exception("a picture pin was placed on a schematic");
                    // refused packs fall back, with the reason in the note
                    foreach (var bad in new[] { pack.Replace("\"original\"", "\"ripped\""), pack.Replace("[0.9,0.5]", "[1.9,0.5]"), pack.Replace("map-layout.v1", "map-layout.v0"), "{not json" })
                    {
                        File.WriteAllText(Path.Combine(dir, "test-harbor.json"), bad);
                        var lb = ResolveMapLayout("Test Harbor"); if (lb.Source == "pack" || !lb.Note.Contains("skipped")) throw new Exception("a bad pack loaded: " + bad.Substring(0, 30));
                    }
                    File.Delete(Path.Combine(dir, "test-harbor.json"));
                    // an svg blueprint: polylines → lanes, circles → points, viewBox-normalized; no DTD / external entities
                    File.WriteAllText(Path.Combine(dir, "test-harbor.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 200 100\"><polyline data-kind=\"main\" points=\"20,50 100,50 180,50\"/><line x1=\"0\" y1=\"0\" x2=\"200\" y2=\"100\"/><circle data-kind=\"objective\" cx=\"100\" cy=\"50\" r=\"5\"/></svg>");
                    var sv = ResolveMapLayout("Test Harbor");
                    if (sv.Source != "blueprint" || sv.Lines.Count != 2 || Math.Abs(sv.Lines[0][0] - 0.1) > 1e-9 || sv.Points.Count != 1 || Math.Abs(sv.Aspect - 0.5) > 1e-9) throw new Exception("svg blueprint: " + sv.Source);
                    File.WriteAllText(Path.Combine(dir, "test-harbor.svg"), "<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><svg viewBox=\"0 0 10 10\"><circle cx=\"&x;\" cy=\"1\"/></svg>");
                    var sx = ResolveMapLayout("Test Harbor"); if (sx.Source == "blueprint") throw new Exception("an svg with a DTD was read");
                    // the map replay draws a pack and puts a collector minimap position through calibration
                    File.Delete(Path.Combine(dir, "test-harbor.svg")); File.WriteAllText(Path.Combine(dir, "test-harbor.json"), pack);
                    var rec = new LocalTimelineRecord { Map = "Test Harbor" };
                    rec.Events.Add(new TimelineEvent { At = 30, Type = "death", X = 0.5, Y = 0.5, Space = "minimap" });
                    rec.Events.Add(new TimelineEvent { At = 60, Type = "clip", X = 0.5, Y = 0.5, Space = "blueprint:elsewhere" });
                    var el = MapReplay("maptest", rec);
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var fe = all(el).OfType<System.Windows.FrameworkElement>().ToList();
                    if (fe.Count(x => Equals(x.Tag, "coach:map2d:lane")) != 2 || fe.Count(x => x.Tag is string && ((string)x.Tag).StartsWith("coach:map2d:dot:")) != 1) throw new Exception("pack map replay: lanes / dots");
                    var txt = string.Join(" ", all(el).OfType<System.Windows.Controls.TextBlock>().Select(x => x.Text));
                    if (!txt.Contains("another map space") || !txt.Contains("map pack")) throw new Exception("pack notes: " + txt);
                }
                finally { mapPacksTest = keep; try { Directory.Delete(dir, true); } catch { } }
                // the real install: every map in data.json resolves without throwing, all in 0..1
                foreach (var m in J.A(D, "maps"))
                {
                    var L = ResolveMapLayout(J.S(m, "n"));
                    if (L.Lines.Any(a => a.Any(v => v < 0 || v > 1)) || L.Points.Any(q => q.Item2 < 0 || q.Item2 > 1 || q.Item3 < 0 || q.Item3 > 1)) throw new Exception(J.S(m, "n") + ": not normalized");
                }
            });
        }
    }
}
