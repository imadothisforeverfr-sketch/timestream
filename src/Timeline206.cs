// Timestream 2.1.x: the collector's own reading of the whole match (match-ingest.v1 "timeline", collector 0.7.0 on), so the full match page
// (Match206.cs, Board206.cs) also fills for games read off your screen. docs/INGEST_CONTRACT.md has the shape.
// Only numbers and hero IDs are taken over, key by key: anything else in it, a name included, never gets further than here.
// All or nothing: the kills point at rows of the scoreboard by number, so one wrong row could blame the wrong player. A timeline that
// doesn't fit is left out and said so; the match itself is still saved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RivalsCompanion
{
    internal static class Timeline206
    {
        internal const double Enough = 0.8;   // under this part of the match's kills seen, counts built on them (first kills, kills in won fights) aren't shown
        class Bad : Exception { public Bad(string m) : base(m) { } }
        static double Need(object o, string k, double max, string at) { object v; double n; var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out v) || !ExternalIngestSource.Num(v, out n) || n < 0 || n > max) throw new Bad(at + "." + k); return n; }
        static double At(object o, double max, string at) { double n; if (!ExternalIngestSource.Num(o, out n) || n < 0 || n > max) throw new Bad(at); return n; }
        static object[] List(Dictionary<string, object> t, string k, int max) { object v; if (!t.TryGetValue(k, out v) || v == null) return new object[0]; var a = v as object[]; if (a == null || a.Length > max) throw new Bad(k + " isn't a list of up to " + max); return a; }
        static bool Hero(object o) { var s = o as string; return s != null && s.Length == 4 && s.All(c => c >= '0' && c <= '9'); }

        // null = none, or it doesn't fit (then why says what). The names are the ones a saved match uses; "rv" stays the replay file's own.
        internal static Dictionary<string, object> Clean(object raw, out string why)
        {
            why = ""; if (raw == null) return null;
            try
            {
                var t = raw as Dictionary<string, object>; if (t == null) throw new Bad("it isn't an object"); if (Need(t, "v", 1e6, "timeline") != 1) throw new Bad("v isn't 1");
                var o = new Dictionary<string, object>(); var lob = new List<object>(); int mine = 0;
                foreach (var x in List(t, "lob", 24))
                {
                    double s = Need(x, "s", 1, "lob"), me = Need(x, "me", 1, "lob"); if (s != Math.Floor(s) || me != Math.Floor(me) || me == 1 && s != 1) throw new Bad("lob side"); if (me == 1 && ++mine > 1) throw new Bad("two rows of yours");
                    var hs = J.A(x, "h"); if (!hs.All(Hero)) throw new Bad("lob.h"); var r = new Dictionary<string, object> { { "s", (int)s }, { "me", (int)me }, { "h", hs.Take(12).ToArray() } };
                    foreach (var k in new[] { "k", "d", "a", "fh", "dmg", "heal", "blk", "fk", "fd", "kw" }) if (J.G(x, k) != null) r[k == "blk" ? "tk" : k] = Need(x, k, 1e7, "lob");   // not read = not there, never 0
                    if (Aw(J.S(x, "aw")) != "") r["aw"] = J.S(x, "aw");
                    lob.Add(r);
                }
                var kl = new List<object>();
                foreach (var x in List(t, "kl", 1000))
                {
                    var a = x as object[]; if (a == null || a.Length != 6) throw new Bad("kl row"); double at = At(a[0], 7199.99, "kl time"), side, by, of; if (!ExternalIngestSource.Num(a[1], out side) || Math.Abs(side) != 1) throw new Bad("kl side");
                    if (!ExternalIngestSource.Num(a[2], out by) || !ExternalIngestSource.Num(a[3], out of) || new[] { by, of }.Any(i => i < -1 || i >= lob.Count && i != -1 || i != Math.Floor(i))) throw new Bad("kl player row");
                    if (a.Skip(4).Any(h => !(h is string && (string)h == "") && !Hero(h))) throw new Bad("kl hero"); kl.Add(new object[] { at, (int)side, (int)by, (int)of, a[4], a[5] });
                }
                var ft = new List<object>(); foreach (var x in List(t, "ft", 200)) { double s = Need(x, "s", 7199.99, "ft"), e = Need(x, "e", 7199.99, "ft"), us = Need(x, "us", 1000, "ft"), th = Need(x, "th", 1000, "ft"), w; if (e < s || !ExternalIngestSource.Num(J.G(x, "w"), out w) || w != 1 && w != 0 && w != -1) throw new Bad("ft row"); ft.Add(new Dictionary<string, object> { { "s", s }, { "e", e }, { "w", (int)w }, { "us", us }, { "th", th } }); }
                var uc = new List<object>(); foreach (var x in List(t, "uc", 1500)) { var a = x as object[]; if (a == null || a.Length != 2) throw new Bad("uc row"); uc.Add(new object[] { At(a[0], 7199.99, "uc time"), At(a[1], 100, "uc percent") }); }
                var rd = new List<object>(); foreach (var x in List(t, "rounds", 10)) { var r = new Dictionary<string, object> { { "at", Need(x, "at", 7199.99, "rounds") } }; if (J.G(x, "w") != null) { double w = Need(x, "w", 1, "rounds"); if (w != Math.Floor(w)) throw new Bad("rounds.w"); r["w"] = (int)w; } rd.Add(r); }
                var tm = new Dictionary<string, object>(); foreach (var k in new[] { "us", "them", "kp", "dmg", "heal" }) if (J.G(J.G(t, "tm"), k) != null) tm[k] = Need(J.G(t, "tm"), k, k == "us" || k == "them" ? 1000 : 100, "tm");
                var seen = new Dictionary<string, object>(); foreach (var k in new[] { "from", "to", "gap", "kills", "of" }) if (J.G(J.G(t, "seen"), k) != null) seen[k] = Need(J.G(t, "seen"), k, 7200, "seen");
                if (lob.Count > 0) o["lob"] = lob.ToArray(); if (kl.Count > 0) o["kl"] = kl.ToArray(); if (ft.Count > 0) o["ft"] = ft.ToArray(); if (uc.Count > 0) o["uc"] = uc.ToArray();
                if (rd.Count > 1 || rd.Any(r => J.G(r, "w") != null)) o["rounds"] = rd.ToArray(); if (tm.Count > 0) o["tm"] = tm; if (seen.Count > 0 && lob.Count + kl.Count > 0) o["seen"] = seen;
                return o.Count > 0 ? o : null;
            }
            catch (Bad ex) { why = ex.Message; return null; }
        }
        // a match whose end scoreboard was read but not the match itself (the collector started late, or couldn't read this screen while you
        // played): its rows still make the scoreboard. Heroes and numbers only, like the rows of a timeline. null = no usable rows.
        internal static string Aw(string s) { return s == "MVP" || s == "SVP" ? s : ""; }   // 3.0.3: the best player of the winners / of the losers
        internal static Dictionary<string, object> FromLobby(object[] rows)
        {
            if (rows == null || rows.Length < 2) return null; var own = rows.Where(x => (J.G(x, "isMe") as bool?) == true).ToList(); double mine; if (own.Count != 1 || !ExternalIngestSource.Num(J.G(own[0], "team"), out mine)) return null;
            var names = new[] { new[] { "k", "kills" }, new[] { "d", "deaths" }, new[] { "a", "assists" }, new[] { "dmg", "damageDealt" }, new[] { "heal", "healingGiven" }, new[] { "tk", "damageBlocked" } }; var lob = new List<object>(); double of = 0;
            foreach (var x in rows)
            {
                double team; if (!ExternalIngestSource.Num(J.G(x, "team"), out team)) return null; var r = new Dictionary<string, object> { { "s", team == mine ? 1 : 0 }, { "me", x == own[0] ? 1 : 0 }, { "h", J.A(x, "heroIds").Where(Hero).Take(12).ToArray() } };
                foreach (var n in names) { double v; if (ExternalIngestSource.Num(J.G(x, n[1]), out v) && v >= 0 && v <= 1e7) r[n[0]] = v; } if (r.ContainsKey("d")) of += (double)r["d"]; if (Aw(J.S(x, "award")) != "") r["aw"] = J.S(x, "award"); lob.Add(r);
            }
            return new Dictionary<string, object> { { "lob", lob.ToArray() }, { "seen", new Dictionary<string, object> { { "from", 0.0 }, { "to", 0.0 }, { "gap", 0.0 }, { "kills", 0.0 }, { "of", of } } } };
        }
        internal static bool BoardOnly(object raw) { var s = J.G(raw, "seen"); return s != null && J.N(s, "to") == 0 && J.N(s, "kills") == 0; }
        // the scoreboard, the kills that point into it, the fights made of them, and how much was seen: they only fit together, so they move together
        internal static readonly string[] Together = { "lob", "kl", "ft", "seen" };
        // how much of the match's kills were seen, 0..1. A replay file has them all.
        internal static double Cover(object raw) { var s = J.G(raw, "seen"); if (s == null) return 1; double k = J.N(s, "kills"), of = J.N(s, "of"); return of > 0 ? Math.Min(1, (double.IsNaN(k) ? 0 : k) / of) : k > 0 ? 1 : 0; }
        // "" = the whole match was watched
        internal static string SeenText(object raw, double dur)
        {
            var s = J.G(raw, "seen"); if (s == null) return ""; if (BoardOnly(raw)) return (J.S(raw, "name") == Own303.Source ? "Timestream" : "Your collector") + " read the end scoreboard of this game, not the match itself. Fights, deaths, ults and the coach's read need the match." ; double from = J.N(s, "from"), to = J.N(s, "to"), gap = J.N(s, "gap"), k = J.N(s, "kills"), of = J.N(s, "of");
            bool late = from > 15, early = dur - to > 15, hole = gap > 10, few = of > 0 && k < of * 0.95; if (!late && !early && !hole && !few) return ""; var o = new List<string>();
            if (late || early) o.Add("Your collector watched " + (late ? CoachsRead.Clock(from) : "the start") + " to " + (early ? CoachsRead.Clock(to) : "the end") + " of this " + (dur > 0 ? CoachsRead.Clock(dur) + " " : "") + "match.");
            if (hole) o.Add((o.Count == 0 ? "Your collector" : "It") + " couldn't see the game for " + Math.Round(gap) + " s of it."); if (few) o.Add((o.Count == 0 ? "Your collector" : "It") + " saw " + Num0(k) + " of the " + Num0(of) + " kills.");
            return string.Join(" ", o) + (J.A(raw, "lob").Length >= 10 ? " The scoreboard is complete; everything" : " Everything") + " about kills, deaths, ults and fights is only what was seen" + (Cover(raw) < Enough ? ", so this game gets no match score." : ".");
        }
        static string Num0(double v) { return double.IsNaN(v) ? "0" : v.ToString("0", CultureInfo.InvariantCulture); }
    }

    public partial class MainWindow
    {
        // top of the match page, only when a part of the match is missing
        FrameworkElement SeenLine206(You206.Game g) { string t = Timeline206.SeenText(g.Raw, g.Dur); if (t == "") return null; var x = Line206(t, 12.5, P.Yellow, 4); x.Tag = "review:seen"; return x; }

        // a file like the collector's: the sample replay's match, without what a screen can't show
        string SampleTimeline206(System.Web.Script.Serialization.JavaScriptSerializer ser)
        {
            var r = Replay206.Read(ser.Serialize(SampleReplay206()), "me"); var p = (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(r.Parts()));
            foreach (var x in J.A(p, "lob").OfType<Dictionary<string, object>>()) { foreach (var k in new[] { "tk", "u", "uk" }) x.Remove(k); x["blk"] = 1200; } foreach (var x in J.A(p, "ft").OfType<Dictionary<string, object>>()) foreach (var k in new[] { "uu", "ut", "du", "dt", "hu", "ht", "me" }) x.Remove(k);
            var tm = (Dictionary<string, object>)J.G(p, "tm"); foreach (var k in tm.Keys.ToList()) if (!new[] { "us", "them", "kp", "dmg", "heal" }.Contains(k)) tm.Remove(k);
            var tl = M206("v", 1, "lob", J.G(p, "lob"), "kl", J.G(p, "kl"), "ft", J.G(p, "ft"), "uc", J.G(p, "uc"), "tm", tm, "rounds", J.A(p, "rounds").Select(x => (object)M206("at", J.N(x, "at"))).ToArray(), "seen", M206("from", 0, "to", 300, "gap", 0, "kills", 10, "of", 10));
            var ev = (object[])ser.DeserializeObject(ser.Serialize(r.Events.ToArray())); foreach (var d in ev.Select(x => J.G(x, "data") as Dictionary<string, object>).Where(d => d != null)) d.Remove("nearestM");
            return ser.Serialize(M206("schema", "match-ingest.v1", "source", M206("name", "Timestream-Collector", "kind", "screen-capture", "confidence", 0.9), "match", M206("endedAt", DateTimeOffset.Now.AddMinutes(-5).ToString("o"), "mode", "Competitive", "map", "Test Map", "result", "loss", "durationSec", 300),
                "me", M206("heroIds", new object[] { "1036" }, "kills", 3, "deaths", 2, "assists", 1, "finalHits", 3, "damageDealt", 5000), "events", ev, "timeline", tl));
        }
        void Timeline206SelfTests(Action<string, Action> step)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            string good = null; Func<string> file = () => good ?? (good = SampleTimeline206(ser)); Func<string, string> role = h => { var x = Get(h); return x == null ? "" : x.Role; };
            Func<IngestResult, object> saved = r => { var e = M206("t", 1797000000, "hero", "1036", "dur", 300, "out", "loss", "mode", "Competitive", "name", r.Source, "k", 3, "d", 2, "a", 1); AddCaptureParts(e, r); return ser.DeserializeObject(ser.Serialize(e)); };
            Func<Action<Dictionary<string, object>, Dictionary<string, object>>, IngestResult> with = change => { var f = (Dictionary<string, object>)ser.DeserializeObject(file()); change(f, (Dictionary<string, object>)f["timeline"]); return ExternalIngestSource.Validate(ser.Serialize(f)); };
            Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c)));
            Func<object, bool, StackPanel> page = (o, nw) => { bool k = narrow; try { narrow = nw; var g = You206.From("x206t", o, role, HeroNameOf); if (g == null) return null; var pg = (StackPanel)OwnTab206("x206t", g); pg.Measure(new Size(nw ? 700 : 1200, 6000)); pg.Arrange(new Rect(0, 0, nw ? 700 : 1200, 6000)); return pg; } finally { narrow = k; } };
            Func<StackPanel, List<string>> texts = p => tree(p).SelectMany(x => new[] { x is TextBlock ? ((TextBlock)x).Text : null, x is FrameworkElement ? ((FrameworkElement)x).ToolTip as string : null }).Where(x => !string.IsNullOrEmpty(x)).ToList();

            step("2.1 collector match page: the timeline is read under the saved match's names, without names, player IDs or a replay mark", () =>
            {
                var r = ExternalIngestSource.Validate(file()); eq("ok", r.Why + "|" + r.TimelineWhy, "|"); eq("parts", string.Join(" ", r.Replay.Keys.OrderBy(k => k, StringComparer.Ordinal)), "ft kl lob rounds seen tm uc"); var o = saved(r); eq("no replay mark", J.G(o, "rv") == null && !FromReplay206(o), true);
                r = with((f, t) => { t["note"] = "SecretName"; ((Dictionary<string, object>)J.A(t, "lob")[0])["name"] = "SecretName"; ((Dictionary<string, object>)J.A(t, "ft")[0])["who"] = "SecretName"; }); eq("still fits", r.TimelineWhy, ""); if (ser.Serialize(saved(r)).Contains("Secret")) throw new Exception("a name was kept");
                r = with((f, t) => { ((Dictionary<string, object>)J.A(t, "lob")[0])["aw"] = "SVP"; ((Dictionary<string, object>)J.A(t, "lob")[1])["aw"] = "SecretName"; }); eq("the award, and nothing else in its place", string.Join("|", J.A(r.Replay, "lob").Take(2).Select(x => J.S(x, "aw"))), "SVP|");
                r = with((f, t) => ((Dictionary<string, object>)J.A(t, "lob")[0])["uid"] = "123456789"); eq("a player ID refuses the file", r.Ok, false);
                r = with((f, t) => f.Remove("timeline")); eq("no timeline", r.Ok && r.Replay == null && r.TimelineWhy == "", true);
            });
            step("2.1 collector match page: an end scoreboard without the match still fills the scoreboard, and the whole match replaces it", () =>
            {
                Func<int, bool, Dictionary<string, object>> row = (team, me) => M206("team", team, "isMe", me, "heroIds", new object[] { "1036" }, "kills", 5, "deaths", 2, "assists", null, "damageDealt", 9000, "healingGiven", 0, "damageBlocked", 100, "name", "SecretName");
                Func<object[], IngestResult> bare = l => with((f, t) => { f.Remove("timeline"); f.Remove("events"); f["lobby"] = l; }); var r = bare(new object[] { row(1, false), row(1, false), row(0, true), row(0, false) }); eq("ok", r.Why, "");
                var o = saved(r); eq("rows", J.A(o, "lob").Length, 4); eq("sides", string.Join("", J.A(o, "lob").Select(x => J.N(x, "s") + "" + J.N(x, "me"))), "00001110"); eq("not read", J.G(J.A(o, "lob")[0], "a") == null, true); if (ser.Serialize(o).Contains("Secret")) throw new Exception("a name was kept");
                var pg = page(o, false); if (pg == null || !tree(pg).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "review:own:board"))) throw new Exception("no scoreboard"); if (!texts(pg).Any(x => x.Contains("read the end scoreboard"))) throw new Exception("not said that the match is missing");
                eq("nobody marked as you", bare(new object[] { row(0, false), row(1, false) }).Replay == null, true);
                var keep = (Dictionary<string, object>)o; var whole = (Dictionary<string, object>)saved(ExternalIngestSource.Validate(file())); eq("filled", FillMissing(keep, whole) && keep.ContainsKey("kl") && J.A(keep, "lob").Length == J.A(whole, "lob").Length, true);
                eq("never the other way", FillMissing(whole, (Dictionary<string, object>)saved(r)) && !whole.ContainsKey("kl"), false);
            });
            step("2.1 collector match page: a timeline that doesn't fit is left out whole and said so, the match is kept", () =>
            {
                Func<Dictionary<string, object>, string, int, Dictionary<string, object>> row = (t, k, i) => (Dictionary<string, object>)J.A(t, k)[i]; Func<Dictionary<string, object>, object[]> k0 = t => (object[])J.A(t, "kl")[0];
                var bad = new Dictionary<string, Action<Dictionary<string, object>, Dictionary<string, object>>> {
                    { "other version", (f, t) => t["v"] = 2 }, { "text", (f, t) => f["timeline"] = "x" }, { "row out of range", (f, t) => k0(t)[2] = 5 }, { "half row", (f, t) => k0(t)[2] = 1.5 }, { "name as hero", (f, t) => k0(t)[4] = "Someone" }, { "bad side", (f, t) => k0(t)[1] = 0 }, { "short kill", (f, t) => J.A(t, "kl")[0] = new object[] { 1, 1 } }, { "time", (f, t) => k0(t)[0] = 9000 },
                    { "two of you", (f, t) => { foreach (int i in new[] { 0, 1, 2, 3, 4 }) { row(t, "lob", i)["s"] = 1; row(t, "lob", i)["me"] = 1; } } }, { "negative", (f, t) => row(t, "lob", 0)["dmg"] = -5 }, { "word", (f, t) => row(t, "lob", 0)["k"] = "many" }, { "hero", (f, t) => row(t, "lob", 0)["h"] = new object[] { "Loki" } }, { "fight backwards", (f, t) => row(t, "ft", 0)["e"] = 0 }, { "fight result", (f, t) => row(t, "ft", 0)["w"] = 3 },
                    { "charge", (f, t) => t["uc"] = new object[] { new object[] { 5, 250 } } }, { "too many", (f, t) => t["ft"] = Enumerable.Repeat(J.A(t, "ft")[0], 201).ToArray() }, { "list", (f, t) => t["kl"] = 7 } };
                foreach (var b in bad) { var r = with(b.Value); if (!r.Ok) throw new Exception(b.Key + ": the match was refused: " + r.Why); if (r.Replay != null || r.TimelineWhy == "") throw new Exception(b.Key + ": was taken"); }
                if (!TimelineNote206(with(bad["row out of range"])).Contains("match page")) throw new Exception("nothing is said"); eq("no note when fine", TimelineNote206(ExternalIngestSource.Validate(file())), "");
                var rnd = new Random(210); for (int i = 0; i < 200; i++) { var f = (Dictionary<string, object>)ser.DeserializeObject(file()); f["timeline"] = Break206(f["timeline"], rnd, i % 2 == 0 ? 0.002 : 0.05); var r = ExternalIngestSource.Validate(ser.Serialize(f)); if (r.Ok) saved(r); }
            });
            step("2.1 collector match page: two records of a game never mix one's kills with the other's scoreboard", () =>
            {
                var a = (Dictionary<string, object>)saved(ExternalIngestSource.Validate(file())); var bare = (Dictionary<string, object>)saved(with((f, t) => f.Remove("timeline"))); if (!FillMissing(bare, a) || J.A(bare, "lob").Length != 5 || J.A(bare, "kl").Length != 10 || J.G(bare, "seen") == null) throw new Exception("a scoreboard-only record wasn't filled");
                var rep = (Dictionary<string, object>)ser.DeserializeObject(ser.Serialize(a)); rep.Remove("seen"); rep.Remove("kl"); FillMissing(rep, a); eq("mixed", rep.ContainsKey("kl") || rep.ContainsKey("seen"), false);
            });
            step("2.1 collector match page: every part shows wide and narrow; what a screen can't show is left out, never a 0", () =>
            {
                var o = saved(ExternalIngestSource.Validate(file()));
                foreach (bool nw in new[] { false, true })
                {
                    var p = page(o, nw); var tags = tree(p).OfType<FrameworkElement>().Select(x => x.Tag as string ?? "").ToList(); foreach (var j in FullJumps206.Where(j => j[0] != "review:full:viewer" && j[0] != "review:full:team" && j[0] != "review:full:objective" && j[0] != "review:full:output" && j[0] != "review:full:track" && j[0] != "review:own:share" && j[0] != "review:own:ways")) if (!tags.Contains(j[0])) throw new Exception("missing " + j[1]); if (tags.Contains("review:seen")) throw new Exception("says a part is missing");
                    var t = texts(p); foreach (var no in new[] { "BLOCKED", "ULTS", "TEAM DAMAGE", "YOUR TEAM'S ULTS", "THEIR ULTS", "ULTS, YOURS / THEIRS", "NEAREST TEAMMATE", "TEAMMATE", "0 v 0", "Kills during ults" }) if (tree(p).OfType<TextBlock>().Any(x => x.Text == no) && !(no == "TEAM DAMAGE" && t.Contains("yours, of 6 players"))) throw new Exception("shows " + no);
                    foreach (var x in t) if (x.Contains("NaN") || x.Contains("replay file") || x.Contains("in the file") || x.Contains("Team healing")) throw new Exception("says " + x); if (!nw && !tree(p).OfType<TextBlock>().Any(x => x.Text == "TAKEN")) throw new Exception("no damage taken column");
                }
                var rp = page(saved(with((f, t) => { ((Dictionary<string, object>)J.A(t, "lob")[1]).Remove("dmg"); foreach (var x in J.A(t, "lob").OfType<Dictionary<string, object>>()) if (J.N(x, "me") == 1) x.Remove("fh"); })), false); if (rp == null) throw new Exception("no page"); var b = Board206.Read(saved(with((f, t) => ((Dictionary<string, object>)J.A(t, "lob")[1]).Remove("dmg"))), 300, role); eq("unread damage: no impact, no place", double.IsNaN(b[1].Points) + " " + b[1].Place, "True 0"); eq("the rest is ranked", b.Count(x => x.Place > 0), 4);
                var nh = saved(with((f, t) => ((Dictionary<string, object>)J.A(t, "lob").First(x => J.N(x, "me") == 0))["h"] = new object[0])); eq("a hero not recognized still counts", Board206.Read(nh, 300, role).Count, 5); foreach (bool nw in new[] { false, true }) if (!texts(page(nh, nw)).Contains("Hero not recognized")) throw new Exception("the player without a hero is gone");
            });
            step("2.1 collector match page: a match watched in part says so, and doesn't pretend to know the rest", () =>
            {
                var o = saved(with((f, t) => { t["seen"] = M206("from", 150, "to", 280, "gap", 25, "kills", 4, "of", 10); t["kl"] = J.A(t, "kl").Skip(6).ToArray(); t["ft"] = J.A(t, "ft").Skip(2).ToArray(); f["events"] = J.A(f, "events").Where(e => J.N(e, "at") > 150 && J.S(e, "type") == "kill").ToArray(); }));
                eq("text", Timeline206.SeenText(o, 300), "Your collector watched 2:30 to 4:40 of this 5:00 match. It couldn't see the game for 25 s of it. It saw 4 of the 10 kills. Everything about kills, deaths, ults and fights is only what was seen, so this game gets no match score."); eq("not scored", You206.ScoreOf(You206.From("x", o, role, HeroNameOf), new List<You206.Game>(), null) == null, true); eq("a whole one is", You206.ScoreOf(You206.From("x", saved(ExternalIngestSource.Validate(file())), role, HeroNameOf), new List<You206.Game>(), null) != null, true);
                foreach (bool nw in new[] { false, true }) { var p = page(o, nw); if (!tree(p).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "review:seen"))) throw new Exception("doesn't say it"); var t = texts(p); foreach (var no in new[] { "You didn't die once.", "You didn't use an ult.", "FIRST KILLS", "First kills of a fight" }) if (t.Contains(no)) throw new Exception("claims " + no); if (!t.Any(x => x.StartsWith("The scoreboard says 2 deaths"))) throw new Exception("the unseen deaths aren't mentioned"); }
                eq("all rows read", Timeline206.SeenText(M206("lob", new object[12], "seen", M206("from", 60, "to", 300, "gap", 0, "kills", 9, "of", 10)), 300).Contains("The scoreboard is complete; everything about"), true); eq("whole match", Timeline206.SeenText(M206("seen", M206("from", 3, "to", 298, "gap", 2, "kills", 10, "of", 10)), 300), "");
                var src = saved(ExternalIngestSource.Validate(file())); var rnd = new Random(211); for (int i = 0; i < 100; i++) try { var p = page(Break206(src, rnd, i % 2 == 0 ? 0.02 : 0.1), i % 4 < 2); if (p != null) foreach (var x in texts(p)) if (x.Contains("NaN") || x.Contains("∞") || x.StartsWith("Couldn't", StringComparison.OrdinalIgnoreCase)) throw new Exception("shows " + x); } catch (Exception ex) { throw new Exception("set " + i + ": " + ex); }
            });
            // developer only: match files the collector made from real recordings, through the whole way in, to a temp list. Pictures go next to them.
            string real = Environment.GetEnvironmentVariable("TIMESTREAM_TIMELINE_TEST"); if (string.IsNullOrEmpty(real)) return;
            step("2.1 collector match page: the real files in TIMESTREAM_TIMELINE_TEST", () =>
            {
                var kP = inboxMatchesTest; string tmp = Path.Combine(Path.GetTempPath(), "ts-timeline-" + Guid.NewGuid().ToString("N") + ".json"); try
                {
                    inboxMatchesTest = tmp; own206 = null; int n = 0;
                    foreach (var f in Directory.GetFiles(real, "*.json"))
                    {
                        var r = ExternalIngestSource.Validate(File.ReadAllText(f)); if (!r.Ok || r.TimelineWhy != "" || r.Replay == null) throw new Exception(Path.GetFileName(f) + ": " + r.Why + " " + r.TimelineWhy); r.Match["endedAt"] = DateTimeOffset.Now.AddHours(-1 - n++).ToString("o"); string s = SaveInboxMatch(r); if (s != "saved") throw new Exception(Path.GetFileName(f) + ": " + s);
                        own206 = null; var e = InboxMatchesRead().Values.OrderBy(x => J.N(x, "t")).First(); foreach (bool nw in new[] { false, true })
                        {
                            var p = page(e, nw); if (p == null) throw new Exception("no page"); int w = nw ? 740 : 1240; var bd = new Border { Background = P.B("#101216", 1), Padding = new Thickness(20), Child = p, Width = w }; bd.Measure(new Size(w, 9000)); bd.Arrange(new Rect(bd.DesiredSize)); bd.UpdateLayout();
                            var bmp = new RenderTargetBitmap(w, (int)Math.Ceiling(bd.ActualHeight), 96, 96, PixelFormats.Pbgra32); bmp.Render(bd); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var fs = File.Create(Path.ChangeExtension(f, nw ? ".narrow.png" : ".wide.png"))) enc.Save(fs);
                        }
                    }
                    if (n == 0) throw new Exception("no files");
                }
                finally { inboxMatchesTest = kP; own206 = null; try { File.Delete(tmp); } catch { } }
            });
        }
    }
}
