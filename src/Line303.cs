// Timestream 3.0.3, block C - the map picture under the replay viewer, which way everyone looks, and where the objective is.
// The pictures (data\maps2d) and the positions in a replay file share their orientation, so a line-up is three numbers: the world position
// (metres) of the picture's top-left corner and the picture's width in metres. Four pictures are lined up here, checked 2026-12-24 against
// two replays (walking lines pass through the doors, spawns are in the spawn rooms). Any other one the user lines up once, by dragging.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Path = System.IO.Path;

namespace RivalsCompanion
{
    // where a map picture lies in the world. Cx, Cy = the middle of the play seen when it was lined up: tells the rounds of a Domination map apart
    internal class Lay303
    {
        internal string Pic; internal double X, Y, W, Cx, Cy;
        internal static readonly Lay303[] Built = {
            new Lay303 { Pic = "heart-of-heaven-convergence", X = -216.2, Y = -231.9, W = 293.9, Cx = -13, Cy = -50 },
            new Lay303 { Pic = "celestial-codex-domination", X = -134.4, Y = -77.5, W = 266.7, Cx = -2, Cy = -11 },
            new Lay303 { Pic = "celestial-hand-domination", X = -147.8, Y = -7.6, W = 244.5, Cx = -28, Cy = 72 },
            new Lay303 { Pic = "celestial-vault-domination", X = -96.6, Y = 32.9, W = 238.0, Cx = 56, Cy = 141 } };
        internal static bool Fine(Lay303 l) { return l != null && new[] { l.X, l.Y, l.Cx, l.Cy }.All(v => Math.Abs(v) < 1e4) && l.W >= 20 && l.W <= 3000; }   // NaN fails every comparison
        // the line-up for this round: one of the map's own pictures; with several (Domination) the one whose play was near here. The user's own go first
        internal static Lay303 For(IEnumerable<Lay303> own, IList<string> pics, double cx, double cy)
        {
            foreach (var l in new[] { own ?? new Lay303[0], Built })
            {
                var hit = l.Where(q => Fine(q) && pics.Contains(q.Pic)).Select(q => new { q, D = Math.Sqrt((q.Cx - cx) * (q.Cx - cx) + (q.Cy - cy) * (q.Cy - cy)) }).Where(q => pics.Count == 1 || q.D < 40).OrderBy(q => q.D).FirstOrDefault();
                if (hit != null) return hit.q;
            }
            return null;
        }
        // the point of a Domination round isn't in the file. While it is contested both teams stand on it, so it is where that is true most often.
        // Checked where the file does have the spot (Heart of Heaven): 2 m off. s = one list per contested reading: { side, x, y }
        internal static double[] Point(IList<List<double[]>> s)
        {
            if (s.Count < 6) return null; var ps = s.SelectMany(q => q).ToList(); if (ps.Count < 12) return null; const double R2 = 81;
            Func<int, double> mid = k => { var v = ps.Select(q => q[k]).OrderBy(q => q).ToList(); return v[v.Count / 2]; }; double mx = mid(1), my = mid(2); int best = 0; double sx = 0, sy = 0; int n = 0;
            for (double x = mx - 40; x <= mx + 40; x++) for (double y = my - 40; y <= my + 40; y++)
            {
                int c = 0; foreach (var q in s) { bool a = false, b = false; foreach (var p in q) if ((p[1] - x) * (p[1] - x) + (p[2] - y) * (p[2] - y) <= R2) { if (p[0] > 0) a = true; else b = true; } if (a && b) c++; }
                if (c > best) { best = c; sx = sy = n = 0; } if (c == best && c > 0) { sx += x; sy += y; n++; }
            }
            return best < 0.6 * s.Count ? null : new[] { Math.Round(sx / n, 1), Math.Round(sy / n, 1) };
        }
    }

    public partial class MainWindow
    {
        internal string layTest303; string LayPath303 { get { return layTest303 ?? Path.Combine(root, "data", "map-lineup.json"); } }
        List<Lay303> layOwn303;
        List<Lay303> OwnLays303()
        {
            if (layOwn303 != null) return layOwn303; var l = new List<Lay303>();
            try { if (File.Exists(LayPath303)) { var f = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(LayPath303)) as Dictionary<string, object>; if (f != null) foreach (var k in f) { var q = new Lay303 { Pic = k.Key, X = J.N(k.Value, "x"), Y = J.N(k.Value, "y"), W = J.N(k.Value, "w"), Cx = J.N(k.Value, "cx"), Cy = J.N(k.Value, "cy") }; if (Lay303.Fine(q)) l.Add(q); } } }
            catch (Exception ex) { HookError("map line-up", ex); } return layOwn303 = l;
        }
        void SaveLay303(Lay303 q, bool drop = false)
        {
            var l = OwnLays303(); l.RemoveAll(x => x.Pic == q.Pic); if (!drop && Lay303.Fine(q)) l.Add(q); if (SelfTest && layTest303 == null) return;
            try { WriteJsonFile(LayPath303, l.ToDictionary(x => x.Pic, x => (object)new Dictionary<string, object> { { "x", Math.Round(x.X, 1) }, { "y", Math.Round(x.Y, 1) }, { "w", Math.Round(x.W, 1) }, { "cx", Math.Round(x.Cx, 1) }, { "cy", Math.Round(x.Cy, 1) } }), false); } catch (Exception ex) { HookError("map line-up", ex); }
        }
        // the pictures a map can show: { file name without ending, name to read }. A Domination map has one for each round
        static List<string[]> LayPics303(string map)
        {
            string[] rounds; CombinedMaps.TryGetValue(MapSlug(map), out rounds); return (rounds ?? new[] { map }).Select(n => new { n, f = Map2D(n) }).Where(x => x.f != null).Select(x => new[] { Path.GetFileNameWithoutExtension(x.f), rounds == null ? MapName(x.n) : x.n }).ToList();
        }
        // the picture placed with the same function that places the players, so it turns with them when the map lies on its side
        static bool PlaceLay303(Image im, Lay303 l, Func<double[], Point> fit)
        {
            var b = l == null || fit == null ? null : U.Bmp("maps2d/" + l.Pic + ".webp", 1600); if (b == null) { im.Visibility = Visibility.Collapsed; return false; }
            double w = b.PixelWidth, h = b.PixelHeight; if (im.Source != b) { im.Source = b; im.Width = w; im.Height = h; im.Stretch = Stretch.Fill; }
            var o = fit(new[] { l.X, l.Y }); var x = fit(new[] { l.X + l.W, l.Y }); var y = fit(new[] { l.X, l.Y + l.W * h / w });
            im.RenderTransform = new MatrixTransform((x.X - o.X) / w, (x.Y - o.Y) / w, (y.X - o.X) / h, (y.Y - o.Y) / h, o.X, o.Y); im.Visibility = Visibility.Visible; return true;
        }
        // canvas pixels back into metres (a move, not a place)
        static double[] Back303(Func<double[], Point> fit, double dx, double dy)
        {
            var o = fit(new[] { 0.0, 0 }); var a = fit(new[] { 1.0, 0 }) - o; var b = fit(new[] { 0.0, 1 }) - o; return new[] { (dx * a.X + dy * a.Y) / a.LengthSquared, (dx * b.X + dy * b.Y) / b.LengthSquared };
        }

        // ------------------------------------------------------------ self-test
        void Line303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            step("block C map line-up: the right picture per round, saved and read back, damaged files give nothing", () =>
            {
                var pics = new List<string> { "celestial-codex-domination", "celestial-hand-domination", "celestial-vault-domination" }; Func<double, double, string> pick = (x, y) => { var l = Lay303.For(null, pics, x, y); return l == null ? "" : l.Pic.Split('-')[1]; };
                eq("rounds", pick(-2, -11) + pick(-28, 72) + pick(56, 141) + pick(400, 400), "codexhandvault"); eq("one picture needs no place", Lay303.For(null, new[] { "heart-of-heaven-convergence" }, 80, 80) != null, true); eq("another map", Lay303.For(null, new[] { "x" }, 0, 0) == null, true);
                string kP = layTest303, f = Path.Combine(Path.GetTempPath(), "ts-lay-" + Guid.NewGuid().ToString("N") + ".json"); var kO = layOwn303; try
                {
                    layTest303 = f; layOwn303 = null; SaveLay303(new Lay303 { Pic = pics[0], X = 1, Y = 2, W = 100, Cx = -2, Cy = -11 }); layOwn303 = null; eq("yours first", Lay303.For(OwnLays303(), pics, -2, -11).W, 100); SaveLay303(new Lay303 { Pic = "bad", W = double.NaN }); eq("a bad one isn't kept", OwnLays303().Count, 1);
                    SaveLay303(new Lay303 { Pic = pics[0] }, true); layOwn303 = null; eq("dropped", OwnLays303().Count, 0); foreach (var bad in new[] { "", "[1]", "{\"a\":5,\"b\":{\"w\":\"x\"},\"c\":null}", "{" }) { File.WriteAllText(f, bad); layOwn303 = null; int e0 = OwnLays303().Count; eq("damaged", e0, 0); }
                }
                finally { layTest303 = kP; layOwn303 = kO; try { File.Delete(f); } catch { } }
                foreach (bool turn in new[] { false, true }) { Func<double[], Point> fit = p => turn ? new Point(5 + p[1] * 3, 7 - p[0] * 3) : new Point(5 + p[0] * 3, 7 + p[1] * 3); var q = fit(new[] { 10.0, 4 }) - fit(new[] { 0.0, 0 }); var b = Back303(fit, q.X, q.Y); eq("back", Math.Round(b[0], 6) + " " + Math.Round(b[1], 6), "10 4"); }
            });
            step("block C rank points: Ranked lists what the last ranked games won or lost, newest first", () =>
            {
                Func<double, double, object> m = (at, rd) => M206("t", 1797000000.0 + at, "rs", 3900.0, "rd", rd, "win", rd > 0);
                var w = LastPoints303(M206("rankGraph", new object[] { m(1, 30.4), m(3, -17.8), m(2, 0), m(4, 28.0) })) as Panel; if (w == null) throw new Exception("no line");
                eq("points", string.Join(" ", w.Children.OfType<TextBlock>().Where(x => x.Tag as string == "plan:lastpoint").Select(x => x.Text)), "+28 \u221218 +30"); eq("none without games", LastPoints303(M206("rankGraph", new object[0])) == null, true);
            });
            step("block C objective: the point is where both teams stand while it's contested", () =>
            {
                var rnd = new Random(12); var s = new List<List<double[]>>(); for (int i = 0; i < 12; i++) s.Add(Enumerable.Range(0, 8).Select(k => k < 4 ? new[] { k % 2, 20 + rnd.NextDouble() * 8 - 4, -10 + rnd.NextDouble() * 8 - 4 } : new[] { k % 2, rnd.NextDouble() * 90 - 30, rnd.NextDouble() * 90 - 50 }).ToList());
                var p = Lay303.Point(s); if (p == null || Math.Abs(p[0] - 20) > 6 || Math.Abs(p[1] + 10) > 6) throw new Exception(p == null ? "no point" : p[0] + "," + p[1]); eq("too little", Lay303.Point(s.Take(5).ToList()) == null, true);
                eq("one team only", Lay303.Point(s.Select(q => q.Where(x => x[0] > 0).ToList()).ToList()) == null, true);
            });
        }
    }
}
