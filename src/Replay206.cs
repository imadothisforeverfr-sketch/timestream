// Timestream 2.0.6: import YOUR OWN replay file (user GO 2026-12-22, RivalsData said yes the same day: docs/RIVALSDATA_REFERENCE.md).
// You export a game by hand in RivalsData's replay viewer; this reads that file on your PC. The app itself never contacts their site (View303.cs opens it in your browser).
// Kept: your own line, your kills / deaths / ults, your own track, and team totals. Everyone else is only a side, hero IDs and their
// numbers in this one game (the scoreboard, Board206.cs): names and player IDs are dropped while reading and never saved.
// The file has no date and no clear result, so it has to belong to a game that's already in your list (replay code, else your numbers).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace RivalsCompanion
{
    internal class Replay206
    {
        internal const string Source = "Replay file", Kind = "replay-export"; internal const long MaxBytes = 60L * 1024 * 1024;
        internal Dictionary<string, object> Moves; internal const int Format = 6;   // what a saved replay record holds; a file in imports\done is read again when this goes up
        internal const double FightGap = 15, FarM = 20;   // a fight = kills less than 15 s apart; won = 2+ more kills than the other side
        internal string Why = "", Code = ""; internal double Dur = double.NaN; internal int Skipped, Kills; internal string MapId = ""; internal bool NotListed;   // 2.1: NotListed = its game isn't saved yet, so Timestream asks when it was and who won
        internal double K, D, A; internal Dictionary<string, object> Me; internal List<string> Heroes = new List<string>();
        internal List<object> Events = new List<object>(), Rounds = new List<object>(), Track = new List<object>(), Lobby = new List<object>(), Lead = new List<object>(), Fights = new List<object>(), Charge = new List<object>(); internal int Left;
        // what the saved game gets besides your line and events
        internal Dictionary<string, object> Parts() { return M("tm", Team, "rounds", Rounds.ToArray(), "pos", Track.ToArray(), "lob", Lobby.ToArray(), "kl", Lead.ToArray(), "left", Left, "ft", Fights.ToArray(), "uc", Charge.ToArray(), "ob", Objective.ToArray(), "obk", ObjKind, "ot", Output.ToArray(), "ul", Ults.ToArray(), "rv", Format); } internal readonly List<object> Objective = new List<object>(), Output = new List<object>(), Ults = new List<object>(); internal string ObjKind = ""; internal Dictionary<string, object> Team = new Dictionary<string, object>();
        internal bool Ok { get { return Why == ""; } }
        static Replay206 No(string why) { return new Replay206 { Why = why }; }
        static Dictionary<string, object> M(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        static double Z(double v) { return double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 1e8 ? 0 : v; }
        static bool T(double t) { return t >= 0 && t < 7200; }
        static bool HeroId(string h) { return h != null && h.Length == 4 && h.All(char.IsDigit); }

        class Snap { public double T; public Dictionary<string, Dictionary<string, object>> P = new Dictionary<string, Dictionary<string, object>>(); }
        class Kill { public double T; public string By, Of; public int R; }

        internal static Replay206 Read(string text, string uid)
        {
            uid = (uid ?? "").Trim(); if (uid == "") return No("Set your player ID in Settings first, so Timestream knows which player in the file is you.");
            object f; try { f = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 40 }.DeserializeObject(text ?? ""); } catch { return No("This file is damaged or isn't a replay export."); }
            var players = J.G(f, "players") as Dictionary<string, object>; if (players == null || J.G(f, "replay") == null) return No("This isn't a replay export from RivalsData's replay viewer.");
            double ver = J.N(f, "version"); if (ver != 2) return No("This export has a format Timestream doesn't know yet (version " + (double.IsNaN(ver) ? "missing" : ver.ToString(CultureInfo.InvariantCulture)) + ").");
            if (!players.ContainsKey(uid)) return No("You're not in this replay. Only your own games can be imported.");
            var side = players.ToDictionary(p => p.Key, p => J.N(p.Value, "team")); double my = side[uid]; if (double.IsNaN(my)) return No("The file doesn't say which team you were on.");
            var evs = J.A(f, "events"); if (evs.Length == 0) return No("The event timeline is missing. Export it again with every box ticked.");
            var r = new Replay206 { Code = J.S(J.G(f, "replay"), "code").Trim(), MapId = J.S(J.G(f, "replay"), "map_id").Trim() }; double raw = J.N(J.G(f, "replay"), "duration_seconds");

            // ---- the scoreboard over time: which hero someone was on, and the totals at the end
            var snaps = new List<Snap>();
            foreach (var x in J.A(f, "scoreboard")) { double t = J.N(x, "time"); var ps = J.G(x, "players") as Dictionary<string, object>; if (!T(t) || ps == null) { r.Skipped++; continue; } var s = new Snap { T = t }; foreach (var p in ps) { var h = p.Value as Dictionary<string, object>; if (h != null && side.ContainsKey(p.Key)) s.P[p.Key] = h; } snaps.Add(s); }
            snaps = snaps.OrderBy(s => s.T).ToList(); var end = snaps.LastOrDefault(s => s.P.ContainsKey(uid) && s.P[uid].Keys.Any(HeroId)); if (end == null) return No("The scoreboard is missing. Export it again with every box ticked.");
            Func<string, string, double> total = (p, k) => { Dictionary<string, object> h; return end.P.TryGetValue(p, out h) ? h.Where(q => HeroId(q.Key)).Sum(q => Z(J.N(q.Value, k))) : 0; };
            Func<Snap, string, string, string, double> at = (s, p, h, k) => { Dictionary<string, object> d; object o; return s != null && s.P.TryGetValue(p, out d) && d.TryGetValue(h, out o) ? Z(J.N(o, k)) : 0; };
            // the hero whose number went up around that moment; unsure = ""
            Func<string, double, string, string> heroAt = (p, t, k) =>
            {
                int i = snaps.FindIndex(s => s.T >= t); if (i < 0) i = snaps.Count - 1; var a = i > 0 ? snaps[i - 1] : null;
                foreach (int j in new[] { i, Math.Min(i + 1, snaps.Count - 1) }) { Dictionary<string, object> d; if (!snaps[j].P.TryGetValue(p, out d)) continue; var up = d.Keys.Where(h => HeroId(h) && at(snaps[j], p, h, k) > at(a, p, h, k)).ToList(); if (up.Count == 1) return up[0]; if (up.Count > 1) return ""; }
                Dictionary<string, object> e; if (end.P.TryGetValue(p, out e)) { var only = e.Keys.Where(HeroId).ToList(); if (only.Count == 1) return only[0]; } return "";
            };

            // ---- rounds: only time that was played counts (no hero select, no break between rounds)
            var starts = new List<double>(); var ends = new List<double>();
            foreach (var x in evs) { double t = J.N(x, "time"); string ty = J.S(x, "type"); if (!T(t)) continue; if (ty == "round_start") starts.Add(t); else if (ty == "round_change" || new[] { "round_ended", "match_ended", "round_won", "match_won" }.Any(q => ty.EndsWith(q))) ends.Add(t); }
            starts.Sort(); ends.Sort(); double lastT = evs.Select(x => J.N(x, "time")).Where(T).DefaultIfEmpty(0).Max(); if (!T(raw) || raw < lastT) raw = lastT;
            var rounds = new List<double[]>(); foreach (double s in starts) { if (rounds.Count > 0 && s - rounds[rounds.Count - 1][0] < 5) continue; rounds.Add(new[] { s, raw }); }
            if (rounds.Count == 0) rounds.Add(new[] { 0, raw });
            for (int i = 0; i < rounds.Count; i++) { double nx = i + 1 < rounds.Count ? rounds[i + 1][0] : raw; double e = ends.Where(t => t > rounds[i][0] && t <= nx).DefaultIfEmpty(nx).First(); rounds[i][1] = Math.Max(rounds[i][0], e); }
            r.Dur = rounds.Sum(x => x[1] - x[0]); if (!(r.Dur >= 30)) return No("This replay is too short to read.");
            Func<double, int> roundOf = t => Math.Max(0, rounds.FindLastIndex(x => t >= x[0] - 1));
            Func<double, double> play = t => { double sum = 0; foreach (var x in rounds) sum += Math.Max(0, Math.Min(t, x[1]) - x[0]); return Math.Round(sum, 1); };
            double before = 0; foreach (var x in rounds)
            {
                var d = M("at", Math.Round(before, 1), "add", Math.Round(x[0] - before, 1)); var w = evs.FirstOrDefault(q => J.S(q, "type").EndsWith("round_won") && Math.Abs(J.N(q, "time") - x[1]) < 2); double wt = J.N(w, "team"); if (wt == 1 || wt == 2) d["w"] = wt == my ? 1 : 0;   // only Domination says who won a round
                r.Rounds.Add(d); before += x[1] - x[0];
            }

            // ---- your track, and how far the nearest teammate was
            var pos = new SortedDictionary<double, Dictionary<string, double[]>>();
            foreach (var x in J.A(f, "positions")) { double t = J.N(x, "time"), px = J.N(x, "x"), py = J.N(x, "y"); string p = J.S(x, "player_uid"); if (!T(t) || double.IsNaN(px) || double.IsNaN(py) || Math.Abs(px) > 1e7 || Math.Abs(py) > 1e7 || !side.ContainsKey(p) || side[p] != my) continue; Dictionary<string, double[]> d; if (!pos.TryGetValue(t, out d)) pos[t] = d = new Dictionary<string, double[]>(); d[p] = new[] { px, py }; }
            foreach (var x in pos) if (x.Value.ContainsKey(uid) && rounds.Any(q => x.Key >= q[0] && x.Key <= q[1])) r.Track.Add(new object[] { play(x.Key), Math.Round(x.Value[uid][0] / 100, 1), Math.Round(x.Value[uid][1] / 100, 1) });
            Func<double, double> near = t =>
            {
                var s = pos.LastOrDefault(x => x.Key <= t && t - x.Key <= 6 && x.Value.ContainsKey(uid)); if (s.Value == null) return double.NaN; var a = s.Value[uid];
                return s.Value.Where(x => x.Key != uid).Select(x => Math.Sqrt((x.Value[0] - a[0]) * (x.Value[0] - a[0]) + (x.Value[1] - a[1]) * (x.Value[1] - a[1])) / 100).DefaultIfEmpty(double.NaN).Min();
            };

            // ---- kills, both teams. Someone who left and was replaced isn't in the player list: their side is the other one from whoever they fought
            var votes = new Dictionary<string, double>();
            foreach (var x in evs.Where(x => J.S(x, "type") == "kill")) { string by = J.S(x, "killer_uid"), of = J.S(x, "victim_uid"); foreach (var q in new[] { new[] { by, of }, new[] { of, by } }) if (q[0] != "" && !players.ContainsKey(q[0]) && players.ContainsKey(q[1]) && !double.IsNaN(side[q[1]])) { double v; votes.TryGetValue(q[0], out v); votes[q[0]] = v + (side[q[1]] == my ? -1 : 1); } }
            foreach (var v in votes) if (v.Value != 0) side[v.Key] = v.Value > 0 ? my : my == 1 ? 2 : 1;
            var kills = new List<Kill>();
            foreach (var x in evs.Where(x => J.S(x, "type") == "kill")) { double t = J.N(x, "time"); string by = J.S(x, "killer_uid"), of = J.S(x, "victim_uid"); if (!T(t) || !side.ContainsKey(of)) { r.Skipped++; continue; } kills.Add(new Kill { T = t, By = side.ContainsKey(by) ? by : "", Of = of, R = roundOf(t) }); }
            kills = kills.OrderBy(k => k.T).ToList(); r.Kills = kills.Count; if (kills.Count == 0) return No("There are no kills in the event timeline. Export it again with every box ticked.");
            // down from the kill until they show on the map again (it has no position for someone who is dead)
            var seen = new Dictionary<string, List<double>>(); foreach (var x in J.A(f, "positions")) { double t = J.N(x, "time"); string p = J.S(x, "player_uid"); if (!T(t) || double.IsNaN(J.N(x, "x")) || p == "") continue; List<double> l; if (!seen.TryGetValue(p, out l)) seen[p] = l = new List<double>(); l.Add(t); } foreach (var l in seen.Values) l.Sort();
            var downs = kills.Select(k => { List<double> l; double b = k.T + 12; if (seen.TryGetValue(k.Of, out l)) b = l.Where(t => t > k.T + 1.5).DefaultIfEmpty(k.T + 30).First(); return new { P = k.Of, k.T, Back = Math.Min(b, k.T + 30) }; }).ToList();
            int size = Math.Max(6, Math.Max(players.Keys.Count(p => side[p] == my), players.Keys.Count(p => side[p] != my))); Func<bool, double, int> alive = (us, t) => Math.Max(0, size - downs.Where(d => (side[d.P] == my) == us && d.T < t && t < d.Back).Select(d => d.P).Distinct().Count());
            Func<double, double> lived = t => { double from = rounds[roundOf(t)][0]; foreach (var d in downs) if (d.P == uid && d.T < t && d.Back <= t) from = Math.Max(from, d.Back); return Math.Max(0, Math.Round(t - from)); };
            Action<double, string, Dictionary<string, object>> add = (t, ty, d) => r.Events.Add(M("at", play(t), "type", ty, "data", d));
            foreach (var k in kills)
            {
                if (k.Of == uid) { var d = M("killerHeroId", k.By == "" ? "" : heroAt(k.By, k.T, "final_blows")); double n = near(k.T); if (!double.IsNaN(n)) d["nearestM"] = Math.Round(n); d["us"] = alive(true, k.T); d["them"] = alive(false, k.T); d["life"] = lived(k.T); add(k.T, "death", d); }
                else if (k.By == uid && side[k.Of] != my) add(k.T, "kill", M("victimHeroId", heroAt(k.Of, k.T, "deaths")));
            }
            var groups = new List<List<Kill>>(); foreach (var k in kills) { var g = groups.LastOrDefault(); if (g == null || k.T - g[g.Count - 1].T > FightGap || k.R != g[0].R) groups.Add(g = new List<Kill>()); g.Add(k); }
            foreach (var g in groups.Where(g => g.Count > 1))
            {
                int us = g.Count(k => side[k.Of] != my), them = g.Count - us; var first = g[0]; var firstDown = g.FirstOrDefault(k => side[k.Of] == my);
                add(first.T, "fight", M("end", play(g[g.Count - 1].T), "result", us - them >= 2 ? "win" : them - us >= 2 ? "loss" : "even", "us", us, "them", them, "open", first.By == uid && side[first.Of] != my ? 1 : firstDown != null && firstDown.Of == uid ? -1 : 0));
            }
            // ---- everyone on the scoreboard: side, heroes and numbers of this game, in no order that says who they are
            var won = groups.Where(g => g.Count > 1).Select(g => new { G = g, D = g.Count(k => side[k.Of] != my) - g.Count(k => side[k.Of] == my) }).ToList();
            var rowOf = new Dictionary<string, Dictionary<string, object>>(); var ultsAll = evs.Where(x => J.S(x, "type") == "ultimate" && T(J.N(x, "time")) && side.ContainsKey(J.S(x, "player_uid"))).Select(x => { double t = J.N(x, "time"), e = J.N(x, "end_time"); return new { P = J.S(x, "player_uid"), T = t, End = Math.Max(t + FightEngine206.UltWin, T(e) && e - t < 60 ? e : t), Hero = J.S(x, "hero_id") }; }).ToList();
            foreach (var p in players.Keys.Where(p => !double.IsNaN(side[p])))
            {
                bool us = side[p] == my; Dictionary<string, object> hs; if (!end.P.TryGetValue(p, out hs)) { r.Left++; continue; }
                var ids = hs.Where(h => HeroId(h.Key)).Select(h => new { h.Key, V = Z(J.N(h.Value, "damage")) + Z(J.N(h.Value, "healing")) + Z(J.N(h.Value, "damage_taken")) + Z(J.N(h.Value, "kills")) }).Where(h => h.V > 0).OrderByDescending(h => h.V).Select(h => (object)h.Key).ToArray(); if (ids.Length == 0) { r.Left++; continue; }
                rowOf[p] = M("s", us ? 1 : 0, "me", p == uid ? 1 : 0, "h", ids, "k", total(p, "kills"), "d", total(p, "deaths"), "a", total(p, "assists"), "fh", total(p, "final_blows"), "dmg", Math.Round(total(p, "damage")), "heal", Math.Round(total(p, "healing")), "tk", Math.Round(total(p, "damage_taken")),
                    "fk", won.Count(w => w.G[0].By == p && w.G[0].Of != p && side[w.G[0].Of] != side[p]), "fd", won.Count(w => (us ? w.D <= -2 : w.D >= 2) && w.G.First(k => side[k.Of] == side[p]).Of == p), "kw", won.Where(w => us ? w.D >= 2 : w.D <= -2).Sum(w => w.G.Count(k => k.By == p && side[k.Of] != side[p])),
                    "u", ultsAll.Count(x => x.P == p), "uk", kills.Count(k => side[k.Of] != side[p] && ultsAll.Any(x => x.P == p && k.T >= x.T && k.T <= x.End)));
            }
            var order = rowOf.OrderByDescending(x => J.N(x.Value, "s")).ThenByDescending(x => J.N(x.Value, "dmg") + J.N(x.Value, "heal")).Select(x => x.Key).ToList(); r.Lobby = order.Select(p => (object)rowOf[p]).ToList();
            // ---- 3.0.3, for the replay viewer: everyone on that scoreboard over time, by their row. Only played time; null = dead
            {
                var all = new SortedDictionary<double, Dictionary<string, double[]>>(); foreach (var x in J.A(f, "positions")) { double t = J.N(x, "time"), px = J.N(x, "x"), py = J.N(x, "y"); string p = J.S(x, "player_uid"); if (!T(t) || !order.Contains(p) || !rounds.Any(q => t >= q[0] && t <= q[1])) continue; Dictionary<string, double[]> d; if (!all.TryGetValue(t, out d)) all[t] = d = new Dictionary<string, double[]>(); if (!double.IsNaN(px) && !double.IsNaN(py) && Math.Abs(px) < 1e7 && Math.Abs(py) < 1e7) d[p] = new[] { px, py, J.N(x, "facing_degrees") }; }
                var ult = new Dictionary<string, double>(); foreach (var x in J.A(f, "ultimates")) { double t = J.N(x, "time"), u = J.N(x, "percent"); if (T(t) && !double.IsNaN(u)) ult[J.S(x, "player_uid") + "|" + t.ToString("0.#", CultureInfo.InvariantCulture)] = Math.Max(0, Math.Min(100, u)); }
                var ts = all.Keys.ToList(); var men = new List<object>(); Func<string, int, int, object> xy = (p, i, n) => { double[] a; return all[ts[i]].TryGetValue(p, out a) ? (object)Math.Round(a[n] / 100, 1) : null; };
                if (ts.Count >= 5) foreach (var p in order)
                {
                    var hs = new List<object>(); string cur = ""; Snap was = null; foreach (var s in snaps) { Dictionary<string, object> d; if (s.P.TryGetValue(p, out d)) { var up = d.Keys.Where(HeroId).Select(h => new { h, V = at(s, p, h, "damage") + at(s, p, h, "healing") + at(s, p, h, "damage_taken") - at(was, p, h, "damage") - at(was, p, h, "healing") - at(was, p, h, "damage_taken") }).Where(q => q.V > 0).OrderByDescending(q => q.V).FirstOrDefault(); if (up != null && up.h != cur) { cur = up.h; hs.Add(new object[] { hs.Count == 0 ? 0 : Math.Max(0, play(s.T) - 5), cur }); } } was = s; }
                    men.Add(M("r", order.IndexOf(p), "h", hs.ToArray(), "x", ts.Select((t, i) => xy(p, i, 0)).ToArray(), "y", ts.Select((t, i) => xy(p, i, 1)).ToArray(), "f", ts.Select(t => { double[] a; return all[t].TryGetValue(p, out a) && Math.Abs(a[2]) <= 720 ? (object)Math.Round((a[2] % 360 + 360) % 360) : null; }).ToArray(), "u", ts.Select(t => { double u; return ult.TryGetValue(p + "|" + t.ToString("0.#", CultureInfo.InvariantCulture), out u) ? (object)Math.Round(u) : null; }).ToArray()));
                }
                if (men.Count > 1) r.Moves = M("v", 1, "t", ts.Select(t => (object)play(t)).ToArray(), "p", men.ToArray());
                // block C: the vehicle's place when the file has it, else the point worked out per round (Line303.cs)
                if (r.Moves != null)
                {
                    var cart = new Dictionary<double, double[]>(); var fought = new SortedDictionary<int, List<List<double[]>>>(); foreach (var o in J.A(f, "objectives"))
                    {
                        double t = J.N(o, "time"), cx = J.N(J.G(o, "payload"), "x"), cy = J.N(J.G(o, "payload"), "y"); Dictionary<string, double[]> d; if (!T(t) || !all.TryGetValue(t, out d)) continue; if (Math.Abs(cx) < 1e7 && Math.Abs(cy) < 1e7) cart[t] = new[] { cx, cy };
                        if (J.G(o, "contested") is bool && (bool)J.G(o, "contested") && J.G(o, "payload") == null) { int rd = rounds.FindIndex(q => t >= q[0] && t <= q[1]); if (rd < 0) continue; List<List<double[]>> l; if (!fought.TryGetValue(rd, out l)) fought[rd] = l = new List<List<double[]>>(); l.Add(d.Select(q => new[] { side[q.Key] == my ? 1.0 : 0, q.Value[0] / 100, q.Value[1] / 100 }).ToList()); }
                    }
                    if (cart.Count > 0) { double[] c; r.Moves["cx"] = ts.Select(t => cart.TryGetValue(t, out c) ? (object)Math.Round(c[0] / 100, 1) : null).ToArray(); r.Moves["cy"] = ts.Select(t => cart.TryGetValue(t, out c) ? (object)Math.Round(c[1] / 100, 1) : null).ToArray(); }
                    r.Moves["pt"] = fought.Select(q => new { q.Key, P = Lay303.Point(q.Value) }).Where(q => q.P != null).Select(q => (object)new object[] { q.Key, q.P[0], q.P[1] }).ToArray();
                }
            }
            foreach (var k in kills) r.Lead.Add(new object[] { play(k.T), side[k.Of] != my ? 1 : -1, order.IndexOf(k.By), order.IndexOf(k.Of), k.By == "" ? "" : heroAt(k.By, k.T, "final_blows"), heroAt(k.Of, k.T, "deaths") });
            // ---- each fight: ults used in it, and damage and healing between the scoreboards around it (one every 5 s)
            Func<Snap, string, string, double> tot = (s, p, key) => { Dictionary<string, object> h; return s != null && s.P.TryGetValue(p, out h) ? h.Where(q => HeroId(q.Key)).Sum(q => Z(J.N(q.Value, key))) : 0; };
            foreach (var g in groups.Where(g => g.Count > 1))
            {
                double a = g[0].T, b = g[g.Count - 1].T; int us = g.Count(k => side[k.Of] != my), them = g.Count - us; var s0 = snaps.LastOrDefault(s => s.T <= a - 3) ?? snaps[0]; var s1 = snaps.FirstOrDefault(s => s.T >= b) ?? snaps[snaps.Count - 1]; Func<bool, string, double> d = (mine, key) => Math.Round(players.Keys.Where(p => (side[p] == my) == mine).Sum(p => Math.Max(0, tot(s1, p, key) - tot(s0, p, key))));
                Func<bool, object[]> ul = mine => ultsAll.Where(x => (side[x.P] == my) == mine && x.T >= a - FightEngine206.UltWin && x.T <= b + 1 && HeroId(x.Hero)).Select(x => (object)x.Hero).ToArray();
                r.Fights.Add(M("s", play(a), "e", play(b), "w", us - them >= 2 ? 1 : them - us >= 2 ? 0 : -1, "us", us, "th", them, "uu", ul(true), "ut", ul(false), "du", d(true, "damage"), "dt", d(false, "damage"), "hu", d(true, "healing"), "ht", d(false, "healing"), "me", Math.Round(Math.Max(0, tot(s1, uid, "damage") - tot(s0, uid, "damage")))));
            }
            // ---- ults: used from the timeline, ready from the charge (read every 5 s)
            foreach (var x in evs.Where(x => J.S(x, "type") == "ultimate" && J.S(x, "player_uid") == uid)) { double t = J.N(x, "time"), e = J.N(x, "end_time"); if (!T(t)) { r.Skipped++; continue; } double to = Math.Max(t + FightEngine206.UltWin, T(e) && e - t < 60 ? e : t); add(t, "ult", M("state", "used", "us", alive(true, t), "them", alive(false, t), "team", kills.Count(k => side[k.Of] != my && k.T >= t && k.T <= to))); }
            bool full = false; foreach (var x in J.A(f, "ultimates").Where(x => J.S(x, "player_uid") == uid && T(J.N(x, "time"))).OrderBy(x => J.N(x, "time"))) { double p = J.N(x, "percent"); if (double.IsNaN(p)) continue; if (p >= 99.95 && !full) add(J.N(x, "time"), "ult", M("state", "ready")); full = p >= 99.95; if (rounds.Any(q => J.N(x, "time") >= q[0] && J.N(x, "time") <= q[1])) r.Charge.Add(new object[] { play(J.N(x, "time")), Math.Round(Math.Max(0, Math.Min(100, p))) }); }
            r.Events = r.Events.OrderBy(e => J.N(e, "at")).ToList();

            // ---- the objective over time: hold = each team's progress on the point; push = how far the attackers got (0 to 100 the point, 100 to 200 the cart)
            Func<double, bool> played = t => rounds.Any(q => t >= q[0] && t <= q[1]); string mine2 = my.ToString(CultureInfo.InvariantCulture), foe2 = my == 1 ? "2" : "1";
            var obs = J.A(f, "objectives").Where(x => T(J.N(x, "time")) && played(J.N(x, "time"))).OrderBy(x => J.N(x, "time")).ToList(); bool point = obs.Any(x => !double.IsNaN(J.N(x, "capture_percent")));
            foreach (var x in obs)
            {
                double t = play(J.N(x, "time")); var tm = J.G(x, "teams"); double a = J.N(J.G(tm, mine2), "progress_percent"), b = J.N(J.G(tm, foe2), "progress_percent"), at2 = J.N(x, "attacking_team");
                if (!double.IsNaN(a) && !double.IsNaN(b)) { r.ObjKind = "hold"; double ow = J.N(x, "owner_team"); r.Objective.Add(new object[] { t, Math.Round(Math.Min(100, Z(a)), 1), Math.Round(Math.Min(100, Z(b)), 1), ow == my ? 1 : ow == 1 || ow == 2 ? 0 : -1 }); continue; }
                if (at2 != 1 && at2 != 2) continue; double cart = J.N(J.G(x, "payload"), "progress_percent"), cap = J.N(x, "capture_percent"); if (double.IsNaN(cart) && double.IsNaN(cap)) continue;
                double v = point ? Z(cart) > 0 || J.S(x, "phase") == "payload" ? 100 + Math.Min(100, Z(cart)) : Math.Min(100, Z(cap)) : Math.Min(100, Z(cart)); r.ObjKind = point ? "push2" : "push"; r.Objective.Add(new object[] { t, Math.Round(v, 1), at2 == my ? 1 : 0 });
            }
            // ---- damage and healing of both teams so far, every 15 s of play
            double lastOut = -99; var most = new double[6]; foreach (var s in snaps.Where(s => played(s.T)))
            {
                double t = play(s.T); if (t - lastOut < 14.5) continue; lastOut = t; var now = new[] { new { M = true, K = "damage" }, new { M = false, K = "damage" }, new { M = true, K = "healing" }, new { M = false, K = "healing" } }.Select(q => players.Keys.Where(p => !double.IsNaN(side[p]) && (side[p] == my) == q.M).Sum(p => tot(s, p, q.K))).Concat(new[] { tot(s, uid, "damage"), tot(s, uid, "healing") }).ToArray();
                for (int i = 0; i < 6; i++) most[i] = Math.Max(most[i], now[i]); r.Output.Add(new object[] { t }.Concat(most.Select(v => (object)Math.Round(v))).ToArray());
            }
            // ---- every ult: side, hero and kills their team got while it ran
            foreach (var x in ultsAll.Where(x => HeroId(x.Hero)).OrderBy(x => x.T)) r.Ults.Add(new object[] { play(x.T), side[x.P] == my ? 1 : 0, x.Hero, kills.Count(k => side[k.Of] != side[x.P] && k.T >= x.T && k.T <= x.End), x.P == uid ? 1 : 0 });

            // ---- your line, and your part of the team's numbers (totals only)
            r.Heroes = end.P[uid].Where(h => HeroId(h.Key)).OrderByDescending(h => Z(J.N(h.Value, "damage")) + Z(J.N(h.Value, "healing")) + Z(J.N(h.Value, "damage_taken"))).Select(h => h.Key).ToList();
            r.K = total(uid, "kills"); r.D = total(uid, "deaths"); r.A = total(uid, "assists");
            r.Me = M("heroIds", r.Heroes.Cast<object>().ToArray(), "kills", r.K, "deaths", r.D, "assists", r.A, "finalHits", total(uid, "final_blows"), "damageDealt", total(uid, "damage"), "damageTaken", total(uid, "damage_taken"), "healingGiven", total(uid, "healing"));
            var team = side.Where(p => p.Value == my).Select(p => p.Key).ToList(); double tk = kills.Count(k => side[k.Of] != my && k.By != k.Of), td = team.Sum(p => total(p, "damage")), th = team.Sum(p => total(p, "healing"));
            r.Team = M("us", tk, "them", kills.Count(k => side[k.Of] == my && k.By != k.Of)); if (tk > 0) r.Team["kp"] = Math.Min(100, Math.Round(100 * (r.K + r.A) / tk)); if (td > 0) r.Team["dmg"] = Math.Round(100 * total(uid, "damage") / td); if (th > 0) r.Team["heal"] = Math.Round(100 * total(uid, "healing") / th);
            var apart = pos.Where(x => x.Value.ContainsKey(uid) && x.Value.Count > 1 && rounds.Any(q => x.Key >= q[0] && x.Key <= q[1])).Select(x => near(x.Key)).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
            if (apart.Count >= 10) { r.Team["far"] = Math.Round(100.0 * apart.Count(v => v >= FarM) / apart.Count); r.Team["near"] = Math.Round(apart[apart.Count / 2]); }
            return r;
        }
    }

    public partial class MainWindow
    {
        string replayMsg206 = ""; bool replayBusy206;
        // the saved game this file belongs to: the replay code first, else the only game with your K/D/A, hero and length
        internal object ReplayGame206(Replay206 r, object[] recent, Dictionary<string, object> codes, out string why)
        {
            why = ""; if (r.Code != "") { var ids = codes.Where(c => Convert.ToString(c.Value, CultureInfo.InvariantCulture) == r.Code).Select(c => c.Key).ToList(); var m = recent.FirstOrDefault(x => ids.Contains(J.S(x, "id"))); if (m != null) return m; }
            var l = recent.Where(x => r.Heroes.Contains(H4(J.S(x, "h"))) && J.N(x, "k") == r.K && J.N(x, "d") == r.D && J.N(x, "a") == r.A && Math.Abs(J.N(x, "dur") - r.Dur) <= 20).ToList();
            if (l.Count == 1) return l[0];
            r.NotListed = l.Count == 0; why = l.Count == 0 ? "This game (" + r.K + " / " + r.D + " / " + r.A + ") isn't in your match list yet. The file has no date or result, so update Timestream first, then import it again." : l.Count + " of your games have these exact numbers, so Timestream can't tell which one this is. Nothing was changed."; return null;
        }
        internal static string H4(string h) { return h.Length >= 4 ? h.Substring(0, 4) : h; }
        // saves one read file. id = the game it belongs to; code = saved / upgraded / filled / dup / "" (nothing saved)
        internal string SaveReplay206(Replay206 r, out string id, out string code)
        {
            id = ""; code = ""; if (!r.Ok) return r.Why; string why; var g = ReplayGame206(r, J.A(J.G(D, "player"), "recent"), AllCodes303(), out why); if (g == null) return why;
            id = J.S(g, "id"); double t = J.N(g, "t"), dur = J.N(g, "dur"); if (double.IsNaN(t)) return "The saved game has no time, so the replay can't be added to it."; if (!(Math.Abs(dur - r.Dur) <= 20)) dur = Math.Round(r.Dur);
            string h = H4(J.S(g, "h")); var me = new Dictionary<string, object>(r.Me); me["heroIds"] = (r.Heroes.Contains(h) ? new[] { h }.Concat(r.Heroes.Where(x => x != h)) : r.Heroes).Cast<object>().ToArray();
            foreach (var q in new[] { new[] { "k", "kills" }, new[] { "d", "deaths" }, new[] { "a", "assists" } }) { double v = J.N(g, q[0]); if (v >= 0 && v < 1000) me[q[1]] = v; }   // the file's last scoreboard can be a few seconds short of the end
            string o = J.S(g, "out"); if (o == "" && J.G(g, "win") is bool) o = (bool)J.G(g, "win") ? "win" : "loss";
            var match = new Dictionary<string, object> { { "endedAt", new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(t).ToString("o", CultureInfo.InvariantCulture) }, { "mode", J.S(g, "mode") }, { "map", J.S(g, "map") }, { "result", o }, { "durationSec", dur } };
            if (!id.StartsWith("inbox:")) match["matchId"] = id; if (r.Code != "") match["replayId"] = r.Code;
            code = SaveInboxMatch(new IngestResult { Ok = true, Source = Replay206.Source, Kind = Replay206.Kind, Confidence = 1, Match = match, Me = me, EventList = r.Events.ToArray(), Replay = r.Parts() });
            if (code == "saved" || code == "upgraded" || code == "filled" || code == "dup") SaveMoves303(r);   // 3.0.3
            string where = (J.S(g, "map") != "" ? J.S(g, "map") + ", " : "") + Day206(t);
            if (code == "saved" || code == "upgraded" || code == "filled") return "Replay added to your " + where + " game ✔" + (r.Skipped > 0 ? " (" + r.Skipped + " broken lines skipped)" : "");
            if (code == "dup") return "Your " + where + " game already has this replay."; string bad = code; code = ""; return "The replay couldn't be saved: " + bad;
        }
        void PickReplay206()
        {
            if (SelfTest || replayBusy206) return; string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick replay files you exported from RivalsData's replay viewer", Filter = "Replay export (*.json)|*.json", Multiselect = true, CheckFileExists = true }; if (Directory.Exists(dl)) dlg.InitialDirectory = dl;
            if (dlg.ShowDialog(this) == true) ImportReplays206(dlg.FileNames, false);
        }
        // reads off the screen's thread, saves on it. drop = files from the imports folder: moved to imports\done once they're in
        void ImportReplays206(string[] files, bool drop)
        {
            if (replayBusy206 || files.Length == 0) return; replayBusy206 = true; string uid = J.S(cfg, "player_id"); if (!drop) SetStatus("Reading the replay…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var got = new List<KeyValuePair<string, Replay206>>(); foreach (var f in files) got.Add(new KeyValuePair<string, Replay206>(f, ReadReplayFile206(f, uid)));
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    replayBusy206 = false; string last = "", msg = ""; bool any = false; string play = ""; var tally = new List<string>(); if (!drop) replayAsk206.Clear();
                    foreach (var x in got)
                    {
                        string id = "", code = "", m; try { m = SaveReplay206(x.Value, out id, out code); } catch (Exception ex) { HookError("replay import", ex); m = "The replay couldn't be read: " + ex.Message; }
                        if (!drop && code == "" && x.Value.Ok && x.Value.NotListed) { replayAsk206.Enqueue(x.Value); continue; }   // 2.1: asked below, one by one
                        msg = (msg == "" ? "" : msg + "\n") + (got.Count > 1 ? Path.GetFileName(x.Key) + ": " : "") + m; if (code != "") last = id; if (PlaysAfter303(drop, x.Key, code)) play = id; any |= code != "" && code != "dup"; tally.Add(code);
                        if (drop && code != "" && !string.Equals(Path.GetFileName(Path.GetDirectoryName(x.Key)), "done", StringComparison.OrdinalIgnoreCase)) try { string dd = Path.Combine(ImportsDir, "done"); Directory.CreateDirectory(dd); string to = Path.Combine(dd, Path.GetFileName(x.Key)); if (File.Exists(to)) File.Delete(to); File.Move(x.Key, to); } catch { }
                    }
                    if (got.Count > 4) msg = ManyText206(got.Count, tally, replayAsk206.Count, msg);   // 2.1: one line for a whole folder
                    if (drop && !any) return;   // a file waiting for its game: tried again at the next start
                    if (replayAsk206.Count > 0) Dispatcher.BeginInvoke(new Action(AskReplayGame), DispatcherPriority.Background); if (msg == "") return;
                    replayMsg206 = msg; SetStatus(msg.Replace("\n", "  ")); own206 = null; if (any) ScheduleLocalRebuild(FastRebuildSecs, "Your replay is in ✔");
                    if (!any && last != "" && Playing303(last)) { SetStatus(msg.Replace("\n", "  ")); return; }   // the same file twice: the viewer you are in stays as it is
                    if (play != "") AskPlay303(play);
                    if (!drop && last != "") OpenReview206(last); else if (OnYou || OnMatches206) Show(page);
                }));
            });
        }
        // a pile of files in one line, and the first few that didn't work with their reason
        internal static string ManyText206(int files, List<string> codes, int asked, string lines)
        {
            int dup = codes.Count(c => c == "dup"), bad = codes.Count(c => c == ""), ok = codes.Count - dup - bad; var p = new List<string>(); if (ok > 0) p.Add(ok + " added"); if (dup > 0) p.Add(dup + " already here"); if (asked > 0) p.Add(asked + " to place by hand"); if (bad > 0) p.Add(bad + " not saved");
            var why = lines.Split('\n').Where((x, i) => i < codes.Count && codes[i] == "").Take(5).ToList(); return files + " replay files: " + string.Join(", ", p) + "." + (why.Count == 0 ? "" : "\n" + string.Join("\n", why)) + (bad > why.Count ? "\nand " + (bad - why.Count) + " more" : "");
        }
        // files or folders dropped on the window: their .json files, folders one level deep
        internal static string[] DroppedReplays206(string[] paths) { return (paths ?? new string[0]).SelectMany(p => { try { return Directory.Exists(p) ? Directory.GetFiles(p, "*.json") : new[] { p }; } catch { return new string[0]; } }).Where(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(500).ToArray(); }
        void TakeDrops206()
        {
            AllowDrop = true; DragEventHandler over = (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop) && !(e.OriginalSource is TextBox)) { e.Effects = replayBusy206 ? DragDropEffects.None : DragDropEffects.Copy; e.Handled = true; } }; DragOver += over;
            Drop += (s, e) => { if (SelfTest || !e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Handled = true; var fs = DroppedReplays206(e.Data.GetData(DataFormats.FileDrop) as string[]); if (fs.Length == 0) SetStatus("Drop replay files you exported (.json), or a folder with them."); else ImportReplays206(fs, false); };
        }
        static Replay206 ReadReplayFile206(string f, string uid)
        {
            try { if (new FileInfo(f).Length > Replay206.MaxBytes) return new Replay206 { Why = "This file is too big to be a replay export." }; return Replay206.Read(File.ReadAllText(f), uid); }
            catch (Exception ex) { return new Replay206 { Why = "The file couldn't be read: " + ex.Message }; }
        }
        // replay*.json files left in the imports folder, looked at when the app starts
        void ScanReplays206()
        {
            if (SelfTest) return; try { if (!Directory.Exists(ImportsDir)) return; var fs = Directory.GetFiles(ImportsDir, "replay*.json").ToList(); string dd = Path.Combine(ImportsDir, "done");
                if (Directory.Exists(dd) && InboxMatchesRead().Values.Any(x => J.S(x, "kind") == Replay206.Kind && !(J.N(x, "rv") >= Replay206.Format))) fs.AddRange(Directory.GetFiles(dd, "replay*.json"));   // an update reads more out of the same file
                ImportReplays206(fs.ToArray(), true); } catch (Exception ex) { HookError("replay import", ex); }
        }
        FrameworkElement ReplayButton206()
        {
            var s = new StackPanel { Tag = "replay206", Margin = new Thickness(0, 10, 0, 0) }; var b = U.Button("Import replay file", PickReplay206); b.Tag = "replay206:import"; b.HorizontalAlignment = HorizontalAlignment.Left; b.ToolTip = "Open your game in RivalsData's replay viewer, press Export with every box ticked, then pick that file here. Several at once is fine, and you can also drop files or a whole folder on this window"; s.Children.Add(b);
            s.Children.Add(Line206("From RivalsData's replay viewer: open your own game, Export with every box ticked, then pick the file here. It opens in the replay viewer, ready to play. Other players are kept only as heroes, numbers and where they walked, never names.", 11.5, P.Dim2, 5)); if (replayMsg206 != "") s.Children.Add(Line206(replayMsg206, 12.5, P.Yellow, 4)); return s;
        }
        internal static bool FromReplay206(object raw) { return J.S(raw, "name") == Replay206.Source; }
        // times here count played time only; the replay's own clock also runs through hero select and breaks
        internal static string ReplayClock206(object raw)
        {
            var l = J.A(raw, "rounds").Where(x => J.N(x, "add") >= 1 && J.N(x, "at") >= 0).ToList(); if (l.Count == 0) return "";
            return "Times count played time only. To find a moment in the replay, add " + string.Join(", ", l.Select((x, i) => CoachsRead.Clock(J.N(x, "add")) + (l.Count == 1 ? "" : i == 0 ? " in round 1" : " from " + CoachsRead.Clock(J.N(x, "at")) + " on"))) + ".";
        }

        // ------------------------------------------------------------ self-tests: a made-up replay, no real game in it
        internal static Dictionary<string, object> SampleReplay206()
        {
            Func<double, string, string, object> kill = (t, a, b) => M206("time", t, "type", "kill", "killer_uid", a, "victim_uid", b);
            var ev = L206(M206("time", 0, "type", "map_load"), M206("time", 100, "type", "round_start"), kill(110, "me", "e1"), kill(114, "m1", "e2"), kill(120, "e1", "m1"), kill(122, "me", "e1"),
                kill(160, "e2", "me"), kill(165, "e1", "m1"), M206("time", 200, "type", "hybrid_round_ended", "team", 2), kill(200, "e1", "m2"), M206("time", 202, "type", "round_change"),
                M206("time", 300, "type", "round_start"), M206("time", 330, "type", "ultimate", "player_uid", "me", "hero_id", 1036, "end_time", 334), kill(333, "m1", "e2"), kill(336, "me", "e1"), kill(345, "e2", "me"), M206("time", 500, "type", "hybrid_match_ended", "team", 1));
            var kills = ev.Where(e => J.S(e, "type") == "kill").ToList(); var sb = new List<object>(); var ps = new List<object>(); var ul = new List<object>(); var who = new Dictionary<string, string> { { "me", "1036" }, { "m1", "1047" }, { "m2", "1048" }, { "e1", "1026" }, { "e2", "1030" } };
            for (int t = 0; t <= 500; t += 5)
            {
                Func<string, string, int> n = (p, k) => kills.Count(e => J.N(e, "time") <= t && J.S(e, k) == p); var row = new Dictionary<string, object>();
                foreach (var w in who) row[w.Key] = t < 90 ? new Dictionary<string, object>() : M206(w.Value, M206("kills", n(w.Key, "killer_uid"), "deaths", n(w.Key, "victim_uid"), "assists", w.Key == "me" && t >= 335 ? 1 : 0, "final_blows", n(w.Key, "killer_uid"), "damage", w.Key == "me" ? t * 10 : t * 5, "damage_taken", t, "healing", w.Key == "m2" ? t * 10 : 0));
                sb.Add(M206("time", t, "players", row)); foreach (var w in who) { bool off = t < 100 || kills.Any(e => J.S(e, "victim_uid") == w.Key && J.N(e, "time") <= t && J.N(e, "time") > t - 10); ps.Add(M206("time", t, "player_uid", w.Key, "x", off ? null : (object)(w.Key == "me" ? 3000.0 : 0.0), "y", off ? null : (object)0.0, "facing_degrees", off ? null : (object)(w.Key == "me" ? 90.0 : 450.0))); } ul.Add(M206("time", t, "player_uid", "me", "percent", t < 100 ? null : (object)(t < 270 ? t / 3.0 : t < 330 ? 100.0 : 5.0)));
            }
            return M206("version", 2, "replay", M206("code", "900000000001", "duration_seconds", 510.5), "players", who.ToDictionary(w => w.Key, w => (object)M206("name", "Secret " + w.Key, "team", w.Key[0] == 'm' ? 1 : 2)), "events", ev, "scoreboard", sb.ToArray(), "positions", ps.ToArray(), "ultimates", ul.ToArray(), "objectives", Enumerable.Range(0, 101).Select(i => (object)M206("time", i * 5, "contested", false, "payload", M206("x", 2000.0, "y", 0.0))).ToArray());
        }
        void Replay206SelfTests(Action<string, Action> step)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            string good = ser.Serialize(SampleReplay206()); Func<Dictionary<string, object>> copy = () => (Dictionary<string, object>)ser.DeserializeObject(good);
            Func<string, Dictionary<string, object>> recent = o => M206("id", "g1", "h", "1036", "t", 1797000000, "k", 3, "d", 2, "a", 1, "dur", 300, "out", o, "map", "Test Map", "mode", "Competitive");
            Action<Action> temp = run => { string dir = Path.Combine(Path.GetTempPath(), "ts-replay-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); var kP = inboxMatchesTest; try { inboxMatchesTest = Path.Combine(dir, "inbox-matches.json"); own206 = null; run(); } finally { inboxMatchesTest = kP; own206 = null; try { Directory.Delete(dir, true); } catch { } } };
            step("2.0.6 replay file: line, heroes, played time, fights, first kill, ults and team part are read right", () =>
            {
                var r = Replay206.Read(good, "me"); eq("ok", r.Why, ""); eq("line", r.K + "/" + r.D + "/" + r.A + " " + J.N(r.Me, "finalHits") + " " + J.N(r.Me, "damageDealt"), "3/2/1 3 5000"); eq("played time", r.Dur, 300); eq("team", J.S(r.Team, "us") + "-" + J.S(r.Team, "them") + " kp" + J.S(r.Team, "kp") + " dmg" + J.S(r.Team, "dmg"), "5-5 kp80 dmg50");
                var evs = (object[])ser.DeserializeObject(ser.Serialize(KeepEvents206(r.Events.ToArray()))); var g = You206.From("x", M206("t", 1, "hero", "1036", "dur", 300, "out", "win", "evs", evs), h => "Duelist", h => h);
                eq("events", string.Join(" ", g.Ev.OrderBy(e => e.At).ThenBy(e => e.Type).Select(e => e.Type + e.At + (e.Hero != "" ? ":" + e.Hero : ""))), "fight10 kill10:1026 kill22:1026 death60:1030 fight60 ready100 ult130 fight133 kill136:1026 death145:1030");
                eq("fights", string.Join(" ", g.Read.Fights.Select(f => f.For + "-" + f.Against + (f.Won.HasValue ? f.Won.Value ? "W" : "L" : "E") + f.Open)), "3-1W1 0-2L-1 2-1E-1"); eq("nearest teammate", g.Ev.First(e => e.Type == "death").Near, 30); eq("ult for the team", g.Ev.First(e => e.Type == "ult").Team, 2);
                var tags = g.Read.Findings.Select(f => f.Tag).ToList(); foreach (var t in new[] { "FIRST TO DIE", "OPENING KILL", "ULT PAID OFF", "DIED ALONE" }) if (!tags.Contains(t)) throw new Exception("no " + t + " in " + string.Join(",", tags)); if (!g.Read.Findings.Any(f => f.Text.Contains("first on your team to die"))) throw new Exception("the first death isn't named"); eq("replay clock", ReplayClock206(M206("rounds", r.Rounds.ToArray())), "Times count played time only. To find a moment in the replay, add 1:40 in round 1, 3:20 from 1:40 on.");
            });
            step("2.0.6 replay file: a player who left still counts for their side, Domination's round names, self-kills", () =>
            {
                Func<Replay206, string> fights = r => string.Join(" ", r.Events.Where(e => J.S(e, "type") == "fight").Select(e => J.S(J.G(e, "data"), "us") + "-" + J.S(J.G(e, "data"), "them")));
                var c = copy(); ((Dictionary<string, object>)c["players"]).Remove("e2"); foreach (var x in J.A(c, "scoreboard")) ((Dictionary<string, object>)J.G(x, "players")).Remove("e2"); var a = Replay206.Read(ser.Serialize(c), "me"); eq("enemy left", a.Why + fights(a) + " " + a.Skipped, "3-1 0-2 2-1 0"); eq("no hero is guessed for them", J.S(J.G(a.Events.First(e => J.S(e, "type") == "death"), "data"), "killerHeroId"), "");
                c = copy(); ((Dictionary<string, object>)c["players"]).Remove("m1"); a = Replay206.Read(ser.Serialize(c), "me"); eq("teammate left", a.Why + fights(a), "3-1 0-2 2-1");
                a = Replay206.Read(good.Replace("hybrid_round_ended", "control_round_won").Replace("hybrid_match_ended", "control_match_won"), "me"); eq("Domination names", a.Dur, 300);
                c = copy(); c["events"] = J.A(c, "events").Concat(new object[] { M206("time", 400, "type", "kill", "killer_uid", "e1", "victim_uid", "e1") }).ToArray(); a = Replay206.Read(ser.Serialize(c), "me"); eq("a self-kill isn't your team's kill", J.S(a.Team, "us"), "5");
            });
            step("2.0.6 replay file: joins its own game by code or by numbers, never guesses, keeps no names or player IDs", () => temp(() =>
            {
                var r = Replay206.Read(good, "me"); string why; var none = new Dictionary<string, object>(); var a = recent("win"); var b = recent("loss"); b["id"] = "g2";
                eq("by numbers", J.S(ReplayGame206(r, L206(a), none, out why), "id"), "g1"); eq("two alike", ReplayGame206(r, L206(a, b), none, out why) == null && why.Contains("can't tell"), true); eq("by code", J.S(ReplayGame206(r, L206(a, b), M206("g2", "900000000001"), out why), "id"), "g2"); a["k"] = 4; eq("not in the list", ReplayGame206(r, L206(a), none, out why) == null && why.Contains("isn't in your match list"), true);
                var kD = D; try
                {
                    var d2 = new Dictionary<string, object>(D as Dictionary<string, object> ?? new Dictionary<string, object>()); var pl = new Dictionary<string, object>(J.G(D, "player") as Dictionary<string, object> ?? new Dictionary<string, object>()); pl["recent"] = L206(recent("loss")); d2["player"] = pl; D = d2; string id, code;
                    InboxMatchesPathWrite206(ser.Serialize(M206("m:g1", M206("t", 1797000000, "hero", "1036", "matchId", "g1", "mode", "Competitive", "map", "Test Map", "out", "loss", "k", 3, "d", 2, "a", 1, "dur", 300, "kind", "ocr", "name", "collector", "q", 13, "ln", M206("acc", 44), "evs", L206(M206("a", 5, "t", "kill"))))));
                    string m = SaveReplay206(r, out id, out code); eq("saved over a weaker collector record", id + " " + code, "g1 upgraded"); SaveReplay206(r, out id, out code); eq("twice", code, "dup"); string f = File.ReadAllText(InboxMatchesPath); foreach (var s in new[] { "Secret", ":\"me\"", "\"e1\"", "\"m1\"", "uid" }) if (f.Contains(s)) throw new Exception("the saved file has " + s);
                    own206 = null; var g = OwnGame206("g1"); if (g == null) throw new Exception("not in OwnGames206"); eq("result from the saved game", g.Won, false); eq("accuracy kept from the collector", g.Num("acc"), 44); eq("fights", g.Read.Fights.Count, 3); eq("has a score", Score206(g) != null, true);
                    foreach (bool nw in new[] { false, true }) { bool k = narrow; try { narrow = nw; var tab = ReviewTab206("g1"); tab.Measure(new Size(nw ? 700 : 1200, 2000)); tab.Arrange(new Rect(0, 0, nw ? 700 : 1200, 2000)); Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = x => new[] { x }.Concat(LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>().SelectMany(c => tree(c))); var tx = tree(tab).OfType<TextBlock>().Select(x => x.Text ?? "").ToList(); if (tx.Any(x => x.Contains("NaN") || x.Contains("collector file"))) throw new Exception("shows " + tx.First(x => x.Contains("NaN") || x.Contains("collector file"))); foreach (var w in new[] { "KILLS YOU HAD A PART IN", nw ? "TEAMMATE" : "NEAREST TEAMMATE", "add 1:40 in round 1", "COACH'S READ", "YOUR DEATHS", "WHO KILLED WHOM" }) if (!tx.Any(x => x.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) throw new Exception("missing: " + w); } finally { narrow = k; } }
                }
                finally { D = kD; own206 = null; }
            }));
            step("2.0.6 replay file: wrong, old, cut-off and 300 damaged files are refused or skipped, never a crash", () =>
            {
                foreach (var x in new[] { new[] { "", "me", "isn't a replay" }, new[] { good.Substring(0, good.Length / 2), "me", "damaged" }, new[] { "[]", "me", "isn't a replay" }, new[] { "{\"a\":1}", "me", "isn't a replay" }, new[] { good, "", "player ID" }, new[] { good, "stranger", "not in this replay" }, new[] { good.Replace("\"version\":2", "\"version\":3"), "me", "version 3" } }) { var r = Replay206.Read(x[0], x[1]); if (r.Ok || !r.Why.Contains(x[2])) throw new Exception("expected '" + x[2] + "', got '" + r.Why + "'"); }
                foreach (var k in new[] { "events", "scoreboard" }) { var c = copy(); c[k] = L206(); if (Replay206.Read(ser.Serialize(c), "me").Ok) throw new Exception("accepted without " + k); } foreach (var k in new[] { "positions", "ultimates", "objectives" }) { var c = copy(); c.Remove(k); if (!Replay206.Read(ser.Serialize(c), "me").Ok) throw new Exception("refused without " + k); }
                var rnd = new Random(206); int ok = 0; for (int i = 0; i < 300; i++) { string t = ser.Serialize(Break206(copy(), rnd, i % 3 == 0 ? 0.0005 : i % 3 == 1 ? 0.003 : 0.02)); try { var r = Replay206.Read(t, "me"); if (r.Ok) { ok++; var g = You206.From("x", ser.DeserializeObject(ser.Serialize(M206("t", 1, "hero", "1036", "dur", r.Dur, "evs", KeepEvents206(r.Events.ToArray())))), h => "Duelist", h => h); if (g != null) You206.ScoreOf(g, new List<You206.Game> { g }, null); } } catch (Exception ex) { throw new Exception("set " + i + ": " + ex); } }
                if (ok < 30) throw new Exception("only " + ok + " of 300 lightly damaged files were readable");
            });
            string real = Environment.GetEnvironmentVariable("TIMESTREAM_REPLAY_TEST");   // developer only: check a real export; writes nothing unless a folder is named too
            if (!string.IsNullOrEmpty(real)) step("2.0.6 replay file: the real export named in TIMESTREAM_REPLAY_TEST", () => { var kP = inboxMatchesTest; try { inboxMatchesTest = Environment.GetEnvironmentVariable("TIMESTREAM_REPLAY_OUT"); if (string.IsNullOrEmpty(inboxMatchesTest)) inboxMatchesTest = Path.Combine(Path.GetTempPath(), "ts-replay-real.json"); string id, code; var sw = System.Diagnostics.Stopwatch.StartNew(); var r = ReadReplayFile206(real, J.S(cfg, "player_id")); long ms = sw.ElapsedMilliseconds; string m = SaveReplay206(r, out id, out code); if (code == "") throw new Exception(m); own206 = null; if (OwnGame206(id) == null) throw new Exception("not shown"); if (ms > 5000) throw new Exception("slow: " + ms + " ms"); } finally { inboxMatchesTest = kP; own206 = null; } });
        }
        void InboxMatchesPathWrite206(string text) { if (inboxMatchesTest != null) File.WriteAllText(inboxMatchesTest, text); }
    }
}
