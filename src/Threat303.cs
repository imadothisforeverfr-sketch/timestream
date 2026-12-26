// Timestream 3.0.3, block D: "Biggest threats" as kit against kit (user, 2026-12-23: "we dont want ults to be the biggest threats . they are
// always threats . we want to look for things like (grounded , on a high mobilty / flying character) cc vs dives things like that").
// Every reason comes from what the other hero can always do, never from an ult. The counterwatch.gg matchup rating (duels and teamfights)
// decides between heroes with the same kind of reason, and drops a hero who has the tool on paper but loses the matchup.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RivalsCompanion
{
    internal class Threat303
    {
        internal class Why { public double W; public string Text = ""; public string Ability = ""; }
        internal const double Lost = -1;   // a matchup rating under this: they lose it, so it's no big threat
        static readonly string[] Catch = { "stun", "hook", "freeze", "sleep", "grab", "root", "pull" };
        static readonly Dictionary<string, string> Word = new Dictionary<string, string> { { "stun", "stun" }, { "hook", "hook" }, { "freeze", "freeze" }, { "sleep", "sleep" }, { "grab", "grab" }, { "root", "root: you can't move" }, { "pull", "pull" } };
        static string Base(string a) { int i = a.IndexOf('('); return (i < 0 ? a : a.Substring(0, i)).Trim(); }
        // an ability that is the hero's ult, or only there with a team-up partner
        internal static bool Always(Hero h, string a)
        {
            if (a.Contains("(ult)") || a.IndexOf("team-up", StringComparison.OrdinalIgnoreCase) >= 0) return false; string b = Base(a);
            return b != J.S(J.G(h.Raw, "ult"), "n") && !h.Abil.Any(x => J.S(x, "k") == "Q" && Base(J.S(x, "n")) == b);
        }
        internal static Dictionary<string, List<string>> NoUlts(Hero h, Dictionary<string, List<string>> a)
        {
            var o = new Dictionary<string, List<string>>(); foreach (var kv in a) { var l = kv.Value.Where(x => Always(h, x)).ToList(); if (l.Count > 0) o[kv.Key] = l; } return o;
        }
        static bool Has(Hero h, string s) { return h.Sub.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0; }
        internal static bool Flies(Hero h) { return Has(h, "flyer"); }
        internal static bool Dives(Hero h) { return Has(h, "dive") && !Has(h, "anti-dive") || Has(h, "flank"); }
        internal static bool Brawls(Hero h) { return Has(h, "brawl") && !Has(h, "guns"); }

        // what t's kit does to me, strongest first. Empty = nothing that always works
        internal static List<Why> Of(Hero t, Hero me)
        {
            var o = new List<Why>(); Action<double, string, string> add = (w, x, ab) => o.Add(new Why { W = w, Text = x, Ability = ab }); var p = NoUlts(t, t.Provides); bool fly = Flies(me), dive = Dives(me), tank = me.Role == "Vanguard"; string kit = Logic.Kit(t, me) ?? "";
            string how = Catch.FirstOrDefault(k => p.ContainsKey(k) && (fly || me.Stopped.Contains(k))), ab0 = how == null ? "" : p[how][0]; string tool = how == null ? "" : Logic.Plain(t, ab0); if (how != null && tool.IndexOf(how, StringComparison.OrdinalIgnoreCase) < 0) tool += " (" + Word[how] + ")";
            if (fly)
            {
                if (kit.Contains("ground") || kit.Contains("out of the air")) add(3, kit, ""); else if (how != null) add(3, "catches you in the air: " + tool, ab0);   // "grounds" only where the official ability text says so (2026-12-24)
                if (Has(t, "anti-air")) add(3, "gets up to you in the air", ""); if (Has(t, "hitscan")) add(2, "hits you in the air: hitscan", "");
            }
            else if (dive && how != null) add(3, "stops your dive: " + tool, ab0);
            if (dive && Has(t, "anti-dive")) add(3, "built to beat dives", "");
            if ((fly || dive) && kit.Contains("lock-on")) add(2, "their beam locks on: jumping doesn't shake it", "");
            bool back = !fly && !dive && !tank && !Brawls(me);   // healers and shooters who stand behind the tanks
            if (back && Dives(t)) add(3, "dives you", ""); if (!fly && !dive && how != null) add(2, "catches you: " + tool, ab0);
            if (tank && kit.Contains("max HP")) add(3, "melts tanks: their damage grows with your health", "");
            if (Brawls(me) && Flies(t)) add(3, "stays in the air, out of your reach", "");
            if (p.ContainsKey("anti-heal") && me.Role != "Duelist") add(1, "cuts healing: " + Logic.Plain(t, p["anti-heal"][0]), p["anti-heal"][0]);
            return o.OrderByDescending(x => x.W).ToList();
        }
        internal static double Score(Hero t, Hero me, List<Why> why) { double r = Logic.Rating(t, me); return why.Sum(x => x.W) + (double.IsNaN(r) ? 0 : r / 3); }
        // the ones to watch for: a reason, and not a matchup they lose
        internal static List<KeyValuePair<Hero, Why>> Top(Hero me, IEnumerable<Hero> all, int n)
        {
            return all.Where(t => t.Id != me.Id).Select(t => new { t, w = Of(t, me), r = Logic.Rating(t, me) }).Where(x => x.w.Count > 0 && !(x.r < Lost)).OrderByDescending(x => Score(x.t, me, x.w)).ThenBy(x => x.t.Name, StringComparer.Ordinal).Take(n).Select(x => new KeyValuePair<Hero, Why>(x.t, x.w[0])).ToList();
        }
        internal static string RatingText(Hero t, Hero me)
        {
            double r = Logic.Rating(t, me); int n; if (double.IsNaN(r)) return ""; me.VsN.TryGetValue(t.Id, out n);
            return "\nIn duels and teamfights: " + (Math.Abs(r) < 1 ? "about even" : r > 0 ? "they win it, " + Logic.Signed1(r) : "you win it, " + Logic.Signed1(r)) + (n > 0 ? ", from " + n.ToString("N0", CultureInfo.InvariantCulture) + " players" : "") + " (counterwatch.gg).";
        }
    }

    public partial class MainWindow
    {
        void Threat303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, got, want) => { if (Convert.ToString(got, CultureInfo.InvariantCulture) != Convert.ToString(want, CultureInfo.InvariantCulture)) throw new Exception(n + ": got " + got + ", want " + want); };
            Func<string, Hero> by = n => heroes.First(h => h.Name == n);
            step("block D threats: kit against kit, never an ult, never a hero who loses the matchup", () =>
            {
                foreach (var me in heroes)
                {
                    var top = Threat303.Top(me, heroes, 4); if (me.Stopped.Count > 1 && me.Sub != "" && top.Count == 0) throw new Exception("no threat for " + me.Name);
                    foreach (var x in top) { if (x.Value.Ability != "" && !Threat303.Always(x.Key, x.Value.Ability)) throw new Exception(me.Name + ": " + x.Value.Ability + " of " + x.Key.Name + " is an ult"); if (Logic.Rating(x.Key, me) < Threat303.Lost) throw new Exception(me.Name + " beats " + x.Key.Name); if (x.Value.Text == "") throw new Exception("no reason: " + me.Name); }
                }
                Func<string, string, string> why = (t, me) => string.Join(" | ", Threat303.Of(by(t), by(me)).Select(x => x.Text));
                if (!why("Black Widow", "Iron Man").Contains("catches you in the air")) throw new Exception("flyer: " + why("Black Widow", "Iron Man")); foreach (var n in new[] { "Squirrel Girl", "Invisible Woman" }) if (why(n, "Iron Man").Contains("ground")) throw new Exception(n + " grounds nobody in the official text: " + why(n, "Iron Man")); if (!why("Winter Soldier", "Iron Man").Contains("ground")) throw new Exception("grounding: " + why("Winter Soldier", "Iron Man")); if (!why("Emma Frost", "Black Cat").Contains("stops your dive")) throw new Exception("dive: " + why("Emma Frost", "Black Cat"));
                eq("a healer", why("Black Panther", "Rocket Raccoon").Contains("dives you"), true); eq("a brawler", why("Human Torch", "Blade").Contains("in the air"), true); eq("a tank", why("Wolverine", "Groot").Contains("melts tanks"), true);
                eq("an ult", Threat303.Always(by("Spider-Man"), "Spectacular Spin"), false); eq("a team-up", Threat303.Always(by("Spider-Man"), "Team-up ability"), false); eq("an ability", Threat303.Always(by("Spider-Man"), "Get Over Here!"), true);
            });
            step("block D threats: the page names no ult among the biggest threats or the counters", () =>
            {
                string keep = meId; try
                {
                    foreach (var n in new[] { "Iron Man", "Spider-Man", "Groot", "Luna Snow", "Blade" })
                    {
                        meId = by(n).Id; var l = new List<string>(); Action<DependencyObject> walk = null; walk = x => { var t = x as TextBlock; if (t != null && t.Text != null) l.Add(t.Text); foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(c); }; walk(ThreatsPage());
                        if (!l.Any(x => x.StartsWith("BIGGEST THREATS"))) throw new Exception("no threats for " + n); var bad = l.FirstOrDefault(x => x.StartsWith("Stops you with") && (x.Contains(" ult ") || x.Contains("(ult)"))); if (bad != null) throw new Exception(n + ": " + bad);
                    }
                }
                finally { meId = keep; }
            });
        }
    }
}
