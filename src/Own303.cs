// Timestream 3.0.3: our own match list. A scoreboard Timestream reads off the screen becomes one of your games by itself, in the same list as
// the collector's and the replay files' games (data\inbox-matches.json): no entry on any site needed.
//   Which row is you: the one you confirmed, or the one the game highlights (else the one with exactly your name), with nothing on it in doubt. No such row = no game.
//   Which game: the match ID in the corner of the screen (the player ID before it is dropped while reading), else the time of the reading.
//   Other players: hero and numbers only, like the collector's rows. Never a name.
// It also carries what you added to a game (tags, notes, marks, moments, hero fixes) along when the game gets its match ID as its id.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RivalsCompanion
{
    internal static class Own303
    {
        // how sure each number of your line is, by the app's own short keys; what isn't one of your numbers is left out
        static readonly string[][] SureKeys = { new[] { "k", "kills", "kills" }, new[] { "d", "deaths", "deaths" }, new[] { "a", "assists", "assists" }, new[] { "fh", "finalHits", "final hits", "final" }, new[] { "dmg", "damageDealt", "damage", "damage" }, new[] { "tk", "damageBlocked", "damage taken", "blocked" }, new[] { "heal", "healingGiven", "healing", "healing" }, new[] { "acc", "accuracy", "accuracy" } };
        internal static Dictionary<string, double> Sure(object fields)
        {
            var o = new Dictionary<string, double>(); foreach (var k in SureKeys) foreach (int n in new[] { 1, 0, 3 }) { if (n >= k.Length || o.ContainsKey(k[0])) continue; double v = J.N(fields, k[n]); if (v >= 0 && v <= 1) o[k[0]] = Math.Round(v, 2); }
            return o.Count == 0 ? null : o;
        }
        // the numbers worth a look, "deaths (62% sure)"; "" = none
        internal static string Doubt(object entry) { var cf = J.G(entry, "cf"); return cf == null ? "" : string.Join(", ", SureKeys.Where(k => J.N(cf, k[0]) < 0.75).Select(k => k[2] + " (" + Math.Round(J.N(cf, k[0]) * 100) + "% sure)")); }

        internal const string Source = "timestream-screen";
        static readonly Regex IdRx = new Regex(@"(\d{7})(1[789]\d{8})(\d{6,8})(\d{5})(\d{2})$");
        internal static double Unix(DateTime d) { return (d.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        // "UID: ... | 1234567_1797000000_1234567_11001_12" -> the match ID alone. Its second part is the time the match was made: with a time to
        // compare, it must be within a day before it, so a misread digit fails.
        internal static string MatchIdIn(string text, double now)
        {
            text = text ?? ""; int bar = text.LastIndexOf('|'); string d = Regex.Replace(bar >= 0 ? text.Substring(bar + 1) : text, @"\D", ""); if (d.Length > 32) d = d.Substring(d.Length - 32);
            var m = IdRx.Match(d); if (!m.Success) return ""; double made = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (!double.IsNaN(now) && (made > now + 600 || made < now - 86400)) return "";
            return string.Join("_", m.Groups.Cast<Group>().Skip(1).Select(g => g.Value));
        }
        internal static double Made(string mid) { var p = (mid ?? "").Split('_'); double v; return p.Length == 5 && double.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        // (map, mode) a match ID stands for, from data.json's list; "" for a number not in it
        internal static void FromId(string mid, object ids, out string map, out string mode)
        {
            map = mode = ""; var p = (mid ?? "").Split('_'); if (p.Length != 5 || p[3] != "11001" || p[2].Length != 7) return;
            foreach (var md in new[] { "Quick Play", "Competitive" }) { string n = J.S(J.G(ids, md), p[2].Substring(0, 4)); if (n != "") { map = n; mode = md; return; } }
        }
        // hero pick and loading before the clock starts, the same every match (the collector's numbers, from 116 past games)
        internal static double Before(string mode, string type) { return mode == "Competitive" ? 298 : type == "Domination" ? 162 : 95; }
        internal static double ClockIn(string text)
        {
            var m = Regex.Match((text ?? "").Replace('O', '0').Replace('o', '0'), @"(?<!\d)(?:(\d{1,2})\s*[:.]\s*)?(\d{1,2})\s*[:.]\s*([0-5]\d)(?!\d)"); if (!m.Success) return double.NaN;
            double s = (m.Groups[1].Success ? int.Parse(m.Groups[1].Value) * 3600 : 0) + int.Parse(m.Groups[2].Value) * 60 + int.Parse(m.Groups[3].Value); return s >= 60 && s <= 3600 ? s : double.NaN;
        }
        static string Only(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        internal static string MapIn(string text, IEnumerable<string> maps) { string u = Only(text); return maps.Where(m => Only(m).Length > 3 && u.Contains(Only(m))).OrderByDescending(m => m.Length).FirstOrDefault() ?? ""; }
        // Your own row: the lilac band across the middle of the board. null = none seen (or an older look), else a copy of the picture whose text in
        // that band is white on dark: gold has more green and red than blue, the lilac behind it far less. The hero pictures left of the name stay as they are.
        internal static Bitmap PlainOwnRow(Bitmap shot, out double y)
        {
            y = double.NaN; int W = shot.Width, H = shot.Height; double s = Math.Min(W / 1920.0, H / 1080.0); if (H < 400 || W < 600) return null; int xa = (int)(W / 2.0 - 380 * s), xb = (int)(W / 2.0 + 760 * s), a = -1, b = -1;
            var c = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(c)) g.DrawImage(shot, new Rectangle(0, 0, W, H), 0, 0, W, H, GraphicsUnit.Pixel);
            var d = c.LockBits(new Rectangle(0, 0, W, H), System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var line = new byte[W * 4]; int from = -1; double best = 0;
                for (int j = (int)(H / 2.0 - 340 * s); j <= (int)(H / 2.0 + 340 * s) + 1; j++)
                {
                    int hit = 0; if (j >= 0 && j < H) { System.Runtime.InteropServices.Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)j * d.Stride), line, 0, line.Length); for (int i = 0; i < 80; i++) { int k = (int)(xa + (xb - xa) * (i + 0.5) / 80) * 4; hit += line[k] > 185 && line[k] > line[k + 2] + 40 && line[k] > line[k + 1] + 55 ? 1 : 0; } }
                    if (hit >= 36) { if (from < 0) from = j; } else if (from >= 0) { if (j - from > best) { best = j - from; a = from; b = j; } from = -1; }
                }
                if (b - a < 24 * s || b - a > 75 * s) { c.UnlockBits(d); d = null; c.Dispose(); return null; }
                y = (a + b) / 2.0; int x0 = (int)(W / 2.0 - 428 * s);
                for (int j = a; j < b; j++) { var p = new IntPtr(d.Scan0.ToInt64() + (long)j * d.Stride); System.Runtime.InteropServices.Marshal.Copy(p, line, 0, line.Length); for (int x = x0; x < W; x++) { byte v = (byte)Math.Max(0, Math.Min(255, (Math.Min(line[x * 4 + 1], line[x * 4 + 2]) - line[x * 4] + 60) * 1.7)); line[x * 4] = line[x * 4 + 1] = line[x * 4 + 2] = v; } System.Runtime.InteropServices.Marshal.Copy(line, 0, p, line.Length); }
            }
            finally { if (d != null) c.UnlockBits(d); }
            return c;
        }
        // the words of that band, read on its own and larger, instead of what the whole picture gave there
        internal static void OwnWords(Bitmap plain, double y, List<OcrWord> words)
        {
            double s = Math.Min(plain.Width / 1920.0, plain.Height / 1080.0); int x0 = (int)(plain.Width / 2.0 - 428 * s), h = (int)(40 * s), y0 = (int)(y - h / 2.0), w = (int)(1200 * s); const int up = 3; var got = new List<OcrWord>();
            using (var p = ScreenReader.Prep(plain, Rectangle.Intersect(new Rectangle(x0, y0, w, h), new Rectangle(0, 0, plain.Width, plain.Height)), up, 0)) { if (p == null) return; double fx = p.Width / (double)w, fy = p.Height / (double)h; foreach (var q in ScreenReader.Ocr(p)) got.Add(new OcrWord { Text = q.Text, X = x0 + q.X / fx, Y = y0 + q.Y / fy, W = q.W / fx, H = q.H / fy }); }
            var here = words.Where(q => Math.Abs(q.Cy - y) < h * 0.4 && q.X > x0).ToList(); if (got.Count(q => q.Text.Any(char.IsDigit)) <= here.Count(q => q.Text.Any(char.IsDigit))) return; foreach (var q in here) words.Remove(q); words.AddRange(got);
        }
        // The two places on the end screen the table reader doesn't look at: the ID line at the bottom left and map + length at the top right.
        internal static void ReadFacts(Bitmap shot, MatchRead r, double now)
        {
            int W = shot.Width, H = shot.Height; double s = Math.Min(W / 1920.0, H / 1080.0);
            Func<double, double, double, double, int, string> at = (x, y, w, h, up) =>
            {
                var rc = Rectangle.Intersect(new Rectangle((int)x, (int)y, (int)w, (int)h), new Rectangle(0, 0, W, H)); if (rc.Width < 20 || rc.Height < 8) return "";
                using (var b = new Bitmap(rc.Width + 24, rc.Height + 24, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(b)) { g.Clear(shot.GetPixel(rc.X, rc.Y)); g.DrawImage(shot, new Rectangle(12, 12, rc.Width, rc.Height), rc, GraphicsUnit.Pixel); }
                    using (var big = ScreenReader.Resize(b, b.Width * up, b.Height * up)) return string.Join(" ", ScreenReader.Ocr(big).OrderBy(w2 => Math.Round(w2.Cy / (12.0 * up))).ThenBy(w2 => w2.X).Select(w2 => w2.Text));
                }
            };
            int u0 = s >= 0.85 ? 3 : 4;
            r.MatchId = MatchIdIn(at(0, H - 24 * s, 560 * s, 24 * s, u0), now); if (r.MatchId == "") r.MatchId = MatchIdIn(at(0, H - 24 * s, 560 * s, 24 * s, 2), now);
            r.Info = at(W - 620 * s, 10 * s, 612 * s, 50 * s, 2);
            double sec = Digits303.Clock(Digits303.Pixels(shot), W, H, s); if (!double.IsNaN(sec)) r.DurSec = sec;
        }
        // the game of yours with these numbers near that time, of rows with id / t / h or hero / k / d / a. Two games with the same line = neither.
        internal static object Same(IEnumerable<object> rows, string hero, double k, double d, double a, double t, double within)
        {
            if (k + d + a < 5) return null;
            var l = rows.Where(x => J.N(x, "k") == k && J.N(x, "d") == d && J.N(x, "a") == a && Math.Abs(J.N(x, "t") - t) <= within && (MainWindow.H4(J.S(x, "h")) == hero || J.S(x, "hero") == hero)).ToList();
            return l.Count == 1 ? l[0] : null;
        }
        internal static double Median(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x) && x > 0).OrderBy(x => x).ToList(); return l.Count == 0 ? double.NaN : l[l.Count / 2]; }
    }

    // The scoreboard's numbers by their shape, the way the collector reads them (its digits.py): all digits have one width and every number is centred
    // in its column, so a number of n digits can only sit in one place. Every n is tried, each place is compared with ten digit shapes, and the reading
    // that explains the whole cell wins. A cell nothing explains stays unread, never a guess. Shapes: averages of the digits, two weights, 16 greys.
    internal static class Digits303
    {
        const double K = 2, Adv = 8.9, Comma = 4.2, Pct = 13.5; const int CellH = 30, TW = 18, TH = 32, Mid = 28, Pad = 24;
        internal static readonly double[] RowY = { -271.5, -223.5, -175.5, -127.5, -79.5, -31.5, 27.0, 75.0, 123.0, 171.0, 219.0, 267.0 };
        internal static readonly KeyValuePair<string, double[]>[] Cols = { new KeyValuePair<string, double[]>("k", new[] { -180.0, 44.0 }), new KeyValuePair<string, double[]>("d", new[] { -126.0, 44.0 }), new KeyValuePair<string, double[]>("a", new[] { -70.0, 44.0 }), new KeyValuePair<string, double[]>("fh", new[] { 225.0, 70.0 }), new KeyValuePair<string, double[]>("damage", new[] { 351.0, 96.0 }), new KeyValuePair<string, double[]>("blocked", new[] { 484.0, 96.0 }), new KeyValuePair<string, double[]>("healing", new[] { 609.0, 96.0 }) };
        static float[][][] shapes;   // weight (0 regular, 1 bold) -> digit -> TH x TW
        static float[][][] Shapes()
        {
            if (shapes != null) return shapes; var o = new float[2][][];
            for (int w = 0; w < 2; w++) { var b = Convert.FromBase64String(w == 0 ? Regular : Bold); o[w] = new float[10][]; for (int d = 0; d < 10; d++) { o[w][d] = new float[TH * TW]; for (int i = 0; i < TH * TW; i++) { int k = d * TH * TW + i; o[w][d][i] = (k % 2 == 0 ? b[k / 2] >> 4 : b[k / 2] & 15) / 15f; } } } return shapes = o;
        }
        static float[] Unit(float[] a) { double m = 0, n = 0; foreach (var v in a) m += v; m /= a.Length; foreach (var v in a) n += (v - m) * (v - m); n = Math.Sqrt(n) + 0.5; var o = new float[a.Length]; for (int i = 0; i < a.Length; i++) o[i] = (float)((a[i] - m) / n); return o; }
        // the cell at K pixels per unit, b g r
        static float[] Cut(byte[] px, int W, int H, double s, double cx, double cy, double wu, out int w, out int h)
        {
            w = (int)(wu * K); h = (int)(CellH * K); return Scaled(px, W, H, Math.Max(0, (int)Math.Round(W / 2.0 + (cx - wu / 2) * s)), Math.Max(0, (int)Math.Round(H / 2.0 + (cy - CellH / 2.0) * s)), Math.Min(W, (int)Math.Round(W / 2.0 + (cx + wu / 2) * s)), Math.Min(H, (int)Math.Round(H / 2.0 + (cy + CellH / 2.0) * s)), w, h);
        }
        static float[] Scaled(byte[] px, int W, int H, int x0, int y0, int x1, int y1, int w, int h)
        {
            int cw = x1 - x0, ch = y1 - y0; if (cw < 6 || ch < 6) return null; var o = new float[w * h * 3];
            for (int j = 0; j < h; j++)
            {
                double fy = Math.Min(ch - 1, Math.Max(0, (j + 0.5) * ch / h - 0.5)); int ya = (int)fy, yb = Math.Min(ya + 1, ch - 1); fy -= ya;
                for (int i = 0; i < w; i++) { double fx = Math.Min(cw - 1, Math.Max(0, (i + 0.5) * cw / w - 0.5)); int xa = (int)fx, xb = Math.Min(xa + 1, cw - 1); fx -= xa; for (int c = 0; c < 3; c++) { Func<int, int, double> at = (x, y) => px[((y0 + y) * W + x0 + x) * 4 + c]; o[(j * w + i) * 3 + c] = (float)((at(xa, ya) * (1 - fx) + at(xb, ya) * fx) * (1 - fy) + (at(xa, yb) * (1 - fx) + at(xb, yb) * fx) * fy); } }
            }
            return o;
        }
        static float Rank(float[] v, double p) { var s = (float[])v.Clone(); Array.Sort(s); return s[Math.Min(s.Length - 1, (int)(p * (s.Length - 1) + 0.5))]; }
        // how much each pixel differs from the cell's background
        static float[] Ink(float[] a, int w, int h)
        {
            var bg = new float[3]; for (int c = 0; c < 3; c++) { var v = new float[w * h]; for (int i = 0; i < v.Length; i++) v[i] = a[i * 3 + c]; bg[c] = Rank(v, 0.5); }
            var d = new float[w * h]; for (int i = 0; i < d.Length; i++) d[i] = Math.Abs(a[i * 3] - bg[0]) + Math.Abs(a[i * 3 + 1] - bg[1]) + Math.Abs(a[i * 3 + 2] - bg[2]);
            double hi = Math.Max(60, Rank(d, 0.98)); for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Min(1, Math.Max(0, d[i] / hi * 1.15 - 0.1)); return d;
        }
        // white text over a scene that shows through: brighter than its own surroundings
        static float[] InkLocal(float[] a, int w, int h)
        {
            const int r = 13; var g = new double[(h + 1) * (w + 1)]; var v = new float[w * h]; for (int i = 0; i < v.Length; i++) v[i] = (a[i * 3] + a[i * 3 + 1] + a[i * 3 + 2]) / 3;
            for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) g[(j + 1) * (w + 1) + i + 1] = v[j * w + i] + g[j * (w + 1) + i + 1] + g[(j + 1) * (w + 1) + i] - g[j * (w + 1) + i];
            var d = new float[w * h]; for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) { int y0 = Math.Max(0, j - r), y1 = Math.Min(h, j + r + 1), x0 = Math.Max(0, i - r), x1 = Math.Min(w, i + r + 1); d[j * w + i] = (float)Math.Max(0, v[j * w + i] - (g[y1 * (w + 1) + x1] - g[y0 * (w + 1) + x1] - g[y1 * (w + 1) + x0] + g[y0 * (w + 1) + x0]) / ((y1 - y0) * (x1 - x0))); }
            double hi = Math.Max(25, Rank(d, 0.97)); for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Min(1, d[i] / hi); return d;
        }
        // (number, how sure 0..1); -1 = nothing explains the cell
        static long Read(float[] cell, int w, int h, float[][] t, int nmax, out double sure)
        {
            int PW = w + 2 * Pad, PH = h + 2 * Pad; var p = new float[PW * PH]; for (int j = 0; j < h; j++) Array.Copy(cell, j * w, p, (j + Pad) * PW + Pad, w); var tz = t.Select(Unit).ToArray(); int nx = PW - TW + 1; var sc = new float[7, nx, 10];
            for (int yi = 0; yi < 7; yi++)
            {
                int y = Mid + yi - 3 - TH / 2 + Pad;
                for (int x = 0; x < nx; x++)
                {
                    double m = 0, q = 0; for (int j = 0; j < TH; j++) { int o = (y + j) * PW + x; for (int i = 0; i < TW; i++) { float v = p[o + i]; m += v; q += v * v; } } m /= TH * TW; double n = Math.Sqrt(Math.Max(0, q - m * m * TH * TW)) + 0.5; if (n < 1) continue;
                    for (int d = 0; d < 10; d++) { double z = 0; var td = tz[d]; int k = 0; for (int j = 0; j < TH; j++) { int o = (y + j) * PW + x; for (int i = 0; i < TW; i++) z += p[o + i] * td[k++]; } sc[yi, x, d] = (float)(z / n); }   // a shape's mean is 0, so the window's mean drops out
                }
            }
            double best = 0, bLo = 0, bLead = 0; string bs = "";
            for (int n = 1; n <= nmax; n++)
            {
                var off = new double[n]; double at = 0; for (int i = 0; i < n; i++) { off[i] = at + Adv / 2; at += Adv; if ((n - i - 1) % 3 == 0 && i < n - 1) at += Comma; } if (at * K > w - 2) break;
                double v = -9, lo = 0, lead = 0; string s = ""; int by = 0; int[] bx = null;
                for (int yi = 0; yi < 7; yi++) for (int sh = -4; sh <= 4; sh += 2)
                {
                    double sum = 0, mn = 9, ld = 9; var xs = new int[n]; var ds = new char[n]; bool ok = true;
                    for (int i = 0; i < n && ok; i++)
                    {
                        int x = (int)Math.Round(w / 2.0 + (off[i] - at / 2) * K + sh - TW / 2.0) + Pad; if (x < 1 || x >= nx - 1) { ok = false; break; } double a1 = -1, a2 = -1; int id = 0;
                        for (int d = 0; d < 10; d++) { double q = Math.Max(sc[yi, x, d], Math.Max(sc[yi, x - 1, d], sc[yi, x + 1, d])); if (q > a1) { a2 = a1; a1 = q; id = d; } else if (q > a2) a2 = q; } sum += a1; mn = Math.Min(mn, a1); ld = Math.Min(ld, a1 - a2); xs[i] = x; ds[i] = (char)('0' + id);
                    }
                    if (ok && sum / n > v) { v = sum / n; lo = mn; lead = ld; s = new string(ds); by = Mid + yi - 3 - TH / 2 + Pad; bx = xs; }
                }
                if (bx == null) continue; var r = new float[PW * PH]; for (int i = 0; i < n; i++) for (int j = 0; j < TH; j++) for (int k = 0; k < TW; k++) { int o = (by + j) * PW + bx[i] + k; r[o] = Math.Max(r[o], t[s[i] - '0'][j * TW + k]); }
                var rc = new float[w * h]; for (int j = 0; j < h; j++) Array.Copy(r, (j + Pad) * PW + Pad, rc, j * w, w); var ua = Unit(cell); var ub = Unit(rc); double whole = 0; for (int i = 0; i < ua.Length; i++) whole += ua[i] * ub[i];   // drawn and compared with the whole cell: a part of a longer number leaves digits unexplained
                double qn = 0.5 * v + 0.5 * whole; if (qn > best) { best = qn; bLo = lo; bs = s; bLead = lead; }
            }
            sure = Math.Round(Math.Min(0.99, best + 0.1), 2); if (bs == "" || bLo < 0.5 || best < 0.5 || bLead < 0.03 || bs.Length > 1 && bs[0] == '0') { sure = 0; return -1; } return long.Parse(bs, CultureInfo.InvariantCulture);
        }
        // The match length "HH:MM:SS" top right. Its digits aren't all one width, so the six are found left to right: each within a digit's reach of the last,
        // wider across the two colons.
        internal static double Clock(byte[] px, int W, int H, double s)
        {
            const int k = 4, dw = 30, dh = 60, w = 80 * k, h = 22 * k, pw = w + 2 * dh, ph = h + 2 * dh; if (clockT == null) { var by = Convert.FromBase64String(ClockShapes); clockT = new float[10][]; for (int d = 0; d < 10; d++) { var t = new float[dw * dh]; for (int i = 0; i < t.Length; i++) { int q = d * dw * dh + i; t[i] = (q % 2 == 0 ? by[q / 2] >> 4 : by[q / 2] & 15) / 15f; } clockT[d] = Unit(t); } }
            var a = Scaled(px, W, H, (int)Math.Round(W - 106 * s), (int)Math.Round(60 * s), (int)Math.Round(W - 26 * s), (int)Math.Round(82 * s), w, h); if (a == null) return double.NaN;
            var bg = new float[3]; for (int c = 0; c < 3; c++) { var v = new float[w * h]; for (int i = 0; i < v.Length; i++) v[i] = a[i * 3 + c]; bg[c] = Rank(v, 0.5); }
            var ink = new float[w * h]; for (int i = 0; i < ink.Length; i++) ink[i] = Math.Abs(a[i * 3] - bg[0]) + Math.Abs(a[i * 3 + 1] - bg[1]) + Math.Abs(a[i * 3 + 2] - bg[2]); double hi = Math.Max(40, Rank(ink, 0.97));
            var p = new float[pw * ph]; for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) p[(j + dh) * pw + i + dh] = (float)Math.Min(1, ink[j * w + i] / hi);
            double best = -9, low = 0; int[] n = null; var gate = new object();
            System.Threading.Tasks.Parallel.For(0, 15, yi =>
            {
                int y = h / 2 - 14 + yi * 2 + dh - dh / 2; var v = new double[w]; var which = new int[w];
                for (int x = 0; x < w; x++)
                {
                    int left = x + dh - dw / 2; double m = 0, q = 0; for (int j = 0; j < dh; j++) { int o = (y + j) * pw + left; for (int i = 0; i < dw; i++) { float u = p[o + i]; m += u; q += u * u; } } double nn = Math.Sqrt(Math.Max(0, q - m * m / (dw * dh))) + 1.5; v[x] = -9;
                    for (int d = 0; d < 10; d++) { double z = 0; var t = clockT[d]; int e = 0; for (int j = 0; j < dh; j++) { int o = (y + j) * pw + left; for (int i = 0; i < dw; i++) z += p[o + i] * t[e++]; } z /= nn; if (z > v[x]) { v[x] = z; which[x] = d; } }
                }
                var run = (double[])v.Clone(); var back = new List<int[]>();
                for (int g0 = 0; g0 < 5; g0++) { int lo = g0 == 1 || g0 == 3 ? 42 : 20, up = g0 == 1 || g0 == 3 ? 60 : 35; var nx = new double[w]; var gap = new int[w]; for (int x = 0; x < w; x++) { nx[x] = -9; for (int g = lo; g < up && g <= x; g++) if (run[x - g] > nx[x]) { nx[x] = run[x - g]; gap[x] = g; } } back.Add(gap); for (int x = 0; x < w; x++) run[x] = nx[x] + v[x]; }
                int at = 0; for (int x = 1; x < w; x++) if (run[x] > run[at]) at = x; double sc = run[at] / 6, mn = v[at]; var got = new int[6]; got[5] = which[at]; for (int g = 4; g >= 0; g--) { at -= back[g][at]; got[g] = which[at]; mn = Math.Min(mn, v[at]); }
                lock (gate) if (sc > best) { best = sc; low = mn; n = got; }
            });
            int hh = n[0] * 10 + n[1], mi = n[2] * 10 + n[3], se = n[4] * 10 + n[5], all = hh * 3600 + mi * 60 + se; return best < 0.65 || low < 0.5 || hh > 2 || mi > 59 || se > 59 || all < 30 ? double.NaN : all;
        }
        static float[][] clockT;
        internal static long Cell(byte[] px, int W, int H, double s, double cx, double cy, double wu, bool bold, int nmax, out double sure)
        {
            int w, h; sure = 0; var c = Cut(px, W, H, s, cx, cy, wu, out w, out h); if (c == null) return -1; double qa, qb; var t = Shapes()[bold ? 1 : 0]; long a = Read(Ink(c, w, h), w, h, t, nmax, out qa), b = Read(InkLocal(c, w, h), w, h, t, nmax, out qb);
            if (a >= 0 && b >= 0 && a != b) { if (Math.Abs(qa - qb) < 0.08) return -1; sure = Math.Max(qa, qb); return qa > qb ? a : b; } sure = Math.Max(qa, qb); return a >= 0 ? a : b;
        }
        internal static byte[] Pixels(Bitmap b) { using (var c = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) { using (var g = Graphics.FromImage(c)) g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel); var d = c.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, c.PixelFormat); var o = new byte[b.Width * b.Height * 4]; for (int j = 0; j < b.Height; j++) System.Runtime.InteropServices.Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)j * d.Stride), o, j * b.Width * 4, b.Width * 4); c.UnlockBits(d); return o; } }
        // Every row Windows' OCR found, read again by shape. What the shapes say goes in and is sure; what they can't say stays as it was, in doubt.
        internal static void Fill(Bitmap shot, MatchRead r)
        {
            if (r.Rows.Count < 2) return; int W = shot.Width, H = shot.Height; var px = Pixels(shot); double sa = Math.Min(W / 1920.0, H / 1080.0), sb = Math.Max(W / 1920.0, H / 1080.0); int all = 0;
            foreach (double s in sb > sa * 1.02 ? new[] { sa, sb } : new[] { sa })
            {
                double q; int seen = new[] { 0, 6, 11 }.Count(i => Cols.Count(c => c.Key.Length == 1 && Cell(px, W, H, s, c.Value[0], RowY[i], c.Value[1], true, 3, out q) >= 0) >= 2); if (seen < 2) continue;   // not this size, or another layout
                var got = new Dictionary<string, KeyValuePair<long, double>>[12]; System.Threading.Tasks.Parallel.For(0, 12, i => { var o = new Dictionary<string, KeyValuePair<long, double>>(); foreach (var c in Cols) { double z; long v = Cell(px, W, H, s, c.Value[0], RowY[i], c.Value[1], c.Key.Length == 1, c.Key.Length == 1 || c.Key == "fh" ? 3 : 6, out z); if (v >= 0) o[c.Key] = new KeyValuePair<long, double>(v, z); } got[i] = o; });
                for (int i = 0; i < 12; i++)
                {
                    double y = H / 2.0 + RowY[i] * s; int at = r.Rows.FindIndex(p => Math.Abs(p.IconRect.Y + p.IconRect.Height / 2.0 - y) < 16 * s); if (at < 0) continue; var row = r.Rows[at]; row.Team = i < 6 ? 0 : 1; if (i < 6 && at == r.MyRow) r.MyConf = got[i].ToDictionary(k => k.Key, k => k.Value.Value);
                    foreach (var k in got[i]) { all++; long v = k.Value.Key; if (k.Key == "k") row.K = (int)v; else if (k.Key == "d") row.D = (int)v; else if (k.Key == "a") row.A = (int)v; else if (k.Key == "damage") row.Damage = v; else if (k.Key == "healing") row.Healing = v; else if (k.Key == "blocked") row.Blocked = v; else row.Final = (int)v; row.Low.Remove(k.Key); }
                }
                break;
            }
            r.Log.Add("read by shape: " + all + " numbers");
        }
        const string ClockShapes = "AAAAARERERERERERAAAAAAABERIiIiIiIiIREQAAAAARIjMzMzNEMzMiERAAAAESM0VVVVVVVVRDIhEAEBIjRWd3d3iId3ZVQyEQESNFZ4mZqqqqqZmHZTIRETRomru8zMzMzLuph1MREUaavN3d3d3d3d3cuXQhEli93u7u7u7u7u7u24UhElnO7/7u3d3d7v//7ZYyE2nf/+7cu7u7ze7//adCI3rf/u26h3eIm83v/rdDJHrf/tuYZUVWebzu/rhTJHvv/tuGQzM0aKze/rhTJHvv/sqFMiIjV5ve/rhUJHvv/cp1MhEiRpve/rhUJHvv/cp1IRESRove/rhUJHvv/cl0IRESRove/rhTJHvv/cp0IRESRove/rhTJHvv/cp1IRESRore/rhUJHvv/cp1IRESRorO/rhUJHvv/cp1IRESRorO/rhUJHvv/cp1IRESRorO/rhkJHvv/cp1IRESRorO/rhkJHvv/cp1IRESRorO/rhkJHvv/cp1IRESRovO/rhkJHvv/cp1IRESRove/rhkJHvv/cp1IRESRove/rhkJHvv/cp0IRESRove/rlkJHvv/cp0IRESRove/rlkJHvv/cp0IRESRove/rlkJHvv/cp0IRESRove/rhkJHvv/cp0IRESRove/rhkJHvv/cp0IRESRove/rhkJHvv/cp0IRESRove/rhkJHvv/cp0IRESRove/rhkJHvv/cp0IRESRove/rlkNHvv/cp0IRESRove/slkNHvv/cl0IRESRove/slkNHvv7cl0IRESRove/slkNHvv7cl0IRESRove/slkNHvv/cp0IRESRove/rlkNHvv/cp0IRESRove/rlkJHvv/cp1IRESRove/rhkJHvv/sqFMhEjRpve/rhkJHvv/tuGQzM0V5ve/rhUJHrv/tuoZVVVeazu/rhTI3rv/ty5h3d4ms3v/rhTE2rf/u3LqpmavN7v/rdDE2nO7u7dzLu8ze7/7adCEli97u7u7d3d7u7u3JYyEkeb3u//7u7u7//tyoUhEUaKve7///////7cqWQhETRomszd3d3d3cy6h1MRESNWeJmqqqqqqZmHZUIRARI0RVZmZmZmZlVUQyEQABEiIjMzIiIzIiIiIhEAAAERERERERERERERERAAAAARAREQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAERESIiIREREQAAAAAAABESIjMzMiIiERAAAAAAAREiM0RERDMyIREAAAABERIzRVVVVVRDMhEQAAABESNFZnd3d3ZlQyERAAARESNWeJmZmZh2UyEREAAREjRniqu7u7qYZDEREAESEjVoq83d3dy5dTIREAESEjV5rN3u7u3LhkIREAESEjVoq93u//7blkIhEAESEjRnms3u///slkIhEAESESNWeKvO//7slkIhEAESESI0Vom97/7slkIhEAESERIjRWis7u7sl0IhEAESEREiNFeb3u7cl0IhEAESABERIjaK3u7cl0IhEAERAAABESR6zu7cl0MhEAERAAABESR6zu7cl0MhEAEREQABESR6zu7cl0MhEAEREQABESR6zu7cl0MhEQERERABESR6zu7cl0MhEQESIRABESR6zu7cl0MhEQESIRABESR6zu7cl0MhEQESIRABESR6zu7cl0MhEQEiIhABESR6zu7cl0MhEREiIhABESR6zu7cl0MhEREiIhABESR6zu7cl0MhEREiIRABESR6zu7cl0MhEQESIRABESR6zu7cl0MhEQESERABESR6zu7clkMhEQEREQABESR6zu7clkMhEQEREQABESR6zu7cl0MhEQEREQABESR6zu7cl0MhEQERAAABESR6zu7cl0MhEQERAAABESR6zu7cl0MhEQERAAABESV6zu7cl0MhEQERAAABESV6zu7cl0MhEQERAAARESV6zu7cl1MhEQERAAARESV6zu7cl1MhEQERAAARESV6zu7cl1MhEQERAAARESV6zu7cl1MhEQEREAARESV6zu7sl1MiEREREQERESV6zu7sl1MiEREREREREjV6zu7sp1MiERESERERIjWK3u7sp2QyIRESIRESI0aK3v/sqGQzIREiIiIjRFeb3//tuXZUMiIjMyM0Vnm97//+y5h2VDM0QzRWeavO////7LqXZUREVEVoq83v/////ty6hlVVZVaKze////////7cqGZmdleb3//////////tuXZnZVaKzv/////////sqXZmVEV4q83d3d3d3dy6h1VVMzRWeJmZmZmZmZmHZUM0IiI0RWZmZmZmZmVUQyIiERERIiIiIiIiIiIiERERAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABEREREREREQAAAAAAABEiMzMzMzMzMiERAAEAASNFVVVVZmZVVDIhEAEAESRXiHeIiIiIdkMiEAEBI0Z5qqqqq7qqmGVDIQECRXirzMzMzMzMuphlMQATaKvN7u3e7u7u7cuXQhAUi97v/////////+7JYhAlnf//////7v/////qcxAmrv//7ty7u73e///rcxA2rv/+25h3d4m87v/rdCE3v//tuWQiIkaKze/rdCE3v//sp0ERERRpvO/rhCE3v//cp0ERERNorO/rhCE3v//cp0EREQNYrN/rdCE3v//cp0EREQNYrN/rdCE2re3LljERERNorN/rdCElerqYZCERERR5vO/qcxATVnZlQhERESWL3e/aYxABIzMiERERETac7u7ZYgAAAREREREREket/u3IUgAAAAARERESNXnO/tynQQAAABERERETV5vf/bl1MQAAAREREREUes3//adUIQAAAREREBEljO7//IUyEAAAARERARJHre7u2nQhEAAAARERAjV5vv7cqFIRAAAAAREAE1eb3/3KhjEQAAAAAQAAJHm87/yoZCARAAAAAAESNovN7tuWQxAREAAAABEjV6zu7cl0IREREAAAABJFec7+3bhSEQEREAAAASNWi9/+25YxEREREAAAESRorN/9uXUgEREREAAAEjaKze/sl0MQERERAAAAEkes7u/adCERERERAAEBI1i+/u3JUhERERERAAECRorO/suXQREREREREAEDWKzf/bl1MREREREREAEEes3v7JZDEREREREREREUjO7/63QhERERERERERAVne7u2mMREREREREREREmnf7uyFIREREREREREREmrv7tt0ERERERERERERE3rv/sp0EREREREREQAAE3v//tuWQzMzMzMzMiEQE3v//+yoZWZmZmZmVUMhE3v//+3LmIiJmZmYh2QyE3v///7cu7u7u7u7qXUyE3v////t3MzMzd3My4ZCE3v////+7u7u7u7u3JdCE3vv/////////////adCE2re///+7u7u7u7u7adCEleru7u7u7u7u7u7uoYyATVnd3d3d3dmZmZ3d1QyARIzMzMzQzMiIiIzRDIhAAARERERERERERERERERAAAAABEAAAAREREAERERAAAAABEAAAAAAAAAERERAAAAABEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABERIiIiIiIREREQAAAAERIzRERERERDMyIRAAAAEiNFZnd3d2ZlVEMiEAABIkVniZmZmZiHdlQyEAACNGeKq7u7u6qqmHZUIQADV4q83d3MzMzMu6mGMQAUabze7u7u7d7u7dyoUgAVi+7////u7u////7ZYhAlnf///u3MzN3v///qYxE2rf//7LmImZvN7v/qcxFHrv/uyoVFVWib3e/qcxJIvv7cuFIREjV6ve/rdCJIvv7cp0EQABRpvO/rdCJHvv7cp0EQABRpvO/7hCE3rv7blkERABRpve/7hCE2re3LljERERNpve/8hCEli8updTARERNpvf/8hCEkV4d2UyARERRpvf/7hCASNEQzIRARERR6zf/7dCABERERAAERERR6zf/7cxAAAAAAARERESWLzv/rcxAAAAAREiMzM0eb3v/qcxAAAAERI0VVVWis3v/qYxAAAAEiNGd3d4m83u/aYgAAAAEjRXmZmavN7u7ZYgAAAAEjRoq7u8ze7t3IUgAAAAEjV6zd3u7u7dyoUgAAAAEjWK3v////7cunQgAAAAEjV5zd3u7u7cynUgAAAAEjRXmqqrvN3d24UhAAAAESNFZmd4mszd7ZYhAAAAARIjMzNFeKze/qYxAAAAARERESIjWKze/qcxAAAAABERERESV6ve/rcxARAAAAAAAAASR5ve/rcxARAAAAABERABR5ve/rcxAAESEREAEREBR5ve/7dCABI0MzIQEREBR5ve/7dCETRWVUMhEREBR5ve/7hCEkZ4d2UxAREBR5ve/7hCEleamIZCARABR5ve/7hCEli8uphTARABR5ve/7hCEmnNzLljARACR5ve/7hCE2rf7dt0ERACR5ve/rhCEmrv/uyWMRIjWKze/7hCEmrv/+2oVERFeb3v/7hCAmr///7Kh3Znms3v/7dCAmr///7bqZmZrN7//7cxAmrf///ty7urze///qcxAli97v/u3dzM3v/u3JUhAkebze//7u7u7//tunQgEkV5vO/////////bqFMQATRnmszd3d3d3d25hkMQASNFZ4maqpmZmZmHZTIQABEjRFZmZlVEVWVVQyEAAAAREjMzMyEREiIiIhEAAAAAAREREQARAAERERAAAAAAABEREAAREAABEQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABEiIiIQAAAAAAAAAAAAASR3d3ZCEAAAAAAAAAAAAki8zMt0IAAAAAAAAAAAFHre7ux0IAAAAAAAAAAAFq3v//2EIAAAAAAAAAABN87///2EIAAAAAAAAAACSe////2EIAAAAAAAAAAUe+////2EIAAAAAAAAAAWre////2EIAAAAAAAAAE4zv////2EIAAAAAAAABJJ7/////2EIAAAAAAAABNr//////2EIAAAAAAAACac//////2EIAAAAAAAADjO//////2EIAAAAAAAEkre//////2EIAAAAAAAE2v//+////2EIAAAAAAAJpz//c3///2EIAAAAAAAOM7//Kzv//2EIAAAAAABWt7/6nrv//2EIAAAAAATbP//2Vjf//2EIAAAAAAlnf/+xzjf//2EIAAAAAA4vv/sljff//2EIAAAAAFa3v/qdCff//2EIAAAABN87//YQiff//2EIAAAACWd//7GISff//2EIAAAAEi+/+ylESff//2EIAAAAVre/+t0ESff//2EIAAAE3zv/9hSASff//2EIAAAJJ3//8YhASff//2EIAABR77/7aUQASff//2EIAABWs7/64MQASff//2EIAASfO//2VIAASff//2EIAAknv//xjEAASff//2EIAE2rv/+tjIiI0jf//2VQhFZz//+uGVVZnrv//64dTFr3//+ypmZmZzv//7LqEFr3///7czMzN7////t22J73////////////////XJ73////////////////XJ73////////////////XFZvMzMzMzMzM7////ty2FHiZmZmZmZmazv//7LqEEkVVVVVVVVVnrv//64ZSAREREREREREjjf//2VMRAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAASff//2EIAAAAAAAAAAAABSJiIdSEAAAAAAAAAAAAAESIiEQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAREREREREREREREQAAABESIiIiIiIiIiIiIREAABIzMzMzMzMzMzMzMyEAASNVVVVVVVVVVVVVVDIQATV4iHd4iIiHd3d3dlMREkaaqqqqqqqqqqqqqGQhEli8zMzMzMzMzMzMynUhE2nO7u7u7u7u7u7u7JYhE3rv/////////////ZYhE3rv///u7d3d3d3d24UhE3rv/+7cu6qqqqu7qWQRE3rv/uy5h3d3d3d3dkIRE3rv/tuXVEMzMzNEQyERE3rv/sqGMiIiIiIiIRERE3rv/cp1MRERERERERERE3rv/cp1IREREAEREAAAE3vv/cp1IREREREQAAAAE3vv/cp1MhEREREREAAAI3vv/cp2QyIzMyIhERABI3vv/cqGVERFVUQyEREBI3vv/cqXZmZnd2ZTIhEBJHvv/suZh4iJmYh1QyERJHvv/ty6qqqru7qYdkMRJHvv/+3czMzN3d3LqGQhJHvv//7u3d7u7u7t24UxJHvv//7u7u7u7v///aYyJHrv/+7cy7vM3e7//qdCJHrv/u26mIiJq97v/rhDJHrf7cuYZVVWib3v/rhTI2nN3Ll2QzM0Z6zf/rhTE1isupdUIRESRpve/rhTEkaJh2VCERESRovO/rhTETRWVUMhEQARNYrO/7hTARI0MyIRERERNYrO/7hTABEiIREAERERNYrO/7hTABERERAAERERNYrO/rhTAAERERABERERNYrO/7hTABEiERERERERNYrO/7hTABIzMiIRERERNYrO/8hTASNVVEMhERERNYrO/8hTETV4dmQyERERNYrO/8hTEkaamHZCERERNYrO/8hTEli8updTERERNYrO/7hTE2ne3KhjERERNYrO/rhTE3re7bl0IhESRovO/rhTI3vv/sqGQyIjV5ve/rhTI3vv/tuXZERFeKzf/rhDI3vv/9y5h3Znir3v/rhDI3rv/+3LqZmJq97//rdCE2ne/+7cy7urze7//acyEli97v7u3dzN3u/+7JYxEkes3v/+7u7u7//u24UhETaKve//7u7v//7tuXQQATRom83d3d3d3dy6mFMQASNWeKqqqqqqqqqYdkIQABI0VndmZmZnd2ZlVDIQABESM0QzIiMzMzMzIhEQAAEREiIhEREiIiIhERERAAAAERERAAEREREREAARAAAAAREQAAABEREQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAERIiIiIiIiIREAAAAAASRWeIiIiIiIdlMQAAAAAkabzd3d3d3dy5YxAAABNYrN3u7u7u7u3cqFIAACWc7v//////////7JQQATe97////////////rYhAUnf/////////////8hCElrv//7Mu7u7vN7//9liElrv/+yXZmZmZ63v/9pzE2vv/+tkMzMzNIzv/9tzE2vv/+pSERERE3vv/9tzE3vv/+lBAAAAAmvu/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmre7tpzE3vv/+lBAAAAATZ4iHZCE3vv/+lBAAAAAAEREREAE3vv/+pBAAAAAAAAAAAAE3vv/+pBAAAAAAAAAAAAE3vv/+pBERIiIiEQAAAAE3vv/+pBEjREREMhAAAAE3vv/+pTRWd4h3ZUMhAAE3vv/+t2m8zMzMy6hTEAE3vv/+yZ3//////+yFIQE3vv//3M7///////7IQRE3vv//7u/////////rYhE3vv//7d3d3d3u///8dCE3vv//7MzMzMzN7//9lSE3vv/+yXiIiIib3v/9pjE3vv/+pTNERERYzv/9pzE3vv/+pCIiIiI3vv/9pzE3vv/+pBEREREmvu/9tzE3vv/+pBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/9lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmve/9tzE3vv/+lBAAAAAmvf/9tzE2vv/+pBAAAAAmve/9tzE2vv/+pCEAAAAmve/9tzE2vv/+t1RERERYzv/9pzElrv//3Luqqqu87//9ljAUrf/////////////8hSATjO7////////////rYxACas7v//////////7aQQABRpve/////////tuWMQAAE2m97v//////7bhSEAAAATVoiJmZmZmZiHUhAAAAAAERIiIiIiIiIhEAAAAAAAAAAAEREREAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEiIiIiIiIiIiIiIiEQASV3d3d3d3d3d3d3d3ZSATjN3MzMzMzNzM3MzcqDAUnu7u7u7u7u7u7u7tuUAlr//////////////+yUAkr//////////////+yUAkr//////////////+yUAkr///7cu7u8u97//+yUEkr///yodmZmZ63v/+yUEkr///x1MzMzNI3v/+yEEkr///tkIREREo7//+tzEkr///tTEAAAEo7//9pjEkr///tTEAAAJJ7//9hSEkr///tTEAAANa7//8cxElr///tSEAABR77//8YhEkru/upSEAABWL7//7UQASWIiIYxAAABWs///qQAAAEREREAAAABa9//7ZQAAAAAAAAAAAABfe//7IMAAAAAAAAAAAACju//23MAAAAAAAAAAAATnv//2mIAAAAAAAAAAAAkr///yFIAAAAAAAAAAAE1r///x0EAAAAAAAAAAAFHv///tSEAAAAAAAAAAAFZz///pBAAAAAAAAAAAAJq3//+owAAAAAAAAAAAAJ83//tkwAAAAAAAAAAAAKN7//sggAAAAAAAAAAAAOf///bcgAAAAAAAAAAABSv///KYgAAAAAAAAAAASWv///IUQAAAAAAAAAAATa///+3MQAAAAAAAAAAAljP//+lIQAAAAAAAAAAAmnf//+kEAAAAAAAAAAAAnvf//+TEAAAAAAAAAAAA4zv//6CAAAAAAAAAAAAA57v/+2CAAAAAAAAAAAABL///9txAAAAAAAAAAABFb///8phAAAAAAAAAAABJs///7hBAAAAAAAAAAACR8///7YxAAAAAAAAAAACWc///6QgAAAAAAAAAAADat///pMQAAAAAAAAAAADe9///oIQAAAAAAAAAAAEnO//7XEAAAAAAAAAAAAEre//7HEAAAAAAAAAAAAVvv//22EAAAAAAAAAAAEmz//+yVEAAAAAAAAAAAE3z//+uEAAAAAAAAAAAAJI3//+pjAAAAAAAAAAAANp3//+lCAAAAAAAAAAAAN63//+gyAAAAAAAAAAAASL7//9chAAAAAAAAAAAAJWiJmIQQAAAAAAAAAAAAAREiIhEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAARERERESIiIhEREAAAAAERIjMzMzMzMzMiERAAEAESM0RVVVVVVVQyIREAEREjRWZnd3d3d2ZDIREAERI0VniImZmZmYdlMiEQESRWeJqqqru7uqmHZTIRETV5q7zMzMzMzMuph1QhIlerzd3d3d3d3d3MunUxI2i97u7u7u7u7u7d3JZCI2nO7//tzMzN3u7u3adCJHre/+7cuqqrze7u7rhTNHre/u25dnd4m83u7rhTNYre/tynVVVWebze7rhTNYve/tuWRERVeKze7sljNYve/tuGMzNEaKvO78lkNYve7tqFMiMzV5vO78lkNYvu7sp1IRIjV5vN78lkNYve7sp1IRIjV5rN78lkNYve7sp1IRIjV5rN78lkRYve7tp1IRIjV5rN78lkNYve7tqFIRIjV5vN78ljNXre7tuGMSI0aKvO78hTNHre7tuXQzRFeaze7rhTI2re/uypdWZ3msze7rhTI2nO7+3KmIiavN3u7adDI1i97u7curu83e7u3JdCIlit7v/u7d3u7v7ty5YyIkes3v/////////tyoUyIkec3v////////7tunUyIles7v/u7d3e7u7dy4YyI1i97u7cuqu7zd3d3JdCI2nO7u26h3eIq8zd7adCJHre7tyoZFVWibze7rhTNHre7tuXQzNFeKvN7rhTNXre7tuGMiM0aJvN7rhTNYre7tqFMSI0Z5vN7rhTNYve7sqFMSIzV5vN/sljNYve7sqFIRIzV5vN/8ljNYve7sqFIRIjV5rN/8lkNYve7sp1IRIjV5rN/8lkNYve7sqFIRIjR5rN/8lkNYre7tqFIRIzV5rN/8lkNYre7tqFIRIzV5rN/8ljNYre7tqFISIzV5rN7rhTNYre7tuGMSIzV5rN7rhTNXre/tuXQzNFaKvN7rhTNHre/+ypdVZnirze7rhTNHre/+3LmIiZq83u7rhTM2re/+7cy7u7ze7u7adCM2nN7//u7d3d7u7u3JZCI1is7v///+7u///ty4YyIkeb3v/////////suXUyIjV5ve///////+3LmGQhITRnmrzMzczMzLuphlMhESNFZ4iZmZiIiId2ZUIREREjNFVVVVVERUREQyIREBEREiIiMiIiIiIiIhEAAAAAAAEREQARAAERERAAAAAAAAAAAAAAAAARERAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABERERAAAAAAAAAAABESIiIiIiIiEREQAAAAESI0RERVVUREMyIRAAABEjRWZ3d3d3dmZUMiEAABI0V4mZqqqqmZh2UyEAACNWeau7vMzMu7qYdUIQATV5q83d3d3d3dy7qGMQAUebze7u7u7u7v7ty4UgAVi97////////////ZYgAlnf///u3d3e7////qYgAmrf//7LmJmave///qYxEmrv/+2oVFVnis3v/qcxE3v//tuFIRIjaKze/qcxE3v//sp0EQACR6ve/qdCE3v//cp0AQACR5ve/rdCE3v//cpjARABR5ve/7hCE3v/7bljARABR5ve/7hCE3v//cljAREBR5vf/8hCE3v//cpjARERRpvf/8hCE3v//sp0ARERRpvf/8hCE3v//sp0ARERRpvf/8hSE3v//sp0ERERRpve/8hTE3v//sp0ERABRpve/7hTE3v//sp0EQABRpvO/7hTE3v//sp0ERESRpvO/7hTEnv//tuFMiIjV5ve/7hTE3rv/tynVERFeazf/8hTE2rv/u25h3d3mrzv/8hTE2rf/+7LqZmZq83v/8hTElnO7v7cu7urvM3v/8hTAUes3v/t3MzMzM3v/8hTAUabzf/+7t3d3d3v/7hTADWJve///+7d3d3v/7hTECRnmszN3cy7zMzv/7hTABJFZ4iImIiImrzf/8hTAAEiM0RERERFaKvf/8lTAQAAERERERESRpve/8lTAAEREREAERERNorO/8lTABI0MyIQEREQNorO/8hTACRWVUMhEREQNYrO/7hTATWIh2UxAREQNorO/7hCAUeamYZCARERNorO/rhCEli8updSAREBNpvO/rdCEmne3LljARABRpvO/rdCE3rv7cp0ERACR5ve/rdCE3v//tuFMRIjaKze/rdCAnv//+ynVERFeb3v/7cxAmv//+25h3d3m97//7cxAmr///7bqZmavO///7cxAVnf///ty7u7zv///qYhEVi97//+3d3d7v//7JUhEUes3v///+7u///+24UhETWKvf/////////suWQQECRom83e7u7u7u3Kl1MQECNWeJmZmqq7uqmHZDIAEBI0RVVVVmd3d2ZUMhEBEAEiIiIiIjREQzIhEAEREAAREQAAABIjIhEAEREREQAAAAAAAAESERAAARER";
        const string Regular = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAARIzMhEAAAAAI1eIh1MhEAACWb3e3LhSIQAknO7u7tyEIQFIzv7t7v63IRJr7+yprO7aIRON7sllad7sISWu/qYyR779ITa+/YQRJZ3+IjfO7HMRFIz+IkjO62IQE3zuIkne61IQEmvuIkne60EQEmvuIkne6kEQEmvuIlre6kEQEmvuIlre6kEQEmvuIlre6kEQEmvuIlne61EQEmvuIkne61IQE3vuMkjO7GIRE3z+MkfO/HMRFI3+Mja+/ZUhJa3+MiWu/rdDWM7tMiSM7tqHi+7rMhNq3u3Lzv/ZQhJHvv7u7/63QhEki97u7tt0MRASR6vMy5dCIQABI1Z3dlMhEAAAESM0MyEQAAAAAAAAAAAAAAAAAAAAAAAAAAAAABEiIQAAAAAAEjVmUxAAEAABJYrLljEAEAATac7uyEEAEAJHrf//2UEAERNp3v//6lIAERNpze//6lIQERJXms3v6lIQERE0Vovv2lIQERESJGrf2lIQEQARE1ne2lIQEQAAElne2lIQEAAAEkne2lIQEAAAAUne2lIQEAAAAUne2lIQEQAAAUne2lIQIQAAAUne2lIQIQAAAUne2lIQIQAAAUne2lIQIQAAAUne2lIQIQAAAkne2lIQIQAAElnf2mIQIQABI2rf63MhIQESRpzv7ZZCIRI2it7//tuGIRNpve///+24IRNq3u////7ZIRJHm8zMzMuXEAEjRVVVVVVDEAABESIiIiERAAAAAAAAAAAAAAABEREREREQAAARI0REQyEREAEjV4mZh1MRERNYvN7u3KdCISSL7u7//+tzISWb3d3d7/2lIRR5mHeJzv7IIRNFVDM1jO/ZIREiIhEja+/qEQERERESWt7qEQAAAAASWt7aEQAAAAASa+7ZEQAAAAATfO7IEQAAAAEUje2mIQAAAAEmruyEIQAAABJIzutjIQAAABN77tlSIQAAASat7aYxMRAAElnO63QhMRABFHvuyVIRMhABNq3tpjEQMhASWt7bdBEAMRAkne7JUhEAIRE3zv64UyIRIRNq7/65dlVDIRSN//7cuqmGISWd///u7d3JISSM7//+7u7aERNYmruqqqqGEAEjREVEREQyEAAREiIiIiERAAAAAAAAAAAAAAABERERERAAAAERIjREQyEAEREjVomZl1MQERJHrN3u7bhCISR73v///+yEISR73dzN7/23MSNpmHZnrO7JMRJFVCIkat7aMRESIRESWc7rMRERAAESSM7rIRAAABESWc7aIRAAAREke97JIRABEiRXre23IRABI1es7/2lIQARNovf//yEIRASN63v//yEIRABNYve7/2mIRABE0aJve7JIQAAESI1et7rMQAAARESSL7sMRAAAAERNq3sMRAAAAARNq3tIRERERESN73sIRJFVDIjac7sISR5qHZnnO7bISWc3Lu83v7IISWM7u7u/+yVIRNpzu//7shSERE1eJqqmGQhEAESI0REQyEQAAABESIiEREAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAESEQAAAAAAASNVQhEAAAAAEliqhSEAAAAAFIzttzIAAAABJr7+yDIAAAABSN7/2UIAAAATa+//2UIAAAAlnO//2UEAAAE3ve//2UEAAAJJzd7uyUEAABNq3c3eyUEAASWc3LveyUEQAUe8uprNyUEQElnMp3nNyUERJHvbhVnNyUIRNqzKZFjNyUISWM3IU1nOyUIje+7JZWre2mIljP7bmKzv7IM1nf/tzN7//bM2nf/u3u7//sIli93d3e7//sITV4mZmr3v/aIRI0REVovf63IRERESI1nO2lIQAAEREki9yEIQAAAAATarpzIQAAAAASRmUxEAAAAAABEiIREAAAAAAAEREQAAAAAAAAAAAAERERERERERERERESNEREREMiERI2eJmZmYdkIRNq3e7d3dynISSN7//u7u24MiSd/+3My7qFIiWe/sl2VVQyISWd7aYyIiIRISWd7JQhERERISWd7JQRERERISWd7ZUiERERISWd7bdVVUMhISWe/turupdTISWe//7u7tyWISWe//7u7v7ZISSd/+yqve/sMiR83bhVac79MhJYmGQiNp3+MhEkRDERI3zuQhEREREREmvuQhABEREREmreQhAAAAAAEmvuQhARERABE3zuMhEkRDISNq3tMRJHmHVVet7sMRNpvLurze7aIRJZze7u7/23IRI2rO7//tt0EREjaJq7uoYyEAERI0RVVDIREAABERIiIhERAAAAAAAAAAAAAAAAAAERERAAAAAAASI0RDIQEAABE1aJmHZCEAACR6zd3cuWEAAUjO//7u7JEAE3vv/tzN3JIRJZ3uuXZniHIRR77shDIjRUISWd7ZUhERERITa+23MQAAAAITjO2mMhERAAIUjO2nVVVDIQElnf25mrupZCIlrf7cze7tt0Ilrf/t3e7+23M2rf/tuqve/aM2vf/rhmet7sQ2rf/aYzRr3tQ2rf/IQhJJztQ1rf/IQRE4zuQ1nf7HMRE3zuQ0jP7IQRE4ztQjfO/ZQhJJ3tQiat/rdDR73sMSSM79p2it7rMRNZ3u27ze7JMRE2re7u7+yWIQEUet7//sljEAASNXmqqXUxEAABEjNEQyEQEAAAARERERAAAAAAAAAAAAAAAAARERERERERABEjREREREQyERNXiZmZmZh1ETWL3d7u7u3JIjat7u7v///sITWLzd3e7//8ISNGd4iJve/sIREiMzRWnO/rIRERESI1nO7ZIRAAAAElrO63IRAAAAE3vf2VIRAAAAJIzuxzIRAAABNq3+pSIQAAACSL78hBIQAAASWd7rYhIQAAAUe+7ZUQIQAAAlnP7HMQMRAAE2vv2mIQMRABFIzvyEEAMhABJa3+pjEAQhASR779lCAAQhATWd/rcxAAMREUe+/aUhAAMRElne7IQQAAMRE2rf2mIQAAMRE3zuyEEAAAMRJIztpiEAAAMRJIvLhBAAAAIRE1eHQhAAAAEQESMzIQAAAAEAABERAAAAAAAAAAAAAAAAAAAAAAEREREREREQABEjREQzIRERESRXiZh2QyEREkes3d3LljIRJHve7u7uyWISNq3u3c3u7JIjWM7sqIm97rMjad7JZVac7sM0eu23QzR63tM0e+2mMiNp3tM0eu2nMiNq3tIkat64UzWL7sIjWM7bh3it7rISR77uy7ze7aESNq3//u7/7IERNa3/////7IESNr7/7u7/7ZETWM7ty6ve7rEket7Kh2ec7sI1nO2nUzR6ztI2reyVIiJYveJHreyEIRJHveJHre2FIRJIvuNGnO2nQzRq3uM1i+7Kdmec7tQ0ad7tuqvO7sUzR73u7t7u7ZUyJHre7/7tyWQhEkeavMu5hkMRESNWZ3ZlQyIRABIjMzMyIRAAAAAAAAAAAAAAAAABEREQAAAAABEjREMhAAAAASRomph1IQAAE2ne7+7bdBAAJa3////+tzABSN7u3M3u2lECWu7rh3re7IETfP7HQza97qEUnf2VIRSd7sEVre2DEROM78EVrexzERN879EVre1zEROM79EUne2UIRSd/9AUjP62MjWt/+ATfP7admnO/+ECWu/uy7zv/+EBON7/7d7u/9EBJIve7t3d79EQEkerzLqs7tIQARNWd2aL3sIRAAESIiR63sIRAAAAERN73rIRAREQESWc7aIRI1QyIkfN7IISRpl1Vove2mISWMy7q83uyDISWM3d3e7shRIRNq3u7u3IUgIRJGm8zLl0IQERESNFVUMhEAEAABESIhEQAA";
        const string Bold = "AAAAAAAAAAAAAAAAABERAAAAAAAAEjRDIQAAAAASRoiHZCAAAAE2rN7tymMQAANq7////rcwACWu//7u/+piADjf/8qs7/2EEVrv/YZo3/6lEmv/+1M1vv/HE3z/6DETnv/IJI3/xyASff/ZJJ3/thACfP/ZJa7/tRACa+/qJa7/pRABa+/qJq7+pRABW+/rJr7+pRABW+/rJq7+pRABW+/rJa7/pRABa+/qFa7/tRABa+/qFZ3/thACbP/ZFJ3/xyACfP/ZE4z/2DETjf/IEmv/+lIlrv/HElrv/IZo3/6lEUjf/su8//2EISau/////+piIRR77////rdBIAFHve7u23QQEAATaJmZhkEAAAABI0RDMhAAAAAAAREREAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAESEQAAAAAAASRVUxAAAAABJHm7l0EAAAATWM7/2lIAAAJHre//62IAABN73v//7HMAEBSM3v//7HMAEBN6vN7/7HMAEAJWeK3/7HMAEAEjNYvv7HMAEAARE2vv7HMAAAAAAmrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMAAAAAAVrv7HMQAAAAEmvv7IQgAAASNZ3//qdCEAE1ec7//9qFEBJpvO///+25ERN6zv////7aERN6zd7u7u3KEAJGeJmZmZh2AAESM0REREMyAAARERIiIhERAAAAAAAAAAAAAAAAAREREAAAAAABI0REMhAAAAEjVoiIdTIQABNoq83dynUhASWc7u///slSATat7t3v/+yEESacy5m9//6lECR4hlVp3//HEBI0MiI2rv/YEAAREREUjf/YEAAAAAATjf/YEAAAAAAUjf/HEAAAAAAlrv62AAAAAAE3vv2VAAAAAAJZ3+tzAAAAABN8/9lSAAAAASau/rcxAAAAAlnf/IQgAAAAFIzv2mIQAAABNr7+tzEAEAACWd/8hCAAEAAkjP/qYxAAEAFHz//YUxEAEBJq7//ZZUMyEBSN///rqYhkESWu///+3dynESWu/////+7JERSc7u7u7u24ABJXiIiIiIdkAAESMzMzMyIhAAAAEREREREAAAAAAAAAAAAAAAAAERIhERAAAAARJEVUMiEAAAE0Z4mYdkIQABN5vN3dy4UhACat7////slSATfO7t3v/+yEADasu6q9//6mACR4dlV53/+3ABI0MyI2vv/IAAAREREkrf/IAAAAERElrv/IAAAAERJHzv63AAABI1aL7/2VAAACR5rO/+x0AAATes7v/9pjAAAUi9///9pjAAATab3v/+yEAAABNXis7/6mAAABEjRozv/IAAABERI1nf/ZAAABEREjjP/aAAARERETjP/aABIzMhElnf/aESR3ZlVozv/ZEkerupms7//IIljO7t3v//2WIke+/////9pjIjWb3u7u7KcxERJXiZqph1MRAAESM0REMyEQAAABEREREREAAAAAAAAAAAAAAAAAAAAAARAAAAAAAAABIiEQAAAAAAETVlQhAAAAABJHqpdBAAAAARN73sljAAAAATat/+tzAAAAEUje/+x0EAAAEnvv//x0EAAAFJ3///yEEAABNr7///yEEAASWd7///yEEAAUi+7u//yEEAElre7N7/yEAAE3zuy87vyEABJZ3tqa3vyEACSL7rh53vyEATat7ZZp3vyEAUje/ZZp3/2VAmrv/qib7/6nE3z//9zO///ZFJ3////////rFJ3////////8FHve7u7v///8E1eau7vO///aIjRVZmec7/63IREiIzRp3v2WIRERERJIzuyFIQAAAAE2q7ljEAAAAAATZ2UyAAAAAAARIyIRAAAAAAABEREQAAAAAAAAAAAAAAAAAAAAAAAAAAABESIiIhEQAAEjRVVVVVQxAAJXmaqqqphkABSM3u7u3dyWACa//////u23ACfP//7t3cuWECff//yZiIdjECjf/9hUREMhECjf/rUhEQAAESjf/aUhAAAAESjf/rZDMiEAECjf/9l3dlMgACjf//3MzKhjACjf//////2mACjf///u///qACfP//7d7//8EBWc3Ll4vv/+EBRomGQje+/+EQI0QyERSM/+EQASIQABN8/+EQAAAAABOM/+EQAREAACWd/+IRJFRDIke+/+IRR4mHZovf/9ISWc3cy97//7ISWd7//////IERSL7v///+yFERNYve7u7bhSEQEkV4iIh1QhEAAREiMzMhEAAAAAAAAAAAAAAAAAAAAREQAAAAAAABJFVCEAAAAAE1eZmXUyAAACac7//uymAAAlrv////7ZAAFI3//svN7JABN8//2oeKunABWu/9lUNFZkACbP/qUhESIhACff/YMAAAAAADjv/HMREQAAEUnv7IVFVDIQEVnv7KmZqYYxElrv/t7v/ttzEmvv//////6mAmv///7c7//YAmv//9uIrv/aAmv//6Ujau/rAlr//oIBOM/sAVrv/nEAJr7sAUnv/XEAJr7sADnv/nEAJ7/sADjv/pMRSN/rACfP/8dEe+/qABWu/+uYvv/ZEBN7//7t7/63EAFIz////+2VEAAUjO///shSEAABR5q7unQgAAAAAiMzMhAAAAAAAAAAAAAAAAABERERERERAAARERERERERABEjMzMzNEMzARNWeIiIiIh2ATWb3e7u7u7aETe+///////9ETe+7//////+ESWc3u7v///+ERNomaq87//9EBE0RVZ53//sEAARIjNYzv/rEAABESNZ3v7ZAAAAESNq7v63AAAAASN87u2VAAAAASWe/+xzAAAAATfP/9pSAAAAAlnv/sgxAAAAAmv//qUhAAAAE43//YQQAAAAFa7//GIQAAABJ8//6kEAAAABSe//2DEAAAASa//+tiAAAAETjf/9lBAAEAElrv/8cxAAERE3zv/qUhAAIRJZ3u7YQhAAIhJq3u2mIQAAIhJZzcpjEQAAIRI1eHYyEAAAEREjREMhEAAAERERIiEQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEREQAAAAAAESNEQyERAAABNWiZh2QxAAAkes7u7cpkAAFHvf////6nAAJq3v/u7//aABOd7u2qvf/9ABW+79pleu/+ABXP/rdDSN/+ACbP/qYiN8/+ABW+/qYyR8/+ABSu/shUad/+ABOd/+uYnP/8AAJ77//c3//qAAJq7//////ZAAJZ3//////IAAJq7//u///ZABSc7+27zf/8ACW+/sl2et/+ATff/ZYzRq7+AUjv7HQiJZ3/AUjv7HMRJI3/AUjv/IQiNq3/ATff/rhVaM/+ESW+/9uZrO/+ERSd7u7d3v/8ERJq3v/+//7JEAE1i97u7tuFAAASRomqqYZCAAABI0VVVEMhAAAAAAAAAAAAAAAAAAAAAAAAAAAAABESEQAAAAAAASRVVDEQAAABJGiaqHUxAAACWL3u7cpzAAAlnO////62AAE4z//+7//qAAFb7/7KrP/tEBJs/+uGad/uERN9/9hTN7/+EROO/rcxJa/+ERSO/rYxJa/+EBSO/rcyJa/+ABOO/9hTNr/+ABN9/+uFaM//ABJs/+3KrO//AAFK7//+7///AAA3vv//////AAAUe97u7u/+AAACR5u7u87+AAAAE0ZmeK3+AAAAARIiNq7+AAABERERNq/+AAATQzIjWM/tAAE2iHZnnO/sERFJvMu83v/pERJa3/7v//62ERFJ3v///+yEERE2nN7u7adCAAATVomZh1MhAAABIjNEMyEQ";
    }

    public partial class MainWindow
    {
        // "8 min", or "about 8 min" when nobody read the length (it is worked out from the match's start, or your usual)
        internal static string Mins303(object r) { return (J.N(r, "durq") == 1 ? "about " : "") + Math.Round(J.N(r, "dur") / 60) + " min"; }
        // your row on the reading: confirmed, or your exact name with nothing in doubt; -1 = not known
        internal int MyRow303() { if (curRows == null || myRowIdx < 0 || myRowIdx >= curRows.Count) return -1; var r = curRows[myRowIdx]; return myRowConfirmed || myRowNamed && r.Low.All(x => x == "name") && r.HeroId != "" ? myRowIdx : -1; }
        // The reading as one of your games. "" = saved, else why not.
        internal string ScreenGame303(string savedId, out string code)
        {
            code = ""; int mi = MyRow303(); if (mi < 0) return "Confirm your line to add it to your games."; var me0 = curRows[mi]; string res = curResult == "Victory" ? "win" : curResult == "Defeat" ? "loss" : curResult == "Draw" ? "draw" : "";
            if (res == "" || me0.HeroId == "" || me0.K < 0 || me0.D < 0 || me0.A < 0) return "It isn't in your games: the result, your hero or your K/D/A is missing.";
            var rd = curRead ?? new MatchRead(); double now = Own303.Unix(DateTime.Now), end = double.IsNaN(rd.EndT) ? now : rd.EndT; bool sure = rd.TimeSure; string mid = rd.MatchId ?? "", map, mode; Own303.FromId(mid, J.G(D, "mapIds"), out map, out mode);
            var maps = J.A(D, "maps"); string seen = Own303.MapIn(rd.Info, maps.Select(x => J.S(x, "n"))); if (seen != "") map = seen; string type = J.S(maps.FirstOrDefault(x => J.S(x, "n") == map), "mode"), hero = H4(me0.HeroId);
            double dur = rd.DurSec; var recent = J.A(J.G(D, "player"), "recent"); double made = Own303.Made(mid), before = Own303.Before(mode, type);
            // the game may be in the list already, by a collector file or a site: then this reading only adds to it
            var have = InboxMatchesRead(); object same = mid != "" ? null : Own303.Same(recent.Where(x => !J.S(x, "id").StartsWith("inbox:")).Concat(have.Values), hero, me0.K, me0.D, me0.A, end, sure ? 600 : 36 * 3600);
            if (same != null) { end = J.N(same, "t"); sure = true; string id = J.S(same, "matchId"); if (id == "" && matchIdOk.IsMatch(J.S(same, "id"))) id = J.S(same, "id"); mid = id; if (mode == "") mode = J.S(same, "mode"); if (map == "") map = J.S(same, "map"); if (double.IsNaN(dur)) dur = J.N(same, "dur"); }
            bool guess = double.IsNaN(dur) || dur <= 0;
            if (!double.IsNaN(made)) { if (guess && sure && end - made - before >= 60 && end - made - before <= 2400) dur = Math.Round(end - made - before); }
            if (double.IsNaN(dur) || dur <= 0) dur = Own303.Median(recent.Where(x => mode == "" || J.S(x, "mode") == mode).Select(x => J.N(x, "dur"))); if (double.IsNaN(dur) || dur <= 0) dur = 600;
            if (!double.IsNaN(made) && !sure) { end = Math.Min(now, made + before + dur); sure = true; }
            Func<PlayerRow, bool, Dictionary<string, object>> row = (r, own) => { var o = new Dictionary<string, object> { { "isMe", own }, { "team", r.Team }, { "heroIds", r.HeroId == "" ? new object[0] : new object[] { H4(r.HeroId) } } }; foreach (var kv in new[] { new KeyValuePair<string, long>("kills", r.K), new KeyValuePair<string, long>("deaths", r.D), new KeyValuePair<string, long>("assists", r.A), new KeyValuePair<string, long>("damageDealt", r.Damage), new KeyValuePair<string, long>("healingGiven", r.Healing), new KeyValuePair<string, long>("damageBlocked", r.Blocked) }) if (kv.Value >= 0) o[kv.Key] = (double)kv.Value; return o; };
            var match = new Dictionary<string, object> { { "endedAt", DateTimeOffset.FromUnixTimeSeconds((long)end).ToString("o", CultureInfo.InvariantCulture) }, { "mode", mode == "" ? "Other" : mode }, { "map", map }, { "result", res }, { "durationSec", Math.Round(dur) } }; if (mid != "") match["matchId"] = mid; if (rd.ReplayId != "") match["replayId"] = rd.ReplayId;
            var lob = curRows.Count == 12 ? Timeline206.FromLobby(curRows.Select((r, i) => (object)row(r, i == mi)).ToArray()) : null;
            var mine = row(me0, true); if (me0.Final >= 0) mine["finalHits"] = (double)me0.Final;
            code = SaveInboxMatch(new IngestResult { Ok = true, Source = Own303.Source, Kind = "ocr", Confidence = 0.5, Match = match, Me = mine, Replay = lob, Sure = myRowConfirmed || rd.MyRow != mi ? null : Own303.Sure(rd.MyConf.ToDictionary(x => x.Key, x => (object)x.Value)) });
            if (code != "saved" && code != "upgraded" && code != "filled" && code != "dup") { string bad = code; code = ""; return "It couldn't be added to your games: " + bad; }
            if (code == "saved")
            {   // what this record is: whose it was (Undo takes it out again), a length or a time nobody read
                var all = InboxMatches(); var e = all.Values.OfType<Dictionary<string, object>>().FirstOrDefault(x => J.S(x, "name") == Own303.Source && Math.Abs(J.N(x, "t") - Math.Floor(end)) < 1 && J.S(x, "hero") == hero);
                if (e != null) { e["screen"] = savedId; if (guess) e["durq"] = 1; if (!sure) e["typed"] = true; if (!SelfTest || inboxMatchesTest != null) WriteJsonFile(InboxMatchesPath, all, false, true); }
                NewGameIn206();
            }
            if (code != "dup") ScheduleLocalRebuild(FastRebuildSecs, "Your new game is in ✔");
            return "";
        }
        // Undo / Delete of a saved reading takes its game out too, while nothing better has replaced it
        internal int DropScreenGame303(string savedId)
        {
            if (string.IsNullOrEmpty(savedId) || SelfTest && inboxMatchesTest == null) return 0; var all = InboxMatches(); var l = all.Where(kv => J.S(kv.Value, "screen") == savedId && J.S(kv.Value, "name") == Own303.Source).Select(kv => kv.Key).ToList(); if (l.Count == 0) return 0;
            foreach (var k in l) all.Remove(k); WriteJsonFile(InboxMatchesPath, all, false, true); own206 = null; ScheduleLocalRebuild(FastRebuildSecs, "Game taken out"); return l.Count;
        }

        // ------------------------------------------------------------ what you added to a game stays with it
        // pure: moves store["inbox:..."] to the id the same game has in the list now; what is already there wins. Returns how many moved.
        internal static int Rekey303(Dictionary<string, object> store, Dictionary<string, object> inbox, object[] recent)
        {
            if (store == null) return 0; int n = 0;
            foreach (var id in store.Keys.Where(k => k.StartsWith("inbox:")).ToList())
            {
                if (recent.Any(x => J.S(x, "id") == id)) continue; object e; if (!inbox.TryGetValue(id.Substring(6), out e)) e = null;
                string mid = J.S(e, "matchId"), hero = J.S(e, "hero"); double t = J.N(e, "t"); if (e == null) { var p = id.Split(':'); if (p.Length == 4 && p[1] == "t" && double.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out t)) hero = p[3]; else continue; }
                var row = recent.FirstOrDefault(x => mid != "" && J.S(x, "id") == mid) ?? recent.FirstOrDefault(x => Math.Abs(J.N(x, "t") - t) <= 120 && (H4(J.S(x, "h")) == hero || e != null && !double.IsNaN(J.N(e, "k")) && J.N(x, "k") == J.N(e, "k") && J.N(x, "d") == J.N(e, "d") && J.N(x, "a") == J.N(e, "a")));
                string to = J.S(row, "id"); if (to == "" || to == id) continue; object old; var from = store[id];
                if (!store.TryGetValue(to, out old)) store[to] = from; else { var a = old as Dictionary<string, object>; var b = from as Dictionary<string, object>; if (a != null && b != null) foreach (var kv in b) if (!a.ContainsKey(kv.Key)) a[kv.Key] = kv.Value; }
                store.Remove(id); n++;
            }
            return n;
        }
        internal void KeepWithGame303()
        {
            var recent = J.A(J.G(D, "player"), "recent"); if (recent.Length == 0) return; var inbox = InboxMatchesRead();
            if (Rekey303(ReplaySaved, inbox, recent) > 0) SaveReplays(); if (Rekey303(PartyTags(), inbox, recent) > 0) SaveParty(); if (Rekey303(HeroFixes(), inbox, recent) > 0) SaveHeroFixes();
            var mo = LoadMoments(); if (Rekey303(mo, inbox, recent) > 0) WriteJsonFile(MomentsPath, mo, badFiles.Contains(MomentsPath), true);
        }

        // ------------------------------------------------------------ self-test
        void Own303SelfTests(Action<string, Action> step)
        {
            step("3.0.3 how sure each number is: kept with the game, named only when one is in doubt", () =>
            {
                string js = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"collector\",\"kind\":\"ocr\",\"confidenceDetail\":{\"frames\":4,\"fields\":{\"kills\":0.97,\"deaths\":0.62,\"damageDealt\":0.7,\"hero\":0.1,\"assists\":7}}},\"match\":{\"endedAt\":\"2026-12-18T10:00:00-05:00\",\"mode\":\"Quick Play\",\"result\":\"win\",\"durationSec\":600},\"me\":{\"heroIds\":[\"1036\"],\"kills\":5,\"deaths\":6,\"assists\":1,\"damageDealt\":9000}}";
                var r = ExternalIngestSource.Validate(js, ""); if (!r.Ok || r.Sure == null || r.Sure.Count != 3 || r.Sure["d"] != 0.62) throw new Exception("not read: " + r.Why);
                var e = new Dictionary<string, object>(); AddCaptureParts(e, r); if (Own303.Doubt(e) != "deaths (62% sure), damage (70% sure)") throw new Exception("doubt: " + Own303.Doubt(e));
                r = ExternalIngestSource.Validate(js.Replace("\"kills\":5", "\"confidence\":{\"kills\":0.5},\"kills\":5"), ""); if (!r.Ok || r.Sure.Count != 1 || r.Sure["k"] != 0.5) throw new Exception("me.confidence");
                if (Own303.Doubt(null) != "" || Own303.Doubt(new Dictionary<string, object> { { "cf", new Dictionary<string, object> { { "k", 0.95 } } } }) != "") throw new Exception("a sure line raised a doubt");
                if (Mins303(new Dictionary<string, object> { { "dur", 610.0 }, { "durq", 1 } }) != "about 10 min" || Mins303(new Dictionary<string, object> { { "dur", 610.0 } }) != "10 min") throw new Exception("length");
            });
            step("3.0.3 own match list: the match ID, its map and mode, the length and the map's name off the end screen", () =>
            {
                Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
                string id = "5517723_1797567105_1267100_11001_11"; double now = 1797567105 + 900;
                eq("id", Own303.MatchIdIn("UID: 123456789 | " + id, now), id); eq("spaces", Own303.MatchIdIn("UID: 123456789 | " + id.Replace("_", " _ "), now), id); eq("old", Own303.MatchIdIn("| " + id, now + 90000), ""); eq("future", Own303.MatchIdIn("| " + id, now - 9000), ""); eq("none", Own303.MatchIdIn("Replay ID 105764114413", now), "");
                var ids = new Dictionary<string, object> { { "Competitive", new Dictionary<string, object> { { "1267", "Hall Of Djalia" } } } }; string map, mode; Own303.FromId(id, ids, out map, out mode); eq("map", map + "/" + mode, "Hall Of Djalia/Competitive"); Own303.FromId(id.Replace("1267", "9999"), ids, out map, out mode); eq("unknown", map + mode, "");
                eq("clock", Own303.ClockIn("10:07"), 607); eq("clock with hours", Own303.ClockIn("00:11:50"), 710); eq("clock O", Own303.ClockIn("9:O3"), 543); eq("no clock", double.IsNaN(Own303.ClockIn("12 90")), true); eq("name", Own303.MapIn("WAKANDA - HALL OF DJALIA CONVERGENCE", new[] { "Krakoa", "Hall Of Djalia" }), "Hall Of Djalia");
            });
            step("3.0.3 own match list: a scoreboard with your name becomes one game, once, without names; Undo takes it out", () =>
            {
                var kr = curRows; var kd = curRead; string ks = curStamp, ke = curResult; var kh = histPathTest; int ki = myRowIdx; bool kc = myRowConfirmed, kn = myRowNamed; var kt = inboxMatchesTest; string dir = Path.Combine(Path.GetTempPath(), "timestream-selftest-own-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(dir);
                try
                {
                    histPathTest = Path.Combine(dir, "screen.json"); inboxMatchesTest = Path.Combine(dir, "inbox.json"); double now = Own303.Unix(DateTime.Now);
                    Func<bool, string, MatchRead> put = (named, mid) => { curRows = Enumerable.Range(0, 12).Select(i => new PlayerRow { Team = i < 6 ? 0 : 1, Name = "Secret" + i, HeroId = heroes[i].Id, K = 20 + i, D = 3, A = 2, Damage = 5000 + i, Healing = 0, Blocked = -1 }).ToList(); curResult = "Victory"; myRowIdx = 7; myRowConfirmed = false; myRowNamed = named; return curRead = new MatchRead { Rows = curRows, ReplayId = "999000111", MatchId = mid, EndT = now, TimeSure = true }; };
                    string code; put(false, ""); if (ScreenGame303("x", out code) == "" || InboxMatches().Count != 0) throw new Exception("a row nobody knows became your game");
                    put(true, ""); curRows[7].Low.Add("k"); if (ScreenGame303("x", out code) == "") throw new Exception("a doubtful row became your game");
                    put(true, "").DurSec = 611; string sid = SaveCurrentId(); var all = InboxMatches(); if (all.Count != 1) throw new Exception("not in your games: " + all.Count); var e = all.Values.First();
                    if (J.N(e, "k") != 27 || J.N(e, "dur") != 611 || J.S(e, "out") != "win" || J.S(e, "hero") != H4(heroes[7].Id) || J.S(e, "screen") != sid || J.G(e, "durq") != null || J.G(e, "typed") != null || J.A(e, "lob").Length != 12 || J.N(J.G(e, "ln"), "dmg") != 5007) throw new Exception("fields");
                    if (File.ReadAllText(inboxMatchesTest).Contains("Secret")) throw new Exception("a name was kept");
                    put(true, ""); if (ScreenGame303("y", out code) != "" || code == "saved" || InboxMatches().Count != 1) throw new Exception("counted twice: " + code);
                    if (DropScreenGame303("other") != 0 || DropScreenGame303(sid) != 1 || InboxMatches().Count != 0) throw new Exception("Undo");
                    // a picture from yesterday: the match ID says when; without it the time is only a guess
                    double made = Math.Floor(now) - 80000; string id = "5517723_" + made.ToString("0", CultureInfo.InvariantCulture) + "_9999100_11001_11"; var r = put(true, id); r.TimeSure = false; if (ScreenGame303("z", out code) != "") throw new Exception("by id"); e = InboxMatches().Values.First(); if (J.S(e, "matchId") != id || J.N(e, "t") < made + 90 || J.N(e, "t") > made + 3000 || J.N(e, "durq") != 1) throw new Exception("time by id: " + J.N(e, "t"));
                    File.Delete(inboxMatchesTest); put(true, "").TimeSure = false; ScreenGame303("w", out code); e = InboxMatches().Values.First(); if (!(J.G(e, "typed") is bool)) throw new Exception("a guessed time isn't marked");
                }
                finally { curRows = kr; curRead = kd; curStamp = ks; curResult = ke; histPathTest = kh; myRowIdx = ki; myRowConfirmed = kc; myRowNamed = kn; inboxMatchesTest = kt; own206 = null; try { Directory.Delete(dir, true); } catch { } }
            });
            step("3.0.3 own match list: tags and notes move along when a game gets its match ID", () =>
            {
                Func<object[], object> row = a => new Dictionary<string, object> { { "id", a[0] }, { "t", a[1] }, { "h", a[2] }, { "k", 5.0 }, { "d", 1.0 }, { "a", 2.0 } };
                var recent = new[] { row(new object[] { "m1", 1000.0, "1036" }), row(new object[] { "m2", 5000.0, "1015" }), row(new object[] { "inbox:t:9:1036", 9000.0, "1036" }) };
                var inbox = new Dictionary<string, object> { { "a", new Dictionary<string, object> { { "matchId", "m2" }, { "t", 5000 }, { "hero", "1036" } } } };
                var st = new Dictionary<string, object> { { "inbox:t:1060:1036", new Dictionary<string, object> { { "note", "mine" } } }, { "inbox:a", new Dictionary<string, object> { { "note", "old" }, { "star", 1 } } }, { "m2", new Dictionary<string, object> { { "note", "new" } } }, { "inbox:t:9:1036", 1 }, { "inbox:t:7000:1036", 2 } };
                if (Rekey303(st, inbox, recent) != 2 || J.S(J.G(st, "m1"), "note") != "mine" || J.S(J.G(st, "m2"), "note") != "new" || J.N(J.G(st, "m2"), "star") != 1 || st.Count != 4 || !st.ContainsKey("inbox:t:9:1036") || !st.ContainsKey("inbox:t:7000:1036")) throw new Exception("moved wrong: " + string.Join(", ", st.Keys)); if (Rekey303(st, inbox, recent) != 0) throw new Exception("moved twice");
            });
        }
    }
}
