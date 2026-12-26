// Timestream 3.0.3: what the first kill of a fight decides (You and Ranked), the ranked-only ult tile, the texts for the enemy hero list and
// the Ultimates grade, and data updates that can overlap without mixing each other up.
// The first kill comes from the whole kill feed of a game ("kl" and "ft" in data\inbox-matches.json), both teams. The older counts in "ev"
// (ok, okw, od, odw) are your own first kill or death in a fight, which can come after someone else's: never call those an opening kill.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class First303
    {
        internal const int Firm = 15;   // under this many fights: numbers only, no colour and no conclusion
        internal class Tally
        {
            public int Won, Lost, Even; public int N { get { return Won + Lost + Even; } }
            internal string Text { get { return N == 0 ? "none yet" : Won + " won"; } }
            internal string Sub { get { return N == 0 ? "" : Lost + " lost · " + Even + " even · " + N + (N == 1 ? " fight" : " fights"); } }
        }
        internal class Sum { public int Games, Partly; public Tally Kill = new Tally(), Death = new Tally(); }
        static double At(object[] a, int i) { double v; return a != null && a.Length > i && a[i] != null && ExternalIngestSource.Num(a[i], out v) ? v : double.NaN; }
        // a game counts when nearly all its kills are known (the same 80% rule as the scoreboard's first kills) and one row is yours
        internal static Sum Read(IEnumerable<object> games)
        {
            var o = new Sum();
            foreach (var e in games ?? new object[0])
            {
                var kl = J.A(e, "kl").Select(J.Arr).Where(k => k.Length >= 4 && !double.IsNaN(At(k, 0))).OrderBy(k => At(k, 0)).ToList(); var ft = J.A(e, "ft"); if (kl.Count == 0 || ft.Length == 0) continue;
                var lob = J.A(e, "lob"); int me = Array.FindIndex(lob, x => J.N(x, "me") == 1); if (me < 0) continue;
                if (Timeline206.Cover(e) < Timeline206.Enough) { o.Partly++; continue; }
                o.Games++;
                foreach (var f in ft)
                {
                    double s = J.N(f, "s"), z = J.N(f, "e"), w = J.N(f, "w"); if (w != 1 && w != 0 && w != -1) continue;
                    var k = kl.FirstOrDefault(x => At(x, 0) >= s && At(x, 0) <= z); if (k == null) continue;
                    var t = At(k, 1) == 1 && At(k, 2) == me ? o.Kill : At(k, 1) == -1 && At(k, 3) == me ? o.Death : null; if (t == null) continue;
                    if (w == 1) t.Won++; else if (w == 0) t.Lost++; else t.Even++;
                }
            }
            return o;
        }
        // one sentence, only when both sides have enough fights
        internal static string Say(Sum s)
        {
            if (s.Kill.N < Firm || s.Death.N < Firm) return "Too few fights to say what it means yet. From " + Firm + " of each on, this says it in words.";
            double a = 100.0 * s.Kill.Won / s.Kill.N, b = 100.0 * s.Death.Won / s.Death.N;
            return "Your team won " + Math.Round(a) + "% of the fights you opened with a kill, and " + Math.Round(b) + "% of those where you died first." + (a - b >= 25 ? " Let someone else take the first contact." : "");
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ YOU: what the first kill decides
        FrameworkElement YouFirst303(List<You206.Game> live)
        {
            var r = First303.Read(live.Select(g => g.Raw)); if (r.Games == 0) return null;
            var s = new StackPanel { Tag = "you:first" }; s.Children.Add(U.Section("What the first kill decides")); var w = U.Wrap(); bool firm = r.Kill.N >= First303.Firm && r.Death.N >= First303.Firm;
            w.Children.Add(Tile206("YOU GOT THE FIRST KILL", r.Kill.Text, firm ? (Brush)P.Green : P.Text, r.Kill.Sub)); w.Children.Add(Tile206("YOU DIED FIRST", r.Death.Text, firm ? (Brush)P.Orange : P.Text, r.Death.Sub)); s.Children.Add(w);
            s.Children.Add(Line206(First303.Say(r), 12.5, P.Text, 6));
            s.Children.Add(Line206("The very first kill of a fight, both teams counted, from " + GamesN206(r.Games) + " where nearly every kill is known." + (r.Partly == 0 ? "" : " " + GamesN206(r.Partly) + (r.Partly == 1 ? " is" : " are") + " left out: too many kills weren't seen.") + " Even = neither team got 2 kills ahead.", 11.5, P.Dim2, 4));
            return s;
        }

        // ------------------------------------------------------------ RANKED: tiles, Competitive only
        IEnumerable<object> RankedInbox303() { return InboxMatchesRead().Values.Where(x => J.S(x, "mode") == "Competitive"); }
        // no ranked game with all its kills known = no tile
        void FirstTiles303(Action<string, Border, string> tile)
        {
            var r = First303.Read(RankedInbox303()); if (r.Games == 0) return;
            string tip = "The very first kill of each fight, from " + (r.Games == 1 ? "1 ranked game" : r.Games + " ranked games") + " where nearly every kill is known. Quick Play isn't counted."; string from = r.Games == 1 ? "1 game" : r.Games + " games";
            foreach (var x in new[] { new { L = "YOU GOT THE FIRST KILL", T = r.Kill, C = (Brush)P.Green, K = "plan:tile:opening" }, new { L = "YOU DIED FIRST", T = r.Death, C = (Brush)P.Orange, K = "plan:tile:diedfirst" } })
                tile(tip, Tile(x.L, x.T.Text, x.T.N >= First303.Firm ? x.C : P.Text, (x.T.N == 0 ? "" : x.T.Sub + " · ") + from, double.NaN, null), x.K);
        }
        int RankedUltMarks303()
        {
            var all = ReplaySaved as IDictionary<string, object>; if (all == null) return 0; var mode = new Dictionary<string, string>(); foreach (var m in J.A(J.G(D, "player"), "recent")) mode[J.S(m, "id")] = J.S(m, "mode");
            return all.Where(kv => { string m; return (mode.TryGetValue(kv.Key, out m) ? m : J.S(kv.Value, "mode")) == "Competitive"; }).Sum(kv => J.A(kv.Value, "marks").Count(m => MarkKindOf(m) == "ult"));
        }
        internal string UltValueRanked303() { return UltValueText(RankedInbox303()); }
        void UltTile303(Action<string, Border, string> tile)
        {
            int marks = RankedUltMarks303(); string v = UltValueRanked303(); if (marks == 0 && v == "") return; var p = v.Split(' ');
            tile("Your ranked games only, Quick Play isn't counted. " + (marks > 0 ? "The ults you marked on a game." : "Your ults, and how many got a kill in the next " + (int)UltWindow + " s."),
                Tile(marks > 0 ? "ULT MARKERS" : "YOUR ULTS", marks > 0 ? marks.ToString(CultureInfo.InvariantCulture) : p[0] + " of " + p[2], marks > 0 ? (Brush)P.Yellow : P.Text, v != "" ? v : "what they got wasn't recorded", double.NaN, null), "plan:tile:ults");
        }

        // ------------------------------------------------------------ texts
        // enemy heroes need more games than your own heroes and maps before a verdict: 5, like the other tables. Older data has no number for it.
        internal static int EnemyMin303(object ledger) { double n = J.N(ledger, "enemyMin"); return n >= 5 ? (int)n : 5; }
        internal static string EnemyFrom303(object ledger) { double n = J.N(ledger, "enemyGames"); return n > 0 ? (n == 1 ? "the 1 saved game" : "the " + n + " saved games") + " with both teams on the scoreboard" : "your saved scoreboards"; }
        internal static string UltGrade303(object a)
        {
            double sc = J.N(a, "score"), n = J.N(a, "n"), u = J.N(a, "u"), hit = J.N(a, "hit"), g = J.N(a, "g"); string got = hit + " of " + u + " ults got a kill within 8 s, in " + (n > g ? "your last " + g + " games" : g == 1 ? "1 game" : g + " games") + " where your ults were read";
            return double.IsNaN(sc) ? J.S(a, "l") + ": not graded yet, needs 5 games (you have " + n + "). So far " + got : J.S(a, "l") + ": " + J.S(a, "grade") + " (" + sc + "/100). " + got;
        }

        // ------------------------------------------------------------ data updates
        // Each update keeps its own process. Before, the finish step asked the shared field, which could already hold the next update: "Process
        // must exit before requested information can be determined". done(exit code, true when no newer update has started since)
        Process StartUpdater303(ProcessStartInfo psi, Action<string> line, Action<int, bool> done)
        {
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) => { if (e.Data == null) return; string t = e.Data; Dispatcher.BeginInvoke(new Action(() => { if (ReferenceEquals(p, updater)) line(t); })); };
            p.ErrorDataReceived += (s, e) => { };
            p.Exited += (s, e) => { int code; try { code = p.ExitCode; } catch { code = -1; } Dispatcher.BeginInvoke(new Action(() => done(code, ReferenceEquals(p, updater)))); };
            p.Start(); updater = p;   // only once it runs: a process that never started can't be asked whether it has ended
            p.BeginOutputReadLine(); p.BeginErrorReadLine(); return p;
        }

        // pictures: opens the fold a card is in and scrolls to it
        void Tagged303(string tag)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            var el = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => Equals(x.Tag, tag)); if (el == null) throw new Exception("not on the page: " + tag);
            for (DependencyObject u = el; u != null; u = LogicalTreeHelper.GetParent(u)) { var f = u as FrameworkElement; if (f != null && f.Visibility == Visibility.Collapsed) f.Visibility = Visibility.Visible; }
            UpdateLayout(); el.BringIntoView(); UpdateLayout();
        }

        // ------------------------------------------------------------ self-tests
        void Gaps303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<DependencyObject, List<string>> texts = d => all(d).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
            // you are row 1. Fights: you open and win; you die first and lose; a teammate opens and you kill second (counts for neither); you open, even
            Func<string, object, Dictionary<string, object>> game = (mode, seen) =>
            {
                var e = M206("t", 1797000000, "mode", mode, "map", "Test Map", "hero", "1036", "out", "win", "k", 5, "d", 2, "a", 1, "dur", 600, "kind", "ocr", "name", "collector",
                    "lob", L206(M206("s", 1, "me", 0, "h", L206("1047")), M206("s", 1, "me", 1, "h", L206("1036")), M206("s", 0, "me", 0, "h", L206("1048"))),
                    "kl", L206(L206(5, 1, 1, 2, "1036", "1048"), L206(20, 1, 1, 2, "1036", "1048"), L206(22, -1, 2, 1, "1048", "1036"), L206(60, -1, 2, 1, "1048", "1036"), L206(63, 1, 1, 2, "1036", "1048"), L206(100, 1, 0, 2, "1047", "1048"), L206(102, 1, 1, 2, "1036", "1048"), L206(140, 1, 1, 2, "1036", "1048")),
                    "ft", L206(M206("s", 20, "e", 30, "w", 1), M206("s", 60, "e", 70, "w", 0), M206("s", 100, "e", 110, "w", 1), M206("s", 140, "e", 140, "w", -1), M206("s", 200, "e", 210, "w", 1)),
                    "ev", M206("fights", 5, "ok", 3, "od", 1, "fr", 5, "fw", 3, "okw", 2, "odw", 0, "ultU", 2, "ultR", 1, "ultHit", 1, "ultK", 2), "evs", L206(M206("a", 20, "t", "kill", "h", "1048")));
                if (seen != null) e["seen"] = seen; return e;
            };
            Func<First303.Tally, string> tl = t => t.Won + "-" + t.Lost + "-" + t.Even;
            step("rank points: a reading that comes after the game builds the numbers again, once", () =>
            {
                DateTime d = new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc), r = d.AddSeconds(40), n = d.AddSeconds(50);
                if (!RankDue303(r, d, DateTime.MinValue, n)) throw new Exception("a newer reading isn't taken");
                if (RankDue303(r, d, r, n)) throw new Exception("the same reading asks twice");
                if (RankDue303(r, r.AddSeconds(5), DateTime.MinValue, n)) throw new Exception("numbers already newer than the reading");
                if (RankDue303(r, d, DateTime.MinValue, r.AddSeconds(1))) throw new Exception("taken while the file may still be written");
            });
            step("hero forms: a heading over each form's abilities, and no quiz question asked twice with two answers", () =>
            {
                var hk = heroes.FirstOrDefault(h => h.Name == "Hulk"); if (hk == null) return; var keep = page; try { SelectHero(hk.Id); UpdateLayout(); Func<DependencyObject, IEnumerable<DependencyObject>> walk = null; walk = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => walk(c)));
                    var got = walk(content).OfType<TextBlock>().Where(x => Equals(x.Tag, "hero:form")).Select(x => x.Text).ToList(); if (string.Join("|", got) != "BRUCE BANNER|HERO HULK|MONSTER HULK") throw new Exception("forms: " + string.Join("|", got)); }
                finally { Show(keep); }
                var twice = Facts206().GroupBy(f => f.Id).FirstOrDefault(x => x.Count() > 1 && x.Select(f => f.Answer).Distinct().Count() > 1); if (twice != null) throw new Exception("two answers: " + twice.Key);
            });
            step("3.0.3 first kill of a fight: the real first one of both teams, won / lost / even, partly watched games left out", () =>
            {
                var r = First303.Read(new object[] { game("Quick Play", null) }); eq("you first", tl(r.Kill), "1-0-1"); eq("died first", tl(r.Death), "0-1-0"); eq("games", r.Games, 1);
                r = First303.Read(new object[] { game("Quick Play", M206("kills", 7, "of", 10)), game("Quick Play", M206("kills", 8, "of", 10)) }); eq("under 80% is out", r.Games + " " + r.Partly, "1 1");
                var bad = game("Quick Play", null); ((Dictionary<string, object>)J.A(bad, "lob")[1])["me"] = 0; eq("no row of yours", First303.Read(new object[] { bad, M206("ev", M206("ok", 5, "okw", 5, "fr", 5)), null }).Games, 0); eq("nothing", First303.Read(null).Games, 0);
                var few = new First303.Sum(); few.Kill.Won = 14; few.Death.Lost = 30; if (!First303.Say(few).StartsWith("Too few")) throw new Exception("a conclusion from 14 fights"); few.Kill.Won = 15; eq("enough", First303.Say(few).Contains("100%") && First303.Say(few).Contains("0% of those where you died first"), true);
            });
            step("3.0.3 You and Ranked: first kill tiles and your ults, Ranked counts Competitive only and hides what it can't know", () =>
            {
                string keep = inboxMatchesTest, tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-gaps-" + Guid.NewGuid().ToString("N") + ".json"), kh = youHero206; bool kn = narrow; int marks = RankedUltMarks303();
                Action<Dictionary<string, object>> put = d => { WriteJsonFile(tmp, d, false, true); inboxCache = null; own206 = null; };
                Func<Dictionary<string, Border>> tiles = () => { var o = new Dictionary<string, Border>(); Action<string, Border, string> add = (tip, b, tag) => o[tag] = b; FirstTiles303(add); UltTile303(add); return o; };
                try
                {
                    inboxMatchesTest = tmp; youHero206 = ""; put(new Dictionary<string, object> { { "m:q", game("Quick Play", null) } }); eq("only Quick Play: no tile", tiles().Keys.Count(k => k != "plan:tile:ults" || marks == 0), 0);
                    var own = M206("ev", M206("ok", 3, "okw", 2, "fr", 4), "mode", "Competitive", "hero", "1036", "t", 5); put(new Dictionary<string, object> { { "m:o", own } }); eq("only your own kill feed: no opening kill", tiles().ContainsKey("plan:tile:opening"), false);
                    put(new Dictionary<string, object> { { "m:q", game("Quick Play", null) }, { "m:c", game("Competitive", null) } }); var t = tiles(); foreach (var k in new[] { "plan:tile:opening", "plan:tile:diedfirst", "plan:tile:ults" }) if (!t.ContainsKey(k)) throw new Exception("missing " + k);
                    var o1 = texts(t["plan:tile:opening"]); if (!o1.Contains("1 won") || !o1.Any(x => x.Contains("2 fights") && x.EndsWith("1 game"))) throw new Exception("ranked tile: " + string.Join(" | ", o1)); if (marks == 0) eq("ranked ults", UltValueRanked303(), "1 of 2 ults got a kill (2 kills in 8 s)");
                    foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; var c = YouFirst303(OwnGames206().Where(g => g.Live).ToList()); if (c == null) throw new Exception("no card on You"); c.Measure(new Size(nw ? 700 : 1200, 2000)); c.Arrange(new Rect(0, 0, nw ? 700 : 1200, 2000));
                        var x = texts(c); foreach (var need in new[] { "You got the first kill", "You died first", "2 won", "0 won" }) if (!x.Contains(need)) throw new Exception("You card lacks " + need + ": " + string.Join(" | ", x)); if (!x.Any(q => q.Contains("2 games")) || !x.Any(q => q.StartsWith("Too few"))) throw new Exception("You card doesn't say how much it stands on");
                    }
                }
                finally { inboxMatchesTest = keep; inboxCache = null; own206 = null; youHero206 = kh; narrow = kn; try { System.IO.File.Delete(tmp); System.IO.File.Delete(tmp + ".bak"); } catch { } }
            });
            step("3.0.3 enemy heroes and Ultimates: texts say what they stand on, Ultimates isn't ranked against the other areas", () =>
            {
                eq("one", EnemyFrom303(M206("enemyGames", 1)), "the 1 saved game with both teams on the scoreboard"); eq("old data", EnemyFrom303(M206("min", 3)), "your saved scoreboards");
                var a = M206("k", "ults", "l", "Ultimates", "src", "local", "score", 50, "grade", "C", "n", 8, "g", 8, "u", 20, "hit", 10); eq("graded", GradeLine(a), "Ultimates: C (50/100). 10 of 20 ults got a kill within 8 s, in 8 games where your ults were read");
                a["score"] = null; a["n"] = 1; a["g"] = 1; a["u"] = 3; a["hit"] = 1; eq("too few", GradeLine(a), "Ultimates: not graded yet, needs 5 games (you have 1). So far 1 of 3 ults got a kill within 8 s, in 1 game where your ults were read");
                var p = M206("grades", M206("areas", L206(M206("k", "ults", "src", "local", "score", 20), M206("k", "surv", "src", "local", "score", 40)))); eq("areas to compare", string.Join(",", LocalAreas(p).Select(x => J.S(x, "k"))), "surv"); if (!AreaDirective.ContainsKey("surv")) throw new Exception("no advice for Survival");
                var pl = (Dictionary<string, object>)J.G(D, "player"); if (pl == null) return; object kl; pl.TryGetValue("ledger", out kl);
                try
                {
                    pl["ledger"] = M206("min", 3, "enemyGames", 7, "enemies", L206(M206("h", "1036", "g", 5, "w", 1, "wr", 20, "v", "weak"), M206("h", "1048", "g", 4, "w", 4, "wr", 100, "v", "strong"))); var x = texts((DependencyObject)LedgerCard("enemies")); if (!x.Any(q => q.Contains("the 7 saved games")) || !x.Contains("WEAK") || x.Contains("STRONG") || !x.Contains("needs 5 games") || x.Contains("IMPACT") || x.Contains("—")) throw new Exception("enemy list: " + string.Join(" | ", x));
                    pl["ledger"] = M206("min", 3, "enemies", new object[0]); if (!texts((DependencyObject)LedgerCard("enemies")).Any(q => q.StartsWith("Fills in once"))) throw new Exception("empty text");
                }
                finally { if (kl != null) pl["ledger"] = kl; else pl.Remove("ledger"); }
            });
            step("3.0.3 hero page: damage and healing per 10 minutes, more games on a map count more, a dash when yours isn't known", () =>
            {
                Func<double, double, object> gm = (dmg, dur) => M206("dmg", dmg, "dur", dur, "k", 1, "d", 1, "a", 1); var o = Data206.Output(new[] { gm(6000, 600), gm(9000, 600), gm(9000, 600), M206("dur", 600, "k", 1) }); eq("damage", o[0], 8000); eq("healing not read", double.IsNaN(o[1]), true); eq("two games", double.IsNaN(Data206.Output(new[] { gm(1, 900), gm(1, 900) })[0]), true);
                var rows = new object[] { M206("dmg", 10, "pm", 300), M206("dmg", 20, "pm", 100), M206("dmg", 20, "pm", 100), M206("pm", 900) }; eq("weighted", Data206.Weighted(rows, "dmg"), 14); eq("no counts", Data206.Weighted(new object[] { M206("k", 1), M206("k", 2), M206("k", 6) }, "k"), 3); eq("not on the page", double.IsNaN(Data206.Weighted(rows, "heal")), true);
                var d = (Dictionary<string, object>)D; object keep; d.TryGetValue("mapStats", out keep); var h = heroes.First(x => x.Name == "Spider-Man"); var hl = heroes.First(x => x.Role == "Strategist");
                try
                {
                    Func<bool, object> maps = full => { var m = new Dictionary<string, object>(); for (int i = 0; i < 4; i++) { var l = new List<object>(); foreach (var q in new[] { h, hl }) { var r = M206("n", q.Name, "role", q.Role, "k", 10, "d", 5, "a", 5, "conf", "Good"); if (full) { r["id"] = q.Id; r["pm"] = 100; r["dmg"] = 7000; r["heal"] = q == h ? 4 : 18000; r["tk"] = 5500; } l.Add(r); } m["m" + i] = M206("heroes", l.ToArray()); } return m; };
                    d["mapStats"] = maps(true); var a = texts(HeroAvg206(h)); if (!a.Contains("Damage") || !a.Contains("7,000") || !a.Contains("Damage taken") || !a.Contains("5,500") || a.Contains("Healing")) throw new Exception("Spider-Man: " + string.Join(" | ", a)); a = texts(HeroAvg206(hl)); if (!a.Contains("Healing") || !a.Contains("18,000")) throw new Exception("healer: " + string.Join(" | ", a));
                    d["mapStats"] = maps(false); a = texts(HeroAvg206(h)); if (a.Contains("Damage") || a.Contains("Damage taken") || !a.Contains("Kills") || a.Any(x => x.Contains("NaN"))) throw new Exception("an older page: " + string.Join(" | ", a));
                }
                finally { if (keep != null) d["mapStats"] = keep; else d.Remove("mapStats"); }
            });
            step("3.0.3 hero page: the chart's average is the number in the Per 10 minutes table", () =>
            {
                int seen = 0;
                foreach (var h in heroes)
                {
                    var line = HeroLine206(h, AllGames206().Where(g => g.Hero == H4(h.Id)).ToList()); if (line == null) continue; var av = HeroAvg206(h); if (av == null) continue;
                    var o = Data206.Output(OwnFull206(h)); var lt = texts(line); bool heal = lt.Any(x => x.StartsWith("Healing per 10", StringComparison.OrdinalIgnoreCase)), dmg = lt.Any(x => x.StartsWith("Damage per 10", StringComparison.OrdinalIgnoreCase)); if (!heal && !dmg) continue; double v = o[heal ? 1 : 0]; if (double.IsNaN(v)) continue;
                    var at = texts(av); if (!at.Contains(heal ? "Healing" : "Damage")) continue; string n = Num(v, "#,0"); if (!lt.Any(x => x.Contains("your average, " + n + ",")) || !at.Contains(n)) throw new Exception(h.Name + ": " + n + " | " + string.Join(" | ", lt)); seen++;
                }
                if (seen == 0 && AllGames206().Count(g => g.Hero == "1036" && g.Dmg > 0 && g.Dur >= 180) >= 10) throw new Exception("no hero was checked");
            });
            step("3.0.3 data updates: one that ends while the next is running reports its own result, and doesn't touch the next one", () =>
            {
                var keep = updater; Func<string, ProcessStartInfo> cmd = a => new ProcessStartInfo("cmd.exe", "/c " + a) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }; var got = new List<string>(); Process p2 = null;
                try
                {
                    var p1 = StartUpdater303(cmd("echo one& exit 3"), t => got.Add("line " + t), (c, n) => got.Add("first " + c + " " + n)); if (!p1.WaitForExit(15000)) throw new Exception("the first one hangs"); Thread.Sleep(300);
                    p2 = StartUpdater303(cmd("ping -n 3 127.0.0.1 >nul"), t => { }, (c, n) => got.Add("second " + c + " " + n));   // the first one's finish step is still waiting in line
                    Action pump = () => { Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle); Thread.Sleep(30); };
                    var w = Stopwatch.StartNew(); while (got.Count < 1 && w.ElapsedMilliseconds < 5000) pump(); eq("while the second runs", string.Join(", ", got), "first 3 False"); eq("the second still runs", p2.HasExited, false);
                    while (got.Count < 2 && w.ElapsedMilliseconds < 20000) pump(); eq("both", string.Join(", ", got), "first 3 False, second 0 True");
                    try { StartUpdater303(new ProcessStartInfo("no-such-program-303.exe") { UseShellExecute = false }, null, null); throw new Exception("a missing program started"); } catch (System.ComponentModel.Win32Exception) { } eq("a failed start leaves the last one", ReferenceEquals(updater, p2), true);
                }
                finally { updater = keep; if (p2 != null && !p2.HasExited) try { p2.Kill(); } catch { } }
            });
        }
    }
}
