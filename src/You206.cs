// Timestream 2.0.6: your own reviews (user, 2026-12-22: "we dont want to use rivalsvision", source: "Our own collector").
// FULL REVIEW and YOU are worked out on this PC from the match files your own collector drops in the inbox (data\inbox-matches.json,
// written by Pass202.cs / Capture202.cs): your line, your kills, deaths and ults, and the fights. No website is involved.
// What a file doesn't have is left out, never guessed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace RivalsCompanion
{
    internal static class You206
    {
        internal const int Window = 30, FirmGames = 3, TrendGames = 6;
        internal class Game
        {
            public string Id = "", Hero = "", Role = "", Map = "", Mode = ""; public double T = double.NaN, Dur = double.NaN, Score = double.NaN; public bool? Won; public bool Check;
            public Dictionary<string, double> Line = new Dictionary<string, double>(); public List<FightEvent206> Ev = new List<FightEvent206>(); public Read206 Read = new Read206(); public object Raw;
            public bool Live { get { return Ev.Count > 0; } }   // the collector read the match while it was played, not only the scoreboard
            public double Num(string k) { double v; return Line.TryGetValue(k, out v) ? v : double.NaN; }
            // per 10 minutes; accuracy as it is
            public double Per(string k) { return k == "acc" ? Num(k) : MainWindow.Per10(Num(k), Dur); }
        }
        internal class Spot { public Game G; public double At; }
        internal class Repeat { public string Key = "", Text = "", Next = ""; public bool Good; public readonly List<Spot> Spots = new List<Spot>(); public int Games { get { return Spots.Select(x => x.G).Distinct().Count(); } } }
        internal class Foe { public string Hero = ""; public int Killed, KilledYou, Games; }
        internal class UltSum { public int Used, Hit, Kills, DiedReady; public double Held = double.NaN; }

        // {key, label, 1 = more is better, -1 = less is better, 0 = neither}
        internal static readonly string[][] Stats = { new[] { "k", "KILLS", "1" }, new[] { "d", "DEATHS", "-1" }, new[] { "a", "ASSISTS", "1" }, new[] { "fh", "FINAL HITS", "1" }, new[] { "dmg", "DAMAGE", "1" }, new[] { "heal", "HEALING", "1" }, new[] { "tk", "DAMAGE TAKEN", "0" }, new[] { "acc", "ACCURACY", "1" } };
        // the fight engine's tags, said for more than one game: {text, what to do ("" = the engine's own advice)}
        static readonly Dictionary<string, string[]> Tags = new Dictionary<string, string[]> {
            { "FIRST TO DIE", new[] { "You died early, and the fight was lost", "Go in together: with your team on the way, not ahead of it." } },
            { "ULT, NO KILL", new[] { "Your ult got no kill", "" } }, { "ULT HELD", new[] { "You held your ult too long", "Plan it for the next fight as soon as it's ready." } },
            { "DIED WITH ULT", new[] { "You died with your ult ready", "With ult up, use it before you're low, or back off." } },
            { "BACK-TO-BACK DEATHS", new[] { "You died again right after coming back", "After a respawn, wait for a teammate before going back in." } },
            { "DEATHS FOR NOTHING", new[] { "Most of your deaths got nothing back", "If you can't finish the target, leave before your last escape is gone." } },
            { "DIED ALONE", new[] { "You died far from your team", "Fight where a teammate can reach you, or leave as soon as you're seen." } },
            { "STAYED TOO LONG", new[] { "You died in fights that were already lost", "When you're two down, leave and come back with everyone." } }, { "ULT TOO LATE", new[] { "You used your ult when the fight was already lost", "Use it while the numbers are even, or keep it for the next fight." } },
            { "SAME KILLER", new[] { "One enemy hero got most of your deaths", "Check Counter pick for that hero, and know where they are before you go in." } },
            { "DIED WHILE AHEAD", new[] { "You died while your team was two or more players up", "Two up, stay next to a teammate and let them come to you." } },
            { "OUT OF HEALER REACH", new[] { "You died out of your healers' reach", "Look where your healers are before you go in." } }, { "SAME PLACE", new[] { "You kept dying in the same place", "Come in from another side after the second one." } },
            { "ONE ABILITY", new[] { "One enemy ability was behind most of your deaths", "Wait until it's used, then go in." } },
            { "OPENING KILL", new[] { "You got the first kill, and the fight was won", "" } }, { "ULT PAID OFF", new[] { "Your team got kills in your ult", "" } }, { "KILL RUN", new[] { "You got 4 or more kills in one life", "" } } };

        internal static bool HasTag(string t) { return Tags.ContainsKey(t); }
        internal static Game From(string id, object e, Func<string, string> roleOf, Func<string, string> heroName)
        {
            string hero = J.S(e, "hero"), o = J.S(e, "out"); if (hero.Length < 4 || !hero.Take(4).All(char.IsDigit) || !MainWindow.DateOk303(J.N(e, "t")) || J.S(e, "mode") == "18v18") return null;
            var g = new Game { Id = id, Raw = e, Hero = hero.Substring(0, 4), T = J.N(e, "t"), Dur = J.N(e, "dur"), Map = MainWindow.MapName(J.S(e, "map")), Mode = J.S(e, "mode"), Won = o == "win" ? true : o == "loss" ? (bool?)false : null, Check = J.G(e, "needsReview") as bool? == true };
            if (!(g.Dur > 0 && g.Dur < 7200)) g.Dur = double.NaN; g.Role = roleOf == null ? "" : roleOf(g.Hero) ?? "";
            foreach (var s in Stats) { double v = J.N(e, s[0]); if (double.IsNaN(v)) v = J.N(J.G(e, "ln"), s[0]); if (v >= 0 && v < 1e7) g.Line[s[0]] = v; }
            foreach (var x in J.A(e, "evs")) { double a = J.N(x, "a"); string t = J.S(x, "t"); if (!(a >= 0 && a < 7200) || t != "kill" && t != "death" && t != "ult" && t != "ready" && t != "fight") continue; g.Ev.Add(MainWindow.SavedEvent206(x, g.Role)); }
            g.Read = FightEngine206.Build(g.Ev, g.Role, g.Dur, heroName); return g;
        }
        internal static double Mean(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).ToList(); return l.Count == 0 ? double.NaN : l.Average(); }
        // the newest games against the oldest ones; NaN until there are enough of both
        internal static double Trend(IEnumerable<double> v)
        {
            var l = v.Where(x => !double.IsNaN(x)).ToList(); if (l.Count < TrendGames) return double.NaN; int n = Math.Min(5, l.Count / 2); return l.Skip(l.Count - n).Average() - l.Take(l.Count - n).Average();
        }
        internal static string Advice(CoachFinding f) { string n = f.Next ?? ""; if (n.StartsWith("Next game: ")) n = n.Substring(11); return n == "" ? "" : char.ToUpperInvariant(n[0]) + n.Substring(1); }
        // what the fight engine found, counted over games. wrong(game id, finding) = you marked it wrong
        internal static List<Repeat> Repeats(List<Game> games, Func<string, CoachFinding, bool> wrong)
        {
            var by = new Dictionary<string, Repeat>();
            foreach (var g in games) foreach (var f in g.Read.Findings)
            {
                string[] w; if (!Tags.TryGetValue(f.Tag, out w) || wrong(g.Id, f)) continue; Repeat r;
                if (!by.TryGetValue(f.Tag, out r)) by[f.Tag] = r = new Repeat { Key = f.Tag, Text = w[0], Next = w[1] != "" ? w[1] : Advice(f), Good = f.Good };
                r.Spots.Add(new Spot { G = g, At = f.At });
            }
            foreach (var r in by.Values) r.Spots.Sort((a, b) => { int c = games.IndexOf(b.G).CompareTo(games.IndexOf(a.G)); return c != 0 ? c : (double.IsNaN(a.At) ? 1e9 : a.At).CompareTo(double.IsNaN(b.At) ? 1e9 : b.At); });   // newest game first
            return by.Values.OrderByDescending(r => (double)r.Spots.Count * r.Games).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        }
        // the mistake that comes back most, over the most games. firm = seen in 2+ games out of 3+
        internal static Repeat Focus(List<Repeat> all, int games, out bool firm)
        {
            var bad = all.Where(r => !r.Good && r.Next != "").ToList(); var best = bad.FirstOrDefault(r => r.Games >= 2); firm = best != null && games >= FirmGames; return best ?? bad.FirstOrDefault();
        }
        // times a game: {newest three, the games before}; null until there are six
        internal static double[] Rate(Repeat r, List<Game> games)
        {
            if (games.Count < TrendGames) return null; var late = games.Skip(games.Count - 3).ToList(); double a = r.Spots.Count(x => late.Contains(x.G)); return new[] { a / 3, (r.Spots.Count - a) / (games.Count - 3) };
        }
        // {fights won, fights}; only fights whose winner the collector saw
        internal static Dictionary<string, int[]> FightRecord(List<Game> games)
        {
            var o = new Dictionary<string, int[]> { { "all", new int[2] }, { "died", new int[2] }, { "lived", new int[2] }, { "kill", new int[2] }, { "ult", new int[2] } };
            foreach (var f in games.SelectMany(g => g.Read.Fights).Where(f => f.Won.HasValue)) { int w = f.Won.Value ? 1 : 0; Action<string> add = k => { o[k][0] += w; o[k][1]++; }; add("all"); add(f.Deaths > 0 ? "died" : "lived"); if (f.Kills > 0) add("kill"); if (f.Ults > 0) add("ult"); }
            return o;
        }
        internal static List<Foe> Foes(List<Game> games)
        {
            return games.SelectMany(g => g.Ev.Where(e => (e.Type == "kill" || e.Type == "death") && e.Hero != "").Select(e => new { G = g, E = e })).GroupBy(x => x.E.Hero).Select(q => new Foe { Hero = q.Key, Games = q.Select(x => x.G).Distinct().Count(), Killed = q.Count(x => x.E.Type == "kill"), KilledYou = q.Count(x => x.E.Type == "death") })
                .OrderByDescending(f => f.KilledYou - f.Killed).ThenByDescending(f => f.KilledYou).ThenBy(f => f.Hero, StringComparer.Ordinal).ToList();
        }
        internal static UltSum Ults(Game g)
        {
            var u = new UltSum(); double ready = double.NaN; var held = new List<double>();
            foreach (var e in g.Ev.OrderBy(e => e.At))
            {
                if (e.Type == "ready") { if (double.IsNaN(ready)) ready = e.At; }
                else if (e.Type == "ult") { int k = g.Ev.Count(x => x.Type == "kill" && x.At > e.At && x.At <= e.At + FightEngine206.UltWin); u.Used++; u.Kills += k; if (k > 0) u.Hit++; if (!double.IsNaN(ready)) held.Add(e.At - ready); ready = double.NaN; }
                else if (e.Type == "death" && !double.IsNaN(ready) && e.At - ready >= FightEngine206.Idle && !FightEngine206.Pressed(g.Ev, e.At)) u.DiedReady++;
            }
            if (held.Count > 0) u.Held = held.Average(); return u;
        }
        // your average on this hero over your other games, 3 or more
        // ------------ MATCH SCORE: our own rule. Points per 10 minutes in four parts, read against your usual on that hero.
        // Only what the collector really saw counts: the kill feed rows with your name, your line, your ults, fights with a known winner.
        internal class Pt { public string Text = ""; public int N; public double P; }
        internal class Part { public string Key = "", Name = ""; public bool Has = true; public readonly List<Pt> Items = new List<Pt>(); public double Sum { get { return Items.Sum(i => i.P); } } }
        internal class Points { public readonly List<Part> Parts = new List<Part>(); public double Sum { get { return Parts.Sum(p => p.Sum); } } public Part Of(string k) { return Parts.First(p => p.Key == k); } }
        internal const int UsualGames = 3; internal const double OutputCap = 5;
        // wrong(tag, at) = you marked that finding WRONG, so it costs nothing. null = the match wasn't read while it was played
        internal static Points ScoreOf(Game g, List<Game> all, Func<string, double, bool> wrong)
        {
            if (!g.Live || !(g.Dur >= 120) || Timeline206.Cover(g.Raw) < Timeline206.Enough) return null;   // half a match watched can't be scored against whole ones
            double per = 600 / g.Dur; var r = new Points();
            Func<string, string, Part> part = (k, n) => { var p = new Part { Key = k, Name = n }; r.Parts.Add(p); return p; };
            Action<Part, int, double, string, string> add = (p, n, each, one, many) => { if (n > 0) p.Items.Add(new Pt { N = n, P = n * each * per, Text = n + " " + (n == 1 ? one : many) }); };
            Func<string, double, bool> no = (t, at) => wrong != null && wrong(t, at);
            var kills = g.Ev.Where(e => e.Type == "kill").ToList(); var deaths = g.Ev.Where(e => e.Type == "death").OrderBy(e => e.At).ToList(); var won = g.Read.Fights.Where(f => f.Won == true).ToList();
            // the scoreboard is surer than the kill feed, so it gives the counts when it has them
            double fh = g.Num("fh"), k0 = g.Num("k"), a0 = g.Num("a"), d0 = g.Num("d"); int final = double.IsNaN(fh) ? kills.Count : (int)Math.Min(fh, 500), help = double.IsNaN(k0) ? 0 : (int)Math.Max(0, Math.Min(k0, 500) - final);
            var pk = part("kills", "KILLS"); add(pk, final, 1, "final hit", "final hits"); add(pk, help, 0.5, "kill you helped with", "kills you helped with"); add(pk, double.IsNaN(a0) ? 0 : (int)Math.Min(a0, 500), 0.25, "assist", "assists");
            add(pk, kills.Count(e => won.Any(f => e.At >= f.Start - 1 && e.At <= f.End + 1)), 0.5, "kill in a fight you won", "kills in fights you won");
            var pd = part("alive", "STAYING ALIVE"); add(pd, double.IsNaN(d0) ? deaths.Count : (int)Math.Min(d0, 500), -1, "death", "deaths");
            Func<string, int> tag = t => g.Read.Findings.Count(f => f.Tag == t && !no(t, f.At));
            bool sure = g.Read.Fights.Any(f => !double.IsNaN(f.Open)); add(pd, tag("FIRST TO DIE"), -1, sure ? "time first on your team to die, fight lost" : "death before getting a kill, fight lost", sure ? "times first on your team to die, fight lost" : "deaths before getting a kill, fight lost"); add(pd, tag("BACK-TO-BACK DEATHS"), -0.5, "death right after coming back", "deaths right after coming back");
            add(pd, deaths.Count(d => kills.Any(k => Math.Abs(k.At - d.At) <= FightEngine206.Trade)), 0.5, "death that got a kill back", "deaths that got a kill back");
            var pu = part("ults", "ULTS"); var ults = g.Ev.Where(e => e.Type == "ult").ToList(); pu.Has = ults.Count > 0 || tag("DIED WITH ULT") > 0;
            add(pu, ults.Sum(u => kills.Count(k => k.At > u.At && k.At <= u.At + FightEngine206.UltWin)), 0.5, "kill in your ult", "kills in your ults");
            add(pu, ults.Count(u => won.Any(f => u.At >= f.Start - FightEngine206.UltWin && u.At <= f.End + 1)), 1, "ult in a fight you won", "ults in fights you won");
            add(pu, tag("ULT, NO KILL"), -1, "ult without a kill", "ults without a kill"); add(pu, tag("ULT HELD"), -0.5, "ult held too long", "ults held too long"); add(pu, tag("DIED WITH ULT"), -0.5, "death with your ult ready", "deaths with your ult ready");
            // damage (healing for a healer) against your own usual, so no role or hero has it easier. 10% = 1 point
            string ok = g.Role == "Strategist" ? "heal" : "dmg"; double us = Usual(all, g, ok), v = g.Per(ok); var po = part("output", ok == "heal" ? "HEALING" : "DAMAGE"); po.Has = us > 0 && !double.IsNaN(v);
            if (po.Has) { double df = v / us - 1; po.Items.Add(new Pt { P = Math.Max(-OutputCap, Math.Min(OutputCap, df * 10)), Text = (df >= 0 ? "+" : "−") + Math.Round(Math.Abs(df) * 100).ToString("0", CultureInfo.InvariantCulture) + "% against your usual on this hero" }); }
            return r;
        }
        // your average of a part ("" = the whole score) on this hero over your other games; NaN under three
        internal static double UsualPoints(List<Game> all, Game g, string key, Func<string, string, double, bool> wrong)
        {
            var v = all.Where(x => !ReferenceEquals(x, g) && x.Hero == g.Hero).Select(x => ScoreOf(x, all, (t, at) => wrong != null && wrong(x.Id, t, at))).Where(p => p != null && (key == "" || p.Of(key).Has)).Select(p => key == "" ? p.Sum : p.Of(key).Sum).ToList(); return v.Count < UsualGames ? double.NaN : v.Average();
        }
        internal static double Usual(List<Game> all, Game g, string key) { var v = all.Where(x => !ReferenceEquals(x, g) && x.Hero == g.Hero).Select(x => x.Per(key)).Where(x => !double.IsNaN(x)).ToList(); return v.Count < 3 ? double.NaN : v.Average(); }
    }

    public partial class MainWindow
    {

        string youHero206 = "";   // the hero filter; "" = every hero
        object ownFrom206, ownData206; List<You206.Game> own206;
        // every collector game, oldest first. The id is the one the match list uses for that game.
        internal List<You206.Game> OwnGames206()
        {
            var src = InboxMatchesRead(); if (own206 != null && ReferenceEquals(src, ownFrom206) && ReferenceEquals(D, ownData206)) return own206;
            var recent = J.A(J.G(D, "player"), "recent"); var o = new List<You206.Game>(); var ids = new HashSet<string>();
            foreach (var kv in src)
            {
                string h = J.S(kv.Value, "hero"), mid = J.S(kv.Value, "matchId"); double t = J.N(kv.Value, "t");
                var row = recent.FirstOrDefault(m => J.S(m, "id") == "inbox:" + kv.Key || mid != "" && J.S(m, "id") == mid) ?? recent.FirstOrDefault(m => h != "" && J.S(m, "h") == h && Math.Abs(J.N(m, "t") - t) <= 120);
                You206.Game g; try { g = You206.From(row != null ? J.S(row, "id") : "inbox:" + kv.Key, kv.Value, x => { var he = Get(x); return he != null ? he.Role : ""; }, HeroNameOf); } catch (Exception ex) { HookError("own review", ex); continue; }
                if (g == null || !ids.Add(g.Id)) continue; if (row != null) g.Score = J.N(row, "ie"); if (g.Map == "") g.Map = J.S(row, "map"); Deepen303(g); o.Add(g);
            }
            ownFrom206 = src; ownData206 = D; return own206 = o.OrderBy(g => g.T).ThenBy(g => g.Id, StringComparer.Ordinal).ToList();
        }
        internal You206.Game OwnGame206(string id) { return string.IsNullOrEmpty(id) ? null : OwnGames206().FirstOrDefault(g => g.Id == id); }
        internal bool HasReview206(string id) { return OwnGame206(id) != null || ReviewOf206(id) != null; }

        static string Day206(double t) { if (double.IsNaN(t)) return ""; try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t).ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture); } catch { return ""; } }
        static string Times206(int n) { return n == 1 ? "once" : n == 2 ? "twice" : n + " times"; }
        static string GamesN206(int n) { return n + (n == 1 ? " game" : " games"); }
        static string Fmt206(double v) { return Num(v, Math.Abs(v) < 100 ? "0.#" : "#,0"); }
        static TextBlock Line206(string t, double size, Brush fg, double top = 0) { var x = U.T(t, size, fg); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, top, 0, 0); return x; }
        void OpenReview206(string id) { InspectGame(id, "review"); }

        // ------------------------------------------------------------ FULL REVIEW from a collector file (MATCH > BREAKDOWN > FULL REVIEW)
        internal const string NotHere303 = "Damage per enemy, damage per ability, healing per teammate: ";
        FrameworkElement OwnTab206(string id, You206.Game g)
        {
            var s = new StackPanel { Tag = "review:own" };
            bool full = HasFull206(g);   // a replay file fills the whole page (Match206.cs)
            foreach (var part in full ? FullParts206() : new Func<string, You206.Game, FrameworkElement>[] { OwnScore206, OwnFlow206, OwnBoard206, FullStand206, OwnShare303, OwnWays303, OwnLine206, OwnFights206, OwnUlts206, OwnVs206, OwnAbilities206, Clips303 }) { var p = part; var el = Safe("review section", () => p(id, g)); if (el != null) s.Children.Add(el); }
            if (full) { var jb = JumpBar206(s); if (jb != null) s.Children.Insert(0, jb); } var sn = Safe("review section", () => SeenLine206(g)); if (sn != null) s.Children.Insert(0, sn); bool rep = FromReplay206(g.Raw); if (!rep) { var gr = GetReplay303(id); if (gr != null) s.Children.Add(gr); } if (!g.Live) s.Children.Add(ReplayButton206()); string rc = rep ? ReplayClock206(g.Raw) : ""; if (rc != "") s.Children.Add(Line206(rc, 12.5, P.Dim, 14));
            { var nc = Line206(J.A(g.Raw, "ab").Length > 0 ? "Damage per enemy, healing per teammate: " + LocalTimelineRecord.NotCaptured : NotHere303 + LocalTimelineRecord.NotCaptured, 11.5, P.Dim2, 14); nc.Tag = "review:own:missing"; nc.ToolTip = "The screen, the scoreboard and today's exports don't have these numbers. They fill in if a later export brings them."; s.Children.Add(nc); }
            s.Children.Add(Line206((rep ? "From the replay file you exported, worked out on this PC. Other players are kept only as heroes and numbers, no names. Ult charge and positions are read every 5 s." : "From your collector's file for this game (" + J.S(g.Raw, "name") + "), worked out on this PC. No website was asked." + (J.A(g.Raw, "lob").Length > 1 ? " Other players are kept only as heroes and numbers, no names." : "")) + (g.Check && !NoNumbers302(g.Raw) ? " The collector wasn't sure about " + (Own303.Doubt(g.Raw) != "" ? "your " + Own303.Doubt(g.Raw) : "some numbers") + ": check against the scoreboard." : ""), 11.5, g.Check ? (Brush)P.Yellow : P.Dim2, 14)); return s;
        }
        // ------------ MATCH SCORE
        bool WrongAt206(string id, string tag, double at) { return IsWrong206(id, new CoachFinding { Tag = tag, At = at }); }
        You206.Points Score206(You206.Game g) { return You206.ScoreOf(g, OwnGames206(), (t, at) => WrongAt206(g.Id, t, at)); }
        double UsualScore206(You206.Game g, string key) { return You206.UsualPoints(OwnGames206(), g, key, WrongAt206); }
        static string Pts206(double v) { return Math.Abs(v) < 0.05 ? "0.0" : Num(v, "0.0").Replace("-", "−"); }
        static Brush PtsBrush206(double v, double us, double step) { return double.IsNaN(us) || Math.Abs(v - us) < step ? (Brush)P.Text : v > us ? P.Green : P.Orange; }
        readonly HashSet<string> scoreOpen206 = new HashSet<string>();
        FrameworkElement OwnScore206(string id, You206.Game g)
        {
            var r = Score206(g); if (r == null) return null; var s = new StackPanel { Tag = "review:own:score" }; double us = UsualScore206(g, "");
            s.Children.Add(Head206T("MATCH SCORE", "per 10 minutes · white line = your usual · click a part to open it"));
            var top = U.Row(); var big = U.T(Pts206(r.Sum), 26, PtsBrush206(r.Sum, us, 1), FontWeights.Bold); big.Margin = new Thickness(0, 0, 10, 0); top.Children.Add(big);
            var side = U.T(double.IsNaN(us) ? "Your usual shows here after " + MoreGames206(g, true, HeroNameOf(g.Hero) + " ") + " read during the match." : "your usual on " + HeroNameOf(g.Hero) + " is " + Pts206(us), 12.5, P.Dim); side.VerticalAlignment = VerticalAlignment.Center; side.TextWrapping = TextWrapping.Wrap; top.Children.Add(side); s.Children.Add(top);
            var usual = r.Parts.ToDictionary(p => p.Key, p => UsualScore206(g, p.Key)); double mx = Math.Max(1, r.Parts.Where(p => p.Has).SelectMany(p => new[] { Math.Abs(p.Sum), double.IsNaN(usual[p.Key]) ? 0 : Math.Abs(usual[p.Key]) }).DefaultIfEmpty(1).Max());
            foreach (var p in r.Parts)
            {
                string key = p.Key; double pu = usual[key]; var row = U.Cols(narrow ? 1.3 : 1, 0.6, 2, 0.9); string nm = p.Name; var nt = U.T((!p.Has || p.Items.Count == 0 ? "" : scoreOpen206.Contains(key) ? "▾ " : "▸ ") + nm, 12.5, P.Text); nt.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(U.At(nt, 0)); row.Children.Add(Cell206(p.Has ? Pts206(p.Sum) : "–", PtsBrush206(p.Sum, !p.Has ? double.NaN : key == "output" ? 0 : pu, 0.5), 1, true, true));
                if (p.Has) row.Children.Add(U.At(ScoreBar206(p.Sum, key == "output" ? double.NaN : pu, mx, key == "output" ? (Math.Abs(p.Sum) < 0.5 ? (Brush)P.Dim : p.Sum > 0 ? P.Green : P.Orange) : double.IsNaN(pu) || Math.Abs(p.Sum - pu) < 0.5 ? (Brush)P.Dim : p.Sum > pu ? P.Green : P.Orange), 2)); row.Children.Add(Cell206(!p.Has ? (key == "ults" ? "none seen" : (narrow ? "" : "needs ") + MoreGames206(g, false, "")) : key == "output" || double.IsNaN(pu) ? "" : "usual " + Pts206(pu), P.Dim, 3));
                var hr = HoverRow(row); s.Children.Add(hr); if (!p.Has || p.Items.Count == 0) continue;
                var box = new StackPanel { Margin = new Thickness(18, 2, 0, 8), Tag = "score:items:" + key, Visibility = scoreOpen206.Contains(key) ? Visibility.Visible : Visibility.Collapsed };
                foreach (var it in p.Items) { var l = U.Cols(3, 1); l.Width = 460; l.HorizontalAlignment = HorizontalAlignment.Left; l.Children.Add(Cell206(it.Text, P.Dim, 0, false)); l.Children.Add(Cell206((it.P > 0 ? "+" : "") + Pts206(it.P), it.P < 0 ? (Brush)P.Orange : P.Green, 1)); box.Children.Add(l); }
                s.Children.Add(box); var fe = hr as FrameworkElement; if (fe != null) { fe.Tag = "score:part:" + key; U.Click(fe, () => { if (!scoreOpen206.Remove(key)) scoreOpen206.Add(key); bool op = scoreOpen206.Contains(key); box.Visibility = op ? Visibility.Visible : Visibility.Collapsed; nt.Text = (op ? "▾ " : "▸ ") + nm; }); }
            }
            var best = r.Parts.Where(p => p.Has && !double.IsNaN(usual[p.Key]) && p.Key != "output" || p.Key == "output" && p.Has).Select(p => new { p.Name, D = p.Key == "output" ? p.Sum : p.Sum - usual[p.Key] }).OrderBy(x => x.D).ToList();
            if (!double.IsNaN(us) && best.Count > 1)
            {
                var lo = best[0]; var hi = best[best.Count - 1]; string t = (lo.D <= -0.5 ? "Cost you most against your usual: " + lo.Name.ToLowerInvariant() + " (" + Pts206(lo.D) + "). " : "") + (hi.D >= 0.5 ? "Best against your usual: " + hi.Name.ToLowerInvariant() + " (+" + Pts206(hi.D) + ")." : "");
                s.Children.Add(Line206(t == "" ? "Every part was close to your usual." : t.Trim(), 13, P.Text, 6));
            }
            return s;
        }
        // from the middle: right = points won, left = points lost; the thin line is your usual
        static FrameworkElement ScoreBar206(double v, double us, double mx, Brush fill)
        {
            var g = new Grid { Height = 12, Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center }; g.Children.Add(new Border { Background = P.B("#FFFFFF", 0.06), CornerRadius = new CornerRadius(3) });
            Func<double, double, Grid> lay = (a, b) => { var c = new Grid(); foreach (var w in new[] { a, b - a, 2 - b }) c.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, w), GridUnitType.Star) }); return c; };
            double x = Math.Max(-1, Math.Min(1, v / mx)); var f = lay(Math.Min(1, 1 + x), Math.Max(1, 1 + x)); f.Children.Add(U.At(new Border { Background = fill, CornerRadius = new CornerRadius(3) }, 1)); g.Children.Add(f);
            g.Children.Add(new Rectangle { Width = 1, Fill = P.B("#FFFFFF", 0.35), HorizontalAlignment = HorizontalAlignment.Center });
            if (!double.IsNaN(us)) { double u = 1 + Math.Max(-1, Math.Min(1, us / mx)); var l = lay(u, u); l.Children.Add(U.At(new Rectangle { Width = 2, Height = 16, Fill = P.Text, HorizontalAlignment = u >= 1.99 ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(u >= 1.99 ? 0 : -1, -2, -1, -2) }, u >= 1.99 ? 0 : 2)); g.Children.Add(l); }
            return g;
        }
        FrameworkElement YouScore206(List<You206.Game> live)
        {
            var sc = live.ToDictionary(g => g, g => Score206(g)); var gs = live.Where(g => sc[g] != null).ToList(); if (gs.Count < 2) return null; var s = new StackPanel { Tag = "you:score" }; s.Children.Add(U.Section("Match score"));
            s.Children.Add(Line206("Points per 10 minutes for kills, staying alive, ults, and damage or healing against your usual. The line is your own average, newest game on the right." + (youHero206 == "" && gs.Select(g => g.Hero).Distinct().Count() > 1 ? " Pick one hero at the top for a fair comparison." : ""), 12, P.Dim, 2));
            Func<string, You206.Game, double> val = (k, g) => k == "" ? sc[g].Sum : sc[g].Of(k).Has ? sc[g].Of(k).Sum : double.NaN;
            foreach (var a in new[] { new[] { "", "MATCH SCORE" }, new[] { "kills", "KILLS" }, new[] { "alive", "STAYING ALIVE" }, new[] { "ults", "ULTS" }, new[] { "output", "DAMAGE / HEALING" } })
            {
                string k = a[0]; var v = gs.Select(g => val(k, g)).ToList(); if (v.Count(x => !double.IsNaN(x)) < 2) continue; double tr = You206.Trend(v), step = k == "" ? 1.5 : 0.75; var g1 = narrow ? U.Cols(1.4, 0.6, 2, 1) : U.Cols(1.4, 0.5, 3, 0.8); g1.Children.Add(Cell206(a[1], P.Text, 0, false)); g1.Children.Add(Cell206(Pts206(You206.Mean(v)), P.Text, 1, true, true));
                var br = Bars206(gs, g => val(k, g), k == "" ? 56 : 34, a[1] == "MATCH SCORE" ? "Match score" : a[1], 1); br.Margin = new Thickness(18, 3, 18, 3); g1.Children.Add(U.At(br, 2)); g1.Children.Add(Cell206(TrendText206(tr, step), TrendBrush206(tr, step), 3)); s.Children.Add(g1);
            }
            return s;
        }
        // how many games on this hero are still missing for "your usual": "1 more Spider-Man game"
        string MoreGames206(You206.Game g, bool live, string hero) { int n = Math.Max(1, You206.UsualGames - OwnGames206().Count(x => !ReferenceEquals(x, g) && x.Hero == g.Hero && (!live || x.Live))); return n + " more " + hero + (n == 1 ? "game" : "games"); }
        FrameworkElement OwnLine206(string id, You206.Game g)
        {
            var all = OwnGames206(); var s = new StackPanel { Tag = "review:own:line" }; bool any = false; var w = U.Wrap();
            foreach (var st in You206.Stats)
            {
                double v = g.Num(st[0]), p = g.Per(st[0]), us = You206.Usual(all, g, st[0]); if (double.IsNaN(v) || v == 0 && st[0] == "heal" && !(us > 0)) continue; int dir = int.Parse(st[2], CultureInfo.InvariantCulture); any |= !double.IsNaN(us);
                double df = us > 0 && !double.IsNaN(p) ? p / us - 1 : double.NaN; string unit = st[0] == "acc" ? "%" : "";
                w.Children.Add(Tile206(st[1], Num(v, st[0] == "acc" ? "0.#" : "#,0") + unit, double.IsNaN(df) || dir == 0 || Math.Abs(df) < 0.1 ? (Brush)P.Text : df * dir > 0 ? P.Green : P.Orange, (st[0] == "acc" ? "" : double.IsNaN(p) ? "" : Fmt206(p) + " / 10 min") + (double.IsNaN(us) ? "" : (st[0] == "acc" ? "" : "\n") + "your usual " + Fmt206(us) + unit)));
            }
            var tm = J.G(g.Raw, "tm"); Action<string, string, string> team = (k, n, sub) => { double v = J.N(tm, k); if (v >= 0 && v <= 100) w.Children.Add(Tile206(n, Num(v, "0") + "%", P.Text, sub)); };
            team("kp", "KILLS YOU HAD A PART IN", J.S(tm, "us") == "" ? "" : "of your team's " + J.S(tm, "us")); team("dmg", "TEAM DAMAGE", "yours, of 6 players"); if (g.Role == "Strategist") team("heal", "TEAM HEALING", "yours, of 6 players");
            var far = g.Ev.Where(e => e.Type == "death" && !double.IsNaN(e.Near)).Select(e => e.Near).ToList(); if (far.Count > 0 && !HasFull206(g)) w.Children.Add(Tile206("NEAREST TEAMMATE", string.Join(", ", far.Take(4).Select(x => Num(x, "0"))) + (far.Count > 4 ? "…" : "") + " m", far.Count(x => x >= FightEngine206.Far) * 2 > far.Count ? (Brush)P.Orange : P.Text, "each time you died"));
            double md = J.N(tm, "near"); if (md >= 0) team("far", "20 M+ FROM YOUR TEAM", "of the match, usually " + Num(md, "0") + " m");
            if (w.Children.Count == 0) return null; s.Children.Add(Head206T("YOUR NUMBERS", any ? "green / orange = 10% or more off your usual on " + HeroNameOf(g.Hero) : "your usual shows here after " + MoreGames206(g, false, HeroNameOf(g.Hero) + " "))); s.Children.Add(w); return s;
        }
        FrameworkElement OwnFights206(string id, You206.Game g)
        {
            if (!g.Live) { var n = new StackPanel { Tag = "review:own:nolive" }; n.Children.Add(Head206T("FIGHTS, DEATHS AND ULTS")); n.Children.Add(Line206((NoNumbers302(g.Raw) ? "You left before the scoreboard, so your numbers aren't known and this game counts in no average." : "Your collector only read the scoreboard of this game.") + " With its in-match reading on, or with this game's replay file, this also shows every fight, who killed you, and what your ults got.", 12.5, P.Dim)); return n; }
            var s = new StackPanel(); s.Children.Add(FightBlock206(id, new LocalTimelineRecord { Role = g.Role, HeroId = g.Hero, DurationSec = g.Dur, Inbox = g.Raw, Result = g.Won.HasValue ? g.Won.Value ? "win" : "loss" : "" }) ?? new StackPanel()); var wl = WrongLine206(id); if (wl != null) s.Children.Add(wl); return s;
        }
        FrameworkElement OwnUlts206(string id, You206.Game g)
        {
            var u = You206.Ults(g); if (u.Used + u.DiedReady == 0) return null; var s = new StackPanel { Tag = "review:own:ults" }; s.Children.Add(Head206T("YOUR ULTS", "kills = yours in the 8 s after it")); var w = U.Wrap(); w.Children.Add(Tile206("USED", u.Used.ToString(), P.Text)); if (u.Used > 0) w.Children.Add(Tile206("GOT A KILL", u.Hit + " of " + u.Used, P.Text, u.Kills + (u.Kills == 1 ? " kill" : " kills")));
            if (!double.IsNaN(u.Held)) w.Children.Add(Tile206("HELD FOR", Dur206(u.Held), P.Text, "on average")); w.Children.Add(Tile206("DIED WITH IT READY", u.DiedReady.ToString(), u.DiedReady > 0 ? (Brush)P.Orange : P.Text)); s.Children.Add(w); return s;
        }
        FrameworkElement OwnVs206(string id, You206.Game g)
        {
            var l = You206.Foes(new List<You206.Game> { g }); if (l.Count == 0) return null; var s = new StackPanel { Tag = "review:own:vs" }; s.Children.Add(Head206T("WHO YOU FOUGHT", "click a hero for how to beat them")); s.Children.Add(FoeTable206(l, false)); var an = Answers303(l, 2); if (an != null) s.Children.Add(an); return s;
        }
        FrameworkElement OwnAbilities206(string id, You206.Game g)
        {
            var ab = J.A(g.Raw, "ab"); if (ab.Length == 0) return null; Func<string, object[]> list = k => ab.Where(x => J.N(x, k) > 0).OrderByDescending(x => J.N(x, k)).Select(x => (object)new object[] { J.S(x, "n"), "", J.N(x, k) }).ToArray();
            var s = new StackPanel { Tag = "review:own:ab" }; var d = AbList206("DAMAGE BY ABILITY", "damage", list("damage"), "DAMAGE"); if (d != null) s.Children.Add(d); var h = AbList206("HEALING BY ABILITY", "healing", list("healing"), "HEALING"); if (h != null) s.Children.Add(h); return s.Children.Count > 0 ? s : null;
        }
        FrameworkElement FoeTable206(List<You206.Foe> l, bool games = true)
        {
            var s = new StackPanel(); Func<Grid> cols = () => games ? U.Cols(1.3, 1, 1, 0.6) : U.Cols(1.3, 1, 1); var h = cols(); h.Children.Add(CellH206("ENEMY", 0, false)); h.Children.Add(CellH206("KILLED YOU", 1)); h.Children.Add(CellH206("YOU KILLED", 2)); if (games) h.Children.Add(CellH206("GAMES", 3)); s.Children.Add(HoverRow(h));
            foreach (var f in l) { string hid = f.Hero; var g = cols(); g.Children.Add(HeroCell206(hid)); g.Children.Add(Cell206(f.KilledYou.ToString(), f.KilledYou > f.Killed ? (Brush)P.Orange : P.Text, 1, true, true)); g.Children.Add(Cell206(f.Killed.ToString(), P.Text, 2)); if (games) g.Children.Add(Cell206(f.Games.ToString(), P.Dim, 3)); var row = HoverRow(g); row.Tag = "you:foe"; if (Get(hid) != null) { row.ToolTip = "How to beat " + HeroNameOf(hid); U.Click(row, () => { sel = hid; Show("heroes"); }); } s.Children.Add(row); }
            return s;
        }
        UIElement HeroCell206(string hid) { var nm = U.Row(); var hero = Get(hid); if (hero != null) { var av = U.Avatar(hero, 22); av.Margin = new Thickness(0, 0, 8, 0); nm.Children.Add(av); } var nt = U.T(HeroNameOf(hid), 12.5, P.Text); nt.VerticalAlignment = VerticalAlignment.Center; nm.Children.Add(nt); return U.At(nm, 0); }

        // ------------------------------------------------------------ YOU
        FrameworkElement Spots206(You206.Repeat r, int max)
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 5, 0, 0);
            foreach (var x in r.Spots.Take(max)) { var sp = x; var c = U.Chip((x.G.Map != "" ? x.G.Map : HeroNameOf(x.G.Hero)) + (Day206(x.G.T) != "" ? " · " + Day206(x.G.T) : "") + (double.IsNaN(x.At) ? "" : " · " + Clk206(x.At)), P.Text, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.12), 11); c.Margin = new Thickness(0, 0, 6, 5); c.Tag = "you:spot"; c.ToolTip = "Open this game's full review"; U.Click(c, () => OpenReview206(sp.G.Id)); w.Children.Add(c); }
            if (r.Spots.Count > max) { var m = U.T("+" + (r.Spots.Count - max) + " more", 11, P.Dim2); m.VerticalAlignment = VerticalAlignment.Center; m.Margin = new Thickness(0, 0, 0, 5); w.Children.Add(m); } return w;
        }
        // one bar a game against your own average (the line); up = above it. dir: is more better (1), less better (-1) or neither (0)
        FrameworkElement Bars206(List<You206.Game> gs, Func<You206.Game, double> val, double h, string what, int dir)
        {
            var vals = gs.Select(val).ToList(); double avg = You206.Mean(vals), mx = vals.Where(v => !double.IsNaN(v)).Select(v => Math.Abs(v - avg)).DefaultIfEmpty(0).Max(); if (!(mx > 0)) mx = 1; var g = new Grid { Height = h, Tag = "you:bars" };
            for (int i = 0; i < gs.Count; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 46 }); var gm = gs[i]; double v = vals[i] - avg; var cell = new Grid { Background = Brushes.Transparent }; cell.Children.Add(new Rectangle { Height = 1, Fill = P.B("#FFFFFF", 0.18), VerticalAlignment = VerticalAlignment.Center });
                if (!double.IsNaN(v)) { double bh = Math.Max(2, Math.Abs(v) / mx * (h / 2 - 1)); cell.Children.Add(new Border { Height = bh, Background = dir == 0 || v == 0 ? (Brush)P.Dim2 : v * dir > 0 ? P.Green : P.Orange, CornerRadius = new CornerRadius(2), Margin = v >= 0 ? new Thickness(2, 0, 2, h / 2) : new Thickness(2, h / 2, 2, 0), VerticalAlignment = v >= 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top }); }
                cell.ToolTip = HeroNameOf(gm.Hero) + (gm.Map != "" ? " · " + gm.Map : "") + (Day206(gm.T) != "" ? " · " + Day206(gm.T) : "") + (gm.Won.HasValue ? gm.Won.Value ? " · won" : " · lost" : "") + "\n" + what + " " + Fmt206(vals[i]) + " (average " + Fmt206(avg) + ")\nClick: open this game's review"; cell.Tag = "you:bar"; cell.Cursor = System.Windows.Input.Cursors.Hand; cell.MouseLeftButtonUp += (o, e) => { e.Handled = true; OpenReview206(gm.Id); }; g.Children.Add(U.At(cell, i));
            }
            return g;
        }
        static string TrendText206(double d, double step) { return double.IsNaN(d) ? "" : d >= step ? "▲ better lately" : d <= -step ? "▼ worse lately" : "steady"; }
        static Brush TrendBrush206(double d, double step) { return double.IsNaN(d) ? (Brush)P.Dim2 : d >= step ? P.Green : d <= -step ? P.Orange : P.Dim; }
        bool WrongYou206(string id, CoachFinding f) { return IsWrong206(id, f); }

        FrameworkElement YouPage()
        {
            var sp = new StackPanel { Tag = "you:page" }; var all = OwnGames206(); if (youHero206 != "" && !all.Any(g => g.Hero == youHero206)) youHero206 = "";
            var pick = all.Where(g => youHero206 == "" || g.Hero == youHero206).ToList(); var gs = pick.Skip(Math.Max(0, pick.Count - You206.Window)).ToList(); var live = gs.Where(g => g.Live).ToList();
            {   // 2.1: one Impact Score for the page: your last 30 games, first
                var ie = J.G(J.G(D, "player"), "ie"); var ic = ie == null ? null : Safe("impact", () => ImpactScoreCard(ie)); if (ic != null) sp.Children.Add(ic);
            }
            foreach (var part in new Func<FrameworkElement>[] { () => YouFocus206(live, gs.Count), () => YouRepeats206(live), () => YouHead206(gs, all), () => YouScore206(live), () => YouNumbers206(gs), () => YouFights206(live), () => YouFirst303(live), () => YouDeaths303(all), () => YouWays303(all), () => YouCharge303(all), () => YouBestWorst206(gs), () => YouFoes206(live), () => YouHeroes206(all), () => YouPicks303(), () => YouTrios303(), () => YouClock303(), () => YouCalendar206(), () => YouBests206(), () => YouRecord206() })
            { var p = part; var el = Safe("you page", () => p()); if (el != null) sp.Children.Add(U.Card(el)); }
            return U.Scroll(sp);
        }
        FrameworkElement YouHead206(List<You206.Game> gs, List<You206.Game> all)
        {
            var s = new StackPanel(); s.Children.Add(U.Section(gs.Count == 0 ? "Your games in detail" : "Your " + GamesN206(gs.Count) + " in detail"));
            if (gs.Count == 0) { s.Children.Add(Line206("This page learns from your own games: how you play, what keeps repeating, and one thing to work on. Nothing is here yet. Each game your collector sends after a match shows up by itself, and you can add games you already played with their replay file.", 13, P.Text, 2)); s.Children.Add(ReplayButton206()); return s; }
            var hs = all.GroupBy(g => g.Hero).OrderByDescending(q => q.Count()).ToList();
            if (hs.Count > 1)
            {
                var fl = U.Wrap(); fl.Margin = new Thickness(0, 2, 0, 8); foreach (var q in new[] { "" }.Concat(hs.Select(x => x.Key)).Take(12)) { string k = q; var b = U.SubTab(k == "" ? "EVERY HERO" : HeroNameOf(k).ToUpperInvariant(), youHero206 == k, () => { youHero206 = k; YouRedraw("you"); }, 11); b.Tag = "you:hero:" + k; fl.Children.Add(b); } s.Children.Add(fl);
            }
            double avg = You206.Mean(gs.Select(g => g.Score)), tr = You206.Trend(gs.Select(g => g.Score)); int w = gs.Count(g => g.Won == true), l = gs.Count(g => g.Won == false); double k0 = gs.Sum(g => Math.Max(0, g.Num("k"))), d0 = gs.Sum(g => Math.Max(0, g.Num("d"))), a0 = gs.Sum(g => Math.Max(0, g.Num("a")));
            var t = U.Wrap(); if (!double.IsNaN(avg)) t.Children.Add(Tile206("IMPACT IN THESE", Num(avg, "0") + " / 100", IeBrush(avg), gs.Count == 1 ? "1 game" : "average of " + gs.Count(g => !double.IsNaN(g.Score)) + " games")); t.Children.Add(Tile206("RECORD", w + "W " + l + "L", P.Text, "in " + GamesN206(gs.Count))); t.Children.Add(Tile206("KDA", KdaText(k0, d0, a0), P.Text, Num(k0, "0") + " / " + Num(d0, "0") + " / " + Num(a0, "0")));
            if (!double.IsNaN(tr)) t.Children.Add(Tile206("LATELY", TrendText206(tr, 5), TrendBrush206(tr, 5), Sg206(tr, "0") + " Impact against before")); s.Children.Add(t);
            if (gs.Count(g => !double.IsNaN(g.Score)) > 1) { s.Children.Add(Head206T("IMPACT IN THESE, GAME BY GAME", "oldest to newest · line = your average · click a bar for the game")); s.Children.Add(Bars206(gs, g => g.Score, 84, "Impact Score", 1)); }
            if (gs.Count < You206.FirmGames) s.Children.Add(Line206("Only " + GamesN206(gs.Count) + " so far, so read this as a first look, not a pattern. From " + You206.FirmGames + " games on it starts to mean something.", 12, P.Yellow, 8));
            return s;
        }
        FrameworkElement YouFocus206(List<You206.Game> live, int games)
        {
            if (games == 0) return null; bool firm; var f = You206.Focus(You206.Repeats(live, WrongYou206), live.Count, out firm); var s = new StackPanel { Tag = "you:focus" }; s.Children.Add(U.Section(firm ? "One thing to work on" : "First sign"));
            if (live.Count == 0) { s.Children.Add(Line206("This needs your kills, deaths and ults during the match. There are only scoreboards so far: turn on your collector's in-match reading, or import a replay file, and this fills in.", 13, P.Text, 2)); return s; }
            if (f == null) { s.Children.Add(Line206("No mistake stands out in " + (live.Count == 1 ? "this game" : "these " + live.Count + " games") + ".", 13, P.Text, 2)); return s; }
            var tx = Line206(f.Text + ".", 17, P.Text, 2); tx.FontWeight = FontWeights.Bold; s.Children.Add(tx); string pr = Coach303.Proof(f.Key, live); if (pr != "") { var pl = Line206(pr, 13, P.Text, 3); pl.Tag = "you:focus:why"; s.Children.Add(pl); } s.Children.Add(Line206("→ " + f.Next, 14, P.Yellow, 3)); if (firm) { var am = Line206(Coach303.Aim((double)f.Spots.Count / live.Count), 13, P.Text, 3); am.Tag = "you:focus:aim"; s.Children.Add(am); }
            s.Children.Add(Line206(char.ToUpperInvariant(Times206(f.Spots.Count)[0]) + Times206(f.Spots.Count).Substring(1) + (live.Count == 1 ? " in 1 game." : ", in " + f.Games + " of " + live.Count + " games."), 12.5, P.Dim, 6));
            var rt = You206.Rate(f, live); if (rt != null) s.Children.Add(Line206("Your last 3 games: " + Num(rt[0], "0.0") + " a game. Before that: " + Num(rt[1], "0.0") + "." + (rt[0] < rt[1] * 0.7 ? " It's getting better." : rt[0] > rt[1] * 1.3 ? " It's happening more." : ""), 12.5, rt[0] < rt[1] * 0.7 ? (Brush)P.Green : rt[0] > rt[1] * 1.3 ? P.Orange : P.Dim, 2));
            s.Children.Add(Spots206(f, 5)); return s;
        }
        FrameworkElement YouNumbers206(List<You206.Game> gs)
        {
            var rows = You206.Stats.Select(a => new { K = a[0], N = a[1], Dir = int.Parse(a[2], CultureInfo.InvariantCulture), V = gs.Select(g => g.Per(a[0])).ToList() }).Where(a => a.V.Count(v => !double.IsNaN(v)) > 1 && a.V.Any(v => v > 0)).ToList(); if (rows.Count == 0) return null;
            var s = new StackPanel { Tag = "you:numbers" }; s.Children.Add(U.Section("Your numbers, game by game")); s.Children.Add(Line206("Per 10 minutes. The line is your own average, newest game on the right." + (youHero206 == "" && gs.Select(g => g.Hero).Distinct().Count() > 1 ? " Pick one hero at the top for a fair comparison." : ""), 12, P.Dim)); Func<Grid> cols = () => U.Cols(1.1, -70, 2, -112);
            foreach (var a in rows) { string k = a.K; double m = You206.Mean(a.V), d = You206.Trend(a.V) / (m > 0 ? m : double.NaN) * a.Dir; var g = cols(); g.Children.Add(Cell206(a.N, P.Text, 0, false)); g.Children.Add(Cell206(Fmt206(m) + (k == "acc" ? "%" : ""), P.Text, 1, true, true)); var br = Bars206(gs, x => x.Per(k), 34, a.N, a.Dir); br.Margin = new Thickness(18, 0, 6, 0); g.Children.Add(U.At(br, 2)); g.Children.Add(Cell206(a.Dir == 0 ? "" : TrendText206(d, 0.1), TrendBrush206(d, 0.1), 3)); s.Children.Add(HoverRow(g)); }
            if (gs.Count < You206.TrendGames) s.Children.Add(Line206("From " + You206.TrendGames + " games on, this also says what got better or worse lately.", 11.5, P.Dim2, 6)); return s;
        }
        FrameworkElement YouRepeats206(List<You206.Game> live)
        {
            if (live.Count == 0) return null; var rep = You206.Repeats(live, WrongYou206).Where(r => r.Games >= 2).ToList(); var s = new StackPanel { Tag = "you:repeats" }; s.Children.Add(U.Section("What keeps repeating"));
            // block C: the team too, from the same games ("Your team" on a match page)
            Action team = () =>
            {
                int read; var tr = Team303.Repeats(live, h => { var x = Get(h); return x == null ? "" : x.Role; }, HeroNameOf, WrongYou206, out read); if (read < 2) return; var c = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Tag = "you:teamrepeats" }; c.Children.Add(U.Section("What keeps repeating in your team"));
                if (tr.Count == 0) { c.Children.Add(Line206("Nothing came back in more than one of these " + read + " games.", 12.5, P.Dim, 2)); s.Children.Add(c); return; }
                var g2 = narrow ? null : U.Cols(1, 1); int cj = 0;
                foreach (bool good in new[] { false, true })
                {
                    var k = new StackPanel { Margin = new Thickness(cj == 0 || narrow ? 0 : 18, 4, 0, 0) }; k.Children.Add(U.T(good ? "KEEP DOING" : "TO FIX", 11, good ? P.Green : P.Orange, FontWeights.Bold)); var l = tr.Where(r => r.Good == good).Take(4).ToList(); if (l.Count == 0) k.Children.Add(Line206(good ? "Nothing good in 2 or more games yet." : "No mistake in 2 or more games.", 12.5, P.Dim, 3));
                    foreach (var r in l) { var b = new StackPanel { Margin = new Thickness(0, 5, 0, 5), Tag = "you:teamrepeat" }; b.Children.Add(Line206(r.Text, 13, P.Text)); b.Children.Add(Line206("In " + r.Games + " of " + read + " games" + (r.Next != "" ? "  → " + r.Next : ""), 12, P.Dim, 1)); b.Children.Add(Spots206(r, 3)); k.Children.Add(b); }
                    if (g2 == null) c.Children.Add(k); else g2.Children.Add(U.At(k, cj)); cj++;
                }
                if (g2 != null) c.Children.Add(g2); s.Children.Add(c);
            };
            if (rep.Count == 0) { s.Children.Add(Line206(live.Count == 1 ? "A repeat needs at least 2 games." : "Nothing came back in more than one of these " + live.Count + " games.", 12.5, P.Dim, 2)); team(); return s; }
            var two = narrow ? null : U.Cols(1, 1); int ci = 0;
            foreach (bool good in new[] { false, true })
            {
                var c = new StackPanel { Margin = new Thickness(ci == 0 || narrow ? 0 : 18, 4, 0, 0) }; c.Children.Add(U.T(good ? "KEEP DOING" : "TO FIX", 11, good ? P.Green : P.Orange, FontWeights.Bold)); var l = rep.Where(r => r.Good == good).Take(5).ToList(); if (l.Count == 0) c.Children.Add(Line206(good ? "Nothing good in 2 or more games yet." : "No mistake in 2 or more games.", 12.5, P.Dim, 3));
                foreach (var r in l) { var b = new StackPanel { Margin = new Thickness(0, 5, 0, 5), Tag = "you:repeat" }; b.Children.Add(Line206(r.Text, 13, P.Text)); b.Children.Add(Line206(Times206(r.Spots.Count) + ", in " + r.Games + " of " + live.Count + " games" + (!good && r.Next != "" ? "  → " + r.Next : ""), 12, P.Dim, 1)); b.Children.Add(Spots206(r, 3)); c.Children.Add(b); }
                if (two == null) s.Children.Add(c); else two.Children.Add(U.At(c, ci)); ci++;
            }
            if (two != null) s.Children.Add(two); team(); return s;
        }
        FrameworkElement YouFights206(List<You206.Game> live)
        {
            var o = You206.FightRecord(live); if (o["all"][1] < 5) return null; var s = new StackPanel { Tag = "you:fights" }; s.Children.Add(U.Section("How fights go with you")); var w = U.Wrap(); double b = 100.0 * o["all"][0] / o["all"][1];
            foreach (var x in new[] { new[] { "all", "ALL FIGHTS" }, new[] { "kill", "YOU GET A KILL" }, new[] { "ult", "YOU USE YOUR ULT" }, new[] { "lived", "YOU STAY ALIVE" }, new[] { "died", "YOU DIE" } }) { var v = o[x[0]]; if (v[1] == 0) continue; double p = 100.0 * v[0] / v[1]; w.Children.Add(Tile206(x[1], Num(p, "0") + "% won", x[0] == "all" || v[1] < 5 ? (Brush)P.Text : p > b + 5 ? P.Green : p < b - 5 ? P.Orange : P.Text, v[0] + " of " + v[1] + " fights")); }
            s.Children.Add(w); return s;
        }
        FrameworkElement YouBestWorst206(List<You206.Game> gs)
        {
            var l = gs.Where(g => !double.IsNaN(g.Score)).OrderByDescending(g => g.Score).ToList(); if (l.Count < 2) return null; var a = l[0]; var z = l[l.Count - 1]; if (a.Score == z.Score) return null; var s = new StackPanel { Tag = "you:bestworst" }; s.Children.Add(U.Section("Your best and worst game")); Func<Grid> cols = () => U.Cols(1.1, 1, 1);
            var h = cols(); int ci = 1; foreach (var g in new[] { a, z })
            {
                var gm = g; var c = new StackPanel(); c.Children.Add(U.T(ci == 1 ? "BEST" : "WORST", 11, ci == 1 ? P.Green : P.Orange, FontWeights.Bold)); c.Children.Add(HeroCell206(g.Hero));
                c.Children.Add(Line206((g.Map != "" ? g.Map + " · " : "") + Day206(g.T) + (g.Won.HasValue ? g.Won.Value ? " · won" : " · lost" : ""), 11.5, P.Dim)); var bd = new Border { Child = c, Background = Brushes.Transparent, Tag = "you:open", ToolTip = "Open this game's full review" }; U.Click(bd, () => OpenReview206(gm.Id)); h.Children.Add(U.At(bd, ci++));
            }
            s.Children.Add(HoverRow(h));
            Action<string, double, double, int> row = (n, x, y, dir) => { if (double.IsNaN(x) && double.IsNaN(y) || x == 0 && y == 0) return; Func<double, double, Brush> br = (p, q) => dir == 0 || double.IsNaN(p) || double.IsNaN(q) || p == q ? (Brush)P.Text : (p - q) * dir > 0 ? P.Green : P.Orange; var g = cols(); g.Children.Add(Cell206(n, P.Dim, 0, false)); g.Children.Add(Cell206(Fmt206(x), br(x, y), 1, false, true)); g.Children.Add(Cell206(Fmt206(y), br(y, x), 2, false, true)); s.Children.Add(HoverRow(g)); };
            row("IMPACT SCORE", a.Score, z.Score, 1); foreach (var q in You206.Stats) row(q[1] + (q[0] == "acc" ? " %" : " / 10 MIN"), a.Per(q[0]), z.Per(q[0]), int.Parse(q[2], CultureInfo.InvariantCulture)); return s;
        }
        FrameworkElement YouFoes206(List<You206.Game> live)
        {
            var l = You206.Foes(live).Where(f => f.KilledYou > f.Killed).Take(6).ToList(); if (l.Count == 0) return null; var s = new StackPanel { Tag = "you:foes" }; s.Children.Add(U.Section("Who gets the better of you")); s.Children.Add(FoeTable206(l)); var an = Answers303(l, 3); if (an != null) s.Children.Add(an); return s;
        }
        FrameworkElement YouHeroes206(List<You206.Game> all)
        {
            var hs = all.GroupBy(g => g.Hero).OrderByDescending(q => q.Count()).ToList(); if (hs.Count < 2 || youHero206 != "") return null; var s = new StackPanel { Tag = "you:heroes" }; s.Children.Add(U.Section("Hero by hero")); Func<Grid> cols = () => U.Cols(1.4, 0.6, 0.7, 0.9, 0.9, 0.8); var h = cols(); int i = 0; foreach (var t in new[] { "HERO", "GAMES", "RECORD", narrow ? "IMPACT" : "IMPACT SCORE", narrow ? "DEATHS / 10" : "DEATHS / 10 MIN", "AVG PLACE" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var q in hs.Take(10))
            {
                string hid = q.Key; double m = You206.Mean(q.Select(g => g.Score)); var g1 = cols(); g1.Children.Add(HeroCell206(hid)); g1.Children.Add(Cell206(q.Count().ToString(), P.Text, 1)); g1.Children.Add(Cell206(q.Count(g => g.Won == true) + "W " + q.Count(g => g.Won == false) + "L", P.Text, 2)); g1.Children.Add(Cell206(Num(m, "0"), IeBrush(m), 3, true, true)); g1.Children.Add(Cell206(Fmt206(You206.Mean(q.Select(g => g.Per("d")))), P.Text, 4)); int pn; double pa = AvgPlace303(q, out pn); g1.Children.Add(Cell206(pn == 0 ? "–" : Num(pa, "0.0"), P.Text, 5)); var row = HoverRow(g1); row.Tag = "you:herorow"; row.ToolTip = "Show this page for " + HeroNameOf(hid) + " only"; U.Click(row, () => { youHero206 = hid; Show("you"); }); s.Children.Add(row);
            }
            s.Children.Add(Line206("Average place = your place among the 12 by game impact, as on each match's scoreboard. Only games with everyone's numbers.", 11.5, P.Dim2, 6));
            return s;
        }
        FrameworkElement YouSource206(List<You206.Game> gs, List<You206.Game> live)
        {
            var s = new StackPanel { Tag = "you:source" }; s.Children.Add(U.Section("Where this comes from")); s.Children.Add(Line206("Your own collector, which reads your screen on this PC and drops a file after each match, and the replay files you import. No website is asked, and nothing is read from the game's files or memory.", 12.5, P.Dim, 2));
            if (gs.Count > 0) s.Children.Add(Line206(GamesN206(gs.Count) + " here, " + live.Count + " with the fights, deaths and ults read during the match.", 12.5, P.Text, 4)); s.Children.Add(Line206(InboxStatus(), 12, P.Dim2, 4)); if (gs.Count > 0) s.Children.Add(ReplayButton206()); return s;
        }

        // ------------------------------------------------------------ self-tests
        // n made-up collector games on two heroes; you die with your ult ready in every game but the newest three
        static Dictionary<string, object> SampleInbox206(int n, bool live)
        {
            var o = new Dictionary<string, object>();
            for (int i = 0; i < n; i++)
            {
                bool win = i % 3 != 0, old = i < n - 3; var ev = new List<object> { M206("a", 60, "t", "fight", "e", 90, "w", 0), M206("a", 70, "t", "death", "h", "1048"), M206("a", 190, "t", "fight", "e", 230, "w", 1), M206("a", 195, "t", "kill", "h", "1047"), M206("a", 200, "t", "kill", "h", "1047"), M206("a", 300, "t", "ready") };
                if (old) ev.Add(M206("a", 320, "t", "death", "h", "1048")); ev.Add(M206("a", 335, "t", "ult")); ev.Add(M206("a", 338, "t", "kill", "h", "1048")); ev.Add(M206("a", 340, "t", "kill", "h", "1047"));
                var e = M206("t", 1797000000 + i * 7200, "mode", "Quick Play", "map", "Test Map", "hero", i % 3 == 2 ? "1064" : "1036", "out", win ? "win" : "loss", "k", 4 + i % 5, "d", old ? 2 : 1, "a", 3, "dur", 600, "kind", "ocr", "name", "collector", "at", "2026-12-22 10:00", "ln", M206("dmg", 9000 + i * 300, "heal", 0, "tk", 7000, "fh", 3, "acc", 40 + i % 7));
                if (live) { e["evs"] = ev.ToArray(); e["ab"] = L206(M206("n", "Test Swing", "damage", 5000), M206("n", "Test Web", "damage", 2000)); } o["m:test" + i] = e;
            }
            return o;
        }
        void You206SelfTests(Action<string, Action> step)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c)));
            Func<int, bool, Dictionary<string, object>> made = (n, live) => (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(SampleInbox206(n, live)));
            Func<Dictionary<string, object>, List<You206.Game>> games = d => d.Select(x => You206.From("inbox:" + x.Key, x.Value, h => "Duelist", h => h)).Where(g => g != null).OrderBy(g => g.T).ToList();
            Action<Action> temp = run =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-you-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); var kI = inspectId; var kT = inspectTab; var kH = youHero206; bool kN = narrow; var kP = inboxMatchesTest;
                try { inboxMatchesTest = Path.Combine(dir, "inbox-matches.json"); own206 = null; youHero206 = ""; run(); } finally { inboxMatchesTest = kP; own206 = null; youHero206 = kH; inspectId = kI; inspectTab = kT; narrow = kN; heads206.Clear(); try { Directory.Delete(dir, true); } catch { } }
            };
            int wrote = 0; Action<Dictionary<string, object>> put = d => { File.WriteAllText(InboxMatchesPath, ser.Serialize(d)); File.SetLastWriteTimeUtc(InboxMatchesPath, new DateTime(2026, 1, 1).AddMinutes(++wrote)); own206 = null; };
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Action<int, DependencyObject> clean = (n, pg) => { foreach (var t in tree(pg).OfType<TextBlock>().Select(x => x.Text ?? "")) if (t.Contains("NaN") || t.Contains("∞") || t.Contains("{") || t.IndexOf("RivalsVision", StringComparison.OrdinalIgnoreCase) >= 0 || t.StartsWith("Couldn't", StringComparison.OrdinalIgnoreCase)) throw new Exception(n + " games: shows " + t); };
            step("2.0.6 you: repeats, the focus, trends, ults, fights and enemies are counted right from collector files", () =>
            {
                Func<string, CoachFinding, bool> no = (a, f) => false; var gs = games(made(8, true)); eq("games", gs.Count, 8); eq("oldest first", gs[0].T < gs[7].T, true); eq("line", gs[2].Num("dmg") + " " + gs[2].Per("dmg") + " " + gs[2].Num("k"), "9600 9600 6");
                var rs = You206.Repeats(gs, no); Func<string, You206.Repeat> r = k => rs.First(x => x.Key == k); eq("died with ult", r("DIED WITH ULT").Spots.Count + "/" + r("DIED WITH ULT").Games, "5/5"); eq("first to die", r("FIRST TO DIE").Games, 8); eq("ult paid off", r("ULT PAID OFF").Good + " " + r("ULT PAID OFF").Games, "True 8"); eq("newest first", ReferenceEquals(r("FIRST TO DIE").Spots[0].G, gs[7]), true);
                bool firm; eq("focus", You206.Focus(rs, 8, out firm).Key + firm, "FIRST TO DIETrue"); var rt = You206.Rate(r("DIED WITH ULT"), gs); eq("rate", rt[0] + " " + rt[1], "0 1"); eq("wrong ones are left out", You206.Repeats(gs, (a, f) => f.Tag == "FIRST TO DIE").Any(x => x.Key == "FIRST TO DIE"), false);
                var one = games(made(1, true)); var f1 = You206.Focus(You206.Repeats(one, no), 1, out firm); eq("one game is never firm", firm, false); if (f1 == null) throw new Exception("no first sign"); eq("no rate from one game", You206.Rate(f1, one) == null, true);
                eq("trend", You206.Trend(new[] { 0.0, 0, 0, 3, 3, 3 }), 3); eq("no trend from five", double.IsNaN(You206.Trend(new[] { 1.0, 2, 3, 4, 5 })), true); eq("missing values", You206.Mean(new[] { double.NaN, 2.0, 4.0 }), 3);
                var fr = You206.FightRecord(gs); eq("fights", string.Join(" ", new[] { "all", "died", "lived", "kill" }.Select(k => fr[k][0] + "/" + fr[k][1])), "8/16 0/8 8/8 8/8"); var fo = You206.Foes(gs); eq("worst enemy", fo[0].Hero + " " + fo[0].Killed + " " + fo[0].KilledYou + " " + fo[0].Games, "1048 8 13 8");
                var u = You206.Ults(gs[0]); eq("ults", u.Used + " " + u.Hit + " " + u.Kills + " " + u.DiedReady + " " + u.Held, "1 1 2 1 35"); eq("usual", You206.Usual(gs, gs[0], "a") + " " + You206.Usual(gs.Take(3).ToList(), gs[0], "a"), "3 NaN");
                var g18 = made(1, true); ((Dictionary<string, object>)g18.Values.First())["mode"] = "18v18"; eq("18v18 stays out", games(g18).Count, 0); eq("no events", games(made(1, false))[0].Live, false);
            });
            step("2.0.6 match score: every point is counted right, WRONG takes a finding out, no usual under three games, scoreboard-only files get none", () =>
            {
                var gs = games(made(8, true)); var r = You206.ScoreOf(gs[0], gs, null); Func<double, string> f = v => v.ToString("0.00", CultureInfo.InvariantCulture); Func<You206.Points, string, string> it = (q, k) => string.Join("; ", q.Of(k).Items.Select(x => x.Text + " " + f(x.P)));
                foreach (var g in gs) { var q = You206.ScoreOf(g, gs, null); if (Math.Abs(q.Sum - q.Parts.Sum(p => p.Items.Sum(x => x.P))) > 1e-9) throw new Exception("parts don't add up"); }
                eq("alive", it(r, "alive"), "2 deaths -2.00; 1 death before getting a kill, fight lost -1.00"); eq("ults", it(r, "ults"), "2 kills in your ult 1.00; 1 ult in a fight you won 1.00; 1 death with your ult ready -0.50".Replace("your ult 1", "your ults 1").Replace("1 ult in a fight you won 1.00; ", gs[0].Read.Fights.Any(x => x.Won == true && 335 >= x.Start - 8 && 335 <= x.End + 1) ? "1 ult in a fight you won 1.00; " : ""));
                var w = You206.ScoreOf(gs[0], gs, (t, at) => t == "FIRST TO DIE"); eq("a WRONG one costs nothing", f(w.Of("alive").Sum), "-2.00"); eq("usual needs three other games", double.IsNaN(You206.UsualPoints(gs.Take(3).ToList(), gs[0], "", null)), true); eq("usual with enough games", double.IsNaN(You206.UsualPoints(gs, gs[0], "", null)), false);
                eq("no events, no score", You206.ScoreOf(games(made(1, false))[0], gs, null) == null, true); eq("first game has no damage part", You206.ScoreOf(gs[0], gs.Take(1).ToList(), null).Of("output").Has, false);
                var half = games(made(8, true)); half[0].Dur = 1200; eq("a game twice as long gives half the points", f(You206.ScoreOf(half[0], half, null).Of("alive").Sum), "-1.50"); half[0].Dur = double.NaN; eq("no length, no score", You206.ScoreOf(half[0], half, null) == null, true);
                var big = games(made(8, true)); big[0].Line["dmg"] = 900000; eq("damage is capped", f(You206.ScoreOf(big[0], big, null).Of("output").Sum), "5.00");
            });
            step("2.0.6 you: the page and FULL REVIEW with 0, 1, 2, 8 and 40 collector games, wide and narrow, scoreboard-only files too", () => temp(() =>
            {
                foreach (bool nw in new[] { false, true }) foreach (bool lv in new[] { true, false }) foreach (int n in new[] { 0, 1, 2, 8, 40 })
                {
                    narrow = nw; put(made(n, lv)); eq("games read", OwnGames206().Count, n); int si = 0; foreach (var g in OwnGames206()) g.Score = 40 + (si++ * 7) % 30;
                    var pg = YouPage(); clean(n, pg); var tg = tree(pg).OfType<FrameworkElement>().Select(x => x.Tag as string ?? "").ToList(); if (tg.Contains("you:focus") != (n > 0) || tg.Contains("you:repeats") != (n > 0 && lv) || tg.Contains("you:numbers") != (n > 1) || tg.Contains("you:score") != (n > 1 && lv) || tg.Contains("you:bestworst") != (n > 1) || tg.Contains("you:foes") != (n > 0 && lv && n != 1 && n != 2) && n > 3) throw new Exception(n + " games: sections " + string.Join(",", tg.Where(x => x.StartsWith("you:")).Distinct()));
                    if (n == 40 && tree(pg).OfType<Grid>().First(x => Equals(x.Tag, "you:bars")).ColumnDefinitions.Count != 30) throw new Exception("more than 30 games in the chart");
                    pg.Measure(new Size(nw ? 700 : 1200, 900)); pg.Arrange(new Rect(0, 0, nw ? 700 : 1200, 900)); pg.UpdateLayout(); if (n == 0) continue;
                    var last = OwnGames206().Last(); inspectTab = "review"; var tab = ReviewTab206(last.Id); clean(n, tab); tg = tree(tab).OfType<FrameworkElement>().Select(x => x.Tag as string ?? "").ToList(); if (!tg.Contains("review:own") || !tg.Contains("review:own:line") || tg.Contains("review:own:nolive") == lv || tg.Contains("coach:fights206") != lv || tg.Contains("review:own:ults") != lv || tg.Contains("review:own:score") != lv || tg.Contains("review:own:vs") != lv || tg.Contains("review:own:ab") != lv) throw new Exception("review sections: " + string.Join(",", tg.Where(x => x != "").Distinct()));
                }
                narrow = false; put(made(8, true)); Show("you"); youHero206 = "1064"; if (!tree(YouPage()).OfType<TextBlock>().Any(x => x.Text == "EVERY HERO")) throw new Exception("no way back to every hero"); youHero206 = "9999"; YouPage(); eq("a hero without games falls back", youHero206, "");
                var id = OwnGames206()[7].Id; OpenReview206(id); eq("opens the game", page + " " + inspectId + " " + inspectTab, "match " + id + " review"); clean(8, ReviewTab206("nothing_saved_1"));
            }));
            step("2.0.6 you: 200 damaged sets of collector files never crash it or show NaN", () => temp(() =>
            {
                var rnd = new Random(2061); var src = made(7, true);
                foreach (double bad in new[] { 1e300, -1e300, -5, 1e12 })   // 3.0.3: an impossible date crashed the You page and Ranked
                {
                    int n = 0; put(src.ToDictionary(x => x.Key, x => { var d = new Dictionary<string, object>((IDictionary<string, object>)x.Value); if (n++ % 2 == 0) d["t"] = bad; return (object)d; }));
                    foreach (var y in new[] { "you", "match", "stats", "plan", "home" }) { Show(y); content.UpdateLayout(); } if (OwnGames206().Any(g => !DateOk303(g.T))) throw new Exception("kept a game dated " + bad); UnixToLocal(bad); WhenOf(bad);
                }
                for (int i = 0; i < 200; i++)
                {
                    put(src.ToDictionary(x => x.Key, x => Break206(x.Value, rnd, i % 2 == 0 ? 0.01 : 0.05)));
                    try { youHero206 = ""; var pg = YouPage(); pg.Measure(new Size(900, 900)); pg.Arrange(new Rect(0, 0, 900, 900)); pg.UpdateLayout(); clean(7, pg); foreach (var g in OwnGames206().Take(2)) clean(7, ReviewTab206(g.Id)); } catch (Exception ex) { throw new Exception("set " + i + ": " + ex); }
                }
            }));
            step("no page names or links RivalsVision", () =>
            {
                var k = howOpen; try
                {
                    howOpen = true;
                    foreach (var pg in new[] { "home", "heroes", "threats", "counter", "meta", "maps", "match", "matchlog", "you", "stats", "prof", "plan", "pool" }) { Show(pg); content.UpdateLayout(); foreach (var t in tree(content).OfType<TextBlock>()) if (System.Text.RegularExpressions.Regex.IsMatch(t.Text ?? "", "rivals ?vision", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) throw new Exception(pg + " still says: " + t.Text); }
                }
                finally { howOpen = k; Show("home"); }
            });
        }
    }
}
