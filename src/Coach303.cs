// Timestream 3.0.3, coaching: every finding says when it happened, why it mattered and one thing to do differently.
// "Why" is counted from the same match (the kills after your death, how many were up, fights your ult sat through) or is a plain rule of the game;
// what to do against a hero comes from the kits in data.json ("after": the moment one of their abilities is spent), never "watch their ult".
// New findings: dying while your team is ahead, dying out of your healer's reach, the same spot, one ability. No network, no names, same input = same read.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Coach303
    {
        internal const double Ahead = 2, SpotM = 15; internal const int SpotTimes = 3, OneAbility = 3, FirmFights = 5;
        static string C(double s) { return CoachsRead.Clock(s); }
        // why it matters when the match itself has no number for it
        internal static readonly Dictionary<string, string> Rule = new Dictionary<string, string> {
            { "FIRST TO DIE", "The first death means your team fights a player short." }, { "DIED WITH ULT", "An ult you die with does nothing for the fight you're in." },
            { "ULT, NO KILL", "It takes a while to charge the next one, so the next fight or two are without it." }, { "ULT HELD", "A full ult stops charging, so holding it costs you part of the next one." },
            { "BACK-TO-BACK DEATHS", "Going in alone after a respawn means your team is short twice in a row." }, { "DEATHS FOR NOTHING", "A trade keeps the numbers even. A death alone doesn't." },
            { "DIED ALONE", "Nobody can heal you, or answer the kill, from that far." }, { "STAYED TOO LONG", "Two down, staying charges their ults and makes you late for the next fight." },
            { "ULT TOO LATE", "Two down, even a good ult rarely turns it." }, { "SAME KILLER", "One enemy to plan for, not six." },
            { "DIED WHILE AHEAD", "Your team had the numbers. Your death is what lets them back in." }, { "OUT OF HEALER REACH", "That far from them, help comes late or not at all." },
            { "SAME PLACE", "They know where you'll be, and it works for them." }, { "ONE ABILITY", "One thing to dodge or wait out, not the whole hero." } };

        // kills on both sides after a death, up to the end of its fight. null = not every kill of the match was seen
        internal static List<Match206.KillRow> Seen(object raw) { if (Timeline206.Cover(raw) < Timeline206.Enough) return null; var l = Match206.Kills(raw).Where(k => k.By != k.Of).ToList(); return l.Count < 5 ? null : l; }
        internal static int[] After(List<Match206.KillRow> ks, Fight206 f, double at)
        {
            if (ks == null || f == null || !f.Timed) return null;
            var l = ks.Where(k => k.At > at + 0.05 && k.At <= f.End + 0.05).ToList(); return new[] { l.Count(k => k.Ours), l.Count(k => !k.Ours) };
        }
        internal static string Cost(List<Match206.KillRow> ks, Fight206 f, double at)
        {
            var a = After(ks, f, at); string end = f == null || !f.Won.HasValue ? "" : f.Won.Value ? "the fight was still won" : "the fight was lost"; if (a == null) return "";
            if (a[0] + a[1] == 0) return end == "" ? "" : "It was the last kill of the fight, and " + end + "."; string n = a[1] == 0 ? "After it your team got " + a[0] + (a[0] == 1 ? " kill" : " kills") + " and lost nobody" : "After it your team lost " + a[1] + " more and got " + (a[0] == 0 ? "none" : a[0].ToString(CultureInfo.InvariantCulture));
            return n + (end == "" ? "." : ", and " + end + ".");
        }

        // one enemy's own weak moment: { ability, seconds until it's back or "", what to do then }. Never an ult
        internal static string[] Window(Hero t)
        {
            if (t == null) return null; string ult = J.S(J.G(t.Raw, "ult"), "n"); var a = J.A(t.Raw, "after").FirstOrDefault(x => J.S(x, "k") != "Q" && J.S(x, "n") != "" && J.S(x, "n") != ult && J.S(x, "t") != ""); if (a == null) return null;
            string cd = J.S(a, "cd"); return new[] { J.S(a, "n"), Regex.IsMatch(cd, @"^\d+(\.\d+)? s$") ? cd : "", J.S(a, "t") };
        }
        internal static string Answer(Hero t)
        {
            var w = Window(t); return w == null ? "" : "Your moment is right after " + w[0] + (w[1] == "" ? "" : ", which takes " + w[1] + " to come back") + ". " + w[2];
        }
        internal static string Danger(Hero t, Hero me) { if (t == null || me == null || t.Id == me.Id) return ""; var w = Threat303.Of(t, me); return w.Count == 0 ? "" : t.Name + " " + w[0].Text + "."; }

        // where you were at each death, from a replay file: { healers up (-1 = not known), metres to the nearest, x, y, round }
        internal static List<double[]> Places(You206.Game g, Moves303 mv, Func<string, bool> heals)
        {
            var o = new List<double[]>(); if (mv == null) return o; var me = mv.Men.FirstOrDefault(m => m.Me); var st = Field206.RoundStarts(g.Raw);
            foreach (var d in Deaths(g.Ev)) { int up; double far = mv.Healer(d.At, heals, out up); var p = me == null ? null : mv.At(me, Math.Max(0, d.At - 0.1)) ?? mv.At(me, Math.Max(0, d.At - 5)); o.Add(new[] { up, far, p == null ? double.NaN : p[0], p == null ? double.NaN : p[1], Field206.RoundAt(st, d.At) }); }
            return o;
        }
        static List<FightEvent206> Deaths(IEnumerable<FightEvent206> ev) { return ev.Where(e => e.Type == "death").OrderBy(e => e.At).ToList(); }

        // adds the why, the kit advice and the new findings to what the fight engine found. ability(hero, name) = the official ability, or null
        internal static void Deepen(You206.Game g, Func<string, Hero> get, List<double[]> places, Func<string, string, object> ability)
        {
            var fd = g.Read.Findings; if (fd.Any(f => f.Why != "")) return; var ds = Deaths(g.Ev); var kills = g.Ev.Where(e => e.Type == "kill").ToList(); var me = get(g.Hero); Func<string, string> name = h => { var x = get(h); return x == null ? "" : x.Name; };
            Func<double, Fight206> fight = at => g.Read.Fights.FirstOrDefault(f => at >= f.Start - 1 && at <= f.End + 1); Action<string, double, double, string, string> add = (tag, w, at, text, next) => fd.Add(new CoachFinding { Tag = tag, Weight = w, At = at, Text = text, Next = "Next game: " + next });

            foreach (var d in ds) if (d.Us - d.Them >= Ahead && !fd.Any(f => f.Tag == "FIRST TO DIE" && f.At == d.At) && !kills.Any(k => Math.Abs(k.At - d.At) <= FightEngine206.Trade))
                add("DIED WHILE AHEAD", 1.45, d.At, "You died with " + d.Us + " of yours up against " + d.Them + ".", "when you're two up, stay next to a teammate and let them come to you.");
            if (places != null && places.Count == ds.Count)
            {
                var known = places.Where(p => p[0] >= 0).ToList(); int far = known.Count(p => p[0] > 0 && p[1] >= Moves303.HealFar), none = known.Count(p => p[0] == 0); var alone = fd.FirstOrDefault(f => f.Tag == "DIED ALONE");
                if (far >= 2 && far * 2 >= known.Count) { if (alone != null) alone.Why = "In " + far + " of them your nearest healer was " + Moves303.HealFar + " m or more away too. " + Rule["DIED ALONE"]; else add("OUT OF HEALER REACH", 1.2, ds[places.FindIndex(p => p[0] > 0 && p[1] >= Moves303.HealFar)].At, "In " + far + " of your " + ds.Count + " deaths the nearest healer was " + Moves303.HealFar + " m or more away.", "look where your healers are before you go in, and pick a target on their side of the map."); }
                int best = -1, most = 0; for (int i = 0; i < places.Count; i++) { int n = places.Count(q => q[4] == places[i][4] && Math.Sqrt((q[2] - places[i][2]) * (q[2] - places[i][2]) + (q[3] - places[i][3]) * (q[3] - places[i][3])) <= SpotM); if (n > most) { most = n; best = i; } }
                if (most >= SpotTimes) { var at = Enumerable.Range(0, places.Count).Where(i => places[i][4] == places[best][4] && Math.Sqrt((places[i][2] - places[best][2]) * (places[i][2] - places[best][2]) + (places[i][3] - places[best][3]) * (places[i][3] - places[best][3])) <= SpotM).Select(i => ds[i].At).ToList(); add("SAME PLACE", 1.5, at[0], most + " of your " + ds.Count + " deaths were in about the same place, at " + string.Join(", ", at.Take(4).Select(C)) + ".", "come in from another side after the second one."); }
            }
            // the ability behind most of your deaths, counted by the collector; it has no times. An ult is always a threat, so it's no advice
            var ab = Ways303.Add(new[] { g.Raw }, "da", "", (h, n) => { var a = ability(h, n); return a == null ? "" : J.S(a, "n"); }); int kn = ab.Known.Sum(w => w.N); var top = ab.Known.FirstOrDefault(); var info = top == null ? null : ability(top.Hero, top.Name);
            if (info != null && top.N >= OneAbility && top.N * 5 >= kn * 2 && J.S(info, "k") != "Q" && J.S(info, "n") != J.S(J.G(get(top.Hero).Raw, "ult"), "n"))
            {
                string cd = J.S(info, "cd"), range = J.A(info, "x").Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).FirstOrDefault(x => Regex.IsMatch(x, @"^\d+ m range$")) ?? ""; bool slow = Regex.IsMatch(cd, @"^\d+(\.\d+)? s$");
                add("ONE ABILITY", 1.58, double.NaN, top.N + " of the " + kn + " deaths with a known ability were to " + name(top.Hero) + "'s " + top.Name + ".", slow ? "wait until it's used, then go in. It takes " + cd + " to come back." : range != "" ? "stay outside its " + range.Replace(" range", "") + ", or keep a corner between you." : "keep a corner between you and them, and don't stay in the open.");
            }

            var seen = Seen(g.Raw); foreach (var f in fd.Where(f => !f.Good && f.Why == ""))
            {
                var d = double.IsNaN(f.At) ? null : ds.FirstOrDefault(x => x.At == f.At); var fg = double.IsNaN(f.At) ? null : fight(f.At); string why = "";
                if (d != null && (f.Tag == "FIRST TO DIE" || f.Tag == "DIED WITH ULT" || f.Tag == "BACK-TO-BACK DEATHS" || f.Tag == "DIED WHILE AHEAD"))
                { string who = name(d.Hero), up = d.Us >= 0 && d.Them >= 0 && f.Tag != "DIED WHILE AHEAD" ? "it was " + d.Us + " v " + d.Them : "", cost = Cost(seen, fg, d.At); why = (who != "" ? who + " got you" + (up != "" ? " when " + up : "") + ". " : up != "" ? "I" + up.Substring(1) + ". " : "") + (cost != "" ? cost : Rule[f.Tag]); }
                else if (f.Tag == "SAME KILLER")
                {
                    var t = ds.Where(x => x.Hero != "").GroupBy(x => x.Hero).OrderByDescending(q => q.Count()).ThenBy(q => q.Key).Select(q => get(q.Key)).FirstOrDefault(); why = t == null ? "" : ("At " + string.Join(", ", ds.Where(x => x.Hero == t.Id).Take(5).Select(x => C(x.At))) + ". " + Danger(t, me)).Trim(); string an = Answer(t); if (an != "") f.Next = "Next game: y" + an.Substring(1);
                }
                else if (f.Tag == "ULT HELD")
                {
                    var used = g.Ev.Where(e => e.Type == "ult" && e.At > f.At).OrderBy(e => e.At).FirstOrDefault(); var l = used == null ? new List<Fight206>() : g.Read.Fights.Where(x => x.Start >= f.At && x.End < used.At - FightEngine206.UltWin).ToList(); int lost = l.Count(x => x.Won == false);
                    if (l.Count > 0) why = (l.Count == 1 ? "1 whole fight" : l.Count + " whole fights") + " went by with it ready" + (lost > 0 ? ", " + (lost == l.Count ? l.Count == 1 ? "and it was lost" : l.Count == 2 ? "both lost" : "all lost" : lost + " of them lost") : "") + ".";
                }
                else if (f.Tag == "ULT, NO KILL") { var u = g.Ev.FirstOrDefault(e => e.Type == "ult" && e.At == f.At); if (u != null && u.Us >= 0 && u.Them >= 0) why = "It was " + u.Us + " v " + u.Them + " when you pressed it. " + Rule[f.Tag]; }
                if (f.Tag == "FIRST TO DIE" && g.Role == "Vanguard") f.Next = "Next game: go in when your healers are behind you, and step back while you can still walk away."; else if (f.Tag == "FIRST TO DIE" && g.Role == "Strategist") f.Next = "Next game: stand further back, with a teammate or a corner between you and them.";   // a tank can't leave the first contact to the tank
                f.Why = why != "" ? why : Rule.ContainsKey(f.Tag) ? Rule[f.Tag] : "";
            }
            g.Read.Findings = fd.OrderByDescending(x => x.Weight).ThenBy(x => double.IsNaN(x.At) ? double.MaxValue : x.At).ThenBy(x => x.Tag, StringComparer.Ordinal).ToList();
        }

        // over all your games: what the numbers say about the one thing to work on, else the plain rule
        internal static string Proof(string tag, List<You206.Game> games)
        {
            if (tag == "FIRST TO DIE")
            {
                var l = games.SelectMany(g => g.Read.Fights).Where(f => f.Won.HasValue && !double.IsNaN(f.Open)).ToList(); var a = l.Where(f => f.Open == -1).ToList(); var b = l.Where(f => f.Open != -1).ToList(); int aw = a.Count(f => f.Won.Value), bw = b.Count(f => f.Won.Value);
                if (a.Count >= FirmFights && b.Count >= FirmFights && (double)aw / a.Count < (double)bw / b.Count) return "You won " + aw + " of " + a.Count + " fights where you were the first on your team to die, and " + bw + " of the " + b.Count + " others.";
            }
            return Rule.ContainsKey(tag) ? Rule[tag] : "";
        }
        // what better looks like, so you can tell whether it's working
        internal static string Aim(double perGame) { return "You do this " + perGame.ToString("0.#", CultureInfo.InvariantCulture) + (perGame.ToString("0.#", CultureInfo.InvariantCulture) == "1" ? " time" : " times") + " a game. Aim for " + (perGame >= 2 ? Math.Floor(perGame / 2).ToString("0", CultureInfo.InvariantCulture) + " or fewer" : perGame >= 0.75 ? "one every other game" : "none") + " over your next 3 games."; }
        // the moments to watch again: the biggest mistakes, one per 10 seconds, in the order they happened
        internal static List<CoachFinding> Moments(IEnumerable<CoachFinding> l, int n)
        {
            var o = new List<CoachFinding>(); foreach (var f in l.Where(f => !f.Good && !double.IsNaN(f.At)).OrderByDescending(f => f.Weight).ThenBy(f => f.At)) if (o.Count < n && !o.Any(x => Math.Abs(x.At - f.At) < 10)) o.Add(f); return o.OrderBy(f => f.At).ToList();
        }
    }

    public partial class MainWindow
    {
        readonly Dictionary<string, List<double[]>> places303 = new Dictionary<string, List<double[]>>();   // per replay file, so a page redraw doesn't read them all again
        internal void Deepen303(You206.Game g)
        {
            try
            {
                string c = J.S(g.Raw, "replayId"), k = c + ":" + g.Hero + ":" + g.Ev.Count; List<double[]> p = null;
                if (c != "" && !places303.TryGetValue(k, out p)) { p = Coach303.Places(g, MovesOf303(g), h => { var x = Get(h); return x != null && x.Role == "Strategist"; }); if (p.Count > 0) places303[k] = p; }
                Coach303.Deepen(g, Get, p, AbilityOf303);
            }
            catch (Exception ex) { HookError("coaching", ex); }
        }
        // under a list of enemies: when to go for the ones who got you most
        FrameworkElement Answers303(IEnumerable<You206.Foe> foes, int n)
        {
            var s = new StackPanel { Tag = "coach303:answers", Margin = new Thickness(0, 8, 0, 0) };
            foreach (var f in foes.Where(f => f.KilledYou > 0).OrderByDescending(f => f.KilledYou).ThenBy(f => f.Hero, StringComparer.Ordinal).Take(n))
            {
                var t = Get(f.Hero); string a = Coach303.Answer(t); if (a == "") continue; var tx = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = P.Dim, Margin = new Thickness(0, 3, 0, 3) }; tx.Inlines.Add(new System.Windows.Documents.Run(t.Name + "  ") { Foreground = P.Text, FontWeight = FontWeights.SemiBold }); tx.Inlines.Add(new System.Windows.Documents.Run(a)); s.Children.Add(tx);
            }
            return s.Children.Count == 0 ? null : s;
        }
        // in the replay viewer: the moments worth watching again. Click one: it starts 8 seconds before, with what to look for
        FrameworkElement Moments303(string id, You206.Game g, Action<double> go)
        {
            var l = Coach303.Moments(g.Read.Findings.Where(f => !IsWrong206(id, f)), 6); if (l.Count == 0) return null; var s = new StackPanel { Tag = "view303:moments", Margin = new Thickness(0, 10, 0, 0) }; s.Children.Add(U.T("MOMENTS TO WATCH AGAIN", 11, P.Dim2, FontWeights.Bold)); var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0); var say = new StackPanel(); s.Children.Add(w); s.Children.Add(say);
            foreach (var f in l) { var m = f; var b = U.Button(CoachsRead.Clock(f.At) + "  " + Sentence(f.Tag), () => { go(Math.Max(0, m.At - 8)); say.Children.Clear(); say.Children.Add(MomentCard(m)); }); b.Tag = "view303:moment"; b.ToolTip = "Go to 8 seconds before it"; w.Children.Add(b); } return s;
        }

        void Coach303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (w, a, b) => { if (!Equals(a, b)) throw new Exception(w + ": " + a + ", expected " + b); };
            Func<double, string, string, double, double, FightEvent206> ev = (at, t, h, us, them) => new FightEvent206 { At = at, Type = t, Hero = h, Us = us, Them = them };
            Func<object, FightEvent206[], You206.Game> game = (raw, l) => { var g = new You206.Game { Id = "c303", Hero = "1036", Role = "Duelist", Dur = 600, Raw = raw }; g.Ev.AddRange(l); g.Read = FightEngine206.Build(g.Ev, g.Role, g.Dur, HeroNameOf); return g; };
            Func<object[], object> feed = l => M206("kl", l); Func<double, int, object> kill = (t, ours) => new object[] { t, ours, 1, 2, "1031", "1011" };
            step("3.0.3 coaching: a death says who, the numbers and what came after; dying while ahead; nothing invented without the kills", () =>
            {
                var raw = feed(new[] { kill(100, -1), kill(104, -1), kill(106, 1), kill(108, -1), kill(300, 1), kill(302, 1), kill(312, -1) }); var fights = new[] { new FightEvent206 { At = 99, End = 110, Type = "fight", Win = false, Open = -1 }, new FightEvent206 { At = 299, End = 312, Type = "fight", Win = true, Open = 0 } };
                var g = game(raw, fights.Concat(new[] { ev(100, "death", "1024", 6, 6), ev(312, "death", "1024", 6, 3) }).ToArray()); Coach303.Deepen(g, Get, null, AbilityOf303); Func<string, CoachFinding> by = t => g.Read.Findings.FirstOrDefault(f => f.Tag == t);
                eq("first", by("FIRST TO DIE").Why, "Hela got you when it was 6 v 6. After it your team lost 2 more and got 1, and the fight was lost."); eq("ahead", by("DIED WHILE AHEAD").Text + " " + by("DIED WHILE AHEAD").Why, "You died with 6 of yours up against 3. Hela got you. It was the last kill of the fight, and the fight was still won.");
                var b = game(M206(), fights.Concat(new[] { ev(100, "death", "", double.NaN, double.NaN) }).ToArray()); Coach303.Deepen(b, Get, null, AbilityOf303); eq("no kills seen", b.Read.Findings.First(f => f.Tag == "FIRST TO DIE").Why, Coach303.Rule["FIRST TO DIE"]);
                int n = g.Read.Findings.Count; Coach303.Deepen(g, Get, null, AbilityOf303); eq("twice is once", g.Read.Findings.Count, n); foreach (var t in Coach303.Rule.Keys) if (!You206.HasTag(t)) throw new Exception("You can't count " + t); if (g.Read.Findings.Any(f => !f.Good && f.Why == "")) throw new Exception("a mistake without a why");
                var tr = game(raw, new[] { ev(310, "kill", "1024", double.NaN, double.NaN), ev(312, "death", "1024", 6, 3) }); Coach303.Deepen(tr, Get, null, AbilityOf303); if (tr.Read.Findings.Any(f => f.Tag == "DIED WHILE AHEAD")) throw new Exception("a trade counted as a mistake");
            });
            step("3.0.3 coaching: an ult pressed as you die isn't an unused one, and a full ult for a few seconds isn't one either", () =>
            {
                Func<double, double, string> t = (ult, death) => { var g = game(M206(), new[] { ev(50, "ready", "", 0, 0), ev(ult, "ult", "", 5, 5), ev(death, "death", "1024", 5, 5) }); return g.Read.Findings.Count(f => f.Tag == "DIED WITH ULT") + "/" + You206.Ults(g).DiedReady; };
                eq("pressed", t(100.5, 100), "0/0"); eq("unused", t(300, 100), "1/1"); eq("just charged", t(300, 55), "0/0");
            });
            step("3.0.3 coaching: advice against a hero comes from their kit, every hero has one, never their ult", () =>
            {
                foreach (var h in heroes) { var w = Coach303.Window(h); if (w == null) throw new Exception("nothing for " + h.Name); if (w[0] == J.S(J.G(h.Raw, "ult"), "n")) throw new Exception(h.Name + ": the ult"); string a = Coach303.Answer(h); if (a.Contains("  ") || a.Contains("..") || !a.EndsWith(".")) throw new Exception(h.Name + ": " + a); }
                var g = game(M206(), new[] { ev(50, "death", "1024", 5, 5), ev(150, "death", "1024", 5, 5), ev(250, "death", "1024", 5, 5) }); Coach303.Deepen(g, Get, null, AbilityOf303); var f = g.Read.Findings.First(x => x.Tag == "SAME KILLER"); if (!f.Next.StartsWith("Next game: your moment is right after ") || !f.Why.StartsWith("At 0:50, 2:30, 4:10. Hela ")) throw new Exception(f.Why + " / " + f.Next);
            });
            step("3.0.3 coaching: healer reach, the same place and one ability need enough deaths behind them", () =>
            {
                var l = new[] { ev(50, "death", "", 5, 5), ev(150, "death", "", 5, 5), ev(250, "death", "", 5, 5), ev(350, "death", "", 5, 5) }; Func<double[][], string> tags = p => { var g = game(M206(), l); Coach303.Deepen(g, Get, p.ToList(), AbilityOf303); return string.Join(",", g.Read.Findings.Select(f => f.Tag).Where(t => t == "OUT OF HEALER REACH" || t == "SAME PLACE").OrderBy(t => t)); }; double no = double.NaN;
                eq("both", tags(new[] { new[] { 1, 60, 0, 0, 0.0 }, new[] { 1, 50, 5, 5, 0.0 }, new[] { 2, 10, 8, 0, 0.0 }, new[] { 0, no, 200, 0, 0.0 } }), "OUT OF HEALER REACH,SAME PLACE"); eq("another round is another place, one far death is no pattern", tags(new[] { new[] { 1, 60, 0, 0, 0.0 }, new[] { 1, 10, 5, 5, 1.0 }, new[] { 2, 10, 8, 0, 2.0 }, new[] { -1, no, no, no, 0.0 } }), "");
                Func<int, string, string> one = (n, a) => { var g = game(M206("da", L206(M206("h", "1036", "n", a, "c", n), M206("h", "1036", "n", null, "c", 4))), l); Coach303.Deepen(g, Get, null, AbilityOf303); var f = g.Read.Findings.FirstOrDefault(x => x.Tag == "ONE ABILITY"); return f == null ? "" : f.Text; };
                eq("three", one(3, "Get Over Here!"), "3 of the 3 deaths with a known ability were to Spider-Man's Get Over Here!."); eq("two is too few", one(2, "Get Over Here!"), ""); eq("not an ult", one(3, "Spectacular Spin"), ""); eq("not an ability", one(3, "Some Player"), "");
            });
            step("3.0.3 coaching: proof and aim for You, and the moments to watch again", () =>
            {
                var g = new You206.Game { Id = "p" }; for (int i = 0; i < 12; i++) g.Read.Fights.Add(new Fight206 { Won = i == 0 || i > 7, Open = i < 6 ? -1 : 0 }); eq("proof", Coach303.Proof("FIRST TO DIE", new List<You206.Game> { g }), "You won 1 of 6 fights where you were the first on your team to die, and 4 of the 6 others.");
                eq("aim", Coach303.Aim(4.2) + Coach303.Aim(1) + Coach303.Aim(0.3), "You do this 4.2 times a game. Aim for 2 or fewer over your next 3 games.You do this 1 time a game. Aim for one every other game over your next 3 games.You do this 0.3 times a game. Aim for none over your next 3 games.");
                Func<double, double, bool, CoachFinding> f = (at, w, good) => new CoachFinding { Tag = "T", At = at, Weight = w, Good = good }; eq("moments", string.Join(" ", Coach303.Moments(new[] { f(90, 1, false), f(95, 2, false), f(10, 1, false), f(double.NaN, 9, false), f(200, 9, true), f(300, 0.5, false) }, 2).Select(x => x.At)), "10 95");
            });
        }
    }
}
