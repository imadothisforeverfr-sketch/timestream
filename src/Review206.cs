// Timestream 2.0.6: FULL REVIEW, one game taken apart (user GO 2026-12-22, docs/ANALYSIS_PARITY_SPEC.md).
// Timestream's own record of a game: what happened, when, with which heroes. Nothing makes new ones any more (your collector's and replay
// files go to You206.cs); the screens below still show the ones saved in data\match-reviews.json.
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
        internal static string NameKey(string n) { return new string((n ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static string Clean(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }

        internal static int KillsInOneLife(object rec) { var d = J.A(rec, "deaths").Select(x => J.N(x, "t")).Where(x => !double.IsNaN(x)).ToList(); return J.A(rec, "kills").Select(x => J.N(x, "t")).Where(x => !double.IsNaN(x)).GroupBy(t => d.Count(x => x < t)).Select(g => g.Count()).DefaultIfEmpty(0).Max(); }
        internal static double Raw(object v) { if (v == null) return double.NaN; try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return double.NaN; } }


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
        internal string reviewsTest206; Dictionary<string, object> reviews206; DateTime reviewsAt206;
        string ReviewsPath206 { get { return Path.Combine(reviewsTest206 ?? Path.Combine(root, "data"), "match-reviews.json"); } }
        Dictionary<string, object> Fresh206(string path, ref Dictionary<string, object> cache, ref DateTime at) { DateTime w = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; if (cache == null || w != at) { cache = ReadJson(path) ?? new Dictionary<string, object>(); at = w; } return cache; }
        Dictionary<string, object> Reviews206() { return Fresh206(ReviewsPath206, ref reviews206, ref reviewsAt206); }
        internal object ReviewOf206(string id) { var r = string.IsNullOrEmpty(id) ? null : J.G(Reviews206(), id); return J.N(r, "v") == Review206.Version ? r : null; }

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
        readonly HashSet<string> reviewOpen206 = new HashSet<string>(); int reviewFight206; string reviewSide206 = "both", reviewFor206 = ""; bool reviewCtx206;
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
                s.Children.Add(Line206("No review for this game yet. Games your collector reads get one by themselves. For this one, import its replay file.", 12.5, P.Dim)); { var gr = GetReplay303(id); if (gr != null) s.Children.Add(gr); } s.Children.Add(ReplayButton206()); s.Children.Add(Line206(InboxStatus(), 12, P.Dim2, 6));
                return s;
            }
            if (reviewFor206 != id) { reviewFor206 = id; reviewFight206 = 0; reviewOpen206.Clear(); }
            foreach (var part in J.S(r, "role") == "Strategist"
                ? new Func<string, object, FrameworkElement>[] { RvScores206, RvMine206, RvShare206, RvMates206, RvHeals206, RvUlts206, RvCasts206, RvVs206, RvAbilities206, RvBlocked206, RvLane206, RvFights206, RvMatch206, RvAll206 }
                : new Func<string, object, FrameworkElement>[] { RvScores206, RvMine206, RvShare206, RvVs206, RvAbilities206, RvBlocked206, RvUlts206, RvCasts206, RvMates206, RvHeals206, RvLane206, RvFights206, RvMatch206, RvAll206 })
            { var p = part; var el = Safe("review section", () => p(id, r)); if (el != null) s.Children.Add(el); }
            var foot = U.T("Saved: your own line, and for everyone else only heroes, fight rating and place, no names. Read " + At12(J.S(r, "at")) + " from a match page, before Timestream stopped using that site. Kept on this PC.", 11.5, P.Dim2); foot.TextWrapping = TextWrapping.Wrap; foot.Margin = new Thickness(0, 14, 0, 0); s.Children.Add(foot);
            return s;
        }
        static readonly string[][] Areas206 = { new[] { "aim", "Aim" }, new[] { "priority", "TARGET PRIORITY" }, new[] { "impact", "FIGHT CONTRIBUTION" }, new[] { "ultimates", "ULTIMATES" }, new[] { "utility", "ABILITIES" }, new[] { "positioning", "POSITIONING" }, new[] { "survival", "SURVIVAL" } };
        FrameworkElement RvScores206(string id, object r)
        {
            var ar = J.G(r, "areas"); double sc = J.N(r, "score"), pl = J.N(r, "place"); if (Areas206.All(a => double.IsNaN(J.N(ar, a[0]))) && double.IsNaN(sc)) return null;
            var s = new StackPanel(); s.Children.Add(Head206T("HOW YOU PLAYED", "0 = the usual " + (HeroNameOf(J.S(r, "hero"))) + " player")); var w = U.Wrap();
            if (!double.IsNaN(sc)) w.Children.Add(Tile206("FIGHT RATING", Sg206(sc, "0.0"), Tone206(sc), double.IsNaN(pl) ? "" : "#" + pl + " of " + J.S(r, "placeOf") + " in the match"));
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
                    g.Children.Add(Cell206(Sg206(v, "0.0"), Tone206(v), 1, true, true)); g.Children.Add(Cell206(double.IsNaN(pl) ? "" : "#" + pl, P.Dim, 2)); c.Children.Add(HoverRow(g));
                }
                two.Children.Add(U.At(c, side == 1 ? 0 : 1));
            }
            s.Children.Add(two); return s;
        }
        static string AbText206(object x) { string k = J.S(x, "k"), n = J.S(x, "n"); return (k != "" ? k + "  " : "") + (n != "" ? n : "Other"); }
        FrameworkElement RvUlts206(string id, object r)
        {
            var us = J.A(r, "ults"); var ut = Review206.UltTimes(r); if (us.Length == 0 && double.IsNaN(ut.Charge)) return null;
            var s = new StackPanel(); s.Children.Add(Head206T("ULTIMATE")); var w = U.Wrap();
            w.Children.Add(Tile206("TIME TO CHARGE", Dur206(ut.Charge), P.Text));
            w.Children.Add(Tile206("HELD WHEN READY", double.IsNaN(ut.Held) ? "—" : Num(ut.Held, "0") + " s", P.Text));
            w.Children.Add(Tile206("PAID OFF", us.Count(x => J.N(x, "no") != 1) + " of " + us.Length, P.Text)); w.Children.Add(Tile206("DIED WITH IT READY", ut.DiedReady.ToString(), ut.DiedReady > 0 ? (Brush)P.Orange : P.Text)); s.Children.Add(w); if (us.Length == 0) return s;
            bool heals = us.Any(x => J.N(x, "heal") > 0 || J.N(x, "ah") > 0); Func<Grid> cols = () => heals ? U.Cols(-60, 1, 1, 1, 1, 1, 1) : U.Cols(-60, 1, 1, 1, 1, 1); var h = cols(); int i = 0; foreach (var t in heals ? new[] { "TIME", "TEAM KILLS", "DAMAGE", "HEALING", "ALLIES HEALED", "ALLIES SAVED", "FIGHT" } : new[] { "TIME", "YOUR KILLS", "TEAM KILLS", "DAMAGE", "ENEMIES HIT", "FIGHT" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var x in us) { var g = cols(); double wn = J.N(x, "w"); g.Children.Add(Cell206(Clk206(J.N(x, "t")), P.Text, 0, false)); int ci = 1; foreach (var q in heals ? new[] { "tk", "d", "heal", "ah", "sv" } : new[] { "k", "tk", "d", "hit" }) g.Children.Add(Cell206(Num(J.N(x, q), "#,0"), P.Text, ci++)); g.Children.Add(Cell206(double.IsNaN(wn) ? "—" : wn == 1 ? "Won" : "Lost", double.IsNaN(wn) ? (Brush)P.Dim : wn == 1 ? P.Green : P.Red, ci)); s.Children.Add(HoverRow(g)); }
            return s;
        }
        FrameworkElement RvCasts206(string id, object r)
        {
            double sec = J.N(r, "secs"); var ab = J.A(r, "ab").Where(x => J.N(x, "u") > 0 && J.S(x, "n") != "").ToList(); if (ab.Count == 0 || !(sec > 0)) return null;
            var s = new StackPanel(); s.Children.Add(Head206T("CASTS AND HITS", "every 10 minutes"));
            Func<Grid> cols = () => U.Cols(1.5, 1, 1, 1); var h = cols(); h.Children.Add(CellH206("ABILITY", 0, false)); h.Children.Add(CellH206("USES", 1)); h.Children.Add(CellH206("HITS", 2)); h.Children.Add(CellH206("HIT RATE", 3)); s.Children.Add(HoverRow(h));
            var main = ab.Where(x => J.S(x, "k") == "LMB").OrderByDescending(x => J.N(x, "u")).FirstOrDefault();   // hits on teammates count too for a healer: the game's own accuracy has them
            foreach (var x in ab.OrderByDescending(x => J.N(x, "u")))
            {
                double u = J.N(x, "u"), hi = J.N(x, "h"), acc = J.N(J.G(r, "me"), "acc"); bool sw = J.S(x, "kind") == "swings" || ReferenceEquals(x, main); double rate = sw && !double.IsNaN(acc) ? acc : hi / u;
                var g = cols(); g.Children.Add(Cell206(AbText206(x), P.Text, 0, false)); g.Children.Add(Cell206(Num(Per10(u, sec), "0.0"), P.Text, 1)); g.Children.Add(Cell206(Num(Per10(hi, sec), "0.0"), P.Text, 2));
                g.Children.Add(Cell206(double.IsNaN(rate) ? "—" : Num(rate * 100, "0") + "%", P.Text, 3)); s.Children.Add(HoverRow(g));
            }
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
        // a made-up 2 v 2 with every section filled; you are Spider-Man
        static Dictionary<string, object> Sample206() { return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(SampleRec206); }
        const string SampleRec206 = @"{""v"":1,""src"":""match page"",""hero"":""1036"",""role"":""Duelist"",""job"":""Dive"",""out"":""win"",""sc"":[2,0],""end"":310,""secs"":300,""me"":{""k"":3,""d"":1,""a"":1,""fh"":2,""dmg"":2000,""tk"":900,""heal"":0,""hr"":500,""acc"":0.5,""sw"":10,""hit"":5,""hk"":null,""solo"":null,""packs"":1},""share"":[{""k"":""assists"",""p"":0.5,""v"":1,""n"":1,""tie"":true,""lo"":false,""of"":2},{""k"":""finalHits"",""p"":0.5,""v"":2,""n"":1,""tie"":true,""lo"":false,""of"":2},{""k"":""damage"",""p"":0.6667,""v"":2000,""n"":1,""tie"":false,""lo"":false,""of"":2},{""k"":""damageTaken"",""p"":0.5,""v"":900,""n"":1,""tie"":true,""lo"":false,""of"":2},{""k"":""deaths"",""p"":1,""v"":1,""n"":1,""tie"":false,""lo"":false,""of"":2}],""place"":3,""placeOf"":4,""areas"":{""aim"":7.3,""survival"":-2},""score"":-0.5,""rounds"":[{""s"":10,""e"":150,""w"":1,""map"":""Test Map""},{""s"":170,""e"":305,""w"":1,""map"":""Test Map""}],""deaths"":[{""t"":80,""b"":90,""h"":""1057"",""c"":""stayed"",""bad"":1}],""fights"":[{""n"":1,""r"":0,""s"":55,""e"":82,""w"":1,""k"":[2,1],""d"":[1500,700],""hb"":[0.9,0.2],""u"":[1,0],""un"":[0,0],""st"":[""Dive"",""Brawl""],""kl"":[{""t"":65,""k"":""1036"",""v"":""1061"",""s"":1,""me"":1,""ab"":""Spectacular Spin""},{""t"":66,""k"":""1048"",""v"":""1047"",""s"":1,""me"":0,""ab"":""""},{""t"":80,""k"":""1057"",""v"":""1036"",""s"":0,""me"":-1,""ab"":""Dual Desert Eagles""}],""al"":[[55,65,2,2],[65,82,2,1]]},{""n"":2,""r"":1,""s"":200,""e"":210,""w"":null,""k"":[0,0],""d"":null,""hb"":null,""u"":null,""un"":null,""st"":["""",""""],""kl"":[],""al"":[]}],""finds"":[{""t"":64,""r"":""ult.swung"",""g"":1,""f"":0,""s"":1,""h"":""1036"",""me"":1},{""t"":56,""r"":""team.tempo"",""g"":0,""f"":0,""s"":1},{""t"":57,""r"":""brand.newKind"",""g"":-1,""f"":0,""s"":0,""h"":""1047""},{""t"":80,""r"":""player.threat"",""g"":0,""f"":-1,""s"":1,""h"":""1036"",""me"":1,""o"":[""1057""]}],""kills"":[{""t"":65,""h"":""1061"",""ab"":""Spectacular Spin""}],""ults"":[{""t"":64,""k"":1,""tk"":2,""d"":600,""heal"":0,""sv"":0,""hit"":2,""ah"":null,""no"":0,""f"":0,""w"":1}],""charge"":[[0,0],[12,0],[60,100],[64,100],[64,0],[70,0],[200,50],[230,100],[300,100]],""ab"":[{""n"":""Web-Cluster"",""k"":""RMB"",""id"":""103621"",""u"":50,""h"":20,""kind"":""shots"",""d"":600},{""n"":""Web-Swing"",""k"":""Shift"",""id"":""103641"",""u"":30,""kind"":""casts""},{""n"":""Spectacular Spin"",""k"":""Q"",""id"":""103651"",""d"":600,""fh"":1}],""vs"":[{""h"":""1057"",""d"":800,""t"":250,""k"":1,""x"":1,""da"":[[""Web-Cluster"",""RMB"",600],[""Spectacular Spin"",""Q"",200]],""ta"":[[""Dual Desert Eagles"",""LMB"",250]]},{""h"":""1047"",""d"":400,""t"":0,""k"":0,""x"":0,""da"":[[""Spectacular Spin"",""Q"",400]],""ta"":[]}],""mates"":[{""h"":""1048"",""g"":800,""r"":350,""ga"":[[""Web-Swing"",""Shift"",500],[""Spectacular Spin"",""Q"",300]],""ra"":[["""","""",350]]}],""self"":150,""hab"":[[""Web-Swing"",""Shift"",650],[""Spectacular Spin"",""Q"",300]],""blk"":[[""Spectacular Spin"",""Q"",1200],["""","""",40]],""boost"":[[""Web-Swing"",12,1]],""all"":[{""s"":1,""h"":""1048"",""hs"":[[""1048"",300]],""i"":-1.5,""p"":4,""me"":0},{""s"":1,""h"":""1036"",""hs"":[[""1036"",300]],""i"":-0.5,""p"":3,""me"":1},{""s"":0,""h"":""1057"",""hs"":[[""1057"",200],[""1061"",60]],""i"":0.5,""p"":2,""me"":0},{""s"":0,""h"":""1047"",""hs"":[[""1047"",300]],""i"":1.5,""p"":1,""me"":0}]}";
        // damages one random spot in a copy of the data: gone, null, text, an empty or huge value
        static object Break206(object v, Random rnd, double p)
        {
            if (rnd.NextDouble() < p) switch (rnd.Next(8)) { case 0: return null; case 1: return "???"; case 2: return -1; case 3: return 1e300; case 4: return new object[0]; case 5: return new Dictionary<string, object>(); case 6: return true; default: return new object[] { null, "x", 3 }; }
            var d = v as Dictionary<string, object>; if (d != null) { var o = new Dictionary<string, object>(); foreach (var k in d) if (rnd.NextDouble() >= p) o[k.Key] = Break206(k.Value, rnd, p); return o; }
            var a = v as object[]; return a != null ? a.Select(x => Break206(x, rnd, p)).ToArray() : v;
        }
        void Review206SelfTests(Action<string, Action> step)
        {
            const string U1 = "1234567890"; var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            step("2.0.6 full review: what is worked out from a saved record", () =>
            {
                var r = Sample206();
                Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
                if (Review206.Say(M206("r", "support.peeled", "s", 0, "h", "1057", "o", L206("1047", "1036")), HeroNameOf)[0] != "Enemy " + HeroNameOf("1057") + " helped " + HeroNameOf("1047") + " against " + HeroNameOf("1036")) throw new Exception("helped wording");
                var lt = new LocalTimelineRecord { Review = r }; AddReview206(lt); AddReview206(lt); eq("timeline events", string.Join(",", lt.Events.OrderBy(e => e.At).Select(e => EvKind(e) + "@" + e.At)), "ultready@60,ult@64,death@80,round@170,ultready@230");
                var ut = Review206.UltTimes(r); eq("held", ut.Held, 4); eq("charge", ut.Charge, ((60 - 10) + (150 - 70 - 10) + (230 - 170)) / 2.0); eq("died ready", ut.DiedReady, 0); eq("longest life", Review206.LongestLife(r), 135);
                eq("kills in one life", Review206.KillsInOneLife(r), 1);
                if (Review206.Say(M206("r", "fight.ledger", "s", 1, "g", -1), HeroNameOf)[0] != "Your team spent ults and lost the fight") throw new Exception("lost fight wording");
                foreach (var w in Review206.Rules.Keys) { var x = Review206.Say(M206("r", w, "s", 1, "h", "1036", "o", L206("1048"), "c", "alone"), HeroNameOf); if (x[0].Contains("{") || x[1] == null) throw new Exception("words for " + w); }
                if (Review206.Say(M206("r", "player.threat", "s", 1, "h", "1036", "me", 1, "o", L206("1048")), HeroNameOf)[0] != HeroNameOf("1048") + " kept killing you") throw new Exception("threat wording");
                if (Review206.Say(M206("r", "brand.newKind", "s", 0), HeroNameOf)[0] != "The enemy: new kind") throw new Exception("unknown kind: " + Review206.Say(M206("r", "brand.newKind", "s", 0), HeroNameOf)[0]);
                var ev = Review206.Events(r); var rd = FightEngine206.Build(ev, "Duelist", 300, null); if (rd.Fights.Count != 1 || rd.Fights[0].Won != true || !rd.Findings.Any(x => x.Tag == "ULT PAID OFF" && x.Text.Contains("2 kills"))) throw new Exception("fight engine doesn't use the review");
                var lost = FightEngine206.Build(new[] { new FightEvent206 { At = 50, Type = "ult", Paid = 1, Team = 1 }, new FightEvent206 { At = 60, Type = "kill" } }, "Duelist", 300, null); if (lost.Findings.Any(x => x.Tag == "ULT, NO KILL")) throw new Exception("an ult that got a team kill was called wasted");
            });
            step("2.0.6 full review: a saved one shows every section", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-review-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); object keepUid = J.G(cfg, "player_id"); var keepI = inspectId; var keepT = inspectTab; 
                try
                {
                    reviewsTest206 = dir; reviews206 = null; cfg["player_id"] = U1; string id = "123_456_789"; if (ReviewOf206(id) != null) throw new Exception("a review out of nothing");
                    File.WriteAllText(ReviewsPath206, ser.Serialize(M206(id, Sample206()))); if (ReviewOf206(id) == null) throw new Exception("a saved review isn't read");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    reviewFor206 = id; reviewOpen206.Add("vs:1057"); var tab = ReviewTab206(id); var tx = all(tab).OfType<TextBlock>().Select(x => x.Text).ToList();
                    foreach (var need in new[] { "HOW YOU PLAYED", "ABOUT YOU", "YOUR SHARE OF YOUR TEAM", "WHO YOU FOUGHT", "THEY USED", "DAMAGE BY ABILITY", "ULTIMATE", "CASTS AND HITS", "KILLS AND DEATHS", "FIGHTS", "THE WHOLE MATCH", "HEALING WITH YOUR TEAM", "HEALING BY ABILITY", "DAMAGE BLOCKED", "PLAYERS ALIVE, YOU V THEM", "EVERYONE'S FIGHT RATING" }) if (!tx.Contains(need, StringComparer.OrdinalIgnoreCase)) throw new Exception("section missing: " + need);
                    if (!tx.Contains("100.0") || !tx.Contains("40%")) throw new Exception("casts are wrong"); if (tx.Any(t => t.Contains("NaN") || t.Contains("Secret") || t.Contains("SOURCE"))) throw new Exception("NaN or a name on screen");
                    tab.Measure(new Size(900, 1e5)); tab.Arrange(new Rect(0, 0, 900, tab.DesiredSize.Height)); tab.UpdateLayout();
                    if (all(ReviewTab206("no_such_game")).OfType<TextBlock>().Any(t => t.Text == "FIGHTS")) throw new Exception("a review for a game without one");
                }
                finally { reviewsTest206 = null; reviews206 = null; reviewFor206 = ""; reviewOpen206.Clear(); inspectId = keepI; inspectTab = keepT; heads206.Clear(); if (keepUid == null) cfg.Remove("player_id"); else cfg["player_id"] = keepUid; try { Directory.Delete(dir, true); } catch { } }
            });
            step("2.0.6 full review: 220 damaged records never crash it or show NaN", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "ts-review-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); var rnd = new Random(206); int made = 0; var keepC = reviewCtx206;
                try
                {
                    reviewsTest206 = dir; reviewCtx206 = true; Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    for (int i = 0; i < 220; i++)
                    {
                        // a saved file someone damaged by hand goes through the same screens
                        var r = Break206(Sample206(), rnd, i % 3 == 0 ? 0.002 : i % 3 == 1 ? 0.01 : 0.04) as Dictionary<string, object>; if (r == null) continue; r["v"] = Review206.Version; made++;
                        reviews206 = new Dictionary<string, object> { { "g", ser.DeserializeObject(ser.Serialize(r)) } }; reviewsAt206 = DateTime.MinValue; reviewFor206 = "";
                        try { var t = ReviewTab206("g"); t.Measure(new Size(860, 1e5)); t.Arrange(new Rect(0, 0, 860, t.DesiredSize.Height)); t.UpdateLayout(); foreach (var tb in all(t).OfType<TextBlock>()) if (tb.Text.Contains("NaN") || tb.Text.Contains("∞")) throw new Exception("shows " + tb.Text); FightEngine206.Build(Review206.Events(J.G(reviews206, "g")), "Duelist", 300, HeroNameOf); } catch (Exception ex) { throw new Exception("screen " + i + ": " + ex); }
                    }
                    if (made < 100) throw new Exception("only " + made + " usable matches: the test isn't testing");
                }
                finally { reviewsTest206 = null; reviews206 = null; reviewFor206 = ""; reviewCtx206 = keepC; heads206.Clear(); try { Directory.Delete(dir, true); } catch { } }
            });
        }
    }
}
