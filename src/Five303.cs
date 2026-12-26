// Timestream 3.0.3: five things the match and You pages lacked (2026-12-24): when you play best, how your deaths split up, your share of the
// team, your average place per hero, and how long your ult takes to charge. All from games already saved on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Five303
    {
        // ---- when you play best: six blocks of four hours, by the time a game started
        internal const int Firm = 10; internal const double Off = 8;   // under 10 games no colour and no conclusion; 8 points off your usual win rate counts
        internal class Slot { public int Block, Won, Lost, Ranked; public double Points; public int N { get { return Won + Lost; } } public double Rate { get { return N == 0 ? double.NaN : 100.0 * Won / N; } } }
        internal static string BlockName(int b) { return new[] { "12 AM to 4 AM", "4 AM to 8 AM", "8 AM to 12 PM", "12 PM to 4 PM", "4 PM to 8 PM", "8 PM to 12 AM" }[b]; }
        internal static double Start(One206 g) { return g.Dur > 0 ? g.T - g.Dur : g.T; }
        internal static List<Slot> Clock(IEnumerable<One206> games, Func<double, DateTime> local)
        {
            return games.Where(g => g.Out == "win" || g.Out == "loss").GroupBy(g => local(Start(g)).Hour / 4).OrderBy(q => q.Key).Select(q =>
            {
                var rd = q.Where(g => g.Mode == "Competitive").Select(g => J.N(g.Row, "rd")).Where(v => !double.IsNaN(v) && Math.Abs(v) >= 0.5).ToList();
                return new Slot { Block = q.Key, Won = q.Count(g => g.Out == "win"), Lost = q.Count(g => g.Out == "loss"), Ranked = rd.Count, Points = rd.Sum() };
            }).ToList();
        }
        internal static string ClockSays(List<Slot> l)
        {
            var firm = l.Where(s => s.N >= Firm).ToList(); int n = l.Sum(s => s.N); if (n == 0) return ""; double all = 100.0 * l.Sum(s => s.Won) / n;
            if (firm.Count < 2) return "Too few games at different times to compare them yet. A time of day counts from " + Firm + " games on.";
            var a = firm.OrderByDescending(s => s.Rate).First(); var z = firm.OrderBy(s => s.Rate).First(); if (a.Rate - z.Rate < Off) return "The time of day makes little difference for you.";
            return "You win most from " + BlockName(a.Block) + " (" + Math.Round(a.Rate) + "%) and least from " + BlockName(z.Block) + " (" + Math.Round(z.Rate) + "%). Your usual is " + Math.Round(all) + "%.";
        }

        // ---- how your deaths split up: each death in one group, the first that fits
        internal static readonly string[][] Kinds = {
            new[] { "traded", "TRADED", "you got a kill within 5 s of it" }, new[] { "late", "FIGHT ALREADY LOST", "your team was 2 or more players down" }, new[] { "alone", "FAR FROM YOUR TEAM", "nobody within 20 m, replay files only" },
            new[] { "first", "FIRST TO DIE", "nobody on your team had died in that fight" }, new[] { "mid", "DURING THE FIGHT", "not first to die, and not 2 players down" }, new[] { "", "NOT CLEAR", "how many were alive wasn't read" } };
        internal static string Kind(You206.Game g, FightEvent206 d)
        {
            if (g.Ev.Any(k => k.Type == "kill" && Math.Abs(k.At - d.At) <= FightEngine206.Trade)) return "traded";
            if (d.Them - d.Us >= FightEngine206.Down) return "late"; if (d.Near >= FightEngine206.Far) return "alone";
            var f = g.Read.Fights.FirstOrDefault(x => d.At >= x.Start - 1 && d.At <= x.End + 1);
            if (f != null && f.Open == -1 && !g.Ev.Any(e => e.Type == "death" && e.At < d.At && e.At >= f.Start - 1)) return "first";
            return d.Us >= 0 && d.Them >= 0 ? "mid" : "";
        }
        internal static Dictionary<string, int> Split(IEnumerable<You206.Game> games)
        {
            var o = Kinds.ToDictionary(k => k[0], k => 0); foreach (var g in games) foreach (var d in g.Ev.Where(e => e.Type == "death")) o[Kind(g, d)]++; return o;
        }

        // ---- your share of the team: only when all six rows of your side have the number
        internal class Share { public string Key, Name; public double Mine, Team; public int Place, Tied; public double Part { get { return 100 * Mine / Team; } } }
        internal static List<Share> Shares(List<Board206.Row> all)
        {
            var o = new List<Share>(); var team = all.Where(r => r.Mine).ToList(); var me = team.FirstOrDefault(r => r.Me); if (me == null || team.Count != 6) return o;
            Action<string, string, Func<Board206.Row, double>> add = (k, n, v) =>
            {
                double sum = team.Sum(v), mv = v(me); if (!(sum > 0) || team.Any(r => !r.Has(k))) return; bool few = k == "d";
                o.Add(new Share { Key = k, Name = n, Mine = mv, Team = sum, Place = 1 + team.Count(r => few ? v(r) < mv : v(r) > mv), Tied = team.Count(r => v(r) == mv) - 1 });
            };
            add("fh", "FINAL HITS", r => r.Fh); add("dmg", "DAMAGE", r => r.Dmg); if (me.Role == "Strategist") add("heal", "HEALING", r => r.Heal); add("tk", "DAMAGE TAKEN", r => r.Tk); add("d", "DEATHS", r => r.D); return o;
        }
        internal static string PlaceSays(Share s) { string t = s.Tied > 0 ? "tied for " : "", w = s.Key == "d" ? "fewest" : "most"; return s.Place == 1 ? t + w + " on your team" : t + MainWindow.Ordinal303(s.Place) + " " + w + " on your team"; }

        // ---- time to charge: from the ult before (or the start of the match) until it was ready, without the 10 s of each respawn
        internal class Charge { public double From, Ready, Took, Used = double.NaN; }
        internal const double Respawn = 10, Least = 40, Swap = 30;
        internal static List<Charge> Charges(You206.Game g)
        {
            var uc = J.A(g.Raw, "uc").Select(J.Arr).Where(a => a.Length == 2).Select(a => new[] { Review206.Raw(a[0]), Review206.Raw(a[1]) }).Where(a => a[0] >= 0 && a[0] < 7200 && a[1] >= 0 && a[1] <= 200).OrderBy(a => a[0]).Take(1500).ToList();
            var ults = g.Ev.Where(e => e.Type == "ult").Select(e => e.At).OrderBy(x => x).ToList(); var o = new List<Charge>(); var from = new List<double>();
            if (uc.Count > 0 && uc[0][0] <= 15 && uc[0][1] <= 10) from.Add(0); from.AddRange(ults);   // watched from the start, or the first charge isn't known
            foreach (double s in from)
            {
                double use = ults.Where(u => u > s).DefaultIfEmpty(double.NaN).First(), end = double.IsNaN(use) ? 7200 : use;
                var said = g.Ev.Where(e => e.Type == "ready" && e.At > s && e.At <= end).Select(e => e.At); var seen = uc.Where(a => a[0] > s + 8 && a[0] <= end && a[1] >= 100).Select(a => a[0]);
                double at = said.Concat(seen).DefaultIfEmpty(double.NaN).Min(); if (double.IsNaN(at) && !double.IsNaN(use) && uc.Any(a => a[0] >= use - 15 && a[0] < use && a[1] >= 85)) at = use;   // used the moment it was ready
                if (double.IsNaN(at)) continue;
                // the charge fell twice in a row without an ult: you changed hero, so this charge belongs to neither
                double top = 0; int low = 0; bool swap = false; foreach (var a in uc.Where(a => a[0] > s + 8 && a[0] < at)) { if (a[1] <= top - Swap) { if (++low >= 2) swap = true; } else { low = 0; top = Math.Max(top, a[1]); } } if (swap) continue;
                double dead = g.Ev.Where(e => e.Type == "death" && e.At >= s && e.At < at).Sum(e => Math.Min(Respawn, at - e.At)), took = at - s - dead; if (took >= Least) o.Add(new Charge { From = s, Ready = at, Took = took, Used = use });
            }
            return o;
        }
    }

    public partial class MainWindow
    {
        internal static string Ordinal303(int n) { return n + OrdinalSuffix(n); }

        // ------------------------------------------------------------ YOU: when you play best
        FrameworkElement YouClock303()
        {
            var gs = Picked206().Where(g => g.Out == "win" || g.Out == "loss").ToList(); if (gs.Count < Five303.Firm) return null; var l = Five303.Clock(gs, UnixToLocal); double all = 100.0 * l.Sum(x => x.Won) / l.Sum(x => x.N); bool pts = l.Any(x => x.Ranked > 0);
            var s = new StackPanel { Tag = "you:clock" }; s.Children.Add(U.Section("When you play best")); s.Children.Add(Line206(Five303.ClockSays(l), 13, P.Text, 0));
            Func<Grid> cols = () => pts ? U.Cols(1.3, 0.6, 0.8, 0.7, 1) : U.Cols(1.3, 0.6, 0.8, 0.7); var h = cols(); int i = 0; foreach (var t in new[] { "TIME OF DAY", "GAMES", "RECORD", "WON", "RANK POINTS" }.Take(pts ? 5 : 4)) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var x in l)
            {
                var r = cols(); bool firm = x.N >= Five303.Firm; r.Children.Add(Cell206(Five303.BlockName(x.Block), P.Text, 0, false)); r.Children.Add(Cell206(x.N.ToString(CultureInfo.InvariantCulture), P.Dim, 1)); r.Children.Add(Cell206(x.Won + "W " + x.Lost + "L", P.Text, 2)); r.Children.Add(Cell206(Num(x.Rate, "0") + "%", !firm ? (Brush)P.Dim : x.Rate >= all + Five303.Off ? P.Green : x.Rate <= all - Five303.Off ? P.Orange : P.Text, 3, true, true));
                if (pts) r.Children.Add(Cell206(x.Ranked == 0 ? "–" : (x.Points > 0 ? "+" : x.Points < 0 ? "−" : "") + Num(Math.Abs(Math.Round(x.Points)), "0") + " in " + GamesN206(x.Ranked), x.Ranked == 0 ? (Brush)P.Dim2 : P.Text, 4)); var row = HoverRow(r); row.Tag = "clock:row"; if (!firm) row.ToolTip = "Under " + Five303.Firm + " games: too few to say anything"; s.Children.Add(row);
            }
            var days = gs.GroupBy(g => UnixToLocal(Five303.Start(g)).DayOfWeek).OrderByDescending(q => q.Count()).ToList(); string more = "You play most on " + days[0].Key + "s (" + GamesN206(days[0].Count()) + ").";
            if (youHero206 == "") { var sit = SessionGroups(gs.Where(g => g.Row != null).Select(g => g.Row), 45 * 60).OrderByDescending(q => q.Count).FirstOrDefault(); if (sit != null && sit.Count > 1) { double b = sit.Max(m => J.N(m, "t")), a = sit.Min(m => J.N(m, "t") - Math.Max(0, double.IsNaN(J.N(m, "dur")) ? 0 : J.N(m, "dur"))); int min = (int)Math.Round((b - a) / 60); more += " Longest sitting: " + GamesN206(sit.Count) + " in " + (min >= 60 ? min / 60 + " h " + min % 60 + " min" : min + " min") + " on " + UnixToLocal(a).ToString("MMM d", CultureInfo.InvariantCulture) + ", " + sit.Count(m => J.S(m, "out") == "win") + " won, " + sit.Count(m => J.S(m, "out") == "loss") + " lost."; } }
            s.Children.Add(Line206(more, 12.5, P.Text, 8)); s.Children.Add(Line206("From " + GamesN206(gs.Count) + (youHero206 == "" ? "" : " on " + HeroNameOf(youHero206)) + ", by when each game started on this PC's clock." + (pts ? " Rank points only where a ranked game has them." : "") + " A sitting = less than 45 minutes between games.", 11.5, P.Dim2, 4)); return s;
        }

        // ------------------------------------------------------------ YOU: how your deaths split up, this season
        FrameworkElement YouDeaths303(List<You206.Game> all)
        {
            var one = AllGames206().Where(g => g.Row != null).ToDictionary2(g => g.Id, g => J.S(g.Row, "sc")); string now = AllGames206().Where(g => g.Row != null && J.S(g.Row, "sc") != "").Select(g => J.S(g.Row, "sc")).LastOrDefault() ?? "";
            var gs = all.Where(g => g.Live && (youHero206 == "" || g.Hero == youHero206)).Where(g => { string c; return now == "" || !one.TryGetValue(g.Id, out c) || c == "" || c == now; }).ToList(); var o = Five303.Split(gs); int n = o.Values.Sum(); if (n < 5) return null;
            var s = new StackPanel { Tag = "you:deaths" }; s.Children.Add(U.Section("How your deaths split up")); var w = U.Wrap(); foreach (var k in Five303.Kinds) { int c = o[k[0]]; if (c == 0) continue; w.Children.Add(Tile206(k[1], Num(100.0 * c / n, "0") + "%", k[0] == "traded" ? (Brush)P.Green : k[0] == "" ? P.Dim : P.Text, c + " of " + n + "\n" + k[2])); } s.Children.Add(w);
            s.Children.Add(Line206("This season, " + n + " deaths seen in " + GamesN206(gs.Count) + " with fight details. Each death is counted once, in the first group that fits.", 11.5, P.Dim2, 6)); return s;
        }

        // ------------------------------------------------------------ YOU: how long your ult takes to charge, per hero
        FrameworkElement YouCharge303(List<You206.Game> all)
        {
            var l = all.Where(g => g.Live && (youHero206 == "" || g.Hero == youHero206)).SelectMany(g => Five303.Charges(g).Select(c => new { g.Hero, c.Took })).GroupBy(x => x.Hero).Where(q => q.Count() >= 3).OrderByDescending(q => q.Count()).Take(6).ToList(); if (l.Count == 0) return null;
            var s = new StackPanel { Tag = "you:charge" }; s.Children.Add(U.Section("Time to charge your ult")); var w = U.Wrap(); foreach (var q in l) w.Children.Add(Tile206(HeroNameOf(q.Key).ToUpperInvariant(), Dur206(q.Average(x => x.Took)), P.Text, "average of " + q.Count())); s.Children.Add(w);
            s.Children.Add(Line206("From using it until it's ready again, without 10 s for each respawn. Only where your charge was read, and from 3 times on a hero.", 11.5, P.Dim2, 6)); return s;
        }

        // ------------------------------------------------------------ MATCH: your share of your team
        FrameworkElement OwnShare303(string id, You206.Game g)
        {
            var l = Five303.Shares(BoardOf206(g)); if (l.Count == 0) return null; var s = new StackPanel { Tag = "review:own:share" }; s.Children.Add(Head206T("YOUR SHARE OF YOUR TEAM", "an even share is 17%")); var w = U.Wrap();
            foreach (var x in l) w.Children.Add(Tile206(x.Name, Num(x.Part, "0") + "%", P.Text, Num(x.Mine, "#,0") + " of " + Num(x.Team, "#,0") + "\n" + Five303.PlaceSays(x))); s.Children.Add(w); return s;
        }
        // average place in the match by game impact, the place each scoreboard shows
        internal double AvgPlace303(IEnumerable<You206.Game> gs, out int n)
        {
            var l = gs.Select(g => BoardOf206(g).FirstOrDefault(r => r.Me)).Where(r => r != null && r.Place > 0).Select(r => (double)r.Place).ToList(); n = l.Count; return n == 0 ? double.NaN : l.Average();
        }

        // ------------------------------------------------------------ self-tests
        void Five303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<string, double, string, double, One206> one = (o, h, mode, rd) => new One206 { Id = o + h + mode + rd, Out = o, Mode = mode, Dur = 600, T = 1797000000 + h * 3600 + 600, Row = M206("rd", rd) }; Func<double, DateTime> loc = t => new DateTime(2026, 12, 11).AddSeconds(t - 1797000000);
            step("3.0.3 when you play best: by the start of the game, ranked points only, no verdict under 10 games", () =>
            {
                var l = Enumerable.Range(0, 10).Select(i => one(i < 7 ? "win" : "loss", 21, "Quick Play", 50)).Concat(Enumerable.Range(0, 10).Select(i => one(i < 3 ? "win" : "loss", 1, "Competitive", i < 3 ? 20 : -10))).Concat(new[] { one("win", 13, "Quick Play", 0), one("", 13, "Quick Play", 0), one("win", 3.95, "Quick Play", 0) }).ToList(); var c = Five303.Clock(l, loc);
                eq("blocks", string.Join(" ", c.Select(x => x.Block + ":" + x.Won + "-" + x.Lost + ":" + x.Ranked + ":" + x.Points)), "0:4-7:10:-10 3:1-0:0:0 5:7-3:0:0"); eq("says", Five303.ClockSays(c), "You win most from 8 PM to 12 AM (70%) and least from 12 AM to 4 AM (36%). Your usual is 55%.");
                eq("few", Five303.ClockSays(c.Skip(1).ToList()).StartsWith("Too few"), true); eq("empty", Five303.ClockSays(new List<Five303.Slot>()), "");
            });
            step("3.0.3 deaths: each one in one group", () =>
            {
                var g = You206.From("x", M206("t", 1797000000, "mode", "Quick Play", "map", "Test Map", "hero", "1036", "out", "win", "dur", 600, "evs", L206(M206("a", 10, "t", "fight", "e", 30, "w", 0, "o", -1), M206("a", 12, "t", "death", "u", 6, "v", 6), M206("a", 25, "t", "death", "u", 3, "v", 5), M206("a", 100, "t", "kill", "h", "1048"), M206("a", 104, "t", "death", "u", 2, "v", 6), M206("a", 200, "t", "death", "u", 5, "v", 5, "n", 31), M206("a", 300, "t", "death", "u", 5, "v", 5), M206("a", 400, "t", "death"))), h => "Duelist", h => h);
                eq("split", string.Join(" ", Five303.Split(new[] { g }).Select(k => k.Key + k.Value)), "traded1 late1 alone1 first1 mid1 1");
            });
            step("3.0.3 share of the team: all six rows or nothing, deaths count the other way", () =>
            {
                Func<int, double, double, bool, Board206.Row> r = (i, fh, d, me) => new Board206.Row { Mine = true, Me = me, Role = "Duelist", Fh = fh, D = d, Dmg = 1000 * (i + 1), Tk = 500 }; var l = new List<Board206.Row> { r(0, 10, 2, true), r(1, 5, 4, false), r(2, 5, 2, false), r(3, 0, 6, false), r(4, 0, 6, false), r(5, 0, 0, false) };
                var s = Five303.Shares(l); eq("rows", string.Join(" ", s.Select(x => x.Key + ":" + Math.Round(x.Part) + ":" + Five303.PlaceSays(x))), "fh:50:most on your team dmg:5:6th most on your team tk:17:tied for most on your team d:10:tied for 2nd fewest on your team");
                l[3].No.Add("dmg"); eq("one missing", Five303.Shares(l).Any(x => x.Key == "dmg"), false); eq("five players", Five303.Shares(l.Take(5).ToList()).Count, 0);
            });
            step("3.0.3 time to charge: respawns out, a hero swap and an unseen start don't count", () =>
            {
                Func<object[], object[], List<Five303.Charge>> run = (uc, ev) => Five303.Charges(You206.From("x", M206("t", 1797000000, "mode", "Quick Play", "map", "Test Map", "hero", "1036", "out", "win", "dur", 900, "uc", uc, "evs", ev), h => "Duelist", h => h)); Func<List<Five303.Charge>, string> say = l => string.Join(" ", l.Select(c => c.From + ">" + c.Ready + "=" + c.Took));
                var evs = L206(M206("a", 60, "t", "death"), M206("a", 150, "t", "ready"), M206("a", 160, "t", "ult"), M206("a", 300, "t", "ult"), M206("a", 500, "t", "ready"));
                eq("three", say(run(L206(L206(2, 1), L206(100, 70), L206(150, 100), L206(162, 100), L206(200, 30), L206(295, 97), L206(310, 4)), evs)), "0>150=140 160>300=140 300>500=200"); eq("start not seen", say(run(L206(L206(80, 50), L206(150, 100), L206(295, 97)), evs)), "160>300=140 300>500=200");
                eq("swap", say(run(L206(L206(80, 50), L206(295, 97), L206(330, 20), L206(400, 60), L206(420, 5), L206(430, 8), L206(490, 40)), evs)), "160>300=140"); eq("nothing", run(L206(), L206()).Count, 0);
            });
            step("3.0.3 the five new parts draw in both widths", () =>
            {
                bool was = narrow; string hero = youHero206; try { foreach (bool nw in new[] { false, true }) { narrow = nw; var own = OwnGames206(); foreach (var h in new[] { "" }.Concat(own.Select(g => g.Hero).Distinct().Take(3))) { youHero206 = h; foreach (var e in new[] { YouClock303(), YouDeaths303(own), YouCharge303(own), YouHeroes206(own) }.Concat(own.Select(g => OwnShare303(g.Id, g))).Where(e => e != null)) { e.Measure(new Size(nw ? 700 : 1200, 4000)); e.Arrange(new Rect(0, 0, nw ? 700 : 1200, 4000)); } } } } finally { narrow = was; youHero206 = hero; }
            });
        }
    }
    internal static class Dict303 { internal static Dictionary<string, string> ToDictionary2<T>(this IEnumerable<T> l, Func<T, string> k, Func<T, string> v) { var o = new Dictionary<string, string>(); foreach (var x in l) o[k(x)] = v(x); return o; } }   // the last one wins, a double never throws
}
