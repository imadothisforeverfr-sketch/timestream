// Timestream - end-of-match screen reader (screen pixels only).
// Reads ONE picture of the post-match scoreboard with Windows' built-in OCR (Windows.Media.Ocr). Nothing here touches the
// game: no process access, no memory, no hooks, no game files, no NetEase servers, no overlay. The picture is a plain
// copy of what the monitor shows (or a screenshot file the user opens), and it stays in memory.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RivalsCompanion
{
    public class OcrWord
    {
        public string Text; public double X, Y, W, H;
        public double Cx { get { return X + W / 2; } }
        public double Cy { get { return Y + H / 2; } }
        public double R { get { return X + W; } }
    }

    public class PlayerRow
    {
        public int Team;                                   // 0 = top block, 1 = bottom block
        public string Name = "", HeroId = "", Uid = "";
        public string NameAlt;                             // the other reading of the name (full-frame vs cell re-read), shown as a one-click suggestion
        public int K = -1, D = -1, A = -1, Final = -1;     // Final = final hits, only read by shape (Own303.cs)
        public long Damage = -1, Healing = -1, Blocked = -1;
        public HashSet<string> Low = new HashSet<string>(); // fields to double-check: name, hero, k, d, a, damage, healing, blocked
        public Rectangle IconRect; public float[] Icon; public Bitmap IconBmp;
        public double[] Hist;                              // colour fingerprint of the portrait (for learning and guessing heroes)
        public bool Guessed;                               // HeroId is only a guess (always also Low "hero")
    }

    public class MatchRead
    {
        public List<PlayerRow> Rows = new List<PlayerRow>();
        public string Result = "";                         // Victory / Defeat / Draw / ""
        public string ReplayId = "";                       // the "Replay ID: 105764114413" under the scoreboard, digits only, or ""
        public bool MarkerSeen;                            // one of the "this is the end screen" words was on screen
        public string Note = "";
        public int Width, Height;
        public string StatOrder = "";
        public string MatchId = "", Info = ""; public double DurSec = double.NaN;   // 3.0.3 (Own303.cs): the ID line, the text at the top right, the match length
        public Dictionary<string, double> MyConf = new Dictionary<string, double>();   // your row: how sure each number is, 0..1
        public int MyRow = -1;                                                      // the row the game highlights as yours
        public double EndT = double.NaN; public bool TimeSure;                      // when the match ended, unix; sure = read as it ended
        public List<string> Log = new List<string>();
    }

    public class ReadOptions
    {
        public double Now = double.NaN;                                       // unix time of the picture: a match ID from another day is a misread. NaN = not known
        public string[] StatOrder = { "damage", "healing", "blocked" };       // used when the header can't be read
        public string[] Markers = { "MEDALS", "FINAL HITS" };                 // ALL of these words must be on screen for it to count as the end-of-match scoreboard
        public Func<float[], KeyValuePair<string, double>> HeroMatcher;       // icon descriptor -> (hero id, similarity 0..1)
        public double HeroMin = 0.80;
        public Func<double[], Dictionary<string, double>> HeroScores;           // hero id -> likeness of a portrait's colour fingerprint; used when no learned icon matches (row stays "check")
        public bool Verify = true;                                             // second pass: re-read every cell, enlarged
    }

    public static class ScreenReader
    {
        // ------------------------------------------------------------ OCR
        public static string OcrError()   // null when Windows OCR works on this PC
        {
            try { return WinOcr.Init(); } catch (Exception ex) { return "Windows text recognition isn't available (" + ex.Message + ")"; }
        }

        public static List<OcrWord> Ocr(Bitmap bmp)
        {
            try { return WinOcr.Run(bmp); } catch (Exception) { return new List<OcrWord>(); }
        }

        // Full-frame words with coordinates in the ORIGINAL picture's pixels. Big pictures are shrunk to the OCR engine's size limit.
        static List<OcrWord> OcrFull(Bitmap shot)
        {
            int max = 2400; double f = Math.Min(1.0, (double)max / Math.Max(shot.Width, shot.Height));
            Bitmap use = shot; bool own = false;
            if (f < 1.0) { use = Resize(shot, (int)(shot.Width * f), (int)(shot.Height * f)); own = true; }
            try
            {
                var ws = Ocr(use);
                foreach (var w in ws) { w.X /= f; w.Y /= f; w.W /= f; w.H /= f; }
                return ws;
            }
            finally { if (own) use.Dispose(); }
        }

        public static Bitmap Resize(Bitmap src, int w, int h)
        {
            var b = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(src, 0, 0, b.Width, b.Height); }
            return b;
        }

        // crop -> enlarge -> grey -> stretch contrast -> (optionally) black/white; text comes out dark on white
        public static Bitmap Prep(Bitmap src, Rectangle r, int scale, int mode)
        {
            r.Intersect(new Rectangle(0, 0, src.Width, src.Height));
            if (r.Width < 3 || r.Height < 3) return null;
            int pad = 10, w = r.Width * scale, h = r.Height * scale;
            var dst = new Bitmap(w + 2 * pad, h + 2 * pad, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.Clear(src.GetPixel(r.Left, r.Top));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(pad, pad, w, h), r, GraphicsUnit.Pixel);
            }
            var bd = dst.LockBits(new Rectangle(0, 0, dst.Width, dst.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int n = bd.Stride * bd.Height; var px = new byte[n]; Marshal.Copy(bd.Scan0, px, 0, n);
            var gray = new byte[dst.Width * dst.Height]; var hist = new int[256];
            for (int y = 0; y < dst.Height; y++)
                for (int x = 0; x < dst.Width; x++)
                {
                    int i = y * bd.Stride + x * 4; int v = (px[i + 2] * 299 + px[i + 1] * 587 + px[i] * 114) / 1000;
                    gray[y * dst.Width + x] = (byte)v; hist[v]++;
                }
            int total = gray.Length, acc = 0, lo = 0, hi = 255;
            for (int v = 0; v < 256; v++) { acc += hist[v]; if (acc >= total * 0.02) { lo = v; break; } }
            acc = 0; for (int v = 255; v >= 0; v--) { acc += hist[v]; if (acc >= total * 0.02) { hi = v; break; } }
            if (hi - lo < 16) { hi = Math.Min(255, lo + 16); lo = Math.Max(0, hi - 16); }   // a near-white crop has lo = 255: keep hi - lo > 0
            for (int k = 0; k < gray.Length; k++) gray[k] = (byte)Math.Max(0, Math.Min(255, (gray[k] - lo) * 255 / (hi - lo)));
            // Otsu threshold
            var h2 = new int[256]; foreach (var gv in gray) h2[gv]++;
            double sum = 0; for (int t = 0; t < 256; t++) sum += t * h2[t];
            double sumB = 0, wB = 0, best = -1; int thr = 128;
            for (int t = 0; t < 256; t++) { wB += h2[t]; if (wB == 0) continue; double wF = total - wB; if (wF == 0) break; sumB += t * h2[t]; double mB = sumB / wB, mF = (sum - sumB) / wF; double bv = wB * wF * (mB - mF) * (mB - mF); if (bv > best) { best = bv; thr = t; } }
            long brightCount = 0; foreach (var gv in gray) if (gv > thr) brightCount++;
            bool textBright = brightCount < total / 2;       // text is the smaller part of the picture
            for (int y = 0; y < dst.Height; y++)
                for (int x = 0; x < dst.Width; x++)
                {
                    int g0 = gray[y * dst.Width + x]; int o;
                    if (mode == 1) o = ((g0 > thr) == textBright) ? 0 : 255;
                    else o = textBright ? 255 - g0 : g0;
                    int i = y * bd.Stride + x * 4; px[i] = px[i + 1] = px[i + 2] = (byte)o; px[i + 3] = 255;
                }
            Marshal.Copy(px, 0, bd.Scan0, n); dst.UnlockBits(bd);
            return dst;
        }

        // ------------------------------------------------------------ numbers
        static readonly Regex Triple = new Regex(@"^(\d{1,3})\s*[/|\\]\s*(\d{1,3})\s*[/|\\]\s*(\d{1,3})$");

        // OCR digit repairs, then digits only. "12,345" -> 12345, "12.3K" -> 12300. Returns -1 when it isn't a number.
        public static long CleanNum(string t)
        {
            if (string.IsNullOrEmpty(t)) return -1;
            t = t.Trim();
            if (t.EndsWith("%")) return -1;
            double mult = 1;
            if (t.EndsWith("K") || t.EndsWith("k")) { mult = 1000; t = t.Substring(0, t.Length - 1); }
            int digits = t.Count(char.IsDigit);
            if (digits == 0 || digits * 2 < t.Length) return -1;
            var sb = new StringBuilder(); bool dot = false;
            foreach (char c in t)
            {
                if (char.IsDigit(c)) sb.Append(c);
                else if (c == 'O' || c == 'o' || c == 'D' || c == 'Q') sb.Append('0');
                else if (c == 'l' || c == 'I' || c == '|' || c == '!' || c == 'i') sb.Append('1');
                else if (c == 'S' || c == 's') sb.Append('5');
                else if (c == 'B') sb.Append('8');
                else if (c == 'Z' || c == 'z') sb.Append('2');
                else if (c == '.' && mult > 1 && !dot) { sb.Append('.'); dot = true; }
            }
            if (sb.Length == 0) return -1;
            double v; if (!double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return -1;
            v *= mult; return v > 9999999 ? -1 : (long)Math.Round(v);
        }

        static bool IsNumeric(OcrWord w) { return CleanNum(w.Text) >= 0 || Triple.IsMatch(w.Text); }

        class Tok { public double Cx, L, R; public bool Kda; public long V = -1; public int K = -1, D = -1, A = -1; }

        // Joins "12 / 3 / 8" (separate words) into one KDA token and turns the other numeric words into number tokens.
        static List<Tok> Tokens(List<OcrWord> row, double medH)
        {
            var res = new List<Tok>(); var ws = row.OrderBy(w => w.X).ToList();
            for (int i = 0; i < ws.Count; i++)
            {
                var w = ws[i]; Match m = Triple.Match(w.Text);
                if (m.Success) { res.Add(new Tok { Cx = w.Cx, L = w.X, R = w.R, Kda = true, K = int.Parse(m.Groups[1].Value), D = int.Parse(m.Groups[2].Value), A = int.Parse(m.Groups[3].Value) }); continue; }
                // glue: digits and slashes that sit close together
                int j = i; var sb = new StringBuilder(w.Text); double right = w.R;
                while (j + 1 < ws.Count && ws[j + 1].X - right < medH * 1.2 && Regex.IsMatch(ws[j + 1].Text, @"^[\d/|\\]+$") && Regex.IsMatch(sb.ToString(), @"^[\d/|\\]+$"))
                { j++; sb.Append(ws[j].Text); right = ws[j].R; }
                if (j > i && (m = Triple.Match(sb.ToString())).Success)
                { res.Add(new Tok { Cx = (w.X + right) / 2, L = w.X, R = right, Kda = true, K = int.Parse(m.Groups[1].Value), D = int.Parse(m.Groups[2].Value), A = int.Parse(m.Groups[3].Value) }); i = j; continue; }
                long v = CleanNum(w.Text);
                if (v >= 0) res.Add(new Tok { Cx = w.Cx, L = w.X, R = w.R, V = v });
            }
            return res;
        }

        // ------------------------------------------------------------ the read
        // "REPLAY ID: 105764114413" in the upper-cased OCR text -> "105764114413". OCR's usual digit slips (O, I, L, S, B) are repaired.
        static readonly Regex ReplayRx = new Regex(@"REPLAY\s*I[D0]\s*[:;.]?\s*([0-9OILSB]{9,14})\b");
        public static string ReplayIdIn(string upper)
        {
            var m = ReplayRx.Match(upper ?? ""); if (!m.Success) return "";
            var d = new string(m.Groups[1].Value.Select(ch => ch == 'O' ? '0' : ch == 'I' || ch == 'L' ? '1' : ch == 'S' ? '5' : ch == 'B' ? '8' : ch).ToArray());
            return Regex.IsMatch(d, @"^\d{9,14}$") ? d : "";
        }

        // 3.0.3: the game paints your own row gold on lilac, which OCR reads badly or not at all. It is made white on dark first (Own303.cs),
        // and that row is you, whatever name it carries.
        public static MatchRead Read(Bitmap shot, ReadOptions opt)
        {
            double y; using (var plain = Own303.PlainOwnRow(shot, out y))
            {
                var r = ReadCore(plain ?? shot, opt, y); if (plain != null) { r.MyRow = r.Rows.FindIndex(q => Math.Abs(q.IconRect.Y + q.IconRect.Height / 2.0 - y) < Math.Max(8, q.IconRect.Height * 0.5)); r.Log.Add("own row at " + (int)y + ": row " + r.MyRow); }
                try { Digits303.Fill(shot, r); } catch (Exception ex) { r.Log.Add("shapes: " + ex.Message); }
                try { Own303.ReadFacts(shot, r, opt.Now); } catch (Exception ex) { r.Log.Add("facts: " + ex.Message); }
                
                return r;
            }
        }
        static MatchRead ReadCore(Bitmap shot, ReadOptions opt, double ownY)
        {
            var res = new MatchRead { Width = shot.Width, Height = shot.Height };
            Action<string> log = s => res.Log.Add(s);
            var words = OcrFull(shot); if (!double.IsNaN(ownY)) Own303.OwnWords(shot, ownY, words);
            log("OCR found " + words.Count + " words");
            if (words.Count == 0) { res.Note = "I couldn't read any text on that picture. If the game is in true fullscreen, switch it to Borderless in the game's video settings."; return res; }

            string all = string.Join(" ", words.Select(w => w.Text.ToUpperInvariant()));
            var mks = opt.Markers.Where(m => m.Trim().Length > 2).ToList();
            res.MarkerSeen = mks.Count > 0 && mks.All(m => all.Contains(m.Trim().ToUpperInvariant()));
            res.ReplayId = ReplayIdIn(all);
            if (all.Contains("VICTORY")) res.Result = "Victory"; else if (all.Contains("DEFEAT")) res.Result = "Defeat"; else if (all.Contains("DRAW")) res.Result = "Draw";
            else res.Result = ResultFromColour(shot);

            double medH = Median(words.Select(w => w.H).ToList());
            // group words into lines by vertical centre
            var lines = new List<List<OcrWord>>();
            foreach (var w in words.OrderBy(w => w.Cy))
            {
                var last = lines.Count > 0 ? lines[lines.Count - 1] : null;
                if (last != null && Math.Abs(w.Cy - last.Average(x => x.Cy)) < medH * 0.6) last.Add(w); else lines.Add(new List<OcrWord> { w });
            }
            // candidate player rows: at least 4 numbers (a/b/c counts as 3)
            var cand = new List<List<OcrWord>>(); var candTok = new List<List<Tok>>();
            foreach (var ln in lines)
            {
                var tk = Tokens(ln, medH); int cnt = tk.Sum(t => t.Kda ? 3 : 1);
                if (cnt >= 4 && cnt <= 10) { cand.Add(ln); candTok.Add(tk); }
            }
            log("candidate rows: " + cand.Count);
            if (cand.Count < 2) { res.Note = "I couldn't find the scoreboard rows. Open the end-of-match scoreboard and try again."; return res; }
            // if too many, keep the rows whose number-count is the most common
            if (cand.Count > 12)
            {
                int mode = candTok.GroupBy(t => t.Sum(x => x.Kda ? 3 : 1)).OrderByDescending(g => g.Count()).First().Key;
                for (int i = cand.Count - 1; i >= 0 && cand.Count > 12; i--) if (candTok[i].Sum(x => x.Kda ? 3 : 1) != mode) { cand.RemoveAt(i); candTok.RemoveAt(i); }
                while (cand.Count > 12) { cand.RemoveAt(cand.Count - 1); candTok.RemoveAt(candTok.Count - 1); }
            }
            int nr = cand.Count;
            var cy = cand.Select(r => r.Average(w => w.Cy)).ToList();
            var gaps = new List<double>(); for (int i = 1; i < nr; i++) gaps.Add(cy[i] - cy[i - 1]);
            double medGap = Median(gaps); if (medGap < 4) medGap = medH * 1.8;
            double rowH = Math.Min(medGap * 0.92, medH * 3.2); if (rowH < medH * 1.2) rowH = medH * 1.6;
            // team split at the biggest gap
            int split = nr;
            if (nr >= 4) { int bi = 1; for (int i = 1; i < nr; i++) if (gaps[i - 1] > gaps[bi - 1]) bi = i; if (gaps[bi - 1] > medGap * 1.35) split = bi; else split = nr / 2; }

            // columns: cluster number-token centres
            var all2 = candTok.SelectMany(t => t).OrderBy(t => t.Cx).ToList();
            bool hasKda = candTok.Count(t => t.Any(x => x.Kda)) * 2 >= nr;
            var singles = all2.Where(t => !t.Kda).ToList(); var kdas = all2.Where(t => t.Kda).ToList();
            var clusters = new List<List<Tok>>();
            foreach (var t in singles)
            {
                if (clusters.Count > 0 && t.Cx - clusters[clusters.Count - 1].Average(x => x.Cx) < medH * 1.5) clusters[clusters.Count - 1].Add(t); else clusters.Add(new List<Tok> { t });
            }
            // a real column has a number in at least a third of the rows
            clusters = clusters.Where(c => c.Count * 3 >= nr).ToList();
            var cc = clusters.Select(c => c.Average(x => x.Cx)).ToList();
            double kdaX = kdas.Count > 0 ? kdas.Average(t => t.Cx) : double.NaN;
            log("single-number columns at " + string.Join(", ", cc.Select(x => ((int)x).ToString())) + (hasKda ? "; KDA triple at " + (int)kdaX : ""));

            // header: which stat is which column
            string[] order = (string[])opt.StatOrder.Clone(); bool fromHeader = false;
            double firstY = cy[0];
            var head = words.Where(w => w.Cy < firstY - rowH * 0.4 && w.Cy > firstY - rowH * 4.5).ToList();
            var hx = new Dictionary<string, double>();
            foreach (var w in head)
            {
                string u = w.Text.ToUpperInvariant();
                if (u.StartsWith("HEAL")) hx["healing"] = w.Cx;
                else if (u.StartsWith("BLOCK") || u.StartsWith("MITIG")) { var prev = head.Where(p => p.R <= w.X + 2 && w.X - p.R < medH * 1.5 && p.Text.ToUpperInvariant().StartsWith("DAM")).FirstOrDefault(); hx["blocked"] = prev != null ? (prev.X + w.R) / 2 : w.Cx; if (prev != null) hx["_dmgword"] = prev.Cx; }
            }
            foreach (var w in head)
            {
                string u = w.Text.ToUpperInvariant();
                if (u.StartsWith("DAM") && !(hx.ContainsKey("_dmgword") && Math.Abs(hx["_dmgword"] - w.Cx) < 1)) { if (!hx.ContainsKey("damage")) hx["damage"] = w.Cx; }
            }
            hx.Remove("_dmgword");
            var statCols = new Dictionary<string, double>();
            if (hx.Count == 3 && cc.Count >= 3)
            {
                var used = new HashSet<int>(); bool ok = true;
                foreach (var kv in hx.OrderBy(k => k.Value))
                {
                    int bi = -1; double bd = double.MaxValue; for (int i = 0; i < cc.Count; i++) if (!used.Contains(i) && Math.Abs(cc[i] - kv.Value) < bd) { bd = Math.Abs(cc[i] - kv.Value); bi = i; }
                    if (bi < 0 || bd > medH * 6) { ok = false; break; }
                    used.Add(bi); statCols[kv.Key] = cc[bi];
                }
                if (ok) { fromHeader = true; order = statCols.OrderBy(k => k.Value).Select(k => k.Key).ToArray(); }
                else statCols.Clear();
            }
            if (!fromHeader)
            {
                if (cc.Count >= 3) { var last3 = cc.Skip(cc.Count - 3).ToList(); for (int i = 0; i < 3; i++) statCols[order[i]] = last3[i]; }
                log("column headers not read; using order " + string.Join(", ", order));
            }
            else log("column headers read: " + string.Join(", ", order));
            res.StatOrder = string.Join(",", order);
            if (statCols.Count < 3) { res.Note = "I found the rows but couldn't tell the damage, healing and blocked columns apart."; }
            double[] kdaCols = new double[0];
            if (!hasKda)
            {
                var statX = statCols.Values.OrderBy(x => x).ToList();
                var left = statX.Count > 0 ? cc.Where(x => x < statX[0] - 1).ToList() : cc;
                // kills / deaths / assists are the three columns that sit closest together (there may be other number columns, e.g. final hits, in between)
                if (left.Count >= 3)
                {
                    int bi = left.Count - 3; double bw = double.MaxValue;
                    for (int i = 0; i + 2 < left.Count; i++) { double wd = Math.Max(left[i + 1] - left[i], left[i + 2] - left[i + 1]); if (wd < bw - 1) { bw = wd; bi = i; } }
                    kdaCols = new[] { left[bi], left[bi + 1], left[bi + 2] };
                }
            }
            double firstNumX = hasKda ? kdas.Min(t => t.L) : (kdaCols.Length == 3 ? kdaCols[0] - medH * 1.2 : (cc.Count > 0 ? cc[0] - medH * 1.2 : shot.Width * 0.5));
            double nameRight = Math.Min(firstNumX, hasKda ? kdas.Min(t => t.L) : firstNumX) - medH * 0.4;

            // where the name column starts: the typical left edge of the first name word
            double nameLeftMed = 0;
            {
                var lefts = new List<double>();
                foreach (var cl in cand)
                {
                    var nw = cl.Where(w => w.R <= nameRight + medH * 0.5 && !(w.Text.Length < 3 && IsNumeric(w))).OrderBy(w => w.X).ToList();
                    if (nw.Count > 1 && nw[0].Text.Length <= 2 && nw[1].X - nw[0].R > medH * 0.5) nw.RemoveAt(0);
                    if (nw.Count > 0) lefts.Add(nw[0].X);
                }
                if (lefts.Count >= 4) { lefts.Sort(); nameLeftMed = lefts[lefts.Count / 4 * 1 + (lefts.Count > 6 ? 1 : 0)]; }   // lower quartile: a name that starts further right is a trimmed read, not a new column
            }
            // per-row values
            double tolCol = medH * 3.0;
            for (int ri = 0; ri < nr; ri++)
            {
                var pr = new PlayerRow { Team = ri < split ? 0 : 1 };
                var tk = candTok[ri]; double y0 = cy[ri];
                var kt = tk.FirstOrDefault(t => t.Kda);
                // each number belongs to the nearest column, and only if it is close enough to that column
                var colList = new List<KeyValuePair<string, double>>();
                if (kdaCols.Length == 3) { colList.Add(new KeyValuePair<string, double>("k", kdaCols[0])); colList.Add(new KeyValuePair<string, double>("d", kdaCols[1])); colList.Add(new KeyValuePair<string, double>("a", kdaCols[2])); }
                foreach (var kv in statCols) colList.Add(kv);
                var byCol = new Dictionary<string, Tok>();
                foreach (var t in tk.Where(x => !x.Kda))
                {
                    string bn = null; double bd = double.MaxValue;
                    foreach (var c in colList) { double d0 = Math.Abs(t.Cx - c.Value); if (d0 < bd) { bd = d0; bn = c.Key; } }
                    if (bn == null) continue;
                    double nb = double.MaxValue; foreach (var c in colList) if (c.Key != bn) nb = Math.Min(nb, Math.Abs(c.Value - colList.First(q => q.Key == bn).Value));
                    double tol = Math.Min(nb / 2, tolCol);
                    if (bd <= tol && (!byCol.ContainsKey(bn) || Math.Abs(byCol[bn].Cx - colList.First(q => q.Key == bn).Value) > bd)) byCol[bn] = t;
                }
                if (hasKda) { if (kt != null) { pr.K = kt.K; pr.D = kt.D; pr.A = kt.A; } }
                else
                {
                    if (byCol.ContainsKey("k")) pr.K = (int)byCol["k"].V; if (byCol.ContainsKey("d")) pr.D = (int)byCol["d"].V; if (byCol.ContainsKey("a")) pr.A = (int)byCol["a"].V;
                }
                foreach (var kv in statCols)
                {
                    long v = byCol.ContainsKey(kv.Key) ? byCol[kv.Key].V : -1;
                    if (kv.Key == "damage") pr.Damage = v; else if (kv.Key == "healing") pr.Healing = v; else pr.Blocked = v;
                }                // second pass: re-read each cell enlarged and cleaned up
                if (opt.Verify)
                {
                    if (hasKda)
                    {
                        var rc = new Rectangle((int)(kdaX - (kt != null ? (kt.R - kt.L) / 2 + medH * 0.5 : medH * 3)), (int)(y0 - rowH / 2), (int)((kt != null ? (kt.R - kt.L) : medH * 5) + medH), (int)rowH);
                        string t2 = CellText(shot, rc);
                        var m = Triple.Match(t2.Replace(" ", ""));
                        if (m.Success)
                        {
                            int k2 = int.Parse(m.Groups[1].Value), d2 = int.Parse(m.Groups[2].Value), a2 = int.Parse(m.Groups[3].Value);
                            if (pr.K < 0) { pr.K = k2; pr.D = d2; pr.A = a2; pr.Low.Add("k"); pr.Low.Add("d"); pr.Low.Add("a"); }
                            else if (pr.K != k2 || pr.D != d2 || pr.A != a2) { pr.K = k2; pr.D = d2; pr.A = a2; pr.Low.Add("k"); pr.Low.Add("d"); pr.Low.Add("a"); }
                        }
                        else if (pr.K < 0) { pr.Low.Add("k"); pr.Low.Add("d"); pr.Low.Add("a"); }
                    }
                    else if (kdaCols.Length == 3)
                    {
                        for (int ci = 0; ci < 3; ci++)
                        {
                            long v2 = CellNum(shot, kdaCols[ci], y0, rowH, medH * 1.6);
                            int cur = ci == 0 ? pr.K : ci == 1 ? pr.D : pr.A; string nm = ci == 0 ? "k" : ci == 1 ? "d" : "a";
                            if (cur < 0 && v2 >= 0) { cur = (int)v2; pr.Low.Add(nm); }
                            else if (v2 >= 0 && v2 != cur) { cur = (int)v2; pr.Low.Add(nm); }
                            else if (cur < 0) pr.Low.Add(nm);
                            if (ci == 0) pr.K = cur; else if (ci == 1) pr.D = cur; else pr.A = cur;
                        }
                    }
                    foreach (var kv in statCols.ToList())
                    {
                        long cur = kv.Key == "damage" ? pr.Damage : kv.Key == "healing" ? pr.Healing : pr.Blocked;
                        long v2 = CellNum(shot, kv.Value, y0, rowH, medH * 3.2);
                        if (cur < 0 && v2 >= 0) { cur = v2; pr.Low.Add(kv.Key); }
                        else if (v2 >= 0 && v2 != cur) { cur = v2; pr.Low.Add(kv.Key); }
                        else if (cur < 0) { pr.Low.Add(kv.Key); cur = 0; }      // a lone 0 is often not read at all: assume 0 and flag it
                        if (kv.Key == "damage") pr.Damage = cur; else if (kv.Key == "healing") pr.Healing = cur; else pr.Blocked = cur;
                    }
                }
                // OCR often drops a lone 0: an empty kills/deaths/assists cell is most likely 0 (flagged so it gets a look)
                if (!hasKda && kdaCols.Length == 3) { if (pr.K < 0) { pr.K = 0; pr.Low.Add("k"); } if (pr.D < 0) { pr.D = 0; pr.Low.Add("d"); } if (pr.A < 0) { pr.A = 0; pr.Low.Add("a"); } }
                // plausibility
                if (pr.K > 60) pr.Low.Add("k"); if (pr.D > 60) pr.Low.Add("d"); if (pr.A > 70) pr.Low.Add("a");
                if (pr.Damage > 250000) pr.Low.Add("damage"); if (pr.Healing > 250000) pr.Low.Add("healing"); if (pr.Blocked > 250000) pr.Low.Add("blocked");
                // name: the words left of the first number that aren't just a number
                var nameWords = cand[ri].Where(w => w.R <= nameRight + medH * 0.5 && !(w.Text.Length < 3 && IsNumeric(w))).OrderBy(w => w.X).ToList();
                if (nameWords.Count > 1 && nameWords[0].Text.Length <= 2 && nameWords[1].X - nameWords[0].R > medH * 0.5) nameWords.RemoveAt(0);
                string n1 = string.Join(" ", nameWords.Select(w => w.Text));
                double nl = nameWords.Count > 0 ? nameWords[0].X : nameRight - medH * 8;
                // names are left-aligned in one column: a stray word further left (a badge, a rank) isn't part of the name, and a name OCR missed still has a known start
                if (nameLeftMed > 0 && nameWords.Count > 1 && nameWords[0].X < nameLeftMed - medH * 1.2) { nameWords.RemoveAt(0); n1 = string.Join(" ", nameWords.Select(w => w.Text)); }
                double nl2 = nameLeftMed > 0 ? nameLeftMed : nl;
                if (nameWords.Count > 0 && nameLeftMed > 0 && nameWords[0].X > nl2 + medH * 0.6) nl2 = nameWords[0].X;
                PickName(shot, opt, pr, n1, new Rectangle((int)(nl2 - medH * 0.3), (int)(y0 - rowH / 2), (int)Math.Max(1, nameRight - nl2 + medH * 0.3), (int)rowH), res.Log);
                // hero icon: the square just left of the name
                // the hero's picture sits a fixed distance left of the name (the scoreboard's layout never changes)
                int ih = (int)Math.Round(rowH * 0.95), iw = (int)Math.Round(rowH * 1.6), ix = (int)(nl - rowH * 5.9);
                pr.IconRect = new Rectangle(ix, (int)(y0 - ih / 2.0), iw, ih);
                pr.Icon = IconSignature(shot, pr.IconRect);
                try { var ir = Rectangle.Intersect(pr.IconRect, new Rectangle(0, 0, shot.Width, shot.Height)); if (ir.Width > 4 && ir.Height > 4) pr.IconBmp = shot.Clone(ir, PixelFormat.Format32bppArgb); } catch { }
                if (opt.HeroMatcher != null && pr.Icon != null)
                {
                    var hm = opt.HeroMatcher(pr.Icon);
                    if (!string.IsNullOrEmpty(hm.Key) && hm.Value >= opt.HeroMin) { pr.HeroId = hm.Key; if (hm.Value < opt.HeroMin + 0.06) pr.Low.Add("hero"); }
                    else pr.Low.Add("hero");
                }
                else pr.Low.Add("hero");
                pr.Hist = PortraitHist(shot, pr.IconRect);
                res.Rows.Add(pr);
            }
            if (opt.HeroScores != null) GuessHeroes(res.Rows, opt.HeroScores);
            if (res.Rows.Count != 12) res.Note += (res.Note.Length > 0 ? " " : "") + "I found " + res.Rows.Count + " players instead of 12. Check the table below.";
            log("rows: " + res.Rows.Count + ", teams split " + split + "/" + (nr - split));
            return res;
        }


        // ------------------------------------------------------------ names
        // Reads the name cell a few different ways, takes the reading most of them agree on, and flags (Low "name") whenever it can't be sure:
        // fewer than two readings, readings that disagree, or a spelling where OCR often mixes up look-alikes (O/0, l/I/1, S/5, B/8, Z/2) or drops a separator.
        static void PickName(Bitmap shot, ReadOptions opt, PlayerRow pr, string n1, Rectangle rc, List<string> log)
        {
            var reads = new List<string>(); if (n1.Length > 0) reads.Add(n1.Trim());
            if (opt.Verify && rc.Width > 8)
            {
                int cells = 0;
                var tight = new Rectangle(rc.X, rc.Y, Math.Min(rc.Width, (int)(rc.Height * 2.7)), rc.Height);
                // the usual two re-reads; when the engine returns nothing for a short or faint name, fall back to a bigger enlargement and a tighter crop
                foreach (var v in new[] { new object[] { rc, 3, 1 }, new object[] { rc, 4, 0 }, new object[] { rc, 6, 0 }, new object[] { tight, 4, 1 }, new object[] { tight, 6, 0 } })
                {
                    if (cells >= 2) break;
                    string t = CellTextOne(shot, (Rectangle)v[0], (int)v[1], (int)v[2]).Trim(); if (t.Length > 0) { reads.Add(t); cells++; if (cells == 1 && reads.Count == 2 && reads[0].Replace('_', '-') == t.Replace('_', '-')) break; }   // both readings agree: a third would only cost time
                }
            }
            log.Add("name reads: " + string.Join(" | ", reads));
            pr.Name = reads.Count > 0 ? reads[0] : "";
            bool dissent = reads.Count < 2;
            if (reads.Count > 1)
            {
                // readings that differ only in _ / - count as the same (the cell re-read turns an underscore into a hyphen); prefer the underscore spelling
                var groups = reads.GroupBy(x => x.Replace('_', '-')).OrderByDescending(g => g.Count()).ToList();
                var top = groups.Where(g => g.Count() == groups[0].Count()).FirstOrDefault(g => g.Contains(reads[0])) ?? groups[0];
                pr.Name = top.FirstOrDefault(x => x.Contains("_")) ?? top.First();
                dissent = top.Count() < reads.Count;
                var other = reads.FirstOrDefault(x => x.Replace('_', '-') != pr.Name.Replace('_', '-'));
                if (other != null)
                {
                    if (other.Length == pr.Name.Length) { var ch = other.ToCharArray(); for (int i = 0; i < ch.Length; i++) if (ch[i] == '-' && pr.Name[i] == '_') ch[i] = '_'; other = new string(ch); }
                    pr.NameAlt = other;
                }
            }
            if (dissent || pr.Name.Length < 2 || NameRisky(pr.Name)) pr.Low.Add("name");
        }

        // spellings where OCR commonly guesses wrong: digits mixed into letters, runs of l/I/1, O next to lowercase or digits, a hyphen (could be an underscore), odd symbols
        public static bool NameRisky(string n)
        {
            if (string.IsNullOrEmpty(n)) return true;
            string rest = Regex.Replace(n, @"[_\-]?\d+$", "");                    // a number tacked on the end (Arsenic14, Name_988) is normal
            if (Regex.IsMatch(rest, @"\d") && Regex.IsMatch(rest, @"\p{L}")) return true;
            if (Regex.IsMatch(rest, @"[lI1|]{2,}")) return true;
            if (Regex.IsMatch(n, @"[a-z]O|[a-z]I|I[a-z]|\dO|O\d")) return true;
            if (n.Contains("-") || n.Contains(".")) return true;
            if (Regex.IsMatch(n, @"[^\p{L}\p{N}_\-\. ]")) return true;
            return false;
        }

        // The cut-out hero pictures are only needed while the preview is on screen: free them when the rows are replaced, saved or discarded.
        public static void DisposeIcons(IEnumerable<PlayerRow> rows)
        {
            if (rows == null) return;
            foreach (var r in rows) if (r.IconBmp != null) { try { r.IconBmp.Dispose(); } catch { } r.IconBmp = null; }
        }

        // ------------------------------------------------------------ names from history
        // Look-alike-proof key: case, separators and spaces dropped; O/0, l/I/1/i, S/5, B/8, Z/2 each merged into one letter.
        public static string NameKey(string n)
        {
            var sb = new StringBuilder();
            foreach (char c0 in (n ?? "").ToLowerInvariant())
            {
                char c = c0;
                if (c == '_' || c == '-' || c == '.' || c == ' ') continue;
                if (c == '0') c = 'o'; else if (c == '1' || c == 'i' || c == '|' || c == '!') c = 'l'; else if (c == '5') c = 's'; else if (c == '8') c = 'b'; else if (c == '2') c = 'z';
                sb.Append(c);
            }
            return sb.ToString();
        }

        static int EditDist(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i; for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++) for (int j = 1; j <= b.Length; j++) d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        // The saved spelling closest to a read name (same after merging look-alikes, or one letter off for names of 5+ characters), or null.
        // `saved` holds names from saved matches, most recent first; the read name itself is never suggested back.
        public static string SavedSpelling(string read, IEnumerable<string> saved)
        {
            string k = NameKey(read); if (k.Length < 2) return null;
            string best = null; int bd = int.MaxValue;
            foreach (var s in saved)
            {
                if (string.IsNullOrEmpty(s) || s == read) continue;
                string k2 = NameKey(s); if (k2.Length < 2 || Math.Abs(k2.Length - k.Length) > 1) continue;
                int d = EditDist(k, k2); if (d > (k.Length >= 5 ? 1 : 0)) continue;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        static string CellTextOne(Bitmap shot, Rectangle r, int scale, int mode)
        {
            using (var p = Prep(shot, r, scale, mode))
            {
                if (p == null) return "";
                var ws = Ocr(p); if (ws.Count == 0) return "";
                double my = ws.Average(x => x.Cy);
                return string.Join(" ", ws.OrderBy(w => w.Cy > my + 5 ? 1 : 0).ThenBy(w => w.X).Select(w => w.Text));
            }
        }

        static string Norm(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static double Median(List<double> v) { if (v.Count == 0) return 0; var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }

        static string CellText(Bitmap shot, Rectangle r)
        {
            int scale = r.Height < 50 ? 3 : 2;
            foreach (int mode in new[] { 1, 0 })
            {
                using (var p = Prep(shot, r, scale, mode))
                {
                    if (p == null) return "";
                    var ws = Ocr(p); if (ws.Count == 0) continue;
                    return string.Join(" ", ws.OrderBy(w => w.Cy > ws.Average(x => x.Cy) + 5 ? 1 : 0).ThenBy(w => w.X).Select(w => w.Text));
                }
            }
            return "";
        }

        static long CellNum(Bitmap shot, double cx, double cy, double rowH, double halfW)
        {
            var r = new Rectangle((int)(cx - halfW), (int)(cy - rowH / 2), (int)(halfW * 2), (int)rowH);
            int scale = r.Height < 50 ? 3 : 2;
            foreach (int mode in new[] { 1, 0 })
            {
                using (var p = Prep(shot, r, scale, mode))
                {
                    if (p == null) return -1;
                    var ws = Ocr(p);
                    // join the digits of the biggest word group in the cell
                    var tx = string.Join("", ws.OrderBy(w => w.X).Select(w => w.Text));
                    long v = CleanNum(tx); if (v >= 0) return v;
                }
            }
            return -1;
        }

        // ------------------------------------------------------------ hero icons
        public const int IconN = 16;
        // brightness-independent 16x16 colour fingerprint (mean removed, length 1)
        public static float[] IconSignature(Bitmap src, Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, src.Width, src.Height));
            if (r.Width < 8 || r.Height < 8) return null;
            // keep the middle 80%: avoids frames and rank badges
            int dx = r.Width / 10, dy = r.Height / 10; r = new Rectangle(r.X + dx, r.Y + dy, r.Width - 2 * dx, r.Height - 2 * dy);
            using (var small = new Bitmap(IconN, IconN, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(src, new Rectangle(0, 0, IconN, IconN), r, GraphicsUnit.Pixel); }
                var v = new float[IconN * IconN * 3]; int k = 0;
                for (int y = 0; y < IconN; y++) for (int x = 0; x < IconN; x++) { var c = small.GetPixel(x, y); v[k++] = c.R; v[k++] = c.G; v[k++] = c.B; }
                return NormSig(v);
            }
        }
        public static float[] NormSig(float[] v)
        {
            double mean = v.Average(); double ss = 0; foreach (var x in v) ss += (x - mean) * (x - mean);
            double n = Math.Sqrt(ss); if (n < 1e-3) return null;
            var o = new float[v.Length]; for (int i = 0; i < v.Length; i++) o[i] = (float)((v[i] - mean) / n); return o;
        }
        // colour make-up of a picture without its background (the colour down its right edge: team colour or the avatar's backdrop), 6x6x6 bins, square-rooted
        public static double[] ColourHist(Bitmap b, Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, b.Width, b.Height)); if (r.Width < 8 || r.Height < 8) return null;
            const int B = 6; var h = new double[B * B * B];
            long br = 0, bg = 0, bb = 0, bn = 0;
            for (int y = r.Y; y < r.Bottom; y += 2) for (int x = r.Right - Math.Max(1, (int)(r.Width * 0.08)); x < r.Right; x++) { var c = b.GetPixel(x, y); br += c.R; bg += c.G; bb += c.B; bn++; }
            if (bn == 0) return null; br /= bn; bg /= bn; bb /= bn;
            double n = 0;
            for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x++)
            {
                var c = b.GetPixel(x, y); if (c.A < 128 || Math.Abs(c.R - br) + Math.Abs(c.G - bg) + Math.Abs(c.B - bb) < 70) continue;
                h[(c.R * B / 256) * B * B + (c.G * B / 256) * B + (c.B * B / 256)]++; n++;
            }
            if (n < 20) return null;
            for (int i = 0; i < h.Length; i++) h[i] = Math.Sqrt(h[i] / n);
            return h;
        }
        public static double HistSim(double[] a, double[] b) { double s = 0; for (int i = 0; i < a.Length && i < b.Length; i++) s += a[i] * b[i]; return s; }
        public static double Sim(float[] a, float[] b) { double s = 0; for (int i = 0; i < a.Length && i < b.Length; i++) s += a[i] * b[i]; return s; }

        // The big VICTORY / DEFEAT word is too stylised to read, but the strip down the left edge is gold after a win and blue after a loss.
        static string ResultFromColour(Bitmap b)
        {
            try
            {
                int r = 0, g = 0, bl = 0, n = 0;
                foreach (var fy in new[] { 0.13, 0.20, 0.27 })
                { var c = b.GetPixel((int)(b.Width * 0.013), (int)(b.Height * fy)); r += c.R; g += c.G; bl += c.B; n++; }
                r /= n; bl /= n;
                if (r > bl + 40) return "Victory"; if (bl > r + 25) return "Defeat";
            }
            catch { }
            return "";
        }

        // The portrait's colour fingerprint: the middle 80% of the picture, background colour left out.
        public static double[] PortraitHist(Bitmap shot, Rectangle rc)
        {
            try
            {
                var ri = Rectangle.Intersect(rc, new Rectangle(0, 0, shot.Width, shot.Height)); if (ri.Width < 10 || ri.Height < 10) return null;
                return ColourHist(shot, new Rectangle(ri.X + ri.Width / 10, ri.Y + ri.Height / 10, ri.Width * 8 / 10, ri.Height * 8 / 10));
            }
            catch { return null; }
        }

        // Rows without a hero get the likeliest one, but a hero can be on a team only once (2026-12-12: a real board guessed Phoenix three
        // times): best pairs first, skipping heroes the team already has. Guesses stay "check" (orange).
        public static void GuessHeroes(List<PlayerRow> rows, Func<double[], Dictionary<string, double>> scores)
        {
            foreach (var team in rows.GroupBy(r => r.Team))
            {
                var used = new HashSet<string>(team.Where(r => r.HeroId != "").Select(r => r.HeroId));
                var cand = new List<Tuple<PlayerRow, string, double>>();
                foreach (var r in team.Where(r => r.HeroId == "" && r.Hist != null))
                {
                    Dictionary<string, double> sc = null; try { sc = scores(r.Hist); } catch { }
                    if (sc != null) foreach (var kv in sc) cand.Add(Tuple.Create(r, kv.Key, kv.Value));
                }
                var done = new HashSet<PlayerRow>();
                foreach (var c in cand.OrderByDescending(c => c.Item3))
                {
                    if (done.Contains(c.Item1) || used.Contains(c.Item2)) continue;
                    c.Item1.HeroId = c.Item2; c.Item1.Guessed = true; c.Item1.Low.Add("hero"); done.Add(c.Item1); used.Add(c.Item2);
                }
            }
        }

        // Developer check: read a screenshot FILE and describe what came out (used to measure accuracy).
        public static string DescribeFile(string path) { return DescribeFile(path, null); }
        // dev: with a hero guesser, also prints each row's guess and saves the icon crops next to the picture
        public static string DescribeFile(string path, Func<double[], Dictionary<string, double>> guess)
        {
            var sb = new StringBuilder();
            try
            {
                string err = OcrError(); if (err != null) return "OCR unavailable: " + err;
                using (var raw = new Bitmap(path)) using (var shot = new Bitmap(raw))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var r = Read(shot, new ReadOptions { HeroScores = guess });
                    sb.AppendLine("match id=" + r.MatchId + ", length=" + r.DurSec + ", info=" + r.Info); sb.AppendLine("read in " + sw.ElapsedMilliseconds + " ms, " + shot.Width + "x" + shot.Height + ", result=" + r.Result + ", marker=" + r.MarkerSeen + ", rows=" + r.Rows.Count + ", replay=" + r.ReplayId + ", note=" + r.Note);
                    foreach (var l in r.Log) sb.AppendLine("  " + l);
                    int ri = 0;
                    foreach (var p in r.Rows)
                    {
                        sb.AppendLine(p.Team + "|" + p.Name + "|" + p.K + "|" + p.D + "|" + p.A + "|" + p.Damage + "|" + p.Healing + "|" + p.Blocked + "|low:" + string.Join(",", p.Low.Where(x => x != "hero")));
                        if (guess != null)
                        {
                            sb.AppendLine("   hero guess: " + p.HeroId);
                            try { if (p.IconBmp != null) p.IconBmp.Save(path + ".icon" + ri + ".png"); } catch { }
                        }
                        ri++;
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("failed: " + ex); }
            return sb.ToString();
        }

        // ------------------------------------------------------------ is the end-of-match screen showing? (used by auto mode)
        // Looks only for the user's marker words. Works on a shrunken copy that is thrown away straight after.
        public static bool HasMarker(Bitmap shot, string[] markers)
        {
            using (var small = Resize(shot, Math.Min(shot.Width, 1280), (int)((double)shot.Height * Math.Min(shot.Width, 1280) / shot.Width)))
            {
                var ws = Ocr(small); var all = string.Join(" ", ws.Select(w => w.Text.ToUpperInvariant()));
                var mk = markers.Where(m => m.Trim().Length > 2).ToList();
                return mk.Count > 0 && mk.All(m => all.Contains(m.Trim().ToUpperInvariant()));
            }
        }
    }

    // Windows' built-in text recognition (offline, nothing to install). Kept in its own class so the app still starts on a PC without it.
    static class WinOcr
    {
        static Windows.Media.Ocr.OcrEngine eng; static readonly object lk = new object();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Init()
        {
            lock (lk)
            {
                if (eng != null) return null;
                eng = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
                if (eng == null) eng = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
                return eng == null ? "No Windows text-recognition language is installed (Settings > Time & language > Language & region > add a language with text recognition)." : null;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static List<OcrWord> Run(Bitmap bmp)
        {
            var res = new List<OcrWord>();
            if (Init() != null) return res;
            int maxDim = (int)Windows.Media.Ocr.OcrEngine.MaxImageDimension;
            Bitmap use = bmp; bool own = false;
            double f = Math.Min(1.0, (double)(maxDim - 2) / Math.Max(bmp.Width, bmp.Height));
            if (f < 1.0) { use = ScreenReader.Resize(bmp, (int)(bmp.Width * f), (int)(bmp.Height * f)); own = true; }
            try
            {
                using (var ms = new MemoryStream())
                {
                    use.Save(ms, ImageFormat.Bmp); ms.Position = 0;
                    var ras = System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(ms);
                    var dec = System.WindowsRuntimeSystemExtensions.AsTask(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras)).GetAwaiter().GetResult();
                    var sb = System.WindowsRuntimeSystemExtensions.AsTask(dec.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied)).GetAwaiter().GetResult();
                    Windows.Media.Ocr.OcrResult r;
                    lock (lk) r = System.WindowsRuntimeSystemExtensions.AsTask(eng.RecognizeAsync(sb)).GetAwaiter().GetResult();
                    foreach (var line in r.Lines)
                        foreach (var w in line.Words)
                            res.Add(new OcrWord { Text = w.Text, X = w.BoundingRect.X / f, Y = w.BoundingRect.Y / f, W = w.BoundingRect.Width / f, H = w.BoundingRect.Height / f });
                }
            }
            finally { if (own) use.Dispose(); }
            return res;
        }
    }
}
