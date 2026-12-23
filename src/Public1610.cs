// Timestream 1.6.10: public-readiness (user GO, 2026-12-17). Works for a new player with nothing saved yet:
// - MergeHeroStats: STATS' QP + RANKED scope (Quick Play and ranked added up, per-game numbers weighted by games)
// - RateText / RateNeed: no percentage from fewer than 3 games ("needs 3 games (1/3)"), never NaN
// - EmptyState: one look for "nothing here yet": what's missing, and the button that fixes it
// - FreshInstallSelfTests: every page with no UID, no games, no notes and no scoreboard, at full width, 1440 and 860 px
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
        internal const int MinRateGames = 3;

        // a win rate, or why there isn't one yet: "64%", "needs 3 games (1/3)", "—" (no data)
        internal static string RateText(double wins, double games, int min = MinRateGames)
        {
            if (double.IsNaN(games) || games <= 0 || double.IsNaN(wins)) return games > 0 ? "—" : RateNeed(0, min);
            if (games < min) return RateNeed(games, min);
            return Math.Round(100.0 * wins / games).ToString("0", CultureInfo.InvariantCulture) + "%";
        }
        internal static string RateNeed(double games, int min = MinRateGames)
        {
            double g = double.IsNaN(games) || games < 0 ? 0 : games;
            return "needs " + min + " games (" + g.ToString("0", CultureInfo.InvariantCulture) + "/" + min + ")";
        }
        // a percentage that came ready-made (build.py), shown only with enough games behind it
        internal static string PctText(double pct, double games, int min = MinRateGames)
        {
            if (double.IsNaN(games) || games < min) return RateNeed(games, min);
            return double.IsNaN(pct) ? "—" : Math.Round(pct).ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        // STATS QP + RANKED: per hero, games / wins / losses / time added up; kills, deaths, assists a game weighted by games;
        // per-10-minute numbers weighted by time; KDA worked out again. Anything else comes from the side with more games.
        internal static IDictionary<string, object> MergeHeroStats(IDictionary<string, object> a, IDictionary<string, object> b)
        {
            bool ea = a == null || a.Count == 0, eb = b == null || b.Count == 0;
            if (ea && eb) return a ?? b;
            if (eb) return a; if (ea) return b;
            var o = new Dictionary<string, object>();
            foreach (var id in (ea ? new string[0] : a.Keys.ToArray()).Concat(eb ? new string[0] : b.Keys.ToArray()).Distinct())
            {
                object x = !ea && a.ContainsKey(id) ? a[id] : null, y = !eb && b.ContainsKey(id) ? b[id] : null;
                if (x == null || y == null) { o[id] = x ?? y; continue; }
                Func<object, string, double> n = (e, k) => { double v = J.N(e, k); return double.IsNaN(v) ? 0 : v; };
                double gx = n(x, "g"), gy = n(y, "g"), g = gx + gy, px = n(x, "pt"), py = n(y, "pt"), pt = px + py;
                var bigger = (gx >= gy ? x : y) as IDictionary<string, object>;
                var m = bigger != null ? new Dictionary<string, object>(bigger) : new Dictionary<string, object>();
                foreach (var k in new[] { "g", "w", "l", "pt", "swaps" }) m[k] = n(x, k) + n(y, k);
                if (double.IsNaN(J.N(x, "pt")) && double.IsNaN(J.N(y, "pt"))) m.Remove("pt");
                foreach (var k in new[] { "k", "d", "a" })
                {
                    double vx = J.N(x, k), vy = J.N(y, k);
                    if (double.IsNaN(vx) && double.IsNaN(vy)) { m.Remove(k); continue; }
                    double wx = double.IsNaN(vx) ? 0 : gx, wy = double.IsNaN(vy) ? 0 : gy;
                    m[k] = wx + wy > 0 ? Math.Round(((double.IsNaN(vx) ? 0 : vx * wx) + (double.IsNaN(vy) ? 0 : vy * wy)) / (wx + wy), 1) : 0.0;
                }
                foreach (var k in new[] { "kos10", "ast10", "fin10" })
                {
                    double vx = J.N(x, k), vy = J.N(y, k);
                    if (double.IsNaN(vx) && double.IsNaN(vy)) { m.Remove(k); continue; }
                    if (double.IsNaN(vx)) { m[k] = vy; continue; } if (double.IsNaN(vy)) { m[k] = vx; continue; }
                    m[k] = pt > 0 ? Math.Round((vx * px + vy * py) / pt, 2) : Math.Round((vx + vy) / 2, 2);
                }
                if (m.ContainsKey("k") && m.ContainsKey("d"))
                {
                    double k0 = J.N(m, "k"), d0 = J.N(m, "d"), a0 = m.ContainsKey("a") ? J.N(m, "a") : 0;
                    m["kda"] = Math.Round(d0 > 0 ? (k0 + a0) / d0 : k0 + a0, 2);
                }
                m["top"] = null;   // a "top %" can't be added up
                if (J.S(x, "src") == "saved" || J.S(y, "src") == "saved") m["src"] = "saved";
                o[id] = m;
            }
            return o;
        }

        // "nothing here yet": a title, one plain sentence, and the buttons that get you there
        internal FrameworkElement EmptyState(string title, string text, params Tuple<string, Action>[] actions)
        {
            var s = new StackPanel { Tag = "empty:state", Margin = new Thickness(0, 4, 0, 0) };
            if (!string.IsNullOrEmpty(title)) s.Children.Add(U.T(title, 13, P.Text, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(text)) { var t = U.T(text, 12.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 0); s.Children.Add(t); }
            if (actions != null && actions.Length > 0)
            {
                var r = U.Wrap(); r.Margin = new Thickness(0, 8, 0, 0);   // same inset as HOME's ADD MY UID (ALIGN)
                foreach (var a in actions.Where(x => x != null))
                {
                    var act = a.Item2; var b = U.Button(a.Item1, () => act()); b.Tag = "empty:action"; b.Margin = new Thickness(0, 0, 6, 4); r.Children.Add(b);
                }
                s.Children.Add(r);
            }
            return s;
        }
        // the buttons new players need most, ready to hand to EmptyState
        Tuple<string, Action> ActUid() { return Tuple.Create<string, Action>("👤 Add my UID", () => ShowSetup(false)); }
        Tuple<string, Action> ActReadScreen() { return Tuple.Create<string, Action>("Read my screen (" + MatchHotkeyText() + ")", ReadScreenNow); }
        Tuple<string, Action> ActCounter() { return Tuple.Create<string, Action>("COUNTER PICK", () => Show("counter")); }
        Tuple<string, Action> ActUpdate() { return Tuple.Create<string, Action>("⟳ Update", ShowUpdates); }
        bool HasUid { get { return uidOk.IsMatch(J.S(cfg, "player_id")); } }
        // no games yet: with no UID, the first step is the UID; with one, play and update (or read the scoreboard off the screen)
        internal FrameworkElement GamesEmpty(string what)
        {
            return !HasUid
                ? EmptyState("Add your Marvel Rivals UID first", what + " come from your own games: Timestream finds them with your UID (on your in-game profile). Nothing is read from the game.", ActUid(), ActReadScreen())
                : EmptyState("No games saved yet", what + " show up after your next game: press Update at the top, or read the end-of-match scoreboard.", ActUpdate(), ActReadScreen());
        }
        // the card STATS, MY POOL, RANKED PLAN and PROFICIENCY show before there is any profile
        internal UIElement NoProfileCard(string withUid)
        {
            return U.Card(!HasUid
                ? EmptyState("Add your Marvel Rivals UID", "Your stats, pool and plan come from your own public profile. Until then, the hero pages, Counter pick and the Tier list work for everyone.", ActUid(), ActCounter())
                : EmptyState("Nothing yet", withUid, ActUpdate()));
        }

        // ---- self-test: a fresh install (no UID, no saved games, no notes, no scoreboard)
        void FreshInstallSelfTests(Action<string, Action> step, string[] pages)
        {
            step("1.6.10 fresh install: every page with no UID, games, notes or scoreboard (no errors, no NaN, ALIGN at full width, 1440, 860)", () =>
            {
                var dd = D as Dictionary<string, object>; if (dd == null) return;
                var keepD = new Dictionary<string, object>(dd);
                object keepUid = cfg.ContainsKey("player_id") ? cfg["player_id"] : null;
                var keepReplays = replays; var keepMs = matchStatsCache; var keepMsAt = matchStatsAt; var keepMo = momentsCache; var keepMoAt = momentsCacheAt;
                var keepBoards = liveBoards.ToList(); string keepInspect = inspectId; var keepRows = liveRows; string keepHero = statsHero, keepMode = statsMode;
                double w0 = Width, h0 = Height;
                string errLog = Path.Combine(root, "data", "error.log"); long err0 = File.Exists(errLog) ? new FileInfo(errLog).Length : 0;
                var found = new List<string>();
                try
                {
                    foreach (var k in new[] { "player", "mine", "pool" }) dd.Remove(k);
                    cfg["player_id"] = "";
                    replays = new Dictionary<string, object> { { "codes", new Dictionary<string, object>() }, { "saved", new Dictionary<string, object>() } };
                    matchStatsCache = new Dictionary<string, object>(); matchStatsAt = DateTime.Now.AddDays(1);
                    momentsCache = new Dictionary<string, object>(); momentsCacheAt = DateTime.Now.AddDays(1);
                    liveBoards.Clear(); inspectId = ""; liveRows = null; statsHero = null;
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    foreach (var size in new[] { new Size(w0, h0), new Size(1440, 1000), new Size(860, 1000) })
                    {
                        Width = size.Width; Height = size.Height; UpdateLayout(); CheckNarrow();
                        foreach (var pg in pages)
                            foreach (var mode in pg == "stats" ? new[] { "qp", "all", "ranked" } : new[] { "" })
                            {
                                if (mode != "") statsMode = mode;
                                string at = pg + (mode != "" ? "/" + mode : "") + " " + (int)size.Width + "px";
                                try { found.AddRange(AlignScan(pg, (int)size.Width + "px fresh")); }
                                catch (Exception ex) { found.Add(at + ": " + ex.GetType().Name + " " + ex.Message); continue; }
                                var bad = pg == "notes" ? null : all((DependencyObject)Content).OfType<TextBlock>().Select(t => t.Text ?? "").FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"(^|[^A-Za-z])(NaN|-?Infinity|∞)([^A-Za-z]|$)") && !t.Contains("never"));   // patch notes promise "never shows NaN"
                                if (bad != null) found.Add(at + ": shows \"" + (bad.Length > 60 ? bad.Substring(0, 60) : bad) + "\"");
                            }
                    }
                    // the cards a new player sees on MATCH and STATS say what to do next
                    Width = w0; Height = h0; UpdateLayout(); CheckNarrow();
                    Show("match");
                    if (!all((DependencyObject)Content).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "empty:action"))) found.Add("MATCH: no next-step button on a fresh install");
                }
                finally
                {
                    dd.Clear(); foreach (var kv in keepD) dd[kv.Key] = kv.Value;
                    if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid;
                    replays = keepReplays; matchStatsCache = keepMs; matchStatsAt = keepMsAt; momentsCache = keepMo; momentsCacheAt = keepMoAt;
                    liveBoards.Clear(); foreach (var kv in keepBoards) liveBoards[kv.Key] = kv.Value; inspectId = keepInspect; liveRows = keepRows; statsHero = keepHero; statsMode = keepMode;
                    Width = w0; Height = h0; UpdateLayout(); CheckNarrow(); Show("home");
                }
                long err1 = File.Exists(errLog) ? new FileInfo(errLog).Length : 0;
                if (err1 > err0) found.Add("data\\error.log grew by " + (err1 - err0) + " bytes");
                if (found.Count > 0) throw new Exception(found.Distinct().Count() + " fresh-install problems:\r\n  FRESH " + string.Join("\r\n  FRESH ", found.Distinct().Take(40)));
            });
            step("1.6.10 rates: no percentage from under 3 games, never NaN; STATS QP + RANKED adds up", () =>
            {
                if (RateText(1, 1) != "needs 3 games (1/3)" || RateText(0, 0) != "needs 3 games (0/3)" || RateText(2, 3) != "67%" || RateText(double.NaN, double.NaN) != "needs 3 games (0/3)") throw new Exception("RateText");
                if (PctText(50, 2) != "needs 3 games (2/3)" || PctText(double.NaN, 9) != "—" || PctText(58.4, 9) != "58%") throw new Exception("PctText");
                var q = new Dictionary<string, object> { { "1059", new Dictionary<string, object> { { "g", 30.0 }, { "w", 20.0 }, { "l", 10.0 }, { "pt", 18000.0 }, { "k", 20.0 }, { "d", 5.0 }, { "a", 3.0 }, { "kos10", 25.0 }, { "kda", 4.6 } } } };
                var r = new Dictionary<string, object> { { "1059", new Dictionary<string, object> { { "g", 10.0 }, { "w", 4.0 }, { "l", 6.0 }, { "pt", 6000.0 }, { "k", 12.0 }, { "d", 7.0 }, { "a", 5.0 }, { "kos10", 17.0 }, { "top", 80.0 } } }, { "1054", new Dictionary<string, object> { { "g", 1.0 }, { "w", 0.0 } } } };
                var m = MergeHeroStats(q, r); var h = m["1059"];
                if (m.Count != 2 || J.N(h, "g") != 40 || J.N(h, "w") != 24 || J.N(h, "pt") != 24000 || J.N(h, "k") != 18 || J.N(h, "d") != 5.5 || J.N(h, "a") != 3.5 || J.N(h, "kos10") != 23 || J.G(h, "top") != null)
                    throw new Exception("merge: " + string.Join(", ", ((IDictionary<string, object>)h).Select(kv => kv.Key + "=" + kv.Value)));
                if (Math.Abs(J.N(h, "kda") - 3.91) > 0.01) throw new Exception("merged KDA " + J.N(h, "kda"));
                if (J.N(q["1059"], "g") != 30) throw new Exception("merge changed its input");
                if (MergeHeroStats(null, null) != null || MergeHeroStats(q, null) != q) throw new Exception("merge with nothing");
            });
        }
    }
}
