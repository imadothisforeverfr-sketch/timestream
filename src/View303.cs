// Timestream 3.0.3, third part: the replay viewer, notes on the whole team, and picking up an exported replay by itself.
// The viewer plays the positions of a replay file you exported: all 12 heroes, no names and no player IDs (user, 2026-12-23).
// They are kept per game in data\tracks\<replay code>.json, away from the saved games, so those stay quick to read.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace RivalsCompanion
{
    internal class Moves303
    {
        internal class Man { public int Row; public bool Ours, Me; public double[] X, Y, U, F; public readonly List<KeyValuePair<double, string>> Hero = new List<KeyValuePair<double, string>>(); public string HeroAt(double t) { string h = Hero.Count > 0 ? Hero[0].Value : ""; foreach (var k in Hero) if (k.Key <= t + 0.05) h = k.Value; return h; } }
        internal double[] T = new double[0], Cx, Cy; internal readonly Dictionary<int, double[]> Pts = new Dictionary<int, double[]>(); internal readonly List<Man> Men = new List<Man>();
        static bool Fine(double v, double max) { return !double.IsNaN(v) && Math.Abs(v) <= max; }
        // a saved file back into numbers; null = damaged or empty. lob = the game's own scoreboard rows, which say who is on which side
        internal static Moves303 Read(object f, object[] lob)
        {
            if (J.N(f, "v") != 1) return null; var t = J.A(f, "t").Select(Review206.Raw).ToArray(); if (t.Length < 5 || t.Length > 3000 || t.Any(v => !Fine(v, 7200) || v < 0)) return null; for (int i = 1; i < t.Length; i++) if (t[i] < t[i - 1]) return null;
            var m = new Moves303 { T = t };
            foreach (var p in J.A(f, "p").Take(24))
            {
                double r = J.N(p, "r"); if (!(r >= 0 && r < lob.Length)) continue; var man = new Man { Row = (int)r, Ours = J.N(lob[(int)r], "s") == 1, Me = J.N(lob[(int)r], "me") == 1 }; var a = new double[3][]; bool ok = true; int n = 0;
                foreach (var k in new[] { "x", "y", "u" }) { var l = J.A(p, k); if (l.Length != t.Length) { ok = false; break; } a[n++] = l.Select(v => { double d = v == null ? double.NaN : Review206.Raw(v); return Fine(d, 1e5) ? d : double.NaN; }).ToArray(); } if (!ok) continue;
                man.X = a[0]; man.Y = a[1]; man.U = a[2]; foreach (var h in J.A(p, "h").Select(J.Arr).Where(q => q.Length == 2).Take(100)) { string id = h[1] as string; double at = Review206.Raw(h[0]); if (id != null && id.Length == 4 && id.All(char.IsDigit) && Fine(at, 7200)) man.Hero.Add(new KeyValuePair<double, string>(at, id)); } m.Men.Add(man);
            }
            // block C, not in files saved before it: where everyone looks, the vehicle, and the point of each round
            Func<object, string, double, double[]> some = (o, k, max) => { var l = J.A(o, k); return l.Length != t.Length ? null : l.Select(v => { double d = v == null ? double.NaN : Review206.Raw(v); return Fine(d, max) ? d : double.NaN; }).ToArray(); };
            foreach (var p in J.A(f, "p").Take(24)) { var man = m.Men.FirstOrDefault(x => x.Row == J.N(p, "r")); if (man != null) man.F = some(p, "f", 360); } m.Cx = some(f, "cx", 1e5); m.Cy = some(f, "cy", 1e5); if (m.Cx == null || m.Cy == null) m.Cx = m.Cy = null;
            foreach (var a in J.A(f, "pt").Select(J.Arr).Where(a => a.Length == 3).Take(9)) { var v = a.Select(Review206.Raw).ToArray(); if (v.All(q => Fine(q, 1e5)) && v[0] >= 0 && v[0] < 9) m.Pts[(int)v[0]] = new[] { v[1], v[2] }; }
            return m.Men.Count >= 2 ? m : null;
        }
        internal int Index(double t) { int i = Array.BinarySearch(T, t); return i >= 0 ? i : ~i - 1; }
        // where someone is: between two readings on the straight line, unless they were moved (a jump) or are dead (no reading)
        internal double[] At(Man p, double t)
        {
            int i = Math.Max(0, Index(t)); if (i >= T.Length || double.IsNaN(p.X[i]) || double.IsNaN(p.Y[i]) || t - T[i] > 7) return null; if (i + 1 >= T.Length || double.IsNaN(p.X[i + 1]) || double.IsNaN(p.Y[i + 1]) || T[i + 1] - T[i] > 7 || T[i + 1] <= T[i]) return new[] { p.X[i], p.Y[i] };
            double f = Math.Max(0, Math.Min(1, (t - T[i]) / (T[i + 1] - T[i]))), dx = p.X[i + 1] - p.X[i], dy = p.Y[i + 1] - p.Y[i]; return Math.Abs(dx) + Math.Abs(dy) > 120 ? new[] { p.X[i], p.Y[i] } : new[] { p.X[i] + dx * f, p.Y[i] + dy * f };
        }
        // the way someone looks, in degrees; between two readings the short way round
        internal double Look(Man p, double t)
        {
            int i = Math.Max(0, Index(t)); if (p.F == null || i >= T.Length || t - T[i] > 7) return double.NaN; if (i + 1 >= T.Length || double.IsNaN(p.F[i]) || double.IsNaN(p.F[i + 1]) || T[i + 1] - T[i] > 7 || T[i + 1] <= T[i]) return p.F[i];
            return p.F[i] + (((p.F[i + 1] - p.F[i]) % 360 + 540) % 360 - 180) * Math.Max(0, Math.Min(1, (t - T[i]) / (T[i + 1] - T[i])));
        }
        // the objective: the vehicle where the file has it, else this round's point
        internal double[] Goal(int round, double t)
        {
            if (Cx != null) { int i = Math.Min(Cx.Length - 1, Math.Max(0, Index(t))); if (!double.IsNaN(Cx[i]) && !double.IsNaN(Cy[i])) { if (i + 1 < Cx.Length && !double.IsNaN(Cx[i + 1]) && !double.IsNaN(Cy[i + 1]) && T[i + 1] > T[i] && Math.Abs(Cx[i + 1] - Cx[i]) + Math.Abs(Cy[i + 1] - Cy[i]) < 60) { double f = Math.Max(0, Math.Min(1, (t - T[i]) / (T[i + 1] - T[i]))); return new[] { Cx[i] + (Cx[i + 1] - Cx[i]) * f, Cy[i] + (Cy[i + 1] - Cy[i]) * f }; } return new[] { Cx[i], Cy[i] }; } }
            double[] p; return Pts.TryGetValue(round, out p) ? p : null;
        }
        // gap list, E: metres from you to the nearest healer of your team still up, at the last reading before t (one about every 5 s, so a guide, not a
        // measure). up = how many were up; NaN with none up, or when the file doesn't say where you were. Walls aren't in the file: near isn't the same as in sight
        internal const double HealFar = 40;
        internal double Healer(double t, Func<string, bool> heals, out int up)
        {
            up = -1; var me = Men.FirstOrDefault(m => m.Me); int i = Index(t); if (me == null || i < 0 || i >= T.Length) return double.NaN; while (i > 0 && t - T[i] <= 6 && double.IsNaN(me.X[i])) i--;
            if (t - T[i] > 6 || double.IsNaN(me.X[i]) || double.IsNaN(me.Y[i])) return double.NaN; var l = Men.Where(m => m.Ours && !m.Me && heals(m.HeroAt(T[i]))).ToList(); if (l.Count == 0) return double.NaN; var on = l.Where(m => !double.IsNaN(m.X[i]) && !double.IsNaN(m.Y[i])).ToList(); up = on.Count;
            return on.Count == 0 ? double.NaN : on.Min(m => Math.Sqrt((m.X[i] - me.X[i]) * (m.X[i] - me.X[i]) + (m.Y[i] - me.Y[i]) * (m.Y[i] - me.Y[i])));
        }
        // where the camera looks to follow the fight: the middle of everyone up and how far out three quarters of them are, evened out over 2 s. {x, y, metres}
        internal double[] Cam(double t, double from, double to)
        {
            var l = new List<double[]>(); for (double q = t - 1; q <= t + 1.01; q += 0.5) { if (q < from || q >= to) continue; var up = Men.Select(m => At(m, q)).Where(p => p != null).ToList(); if (up.Count < 2) continue; double x = Mid(up.Select(p => p[0])), y = Mid(up.Select(p => p[1])); var d = up.Select(p => Math.Sqrt((p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y))).OrderBy(v => v).ToList(); l.Add(new[] { x, y, d[Math.Min(d.Count - 1, d.Count * 3 / 4)] }); }
            return l.Count == 0 ? null : new[] { l.Average(c => c[0]), l.Average(c => c[1]), l.Average(c => c[2]) };
        }
        static double Mid(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToList(); return (l[(l.Count - 1) / 2] + l[l.Count / 2]) / 2; }
        internal double Ult(Man p, double t) { int i = Math.Max(0, Index(t)); return i < T.Length ? p.U[i] : double.NaN; }
    }

    // Notes on both teams in one match, from every kill in it. Fixed rules; the same game always gives the same notes.
    internal static class Team303
    {
        static string Few(int n, string one, string many) { return n + " " + (n == 1 ? one : many); }
        // seen well enough to say anything about the team
        internal static bool Known(object raw) { return Timeline206.Cover(raw) >= Timeline206.Enough && Match206.Kills(raw).Count(k => k.By != k.Of) >= 5 && Match206.Fights(raw).Count >= 2; }
        internal static List<CoachFinding> Notes(object raw, Func<string, string> role, Func<string, string> name)
        {
            var o = new List<CoachFinding>(); if (!Known(raw)) return o; var kills = Match206.Kills(raw).Where(k => k.By != k.Of).ToList(); var fights = Match206.Fights(raw); var lob = J.A(raw, "lob"); int me = Array.FindIndex(lob, x => J.N(x, "me") == 1);
            Action<string, double, double, bool, string, string> add = (tag, w, at, good, text, next) => o.Add(new CoachFinding { Tag = tag, Weight = w, At = at, Good = good, Text = text, Next = next }); Func<Match206.FightRow, List<Match206.KillRow>> of = f => kills.Where(k => k.At >= f.Start - 0.05 && k.At <= f.End + 0.05).ToList(); Func<double, string> clk = CoachsRead.Clock; Func<string, string> nm = h => h == "" ? "someone" : name(h);
            var wasted = new List<Match206.FightRow>(); var back = new List<Match206.FightRow>(); var supFirst = new List<Match206.FightRow>(); int lost = fights.Count(f => f.W == 0);
            foreach (var f in fights)
            {
                var l = of(f); int lead = 0, top = 0, low = 0; foreach (var k in l) { lead += k.Ours ? 1 : -1; top = Math.Max(top, lead); low = Math.Min(low, lead); }
                if (top >= 2 && f.W == 0) wasted.Add(f); if (low <= -2 && f.W == 1) back.Add(f); var fd = l.FirstOrDefault(k => !k.Ours); if (f.W == 0 && fd != null && fd == l[0] && role(fd.OfHero) == "Strategist") supFirst.Add(f);
                int uu = f.UltsUs.Count, ut = f.UltsThem.Count; string pre = clk(f.Start) + ": ";
                if (f.HasUlts && f.W == 0 && uu >= 3 && uu >= ut + 2) add("ULTS STACKED", 5, f.Start, false, pre + "your team used " + uu + " ults in this fight to their " + ut + " and still lost it.", "Call who goes first. Keep one ult back for the next fight when two are already out.");
                if (f.HasUlts && f.W == 1 && uu == 0 && ut >= 1) add("WON WITHOUT ULTS", 2, f.Start, true, pre + "won " + f.Us + "-" + f.Them + " against " + Few(ut, "ult", "ults") + " with none of your own.", "Your team goes into the next fight with ults they no longer have. Take it early.");
                if (f.HasDmg && f.W == 0 && f.DmgUs > f.DmgThem * 1.2 && f.DmgUs > 1500) add("DAMAGE, NO KILLS", 3, f.Start, false, pre + "your team dealt more damage (" + Math.Round(f.DmgUs).ToString("#,0", CultureInfo.InvariantCulture) + " to " + Math.Round(f.DmgThem).ToString("#,0", CultureInfo.InvariantCulture) + ") and lost the fight " + f.Us + "-" + f.Them + ".", "The damage was spread out. Pick one target together, the healer if you can reach them.");
            }
            foreach (var f in wasted) { var l = of(f); int lead = 0; double at = f.Start; foreach (var k in l) { lead += k.Ours ? 1 : -1; if (lead >= 2) { at = k.At; break; } } add("LEAD THROWN AWAY", 6, at, false, clk(at) + ": your team was two kills up and lost the fight " + f.Us + "-" + f.Them + ".", "Two up, stay together and push the rest out. Don't chase one at a time."); }
            foreach (var f in back) add("TURNED AROUND", 2, f.Start, true, clk(f.Start) + ": two kills down, and your team still won it " + f.Us + "-" + f.Them + ".", "");
            if (supFirst.Count >= 2) add("HEALER DIES FIRST", 7, supFirst[0].Start, false, "In " + supFirst.Count + " of your " + lost + " lost fights a healer on your team was the first to die, at " + string.Join(", ", supFirst.Take(4).Select(f => clk(f.Start))) + ".", "Look back before you go in. If someone is on your healer, help there first.");
            // everyone's deaths between fights: they come back one by one
            var alone = kills.Where(k => !k.Ours && !fights.Any(f => k.At >= f.Start - 1 && k.At <= f.End + 1)).ToList(); if (alone.Count >= 4) add("PICKED OFF", 4, alone[0].At, false, alone.Count + " deaths on your team came between fights, one at a time. The first was at " + clk(alone[0].At) + ".", "After a lost fight, wait for each other and go back in together.");
            // who hurt your team most, and whom they went for
            var by = kills.Where(k => !k.Ours && k.By >= 0).GroupBy(k => k.By).OrderByDescending(g => g.Count()).FirstOrDefault(); int all = kills.Count(k => !k.Ours);
            if (by != null && all >= 10 && by.Count() >= all * 0.3) { var victims = by.GroupBy(k => k.Of).OrderByDescending(g => g.Count()).First(); Func<int, string, string> main = (n, seen) => { var hs = n >= 0 && n < lob.Length ? J.A(lob[n], "h") : new object[0]; return hs.Length > 0 && Convert.ToString(hs[0], CultureInfo.InvariantCulture) != "" ? Convert.ToString(hs[0], CultureInfo.InvariantCulture) : seen; };   // the hero the scoreboard and Who killed whom show for that player
                string hero = main(by.Key, by.GroupBy(k => k.ByHero).OrderByDescending(g => g.Count()).First().Key), v = victims.Key == me ? "you" : nm(main(victims.Key, victims.First().OfHero)); add("ONE ENEMY DID IT", 6, by.First().At, false, Cap(nm(hero)) + " got " + by.Count() + " of their " + all + " kills, " + victims.Count() + " of them on " + v + ".", hero == "" ? "Watch where that player comes from before each fight." : "Know where " + nm(hero) + " is before each fight, and answer them with two people."); }
            // your deaths: did a teammate get the killer back within 5 s?
            if (me >= 0)
            {
                var mine = kills.Where(k => k.Of == me && !k.Ours).ToList(); var paid = mine.Where(d => kills.Any(k => k.Ours && k.At >= d.At && k.At <= d.At + FightEngine206.Trade)).ToList();
                if (mine.Count >= 3 && paid.Count * 3 <= mine.Count) add("NOBODY TRADED YOU", 5, mine.First(d => !paid.Contains(d)).At, false, "Your team answered " + paid.Count + " of your " + mine.Count + " deaths with a kill within 5 seconds.", "Go in when a teammate can hit the same target.");
                else if (mine.Count >= 3 && paid.Count * 3 >= mine.Count * 2) add("YOUR DEATHS WERE TRADED", 2, paid[0].At, true, "Your team answered " + paid.Count + " of your " + mine.Count + " deaths with a kill within 5 seconds.", "");
                var fk = fights.Where(f => f.W == 1 && !of(f).Any(k => k.By == me || k.Of == me) && !(f.MyDmg > 200)).ToList(); var miss = fights.Where(f => f.W == 0 && !of(f).Any(k => k.By == me || k.Of == me) && (!f.HasDmg || f.MyDmg < 200)).ToList(); if (miss.Count >= 2) add("FIGHTS WITHOUT YOU", 5, miss[0].Start, false, miss.Count + " lost fights had no kill, no death and next to no damage from you, at " + string.Join(", ", miss.Take(4).Select(f => clk(f.Start))) + ".", role(J.A(lob[me], "h").FirstOrDefault() as string ?? "") == "Strategist" ? "If you were healing, fine. If you were walking back, ask them to wait." : "Be there when it starts, or ask your team to wait for you.");
            }
            // rounds of three or more lost fights in a row
            int run = 0; double from = 0; foreach (var f in fights) { if (f.W == 0) { if (run == 0) from = f.Start; run++; } else { if (run >= 3) add("LOST IN A ROW", 5, from, false, run + " fights in a row were lost from " + clk(from) + ".", "Change something after the second one: another way in, another target, or a swap."); run = 0; } } if (run >= 3) add("LOST IN A ROW", 5, from, false, run + " fights in a row were lost from " + clk(from) + ", up to the end.", "Change something after the second one: another way in, another target, or a swap.");
            return o.OrderByDescending(f => f.Weight).ThenBy(f => f.At).ToList();
        }
        // ------------------------------------------------------------ block C: the same thing over several games, for You > What keeps repeating
        internal static readonly Dictionary<string, string[]> Again = new Dictionary<string, string[]> {
            { "LEAD THROWN AWAY", new[] { "Your team was two kills up and still lost the fight.", "Two up, stay together and push the rest out." } },
            { "HEALER DIES FIRST", new[] { "A healer on your team was the first to die in the fights you lost.", "Look back before you go in. If someone is on your healer, help there first." } },
            { "ULTS STACKED", new[] { "Your team used far more ults than theirs in one fight and lost it.", "Call who goes first, and keep one back." } },
            { "DAMAGE, NO KILLS", new[] { "Your team dealt more damage and lost the fight anyway.", "Pick one target together." } },
            { "PICKED OFF", new[] { "Your team died one at a time between fights.", "After a lost fight, wait for each other." } },
            { "ONE ENEMY DID IT", new[] { "One enemy got a big share of their kills.", "Answer that one with two people." } },
            { "NOBODY TRADED YOU", new[] { "Most of your deaths weren't answered by your team within 5 seconds.", "Go in when a teammate can hit the same target." } },
            { "FIGHTS WITHOUT YOU", new[] { "Fights were lost without you in them.", "Be there when it starts, or ask your team to wait." } },
            { "LOST IN A ROW", new[] { "Three or more fights in a row were lost.", "Change something after the second one." } },
            { "WON WITHOUT ULTS", new[] { "Your team won a fight without an ult, while theirs used one.", "" } },
            { "TURNED AROUND", new[] { "Your team was two kills down and still won the fight.", "" } },
            { "YOUR DEATHS WERE TRADED", new[] { "Your team answered most of your deaths with a kill.", "" } } };
        // read = how many of the games were seen well enough to say anything about the team. A note you marked wrong doesn't count
        internal static List<You206.Repeat> Repeats(List<You206.Game> games, Func<string, string> role, Func<string, string> name, Func<string, CoachFinding, bool> wrong, out int read)
        {
            var by = new Dictionary<string, You206.Repeat>(); read = 0;
            foreach (var g in games.AsEnumerable().Reverse())
            {
                var l = Notes(g.Raw, role, name); if (Known(g.Raw)) read++;
                foreach (var f in l.OrderBy(f => f.At)) { string[] w; if (!Again.TryGetValue(f.Tag, out w) || wrong(g.Id, f)) continue; You206.Repeat r; if (!by.TryGetValue(f.Tag, out r)) by[f.Tag] = r = new You206.Repeat { Key = f.Tag, Text = w[0], Next = w[1], Good = f.Good }; r.Spots.Add(new You206.Spot { G = g, At = f.At }); }
            }
            return by.Values.Where(r => r.Games >= 2).OrderByDescending(r => r.Games).ThenByDescending(r => r.Spots.Count).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        }
        static string Cap(string t) { return t == "" ? t : t.Substring(0, 1).ToUpperInvariant() + t.Substring(1); }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ the saved positions
        string TracksDir303 { get { return Path.Combine(Path.GetDirectoryName(InboxMatchesPath), "tracks"); } }
        static bool CodeOk303(string c) { return !string.IsNullOrEmpty(c) && c.Length <= 24 && c.All(char.IsDigit); }
        void SaveMoves303(Replay206 r) { if (!CodeOk303(r.Code) || r.Moves == null || SelfTest && inboxMatchesTest == null) return; try { Directory.CreateDirectory(TracksDir303); WriteJsonFile(Path.Combine(TracksDir303, r.Code + ".json"), r.Moves, false); moves303.Remove(r.Code); } catch (Exception ex) { HookError("replay positions", ex); } }
        readonly Dictionary<string, Moves303> moves303 = new Dictionary<string, Moves303>();
        internal Moves303 MovesOf303(You206.Game g)
        {
            string c = J.S(g.Raw, "replayId"); Moves303 m; if (!CodeOk303(c) || !FromReplay206(g.Raw)) return null; if (moves303.TryGetValue(c, out m)) return m; string f = Path.Combine(TracksDir303, c + ".json"); if (!File.Exists(f)) return null;
            try { m = Moves303.Read(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(f)), J.A(g.Raw, "lob")); } catch (Exception ex) { HookError("replay positions", ex); } if (moves303.Count > 6) moves303.Clear(); return moves303[c] = m;
        }

        // ------------------------------------------------------------ the viewer
        internal class View303 { public double At = double.NaN, Speed = 2; public int Focus = -1; public bool Heat, Zoom, Act, Skip, Pen, NoMap; public Lay303 Lay; public System.Windows.Ink.StrokeCollection Ink = new System.Windows.Ink.StrokeCollection(); }
        readonly Dictionary<string, View303> views303 = new Dictionary<string, View303>(); static readonly double[] Speeds303 = { 0.5, 1, 2, 4, 8 };
        FrameworkElement FullViewer303(string id, You206.Game g) { return Viewer303(id, g, false); }
        FrameworkElement Viewer303(string id, You206.Game g, bool big)
        {
            bool narrow = this.narrow && !big;
            var mv = MovesOf303(g); if (mv == null) return null; View303 v; if (!views303.TryGetValue(id, out v)) views303[id] = v = new View303(); double end = Math.Max(g.Dur >= 60 && g.Dur < 7200 ? g.Dur : 0, mv.T[mv.T.Length - 1]); if (!big && LooksAt206(id)) v.At = lookAt206; if (double.IsNaN(v.At)) v.At = 0;
            var st = Field206.RoundStarts(g.Raw); var kills = Match206.Kills(g.Raw); var fights = Match206.Fights(g.Raw); var ults = J.A(g.Raw, "ul").Select(J.Arr).Where(a => a.Length >= 5).Select(a => new { At = Review206.Raw(a[0]), Us = Review206.Raw(a[1]) == 1, Hero = Convert.ToString(a[2], CultureInfo.InvariantCulture) }).Where(a => a.At >= 0 && a.At < 7200).OrderBy(a => a.At).ToList();
            double W = narrow ? 700 : 1120, H = narrow ? 440 : 520; var s = new StackPanel { Tag = "review:full:viewer" }; if (big) s.Width = W; s.Children.Add(Head206T("REPLAY VIEWER", mv.Men.Count + " heroes from above, from your exported replay, read every 5 s · green = your team, orange = theirs, yellow = you"));
            // the map: what everyone walked on draws the floor, so no picture of the site or the game is needed
            var map = new Canvas { Width = W, Height = H, ClipToBounds = true, Background = P.B("#FFFFFF", 0.03) }; var world = new Canvas { Width = W, Height = H }; var zoom = new ScaleTransform(1, 1); var pan = new TranslateTransform(); var tg = new TransformGroup(); tg.Children.Add(zoom); tg.Children.Add(pan); world.RenderTransform = tg; map.Children.Add(world);
            var floor = new System.Windows.Shapes.Path { Stroke = P.B("#C9CDD5", 0.12), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false }; var heat = new System.Windows.Shapes.Path { Fill = P.B("#F2636F", 0.13), IsHitTestVisible = false }; var pic = new Image { Opacity = 0.8, IsHitTestVisible = false, Visibility = Visibility.Collapsed, Tag = "view303:pic" }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); world.Children.Add(pic); world.Children.Add(floor); world.Children.Add(heat);
            var goal = new Grid { Width = 40, Height = 40, IsHitTestVisible = false, Visibility = Visibility.Collapsed, Tag = "view303:goal" }; var ring = new Ellipse { StrokeThickness = 3, Fill = P.B("#0B0C0F", 0.35) }; goal.Children.Add(ring); var gtx = U.T("", 11, P.Text, FontWeights.Bold); gtx.HorizontalAlignment = HorizontalAlignment.Center; gtx.VerticalAlignment = VerticalAlignment.Center; goal.Children.Add(gtx); world.Children.Add(goal); string obk = J.S(g.Raw, "obk"); var obj = Field206.Rows(g.Raw, "ob", obk == "hold" ? 4 : 3); var trail = new Polyline { StrokeThickness = 2.5, Opacity = 0.8, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false }; world.Children.Add(trail);
            var dots = mv.Men.Select(m => new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(m.Me ? 3.5 : 2.5), BorderBrush = m.Me ? (Brush)P.Yellow : m.Ours ? P.Green : P.Orange, Background = P.B("#0B0C0F", 1), Tag = "view303:dot", Cursor = Cursors.Hand }).ToList(); var dead = mv.Men.Select(m => { var x = U.T("✕", 15, m.Ours ? (Brush)P.Green : P.Orange, FontWeights.Bold); x.Opacity = 0.75; x.IsHitTestVisible = false; return x; }).ToList(); var looks = mv.Men.Select(m => new Polygon { Points = new PointCollection { new Point(17, -7), new Point(27, 0), new Point(17, 7) }, Fill = m.Me ? (Brush)P.Yellow : m.Ours ? P.Green : P.Orange, Stroke = P.B("#0B0C0F", 1), StrokeThickness = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed, Tag = "view303:look" }).ToList(); foreach (var x in looks) world.Children.Add(x); foreach (var x in dead) world.Children.Add(x); foreach (var d in dots) world.Children.Add(d);
            var feed = new StackPanel { Margin = new Thickness(12, 10, 0, 0), IsHitTestVisible = false }; map.Children.Add(feed); var scale = new Canvas { Width = W, Height = H, IsHitTestVisible = false }; map.Children.Add(scale);
            var ink = new InkCanvas { Width = W, Height = H, Background = Brushes.Transparent, Strokes = v.Ink, IsHitTestVisible = v.Pen, DefaultDrawingAttributes = new System.Windows.Ink.DrawingAttributes { Color = Color.FromRgb(255, 214, 102), Width = 4, Height = 4 } }; map.Children.Add(ink); s.Children.Add(ChartBox206(map));
            // the time bar: fights as blocks, every kill as a line, ults as diamonds. Click or drag to go there
            double bw = W, bh = 46 + Lane303; var bar = new Canvas { Width = bw, Height = bh, Background = P.B("#FFFFFF", 0.04), Cursor = Cursors.Hand, Tag = "view303:bar", Margin = new Thickness(0, 6, 0, 0) }; Func<double, double> X = t => 6 + (bw - 12) * Math.Max(0, Math.Min(1, t / end));
            foreach (var f in fights) { var b = new Rectangle { Width = Math.Max(3, X(f.End) - X(f.Start)), Height = bh, Fill = f.W == 1 ? P.B("#4CCB92", 0.16) : f.W == 0 ? P.B("#F2636F", 0.16) : P.B("#FFFFFF", 0.08) }; Canvas.SetLeft(b, X(f.Start)); bar.Children.Add(b); }
            foreach (double r in st.Where(r => r > 0)) bar.Children.Add(new Line { X1 = X(r), X2 = X(r), Y1 = 0, Y2 = bh, Stroke = P.B("#FFFFFF", 0.5), StrokeDashArray = new DoubleCollection { 3, 3 } }); foreach (var k in kills) bar.Children.Add(new Line { X1 = X(k.At), X2 = X(k.At), Y1 = k.Ours ? 4 : 24, Y2 = k.Ours ? 20 : 40, Stroke = k.Ours ? P.Green : P.Orange, StrokeThickness = 1.6 }); foreach (var u in ults) { var q = U.T("◆", 9, u.Us ? P.Green : P.Orange); Canvas.SetLeft(q, X(u.At) - 4); Canvas.SetTop(q, u.Us ? 12 : 22); bar.Children.Add(q); }
            // who is ahead: players up, and every full ult counts for half a player
            Func<double, double> ahead = t => { double a = 0; foreach (var m in mv.Men) { int side = m.Ours ? 1 : -1; if (mv.At(m, t) != null && !kills.Any(k => k.Of == m.Row && k.At <= t && t - k.At < 3)) a += side; if (mv.Ult(m, t) >= 99.95) a += side * 0.5; } return a; }; Ahead303(bar, X, 46, end, ahead);
            var head = new Line { Y1 = 0, Y2 = bh, Stroke = P.Yellow, StrokeThickness = 2 }; bar.Children.Add(head); s.Children.Add(ChartBox206(bar)); var clock = U.T("", 15, P.Text, FontWeights.SemiBold); clock.Tag = "view303:clock"; clock.VerticalAlignment = VerticalAlignment.Center; clock.Margin = new Thickness(0, 0, 14, 0); var state = U.T("", 12.5, P.Dim); state.VerticalAlignment = VerticalAlignment.Center;
            // both teams: hero, kills and deaths so far, ult charge. Click one to follow them
            var teams = new Grid { Margin = new Thickness(0, 8, 0, 0) }; teams.ColumnDefinitions.Add(new ColumnDefinition()); teams.ColumnDefinitions.Add(new ColumnDefinition()); var chips = new List<Border>(); var chipT = new List<TextBlock>(); var chipU = new List<Border>(); var chipA = new List<Border>();
            for (int c = 0; c < 2; c++) { var w = U.Wrap(); w.Margin = new Thickness(0, 0, 8, 0); w.Tag = c == 0 ? "us" : "them"; teams.Children.Add(U.At(w, c)); }
            var shown = new string[mv.Men.Count]; int round = -1; Func<double[], Point> fit = null; double k0 = 1; Action draw = null; Action<double> go = null;
            var pics = LayPics303(g.Map); double[] mid = { 0, 0 }; double span = 100; bool lined = false; Action layPic = null;
            Action<int> layFloor = rd =>
            {
                round = rd; var pts = new List<double[]>(); for (int i = 0; i < mv.T.Length; i++) if (Field206.RoundAt(st, mv.T[i]) == rd) foreach (var m in mv.Men) if (!double.IsNaN(m.X[i]) && !double.IsNaN(m.Y[i])) pts.Add(new[] { m.X[i], m.Y[i] }); scale.Children.Clear(); floor.Data = null; fit = null; if (pts.Count < 2) return; Size size; var raw = Fit206(pts, W, H, out k0, out size); double ox = (W - size.Width) / 2, oy = (H - size.Height) / 2; fit = p => { var q = raw(p); return new Point(q.X + ox, q.Y + oy); };
                // every step anyone took, as one wide line: together they show the walkable ground
                var geo = new StreamGeometry(); using (var x = geo.Open()) foreach (var m in mv.Men) { double[] was = null; for (int i = 0; i < mv.T.Length; i++) { var q = Field206.RoundAt(st, mv.T[i]) != rd || double.IsNaN(m.X[i]) || double.IsNaN(m.Y[i]) ? null : new[] { m.X[i], m.Y[i] }; if (q != null) { bool on = was != null && Math.Sqrt((q[0] - was[0]) * (q[0] - was[0]) + (q[1] - was[1]) * (q[1] - was[1])) <= 45; var a = fit(on ? was : q); var b = fit(q); x.BeginFigure(a, false, false); x.LineTo(on ? b : new Point(b.X + 0.1, b.Y), true, false); } was = q; } }
                floor.StrokeThickness = Math.Max(8, 4.5 * k0); geo.Freeze(); floor.Data = geo; ScaleBar206(scale, k0);
                var mx = pts.Select(p => p[0]).OrderBy(p => p).ToList(); var my = pts.Select(p => p[1]).OrderBy(p => p).ToList(); mid = new[] { mx[mx.Count / 2], my[my.Count / 2] }; span = Math.Max(mx[mx.Count - 1] - mx[0], my[my.Count - 1] - my[0]); layPic();
            };
            layPic = () => { var l = v.Lay ?? Lay303.For(OwnLays303(), pics.Select(p => p[0]).ToList(), mid[0], mid[1]); lined = PlaceLay303(pic, v.NoMap && v.Lay == null ? null : l, fit); floor.Opacity = lined && v.Lay == null ? 0.25 : 1; };
            Action layHeat = () => { heat.Data = null; if (!v.Heat || fit == null) return; var who = v.Focus >= 0 && v.Focus < mv.Men.Count ? mv.Men[v.Focus] : mv.Men.FirstOrDefault(m => m.Me); if (who == null) return; var gg = new GeometryGroup { FillRule = FillRule.Nonzero }; heat.Fill = Brushes.Transparent; var dg = new DrawingGroup(); for (int i = 0; i < mv.T.Length; i++) if (Field206.RoundAt(st, mv.T[i]) == round && !double.IsNaN(who.X[i]) && !double.IsNaN(who.Y[i])) { var e = new EllipseGeometry(fit(new[] { who.X[i], who.Y[i] }), Math.Max(6, 3 * k0), Math.Max(6, 3 * k0)); gg.Children.Add(e); dg.Children.Add(new GeometryDrawing(P.B("#F2636F", 0.16), null, e)); } if (gg.Children.Count == 0) return; heat.Data = new RectangleGeometry(gg.Bounds); heat.Fill = new DrawingBrush(dg) { Stretch = Stretch.Fill }; };
            for (int i = 0; i < mv.Men.Count; i++)
            {
                int n = i; var m = mv.Men[i]; var row = new StackPanel { Orientation = Orientation.Horizontal }; var face = new Border { Width = 24, Height = 24 }; var t = U.T("", 11.5, m.Me ? (Brush)P.Yellow : P.Text); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(6, 0, 6, 0); var ub = new Border { Height = 5, Width = 0, Background = P.Yellow, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) }; var ug = new Border { Width = 34, Height = 5, Background = P.B("#FFFFFF", 0.12), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Child = ub };
                row.Children.Add(face); row.Children.Add(t); row.Children.Add(ug); var chip = new Border { Child = row, Padding = new Thickness(5, 3, 8, 3), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Background = P.B("#FFFFFF", 0.05), BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Tag = "view303:man", ToolTip = "Follow this player: their path of the last 20 seconds" }; ((Panel)teams.Children[m.Ours ? 0 : 1]).Children.Add(chip); chips.Add(chip); chipT.Add(t); chipU.Add(ub); chipA.Add(face); Action pick = () => { v.Focus = v.Focus == n ? -1 : n; layHeat(); draw(); }; U.Click(chip, pick); U.Click(dots[i], pick);
            }
            draw = () =>
            {
                double at = v.At; int rd = Field206.RoundAt(st, at); if (rd != round) { layFloor(rd); layHeat(); } head.X1 = head.X2 = X(at); clock.Text = Clk206(at) + " / " + Clk206(end); var past = kills.Where(k => k.At <= at).ToList(); int us = past.Count(k => k.Ours), them = past.Count - us; var fg = fights.FirstOrDefault(f => at >= f.Start - 1 && at <= f.End + 1); state.Text = "Kills " + us + " - " + them + (st.Count > 1 ? " · round " + (rd + 1) : "") + (fg != null ? " · fight " + (fights.IndexOf(fg) + 1) + " of " + fights.Count : "");
                int left = 0, right = 0; int zi = v.Focus >= 0 && v.Focus < mv.Men.Count ? v.Focus : mv.Men.FindIndex(m => m.Me); double z = v.Zoom ? 2 : 1; double[] eye = null;
                if (fit != null && v.Zoom) eye = zi >= 0 ? mv.At(mv.Men[zi], at) : null; else if (fit != null && v.Act) { eye = mv.Cam(at, st[rd], rd + 1 < st.Count ? st[rd + 1] : end + 1); if (eye != null) z = Math.Max(1, Math.Min(3, H * 0.42 / Math.Max(1, eye[2] * k0))); }
                if (eye != null) { var q = fit(eye); zoom.ScaleX = zoom.ScaleY = z; pan.X = Math.Min(0, Math.Max(-W * (z - 1), W / 2 - z * q.X)); pan.Y = Math.Min(0, Math.Max(-H * (z - 1), H / 2 - z * q.Y)); } else if (!v.Zoom) { zoom.ScaleX = zoom.ScaleY = 1; pan.X = pan.Y = 0; }
                for (int i = 0; i < mv.Men.Count; i++)
                {
                    var m = mv.Men[i]; string h = m.HeroAt(at); if (shown[i] != h) { shown[i] = h; var he = Get(h); dots[i].Child = he == null ? null : U.Avatar(he, m.Me ? 27 : 29); chipA[i].Child = he == null ? null : U.Avatar(he, 24); dots[i].ToolTip = (m.Me ? "You, " : "") + HeroNameOf(h); }
                    var p = fit == null ? null : mv.At(m, at); if (past.Any(k => k.Of == m.Row && at - k.At < 3)) p = null; dots[i].Visibility = p == null ? Visibility.Collapsed : Visibility.Visible; if (p != null) { var q = fit(p); dots[i].RenderTransform = new ScaleTransform(1 / z, 1 / z, 17, 17); Canvas.SetLeft(dots[i], q.X - 17); Canvas.SetTop(dots[i], q.Y - 17); Panel.SetZIndex(dots[i], m.Me ? 3 : i == v.Focus ? 2 : 1); if (m.Ours) left++; else right++; }
                    double lk = p == null ? double.NaN : mv.Look(m, at); looks[i].Visibility = double.IsNaN(lk) ? Visibility.Collapsed : Visibility.Visible; if (!double.IsNaN(lk)) { var q = fit(p); double ra = lk * Math.PI / 180; var to = fit(new[] { p[0] + Math.Cos(ra), p[1] + Math.Sin(ra) }) - q; var tr = new TransformGroup(); tr.Children.Add(new ScaleTransform(1 / z, 1 / z)); tr.Children.Add(new RotateTransform(Math.Atan2(to.Y, to.X) * 180 / Math.PI)); looks[i].RenderTransform = tr; Canvas.SetLeft(looks[i], q.X); Canvas.SetTop(looks[i], q.Y); Panel.SetZIndex(looks[i], m.Me ? 3 : i == v.Focus ? 2 : 1); }
                    var d = past.LastOrDefault(k => k.Of == m.Row && at - k.At < 8); var dp = d == null || fit == null || p != null ? null : mv.At(m, Math.Max(0, d.At - 0.1)) ?? mv.At(m, Math.Max(0, d.At - 5)); dead[i].Visibility = dp == null ? Visibility.Collapsed : Visibility.Visible; if (dp != null) { var q = fit(dp); dead[i].RenderTransform = new ScaleTransform(1 / z, 1 / z, 6, 11); Canvas.SetLeft(dead[i], q.X - 6); Canvas.SetTop(dead[i], q.Y - 11); }
                    chipT[i].Text = past.Count(k => k.By == m.Row) + " / " + past.Count(k => k.Of == m.Row); double u = mv.Ult(m, at); chipU[i].Width = double.IsNaN(u) ? 0 : 34 * Math.Max(0, Math.Min(100, u)) / 100; chipU[i].Background = u >= 99.95 ? (Brush)P.Yellow : P.B("#C9CDD5", 0.6); chips[i].Opacity = p == null ? 0.45 : 1; chips[i].BorderBrush = i == v.Focus ? (Brush)P.Yellow : Brushes.Transparent;
                }
                var ob = obj.LastOrDefault(o => o[0] <= at + 0.05 && at - o[0] < 12 && Field206.RoundAt(st, o[0]) == rd); var gp = fit == null ? null : mv.Goal(rd, at); goal.Visibility = gp == null ? Visibility.Collapsed : Visibility.Visible;
                if (gp != null) { var q = fit(gp); Canvas.SetLeft(goal, q.X - 20); Canvas.SetTop(goal, q.Y - 20); goal.RenderTransform = new ScaleTransform(1 / z, 1 / z, 20, 20); int own = ob == null ? -1 : (int)ob[obk == "hold" ? 3 : 2]; ring.Stroke = own == 1 ? P.Green : own == 0 ? P.Orange : P.Dim; gtx.Text = ob == null ? "" : obk == "hold" ? (own == 1 ? Math.Floor(ob[1]) + "%" : own == 0 ? Math.Floor(ob[2]) + "%" : "") : Math.Floor(ob[1] > 100 ? ob[1] - 100 : ob[1]) + "%"; }
                if (ob != null) state.Text += obk == "hold" ? " · point " + Math.Floor(ob[1]) + "% - " + Math.Floor(ob[2]) + "%" : (ob[2] == 1 ? " · you attack, " : " · they attack, ") + (obk == "push2" && ob[1] <= 100 ? "point " + Math.Floor(ob[1]) : "vehicle " + Math.Floor(ob[1] > 100 ? ob[1] - 100 : ob[1])) + "%";
                state.Text += " · alive " + left + " v " + right; int fo = v.Focus >= 0 && v.Focus < mv.Men.Count ? v.Focus : -1; var path = new PointCollection(); if (fo >= 0 && fit != null) { double[] prev = null; for (double t = Math.Max(at - 20, st[rd]); t <= at; t += 1) { var p = mv.At(mv.Men[fo], t); if (p == null || prev != null && Math.Abs(p[0] - prev[0]) + Math.Abs(p[1] - prev[1]) > 40) path = new PointCollection(); if (p != null) path.Add(fit(p)); prev = p; } trail.Stroke = dots[fo].BorderBrush; } trail.Points = path;
                scale.Visibility = z > 1.01 ? Visibility.Collapsed : Visibility.Visible;
                feed.Children.Clear(); foreach (var k in past.Where(k => at - k.At <= 7).Reverse<Match206.KillRow>().Take(5)) { var r = KillPair206(k, 24); r.Margin = new Thickness(0, 0, 0, 4); feed.Children.Add(r); } foreach (var u in ults.Where(u => u.At <= at && at - u.At <= 5)) feed.Children.Add(U.T("◆ " + HeroNameOf(u.Hero) + " ult", 13, u.Us ? P.Green : P.Orange, FontWeights.SemiBold));
            };
            var deck = NewDeck303(s, id, v, end, g, fights); deck.Draw = draw; if (!big) deck.Full = () => { v.Lay = null; Full303(deck, () => Viewer303(id, g, true)); }; Action stop = deck.Stop; go = deck.Go; Seekable303(bar, bw, deck); s.Children.Add(deck.Cap); s.Children.Add(Controls303(deck, g, clock));
            var mom = Moments303(id, g, t => { stop(); go(t); });
            var opt = U.Wrap(); opt.Margin = new Thickness(0, 6, 0, 0); var sp = new List<Border>(); Action paintOpts = null; Action<string> startLine = null; paintOpts = () =>
            {
                opt.Children.Clear(); foreach (double q in Speeds303) { double sv = q; var b = U.SubTab(q.ToString("0.#", CultureInfo.InvariantCulture) + "×", v.Speed == q, () => { v.Speed = sv; paintOpts(); }, 11); b.Tag = "view303:speed"; b.Margin = new Thickness(0, 0, 6, 4); opt.Children.Add(b); }
                Action<string, string, string, bool, Action> tog = (t, tag, tip, on, a) => Switch303(opt, t, tag, tip, on, () => { a(); paintOpts(); draw(); }); tog("SKIP QUIET", "skip", "Jump over the parts without a fight", v.Skip, () => v.Skip = !v.Skip); tog("FOLLOW THE FIGHT", "act", "The camera goes where most players are", v.Act, () => { v.Act = !v.Act; v.Zoom = false; }); tog("FOLLOW A PLAYER", "zoom", "Zoom in on you, or on the player you picked", v.Zoom, () => { v.Zoom = !v.Zoom; v.Act = false; }); tog("HEATMAP", "heat", "Where you, or the player you picked, spent this round", v.Heat, () => { v.Heat = !v.Heat; layHeat(); }); tog("DRAW", "pen", "Draw on the map", v.Pen, () => { v.Pen = !v.Pen; ink.IsHitTestVisible = v.Pen; }); if (v.Ink.Count > 0 || v.Pen) tog("CLEAR", "clear", "Wipe your drawing", false, () => v.Ink.Clear());
                if (lined && v.Lay == null) tog("MAP", "map", "The map picture under the players", !v.NoMap, () => { v.NoMap = !v.NoMap; layPic(); }); else if (v.NoMap) tog("MAP", "map", "The map picture under the players", false, () => { v.NoMap = false; layPic(); });
                if (pics.Count > 0 && v.Lay == null && !v.NoMap) tog("LINE UP", "line", lined ? "Move the map picture if it isn't right" : "Put the map picture under the players, once for this map", false, () => startLine(null)); opt.Children.Add(state);
            };
            // lining the picture up: drag it, scroll to size it, save. The players stay where they are
            var line = U.Wrap(); line.Margin = new Thickness(0, 6, 0, 0); line.Visibility = Visibility.Collapsed; line.Tag = "view303:lining"; var grab = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Visibility = Visibility.Collapsed, Tag = "view303:grab" }; map.Children.Add(grab); Action endLine = () => { v.Lay = null; line.Visibility = grab.Visibility = Visibility.Collapsed; layPic(); paintOpts(); draw(); };
            Action<double, Point> size2 = (f, c) => { var l = v.Lay; if (l == null || fit == null || l.W * f < 40 || l.W * f > 2000) return; var o = fit(new[] { l.X, l.Y }); var d = Back303(fit, c.X - o.X, c.Y - o.Y); l.X += d[0] * (1 - f); l.Y += d[1] * (1 - f); l.W *= f; layPic(); };
            startLine = pick =>
            {
                stop(); v.Zoom = false; v.Act = false; v.NoMap = false; v.Pen = false; ink.IsHitTestVisible = false; var had = Lay303.For(OwnLays303(), pics.Select(p => p[0]).ToList(), mid[0], mid[1]); string name = pick ?? (had != null ? had.Pic : pics[0][0]); if (had != null && had.Pic != name) had = null;
                var bm = U.Bmp("maps2d/" + name + ".webp", 1600); double w0 = had != null ? had.W : span * 1.2, h0 = bm == null ? w0 : w0 * bm.PixelHeight / bm.PixelWidth; v.Lay = new Lay303 { Pic = name, W = w0, X = had != null ? had.X : mid[0] - w0 / 2, Y = had != null ? had.Y : mid[1] - h0 / 2, Cx = mid[0], Cy = mid[1] };
                line.Children.Clear(); if (pics.Count > 1) foreach (var p in pics) { var q = p; var b = U.SubTab(q[1], q[0] == name, () => startLine(q[0]), 11); b.Tag = "view303:pick"; line.Children.Add(b); }
                Action<string, string, Action> add = (t, tag, a) => { var b = U.Button(t, a); b.Tag = "view303:" + tag; line.Children.Add(b); }; var mc = new Point(W / 2, H / 2); add("Smaller", "smaller", () => size2(1 / 1.03, mc)); add("Bigger", "bigger", () => size2(1.03, mc)); add("Save", "save", () => { SaveLay303(v.Lay); endLine(); }); if (OwnLays303().Any(x => x.Pic == name)) add("Forget mine", "forget", () => { SaveLay303(v.Lay, true); endLine(); }); add("Cancel", "cancel", endLine);
                var tip = U.T("Drag the picture until the walked lines run through its doors and streets. Scroll to size it.", 12, P.Dim); tip.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(tip); line.Visibility = grab.Visibility = Visibility.Visible; layPic(); paintOpts(); draw();
            };
            Point from = new Point(); grab.MouseLeftButtonDown += (o, e) => { from = e.GetPosition(map); grab.CaptureMouse(); e.Handled = true; }; grab.MouseMove += (o, e) => { if (!grab.IsMouseCaptured || v.Lay == null || fit == null) return; var n = e.GetPosition(map); var d = Back303(fit, n.X - from.X, n.Y - from.Y); from = n; v.Lay.X += d[0]; v.Lay.Y += d[1]; layPic(); }; grab.MouseLeftButtonUp += (o, e) => grab.ReleaseMouseCapture(); grab.MouseWheel += (o, e) => { size2(e.Delta > 0 ? 1.02 : 1 / 1.02, e.GetPosition(map)); e.Handled = true; };
            v.Lay = null; draw(); paintOpts(); s.Children.Add(opt); s.Children.Add(line); if (mom != null) s.Children.Add(mom); s.Children.Add(teams); s.Children.Add(Line206("Under the bar: who is ahead, green for your team, orange for theirs. It counts players up, and each full ult as half a player. The arrow on a hero is where they look." + (mv.Cx == null && mv.Pts.Count > 0 ? " The file doesn't say where the point is; the ring is where both teams stood while it was contested, so take it as about there." : "") + " Between two readings people move in a straight line, and there's no reading while someone is dead.", 11.5, P.Dim2, 2)); return s;
        }

        // ------------------------------------------------------------ notes on the whole team
        FrameworkElement FullTeam303(string id, You206.Game g)
        {
            var l = Team303.Notes(g.Raw, h => { var x = Get(h); return x == null ? "" : x.Role; }, HeroNameOf).Where(f => !IsWrong206(id, f)).ToList(); if (l.Count == 0) return null; bool open = matchOpen206.Contains(id + ":team"); var s = new StackPanel { Tag = "review:full:team" }; int bad = l.Count(f => !f.Good); s.Children.Add(Head206T("YOUR TEAM", bad + " to fix, " + (l.Count - bad) + " that worked · from every kill in the match")); foreach (var f in open ? l : l.Take(4)) s.Children.Add(FindingCard206(id, f));
            if (l.Count > 4) { var b = U.T(open ? "▴ show less" : "▾ show all " + l.Count, 12, P.Yellow); b.Margin = new Thickness(0, 4, 0, 0); b.Tag = "review:team:all"; b.HorizontalAlignment = HorizontalAlignment.Left; U.Click(b, () => { if (!matchOpen206.Remove(id + ":team")) matchOpen206.Add(id + ":team"); InspectGame(id, "review"); }); s.Children.Add(b); } return s;
        }

        // ------------------------------------------------------------ less work to get a replay in
        // Opens your own game in your browser, on RivalsData's page, where you are signed in. Timestream itself asks their site for nothing;
        // for the next half hour it looks in Downloads for the file you export there and takes it in by itself.
        DispatcherTimer watchDl303; DateTime watchFrom303, watchTo303; readonly HashSet<string> tookDl303 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal static string ViewerUrl303(string code) { return CodeOk303(code) ? "https://rivalsdata.com/replay-viewer/" + code : ""; }
        string CodeOf303(string id) { return CodeFor(id); }
        // the files to take: replay exports that are finished, and newer than the click
        internal static List<string> NewExports303(IEnumerable<FileInfo> files, DateTime fromUtc, DateTime nowUtc) { return files.Where(f => f.Name.StartsWith("replay", StringComparison.OrdinalIgnoreCase) && f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase) && f.LastWriteTimeUtc >= fromUtc && f.LastWriteTimeUtc <= nowUtc.AddSeconds(-2) && f.Length > 1000 && f.Length <= Replay206.MaxBytes).OrderBy(f => f.LastWriteTimeUtc).Select(f => f.FullName).ToList(); }
        void OpenViewer303(string code)
        {
            string u = ViewerUrl303(code); if (SelfTest || u == "") return; Open(u); watchFrom303 = DateTime.UtcNow.AddSeconds(-5); watchTo303 = DateTime.UtcNow.AddMinutes(30); SetStatus("Press Export there with every box ticked. Timestream takes the file in by itself."); if (watchDl303 != null) return;
            watchDl303 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; watchDl303.Tick += (o, e) =>
            {
                if (DateTime.UtcNow > watchTo303) { watchDl303.Stop(); watchDl303 = null; return; } if (replayBusy206) return; try { string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); if (!Directory.Exists(dl)) return; var fs = NewExports303(new DirectoryInfo(dl).GetFiles("replay*.json"), watchFrom303, DateTime.UtcNow).Where(f => !tookDl303.Contains(f)).ToArray(); if (fs.Length == 0) return; foreach (var f in fs) tookDl303.Add(f); ImportReplays206(fs, false); } catch (Exception ex) { HookError("exported replay", ex); }
            }; watchDl303.Start();
        }
        // ------------------------------------------------------------ after an import: the replay viewer opens on that game, ready to play
        // Waits until the new numbers are built (that redraws the page), Marvel Rivals is closed, nothing is being recorded, no dialog is open and
        // you aren't typing. It never brings the window to the front.
        string playAsk303 = "", played303 = ""; DispatcherTimer playTick303;
        // a file you gave always opens; one picked up by itself only when it is new, not when it is read again (imports\done) or already in
        internal static bool PlaysAfter303(bool drop, string file, string code) { return code != "" && (!drop || code != "dup" && !string.Equals(Path.GetFileName(Path.GetDirectoryName(file) ?? ""), "done", StringComparison.OrdinalIgnoreCase)); }
        internal static bool PlayDue303(bool building, bool game, bool recording, bool window, bool typing) { return !building && MustWait303(game, recording, window) == "" && !typing; }
        bool Playing303(string id) { return played303 == id && OnMatches206 && inspectId == id && inspectTab == "review"; }
        void AskPlay303(string id)
        {
            playAsk303 = id; if (SelfTest) return;
            if (playTick303 == null) { playTick303 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; playTick303.Tick += (o, e) => { try { PlayTick303(); } catch (Exception ex) { playAsk303 = ""; playTick303.Stop(); HookError("open the replay", ex); } }; }
            playTick303.Start();
        }
        void PlayTick303()
        {
            if (playAsk303 == "") { playTick303.Stop(); return; }
            bool building = localRebuild != null && localRebuild.IsEnabled || updater != null && !updater.HasExited;
            if (!PlayDue303(building, GameUp(), rec303 != null, OwnedWindows.Count > 0, IsActive && Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)) return;
            string id = playAsk303; playAsk303 = ""; playTick303.Stop(); PlayGame303(id);
        }
        // false = this file had no positions, so there is nothing to play; its match page is open all the same
        bool PlayGame303(string id)
        {
            var g = OwnGame206(id); if (g == null) return false; bool can = MovesOf303(g) != null; played303 = can ? id : ""; if (can) { if (id == lookId206) lookId206 = ""; views303[id] = new View303 { At = 0 }; } OpenReview206(id); if (!can) return false;
            SetStatus("Your replay is open. Press Play to watch it."); ToViewer303(); return true;
        }
        void ToViewer303() { Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { var el = FindTag206(liveInspectHost, "review:full:viewer") ?? FindTag206(liveInspectHost, "review:full:fight"); if (el != null) el.BringIntoView(new Rect(0, 0, Math.Max(1, el.ActualWidth), Math.Max(1, content.ActualHeight - 40))); })); }
        // the code in what someone typed or pasted: "Replay ID: 1059 4411 5270" works too; "" = not one
        internal static string TypedCode303(string t) { string c = new string((t ?? "").Where(ch => ch >= '0' && ch <= '9').ToArray()); return c.Length >= 9 && c.Length <= 15 ? c : ""; }
        FrameworkElement GetReplay303(string id)
        {
            string code = CodeOf303(id); var s = new StackPanel { Tag = "replay303", Margin = new Thickness(0, 10, 0, 0) }; var r = U.Wrap(); const string tip = "Opens your game in RivalsData's replay viewer in your browser. Press Export there with every box ticked; the file is picked up from your Downloads folder by itself";
            if (code != "") { var b = U.Button("Open this game to export it", () => OpenViewer303(code)); b.Tag = "replay303:open"; b.ToolTip = tip; r.Children.Add(b); s.Children.Add(r); return s; }
            var tb = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(6, 4, 6, 4), Width = 160, MaxLength = 40, FontSize = 14, Tag = "replay303:code", VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 8, 0), ToolTip = "The replay ID, 9 to 15 digits" }; var note = Line206("", 12.5, P.Orange, 4);
            var go = U.Button("Open this game to export it", () => { string c = TypedCode303(tb.Text); if (c == "") { note.Text = "A replay ID is 9 to 15 digits."; return; } if (AllCodes303().Any(k => k.Key != id && Convert.ToString(k.Value, CultureInfo.InvariantCulture) == c)) { note.Text = "That ID belongs to another of your games."; return; } if (SelfTest) return; ReplayCodes[id] = c; SaveReplays(); OpenViewer303(c); InspectGame(id, "review"); }); go.Tag = "replay303:save"; go.ToolTip = tip;
            s.Children.Add(Line206("Want the replay viewer and every fight for this game? Type its replay ID. In the game: Career > History, open the match.", 12.5, P.Dim)); r.Margin = new Thickness(0, 6, 0, 0); r.Children.Add(tb); r.Children.Add(go); s.Children.Add(r); s.Children.Add(note); return s;
        }

        void View303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); }; var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; Func<object, object> trip = o => ser.DeserializeObject(ser.Serialize(o));
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            step("3.0.3 replay viewer: positions of everyone are kept per game without names, read back, and damaged files give nothing", () =>
            {
                var r = Replay206.Read(ser.Serialize(SampleReplay206()), "me"); var f = trip(r.Moves); string txt = ser.Serialize(r.Moves); foreach (var w in new[] { "Secret", "uid", "\"me\"", "\"e1\"" }) if (txt.Contains(w)) throw new Exception("the file has " + w); var m = Moves303.Read(f, (object[])trip(r.Lobby.ToArray())); eq("everyone", m.Men.Count, 5); var me = m.Men.First(x => x.Me); eq("you", string.Join(",", m.At(me, 5)) + " " + me.HeroAt(5) + " " + me.Ours, "30,0 1036 True"); eq("looks", m.Look(me, 5), 90); eq("cart", string.Join(",", m.Goal(0, 5)), "20,0"); eq("ult", m.Ult(me, 0) > 30, true); eq("dead", m.At(me, 63) == null, true);
                var mm = new Moves303 { T = new double[] { 0, 5, 10, 15 } }; var p = new Moves303.Man { X = new[] { 0, 10, 500, double.NaN }, Y = new double[] { 0, 0, 0, 0 }, U = new double[4] }; eq("between", mm.At(p, 2.5)[0], 5); eq("a jump isn't a walk", mm.At(p, 7)[0], 10); p.F = new[] { 350.0, 10, 90, double.NaN }; eq("short way round", mm.Look(p, 2.5), 360); eq("camera", string.Join(",", new Moves303 { T = new double[] { 0, 5 }, Men = { new Moves303.Man { X = new double[] { 0, 0 }, Y = new double[2] }, new Moves303.Man { X = new double[] { 10, 10 }, Y = new double[2] } } }.Cam(2, 0, 9)), "5,0,5"); eq("no reading", double.IsNaN(mm.Look(p, 16)), true); eq("gone", mm.At(p, 16) == null, true);
                foreach (var bad in new object[] { null, "x", M206("v", 2), M206("v", 1, "t", L206(1, 2)), M206("v", 1, "t", L206(5, 4, 3, 2, 1, 0), "p", L206()) }) if (Moves303.Read(bad == null ? null : trip(bad), new object[2]) != null) throw new Exception("a bad file was taken"); var rnd = new Random(303); for (int i = 0; i < 100; i++) Moves303.Read(trip(Break206((Dictionary<string, object>)trip(r.Moves), rnd, 0.01)), (object[])trip(r.Lobby.ToArray()));
            });
            step("3.0.3 replay viewer: draws at every moment, wide and narrow, follow, heatmap, and every button", () =>
            {
                var r = Replay206.Read(ser.Serialize(SampleReplay206()), "me"); var kP = inboxMatchesTest; string dir = Path.Combine(Path.GetTempPath(), "ts-view-" + Guid.NewGuid().ToString("N")); bool kn = narrow; try
                {
                    Directory.CreateDirectory(dir); inboxMatchesTest = Path.Combine(dir, "inbox-matches.json"); SaveMoves303(r); var raw = (Dictionary<string, object>)trip(r.Parts()); raw["name"] = Replay206.Source; raw["replayId"] = r.Code; raw["hero"] = "1036"; raw["t"] = 1; raw["dur"] = r.Dur; raw["evs"] = trip(KeepEvents206(r.Events.ToArray())); var g = You206.From("vw", raw, h => "Duelist", h => h);
                    foreach (bool nw in new[] { false, true }) { narrow = nw; views303["vw"] = new View303 { Heat = true, Zoom = nw, Focus = nw ? 0 : -1 }; for (double t = 0; t <= 300; t += 37) { views303["vw"].At = t; var e = FullViewer303("vw", g); if (e == null) throw new Exception("no viewer"); e.Measure(new Size(nw ? 700 : 1200, 2000)); e.Arrange(new Rect(0, 0, nw ? 700 : 1200, 2000)); if (all(e).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("NaN"))) throw new Exception("NaN"); eq("dots", all(e).OfType<Border>().Count(x => Equals(x.Tag, "view303:dot")), 5); if (t == 0) { eq("arrows", all(e).OfType<Polygon>().Count(x => Equals(x.Tag, "view303:look") && x.Visibility == Visibility.Visible) > 0, true); eq("objective", all(e).OfType<Grid>().First(x => Equals(x.Tag, "view303:goal")).Visibility, "Visible"); } } }
                    // every control pressed for real, in a window off the screen: Play moves the clock, Pause and closing stop it
                    narrow = false; var v = views303["vw"] = new View303 { Speed = 8 }; var el = FullViewer303("vw", g); var w = new Window { Left = -32000, Top = -32000, Width = 1300, Height = 900, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Content = el }; try
                    {
                        w.Show(); w.UpdateLayout(); Action<string> press = tag => { var b = all(el).OfType<Border>().First(x => Equals(x.Tag, "view303:" + tag)); foreach (var ev in new[] { UIElement.MouseLeftButtonDownEvent, UIElement.MouseLeftButtonUpEvent }) b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ev }); };
                        Action<int> wait = ms => { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); };
                        press("play"); wait(600); double a1 = v.At; if (!(a1 > 1 && a1 < 12)) throw new Exception("play went to " + a1); press("play"); wait(200); double a2 = v.At; wait(300); eq("paused", v.At, a2); press("f30"); eq("forward", Math.Round(v.At - a2), 30); press("b30"); press("b5"); press("f5"); press("next"); press("prev"); press("death");
                        foreach (var t in new[] { "zoom", "heat", "pen", "clear", "zoom", "pen", "man", "speed" }) press(t); eq("switched off again", v.Zoom + "/" + v.Pen, "False/False"); press("act"); eq("follow the fight", v.Act, true); v.At = 20; press("zoom"); eq("one camera at a time", v.Act + "/" + v.Zoom, "False/True"); press("zoom"); eq("speed", v.Speed, 0.5); eq("heat on", v.Heat, true); eq("followed", v.Focus >= 0, true); press("play"); wait(150); w.Close(); wait(100); double a3 = v.At; wait(200); eq("closed", v.At, a3);
                    }
                    finally { w.Close(); }
                    foreach (var bad in new[] { "", "../x", "12a" }) eq("code " + bad, ViewerUrl303(bad), ""); eq("backup", BackupAllowed("data/tracks/123.json") + "|" + BackupAllowed("data/tracks/x.json") + "|" + BackupAllowed("data/tracks/../123.json"), "True|False|False"); eq("typed", TypedCode303("Replay ID: 1059 4411 5270") + "|" + TypedCode303("12") + "|" + TypedCode303(null), "105944115270||"); eq("address", ViewerUrl303("123"), "https://rivalsdata.com/replay-viewer/123");
                }
                finally { inboxMatchesTest = kP; narrow = kn; views303.Remove("vw"); moves303.Clear(); try { Directory.Delete(dir, true); } catch { } }
            });
            step("3.0.3 imported replay: its code is known everywhere, and the viewer opens on the game, ready to play", () =>
            {
                eq("opens", string.Join(",", new[] { PlaysAfter303(false, @"C:\d\replay.json", "saved"), PlaysAfter303(false, @"C:\d\replay.json", "dup"), PlaysAfter303(false, @"C:\d\replay.json", ""), PlaysAfter303(true, @"C:\imports\replay.json", "upgraded"), PlaysAfter303(true, @"C:\imports\replay.json", "dup"), PlaysAfter303(true, @"C:\imports\done\replay.json", "upgraded") }), "True,True,False,True,False,False");
                eq("waits", string.Join(",", new[] { PlayDue303(false, false, false, false, false), PlayDue303(true, false, false, false, false), PlayDue303(false, true, false, false, false), PlayDue303(false, false, true, false, false), PlayDue303(false, false, false, true, false), PlayDue303(false, false, false, false, true) }), "True,False,False,False,False,False");
                var r = Replay206.Read(ser.Serialize(SampleReplay206()), "me"); string dir = Path.Combine(Path.GetTempPath(), "ts-play-" + Guid.NewGuid().ToString("N")), kP = inboxMatchesTest, kR = replaysPathTest, kp = page, ki = inspectId, kt = inspectTab, ka = playAsk303, kd = played303; var kRep = replays; bool kn = narrow; var kO = own206; string id = "", code;
                try
                {
                    Directory.CreateDirectory(dir); inboxMatchesTest = Path.Combine(dir, "inbox-matches.json"); replaysPathTest = Path.Combine(dir, "replays.json"); replays = null; own206 = null; moves303.Clear();
                    AddReplayGame(r, new DateTime(2025, 1, 5, 21, 30, 0), "win", "Quick Play", "Arakko", out id, out code); eq("added", code, "saved"); own206 = null;
                    eq("code from the file", CodeFor(id) + " " + CodeOf303(id) + " " + J.S(AllCodes303(), id), r.Code + " " + r.Code + " " + r.Code); eq("not in the list", ReplayCodes.Count, 0); eq("unknown game", CodeFor("nothing_1"), "");
                    ReplaySaved[id] = M206("code", "105764114413"); eq("saved game first", CodeFor(id), "105764114413"); ReplayCodes[id] = "106485119301"; eq("code list first", CodeFor(id), "106485119301"); ReplaySaved.Remove(id); ReplayCodes.Remove(id);
                    AskPlay303(id); eq("asked", playAsk303, id);
                    foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; Show("home"); LookAt206(id, 200); eq("opened", PlayGame303(id), true); UpdateLayout(); eq("page", page + " " + inspectId + " " + inspectTab, "match " + id + " review");
                        var el = FindTag206(liveInspectHost, "review:full:viewer"); if (el == null) throw new Exception("no viewer on the page"); eq("at the start", views303[id].At, 0); eq("a play button", all(el).OfType<Border>().Any(x => Equals(x.Tag, "view303:play")), true); eq("known as open", Playing303(id), true);
                    }
                    File.Delete(Path.Combine(TracksDir303, r.Code + ".json")); moves303.Clear(); eq("no positions", PlayGame303(id) + " " + inspectId + " " + Playing303(id), "False " + id + " False");
                }
                finally { inboxMatchesTest = kP; replaysPathTest = kR; replays = kRep; own206 = null; moves303.Clear(); views303.Remove(id); narrow = kn; playAsk303 = ka; played303 = kd; inspectId = ki; inspectTab = kt; Show(kp); try { Directory.Delete(dir, true); } catch { } }
            });
            step("3.0.3 exported replay: only new, finished replay files are picked up", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-dl-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); try
                {
                    var now = DateTime.UtcNow; Action<string, int, int> put = (n, size, ago) => { string f = Path.Combine(dir, n); File.WriteAllText(f, new string('x', size)); File.SetLastWriteTimeUtc(f, now.AddSeconds(-ago)); }; put("replay-1.json", 2000, 10); put("replay-old.json", 2000, 900); put("replay-now.json", 2000, 0); put("replay-small.json", 5, 10); put("other.json", 2000, 10); eq("taken", string.Join(",", NewExports303(new DirectoryInfo(dir).GetFiles(), now.AddSeconds(-60), now).Select(Path.GetFileName)), "replay-1.json");
                }
                finally { Directory.Delete(dir, true); }
            });
            step("3.0.3 team notes: a lead thrown away, healer first, one enemy, untraded deaths; none for a half-watched game", () =>
            {
                var lob = L206(M206("s", 1, "me", 1, "h", L206("1036")), M206("s", 1, "me", 0, "h", L206("1047")), M206("s", 0, "me", 0, "h", L206("1048")), M206("s", 0, "me", 0, "h", L206("1050"))); var kl = new List<object>(); Action<double, int, int, int> k = (t, side, by, of) => kl.Add(L206(t, side, by, of, new[] { "1036", "1047", "1048", "1050" }[by], new[] { "1036", "1047", "1048", "1050" }[of]));
                k(10, 1, 0, 2); k(12, 1, 0, 3); k(14, -1, 2, 1); k(15, -1, 2, 0); k(16, -1, 2, 1); k(17, -1, 2, 0); foreach (double t in new[] { 60.0, 120 }) { k(t, -1, 2, 1); k(t + 10, -1, 2, 0); }
                var raw = M206("lob", lob, "kl", kl.ToArray(), "ft", L206(M206("s", 10, "e", 17, "w", 0, "us", 2, "th", 4), M206("s", 60, "e", 70, "w", 0, "us", 0, "th", 2), M206("s", 120, "e", 130, "w", 0, "us", 0, "th", 2))); Func<string, string> role = h => h == "1047" ? "Strategist" : "Duelist"; var l = Team303.Notes(raw, role, h => "H" + h); var tags = l.Select(f => f.Tag).ToList();
                foreach (var t in new[] { "LEAD THROWN AWAY", "HEALER DIES FIRST", "NOBODY TRADED YOU", "LOST IN A ROW" }) if (!tags.Contains(t)) throw new Exception("no " + t + " in " + string.Join(", ", tags)); eq("lead at", l.First(f => f.Tag == "LEAD THROWN AWAY").At, 12); raw["seen"] = M206("kills", 5, "of", 10); eq("half watched", Team303.Notes(raw, role, h => h).Count, 0); eq("half watched isn't counted", Team303.Known(raw), false);
                raw.Remove("seen"); var two = new[] { "g1", "g2" }.Select(i => new You206.Game { Id = i, Raw = raw }).ToList(); int rd; var rp = Team303.Repeats(two, role, h => h, (i, f) => i == "g2" && f.Tag == "LOST IN A ROW", out rd); eq("read", rd, 2); eq("every note has a line", tags.All(Team303.Again.ContainsKey), true); var lead = rp.FirstOrDefault(r => r.Key == "LEAD THROWN AWAY"); eq("in both games", lead == null ? 0 : lead.Games, 2); eq("marked wrong in one", rp.Any(r => r.Key == "LOST IN A ROW"), false); eq("one game is no repeat", Team303.Repeats(two.Take(1).ToList(), role, h => h, (i, f) => false, out rd).Count, 0); eq("empty", Team303.Notes(null, role, h => h).Count, 0);
            });
        }
    }
}
