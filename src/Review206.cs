// Timestream 2.0.6: FULL REVIEW, one game taken apart (user GO 2026-12-22, docs/ANALYSIS_PARITY_SPEC.md).
// Timestream's own record of a game: what happened, when, with which heroes. Any source can fill it; today the browser helper does,
// from the match page the user opened themselves. The screens below read only this record, so a source can go away without breaking them.
// Kept: your own line, and heroes by id with their side. Never kept: another player's name, id or stat line, or the source's own sentences.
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
    public static class Review206
    {
        public const int Version = 1;
        static object D(double v, int p) { return double.IsNaN(v) || Math.Abs(v) > 1e9 ? null : (object)Math.Round(v, p); }
        static string Hero4(object hero) { string s = hero is IDictionary<string, object> ? J.S(hero, "id") : Convert.ToString(hero, CultureInfo.InvariantCulture); return s != null && s.Length >= 4 && s.Substring(0, 4).All(char.IsDigit) ? s.Substring(0, 4) : ""; }
        internal static string NameKey(string n) { return new string((n ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static string Clean(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }

        // a match page's data -> our record; null + why when it isn't a finished review with you in it
        internal static Dictionary<string, object> FromMatchPage(object root, string uid, out string why)
        {
            why = null; var an = J.G(root, "analysis") as Dictionary<string, object>;
            if (an == null) { why = "this match has no review yet"; return null; }
            var pl = J.A(an, "players").Where(p => p is Dictionary<string, object>).ToList();
            var me = string.IsNullOrEmpty(uid) ? null : pl.FirstOrDefault(p => J.S(p, "uid") == uid);
            if (me == null) { why = "you're not in this match"; return null; }
            double mi = J.N(me, "index"), camp = J.N(me, "camp"), dur = J.N(an, "duration"); if (double.IsNaN(mi) || (camp != 0 && camp != 1)) { why = "this match's data isn't in a form Timestream knows"; return null; }
            int us = (int)camp, them = 1 - us;
            var by = new Dictionary<double, object>(); foreach (var p in pl) { double i = J.N(p, "index"); if (!double.IsNaN(i)) by[i] = p; }
            Func<double, string> heroOf = i => { object p; return !double.IsNaN(i) && by.TryGetValue(i, out p) ? Hero4(J.G(p, "hero")) : ""; };
            // players swap heroes: the one they were on at that second
            Func<double, double, string> heroAt = (i, t) => { object p; if (double.IsNaN(i) || !by.TryGetValue(i, out p)) return ""; string best = heroOf(i); double at0 = -1; foreach (var x in J.A(p, "heroes")) { double at = J.N(x, "t"); if (double.IsNaN(at)) at = 0; string hx = Hero4(J.G(x, "hero")); if (hx != "" && at <= t && at >= at0) { best = hx; at0 = at; } } return best; };
            Func<double, int> sideOf = i => { object p; return !double.IsNaN(i) && by.TryGetValue(i, out p) ? (J.N(p, "camp") == camp ? 1 : 0) : -1; };
            var abil = J.G(an, "abilities");
            Func<string, string> abName = a => Clean(J.S(J.G(abil, a), "name"), 60); Func<string, string> abKey = a => Clean(J.S(J.G(abil, a), "keyLabel"), 12);
            Func<object, string, object> pair = (o, k) => { var a = J.A(o, k); return a.Length == 2 ? new object[] { Val(a[us]), Val(a[them]) } : null; };
            var game = J.G(me, "game"); string hero = Hero4(J.G(me, "hero"));
            var r = new Dictionary<string, object> { { "v", Version }, { "src", "match page" }, { "hero", hero }, { "role", Clean(J.S(me, "role"), 20) }, { "job", Clean(J.S(me, "job"), 30) }, { "out", Clean(J.S(me, "result"), 10) }, { "sc", pair(an, "score") }, { "end", D(J.N(an, "replayEnd"), 1) } };

            // your line, place and share
            var hs = J.A(game, "heroes"); var hm = hs.OrderByDescending(x => J.N(x, "seconds")).FirstOrDefault();
            double secs = hs.Select(x => J.N(x, "seconds")).Where(x => !double.IsNaN(x)).Sum(); if (secs <= 0) secs = J.A(me, "abilityUse").Select(x => J.N(x, "seconds")).Where(x => !double.IsNaN(x)).Sum();
            r["secs"] = D(secs, 0);
            r["me"] = new Dictionary<string, object> { { "k", D(J.N(game, "kills"), 0) }, { "d", D(J.N(game, "deaths"), 0) }, { "a", D(J.N(game, "assists"), 0) }, { "fh", D(J.N(game, "finalHits"), 0) }, { "dmg", D(J.N(game, "damage"), 0) },
                { "tk", D(J.N(game, "damageTaken"), 0) }, { "heal", D(J.N(game, "healing"), 0) }, { "hr", D(J.N(J.G(me, "healingReceived"), "total"), 0) }, { "acc", D(J.N(hm, "accuracy"), 4) }, { "sw", D(J.N(hm, "mainAttackUses"), 0) }, { "hit", D(J.N(hm, "enemyHits"), 0) }, { "hk", D(J.N(game, "headKills"), 0) }, { "solo", D(J.N(game, "soloKills"), 0) }, { "packs", D(J.N(game, "healthPacks"), 0) } };
            var team = pl.Where(p => J.N(p, "camp") == camp).ToList(); var share = new List<object>();
            foreach (var st in new[] { "assists", "finalHits", "damage", "healing", "damageTaken", "deaths" })
            {
                double mine = J.N(game, st), sum = team.Select(p => J.N(J.G(p, "game"), st)).Where(x => !double.IsNaN(x)).Sum(); if (double.IsNaN(mine) || sum <= 0) continue;
                if (st == "healing" && mine <= 0) continue;
                share.Add(new Dictionary<string, object> { { "k", st }, { "p", D(mine / sum, 4) }, { "v", D(mine, 0) }, { "n", 1 + team.Count(p => J.N(J.G(p, "game"), st) > mine) }, { "tie", team.Count(p => J.N(J.G(p, "game"), st) == mine) > 1 }, { "lo", team.All(p => ReferenceEquals(p, me) || J.N(J.G(p, "game"), st) > mine) }, { "of", team.Count } });
            }
            r["share"] = share.ToArray();
            Func<object, double> lastScore = p => { var a = J.A(p, "mvpScore"); if (a.Length == 0) return double.NaN; var l = J.Arr(a[a.Length - 1]); return Raw(l.Length > 0 ? l[l.Length - 1] : a[a.Length - 1]); };
            double ms = lastScore(me); if (!double.IsNaN(ms)) { r["place"] = 1 + pl.Count(p => lastScore(p) > ms); r["placeOf"] = pl.Count; }

            // area scores
            var rated = J.G(J.G(me, "rated"), "areas"); var ar = new Dictionary<string, object>();
            foreach (var k in new[] { "aim", "priority", "impact", "ultimates", "utility", "positioning", "survival" }) { double x = J.N(J.G(rated, k), "rating"); if (!double.IsNaN(x)) ar[k] = D(x, 1); }
            r["areas"] = ar; r["score"] = D(J.N(J.G(J.G(me, "impact"), "rating"), "rating"), 2);

            // rounds
            r["rounds"] = J.A(an, "rounds").Take(10).Select(x => { double w = J.N(x, "winnerCamp"), e = J.N(x, "decidedAt"), f = J.N(x, "fightAt"); return (object)new Dictionary<string, object> { { "s", D(double.IsNaN(f) ? J.N(x, "start") : f, 1) }, { "e", D(double.IsNaN(e) ? J.N(x, "end") : e, 1) }, { "w", double.IsNaN(w) ? null : (object)(w == camp ? 1 : 0) }, { "map", Clean(J.S(J.G(J.G(root, "maps"), J.S(x, "mapId")), "name"), 60) } }; }).ToArray();

            // some games carry no respawn time: it is 10 s (every one seen, 2026-12-22)
            // your deaths (why = a short cause id) and every death's cause, for the findings
            Func<object, double, string> causeAt = (p, t) => { foreach (var x in J.A(p, "deaths")) if (Math.Abs(J.N(x, "t") - t) < 0.6) return Clean(J.S(J.G(x, "cause"), "id"), 30); return ""; };
            r["deaths"] = J.A(me, "deaths").Take(100).Select(x => (object)new Dictionary<string, object> { { "t", D(J.N(x, "t"), 1) }, { "b", D(double.IsNaN(J.N(x, "back")) ? J.N(x, "t") + 10 : J.N(x, "back"), 1) }, { "h", heroAt(J.N(x, "killer"), J.N(x, "t")) }, { "c", Clean(J.S(J.G(x, "cause"), "id"), 30) }, { "bad", J.S(J.G(x, "cause"), "kind") == "mistake" ? 1 : 0 } }).ToArray();

            // fights
            var fights = new List<object>(); var finds = new List<object>(); var seen = new HashSet<string>(); var kills = new List<object>();
            var fhBy = new Dictionary<string, int>(); var vsK = new Dictionary<double, int>(); var vsD = new Dictionary<double, int>(); var ultUses = new List<object>();
            Action<object, double> addFind = (x, fi) =>
            {
                string rule = Clean(J.S(x, "rule"), 40); double t = J.N(x, "t"), p = J.N(x, "player"), c = J.N(x, "camp"), f = J.N(x, "fight"); if (rule == "" || finds.Count >= 300) return;
                if (!seen.Add(rule + "|" + J.S(x, "t") + "|" + J.S(x, "player") + "|" + J.S(x, "camp"))) return;
                var o = new Dictionary<string, object> { { "t", D(t, 1) }, { "r", rule }, { "g", J.S(x, "tone") == "good" ? 1 : J.S(x, "tone") == "review" ? -1 : 0 }, { "f", D(double.IsNaN(f) ? fi : f, 0) }, { "s", double.IsNaN(c) ? -1 : c == camp ? 1 : 0 } };
                if (!double.IsNaN(p)) { o["h"] = heroAt(p, t); if (p == mi) o["me"] = 1; object po; if (rule.StartsWith("death.") && by.TryGetValue(p, out po)) { string cz = causeAt(po, t); if (cz != "") o["c"] = cz; } }
                var ot = J.A(x, "others").Take(6).Select(Raw).Where(i => !double.IsNaN(i) && heroOf(i) != "").ToList(); if (ot.Count > 0) { o["o"] = ot.Select(i => (object)heroAt(i, t)).ToArray(); if (ot.Contains(mi)) o["om"] = 1; }
                finds.Add(o);
            };
            foreach (var x in J.A(an, "moments")) addFind(x, -1);
            foreach (var x in J.A(me, "moments")) addFind(x, -1);
            int n = 0;
            foreach (var f in J.A(an, "fights").Where(x => x is Dictionary<string, object>).Take(60))
            {
                var su = J.G(f, "summary"); double w = J.N(f, "winner"); var kl = new List<object>(); int ku = 0, kt = 0;
                foreach (var k in J.A(f, "kills").Take(80))
                {
                    double a = J.N(k, "killer"), v = J.N(k, "victim"), t = J.N(k, "t"); int vs = sideOf(v); if (double.IsNaN(t) || vs < 0) continue;
                    if (vs == 1) kt++; else ku++;
                    string ab = J.S(k, "ability");
                    kl.Add(new Dictionary<string, object> { { "t", D(t, 1) }, { "k", heroAt(a, t) }, { "v", heroAt(v, t) }, { "s", vs == 1 ? 0 : 1 }, { "me", a == mi && v != mi ? 1 : v == mi ? -1 : 0 }, { "ab", abName(ab) } });
                    if (a == mi && v != mi) { kills.Add(new Dictionary<string, object> { { "t", D(t, 1) }, { "h", heroAt(v, t) }, { "ab", abName(ab) } }); string ak = AbKey(ab, abName(ab)); int q; fhBy.TryGetValue(ak, out q); fhBy[ak] = q + 1; vsK.TryGetValue(v, out q); vsK[v] = q + 1; }
                    if (v == mi && a != mi) { int q; vsD.TryGetValue(a, out q); vsD[a] = q + 1; }
                }
                var ul = J.G(su, "ults"); foreach (var x in J.A(ul, "uses")) if (J.N(x, "player") == mi) ultUses.Add(x);
                string[] style = { "", "" }; foreach (var x in J.A(su, "style")) { double c = J.N(x, "camp"); if (c == camp) style[0] = Clean(J.S(x, "label"), 30); else if (c == 1 - camp) style[1] = Clean(J.S(x, "label"), 30); }
                fights.Add(new Dictionary<string, object> { { "n", n + 1 }, { "r", D(J.N(f, "round"), 0) }, { "s", D(J.N(f, "start"), 1) }, { "e", D(J.N(f, "end"), 1) }, { "w", double.IsNaN(w) ? null : (object)(w == camp ? 1 : 0) }, { "k", new object[] { ku, kt } },
                    { "d", pair(su, "damage") }, { "hb", pair(su, "healedBack") }, { "u", pair(ul, "used") }, { "un", pair(ul, "nothing") }, { "st", style }, { "kl", kl.ToArray() },
                    { "al", J.A(su, "advantage").Take(60).Select(x => { var c = J.A(x, "counts"); return c.Length == 2 ? (object)new object[] { D(J.N(x, "from"), 1), D(J.N(x, "to"), 1), Val(c[us]), Val(c[them]) } : null; }).Where(x => x != null).ToArray() } });   // players alive, yours and theirs
                foreach (var x in J.A(f, "findings")) addFind(x, n);
                n++;
            }
            foreach (var x in J.A(an, "matchFindings")) addFind(x, -1);
            r["fights"] = fights.ToArray(); r["finds"] = finds.ToArray(); r["kills"] = kills.ToArray();

            // your ults: own kills counted while it ran, team kills as the source gives them
            r["ults"] = J.A(me, "ults").Take(60).Select(x =>
            {
                double t = J.N(x, "t"), end = ultUses.Where(q => Math.Abs(J.N(q, "t") - t) < 0.6).Select(q => J.N(q, "end")).FirstOrDefault(q => q > t); if (end <= 0) end = t + 8; double fi = J.N(x, "fight");
                object fo = fi >= 0 && fi < fights.Count ? fights[(int)fi] : null;
                return (object)new Dictionary<string, object> { { "t", D(t, 1) }, { "k", kills.Count(k => J.N(k, "t") >= t && J.N(k, "t") <= end) }, { "tk", D(J.N(x, "kills"), 0) }, { "d", D(J.N(x, "damage"), 0) }, { "heal", D(J.N(x, "healing"), 0) }, { "sv", D(J.N(x, "saved"), 0) }, { "hit", D(J.N(x, "enemiesHit"), 0) }, { "ah", D(J.N(x, "alliesHealed"), 0) }, { "no", J.N(x, "nothing") == 1 ? 1 : 0 }, { "f", D(fi, 0) }, { "w", J.G(fo, "w") } };
            }).ToArray();
            r["charge"] = J.A(me, "ultCharge").Take(2000).Select(J.Arr).Where(x => x.Length == 2 && !double.IsNaN(Raw(x[0])) && !double.IsNaN(Raw(x[1]))).Select(x => (object)new object[] { D(Raw(x[0]), 1), D(Raw(x[1]), 0) }).ToArray();

            // abilities: uses, hits, damage, final hits; two ids with one name are one ability
            var abs = new Dictionary<string, Dictionary<string, object>>();
            Func<string, Dictionary<string, object>> ab1 = a => { string k = AbKey(a, abName(a)); Dictionary<string, object> o; if (!abs.TryGetValue(k, out o)) abs[k] = o = new Dictionary<string, object> { { "n", abName(a) }, { "k", abKey(a) }, { "id", a } }; return o; };
            Action<Dictionary<string, object>, string, double> plus = (o, k, v) => { if (!double.IsNaN(v)) o[k] = (double.IsNaN(J.N(o, k)) ? 0 : J.N(o, k)) + v; };
            foreach (var h in J.A(me, "abilityUse")) foreach (var x in J.A(h, "abilities")) { var o = ab1(J.S(x, "ability")); plus(o, "u", J.N(x, "uses")); plus(o, "h", J.N(x, "hits")); if (J.S(o, "kind") != "swings") o["kind"] = Clean(J.S(x, "kind"), 12); }
            var dealt = J.A(me, "damageTo"); foreach (var x in dealt) plus(ab1(J.S(x, "ability")), "d", J.N(x, "damage"));
            foreach (var kv in abs) { int q; if (fhBy.TryGetValue(kv.Key, out q)) kv.Value["fh"] = q; }
            r["ab"] = abs.Values.Cast<object>().ToArray();

            // each enemy hero: damage both ways, kills both ways
            Func<IEnumerable<object>, object[]> list = src => src.GroupBy(x => AbKey(J.S(x, "ability"), abName(J.S(x, "ability")))).Select(g => { string a = J.S(g.First(), "ability"); return new { N = abName(a), K = abKey(a), V = g.Select(x => J.N(x, "damage")).Where(x => !double.IsNaN(x)).Sum() }; }).Where(x => x.V > 0).OrderByDescending(x => x.V).Take(12).Select(x => (object)new object[] { x.N, x.K, D(x.V, 0) }).ToArray();
            var vsl = new List<object>();
            foreach (var p in pl.Where(p => J.N(p, "camp") == 1 - camp))
            {
                double i = J.N(p, "index"); var a = list(dealt.Where(x => J.N(x, "player") == i)); var b = list(J.A(p, "damageTo").Where(x => J.N(x, "player") == mi)); int k, x2; vsK.TryGetValue(i, out k); vsD.TryGetValue(i, out x2);
                double ds = a.Sum(x => Raw(((object[])x)[2])), ts = b.Sum(x => Raw(((object[])x)[2])); if (ds + ts <= 0 && k + x2 == 0) continue;
                vsl.Add(new Dictionary<string, object> { { "h", heroOf(i) }, { "d", D(ds, 0) }, { "t", D(ts, 0) }, { "k", k }, { "x", x2 }, { "da", a }, { "ta", b } });
            }
            r["vs"] = vsl.OrderByDescending(x => J.N(x, "t") + J.N(x, "d")).ToArray();

            // healing between you and each teammate, by hero; your healing and blocked damage by ability
            Func<object, object[]> named = src => J.Arr(src).Select(J.Arr).Where(x => x.Length == 2 && Raw(x[1]) > 0).GroupBy(x => AbKey(Convert.ToString(x[0], CultureInfo.InvariantCulture), abName(Convert.ToString(x[0], CultureInfo.InvariantCulture)))).Select(g => { string a = Convert.ToString(g.First()[0], CultureInfo.InvariantCulture); return new { N = abName(a), K = abKey(a), V = g.Sum(x => Raw(x[1])) }; }).OrderByDescending(x => x.V).Take(12).Select(x => (object)new object[] { x.N, x.K, D(x.V, 0) }).ToArray();
            Func<object, double, object> fromBy = (p, i) => J.G(J.G(J.G(p, "healingReceived"), "fromAbilities"), i.ToString(CultureInfo.InvariantCulture));
            Func<object, double, double> fromSum = (p, i) => J.A(J.G(p, "healingReceived"), "from").Select(J.Arr).Where(x => x.Length == 2 && Raw(x[0]) == i && Raw(x[1]) > 0).Sum(x => Raw(x[1]));
            var mates = new List<object>();
            foreach (var p in team) { double i = J.N(p, "index"); if (double.IsNaN(i) || i == mi) continue; double g = fromSum(p, mi), rc = fromSum(me, i); if (g + rc > 0) mates.Add(new Dictionary<string, object> { { "h", heroOf(i) }, { "g", D(g, 0) }, { "r", D(rc, 0) }, { "ga", named(fromBy(p, mi)) }, { "ra", named(fromBy(me, i)) } }); }
            r["mates"] = mates.OrderByDescending(x => J.N(x, "g") + J.N(x, "r")).ToArray(); r["self"] = D(fromSum(me, mi), 0);
            r["hab"] = named(team.SelectMany(p => J.Arr(fromBy(p, mi))).ToArray());
            r["blk"] = named(J.A(me, "blocked").Select(x => (object)new object[] { J.S(x, "ability"), J.N(x, "amount") }).ToArray());
            r["boost"] = J.A(me, "allyEffects").Where(x => J.N(x, "seconds") > 0 && abName(J.S(x, "ability")) != "").GroupBy(x => abName(J.S(x, "ability"))).Select(g => (object)new object[] { g.Key, D(g.Sum(x => J.N(x, "seconds")), 0), g.Select(x => J.S(x, "player")).Distinct().Count() }).Take(6).ToArray();

            // everyone in the game, by side: heroes played with the seconds on each, Impact and place (user 2026-12-22). No names, no stat lines.
            r["all"] = pl.Take(24).Select(p =>
            {
                double s = lastScore(p); var hl = J.A(J.G(p, "game"), "heroes").Select(x => new { H = Hero4(J.G(x, "hero")), S = J.N(x, "seconds") }).Where(x => x.H != "").GroupBy(x => x.H).Select(g => new { H = g.Key, S = g.Where(x => !double.IsNaN(x.S)).Sum(x => x.S) }).OrderByDescending(x => x.S).Take(12).Select(x => (object)new object[] { x.H, D(x.S, 0) }).ToArray();
                return (object)new Dictionary<string, object> { { "s", J.N(p, "camp") == camp ? 1 : 0 }, { "h", Hero4(J.G(p, "hero")) }, { "hs", hl }, { "i", D(J.N(J.G(J.G(p, "impact"), "rating"), "rating"), 2) }, { "p", double.IsNaN(s) ? null : (object)(1 + pl.Count(q => lastScore(q) > s)) }, { "me", ReferenceEquals(p, me) ? 1 : 0 } };
            }).ToArray();
            return r;
        }
        // the saved line that belongs to a scoreboard row: same side, and the same heroes (players swap, so one shared hero isn't enough)
        internal static object LineOf(object rec, int side, IList<string> heroes)
        {
            if (heroes == null || heroes.Count == 0) return null; object best = null; double top = 0; bool tie = false;
            foreach (var x in J.A(rec, "all"))
            {
                if (J.N(x, "s") != side) continue; var hs = J.A(x, "hs").Select(J.Arr).Where(q => q.Length == 2).Select(q => Convert.ToString(q[0], CultureInfo.InvariantCulture)).ToList(); if (hs.Count == 0) hs.Add(J.S(x, "h"));
                double both = hs.Intersect(heroes).Count(); if (both == 0) continue; double v = both / hs.Union(heroes).Count() + (hs[0] == heroes[0] ? 0.5 : 0); if (v == top) tie = true; else if (v > top) { top = v; best = x; tie = false; }
            }
            return tie ? null : best;
        }
        internal static int KillsInOneLife(object rec) { var d = J.A(rec, "deaths").Select(x => J.N(x, "t")).Where(x => !double.IsNaN(x)).ToList(); return J.A(rec, "kills").Select(x => J.N(x, "t")).Where(x => !double.IsNaN(x)).GroupBy(t => d.Count(x => x < t)).Select(g => g.Count()).DefaultIfEmpty(0).Max(); }
        static string AbKey(string id, string name) { string k = NameKey(name); return k != "" ? k : "#" + id; }
        internal static double Raw(object v) { if (v == null) return double.NaN; try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return double.NaN; } }
        static object Val(object v) { return D(Raw(v), 4); }

        // comparison numbers per hero (how often players use and hit each ability): medians only
        internal static Dictionary<string, object> FromAverages(object root, out string why)
        {
            why = null; var co = J.G(root, "cohorts") as Dictionary<string, object>; if (co == null || co.Count == 0) { why = "no comparison numbers in it"; return null; }
            var o = new Dictionary<string, object>();
            foreach (var c in co.Take(30))
            {
                var ab = new Dictionary<string, object>(); var src = J.G(c.Value, "abilities") as Dictionary<string, object>;
                foreach (var a in src ?? new Dictionary<string, object>()) ab[NameKey(a.Key)] = new object[] { D(J.N(J.G(a.Value, "casts"), "p50"), 2), D(J.N(J.G(a.Value, "hits"), "p50"), 2) };
                o[Clean(c.Key, 40)] = new Dictionary<string, object> { { "n", D(J.N(c.Value, "n"), 0) }, { "acc", D(J.N(J.G(c.Value, "accuracy"), "p50"), 4) }, { "chg", D(J.N(J.G(c.Value, "charge"), "p50"), 1) }, { "held", D(J.N(J.G(c.Value, "held"), "p50"), 1) }, { "ab", ab } };
            }
            return o;
        }

        // ---- worked out from the record
        // seconds you were alive while a round was on, between two times
        internal static double AliveIn(object rec, double from, double to)
        {
            if (!(to > from)) return 0; var dead = J.A(rec, "deaths"); double sum = 0;
            foreach (var x in J.A(rec, "rounds"))
            {
                double s = Math.Max(from, J.N(x, "s")), e = Math.Min(to, J.N(x, "e")); if (!(e > s)) continue; sum += e - s;
                foreach (var d in dead) { double a = Math.Max(s, J.N(d, "t")), b = double.IsNaN(J.N(d, "b")) ? e : Math.Min(e, J.N(d, "b")); if (b > a) sum -= b - a; }
            }
            return Math.Max(0, sum);
        }
        internal class Ult { public double Charge = double.NaN, Held = double.NaN; public int DiedReady; }
        internal static Ult UltTimes(object rec)
        {
            var u = new Ult(); var ch = J.A(rec, "charge").Select(J.Arr).Where(x => x.Length == 2).Select(x => new[] { Raw(x[0]), Raw(x[1]) }).OrderBy(x => x[0]).ToList(); var rd = J.A(rec, "rounds"); if (ch.Count == 0 || rd.Length == 0) return u;
            var used = J.A(rec, "ults").Select(x => J.N(x, "t")).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
            var c1 = new List<double>(); var h1 = new List<double>(); bool after = false; double start = J.N(rd[0], "s"), ready = double.NaN; int ui = 0;
            for (int i = 0; i < ch.Count; i++)
            {
                double t = ch[i][0], p = ch[i][1];
                if (!double.IsNaN(ready) && p < 100) { while (ui < used.Count && used[ui] < ready - 1) ui++; if (ui < used.Count && Math.Abs(used[ui] - t) < 3) { h1.Add(AliveIn(rec, ready, used[ui])); ui++; } ready = double.NaN; start = t; after = true; }
                if (p <= 0 && after && t > start) start = t;   // after an ult: charging starts when it has ended
                if (p >= 100 && double.IsNaN(ready)) { ready = t; c1.Add(AliveIn(rec, start, t)); }
            }
            if (c1.Count > 0) u.Charge = c1.Average(); if (h1.Count > 0) u.Held = h1.Average();
            foreach (var d in J.A(rec, "deaths")) { double t = J.N(d, "t"); var last = ch.LastOrDefault(x => x[0] <= t); if (last != null && last[1] >= 100) u.DiedReady++; }
            return u;
        }
        // the same events the collector and your markers give, for COACH'S READ and the headline (Pass206.cs)
        internal static List<FightEvent206> Events(object rec)
        {
            var o = new List<FightEvent206>();
            foreach (var x in J.A(rec, "kills")) o.Add(new FightEvent206 { At = J.N(x, "t"), Type = "kill", Hero = J.S(x, "h") });
            foreach (var x in J.A(rec, "deaths")) o.Add(new FightEvent206 { At = J.N(x, "t"), Type = "death", Hero = J.S(x, "h") });
            foreach (var x in J.A(rec, "ults")) o.Add(new FightEvent206 { At = J.N(x, "t"), Type = "ult", Paid = J.N(x, "no") == 1 ? 0 : 1, Team = J.N(x, "tk") });
            foreach (var x in J.A(rec, "fights")) if (!double.IsNaN(J.N(x, "w")) && J.N(x, "e") >= J.N(x, "s")) o.Add(new FightEvent206 { At = J.N(x, "s"), End = J.N(x, "e"), Type = "fight", Win = J.N(x, "w") == 1 });
            bool full = false; foreach (var c in J.A(rec, "charge").Select(J.Arr).Where(c => c.Length == 2)) { bool f = Raw(c[1]) >= 100; if (f && !full) o.Add(new FightEvent206 { At = Raw(c[0]), Type = "ready" }); full = f; }
            foreach (var e in o) { e.At = Math.Floor(e.At); if (!double.IsNaN(e.End)) e.End = Math.Ceiling(e.End); }   // whole seconds, as every tab shows them
            return o.Where(e => !double.IsNaN(e.At)).ToList();
        }
        internal static double LongestLife(object rec)
        {
            double best = double.NaN; var dead = J.A(rec, "deaths").OrderBy(x => J.N(x, "t")).ToList();
            foreach (var x in J.A(rec, "rounds"))
            {
                double from = J.N(x, "s"), end = J.N(x, "e"); if (double.IsNaN(from) || double.IsNaN(end)) continue;
                foreach (var d in dead) { double t = J.N(d, "t"), b = J.N(d, "b"); if (t < from || t > end) continue; if (double.IsNaN(best) || t - from > best) best = t - from; from = double.IsNaN(b) ? end : b; }
                if (end - from > 0 && (double.IsNaN(best) || end - from > best)) best = end - from;
            }
            return best;
        }

        // ---- our own words for each kind of finding: {title when it's about a hero or team, what to do}
        internal static readonly Dictionary<string, string[]> Causes = new Dictionary<string, string[]> {
            { "doveAlone", new[] { "went in with nobody following", "Go in when a teammate can hit the same target." } },
            { "alone", new[] { "no teammate close by", "Stay a short walk from a teammate, and move to them before you fight." } },
            { "caughtOut", new[] { "away from the team, then caught", "Hold an escape while you're away from your team." } },
            { "noHealerSight", new[] { "out of your healers' sight", "Fight where a healer can see you." } },
            { "healersDown", new[] { "the healers were already down", "With both healers dead, back up and wait for them." } },
            { "outgunned", new[] { "fought more enemies than you had teammates", "Count both sides first; leave when you're a player down." } },
            { "stayed", new[] { "stayed after the fight was lost", "When you're two players down, leave and regroup." } },
            { "chased", new[] { "chased too far", "Let a low target go once they reach their team." } },
            { "theirEngage", new[] { "the enemy started it on them", "Keep a dodge or a shield ready for the first engage." } },
            { "displaced", new[] { "moved or caught by an enemy ability", "Watch that ability's cooldown before you step up." } },
            { "focused", new[] { "several enemies shot them at once", "Break line of sight as soon as a second enemy turns to you." } },
            { "frontPressure", new[] { "too far ahead of the tank", "Stay level with your tank until they move up." } },
            { "tooFarAhead", new[] { "too far ahead of the team", "Stay a short walk from a teammate." } },
            { "lockedLane", new[] { "stood where many enemies could shoot", "Peek from cover, where only one or two can see you." } },
            { "intoUlt", new[] { "went back into an enemy ult", "Back off until it ends." } },
            { "teamRetreat", new[] { "kept fighting while the team backed up", "When two teammates back up, go with them." } },
            { "reengagedLow", new[] { "went back in at low health", "Get healed first, then go back in." } },
            { "rotatingAlone", new[] { "walked alone between fights", "Move with the group." } },
            { "unclear", new[] { "no clear mistake", "" } } };
        internal static readonly Dictionary<string, string[]> Rules = new Dictionary<string, string[]> {
            { "death.opening", new[] { "{S} died first", "" } }, { "death.decision", new[] { "{S}: a death that could be avoided", "" } }, { "death.nothing", new[] { "{S} died for nothing", "" } },
            { "pos.anchorLeft", new[] { "{S} pushed on and left the healers open", "Turn back when an enemy gets behind you onto your healers." } },
            { "play.displacement", new[] { "{S} caught {O}", "Follow a catch at once: everyone on that target." } }, { "play.supportPressure", new[] { "{S} put {O} under pressure at once", "Do it again: two healers in trouble can't save each other." } },
            { "flank.stopped", new[] { "{S} stopped a flank by {A}", "" } }, { "support.peeled", new[] { "{S} helped {A} against {B}", "" } }, { "support.peelTried", new[] { "{S} tried to help {A} against {B}", "" } }, { "support.pattyCake", new[] { "{S} kept {A} alive under fire", "" } },
            { "ult.swung", new[] { "{S}'s ult turned the fight", "Use it at that point again." } }, { "ult.outnumbered", new[] { "{S} used an ult while outnumbered", "Hold it until the numbers are even, or until the enemy commits." } },
            { "ult.economy", new[] { "{S} used the first ult of the fight", "" } }, { "pick.unconverted", new[] { "{S} was a player up and got no kill", "After a pick, push together straight away." } },
            { "shape.diveStaggered", new[] { "{S} went in one at a time", "Call the dive, and go together." } }, { "team.staggered", new[] { "{S}: some stayed in a lost fight", "Leave together, come back together." } },
            { "team.reset", new[] { "{S} regrouped after the last fight", "Wait for the group before the next fight." } }, { "team.stacked", new[] { "{S}: one ult hit several players standing together", "Spread out when their ult is ready." } },
            { "team.turn", new[] { "{S} started a push", "" } }, { "team.tempo", new[] { "{S} moved first", "" } }, { "fight.ledger", new[] { "{S} won it and spent few ults", "" } }, { "fight.ledger|review", new[] { "{S} spent ults and lost the fight", "Once a fight is lost, keep the rest for the next one." } }, { "player.threat", new[] { "{O} kept killing {S}", "Plan for that enemy before every fight." } },
            { "death.decision|info", new[] { "{S} died", "" } }, { "death.traded", new[] { "{S} died, but the team got a kill for it", "" } }, { "death.escapeReady", new[] { "{S} died with an escape ready", "Use it at half health, not at the end." } }, { "death.overextended", new[] { "{S} died far ahead of the team", "Stay a short walk from a teammate." } },
            { "save", new[] { "{S} saved {O} at low health", "" } }, { "save.revive", new[] { "{S} brought a teammate back", "" } }, { "kit.missedRevive", new[] { "{S} had a revive ready when {A} died", "Look for the fallen teammate before you shoot." } },
            { "support.ahead", new[] { "{S} healed from ahead of the whole team", "Heal from behind your tank." } }, { "support.neglect", new[] { "{S} could have healed {A}", "Check low teammates before you shoot." } }, { "support.letDie", new[] { "{S} didn't heal {A} in time", "Check low teammates before you shoot." } },
            { "support.alone", new[] { "{S} didn't help {A} against {B}", "When your healer is dived, turn around and hit the diver." } }, { "support.noPeel", new[] { "{S} didn't help {A} against {B}", "When your healer is dived, turn around and hit the diver." } }, { "peel.none", new[] { "{S} didn't help {A} against {B}", "When your healer is dived, turn around and hit the diver." } },
            { "team.stalled", new[] { "{S} kept hitting targets that were healed right back", "Switch to a healer, or to whoever nobody is healing." } }, { "team.stalled|good", new[] { "{S} hit a healer and broke the stall", "" } },
            { "team.intoUlt", new[] { "{S} fought into {A}'s ult", "Back off until it ends." } }, { "team.flankTiming", new[] { "{S} started before the team was there", "Count down and go in together." } }, { "dive.diedAlone", new[] { "{S} dived alone and died", "Go in when a teammate can hit the same target." } },
            { "tempo.foughtWhileRespawning", new[] { "{S} fought while the team was still coming back", "Wait for the group before you fight." } }, { "tempo.playerStagger", new[] { "{S} died late, after the fight was lost", "Leave as soon as it's lost, so everyone comes back together." } },
            { "pos.lockedLane", new[] { "{S} stood where many enemies could shoot", "Peek from cover, where only one or two can see you." } }, { "risk.supportCut", new[] { "{S} stood open to several enemies with no healer in sight", "Step back behind cover until a healer can see you." } }, { "risk.deadLane", new[] { "{S} walked into an open lane", "Wait until a teammate covers it." } },
            { "shape.drifted", new[] { "{S} drifted away from the team", "Stay a short walk from a teammate." } }, { "shape.cutOff", new[] { "{S} got cut off away from the team", "Keep a way back to your team." } }, { "shape.collapsed", new[] { "{S} attacked from one side only", "Send one player to a second angle." } },
            { "ult.swung|info", new[] { "{S}'s ult ran when the fight turned", "" } }, { "ult.combo", new[] { "{S} combined ults with {A}", "Call the two ults together again." } }, { "ult.wasted", new[] { "{S}'s ult got no kill", "Use it when two enemies are close together or can't get away." } }, { "ult.held", new[] { "{S} kept an ult through a lost fight", "Use it early, while the fight can still be won." } },
            { "ult.forced", new[] { "{S}'s ult made the other side spend an answer", "" } }, { "ult.forced|info", new[] { "{S}'s ult was traded for {A}'s", "" } }, { "ult.doubled", new[] { "{S} used an ult while a teammate's was already running", "Keep one for the next fight." } }, { "ult.exchange", new[] { "{S}'s ult was outlasted by {A}'s", "Use yours second when you can." } }, { "ult.interrupted", new[] { "{S} used an ult at low health and died first", "Use it before you're low, or from cover." } },
            { "play.interrupt", new[] { "{S} stopped {A}'s ult", "" } }, { "play.whiffed", new[] { "{S} made {A}'s ult miss", "" } }, { "objective.touched", new[] { "{S} touched the objective in time", "" } }, { "objective.uncontested", new[] { "{S} let the objective move with nobody on it", "Send the closest player to touch it." } } };
        // a kind we have no words for yet: its id as plain words, never the source's sentence
        internal static string Plain(string rule) { var o = new System.Text.StringBuilder(); foreach (char c in (rule ?? "").Substring((rule ?? "").IndexOf('.') + 1)) { if (char.IsUpper(c)) o.Append(' '); o.Append(char.ToLowerInvariant(c)); } string s = o.ToString().Trim(); return s == "" ? "Something happened" : char.ToUpperInvariant(s[0]) + s.Substring(1); }
        internal static string ToYou(string cause) { return cause.Replace("shot them", "shot you").Replace("on them", "on you"); }
        internal static string[] Say(object f, Func<string, string> heroName)
        {
            bool me = J.N(f, "me") == 1; double side = J.N(f, "s"); string h = J.S(f, "h"), rule = J.S(f, "r");
            string s = me ? "You" : h != "" ? (side == 1 ? "Your " : "Enemy ") + heroName(h) : side == 1 ? "Your team" : side == 0 ? "The enemy" : "Both teams";
            var os = J.SL(f, "o").Distinct().Take(3).Select(heroName).ToList(); string o = os.Count == 0 ? "someone" : os.Count == 1 ? os[0] : string.Join(", ", os.Take(os.Count - 1)) + " and " + os[os.Count - 1];
            string[] w; double tone = J.N(f, "g"); if (!Rules.TryGetValue(rule + (tone > 0 ? "|good" : tone < 0 ? "|review" : "|info"), out w) && !Rules.TryGetValue(rule, out w)) w = new[] { "{S}: " + Plain(rule).ToLowerInvariant(), "" };
            if (rule == "team.reset" && J.N(f, "g") < 0) w = new[] { "{S} came back spread out", "Wait for the group before the next fight." };
            if (rule == "play.displacement" && !(J.N(f, "g") > 0)) w = new[] { "{S} caught {O}, but nobody followed", w[1] };
            var ol = J.SL(f, "o"); string A = ol.Count > 0 ? heroName(ol[0]) : "someone", B = ol.Count > 1 ? heroName(ol[1]) : "a diver";
            string t = w[0].Replace("{A}", A).Replace("{B}", B).Replace("{S}'s", me ? "Your" : "{S}'s").Replace("{S}", w[0].StartsWith("{S}") ? s : char.ToLowerInvariant(s[0]) + s.Substring(1)).Replace("{O}", o), next = w[1], c = J.S(f, "c"); string[] cw;
            if (c != "" && Causes.TryGetValue(c, out cw)) { t += ": " + (me ? ToYou(cw[0]) : cw[0].Replace("your healers'", "the healers'").Replace("than you had", "than they had")); if (me && cw[1] != "") next = cw[1]; }
            return new[] { t, next };
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ saved reviews: data\match-reviews.json, data\ability-averages.json
        string boardTab206 = "overview";
        internal string reviewsTest206; Dictionary<string, object> reviews206; DateTime reviewsAt206; Dictionary<string, object> averages206; DateTime averagesAt206;
        string ReviewsPath206 { get { return Path.Combine(reviewsTest206 ?? Path.Combine(root, "data"), "match-reviews.json"); } }
        string AveragesPath206 { get { return Path.Combine(reviewsTest206 ?? Path.Combine(root, "data"), "ability-averages.json"); } }
        Dictionary<string, object> Fresh206(string path, ref Dictionary<string, object> cache, ref DateTime at) { DateTime w = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; if (cache == null || w != at) { cache = ReadJson(path) ?? new Dictionary<string, object>(); at = w; } return cache; }
        Dictionary<string, object> Reviews206() { return Fresh206(ReviewsPath206, ref reviews206, ref reviewsAt206); }
        Dictionary<string, object> Averages206() { return Fresh206(AveragesPath206, ref averages206, ref averagesAt206); }
        internal object ReviewOf206(string id) { var r = string.IsNullOrEmpty(id) ? null : J.G(Reviews206(), id); return J.N(r, "v") == Review206.Version ? r : null; }
        // UI thread only (one writer). Newest 300 games are kept.
        internal string SaveReview206(string id, Dictionary<string, object> rec)
        {
            var all = new Dictionary<string, object>(Reviews206()); rec["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); all[id] = rec;
            foreach (var k in all.Keys.OrderByDescending(k => J.S(all[k], "at"), StringComparer.Ordinal).Skip(300).ToList()) all.Remove(k);
            if (SelfTest && reviewsTest206 == null) return null;
            try { WriteJsonFile(ReviewsPath206, all, badFiles.Contains(ReviewsPath206), true); } catch (Exception ex) { return "couldn't save it: " + ex.Message; }
            reviews206 = null; heads206.Clear(); return null;
        }
        internal string SaveAverages206(string hero, Dictionary<string, object> rec)
        {
            var all = new Dictionary<string, object>(Averages206()); all[hero] = rec; if (SelfTest && reviewsTest206 == null) return null;
            try { WriteJsonFile(AveragesPath206, all, badFiles.Contains(AveragesPath206)); } catch (Exception ex) { return "couldn't save it: " + ex.Message; }
            averages206 = null; return null;
        }
        // the browser helper, the clipboard copy and the network log file all end here (BrowserBridge.cs BridgeTake); converted before anything touches the disk
        internal string TakeReview206(string kind, string id, string json)
        {
            object v; try { v = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 }.DeserializeObject(json); } catch { return "not JSON"; }
            string why, err = null; Dictionary<string, object> rec;
            try { rec = kind == "averages" ? Review206.FromAverages(v, out why) : Review206.FromMatchPage(v, J.S(cfg, "player_id"), out why); } catch (Exception ex) { HookError("match review", ex); return "this match's data isn't in a form Timestream knows"; }
            if (rec == null) return why;
            Action save = () => { err = kind == "averages" ? SaveAverages206(id, rec) : SaveReview206(id, rec); if (err == null && !SelfTest) { bridgeLast = DateTime.Now; if (kind != "averages") SetStatus("Match review saved ✔"); if (OnMatches206) RenderLive(); } };
            if (Dispatcher.CheckAccess()) save(); else Dispatcher.Invoke(save);
            return err;
        }

        // COACH'S READ, its timeline and the diagnostics: the review's events stand in while you have set no markers of your own
        internal void AddReview206(LocalTimelineRecord rec)
        {
            double hr = J.N(J.G(rec.Review, "me"), "hr"); if (!double.IsNaN(hr) && !rec.Me.ContainsKey("healingReceived")) rec.Me["healingReceived"] = hr;
            if (rec.Review == null || rec.Events.Any(e => e.At >= 0 && (e.Type == "death" || e.Type == "ult" || e.Type == "round"))) return;
            foreach (var d in J.A(rec.Review, "deaths")) { string[] c; double t = J.N(d, "t"); if (double.IsNaN(t)) continue; rec.Events.Add(new TimelineEvent { At = Math.Floor(t), Type = "death", Data = Review206.Causes.TryGetValue(J.S(d, "c"), out c) && c[1] != "" ? Review206.ToYou(c[0]) : "" }); }
            foreach (var e in Review206.Events(rec.Review)) if (e.Type == "ult" || e.Type == "ready") rec.Events.Add(new TimelineEvent { At = e.At, Type = "ult", Data = e.Type == "ult" ? "used" : "ready" });
            foreach (var x in J.A(rec.Review, "rounds").Skip(1)) if (!double.IsNaN(J.N(x, "s"))) rec.Events.Add(new TimelineEvent { At = Math.Floor(J.N(x, "s")), Type = "round" });   // round 1 needs no mark
            rec.Sources.Add("your full review");
        }

        // ------------------------------------------------------------ FULL REVIEW (MATCH BREAKDOWN tab)
        readonly HashSet<string> reviewOpen206 = new HashSet<string>(); int reviewFight206; string reviewSide206 = "both", reviewCmp206 = "top500", reviewFor206 = ""; bool reviewCtx206;
        static string Dur206(double s) { return double.IsNaN(s) ? "—" : CoachsRead.Clock(Math.Round(s)); }   // a length; Clk206 = a moment
        static string Clk206(double s) { return double.IsNaN(s) ? "—" : CoachsRead.Clock(Math.Floor(s)); }
        static string Sg206(double v, string f) { return double.IsNaN(v) ? "—" : (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString(f, CultureInfo.InvariantCulture); }
        static Brush Tone206(double v) { return double.IsNaN(v) || v == 0 ? (Brush)P.Text : v > 0 ? P.Green : P.Orange; }
        // "YOUR DEATHS" -> "Your deaths" (short codes and hero names stay as they are)
        internal static string Sentence(string t) { return t.Length < 4 || t != t.ToUpperInvariant() ? t : t.Substring(0, 1) + t.Substring(1).ToLowerInvariant().Replace(" ai ", " AI "); }
        FrameworkElement Head206T(string t, string sub = "") { var r = U.Row(U.T(Sentence(t), 13.5, P.Text, FontWeights.SemiBold, true)); if (sub != "") { var s = U.T("   " + sub, 11.5, P.Dim); r.Children.Add(s); } r.Margin = new Thickness(0, 14, 0, 5); return r; }
        static Border Tile206(string label, string value, Brush fg, string sub = "")
        {
            var c = U.Col(U.T(Sentence(label), 11, P.Dim2), U.T(value, 15.5, fg, FontWeights.SemiBold, true)); if (sub != "") c.Children.Add(U.T(sub, 11, P.Dim));
            return new Border { Child = c, Background = P.B("#FFFFFF", 0.03), CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 5, 13, 6), Margin = new Thickness(0, 0, 6, 6), MinWidth = 84 };
        }
        static UIElement Cell206(string t, Brush fg, int col, bool right = true, bool bold = false) { var x = U.T(t, 12.5, fg, bold ? FontWeights.SemiBold : FontWeights.Normal); x.TextTrimming = TextTrimming.CharacterEllipsis; x.TextWrapping = TextWrapping.NoWrap; if (right) x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Center; return U.At(x, col); }
        static UIElement CellH206(string t, int col, bool right = true) { var x = U.T(t, 10.5, P.Dim2, FontWeights.Bold); if (right) x.HorizontalAlignment = HorizontalAlignment.Right; return U.At(x, col); }

        FrameworkElement ReviewTab206(string id)
        {
            var s = new StackPanel { Tag = "review:206" }; var r = ReviewOf206(id);
            var own = OwnGame206(id); if (own != null) return OwnTab206(id, own);   // your own collector file first (You206.cs)
            if (r == null)
            {
                s.Children.Add(Line206("No review for this game yet. Games your collector reads get one by themselves. For this one, import its replay file.", 12.5, P.Dim)); s.Children.Add(ReplayButton206()); s.Children.Add(Line206(InboxStatus(), 12, P.Dim2, 6));
                return s;
            }
            if (reviewFor206 != id) { reviewFor206 = id; reviewFight206 = 0; reviewOpen206.Clear(); }
            foreach (var part in J.S(r, "role") == "Strategist"
                ? new Func<string, object, FrameworkElement>[] { RvScores206, RvMine206, RvShare206, RvMates206, RvHeals206, RvUlts206, RvCasts206, RvVs206, RvAbilities206, RvBlocked206, RvLane206, RvFights206, RvMatch206, RvAll206 }
                : new Func<string, object, FrameworkElement>[] { RvScores206, RvMine206, RvShare206, RvVs206, RvAbilities206, RvBlocked206, RvUlts206, RvCasts206, RvMates206, RvHeals206, RvLane206, RvFights206, RvMatch206, RvAll206 })
            { var p = part; var el = Safe("review section", () => p(id, r)); if (el != null) s.Children.Add(el); }
            var foot = U.T("Saved: your own line, and for everyone else only heroes, fight rating and place, no names. Read " + J.S(r, "at") + " from a match page, before Timestream stopped using that site. Kept on this PC.", 11.5, P.Dim2); foot.TextWrapping = TextWrapping.Wrap; foot.Margin = new Thickness(0, 14, 0, 0); s.Children.Add(foot);
            return s;
        }
        static readonly string[][] Areas206 = { new[] { "aim", "Aim" }, new[] { "priority", "TARGET PRIORITY" }, new[] { "impact", "FIGHT CONTRIBUTION" }, new[] { "ultimates", "ULTIMATES" }, new[] { "utility", "ABILITIES" }, new[] { "positioning", "POSITIONING" }, new[] { "survival", "SURVIVAL" } };
        FrameworkElement RvScores206(string id, object r)
        {
            var ar = J.G(r, "areas"); double sc = J.N(r, "score"), pl = J.N(r, "place"); if (Areas206.All(a => double.IsNaN(J.N(ar, a[0]))) && double.IsNaN(sc)) return null;
            var s = new StackPanel(); s.Children.Add(Head206T("HOW YOU PLAYED", "0 = the usual " + (HeroNameOf(J.S(r, "hero"))) + " player")); var w = U.Wrap();
            if (!double.IsNaN(sc)) w.Children.Add(Tile206("FIGHT RATING", Sg206(sc, "0.00"), Tone206(sc), double.IsNaN(pl) ? "" : "#" + pl + " of " + J.S(r, "placeOf") + " in the match"));
            foreach (var a in Areas206) { double v = J.N(ar, a[0]); if (!double.IsNaN(v)) w.Children.Add(Tile206(a[1], Sg206(v, "0.0"), Tone206(v))); }
            s.Children.Add(w); return s;
        }
        CoachFinding Finding206(object f) { var w = Review206.Say(f, HeroNameOf); double g = J.N(f, "g"); return new CoachFinding { Tag = g > 0 ? "GOOD" : g < 0 ? "TO REVIEW" : "NOTE", Text = w[0] + ".", Next = w[1] != "" ? w[1] : g > 0 ? "Keep doing it." : "Watch these seconds in the replay.", At = Math.Floor(J.N(f, "t")), Good = g > 0 }; }
        CoachFinding DeathFinding206(object d)
        {
            string[] c; string cz = J.S(d, "c"); if (!Review206.Causes.TryGetValue(cz, out c)) c = new[] { cz == "" ? "no cause given" : Review206.Plain(cz).ToLowerInvariant(), "" };
            string kh = J.S(d, "h"); return new CoachFinding { Tag = "DEATH", At = Math.Floor(J.N(d, "t")), Text = (kh != "" ? HeroNameOf(kh) + " got you: " : "You died: ") + Review206.ToYou(c[0]) + ".", Next = c[1] != "" ? c[1] : "Watch the seconds before it: the target you chose, or a cooldown spent early.", Good = false };
        }
        FrameworkElement RvMine206(string id, object r)
        {
            var mine = J.A(r, "finds").Where(f => J.N(f, "me") == 1 && !J.S(f, "r").StartsWith("death.")).OrderBy(f => J.N(f, "t")).Select(Finding206).Where(f => !IsWrong206(id, f)).Take(12).ToList();
            var s = new StackPanel(); s.Children.Add(Head206T("ABOUT YOU")); foreach (var f in mine) s.Children.Add(FindingCard206(id, f));
            // your deaths, each with its cause
            foreach (var d in J.A(r, "deaths"))
            {
                var f = DeathFinding206(d);
                if (!IsWrong206(id, f)) s.Children.Add(FindingCard206(id, f));
            }
            if (s.Children.Count == 1) s.Children.Add(U.T("Nothing marked for you in this game.", 12.5, P.Dim));
            var wl = WrongLine206(id); if (wl != null) s.Children.Add(wl); return s;
        }
        FrameworkElement RvShare206(string id, object r)
        {
            var sh = J.A(r, "share"); if (sh.Length == 0) return null; var s = new StackPanel(); s.Children.Add(Head206T("YOUR SHARE OF YOUR TEAM")); var w = U.Wrap(); double sec = J.N(r, "secs");
            var nm = new Dictionary<string, string> { { "assists", "ASSISTS" }, { "finalHits", "FINAL HITS" }, { "damage", "DAMAGE" }, { "healing", "HEALING" }, { "damageTaken", "DAMAGE TAKEN" }, { "deaths", "DEATHS" } };
            foreach (var x in sh)
            {
                string k = J.S(x, "k"), n; if (!nm.TryGetValue(k, out n)) continue; double pl = J.N(x, "n"), p10 = Per10(J.N(x, "v"), sec); bool lo = J.G(x, "lo") as bool? == true; string tie = J.G(x, "tie") as bool? == true ? "tied for " : "";
                w.Children.Add(Tile206(n, Num(J.N(x, "p") * 100, "0") + "%", P.Text, Num(J.N(x, "v"), "#,0") + " · " + Num(p10, p10 < 100 ? "0.0" : "#,0") + "/10 min\n" + (k == "deaths" && lo ? "fewest on your team" : double.IsNaN(pl) ? "" : pl == 1 ? tie + "most on your team" : tie + "#" + pl + " of " + J.S(x, "of"))));
            }
            s.Children.Add(w); return s;
        }
        FrameworkElement RvVs206(string id, object r)
        {
            var vs = J.A(r, "vs"); if (vs.Length == 0) return null; var s = new StackPanel(); s.Children.Add(Head206T("WHO YOU FOUGHT", "click a row for the abilities"));
            Func<Grid> cols = () => U.Cols(1.3, 1, -70, 1); double max = Math.Max(1, vs.Max(x => Math.Max(J.N(x, "d"), J.N(x, "t"))));
            var h = cols(); h.Children.Add(CellH206("ENEMY", 0, false)); h.Children.Add(CellH206("DAMAGE TO YOU", 1)); h.Children.Add(CellH206("K / D", 2)); h.Children.Add(CellH206("YOUR DAMAGE", 3)); s.Children.Add(HoverRow(h));
            foreach (var x in vs)
            {
                string hid = J.S(x, "h"), key = "vs:" + hid; var g = cols(); var hero = Get(hid); var nm = U.Row(); if (hero != null) { var av = U.Avatar(hero, 22); av.Margin = new Thickness(0, 0, 8, 0); nm.Children.Add(av); }
                var nt = U.T(HeroNameOf(hid), 12.5, P.Text); nt.VerticalAlignment = VerticalAlignment.Center; nm.Children.Add(nt); g.Children.Add(U.At(nm, 0));
                Func<double, Brush, FrameworkElement> bar = (v, b) => { var c = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; var t = U.T(Num(v, "#,0"), 12.5, P.Text); t.HorizontalAlignment = HorizontalAlignment.Right; c.Children.Add(t); c.Children.Add(U.Bar(double.IsNaN(v) ? 0 : v / max, b, 4)); return c; };
                g.Children.Add(U.At(bar(J.N(x, "t"), P.Red), 1)); g.Children.Add(Cell206(J.S(x, "k") + " / " + J.S(x, "x"), P.Text, 2)); g.Children.Add(U.At(bar(J.N(x, "d"), P.Green), 3));
                var row = HoverRow(g); row.Tag = "review:vs"; U.Click(row, () => { if (!reviewOpen206.Remove(key)) reviewOpen206.Add(key); RenderLive(); }); s.Children.Add(row);
                if (!reviewOpen206.Contains(key)) continue;
                var two = U.Cols(1, 1); int ci = 0;
                foreach (var side in new[] { new[] { "ta", "THEY USED" }, new[] { "da", "YOU USED" } })
                {
                    var c = new StackPanel { Margin = new Thickness(ci == 0 ? 30 : 16, 2, 0, 8) }; c.Children.Add(U.T(side[1], 10, P.Dim2, FontWeights.Bold)); var l = J.A(x, side[0]); if (l.Length == 0) c.Children.Add(U.T("Nothing", 12, P.Dim));
                    foreach (var a in l.Select(J.Arr).Where(a => a.Length == 3)) { var rw = U.Cols(1, -70); string an = Convert.ToString(a[0]), ak = Convert.ToString(a[1]); rw.Children.Add(Cell206((ak != "" ? ak + "  " : "") + (an != "" ? an : "Other"), P.Dim, 0, false)); rw.Children.Add(Cell206(Num(Review206.Raw(a[2]), "#,0"), P.Text, 1)); c.Children.Add(rw); }
                    two.Children.Add(U.At(c, ci++));
                }
                s.Children.Add(two);
            }
            return s;
        }
        FrameworkElement RvAbilities206(string id, object r)
        {
            var ab = J.A(r, "ab").Where(x => J.N(x, "d") > 0).OrderByDescending(x => J.N(x, "d")).ToList(); if (ab.Count == 0) return null; double sum = ab.Sum(x => J.N(x, "d"));
            var s = new StackPanel(); s.Children.Add(Head206T("DAMAGE BY ABILITY", Num(sum, "#,0") + " damage")); Func<Grid> cols = () => U.Cols(1, -90, -70, -90);
            var h = cols(); h.Children.Add(CellH206("ABILITY", 0, false)); h.Children.Add(CellH206("FINAL HITS", 1)); h.Children.Add(CellH206("SHARE", 2)); h.Children.Add(CellH206("DAMAGE", 3)); s.Children.Add(HoverRow(h));
            foreach (var x in ab) { var g = cols(); g.Children.Add(Cell206(AbText206(x), P.Text, 0, false)); g.Children.Add(Cell206(Num(double.IsNaN(J.N(x, "fh")) ? 0 : J.N(x, "fh"), "0"), P.Text, 1)); g.Children.Add(Cell206(Num(J.N(x, "d") / sum * 100, "0") + "%", P.Dim, 2)); g.Children.Add(Cell206(Num(J.N(x, "d"), "#,0"), P.Text, 3, true, true)); s.Children.Add(HoverRow(g)); }
            return s;
        }
        // [name, key, amount] lists: healing and blocked damage by ability
        FrameworkElement AbList206(string title, string unit, object[] list, string cap)
        {
            var l = list.Select(J.Arr).Where(a => a.Length == 3 && Review206.Raw(a[2]) > 0).ToList(); if (l.Count == 0) return null; double sum = l.Sum(a => Review206.Raw(a[2])); if (!(sum > 0)) return null;
            var s = new StackPanel(); s.Children.Add(Head206T(title, Num(sum, "#,0") + " " + unit)); Func<Grid> cols = () => U.Cols(1, -70, -90); var h = cols(); h.Children.Add(CellH206("ABILITY", 0, false)); h.Children.Add(CellH206("SHARE", 1)); h.Children.Add(CellH206(cap, 2)); s.Children.Add(HoverRow(h));
            foreach (var a in l) { string an = Convert.ToString(a[0]), ak = Convert.ToString(a[1]); double v = Review206.Raw(a[2]); var g = cols(); g.Children.Add(Cell206((ak != "" ? ak + "  " : "") + (an != "" ? an : "Other"), P.Text, 0, false)); g.Children.Add(Cell206(Num(v / sum * 100, "0") + "%", P.Dim, 1)); g.Children.Add(Cell206(Num(v, "#,0"), P.Text, 2, true, true)); s.Children.Add(HoverRow(g)); }
            return s;
        }
        FrameworkElement RvHeals206(string id, object r) { return AbList206("HEALING BY ABILITY", "healing", J.A(r, "hab"), "HEALING"); }
        FrameworkElement RvBlocked206(string id, object r) { return AbList206("DAMAGE BLOCKED", "blocked", J.A(r, "blk"), "BLOCKED"); }
        FrameworkElement RvMates206(string id, object r)
        {
            var ms = J.A(r, "mates"); if (ms.Length == 0) return null; double given = ms.Select(x => J.N(x, "g")).Where(x => x > 0).Sum(), got = ms.Select(x => J.N(x, "r")).Where(x => x > 0).Sum(), self = J.N(r, "self"); bool healer = given > 0;
            var s = new StackPanel { Tag = "review:mates" }; s.Children.Add(Head206T("HEALING WITH YOUR TEAM", (healer ? "you healed teammates for " + Num(given, "#,0") + (self > 0 ? " and yourself for " + Num(self, "#,0") : "") + " · " : "") + "they healed you for " + Num(got, "#,0") + " · click a row for the abilities"));
            Func<Grid> cols = () => healer ? U.Cols(1.3, 1, -64, 1) : U.Cols(1.3, 1); double max = Math.Max(1, ms.Max(x => Math.Max(Z206(J.N(x, "g")), Z206(J.N(x, "r")))));
            var h = cols(); h.Children.Add(CellH206("TEAMMATE", 0, false)); if (healer) { h.Children.Add(CellH206("YOU HEALED THEM", 1)); h.Children.Add(CellH206("SHARE", 2)); } h.Children.Add(CellH206("THEY HEALED YOU", healer ? 3 : 1)); s.Children.Add(HoverRow(h));
            foreach (var x in ms)
            {
                string hid = J.S(x, "h"), key = "mate:" + hid; var g = cols(); var hero = Get(hid); var nm = U.Row(); if (hero != null) { var av = U.Avatar(hero, 22); av.Margin = new Thickness(0, 0, 8, 0); nm.Children.Add(av); } var nt = U.T(HeroNameOf(hid), 12.5, P.Text); nt.VerticalAlignment = VerticalAlignment.Center; nm.Children.Add(nt); g.Children.Add(U.At(nm, 0));
                Func<double, Brush, FrameworkElement> bar = (v, b) => { var c = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; var t = U.T(Num(Z206(v), "#,0"), 12.5, P.Text); t.HorizontalAlignment = HorizontalAlignment.Right; c.Children.Add(t); c.Children.Add(U.Bar(Z206(v) / max, b, 4)); return c; };
                if (healer) { g.Children.Add(U.At(bar(J.N(x, "g"), P.Green), 1)); g.Children.Add(Cell206(Num(Z206(J.N(x, "g")) / given * 100, "0") + "%", P.Dim, 2)); } g.Children.Add(U.At(bar(J.N(x, "r"), P.Blue), healer ? 3 : 1));
                var row = HoverRow(g); row.Tag = "review:mate"; U.Click(row, () => { if (!reviewOpen206.Remove(key)) reviewOpen206.Add(key); RenderLive(); }); s.Children.Add(row); if (!reviewOpen206.Contains(key)) continue;
                var two = U.Cols(1, 1); int ci = 0;
                foreach (var side in healer ? new[] { new[] { "ga", "YOU USED" }, new[] { "ra", "THEY USED" } } : new[] { new[] { "ra", "THEY USED" } })
                {
                    var c = new StackPanel { Margin = new Thickness(ci == 0 ? 30 : 16, 2, 0, 8) }; c.Children.Add(U.T(side[1], 10, P.Dim2, FontWeights.Bold)); var l = J.A(x, side[0]).Select(J.Arr).Where(a => a.Length == 3).ToList(); if (l.Count == 0) c.Children.Add(U.T("Nothing", 12, P.Dim));
                    foreach (var a in l) { var rw = U.Cols(1, -70); string an = Convert.ToString(a[0]), ak = Convert.ToString(a[1]); rw.Children.Add(Cell206((ak != "" ? ak + "  " : "") + (an != "" ? an : "Other"), P.Dim, 0, false)); rw.Children.Add(Cell206(Num(Review206.Raw(a[2]), "#,0"), P.Text, 1)); c.Children.Add(rw); }
                    two.Children.Add(U.At(c, ci++));
                }
                s.Children.Add(two);
            }
            var bs = J.A(r, "boost").Select(J.Arr).Where(a => a.Length == 3 && Review206.Raw(a[1]) > 0).Select(a => Convert.ToString(a[0]) + " " + Num(Review206.Raw(a[1]), "#,0") + " s on " + Num(Review206.Raw(a[2]), "0") + (Review206.Raw(a[2]) == 1 ? " teammate" : " teammates")).ToList();
            if (bs.Count > 0) { var t = U.T("Your effects on teammates: " + string.Join(" · ", bs), 12, P.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 4, 0, 0); s.Children.Add(t); } return s;
        }
        static double Z206(double v) { return double.IsNaN(v) || v < 0 ? 0 : v; }
        // the heroes someone played, most time first; the time on each is in the tooltip
        UIElement Heroes206(object line, IEnumerable<string> fallback, double size)
        {
            var w = U.Row(); w.Tag = "review:heroes"; var hs = J.A(line, "hs").Select(J.Arr).Where(a => a.Length == 2).Select(a => new { H = Convert.ToString(a[0], CultureInfo.InvariantCulture), S = Review206.Raw(a[1]) }).ToList(); if (hs.Count == 0) hs = (fallback ?? new string[0]).Select(x => new { H = x, S = double.NaN }).ToList();
            foreach (var x in hs.Take(8)) { var hero = Get(x.H); if (hero == null) continue; var a = (FrameworkElement)U.Avatar(hero, size); a.Margin = new Thickness(0, 0, 3, 0); a.ToolTip = hero.Name + (x.S > 0 ? ", " + Dur206(x.S) + " played" : ""); w.Children.Add(a); } return w;
        }
        FrameworkElement RvAll206(string id, object r)
        {
            var al = J.A(r, "all"); if (al.Length == 0) return null; var s = new StackPanel { Tag = "review:all" }; s.Children.Add(Head206T("EVERYONE'S FIGHT RATING", "0 = usual for that hero and rank · hover a hero for the time played")); var two = U.Cols(1, 1);
            foreach (int side in new[] { 1, 0 })
            {
                var c = new StackPanel { Margin = new Thickness(side == 1 ? 0 : 14, 0, 0, 0) }; c.Children.Add(U.T(side == 1 ? "YOUR TEAM" : "ENEMY", 11, side == 1 ? P.Blue : P.Red, FontWeights.Bold));
                foreach (var x in al.Where(x => J.N(x, "s") == side).OrderByDescending(x => { double v = J.N(x, "i"); return double.IsNaN(v) ? -999 : v; }))
                {
                    bool me = J.N(x, "me") == 1; double v = J.N(x, "i"), pl = J.N(x, "p"); var g = U.Cols(1, -62, -40); var n = new StackPanel(); n.Children.Add(U.T((me ? "You · " : "") + HeroNameOf(J.S(x, "h")), 12.5, me ? P.Yellow : P.Text, me ? FontWeights.Bold : FontWeights.Normal)); n.Children.Add(Heroes206(x, new[] { J.S(x, "h") }, 20)); g.Children.Add(U.At(n, 0));
                    g.Children.Add(Cell206(Sg206(v, "0.00"), Tone206(v), 1, true, true)); g.Children.Add(Cell206(double.IsNaN(pl) ? "" : "#" + pl, P.Dim, 2)); c.Children.Add(HoverRow(g));
                }
                two.Children.Add(U.At(c, side == 1 ? 0 : 1));
            }
            s.Children.Add(two); return s;
        }
        static string AbText206(object x) { string k = J.S(x, "k"), n = J.S(x, "n"); return (k != "" ? k + "  " : "") + (n != "" ? n : "Other"); }
        // who the averages come from: the top 500, or players at your rank
        object Cohort206(object r, out string label)
        {
            var all = J.G(Averages206(), J.S(r, "hero")); string rank = (RankNow205() ?? "").Trim(); int sp = rank.LastIndexOf(' '); string tier = sp > 0 && rank.Substring(sp + 1).All(c => c == 'I') ? rank.Substring(0, sp) : rank;
            object mine = tier != "" ? J.G(all, "rank:" + tier) : null, top = J.G(all, "top500"); bool useMine = mine != null && (reviewCmp206 == "rank" || top == null); label = useMine ? tier : top != null ? "Top 500" : ""; return useMine ? mine : top;
        }
        FrameworkElement CmpPick206(object r)
        {
            string lb; if (Cohort206(r, out lb) == null) return null; string cur = lb == "Top 500" ? "top500" : "rank", keep = reviewCmp206, oth; reviewCmp206 = cur == "rank" ? "top500" : "rank"; Cohort206(r, out oth); reviewCmp206 = keep; if (oth == lb) return null;   // only one of the two is there: nothing to pick
            var w = U.Row(); w.Margin = new Thickness(0, 0, 0, 6);
            foreach (var o in new[] { new[] { "top500", "VS TOP 500" }, new[] { "rank", "VS YOUR RANK" } }) { string k = o[0]; var b = U.SubTab(o[1], cur == k, () => { reviewCmp206 = k; RenderLive(); }, 11); b.Tag = "review:cmp:" + k; w.Children.Add(b); }
            return w;
        }
        FrameworkElement RvUlts206(string id, object r)
        {
            var us = J.A(r, "ults"); var ut = Review206.UltTimes(r); if (us.Length == 0 && double.IsNaN(ut.Charge)) return null; string lb; var co = Cohort206(r, out lb); double ac = J.N(co, "chg"), ah = J.N(co, "held");
            var s = new StackPanel(); s.Children.Add(Head206T("ULTIMATE")); var pick = CmpPick206(r); if (pick != null) s.Children.Add(pick); var w = U.Wrap(); double dc = ut.Charge - ac;
            w.Children.Add(Tile206("TIME TO CHARGE", Dur206(ut.Charge), double.IsNaN(dc) ? (Brush)P.Text : dc > 10 ? P.Orange : dc < -10 ? P.Green : P.Text, double.IsNaN(ac) ? "" : lb + " " + Dur206(ac - 0.01)));
            w.Children.Add(Tile206("HELD WHEN READY", double.IsNaN(ut.Held) ? "—" : Num(ut.Held, "0") + " s", P.Text, double.IsNaN(ah) ? "" : lb + " " + Num(ah, "0") + " s"));
            w.Children.Add(Tile206("PAID OFF", us.Count(x => J.N(x, "no") != 1) + " of " + us.Length, P.Text)); w.Children.Add(Tile206("DIED WITH IT READY", ut.DiedReady.ToString(), ut.DiedReady > 0 ? (Brush)P.Orange : P.Text)); s.Children.Add(w); if (us.Length == 0) return s;
            bool heals = us.Any(x => J.N(x, "heal") > 0 || J.N(x, "ah") > 0); Func<Grid> cols = () => heals ? U.Cols(-60, 1, 1, 1, 1, 1, 1) : U.Cols(-60, 1, 1, 1, 1, 1); var h = cols(); int i = 0; foreach (var t in heals ? new[] { "TIME", "TEAM KILLS", "DAMAGE", "HEALING", "ALLIES HEALED", "ALLIES SAVED", "FIGHT" } : new[] { "TIME", "YOUR KILLS", "TEAM KILLS", "DAMAGE", "ENEMIES HIT", "FIGHT" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var x in us) { var g = cols(); double wn = J.N(x, "w"); g.Children.Add(Cell206(Clk206(J.N(x, "t")), P.Text, 0, false)); int ci = 1; foreach (var q in heals ? new[] { "tk", "d", "heal", "ah", "sv" } : new[] { "k", "tk", "d", "hit" }) g.Children.Add(Cell206(Num(J.N(x, q), "#,0"), P.Text, ci++)); g.Children.Add(Cell206(double.IsNaN(wn) ? "—" : wn == 1 ? "Won" : "Lost", double.IsNaN(wn) ? (Brush)P.Dim : wn == 1 ? P.Green : P.Red, ci)); s.Children.Add(HoverRow(g)); }
            return s;
        }
        FrameworkElement RvCasts206(string id, object r)
        {
            double sec = J.N(r, "secs"); var ab = J.A(r, "ab").Where(x => J.N(x, "u") > 0 && J.S(x, "n") != "").ToList(); if (ab.Count == 0 || !(sec > 0)) return null; string lb; var co = Cohort206(r, out lb); var ca = J.G(co, "ab");
            var s = new StackPanel(); s.Children.Add(Head206T("CASTS AND HITS", "every 10 minutes" + (lb != "" ? ", yours / " + lb : "")));
            Func<Grid> cols = () => U.Cols(1.5, 1, 1, 1); var h = cols(); h.Children.Add(CellH206("ABILITY", 0, false)); h.Children.Add(CellH206("USES", 1)); h.Children.Add(CellH206("HITS", 2)); h.Children.Add(CellH206("HIT RATE", 3)); s.Children.Add(HoverRow(h));
            var main = ab.Where(x => J.S(x, "k") == "LMB").OrderByDescending(x => J.N(x, "u")).FirstOrDefault();   // hits on teammates count too for a healer: the game's own accuracy has them
            foreach (var x in ab.OrderByDescending(x => J.N(x, "u")))
            {
                double u = J.N(x, "u"), hi = J.N(x, "h"); var av = J.A(ca, Review206.NameKey(J.S(x, "n"))); double au = av.Length == 2 ? Review206.Raw(av[0]) : double.NaN, ahi = av.Length == 2 ? Review206.Raw(av[1]) : double.NaN, u10 = Per10(u, sec), h10 = Per10(hi, sec); bool sw = J.S(x, "kind") == "swings" || ReferenceEquals(x, main);
                if (av.Length == 2 && double.IsNaN(ahi)) hi = h10 = double.NaN;   // nothing to hit with it (movement)
                double me0 = J.N(J.G(r, "me"), "acc"), rate = sw && !double.IsNaN(me0) ? me0 : hi / u, arate = sw ? J.N(co, "acc") : ahi / au;
                Func<double, double, string, Brush> col = (a, b, f) => double.IsNaN(a) || double.IsNaN(b) || b <= 0 ? (Brush)P.Text : a >= b * 1.1 ? P.Green : a <= b * 0.75 ? P.Orange : P.Text;
                Func<double, double, string, string> two = (a, b, f) => double.IsNaN(a) ? "—" : Num(a, f) + (double.IsNaN(b) ? "" : " / " + Num(b, f)); var g = cols(); g.Children.Add(Cell206(AbText206(x), P.Text, 0, false));
                g.Children.Add(Cell206(two(u10, au, "0.0"), col(u10, au, ""), 1)); g.Children.Add(Cell206(two(h10, ahi, "0.0"), col(h10, ahi, ""), 2)); g.Children.Add(Cell206(double.IsNaN(rate) ? "—" : Num(rate * 100, "0") + "%" + (double.IsNaN(arate) ? "" : " / " + Num(arate * 100, "0") + "%"), col(rate, arate, ""), 3)); s.Children.Add(HoverRow(g));
            }
            if (co == null) s.Children.Add(U.T("Comparison numbers come with the next game you open on the site.", 11.5, P.Dim2));
            return s;
        }
        // one lane for the whole game: rounds, your ult charge, kills above and deaths below
        FrameworkElement RvLane206(string id, object r)
        {
            var rd = J.A(r, "rounds"); var ks = J.A(r, "kills"); var ds = J.A(r, "deaths"); double end = J.N(r, "end"); foreach (var x in rd) if (double.IsNaN(end) || J.N(x, "e") > end) end = J.N(x, "e"); if (!(end > 0) || end > 14400) return null;   // no match is four hours long
            var s = new StackPanel(); s.Children.Add(Head206T("KILLS AND DEATHS", "line = your ult charge · bottom = fights won and lost")); var w = U.Wrap(); var me = J.G(r, "me"); double ac = J.N(me, "acc"), sw = J.N(me, "sw"), ht = J.N(me, "hit");
            w.Children.Add(Tile206("YOU KILLED", ks.Length.ToString(), P.Green)); w.Children.Add(Tile206("KILLED YOU", ds.Length.ToString(), P.Red)); w.Children.Add(Tile206("LONGEST LIFE", Dur206(Review206.LongestLife(r)), P.Text));
            int one = Review206.KillsInOneLife(r); if (one > 0) w.Children.Add(Tile206("KILLS IN ONE LIFE", one.ToString(), P.Text)); if (J.N(me, "solo") > 0) w.Children.Add(Tile206("SOLO KILLS", J.S(me, "solo"), P.Text)); if (J.N(me, "hk") > 0) w.Children.Add(Tile206("HEADSHOT KILLS", J.S(me, "hk"), P.Text));
            if (!double.IsNaN(ac)) w.Children.Add(Tile206("ACCURACY", Num(ac * 100, "0") + "%", P.Text, sw > 0 && Math.Abs(ht / sw - ac) < 0.02 ? Num(ht, "0") + " of " + Num(sw, "0") + " hit" : "")); s.Children.Add(w);
            var cv = new Canvas { Height = 74, ClipToBounds = true, Background = P.Panel2, Tag = "review:lane" }; var ch = J.A(r, "charge").Select(J.Arr).Where(x => x.Length == 2).ToList();
            Action draw = () =>
            {
                double W = cv.ActualWidth; if (W < 50) return; cv.Children.Clear(); Func<double, double> X = t => double.IsNaN(t) ? 0 : Math.Max(0, Math.Min(W, t / end * W)); Action<UIElement, double, double> put = (e, x, y) => { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); cv.Children.Add(e); }; int n = 0;
                foreach (var x in rd) { n++; double a = J.N(x, "s"), b = J.N(x, "e"); if (!(b > a)) continue; double wn = J.N(x, "w"); put(new Rectangle { Width = Math.Max(1, X(b) - X(a)), Height = 74, Fill = P.B(wn == 1 ? "#1FA55A" : wn == 0 ? "#C0394B" : "#FFFFFF", 0.10) }, X(a), 0); put(U.T("ROUND " + n + (double.IsNaN(wn) ? "" : wn == 1 ? " · WON" : " · LOST"), 9.5, P.Dim2, FontWeights.Bold), X(a) + 4, 1); }
                foreach (var x in J.A(r, "fights")) { double a = J.N(x, "s"), b = J.N(x, "e"), wn = J.N(x, "w"); if (b > a) put(new Rectangle { Width = Math.Max(2, X(b) - X(a)), Height = 4, Fill = double.IsNaN(wn) ? (Brush)P.Dim2 : wn == 1 ? P.Green : P.Red, ToolTip = "Fight " + J.S(x, "n") + (double.IsNaN(wn) ? "" : wn == 1 ? ": won" : ": lost") }, X(a), 70); }
                var pl = new Polyline { Stroke = P.Yellow, StrokeThickness = 1.5, Opacity = 0.7 }; foreach (var c in ch) if (!double.IsNaN(Review206.Raw(c[0])) && !double.IsNaN(Review206.Raw(c[1]))) pl.Points.Add(new Point(X(Review206.Raw(c[0])), 62 - Math.Max(0, Math.Min(100, Review206.Raw(c[1]))) * 0.42)); if (pl.Points.Count > 1) cv.Children.Add(pl);
                foreach (var g in new[] { Tuple.Create(ks, true), Tuple.Create(ds, false) }) foreach (var k in g.Item1)
                {
                    double t = J.N(k, "t"); if (double.IsNaN(t)) continue; string hid = J.S(k, "h"); var hero = Get(hid); FrameworkElement m = hero != null ? (FrameworkElement)U.Avatar(hero, 20) : new Ellipse { Width = 12, Height = 12, Fill = g.Item2 ? P.Green : P.Red };
                    m.ToolTip = Clk206(t) + "  " + (g.Item2 ? "You killed " : "Killed by ") + (hid != "" ? HeroNameOf(hid) : "someone"); put(new Rectangle { Width = 2, Height = 74, Fill = g.Item2 ? (Brush)P.Green : P.Red, Opacity = 0.7 }, Math.Min(W - 2, X(t)), 0); put(m, Math.Max(0, Math.Min(W - 20, X(t) - 10)), g.Item2 ? 14 : 50);
                }
            };
            cv.SizeChanged += (o, e) => { if (e.WidthChanged) draw(); }; s.Children.Add(new Border { Child = cv, CornerRadius = new CornerRadius(6)}); return s;
        }
        FrameworkElement RvFights206(string id, object r)
        {
            var fs = J.A(r, "fights"); if (fs.Length == 0) return null; reviewFight206 = Math.Max(0, Math.Min(fs.Length - 1, reviewFight206));
            int won = fs.Count(x => J.N(x, "w") == 1), lost = fs.Count(x => J.N(x, "w") == 0); var s = new StackPanel { Tag = "review:fights" }; s.Children.Add(Head206T("FIGHTS", "your team won " + won + ", the enemy won " + lost));
            var rd = J.A(r, "rounds"); double lastR = -1; WrapPanel w = null;
            for (int i = 0; i < fs.Length; i++)
            {
                int k = i; var f = fs[i]; double rn = J.N(f, "r"), wn = J.N(f, "w"); if (w == null || rn != lastR) { lastR = rn; object ro = rn >= 0 && rn < rd.Length ? rd[(int)rn] : null; double rw = J.N(ro, "w"); string mp = J.S(ro, "map"); if (rd.Length > 1) { var rt = U.T("Round " + (double.IsNaN(rn) ? 1 : rn + 1) + (mp != "" ? " · " + mp : "") + (double.IsNaN(rw) ? "" : rw == 1 ? " · won" : " · lost"), 11.5, P.Dim); rt.Margin = new Thickness(0, 2, 0, 3); s.Children.Add(rt); } w = U.Wrap(); s.Children.Add(w); }
                var kk = J.A(f, "k"); var c = U.Chip(J.S(f, "n") + " · " + Clk206(J.N(f, "s")) + (kk.Length == 2 ? " · " + kk[0] + "–" + kk[1] : ""), double.IsNaN(wn) ? (Brush)P.Text : wn == 1 ? P.Green : P.Red, k == reviewFight206 ? P.B("#FFFFFF", 0.14) : P.B("#181B20", 0.7), k == reviewFight206 ? (Brush)P.Yellow : P.B("#FFFFFF", 0.12), 11.5);
                c.Margin = new Thickness(0, 0, 6, 6); c.Tag = "review:fight"; c.ToolTip = double.IsNaN(wn) ? "No winner recorded" : wn == 1 ? "Your team won" : "The enemy won"; U.Click(c, () => { reviewFight206 = k; RenderLive(); }); w.Children.Add(c);
            }
            var cur = fs[reviewFight206]; double cw = J.N(cur, "w"), a0 = J.N(cur, "s"), e0 = J.N(cur, "e"); var box = new StackPanel(); var kc = J.A(cur, "k");
            box.Children.Add(U.Row(U.T("Fight " + J.S(cur, "n"), 15, P.Text, FontWeights.Bold), U.T("   " + Clk206(a0) + (e0 > a0 ? ", " + Num(e0 - a0, "0") + " s" : "") + "   ", 12.5, P.Dim), U.T(double.IsNaN(cw) ? "" : cw == 1 ? "Your team won" : "The enemy won", 13, cw == 1 ? (Brush)P.Green : P.Red, FontWeights.SemiBold)));
            var tw = U.Wrap(); tw.Margin = new Thickness(0, 6, 0, 2); Func<string, string, double, string> pr = (k, f, m) => { var p = J.A(cur, k); return p.Length != 2 ? "" : Num(Review206.Raw(p[0]) * m, f) + (m == 100 ? "%" : "") + " – " + Num(Review206.Raw(p[1]) * m, f) + (m == 100 ? "%" : ""); };
            foreach (var t in new[] { new[] { "KILLS", pr("k", "0", 1) }, new[] { "DAMAGE", pr("d", "#,0", 1) }, new[] { "HEALED BACK", pr("hb", "0", 100) }, new[] { "ULTS USED", pr("u", "0", 1) }, new[] { "ULTS WASTED", pr("un", "0", 1) } }) if (t[1] != "") tw.Children.Add(Tile206(t[0], t[1], P.Text, t[0] == "KILLS" ? "you – them" : ""));
            var st = J.SL(cur, "st"); if (st.Count == 2 && (st[0] != "" || st[1] != "")) tw.Children.Add(Tile206("STYLE", (st[0] == "" ? "—" : st[0]) + " – " + (st[1] == "" ? "—" : st[1]), P.Text)); box.Children.Add(tw);
            var al = J.A(cur, "al").Select(J.Arr).Where(x => x.Length == 4).Select(x => x.Select(Review206.Raw).ToArray()).Where(x => x.All(v => !double.IsNaN(v)) && x[1] > x[0]).ToList();
            if (al.Count > 0)
            {
                var ag = new Grid { Height = 24, Margin = new Thickness(0, 2, 0, 6), Tag = "review:alive" }; int ac = 0;
                foreach (var x in al) { ag.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Min(600, x[1] - x[0]), GridUnitType.Star), MinWidth = 4 }); double df = x[2] - x[3]; var t = U.T(Num(x[2], "0") + "v" + Num(x[3], "0"), 10.5, P.Text, FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; if (x[1] - x[0] < (al[al.Count - 1][1] - al[0][0]) * 0.03) t.Text = ""; var bd = new Border { Child = t, ClipToBounds = true, Background = df > 0 ? P.B("#1FA55A", Math.Min(0.75, 0.2 + df * 0.15)) : df < 0 ? P.B("#C0394B", Math.Min(0.75, 0.2 - df * 0.15)) : P.B("#FFFFFF", 0.08), Margin = new Thickness(0, 0, 1, 0), ToolTip = Clk206(x[0]) + " to " + Clk206(x[1]) + ": " + Num(x[2], "0") + " of yours alive, " + Num(x[3], "0") + " of theirs" }; ag.Children.Add(U.At(bd, ac++)); }
                box.Children.Add(U.T("PLAYERS ALIVE, YOU V THEM", 10, P.Dim2, FontWeights.Bold)); box.Children.Add(ag);
            }
            var kw = U.Wrap(); kw.Margin = new Thickness(0, 2, 0, 6);
            foreach (var k in J.A(cur, "kl"))
            {
                double m = J.N(k, "me"); bool ours = J.N(k, "s") == 1; string kh = J.S(k, "k"), vh = J.S(k, "v"); var c = U.Row(U.T(Clk206(J.N(k, "t")) + " ", 11, P.Dim)); var ka = Get(kh); var va = Get(vh); if (ka != null) c.Children.Add(U.Avatar(ka, 18)); var ar = U.T(" ▸ ", 11, ours ? (Brush)P.Green : P.Red, FontWeights.Bold); c.Children.Add(ar); if (va != null) c.Children.Add(U.Avatar(va, 18)); foreach (var t in c.Children.OfType<TextBlock>()) t.VerticalAlignment = VerticalAlignment.Center;
                kw.Children.Add(new Border { Child = c, Background = m != 0 ? P.B("#FFC93C", 0.16) : P.B("#FFFFFF", 0.04), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 6, 5), Tag = "review:kill", ToolTip = (m == 1 ? "You" : kh != "" ? HeroNameOf(kh) : "Someone") + " killed " + (m == -1 ? "you" : HeroNameOf(vh)) + (J.S(k, "ab") != "" ? " with " + J.S(k, "ab") : "") });
            }
            box.Children.Add(kw);
            var all = J.A(r, "finds").Where(x => J.N(x, "f") == reviewFight206).OrderBy(x => J.N(x, "t")).ToList(); var fl = U.Wrap(); fl.Margin = new Thickness(0, 0, 0, 6);
            foreach (var o in new[] { new[] { "both", "BOTH TEAMS" }, new[] { "us", "YOUR TEAM" }, new[] { "them", "ENEMY" } }) { string k = o[0]; var b = U.SubTab(o[1], reviewSide206 == k, () => { reviewSide206 = k; RenderLive(); }, 11); b.Tag = "review:side:" + k; fl.Children.Add(b); }
            var cb = U.SubTab((reviewCtx206 ? "Hide" : "Show") + " small notes (" + all.Count(x => J.N(x, "g") == 0) + ")", reviewCtx206, () => { reviewCtx206 = !reviewCtx206; RenderLive(); }, 11); cb.Tag = "review:ctx"; fl.Children.Add(cb); box.Children.Add(fl);
            var show = all.Where(x => (reviewCtx206 || J.N(x, "g") != 0) && (reviewSide206 == "both" || J.N(x, "s") == (reviewSide206 == "us" ? 1 : 0))).ToList();
            foreach (var x in show) box.Children.Add(FindLine206(x)); if (show.Count == 0) box.Children.Add(U.T("Nothing to show with these filters.", 12.5, P.Dim));
            s.Children.Add(new Border { Child = box, Background = P.B("#FFFFFF", 0.03), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 4, 0, 0) }); return s;
        }
        FrameworkElement FindLine206(object x)
        {
            double g = J.N(x, "g"), t = J.N(x, "t"); var d = U.Cols(-48, 1); d.Children.Add(Cell206(t > 0 ? Clk206(t) : "", P.Dim, 0, false)); var w = Review206.Say(x, HeroNameOf);
            var tx = U.T((g > 0 ? "✓ " : g < 0 ? "⚠ " : "") + w[0], 12.5, g > 0 ? (Brush)P.Green : g < 0 ? P.Orange : P.Dim, J.N(x, "me") == 1 ? FontWeights.Bold : FontWeights.Normal); tx.TextWrapping = TextWrapping.Wrap; if (w[1] != "") tx.ToolTip = w[1]; d.Children.Add(U.At(tx, 1)); d.Margin = new Thickness(0, 1, 0, 3); d.Tag = "review:find"; return d;
        }
        FrameworkElement RvMatch206(string id, object r)
        {
            var l = J.A(r, "finds").Where(x => J.N(x, "f") < 0 && J.N(x, "me") != 1 && J.S(x, "r") == "player.threat").ToList(); var fs = J.A(r, "fights"); if (fs.Length == 0) return null; var s = new StackPanel(); s.Children.Add(Head206T("THE WHOLE MATCH")); var o = new List<string>();
            // counted by us from the fights and findings, not the source's sentences
            foreach (int side in new[] { 1, 0 }) { var mv = J.A(r, "finds").Where(x => J.S(x, "r") == "team.tempo" && J.N(x, "f") >= 0 && J.N(x, "s") == side).Select(x => (int)J.N(x, "f")).Where(i => i < fs.Length).Distinct().ToList(); if (mv.Count > 0) o.Add((side == 1 ? "Your team" : "The enemy") + " moved first in " + mv.Count + (mv.Count == 1 ? " fight" : " fights") + " and won " + mv.Count(i => J.N(fs[i], "w") == side) + "."); }
            Func<int, string, double> tot = (i, k) => fs.Select(f => J.A(f, k)).Where(p => p.Length == 2).Select(p => Review206.Raw(p[i])).Where(v => !double.IsNaN(v)).Sum(); o.Add("Ults used: your team " + tot(0, "u") + ", the enemy " + tot(1, "u") + ". Kills in fights: " + tot(0, "k") + " to " + tot(1, "k") + ".");
            foreach (var t in o) { var x = U.T(t, 12.5, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 0, 0, 3); s.Children.Add(x); } foreach (var x in l) s.Children.Add(FindLine206(x)); return s;
        }
    
        // ------------------------------------------------------------ self-tests
        static Dictionary<string, object> M206(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        static object[] L206(params object[] v) { return v; }
        // a made-up 2 v 2 with every section filled; you are player 1 (Spider-Man), the other side is players 2 and 3
        static Dictionary<string, object> Sample206(string uid)
        {
            Func<int, string, int, string, Dictionary<string, object>> pl = (i, h, c, u) => M206("index", i, "uid", u, "name", "Secret" + i, "camp", c, "role", "Duelist", "job", "Dive", "result", c == 1 ? "win" : "loss", "hero", M206("id", h), "impact", M206("rating", M206("rating", i - 1.5)), "mvpScore", L206(1, 100 * i),
                "game", M206("kills", 2 + i, "deaths", i, "assists", 1, "finalHits", 2, "damage", 1000 + 1000 * i, "damageTaken", 900, "healing", 0, "healthPacks", 1, "heroes", L206(M206("hero", h, "seconds", 300, "accuracy", 0.5, "mainAttackUses", 10, "enemyHits", 5))), "damageTo", L206(), "deaths", L206());
            var a = pl(0, "1048", 1, "11"); var me = pl(1, "1036", 1, uid); var b = pl(2, "10571", 0, "22"); var c2 = pl(3, "1047", 0, "33");
            b["heroes"] = L206(M206("hero", 1061, "t", null), M206("hero", 1057, "t", 70));   // swapped hero at 1:10
            me["damageTo"] = L206(M206("ability", "103621", "damage", 600, "hero", "1036", "player", 2), M206("ability", "103651", "damage", 400, "hero", "1036", "player", 3), M206("ability", "103651", "damage", 200, "hero", "1036", "player", 2));
            b["damageTo"] = L206(M206("ability", "105721", "damage", 250, "hero", "1057", "player", 1), M206("ability", "105721", "damage", 999, "hero", "1057", "player", 0));
            me["deaths"] = L206(M206("t", 80, "killer", 2, "cause", M206("id", "stayed", "kind", "mistake", "title", "SOURCE WORDS")));
            me["abilityUse"] = L206(M206("hero", 1036, "seconds", 300, "abilities", L206(M206("ability", "103621", "kind", "shots", "uses", 50, "hits", 20), M206("ability", "103641", "kind", "casts", "uses", 30, "hits", null))));
            me["healingReceived"] = M206("total", 500); me["rated"] = M206("areas", M206("aim", M206("rating", 7.27), "survival", M206("rating", -2)));
            me["ultCharge"] = L206(L206(0, 0), L206(12, 0), L206(60, 100), L206(64, 100), L206(64, 0), L206(70, 0), L206(200, 50), L206(230, 100), L206(300, 100));
            me["ults"] = L206(M206("t", 64, "kills", 2, "damage", 600, "enemiesHit", 2, "fight", 0, "nothing", false, "healing", 0, "saved", 0));
            // healing both ways, a block, an effect on a teammate, everyone's heroes
            a["healingReceived"] = M206("total", 900, "from", L206(L206(1, 800), L206(0, 100)), "fromAbilities", M206("1", L206(L206("103641", 500), L206("103651", 300)), "0", L206((object)L206("9", 100)))); me["healingReceived"] = M206("total", 500, "from", L206(L206(0, 350), L206(1, 150)), "fromAbilities", M206("0", L206((object)L206("9", 350)), "1", L206((object)L206("103641", 150))));
            me["blocked"] = L206(M206("ability", "103651", "amount", 1200), M206("ability", 0, "amount", 40)); me["allyEffects"] = L206(M206("ability", "103641", "count", 3, "player", 0, "seconds", 12));
            ((Dictionary<string, object>)b["game"])["heroes"] = L206(M206("hero", 1057, "seconds", 200), M206("hero", 1061, "seconds", 60));
            return M206("match_uid", "123_456_789", "maps", M206("1241", M206("name", "Test Map")), "analysis", M206("duration", 300, "winnerCamp", 1, "score", L206(0, 2), "replayEnd", 310, "players", L206(a, me, b, c2),
                "abilities", M206("103621", M206("name", "Web-Cluster", "keyLabel", "RMB"), "103651", M206("name", "Spectacular Spin", "keyLabel", "Q"), "103641", M206("name", "Web-Swing", "keyLabel", "Shift"), "105721", M206("name", "Dual Desert Eagles", "keyLabel", "LMB")),
                "rounds", L206(M206("index", 0, "mapId", 1241, "start", 0, "fightAt", 10, "decidedAt", 150, "end", 155, "winnerCamp", 1), M206("index", 1, "mapId", 1241, "start", 155, "fightAt", 170, "decidedAt", 305, "end", 310, "winnerCamp", 1)),
                "fights", L206(M206("round", 0, "start", 55, "end", 82, "winner", 1, "kills", L206(M206("t", 65, "killer", 1, "victim", 2, "ability", "103651"), M206("t", 66, "killer", 0, "victim", 3, "ability", "1"), M206("t", 80, "killer", 2, "victim", 1, "ability", "105721")),
                    "findings", L206(M206("rule", "ult.swung", "t", 64, "tone", "good", "player", 1, "camp", 1, "title", "SOURCE WORDS", "explain", M206("summary", "SOURCE WORDS")), M206("rule", "team.tempo", "t", 56, "tone", "info", "camp", 1), M206("rule", "brand.newKind", "t", 57, "tone", "review", "player", 3, "camp", 0, "title", "SOURCE WORDS")),
                    "summary", M206("advantage", L206(M206("from", 55, "to", 65, "counts", L206(2, 2)), M206("from", 65, "to", 82, "counts", L206(1, 2))), "damage", L206(700, 1500), "healedBack", L206(0.2, 0.9), "ults", M206("used", L206(0, 1), "nothing", L206(0, 0), "uses", L206(M206("t", 64, "end", 70, "player", 1))), "style", L206(M206("camp", 1, "label", "Dive"), M206("camp", 0, "label", "Brawl")))),
                    M206("round", 1, "start", 200, "end", 210, "winner", null, "kills", L206(), "findings", L206(), "summary", null)),
                "moments", L206(M206("rule", "ult.swung", "t", 64, "tone", "good", "player", 1, "camp", 1, "fight", 0)), "matchFindings", L206(M206("rule", "player.threat", "t", 80, "tone", "info", "player", 1, "camp", 1, "others", L206(2)))));
        }
        // a scoreboard with made-up names and numbers for the players of a saved review (tests and pictures)
        LiveBoard SampleBoard206(object rec)
        {
            var b = new LiveBoard { Code = "123456789012", MyCamp = 1, Winner = 1 }; b.Score[1] = 2; int n = 0;
            foreach (var x in J.A(rec, "all")) { n++; bool me = J.N(x, "me") == 1; b.Players.Add(M206("uid", me ? J.S(cfg, "player_id") : "p" + n, "name", me ? "You" : "Player " + n, "camp", J.N(x, "s") == 1 ? 1 : 0, "hero", J.S(x, "h"), "heroes", J.A(x, "hs").Select(h => (object)M206("id", Convert.ToString(J.Arr(h)[0], CultureInfo.InvariantCulture))).ToArray(), "rank", M206("name", "Platinum 3"), "stats", M206("kills", 10 + n, "deaths", n % 7, "assists", 5 + n, "final_hits", 5 + n, "damage", 4000 + 900 * n, "healing", n % 3 == 0 ? 12000 : 0, "damage_taken", 9000 - 300 * n))); }
            return b;
        }
        // damages one random spot in a copy of the data: gone, null, text, an empty or huge value
        static object Break206(object v, Random rnd, double p)
        {
            if (rnd.NextDouble() < p) switch (rnd.Next(8)) { case 0: return null; case 1: return "???"; case 2: return -1; case 3: return 1e300; case 4: return new object[0]; case 5: return new Dictionary<string, object>(); case 6: return true; default: return new object[] { null, "x", 3 }; }
            var d = v as Dictionary<string, object>; if (d != null) { var o = new Dictionary<string, object>(); foreach (var k in d) if (rnd.NextDouble() >= p) o[k.Key] = Break206(k.Value, rnd, p); return o; }
            var a = v as object[]; return a != null ? a.Select(x => Break206(x, rnd, p)).ToArray() : v;
        }
        void Review206SelfTests(Action<string, Action> step)
        {
            string why; const string U1 = "1234567890"; var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            step("2.0.6 full review: a match page becomes our own record, with the right numbers", () =>
            {
                var r = Review206.FromMatchPage(ser.DeserializeObject(ser.Serialize(Sample206(U1))), U1, out why); if (r == null) throw new Exception(why);
                r = (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(r));
                Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
                eq("hero", r["hero"], "1036"); eq("damage", J.N(r["me"], "dmg"), 2000); eq("score", string.Join("-", J.A(r, "sc")), "2-0"); eq("place", r["place"], 3); eq("fights", J.A(r, "fights").Length, 2);
                var f = J.A(r, "fights")[0]; eq("fight won", J.N(f, "w"), 1); eq("fight kills", string.Join("-", J.A(f, "k")), "2-1"); eq("fight damage", string.Join("-", J.A(f, "d")), "1500-700"); eq("no winner", J.G(J.A(r, "fights")[1], "w"), null);
                eq("final hits by ability", J.N(J.A(r, "ab").First(x => J.S(x, "n") == "Spectacular Spin"), "fh"), 1); eq("ability damage", J.N(J.A(r, "ab").First(x => J.S(x, "n") == "Spectacular Spin"), "d"), 600);
                var vs = J.A(r, "vs").First(x => J.S(x, "h") == "1057"); eq("dealt", J.N(vs, "d"), 800); eq("taken, only from hits on you", J.N(vs, "t"), 250); eq("kd", J.S(vs, "k") + J.S(vs, "x"), "11");
                var sh = J.A(r, "share").First(x => J.S(x, "k") == "damage"); eq("share", J.N(sh, "p"), 0.6667); eq("share place", J.N(sh, "n"), 1);
                eq("the hero they were on", J.S(J.A(r, "kills")[0], "h") + "," + J.S(J.A(r, "deaths")[0], "h"), "1061,1057");
                if (Review206.Say(M206("r", "support.peeled", "s", 0, "h", "1057", "o", L206("1047", "1036")), HeroNameOf)[0] != "Enemy " + HeroNameOf("1057") + " helped " + HeroNameOf("1047") + " against " + HeroNameOf("1036")) throw new Exception("helped wording");
                var lt = new LocalTimelineRecord { Review = r }; AddReview206(lt); AddReview206(lt); eq("timeline events", string.Join(",", lt.Events.OrderBy(e => e.At).Select(e => EvKind(e) + "@" + e.At)), "ultready@60,ult@64,death@80,round@170,ultready@230");
                var u = J.A(r, "ults")[0]; eq("own ult kills", J.N(u, "k"), 1); eq("team ult kills", J.N(u, "tk"), 2);
                var ut = Review206.UltTimes(r); eq("held", ut.Held, 4); eq("charge", ut.Charge, ((60 - 10) + (150 - 70 - 10) + (230 - 170)) / 2.0); eq("died ready", ut.DiedReady, 0); eq("longest life", Review206.LongestLife(r), 135);
                eq("a finding listed twice is kept once", J.A(r, "finds").Count(x => J.S(x, "r") == "ult.swung"), 1);
                var mt = J.A(r, "mates")[0]; eq("healing both ways", J.S(mt, "h") + " " + J.N(mt, "g") + " " + J.N(mt, "r") + " " + r["self"], "1048 800 350 150"); eq("healing by ability", string.Join("/", J.A(r, "hab").Select(x => Convert.ToString(J.Arr(x)[0]) + J.Arr(x)[2])), "Web-Swing650/Spectacular Spin300"); eq("blocked", J.Arr(J.A(r, "blk")[0])[2], 1200);
                eq("players alive", string.Join("-", J.Arr(J.A(J.A(r, "fights")[0], "al")[1])), "65-82-2-1"); eq("kills in one life", Review206.KillsInOneLife(r), 1);
                eq("everyone", string.Join(",", J.A(r, "all").Select(x => J.S(x, "h") + ":" + J.S(x, "i") + ":" + J.S(x, "p"))), "1048:-1.5:4,1036:-0.5:3,1057:0.5:2,1047:1.5:1");
                eq("a scoreboard row finds its line", J.S(Review206.LineOf(r, 0, new[] { "1057", "1061" }), "i") + J.S(Review206.LineOf(r, 1, new[] { "1036" }), "i"), "0.5-0.5"); if (Review206.LineOf(r, 0, new[] { "1036" }) != null || Review206.LineOf(r, 1, new string[0]) != null) throw new Exception("a line for the wrong side");
                if (Review206.Say(M206("r", "fight.ledger", "s", 1, "g", -1), HeroNameOf)[0] != "Your team spent ults and lost the fight") throw new Exception("lost fight wording");
                string saved = ser.Serialize(r); foreach (var bad in new[] { "Secret", "SOURCE WORDS", U1, "\"22\"", "\"33\"" }) if (saved.Contains(bad)) throw new Exception("saved something that isn't yours or ours: " + bad);
                if (Review206.FromMatchPage(ser.DeserializeObject(ser.Serialize(Sample206("555"))), U1, out why) != null || why == null) throw new Exception("kept a match you weren't in");
                if (Review206.FromMatchPage(new Dictionary<string, object>(), U1, out why) != null || Review206.FromMatchPage(null, "", out why) != null) throw new Exception("made a review from nothing");
                foreach (var w in Review206.Rules.Keys) { var x = Review206.Say(M206("r", w, "s", 1, "h", "1036", "o", L206("1048"), "c", "alone"), HeroNameOf); if (x[0].Contains("{") || x[1] == null) throw new Exception("words for " + w); }
                if (Review206.Say(M206("r", "player.threat", "s", 1, "h", "1036", "me", 1, "o", L206("1048")), HeroNameOf)[0] != HeroNameOf("1048") + " kept killing you") throw new Exception("threat wording");
                if (Review206.Say(M206("r", "brand.newKind", "s", 0), HeroNameOf)[0] != "The enemy: new kind") throw new Exception("unknown kind: " + Review206.Say(M206("r", "brand.newKind", "s", 0), HeroNameOf)[0]);
                var ev = Review206.Events(r); var rd = FightEngine206.Build(ev, "Duelist", 300, null); if (rd.Fights.Count != 1 || rd.Fights[0].Won != true || !rd.Findings.Any(x => x.Tag == "ULT PAID OFF" && x.Text.Contains("2 kills"))) throw new Exception("fight engine doesn't use the review");
                var lost = FightEngine206.Build(new[] { new FightEvent206 { At = 50, Type = "ult", Paid = 1, Team = 1 }, new FightEvent206 { At = 60, Type = "kill" } }, "Duelist", 300, null); if (lost.Findings.Any(x => x.Tag == "ULT, NO KILL")) throw new Exception("an ult that got a team kill was called wasted");
            });
            step("2.0.6 full review: saving, the helper's path, every section on screen", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-review-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); object keepUid = J.G(cfg, "player_id"); var keepI = inspectId; var keepT = inspectTab; var keepCmp = reviewCmp206;
                try
                {
                    reviewsTest206 = dir; reviews206 = averages206 = null; cfg["player_id"] = U1; string body = ser.Serialize(Sample206(U1)), id = "123_456_789";
                    if (BridgeTake("/api/matches/" + id + "/analysis", body) != null || ReviewOf206(id) == null) throw new Exception("your match refused");
                    if (BridgeTake("/api/matches/999_999_999/analysis", ser.Serialize(Sample206("555"))) == null || ReviewOf206("999_999_999") != null) throw new Exception("someone else's match kept");
                    foreach (var bad in new[] { "/api/matches/../analysis", "/api/matches/" + id + "/record?format=json", "/api/session", "/api/breakdown/averages?hero=1036&x=1" }) if (BridgeTake(bad, body) == null) throw new Exception("took " + bad);
                    if (BridgeTake("/api/matches/" + id + "/analysis", "{") == null) throw new Exception("bad JSON kept");
                    var co = M206("n", 110, "accuracy", M206("p50", 0.34), "charge", M206("p50", 133.5), "held", M206("p50", 20.9), "abilities", M206("webcluster", M206("casts", M206("p50", 181.9), "hits", M206("p50", 76.3)), "webswing", M206("casts", M206("p50", 109), "hits", null)));
                    if (BridgeTake("/api/breakdown/averages?hero=1036", ser.Serialize(M206("cohorts", M206("top500", co)))) != null) throw new Exception("comparison numbers refused");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    reviewFor206 = id; reviewOpen206.Add("vs:1057"); var tab = ReviewTab206(id); var tx = all(tab).OfType<TextBlock>().Select(x => x.Text).ToList();
                    foreach (var need in new[] { "HOW YOU PLAYED", "ABOUT YOU", "YOUR SHARE OF YOUR TEAM", "WHO YOU FOUGHT", "THEY USED", "DAMAGE BY ABILITY", "ULTIMATE", "CASTS AND HITS", "KILLS AND DEATHS", "FIGHTS", "THE WHOLE MATCH", "HEALING WITH YOUR TEAM", "HEALING BY ABILITY", "DAMAGE BLOCKED", "PLAYERS ALIVE, YOU V THEM", "EVERYONE'S FIGHT RATING" }) if (!tx.Contains(need, StringComparer.OrdinalIgnoreCase)) throw new Exception("section missing: " + need);
                    if (!tx.Contains("100.0 / 181.9") || !tx.Contains("40% / 42%")) throw new Exception("casts against the average are wrong"); if (tx.Any(t => t.Contains("NaN") || t.Contains("Secret") || t.Contains("SOURCE"))) throw new Exception("NaN or a name on screen");
                    tab.Measure(new Size(900, 1e5)); tab.Arrange(new Rect(0, 0, 900, tab.DesiredSize.Height)); tab.UpdateLayout();
                    var bt = all((DependencyObject)BoardView(SampleBoard206(ReviewOf206(id)), id)).OfType<FrameworkElement>().ToList(); var bx = bt.OfType<TextBlock>().Select(t => t.Text).ToList();
                    foreach (var need in new[] { narrow ? "RATING" : "FIGHT RATING", "PLACE", "−1.50", "−0.50", "+0.50", "+1.50", "#1", "#4" }) if (!bx.Contains(need)) throw new Exception("scoreboard lacks " + need); if (!bt.Any(t => Equals(t.Tag, "review:heroes"))) throw new Exception("swapped heroes aren't on the scoreboard");
                    if (all((DependencyObject)BoardView(SampleBoard206(ReviewOf206(id)), "no_such_game")).OfType<TextBlock>().Any(t => t.Text == "FIGHT RATING")) throw new Exception("impact column without a review");
                    if (all(ReviewTab206("no_such_game")).OfType<TextBlock>().Any(t => t.Text == "FIGHTS")) throw new Exception("a review for a game without one");
                    for (int i = 0; i < 305; i++) { var c = new Dictionary<string, object> { { "v", 1 } }; reviews206 = reviews206 ?? Reviews206(); reviews206["old" + i] = c; c["at"] = "2020-01-01 00:00"; }
                    File.WriteAllText(ReviewsPath206, ser.Serialize(reviews206)); reviews206 = null; if (BridgeTake("/api/matches/" + id + "/analysis", body) != null || Reviews206().Count != 300 || ReviewOf206(id) == null) throw new Exception("the 300 newest aren't kept");
                    string us = BridgeUserScript("0123456789abcdef0123456789abcdef", U1, 47615); foreach (var need in new[] { "@version      1.1", "function mine(text)", "delete p.name", "delete p.uid", "if (want2.test(p))" }) if (!us.Contains(need)) throw new Exception("helper script lacks " + need);
                }
                finally { reviewsTest206 = null; reviews206 = averages206 = null; reviewFor206 = ""; reviewOpen206.Clear(); reviewCmp206 = keepCmp; inspectId = keepI; inspectTab = keepT; heads206.Clear(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; try { Directory.Delete(dir, true); } catch { } }
            });
            step("2.0.6 full review: 600 damaged matches never crash it or show NaN", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-review-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); var rnd = new Random(206); int made = 0; var keepC = reviewCtx206;
                try
                {
                    reviewsTest206 = dir; reviewCtx206 = true; Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    for (int i = 0; i < 600; i++)
                    {
                        var x = Break206(Sample206(U1), rnd, i % 3 == 0 ? 0.002 : i % 3 == 1 ? 0.01 : 0.04); Dictionary<string, object> r;
                        try { r = Review206.FromMatchPage(x, U1, out why); Review206.FromAverages(x, out why); } catch (Exception ex) { throw new Exception("match " + i + ": " + ex); }
                        // a saved file someone damaged by hand goes through the same screens
                        if (r == null) continue; if (i % 2 == 1) r = Break206(r, rnd, 0.01) as Dictionary<string, object> ?? new Dictionary<string, object>(); r["v"] = Review206.Version; made++; if (made > 220) continue;
                        reviews206 = new Dictionary<string, object> { { "g", ser.DeserializeObject(ser.Serialize(r)) } }; reviewsAt206 = DateTime.MinValue; reviewFor206 = "";
                        try { var t = ReviewTab206("g"); t.Measure(new Size(860, 1e5)); t.Arrange(new Rect(0, 0, 860, t.DesiredSize.Height)); t.UpdateLayout(); foreach (var tb in all(t).OfType<TextBlock>()) if (tb.Text.Contains("NaN") || tb.Text.Contains("∞")) throw new Exception("shows " + tb.Text); FightEngine206.Build(Review206.Events(J.G(reviews206, "g")), "Duelist", 300, HeroNameOf); } catch (Exception ex) { throw new Exception("screen " + i + ": " + ex); }
                    }
                    if (made < 100) throw new Exception("only " + made + " usable matches: the test isn't testing");
                }
                finally { reviewsTest206 = null; reviews206 = averages206 = null; reviewFor206 = ""; reviewCtx206 = keepC; heads206.Clear(); try { Directory.Delete(dir, true); } catch { } }
            });
        }
    }
}
