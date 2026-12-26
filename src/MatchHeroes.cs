// Timestream - 1.6.8 Phase 2: the hero (and hero swaps) of each of your games, one rule for MATCH and STATS.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   data\my-matches.json = { "<match id>": { "heroes": [ { "id": "1036", "w": 0.75 }, { "id": "1065", "w": 0.25 } ], "src": "confirmed", "at": "..." } }
//   YOUR fixes only. The same rule as build.py hero_segments / norm_segs (self-checked on both sides):
//     your fix ("confirmed") > the hero list on your own public match page ("inferred": no time per hero there, so an even
//     split until you set one; build.py puts it in data.json mine.segs) > the old profile page's one hero ("listed").
//   MATCH   the hero on each game row is this rule's main hero; a swap shows both ("+ Rogue?" while unconfirmed). ✎ opens an
//           inline editor: main hero, an optional swap and the share. SAVE confirms it; RESET goes back to the old profile page's.
//   STATS   build.py applies the same fixes to every per-hero number (ledger, Impact by hero, targets, recap). After a fix the
//           app rebuilds data.json from your saved files (no downloads), so STATS follows within seconds.
//   Nothing is read from the game; only your own line is kept. my-matches.json is on release.py's PERSONAL list and in BACK UP.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal class Seg { public string Id; public double W; }
        string heroFixPathTest;   // self-test only: a temp file
        Dictionary<string, object> heroFixes;
        string HeroFixPath { get { return heroFixPathTest ?? System.IO.Path.Combine(root, "data", "my-matches.json"); } }
        Dictionary<string, object> HeroFixes()
        {
            if (heroFixes != null) return heroFixes;
            if (SelfTest && heroFixPathTest == null) return heroFixes = new Dictionary<string, object>();
            try { heroFixes = System.IO.File.Exists(HeroFixPath) ? ReadJson(HeroFixPath) : null; } catch { heroFixes = null; }
            return heroFixes ?? (heroFixes = new Dictionary<string, object>());
        }
        void SaveHeroFixes()
        {
            if (SelfTest && heroFixPathTest == null) return;
            try { WriteJsonFile(HeroFixPath, HeroFixes(), badFiles.Contains(HeroFixPath), true); }
            catch (Exception ex) { HookError("my-matches.json save", ex); SetLiveNote("Couldn't save the hero fix: " + ex.Message, P.Red); }
        }

        // pure, same as build.py norm_segs: at most 3 heroes, duplicates merged, weights adding up to 1 (0.01 steps), biggest first
        internal static List<Seg> NormSegs(IEnumerable<object> segs)
        {
            var acc = new Dictionary<string, double>(); var order = new List<string>();
            foreach (var x in segs ?? new object[0])
            {
                string h = J.S(x, "id"); if (h.Length > 4) h = h.Substring(0, 4);
                if (!Regex.IsMatch(h, @"^\d{4}$")) continue;
                double w = J.N(x, "w"); if (double.IsNaN(w) || w < 0) w = 0;
                if (!acc.ContainsKey(h)) { acc[h] = 0; order.Add(h); }
                acc[h] += w;
            }
            if (acc.Count == 0) return new List<Seg>();
            if (acc.Values.Sum() <= 0) foreach (var k in acc.Keys.ToList()) acc[k] = 1;
            var top = acc.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(3).ToList();
            double tot = top.Sum(kv => kv.Value);
            var o = top.Select(kv => new Seg { Id = kv.Key, W = Math.Round(kv.Value / tot, 2, MidpointRounding.ToEven) }).ToList();
            o[0].W = Math.Round(1 - o.Skip(1).Sum(s => s.W), 2);
            return o;
        }
        // pure: the segments of one game. fix = your my-matches.json entry; built = data.json mine.segs[id]; rvHero = the old profile page's one hero.
        // src: "confirmed" | "inferred" | "listed" | "". A "confirmed" entry in an older data.json is ignored (your file is the live truth).
        internal static List<Seg> HeroSegs(object fix, object built, string rvHero, out string src)
        {
            var s = NormSegs(J.A(fix, "heroes"));
            if (s.Count > 0) { src = "confirmed"; return s; }
            string how = J.S(built, "src"); if (how == "inferred" || how == "measured")   // 3.0.2: measured = timed by the collector
            {
                var b = J.A(built, "s").Select(x => new Seg { Id = SafeHero(J.S(x, "id")), W = J.N(x, "w") }).Where(x => Regex.IsMatch(x.Id, @"^\d{4}$") && !double.IsNaN(x.W)).ToList();
                if (b.Count > 0) { src = how; return b; }
            }
            string rv = SafeHero(rvHero);
            if (Regex.IsMatch(rv, @"^\d{4}$")) { src = "listed"; return new List<Seg> { new Seg { Id = rv, W = 1 } }; }
            src = ""; return new List<Seg>();
        }
        List<Seg> SegsOf(string id, string rvHero, out string src)
        {
            return HeroSegs(J.G(HeroFixes(), id), J.G(J.G(J.G(D, "mine"), "segs"), id), rvHero, out src);
        }
        // "Spider-Man", "Spider-Man 75% + Rogue 25%", or "Spider-Man + Rogue?" when the split is only inferred
        string SegsText(List<Seg> segs, string src)
        {
            if (segs.Count == 0) return "?";
            Func<Seg, string> nm = s => { var h = Get(s.Id); return h != null ? h.Name : "?"; };
            if (segs.Count == 1) return nm(segs[0]);
            if (src == "inferred") return string.Join(" + ", segs.Select(nm)) + "?";
            return string.Join(" + ", segs.Select(s => nm(s) + " " + Math.Round(s.W * 100).ToString(CultureInfo.InvariantCulture) + "%"));
        }

        void SaveHeroFix(string id, string main, string swap, double mainShare)
        {
            if (Get(main) == null) return;
            var list = new List<object> { new Dictionary<string, object> { { "id", main }, { "w", swap != "" && swap != main ? mainShare : 1.0 } } };
            if (swap != "" && swap != main && Get(swap) != null) list.Add(new Dictionary<string, object> { { "id", swap }, { "w", Math.Round(1 - mainShare, 2) } });
            HeroFixes()[id] = new Dictionary<string, object> { { "heroes", list.ToArray() }, { "src", "confirmed" }, { "at", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) } };
            SaveHeroFixes(); heroEdit = "";
            string src; PartyToast("Hero saved: " + SegsText(SegsOf(id, "", out src), src) + ". Your stats follow in a few seconds.");
            ScheduleLocalRebuild();
        }
        void ResetHeroFix(string id)
        {
            HeroFixes().Remove(id); SaveHeroFixes(); heroEdit = "";
            PartyToast("Back to the hero this game came with. Your stats follow in a few seconds.");
            ScheduleLocalRebuild();
        }

        // after a fix (hero or party): rebuild data.json from your saved files only (update.py --build: no downloads), a few seconds later
        DispatcherTimer localRebuild; internal int localRebuildAsked;
        // 2.0.3: a collector game asks with a short wait (FastRebuildSecs) so it reaches STATS / Impact / COACH'S READ in about 2 s;
        // a typed fix keeps the 4 s wait so several quick edits make one rebuild. A shorter ask never waits behind a longer one.
        internal const double FastRebuildSecs = 0.6;
        string localRebuildMsg = "Your fixes are in your stats ✔";
        void ScheduleLocalRebuild() { ScheduleLocalRebuild(4, null); }
        void ScheduleLocalRebuild(double secs, string doneMsg)
        {
            localRebuildAsked++;
            if (SelfTest) return;
            if (localRebuild == null)
            {
                localRebuild = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                localRebuild.Tick += (s, e) =>
                {
                    if (updater != null && !updater.HasExited) { localRebuild.Interval = TimeSpan.FromSeconds(1); return; }   // an update is running: check again in 1 s
                    localRebuild.Stop(); localRebuild.Interval = TimeSpan.FromSeconds(4);
                    string m = localRebuildMsg; localRebuildMsg = "Your fixes are in your stats ✔";
                    UpdateData(true, false, true, m);
                };
            }
            if (doneMsg != null) localRebuildMsg = doneMsg;
            bool wasOn = localRebuild.IsEnabled;
            if (!wasOn || TimeSpan.FromSeconds(secs) < localRebuild.Interval) localRebuild.Interval = TimeSpan.FromSeconds(secs);
            localRebuild.Stop(); localRebuild.Start();
        }

        // ---- MATCH: hero text + ✎ on a game row, and the inline editor
        string heroEdit = "";
        FrameworkElement HeroEditButton(string id)
        {
            var b = U.T(heroEdit == id ? " ▾" : " ✎", 12, P.Dim2); b.Cursor = System.Windows.Input.Cursors.Hand; b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = "Fix the hero: the main hero, a swap and how much of the game each was played. Your stats use your fix.";
            var w = new Border { Child = b, Background = Brushes.Transparent, Tag = "hero:edit:" + id, Padding = new Thickness(2, 0, 2, 0) };
            U.Click(w, () => { heroEdit = heroEdit == id ? "" : id; RenderLive(); });
            return w;
        }
        UIElement HeroEditor(string id, string rvHero)
        {
            string src; var segs = SegsOf(id, rvHero, out src);
            var box = new StackPanel { Margin = new Thickness(34, 2, 0, 6), Tag = "hero:editor:" + id };
            var sorted = heroes.OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Func<string, bool, ComboBox> combo = (sel, none) =>
            {
                var c = new ComboBox { FontSize = 13, MinWidth = 170, Margin = new Thickness(0, 0, 8, 4) };
                if (none) c.Items.Add(new ComboBoxItem { Content = "(no swap)", Tag = "" });
                foreach (var h in sorted) c.Items.Add(new ComboBoxItem { Content = h.Name, Tag = h.Id });
                c.SelectedItem = c.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == sel) ?? c.Items[0];
                return c;
            };
            var main = combo(segs.Count > 0 ? segs[0].Id : "", false); main.Tag = "hero:main";
            var swap = combo(segs.Count > 1 ? segs[1].Id : "", true); swap.Tag = "hero:swap";
            double share = segs.Count > 1 && (src == "confirmed" || src == "measured") ? segs[0].W : 0.5;
            var shares = U.Wrap(); shares.Tag = "hero:shares";
            Action drawShares = null;
            drawShares = () =>
            {
                shares.Children.Clear();
                bool hasSwap = (string)((ComboBoxItem)swap.SelectedItem).Tag != "";
                if (!hasSwap) return;
                shares.Children.Add(U.T("Main hero played  ", 12, P.Dim));
                foreach (var v in new[] { 0.75, 0.5, 0.25 })
                {
                    double vv = v; var p = U.SubTab(Math.Round(v * 100) + "%", Math.Abs(share - v) < 0.01, () => { share = vv; drawShares(); }, 11);
                    p.Tag = "hero:share:" + Math.Round(v * 100); shares.Children.Add(p);
                }
            };
            swap.SelectionChanged += (s, e) => drawShares();
            drawShares();
            var row1 = U.Wrap(); row1.Children.Add(U.Col(U.T("Main hero", 11.5, P.Dim2), main)); row1.Children.Add(U.Col(U.T("Swapped to / from", 11.5, P.Dim2), swap));
            box.Children.Add(row1); box.Children.Add(shares);
            var acts = U.Row(); acts.Margin = new Thickness(-5, 4, 0, 0);
            var save = U.Button("Save", () => SaveHeroFix(id, (string)((ComboBoxItem)main.SelectedItem).Tag, (string)((ComboBoxItem)swap.SelectedItem).Tag, share), true); save.Tag = "hero:save"; acts.Children.Add(save);
            if (src == "confirmed") { var rs = U.Button("Back to the original hero", () => ResetHeroFix(id)); rs.Tag = "hero:reset"; acts.Children.Add(rs); }
            acts.Children.Add(U.Button("Cancel", () => { heroEdit = ""; RenderLive(); }));
            box.Children.Add(acts);
            var hint = U.T(src == "confirmed" ? "Your fix. Your stats count each hero by its share of the game." : src == "inferred" ? "Your match page lists both heroes but not how long each was played: an even split until you save one." : src == "measured" ? "The collector timed your heroes in this game. Fix it if it's wrong; your stats follow."
                : "The hero this game came with. Fix it if it's wrong; your stats follow.", 11.5, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; box.Children.Add(hint);
            return box;
        }
    }
}
