// Timestream 3.0.3: which ability made your final hits, and which one killed you (2026-12-24). Only from the collector (0.9.4 on), which reads the
// icon in the kill feed: me.finalHitsByAbility and me.deathsByAbility = [{heroId, name or null, count}]. Saved as "fa" and "da" = [{h, n, c}].
// Final hits, not damage. An icon that wasn't recognized counts as unknown, and the page always says how many there were.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    internal static class Ways303
    {
        internal const int MaxRows = 60, MaxCount = 200, Often = 3;   // a killer is named in words from 3 deaths in 2 games on
        internal class Way { public string Hero = "", Name = ""; public int N, Games; }
        internal class Sum { public List<Way> Known = new List<Way>(); public int Unknown, Games; public int Named { get { return Known.Sum(w => w.N); } } public int All { get { return Named + Unknown; } } }

        // one list as the collector sent it. A row that doesn't fit is left out, the match itself is never refused; null = nothing usable
        internal static object[] Clean(object list)
        {
            var a = list as object[]; if (a == null) return null; var o = new List<object>();
            foreach (var x in a.Take(MaxRows))
            {
                var d = x as Dictionary<string, object>; object cv, nv; double c; string h = ExternalIngestSource.Str(d, "heroId"); if (d == null || h.Length != 4 || !h.All(ch => ch >= '0' && ch <= '9')) continue;
                if (!d.TryGetValue("count", out cv) || cv == null || !ExternalIngestSource.Num(cv, out c) || !(c >= 1 && c <= MaxCount) || c != Math.Floor(c)) continue;
                var r = new Dictionary<string, object> { { "h", h }, { "c", c } }; string n = d.TryGetValue("name", out nv) ? (nv as string ?? "").Trim() : ""; if (n.Length > 0 && n.Length <= 60) r["n"] = n; o.Add(r);   // no "n" = unknown
            }
            return o.Count == 0 ? null : o.ToArray();
        }
        internal static void Keep(Dictionary<string, object> e, Dictionary<string, object> me)
        {
            if (me == null) return; object v; foreach (var k in new[] { new[] { "finalHitsByAbility", "fa" }, new[] { "deathsByAbility", "da" } }) if (me.TryGetValue(k[0], out v)) { var l = Clean(v); if (l != null) e[k[1]] = l; }
        }
        // official(hero, name) = the ability's name as the hero page writes it, "" when that hero has none like it: then it counts as unknown
        internal static Sum Add(IEnumerable<object> games, string key, string onlyHero, Func<string, string, string> official)
        {
            var s = new Sum(); var by = new Dictionary<string, Way>();
            foreach (var g in games)
            {
                var rows = J.A(g, key).Where(x => J.N(x, "c") >= 1 && J.N(x, "c") <= MaxCount && (onlyHero == "" || J.S(x, "h") == onlyHero)).ToList(); if (rows.Count == 0) continue; s.Games++; var seen = new HashSet<string>();
                foreach (var x in rows)
                {
                    string h = J.S(x, "h"), n = J.S(x, "n") == "" ? "" : official(h, J.S(x, "n")) ?? ""; int c = (int)J.N(x, "c"); if (n == "") { s.Unknown += c; continue; }
                    Way w; string k = h + "|" + n; if (!by.TryGetValue(k, out w)) by[k] = w = new Way { Hero = h, Name = n }; w.N += c; if (seen.Add(k)) w.Games++;
                }
            }
            s.Known = by.Values.OrderByDescending(w => w.N).ThenByDescending(w => w.Games).ThenBy(w => w.Hero + w.Name, StringComparer.Ordinal).ToList(); return s;
        }
        internal static string Seen(Sum s, string one, string many) { return s.All + " " + (s.All == 1 ? one : many) + " seen, " + (s.Unknown == 0 ? "every ability recognized" : s.Unknown + " with an ability that wasn't recognized") + "."; }
        // the killer that comes back; "" when nothing does, or two are level
        internal static Way Back(Sum s) { return s.Known.Count > 0 && s.Known[0].N >= Often && s.Known[0].Games >= 2 && (s.Known.Count == 1 || s.Known[1].N < s.Known[0].N) ? s.Known[0] : null; }
    }

    public partial class MainWindow
    {
        static string Plain303(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        object AbilityOf303(string hero, string name) { var h = Get(hero); string p = Plain303(name); return h == null || p == "" ? null : J.A(h.Raw, "abil").FirstOrDefault(a => Plain303(J.S(a, "n")) == p); }
        string AbilityName303(string hero, string name) { var a = AbilityOf303(hero, name); return a == null ? "" : J.S(a, "n"); }

        // rows: ability with its icon, whose it is, how often
        FrameworkElement WayRows303(Ways303.Sum s, int max, bool games, string count)
        {
            var o = new StackPanel(); Func<Grid> cols = () => games ? U.Cols(1.5, 1.2, 0.6, 0.6) : U.Cols(1.5, 1.2, 0.6); var h = cols(); int i = 0; foreach (var t in games ? new[] { "ABILITY", "HERO", count, "GAMES" } : new[] { "ABILITY", "HERO", count }) { h.Children.Add(CellH206(t, i, i > 1)); i++; } o.Children.Add(HoverRow(h));
            foreach (var w in s.Known.Take(max))
            {
                var r = cols(); var nm = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; var ic = U.Bmp(J.S(AbilityOf303(w.Hero, w.Name), "ic"), 64); if (ic != null) { var gl = U.Glyph(ic, 22); gl.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(gl, Dock.Left); nm.Children.Add(gl); } else { var no = new Border { Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0), Tag = "ways:noicon" }; DockPanel.SetDock(no, Dock.Left); nm.Children.Add(no); }   // no picture for it: the names still line up
               
                var tx = U.T(w.Name, 12.5, P.Text); tx.TextWrapping = TextWrapping.Wrap; tx.VerticalAlignment = VerticalAlignment.Center; nm.Children.Add(tx); r.Children.Add(U.At(nm, 0)); var hc = HeroCell206(w.Hero); Grid.SetColumn(hc, 1); r.Children.Add(hc); r.Children.Add(Cell206(w.N.ToString(CultureInfo.InvariantCulture), P.Text, 2, true, true)); if (games) r.Children.Add(Cell206(w.Games.ToString(CultureInfo.InvariantCulture), P.Dim, 3));
                var row = HoverRow(r); row.Tag = "ways:row"; o.Children.Add(row);
            }
            int more = s.Known.Skip(max).Sum(w => w.N); if (more > 0) o.Children.Add(Line206("Other abilities: " + more, 12.5, P.Dim, 3)); if (s.Unknown > 0) { var u = Line206("Not recognized: " + s.Unknown, 12.5, P.Dim, 3); u.Tag = "ways:unknown"; o.Children.Add(u); }
            return o;
        }

        // ------------------------------------------------------------ MATCH: only a game the collector sent with it
        FrameworkElement OwnWays303(string id, You206.Game g)
        {
            var one = new[] { g.Raw }; var hit = Ways303.Add(one, "fa", "", AbilityName303); var die = Ways303.Add(one, "da", "", AbilityName303); if (hit.All + die.All == 0) return null; var s = new StackPanel { Tag = "review:own:ways" };
            if (hit.All > 0) { s.Children.Add(Head206T("ABILITIES THAT GOT YOUR FINAL HITS", "final hits, not damage")); double fh = g.Num("fh"); s.Children.Add(Line206(Ways303.Seen(hit, "final hit", "final hits") + (fh > hit.All ? " The scoreboard says " + Num(fh, "0") + "." : ""), 12.5, P.Dim)); s.Children.Add(WayRows303(hit, 8, false, "FINAL HITS")); }
            if (die.All > 0)
            {
                s.Children.Add(Head206T("ABILITIES THAT KILLED YOU", "the final hit on you, not all the damage")); double d = g.Num("d"); s.Children.Add(Line206(Ways303.Seen(die, "death", "deaths") + (d > die.All ? " The scoreboard says " + Num(d, "0") + "." : ""), 12.5, P.Dim));
                var top = die.Known.FirstOrDefault(); if (top != null && top.N >= 2 && die.Known.Count(w => w.N == top.N) == 1) { var l = Line206(HeroNameOf(top.Hero) + "'s " + top.Name + " got you " + (top.N == 2 ? "twice" : top.N + " times") + " in this game.", 13, P.Text, 2); l.Tag = "ways:says"; s.Children.Add(l); } s.Children.Add(WayRows303(die, 8, false, "DEATHS"));
            }
            return s;
        }

        // ------------------------------------------------------------ YOU: over all games that have it
        FrameworkElement YouWays303(List<You206.Game> all)
        {
            var gs = all.Where(g => youHero206 == "" || g.Hero == youHero206).Select(g => g.Raw).ToList(); var hit = Ways303.Add(gs, "fa", youHero206, AbilityName303); var die = Ways303.Add(gs, "da", "", AbilityName303); if (hit.All + die.All == 0) return null;
            var s = new StackPanel { Tag = "you:ways" }; s.Children.Add(U.Section("Abilities behind your final hits and deaths")); var back = Ways303.Back(die);
            if (back != null) { var l = Line206(HeroNameOf(back.Hero) + "'s " + back.Name + " keeps getting you: " + back.N + " deaths in " + GamesN206(back.Games) + ".", 13, P.Text); l.Tag = "ways:says"; s.Children.Add(l); }
            if (hit.All > 0) { s.Children.Add(Head206T("ABILITIES THAT GOT YOUR FINAL HITS", "final hits, not damage")); s.Children.Add(Line206(Ways303.Seen(hit, "final hit", "final hits"), 12.5, P.Dim)); s.Children.Add(WayRows303(hit, 6, true, "FINAL HITS")); }
            if (die.All > 0) { s.Children.Add(Head206T("ABILITIES THAT KILLED YOU", "the final hit on you, not all the damage")); s.Children.Add(Line206(Ways303.Seen(die, "death", "deaths"), 12.5, P.Dim)); s.Children.Add(WayRows303(die, 6, true, "DEATHS")); }
            int with = gs.Count(g => J.A(g, "fa").Length + J.A(g, "da").Length > 0); s.Children.Add(Line206("From " + with + " of " + GamesN206(gs.Count) + ". Older games don't have this. Your collector reads the icons in the kill feed after you turn on its extras, and some weapons have looks it can't recognize, so the order can be off when many are unknown.", 11.5, P.Dim2, 6)); return s;
        }

        // pictures only: a made-up game, never saved
        StackPanel WaysSample303()
        {
            Func<string, string, int, object> w = (h, n, c) => M206("h", h, "n", n, "c", c); var g = You206.From("sample", M206("t", 1797000000, "mode", "Quick Play", "map", "Test Map", "hero", "1036", "out", "win", "dur", 600, "k", 20, "d", 6, "a", 3, "ln", M206("fh", 15),
                "fa", L206(w("1036", "Amazing Combo", 5), w("1036", "Get Over Here!", 2), w("1036", "Spider-Power", 1), w("1036", "", 5)), "da", L206(w("1036", "Amazing Combo", 3), w("1036", "Spectacular Spin", 1), w("1067", "Shadow Scythe", 2), w("1048", "", 1))), h => "Duelist", HeroNameOf);
            var s = new StackPanel { Margin = new Thickness(16) }; string was = youHero206; youHero206 = ""; s.Children.Add(U.Card(OwnWays303("sample", g))); s.Children.Add(U.Card(YouWays303(new List<You206.Game> { g, g }))); youHero206 = was; return s;
        }

        // ------------------------------------------------------------ self-tests, with made-up games: no real match has sent this yet
        void Ways303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c))); Func<DependencyObject, string> said = d => string.Join(" | ", all(d).OfType<TextBlock>().Select(t => t.Text ?? ""));
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer(); Func<string, object, int, Dictionary<string, object>> row = (h, n, c) => M206("heroId", h, "name", n, "count", c);
            Func<object, object, IngestResult> send = (fa, da) =>
            {
                var me = M206("heroIds", L206("1036"), "kills", 12, "deaths", 4, "assists", 3, "finalHits", 9); if (fa != null) me["finalHitsByAbility"] = fa; if (da != null) me["deathsByAbility"] = da;
                return ExternalIngestSource.Validate(ser.Serialize(M206("schema", ExternalIngestSource.Schema, "source", M206("name", "test", "kind", "ocr"), "match", M206("endedAt", "2026-12-20T20:00:00Z", "mode", "Quick Play", "result", "win", "durationSec", 600), "me", me)));
            };
            Func<IngestResult, object> saved = r => { if (!r.Ok) throw new Exception("refused: " + r.Why); var e = M206("t", 1797000000, "hero", "1036", "dur", 600, "out", "win", "mode", "Quick Play", "map", "Test Map", "name", "collector", "k", 12, "d", 4, "a", 3); AddCaptureParts(e, r); return ser.DeserializeObject(ser.Serialize(e)); };
            var hits = L206(row("1036", "Amazing Combo", 4), row("1036", "Spider-Power", 1), row("1036", null, 3)); var deaths = L206(row("1048", null, 1), row("1036", "Get Over Here!", 2));
            step("3.0.3 abilities behind final hits: a collector file is kept, damaged rows are left out, the match is never refused", () =>
            {
                var o = saved(send(hits, deaths)); eq("hits", string.Join(" ", J.A(o, "fa").Select(x => J.S(x, "h") + ":" + J.S(x, "n") + ":" + J.N(x, "c"))), "1036:Amazing Combo:4 1036:Spider-Power:1 1036::3"); eq("deaths", J.A(o, "da").Length, 2);
                foreach (object bad in new object[] { "x", 7, M206("a", 1), L206(), L206("x", null, 5), L206(row("Spider", "x", 1)), L206(row("1036", "x", 0)), L206(row("1036", "x", -2)), L206(row("1036", "x", 100000)), L206(M206("heroId", "1036", "name", "x", "count", 1.5)), L206(M206("heroId", "1036", "name", "x")) }) eq("bad", (saved(send(bad, bad)) as IDictionary<string, object>).ContainsKey("fa"), false);
                eq("one bad row", J.A(saved(send(L206(row("1036", "Amazing Combo", 2), row("1036", "x", -1)), null)), "fa").Length, 1); eq("too many", J.A(saved(send(Enumerable.Repeat((object)row("1036", "Amazing Combo", 1), 300).ToArray(), null)), "fa").Length, Ways303.MaxRows);
                var keep = (Dictionary<string, object>)saved(send(null, null)); eq("older game", keep.ContainsKey("fa") || keep.ContainsKey("da"), false); eq("filled from the other record", FillMissing(keep, (Dictionary<string, object>)o) && J.A(keep, "fa").Length == 3 && J.A(keep, "da").Length == 2, true);
            });
            step("3.0.3 abilities behind final hits: unknown ones are counted, a word that is no ability of that hero never shows", () =>
            {
                var a = saved(send(hits, deaths)); var b = saved(send(L206(row("1036", "amazing combo", 1), row("1036", "Some Player", 2)), L206(row("1036", "Get Over Here!", 1)))); var s = Ways303.Add(new[] { a, b, saved(send(null, null)) }, "fa", "", AbilityName303);
                eq("sum", string.Join(" ", s.Known.Select(w => w.Name + ":" + w.N + ":" + w.Games)) + " unknown " + s.Unknown + " games " + s.Games, "Amazing Combo:5:2 Spider-Power:1:1 unknown 5 games 2"); eq("says", Ways303.Seen(s, "final hit", "final hits"), "11 final hits seen, 5 with an ability that wasn't recognized.");
                var d = Ways303.Add(new[] { a, b }, "da", "", AbilityName303); eq("comes back", Ways303.Back(d) == null ? "" : Ways303.Back(d).Name + Ways303.Back(d).N, "Get Over Here!3"); eq("one game is not a habit", Ways303.Back(Ways303.Add(new[] { a }, "da", "", AbilityName303)) == null, true); eq("other hero", Ways303.Add(new[] { a }, "fa", "1048", AbilityName303).All, 0);
            });
            step("3.0.3 abilities behind final hits: match page and You, wide and narrow, nothing for older games", () =>
            {
                bool was = narrow; string hero = youHero206; try
                {
                    foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; youHero206 = ""; var g = You206.From("ways", saved(send(hits, deaths)), h => "Duelist", HeroNameOf); var old = You206.From("old", saved(send(null, null)), h => "Duelist", HeroNameOf); if (OwnWays303("old", old) != null || YouWays303(new List<You206.Game> { old }) != null) throw new Exception("shows without the numbers");
                        foreach (var e in new[] { OwnWays303("ways", g), YouWays303(new List<You206.Game> { g, g, old }) })
                        {
                            e.Measure(new Size(nw ? 600 : 1200, 4000)); e.Arrange(new Rect(0, 0, nw ? 600 : 1200, 4000)); string t = said(e); foreach (var need in new[] { "Amazing Combo", "Not recognized: ", "Get Over Here!", "not damage" }) if (!t.Contains(need)) throw new Exception("no " + need + " in " + t); if (t.Contains("NaN")) throw new Exception(t); var bad = TextFaults303(e); if (bad.Count > 0) throw new Exception((nw ? "narrow " : "wide ") + bad[0]);
                        }
                        if (!said(OwnWays303("ways", g)).Contains("8 final hits seen, 3 with an ability that wasn't recognized. The scoreboard says 9.")) throw new Exception("count: " + said(OwnWays303("ways", g)));
                    }
                }
                finally { narrow = was; youHero206 = hero; }
            });
        }
    }
}
