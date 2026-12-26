// Timestream - proficiency tracker (roadmap step 5), 1.6.0.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// No invented formula: Timestream learns each hero's real pace from this player's own readings.
//   * Points readings: what the player types into STATS > PROFICIENCY GOAL, or reads off a screenshot of the game's
//     proficiency screen that they pick (Windows' built-in OCR, the same as the match reader; never game files).
//     Saved in data\prof-readings.json as {hero: [{lv, pts, at}]}.
//   * the old profile page's level readings (history.json prof ups).
// build.py turns them into player.profLearn[hero] = {pp10, lo, hi, min, pts, n, src, lv, sure}: points per 10 minutes of
// play, with how sure it is. ProfGoal uses it when it is at least "medium" sure, so STATS, MY POOL and PROFICIENCY show one
// estimate.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        string ProfReadingsPath { get { return System.IO.Path.Combine(root, "data", "prof-readings.json"); } }

        string profSaveError; // set when prof-readings.json couldn't be read or written; PROFICIENCY GOAL shows it

        // one reading per hero per 10 minutes (a later one replaces it), the same level and points twice is skipped, 60 kept
        internal bool AddProfReading(string heroId, int lv, double pts)
        {
            if (string.IsNullOrEmpty(heroId) || lv < 1 || pts < 0) return false;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                Dictionary<string, object> all = null; bool bad = false;
                if (File.Exists(ProfReadingsPath))
                {
                    try { all = js.DeserializeObject(File.ReadAllText(ProfReadingsPath)) as Dictionary<string, object>; } catch { bad = true; }
                    if (all == null) bad = true;
                }
                if (all == null) all = new Dictionary<string, object>();
                string k = heroId.Length >= 4 ? heroId.Substring(0, 4) : heroId;
                var list = (J.A(all, k) ?? new object[0]).ToList();
                double now = Math.Round((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds);
                var last = list.LastOrDefault();
                if (last != null && J.N(last, "lv") == lv && J.N(last, "pts") == pts) return false;
                if (last != null && now - J.N(last, "at") < 600) list.RemoveAt(list.Count - 1);
                list.Add(new Dictionary<string, object> { { "lv", lv }, { "pts", pts }, { "at", now } });
                if (list.Count > 60) list = list.Skip(list.Count - 60).ToList();
                all[k] = list.ToArray();
                WriteJsonFile(ProfReadingsPath, all, bad, true);   // .tmp + replace; never overwrites a file it couldn't read
                profSaveError = null;
                return true;
            }
            catch (Exception ex) { profSaveError = "Couldn't save the points reading: " + ex.Message; return false; }
        }

        // "LV 21 ... 1,153 / 1,600" off the game's proficiency screen. The "of" number must be one of the tiers' points per
        // level, so other "a / b" numbers on screen are not taken. Returns null when nothing fits.
        internal static double[] ParseProfPoints(string text, IList<double> levelXp)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string t = Regex.Replace(text, @"(\d)[,.](\d{3})\b", "$1$2"); // 1,153 → 1153 (not spaces: "3/5 153/240" are two numbers)
            double lv = double.NaN;
            var ml = Regex.Match(t, @"\b(?:LV|Lv|lv|LEVEL|Level)\s*\.?\s*(\d{1,2})\b");
            if (ml.Success) lv = double.Parse(ml.Groups[1].Value, CultureInfo.InvariantCulture);
            foreach (Match m in Regex.Matches(t, @"(\d{1,5})\s*[/⁄]\s*(\d{2,5})"))
            {
                double a = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (a < b && levelXp.Contains(b)) return new[] { a, b, lv };
            }
            return null;
        }

        // the screenshot button on PROFICIENCY GOAL: pick a picture, read it, hand back (points, of, level) or a message
        internal void ReadProfScreenshot(Action<double[]> done, Action<string> fail, IList<double> levelXp)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a screenshot of the hero's proficiency screen", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            string err = ScreenReader.OcrError();
            if (err != null) { fail(err); return; }
            try
            {
                using (var bmp = new Bitmap(dlg.FileName))
                {
                    var words = WinOcr.Run(bmp);
                    var r = ParseProfPoints(string.Join(" ", words.Select(w => w.Text)), levelXp);
                    if (r == null) fail("No proficiency points (like 153 / 240) found on that picture. Take it on the hero's Proficiency tab, with the points bar showing.");
                    else done(r);
                }
            }
            catch (Exception ex) { fail("Couldn't read that picture: " + ex.Message); }
        }

        // the learned pace line under the TIME tile
        internal static string ProfSureText(object lp, string heroName, bool used)
        {
            if (lp == null)
                return "How sure: rough. This time comes from the game's mission rewards and your numbers. To make it yours, enter your points now and again after a few games (type them or read a screenshot): Timestream learns your real pace from the difference.";
            double mins = J.N(lp, "min"), pts = J.N(lp, "pts"), n = J.N(lp, "n");
            string hrs = mins >= 90 ? (mins / 60).ToString("0.#", CultureInfo.InvariantCulture) + " h" : Math.Round(mins) + " min";
            string what = "Learned from your own games: " + pts.ToString("N0", CultureInfo.InvariantCulture) + " points in " + hrs + " of " + heroName
                + " (" + n + " reading" + (n == 1 ? "" : "s") + ").";
            string sure = J.S(lp, "sure");
            if (!used) return what + " How sure: low, not enough to use yet, so this time still comes from the game's mission rewards. Another reading after a few games firms it up.";
            return what + " How sure: " + sure + (sure == "high" ? "." : ". More readings make it firmer.");
        }
    }
}
