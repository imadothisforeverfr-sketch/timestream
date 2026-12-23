// Timestream 2.0.6 (user GO 2026-12-22, docs/ANALYSIS_PARITY_SPEC.md): analysis in our own code.
// 1. Rank under demotion protection: points just below a division keep the division the game shows.
// 2. Fight engine: your kills, deaths and ults (collector file or your own markers) become fights and findings with a time and a reason.
// 3. A one-line headline on every game in MATCH, WRONG on every finding, your share of your team, your usual next to the lobby.
// 4. Ability trainer on GUIDE.
// Your own data only: heroes by id, never another player's name or id.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public class FightEvent206 { public double At, End = double.NaN; public string Type = "", Hero = ""; public bool Win; public int Paid = -1; public double Team = double.NaN; public bool Even; public double Near = double.NaN, For = double.NaN, Against = double.NaN, Open = double.NaN, Us = double.NaN, Them = double.NaN, Life = double.NaN; }   // Type: kill / death / ult / ready / fight
    public class Fight206
    {
        public int N; public double Start, End; public bool? Won;   // Won only when the source says who won
        public int Kills, Deaths, Ults; public bool Timed; public double For = double.NaN, Against = double.NaN, Open = double.NaN;   // from a replay file, which sees both teams: team kills, and Open 1 = you got the fight's first kill, -1 = first on your team to die, 0 = neither
        public string First = "";   // First: "kill" / "death"
    }
    public class Read206
    {
        public List<Fight206> Fights = new List<Fight206>();
        public List<CoachFinding> Findings = new List<CoachFinding>();
        public double LongestLife = double.NaN; public int BestLife;
    }

    // Fixed rules, no model, no network: the same events always give the same read. A rule whose events are missing is skipped.
    public static class FightEngine206
    {
        public const double Gap = 20, UltWin = 8, Trade = 5, Stagger = 25, Held = 45, Far = 20, Down = 2;
        static CoachFinding F(string tag, double w, double at, bool good, string text, string next) { return new CoachFinding { Tag = tag, Weight = w, At = at, Good = good, Text = text, Next = next }; }
        static string C(double s) { return CoachsRead.Clock(s); }

        public static List<Fight206> Group(List<FightEvent206> ev)
        {
            var o = new List<Fight206>();
            var kd = ev.Where(e => e.Type == "kill" || e.Type == "death").OrderBy(e => e.At).ToList();
            foreach (var w in ev.Where(e => e.Type == "fight" && !double.IsNaN(e.End)).OrderBy(e => e.At)) o.Add(new Fight206 { Start = w.At, End = w.End, Won = w.Even ? (bool?)null : w.Win, Timed = true, For = w.For, Against = w.Against, Open = w.Open });
            Fight206 cur = null;
            foreach (var e in kd)
            {
                if (o.Any(f => f.Timed && e.At >= f.Start - 1 && e.At <= f.End + 1)) { cur = null; continue; }   // inside a fight the source timed itself
                if (cur == null || e.At - cur.End > Gap) { cur = new Fight206 { Start = e.At, End = e.At }; o.Add(cur); }
                cur.End = e.At;
            }
            o = o.OrderBy(f => f.Start).ToList();
            for (int i = 0; i < o.Count; i++)
            {
                var f = o[i]; f.N = i + 1;
                var mine = kd.Where(e => e.At >= f.Start - 1 && e.At <= f.End + 1).ToList();
                f.Kills = mine.Count(e => e.Type == "kill"); f.Deaths = mine.Count(e => e.Type == "death"); f.First = mine.Count > 0 ? mine[0].Type : "";
                f.Ults = ev.Count(e => e.Type == "ult" && e.At >= f.Start - UltWin && e.At <= f.End + 1);
            }
            return o;
        }

        public static Read206 Build(IEnumerable<FightEvent206> events, string role, double dur, Func<string, string> heroName)
        {
            var r = new Read206(); var ev = (events ?? new FightEvent206[0]).Where(e => e != null && e.At >= 0).OrderBy(e => e.At).ToList();
            var kills = ev.Where(e => e.Type == "kill").ToList(); var deaths = ev.Where(e => e.Type == "death").ToList();
            r.Fights = Group(ev);
            var fd = r.Findings;

            // openings: only fights whose winner is known say what the opening was worth
            foreach (var f in r.Fights)
            {
                if (!double.IsNaN(f.Open))   // a replay file: who really was first is known
                {
                    if (f.Won == false && f.Open == -1) fd.Add(F("FIRST TO DIE", 1.5, deaths.Where(e => e.At >= f.Start - 1).Select(e => e.At).DefaultIfEmpty(f.Start).First(), false, "You were the first on your team to die in fight " + f.N + ", and it was lost.", "Next game: let your tank or a teammate take the first contact, then go in."));
                    else if (f.Won == true && f.Open == 1) fd.Add(F("OPENING KILL", 1.2, kills.Where(e => e.At >= f.Start - 1).Select(e => e.At).DefaultIfEmpty(f.Start).First(), true, "You got the first kill of fight " + f.N + ", and it was won.", "Next game: look for the same opening again."));
                }
                else if (f.Won == false && f.First == "death")
                    fd.Add(F("FIRST TO DIE", 1.5, deaths.First(e => e.At >= f.Start - 1).At, false, "You died before getting a kill in fight " + f.N + ", and it was lost.", "Next game: let your tank or a teammate take the first contact, then go in."));
                else if (f.Won == true && f.First == "kill")
                    fd.Add(F("OPENING KILL", 1.2, kills.First(e => e.At >= f.Start - 1).At, true, "Your kill came first in fight " + f.N + ", and it was won.", "Next game: look for the same opening again."));
            }
            // ults: what each one got, held too long, died with it ready
            double ready = double.NaN;
            foreach (var e in ev)
            {
                if (e.Type == "ready") { if (double.IsNaN(ready)) ready = e.At; }
                else if (e.Type == "ult")
                {
                    int got = kills.Count(k => k.At > e.At && k.At <= e.At + UltWin);
                    var f = r.Fights.FirstOrDefault(x => e.At >= x.Start - UltWin && e.At <= x.End + 1);
                    bool lostF = f != null && f.Won == false, wonF = f != null && f.Won == true;
                    if (e.Paid == 1)   // the source counts the whole team's kills in the ult, not only yours
                        fd.Add(F("ULT PAID OFF", 1.2 + 0.2 * (e.Team > 0 ? Math.Min(5, e.Team) : 0), e.At, true, (e.Team > 0 ? "Your team got " + e.Team.ToString("0", CultureInfo.InvariantCulture) + (e.Team == 1 ? " kill" : " kills") + (double.IsNaN(f == null ? double.NaN : f.For) ? " out of your ult" : " during your ult") : "Your ult helped the team") + (wonF ? ", and the fight was won." : "."), "Next game: keep using it at that point in a fight."));
                    else if (e.Paid == 0) { if (!wonF) fd.Add(F("ULT, NO KILL", 1.3, e.At, false, "Your ult got no kill for you or your team" + (lostF ? ", and the fight was lost." : "."), "Next game: wait until an enemy is low or a teammate has started the fight.")); }
                    else if (got >= 2 || (got == 1 && f != null && f.Won == true))
                        fd.Add(F("ULT PAID OFF", 1.2 + 0.2 * got, e.At, true, "Your ult got " + got + (got == 1 ? " kill" : " kills") + (f != null && f.Won == true ? " and the fight was won." : "."), "Next game: keep using it at that point in a fight."));
                    else if (got == 0 && kills.Count > 0 && role != "Strategist" && !(f != null && f.Won == true))   // a healer's ult saves people, which the kill feed can't show
                        fd.Add(F("ULT, NO KILL", 1.3, e.At, false, "Your ult got no kill in the next " + UltWin + " s" + (f != null && f.Won == false ? ", and the fight was lost." : "."), "Next game: wait until an enemy is low or a teammate has started the fight."));
                    if (!double.IsNaN(ready) && e.At - ready > Held)
                        fd.Add(F("ULT HELD", 1.0 + Math.Min(1, (e.At - ready) / 180), ready, false, "Ult ready at " + C(ready) + ", used at " + C(e.At) + ": held " + Math.Round(e.At - ready) + " s.", "Next game: plan it for the next fight as soon as it's ready."));
                    ready = double.NaN;
                }
                else if (e.Type == "death" && !double.IsNaN(ready) && e.At - ready > 3)
                    fd.Add(F("DIED WITH ULT", 1.45, e.At, false, "You died with your ult ready (since " + C(ready) + ").", "Next game: with ult up, use it before you're low, or back off."));
            }
            // back-to-back deaths, and deaths that were traded
            for (int i = 1; i < deaths.Count; i++)
                if (deaths[i].At - deaths[i - 1].At <= Stagger)
                    fd.Add(F("BACK-TO-BACK DEATHS", 1.4, deaths[i].At, false, "You died again " + Math.Round(deaths[i].At - deaths[i - 1].At) + " s after your last death.", "Next game: after a respawn, wait for a teammate before going back in."));
            int traded = deaths.Count(d => kills.Any(k => Math.Abs(k.At - d.At) <= Trade));
            if (deaths.Count >= 4 && kills.Count > 0 && traded * 4 <= deaths.Count)
                fd.Add(F("DEATHS FOR NOTHING", 1.1, double.NaN, false, (deaths.Count - traded) + " of your " + deaths.Count + " deaths had no kill of yours within " + Trade + " s.", "Next game: if you can't finish the target, leave before your last escape is gone."));
            // far from help: only a replay file knows where your team was
            int alone = deaths.Count(d => d.Near >= Far);
            if (alone >= 2 && alone * 2 >= deaths.Count)
                fd.Add(F("DIED ALONE", 1.15, deaths.First(d => d.Near >= Far).At, false, alone + " of your " + deaths.Count + " deaths were " + Far + " m or more from your nearest teammate.", "Next game: fight where a teammate can reach you, or leave as soon as you're seen."));
            // the fight was gone already: only a replay file knows how many were still up
            var late = deaths.Where(d => d.Them - d.Us >= Down).ToList();
            if (late.Count >= 2 && late.Count * 2 >= deaths.Count)
                fd.Add(F("STAYED TOO LONG", 1.55, late[0].At, false, late.Count + " of your " + deaths.Count + " deaths came with your team already " + Down + " or more players down.", "Next game: when you're two down, leave and come back with everyone."));
            var lateUlt = ev.Where(e => e.Type == "ult" && e.Them - e.Us >= Down && !r.Fights.Any(f => f.Won == true && e.At >= f.Start - UltWin && e.At <= f.End + 1)).ToList();
            foreach (var u in lateUlt) fd.Add(F("ULT TOO LATE", 1.35, u.At, false, "You used your ult with " + u.Us + " of yours up against " + u.Them + ", and the fight wasn't won.", "Next game: use it while the numbers are even, or keep it for the next fight."));
            // one enemy hero behind most of your deaths
            var nem = deaths.Where(d => d.Hero != "").GroupBy(d => d.Hero).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
            if (nem != null && nem.Count() >= 3 && nem.Count() * 5 >= deaths.Count * 2)
            {
                string n = heroName != null ? heroName(nem.Key) : nem.Key;
                fd.Add(F("SAME KILLER", 1.6, nem.First().At, false, n + " got you " + nem.Count() + " times out of " + deaths.Count + " deaths.", "Next game: check Counter pick for " + n + ", and know where they are before you go in."));
            }
            // lives: the longest one, and the most kills in one
            double from = 0; var cuts = deaths.Select(d => d.At).ToList(); if (!double.IsNaN(dur) && dur > 0 && (cuts.Count == 0 || dur > cuts[cuts.Count - 1])) cuts.Add(dur);
            double bestAt = double.NaN;
            foreach (var c in cuts)
            {
                if (double.IsNaN(r.LongestLife) || c - from > r.LongestLife) r.LongestLife = c - from;
                var inLife = kills.Where(k => k.At >= from && k.At <= c).ToList(); if (inLife.Count > r.BestLife) { r.BestLife = inLife.Count; bestAt = inLife[0].At; }
                from = c;
            }
            if (deaths.Count > 0 && r.BestLife >= 4) fd.Add(F("KILL RUN", 1.0 + r.BestLife / 10.0, bestAt, true, r.BestLife + " kills in one life.", "Next game: play the next life the way you played this one."));
            r.Findings = fd.OrderByDescending(x => x.Weight).ThenBy(x => double.IsNaN(x.At) ? double.MaxValue : x.At).ThenBy(x => x.Tag, StringComparer.Ordinal).ToList();
            return r;
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ 1. rank: the game keeps your division while protection holds
        // Points one division under the label = demotion protection (3876 points, label Platinum III). Any other mismatch is an old label: points win.
        internal static bool RankProtected206(double score, string label)
        {
            int lv = RankLevel(label ?? ""); if (lv < 2 || double.IsNaN(score) || score < 3000) return false;
            return (int)Math.Floor((score - 3000) / 100) + 1 == lv - 1;
        }

        // ------------------------------------------------------------ 2. events for the fight engine
        // the collector's own events, kept small: a = second, t = type, h = enemy hero id, e / w = fight end / won. No names, no positions.
        internal static object[] KeepEvents206(object[] events)
        {
            var o = new List<object>();
            foreach (var x in events ?? new object[0])
            {
                var e = x as Dictionary<string, object>; double at; if (e == null || !e.ContainsKey("at") || !ExternalIngestSource.Num(e["at"], out at) || at < 0 || o.Count >= 400) continue;
                string ty = ExternalIngestSource.Str(e, "type"); var d = e.ContainsKey("data") ? e["data"] as Dictionary<string, object> : null;
                var k = new Dictionary<string, object> { { "a", Math.Round(at, 1) } };
                if (ty == "kill" || ty == "death")
                {
                    k["t"] = ty; string h = ExternalIngestSource.Str(d, ty == "kill" ? "victimHeroId" : "killerHeroId");
                    if (h.Length >= 4 && h.Substring(0, 4).All(char.IsDigit)) k["h"] = h.Substring(0, 4);
                    object nm; double nd; if (ty == "death" && d != null && d.TryGetValue("nearestM", out nm) && ExternalIngestSource.Num(nm, out nd) && nd >= 0) k["n"] = Math.Round(nd); foreach (var q in new[] { new[] { "us", "u" }, new[] { "them", "v" }, new[] { "life", "l" } }) { object v; double n; if (ty == "death" && d != null && d.TryGetValue(q[0], out v) && ExternalIngestSource.Num(v, out n) && n >= 0) k[q[1]] = n; }   // replay file: metres to your nearest teammate
                }
                else if (ty == "ult") { string st = ExternalIngestSource.Str(d, "state"); if (st != "used" && st != "ready") continue; k["t"] = st == "used" ? "ult" : "ready"; object tm; double tn; if (st == "used" && d.TryGetValue("team", out tm) && ExternalIngestSource.Num(tm, out tn) && tn >= 0) k["tk"] = tn; if (st == "used") foreach (var q in new[] { new[] { "us", "u" }, new[] { "them", "v" } }) { object v; double n; if (d.TryGetValue(q[0], out v) && ExternalIngestSource.Num(v, out n) && n >= 0) k[q[1]] = n; } }
                else if (ty == "fight")
                {
                    object ev; double end; string res = ExternalIngestSource.Str(d, "result");
                    if (d == null || !d.TryGetValue("end", out ev) || !ExternalIngestSource.Num(ev, out end) || end < at || (res != "win" && res != "loss" && res != "even")) continue;
                    k["t"] = "fight"; k["e"] = Math.Round(end, 1); k["w"] = res == "win" ? 1 : res == "loss" ? 0 : -1;
                    foreach (var q in new[] { new[] { "us", "f" }, new[] { "them", "g" }, new[] { "open", "o" } }) { object v; double n; if (d.TryGetValue(q[0], out v) && ExternalIngestSource.Num(v, out n)) k[q[1]] = n; }
                }
                else continue;
                o.Add(k);
            }
            return o.Count > 0 ? o.ToArray() : null;
        }
        // one saved event ("evs" in data\inbox-matches.json) back into the engine's shape
        internal static FightEvent206 SavedEvent206(object x, string role)
        {
            double tk = J.N(x, "tk"); return new FightEvent206 { At = J.N(x, "a"), Type = J.S(x, "t"), Hero = J.S(x, "h"), End = J.N(x, "e"), Win = J.N(x, "w") == 1, Even = J.N(x, "w") == -1, Near = J.N(x, "n"), For = J.N(x, "f"), Against = J.N(x, "g"), Open = J.N(x, "o"), Us = J.N(x, "u"), Them = J.N(x, "v"), Life = J.N(x, "l"), Team = tk, Paid = double.IsNaN(tk) || tk == 0 && role == "Strategist" ? -1 : tk > 0 ? 1 : 0 };
        }
        internal static List<FightEvent206> EventsOf206(LocalTimelineRecord rec)
        {
            var o = new List<FightEvent206>(); if (rec == null) return o;
            if (rec.Review != null) { o = Review206.Events(rec.Review); if (o.Count > 0) return o; }
            foreach (var x in J.A(rec.Inbox, "evs")) o.Add(SavedEvent206(x, rec.Role));
            if (o.Count > 0) return o;
            foreach (var e in rec.Events.Where(e => e.At >= 0))   // no collector file: your own markers
            {
                if (e.Type == "kill" || e.Type == "death") o.Add(new FightEvent206 { At = e.At, Type = e.Type });
                else if (e.Type == "ult") o.Add(new FightEvent206 { At = e.At, Type = e.Data.StartsWith("ready") ? "ready" : "ult" });
            }
            return o;
        }
        internal Read206 FightRead206(LocalTimelineRecord rec)
        {
            var r = FightEngine206.Build(EventsOf206(rec), rec != null ? rec.Role : "", rec != null ? rec.DurationSec : double.NaN, HeroNameOf);
            if (rec != null && rec.Review != null) { double l = Review206.LongestLife(rec.Review); if (!double.IsNaN(l)) r.LongestLife = Math.Round(l); }   // it knows when rounds and respawns were
            return r;
        }

        // ------------------------------------------------------------ 3a. WRONG: hides a finding in that game; three of a kind stop it leading a game
        internal string feedbackTest206; Dictionary<string, object> feedback206;
        string FeedbackPath206 { get { return feedbackTest206 ?? Path.Combine(root, "data", "read-feedback.json"); } }
        Dictionary<string, object> Feedback206() { if (feedback206 == null) feedback206 = ReadJson(FeedbackPath206) ?? new Dictionary<string, object>(); return feedback206; }
        internal static string FindKey206(CoachFinding f) { return f.Tag + (double.IsNaN(f.At) ? "" : "@" + Math.Round(f.At).ToString("0", CultureInfo.InvariantCulture)); }
        internal bool IsWrong206(string id, CoachFinding f) { return J.A(Feedback206(), id ?? "").Any(x => Equals(x, FindKey206(f))); }
        internal int WrongCount206(string tag) { return Feedback206().Values.OfType<object[]>().Sum(a => a.OfType<string>().Count(x => x == tag || x.StartsWith(tag + "@", StringComparison.Ordinal))); }
        internal void MarkWrong206(string id, CoachFinding f)
        {
            if (string.IsNullOrEmpty(id) || IsWrong206(id, f)) return;
            var all = Feedback206(); all[id] = J.A(all, id).Concat(new object[] { FindKey206(f) }).ToArray(); heads206.Clear();
            if (SelfTest && feedbackTest206 == null) return;
            try { WriteJsonFile(FeedbackPath206, all, badFiles.Contains(FeedbackPath206), true); } catch (Exception ex) { HookError("read-feedback.json save", ex); }
        }
        internal void ClearWrong206(string id) { var all = Feedback206(); if (!all.Remove(id ?? "")) return; heads206.Clear(); if (SelfTest && feedbackTest206 == null) return; try { WriteJsonFile(FeedbackPath206, all, badFiles.Contains(FeedbackPath206), true); } catch (Exception ex) { HookError("read-feedback.json save", ex); } }
        FrameworkElement FindingCard206(string id, CoachFinding f)
        {
            var g = new Grid(); g.Children.Add(MomentCard(f));
            var b = RowAct("Wrong", () => { MarkWrong206(id, f); RenderLive(); }); b.Tag = "coach:wrong"; b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(0, 0, 6, 12);
            b.ToolTip = "Not true for this game? This hides it here. After three of the same kind, that kind stops leading a game. Saved on this PC only.";
            var card = (Border)g.Children[0]; card.Padding = new Thickness(10, 6, 76, 7); if (OwnGame206(id) != null) Lookable206(card, id, f.At);
            g.Children.Add(b); return g;
        }

        // ------------------------------------------------------------ 3b. the headline on every game
        internal class Head206 { public string Text = "", Tag = ""; public double At = double.NaN; public int Tone; }
        readonly Dictionary<string, Head206> heads206 = new Dictionary<string, Head206>(); object headsFor206; DateTime headsAt206;
        internal Head206 HeadlineOf206(string id, LocalTimelineRecord rec)
        {
            if (rec == null) return null;
            var fs = FightRead206(rec).Findings.Where(f => !IsWrong206(id, f) && WrongCount206(f.Tag) < 3).ToList();
            bool loss = rec.Result == "loss", win = rec.Result == "win";
            // a loss leads with what to fix, a win with what worked; otherwise the biggest one
            var top = fs.FirstOrDefault(f => loss ? !f.Good : win ? f.Good : true) ?? fs.FirstOrDefault();
            if (top != null) return new Head206 { Text = top.Text, Tag = top.Tag, At = top.At, Tone = top.Good ? 1 : -1 };
            if (rec.Me.Count == 0 || !rec.Me.ContainsKey("damageDealt") && double.IsNaN(rec.CtxOr("usualD10"))) return null;   // K/D/A alone is already on the row
            var rd = CoachRead204.Build(rec);
            if (loss && rd.Leak != "") return new Head206 { Text = rd.Leak, Tone = -1 };
            if (win && rd.Worked != "") return new Head206 { Text = rd.Worked, Tone = 1 };
            return rd.Good || rd.Bad ? new Head206 { Text = rd.Headline, Tone = rd.Bad ? -1 : 1 } : null;
        }
        FrameworkElement RowHeadline206(LiveMatchRow r)
        {
            if (!ReferenceEquals(headsFor206, D) || (DateTime.Now - headsAt206).TotalSeconds > 30) { heads206.Clear(); headsFor206 = D; headsAt206 = DateTime.Now; }   // new data or new markers
            Head206 h;
            if (!heads206.TryGetValue(r.Id, out h)) { try { h = HeadlineOf206(r.Id, CoachRecord(r.Id, r.Mode, r.Map, r.Out)); } catch { h = null; } heads206[r.Id] = h; }
            if (h == null) return null;
            var t = U.T((h.Tone > 0 ? "✓ " : "⚠ ") + (double.IsNaN(h.At) ? "" : CoachsRead.Clock(h.At) + "  ") + h.Text, 11.5, h.Tone > 0 ? (Brush)P.Green : P.Orange);
            t.Tag = "live:headline"; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = narrow ? 620 : 900; t.Margin = new Thickness(RowImpact(r.Id) != null ? 76 : 34, 0, 0, 3); t.HorizontalAlignment = HorizontalAlignment.Left; t.ToolTip = h.Text + "\nClick to open it under Coach & map";
            double at = h.At; string id = r.Id;
            U.Click(t, () => { if (!double.IsNaN(at)) mapScrub = at; InspectGame(id, "coach"); });
            return t;
        }

        // ------------------------------------------------------------ 2b. FIGHT BY FIGHT on COACH'S READ
        FrameworkElement FightBlock206(string id, LocalTimelineRecord rec)
        {
            var rd = FightRead206(rec); if (rd.Fights.Count == 0 && rd.Findings.Count == 0) return null;
            var s = new StackPanel { Tag = "coach:fights206", Margin = new Thickness(0, 8, 0, 2) };
            s.Children.Add(U.T("FIGHT BY FIGHT · " + (rec.Review != null ? "from this game's full review" : J.A(rec.Inbox, "evs").Length > 0 ? FromReplay206(rec.Inbox) ? "won = 2 or more kills up, team kills in brackets" : "from your collector file" : "from your own markers"), 10.5, P.Dim2, FontWeights.Bold));
            var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 4);
            foreach (var f in rd.Fights)
            {
                double at = f.Start;
                var c = U.Chip(f.N + " · " + CoachsRead.Clock(f.Start) + (f.Won.HasValue ? f.Won.Value ? " · WON" : " · LOST" : f.Timed ? " · EVEN" : "") + (double.IsNaN(f.For) || double.IsNaN(f.Against) ? "" : " (" + f.For + "-" + f.Against + ")") + " · " + f.Kills + "K " + f.Deaths + "D" + (f.Ults > 0 ? " · ULT" : ""), !f.Won.HasValue ? (Brush)P.Text : f.Won.Value ? P.Green : P.Red, P.B("#181B20", 0.7), P.B("#FFFFFF", 0.12), 11);
                c.Margin = new Thickness(0, 0, 6, 5); c.Tag = "coach:fight206"; c.ToolTip = "Your kills and deaths in this fight" + (f.Won.HasValue ? "" : f.Timed ? " (neither team got 2 kills ahead)" : " (nobody recorded who won it)") + (f.Open == 1 ? ". You got its first kill" : f.Open == -1 ? ". You were the first on your team to die" : "") + ". Click: go to " + CoachsRead.Clock(at);
                U.Click(c, () => { mapScrub = at; ClickStamp(id, CoachsRead.Clock(at)); }); w.Children.Add(c);
            }
            if (rd.Fights.Count > 0) s.Children.Add(w);
            var show = rd.Findings.Where(f => !IsWrong206(id, f)).GroupBy(f => f.Tag).SelectMany(q => q.Take(2)).OrderByDescending(f => f.Weight).Take(5).ToList();   // two of a kind at most, so one kind can't hide the rest
            var miss = show.Any(f => !f.Good) ? null : rd.Findings.FirstOrDefault(f => !f.Good && !IsWrong206(id, f)); if (miss != null) { if (show.Count >= 5) show.RemoveAt(show.Count - 1); show.Insert(0, miss); }   // praise can't push out the biggest mistake
            foreach (var f in show) s.Children.Add(FindingCard206(id, f));
            if (!double.IsNaN(rd.LongestLife) && rd.Fights.Count > 0) s.Children.Add(U.T("Longest life " + CoachsRead.Clock(rd.LongestLife) + " · most kills in one life " + rd.BestLife, 11.5, P.Dim));
            return s;
        }
        FrameworkElement WrongLine206(string id)
        {
            int n = J.A(Feedback206(), id ?? "").Length; if (n == 0) return null;
            var b = RowAct("Show again", () => { ClearWrong206(id); RenderLive(); }); b.Tag = "coach:wrong:undo"; b.Margin = new Thickness(8, 0, 0, 0);
            var t = U.T(n + (n == 1 ? " finding" : " findings") + " hidden: you marked " + (n == 1 ? "it" : "them") + " wrong", 11.5, P.Dim2); t.VerticalAlignment = VerticalAlignment.Center;
            var r = U.Row(t, b); r.Margin = new Thickness(0, 2, 0, 4); return r;
        }

        // ------------------------------------------------------------ 3c. your usual per 10 minutes on this hero, from your other saved games
        internal static double Usual206(Dictionary<string, object> stats, string skipId, string hero, string key)
        {
            var v = new List<double>();
            foreach (var kv in stats ?? new Dictionary<string, object>())
            {
                var me = J.G(kv.Value, "me"); double dur = J.N(kv.Value, "dur"), x = J.N(me, key); string h = J.S(me, "hero");
                if (kv.Key == skipId || me == null || double.IsNaN(dur) || dur < 120 || double.IsNaN(x) || h.Length < 4 || hero == null || hero.Length < 4 || h.Substring(0, 4) != hero.Substring(0, 4)) continue;
                v.Add(key == "acc" ? x : x / (dur / 600.0));
            }
            if (v.Count < 3) return double.NaN;   // under 3 games isn't a "usual"
            v.Sort(); int n = v.Count; return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2;
        }

        // ------------------------------------------------------------ 3d. your share of your team (from the loaded scoreboard, never saved)
        static List<object[]> TeamShare206(LiveBoard b, string uid)   // {label, share 0..1, place, team size}
        {
            var o = new List<object[]>(); if (b == null || string.IsNullOrEmpty(uid)) return o;
            var me = b.Players.FirstOrDefault(p => J.S(p, "uid") == uid); if (me == null) return o;
            double camp = J.N(me, "camp"); var team = b.Players.Where(p => J.N(p, "camp") == camp).ToList(); if (team.Count < 2) return o;
            foreach (var st in new[] { new[] { "damage", "Damage" }, new[] { "final_hits", "Final hits" }, new[] { "healing", "Healing" }, new[] { "damage_taken", "Damage taken" }, new[] { "deaths", "Deaths" } })
            {
                Func<object, double> val = p => J.N(J.G(p, "stats"), st[0]);
                double mine = val(me), sum = team.Select(val).Where(x => !double.IsNaN(x)).Sum(); if (double.IsNaN(mine) || sum <= 0) continue;
                o.Add(new object[] { st[1], mine / sum, 1 + team.Count(p => val(p) > mine), team.Count });
            }
            return o;
        }
        FrameworkElement TeamShareRow206(LiveBoard b)
        {
            var sh = TeamShare206(b, J.S(cfg, "player_id")); if (sh.Count == 0) return null;
            var w = U.Wrap(); w.Tag = "inspect:share206"; w.Margin = new Thickness(0, 0, 0, 8);
            foreach (var x in sh)
            {
                int pl = (int)x[2];
                var c = U.Col(U.T(((string)x[0]).ToUpperInvariant(), 10, P.Dim2, FontWeights.Bold), U.T(Math.Round((double)x[1] * 100) + "% of your team", 13, P.Text, FontWeights.SemiBold), U.T(pl == 1 ? "most on your team" : "#" + pl + " of " + x[3], 11, P.Dim));
                w.Children.Add(new Border { Child = c, Background = P.Panel2, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 14, 6), Margin = new Thickness(0, 0, 8, 6) });
            }
            return w;
        }

        // ------------------------------------------------------------ 4. ability trainer (GUIDE): cooldowns from the hero pages already on this PC
        internal class Quiz206 { public string Hero = "", Key = "", Ability = ""; public string[] Options; public int Right; }
        readonly Random quizRnd206 = new Random(); int quizRight206, quizTotal206;
        internal static double Seconds206(string s) { double v; s = (s ?? "").Trim(); return s.EndsWith(" s") && double.TryParse(s.Substring(0, s.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : double.NaN; }
        internal Quiz206 NextQuiz206(Random rnd)
        {
            var pool = heroes.SelectMany(h => h.Abil.Select(a => new { h.Name, A = a })).Where(x => J.S(x.A, "n") != "" && !double.IsNaN(Seconds206(J.S(x.A, "cd")))).ToList();
            var all = pool.Select(x => Seconds206(J.S(x.A, "cd"))).Distinct().ToList(); if (all.Count < 4) return null;
            var q = pool[rnd.Next(pool.Count)]; double right = Seconds206(J.S(q.A, "cd"));
            var opts = all.Where(v => v != right).OrderBy(v => Math.Abs(v - right)).Take(6).OrderBy(v => rnd.Next()).Take(3).Concat(new[] { right }).OrderBy(v => v).ToList();   // close answers, so it's a real question
            return new Quiz206 { Hero = q.Name, Key = J.S(q.A, "k"), Ability = J.S(q.A, "n"), Options = opts.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture) + " s").ToArray(), Right = opts.IndexOf(right) };
        }

        // ------------------------------------------------------------ self-tests
        static FightEvent206 E206(double at, string type, string hero = "", double end = double.NaN, bool win = false) { return new FightEvent206 { At = at, Type = type, Hero = hero, End = end, Win = win }; }
        void Pass206SelfTests(Action<string, Action> step)
        {
            step("2.0.6 rank under demotion protection: 3876 points with a Platinum III label is Platinum III; an old label still loses to the points", () =>
            {
                if (!RankProtected206(3876, "Platinum III") || RankProtected206(3900, "Platinum III") || RankProtected206(3776, "Platinum III") || RankProtected206(4120, "Platinum III") || RankProtected206(double.NaN, "Platinum III") || RankProtected206(3876, "")) throw new Exception("rule");
                var dd = D as Dictionary<string, object>; if (dd == null) throw new Exception("no data"); object keep; dd.TryGetValue("player", out keep);
                try
                {
                    Action<double> set = sc => dd["player"] = new Dictionary<string, object> { { "name", "SelfTest" }, { "comp", new Dictionary<string, object> { { "name", "Platinum III" }, { "score", sc } } } };
                    set(3876); if (RankNow205() != "Platinum III" || CurLevel() != RankLevel("Platinum III") || MyRankSlug() != "platinum") throw new Exception("protected: " + RankNow205() + " / " + CurLevel());
                    set(4120); if (RankNow205() != "Platinum I" && RankNow205() != "Platinum II") throw new Exception("old label won: " + RankNow205());
                    set(3650); if (RankNow205() != "Gold III") throw new Exception("too far down for protection: " + RankNow205());
                }
                finally { if (keep != null) dd["player"] = keep; else dd.Remove("player"); }
            });
            step("2.0.6 fight engine: openings, ults, back-to-back deaths, same killer, lives; nothing guessed without events", () =>
            {
                var ev = new List<FightEvent206> {
                    E206(28, "fight", "", 60, true), E206(30, "kill", "1036"), E206(40, "ult"), E206(43, "kill", "1036"), E206(45, "kill", "1011"),
                    E206(100, "ready"), E206(118, "fight", "", 150, false), E206(120, "death", "1036"), E206(142, "death", "1036"),
                    E206(200, "ult"), E206(300, "death", "1036"), E206(400, "kill", "1011"), E206(410, "death", "1011") };
                var r = FightEngine206.Build(ev, "Duelist", 600, x => "H" + x); Func<string, CoachFinding> by = t => r.Findings.FirstOrDefault(f => f.Tag == t);
                if (r.Fights.Count != 4 || r.Fights[0].Won != true || r.Fights[1].Won != false || r.Fights[3].Won.HasValue || r.Fights[3].Kills != 1 || r.Fights[3].Deaths != 1) throw new Exception("fights: " + r.Fights.Count);
                foreach (var t in new[] { "OPENING KILL", "FIRST TO DIE", "ULT PAID OFF", "ULT, NO KILL", "ULT HELD", "DIED WITH ULT", "BACK-TO-BACK DEATHS", "SAME KILLER" }) if (by(t) == null) throw new Exception("missing " + t + " in " + string.Join(", ", r.Findings.Select(f => f.Tag)));
                if (!by("SAME KILLER").Text.StartsWith("H1036 got you 3 times out of 4") || by("ULT HELD").At != 100 || by("DIED WITH ULT").At != 120) throw new Exception("details: " + by("SAME KILLER").Text);
                if (r.LongestLife != 190 || r.BestLife != 3) throw new Exception("lives " + r.LongestLife + " / " + r.BestLife);
                if (FightEngine206.Build(ev, "Strategist", 600, null).Findings.Any(f => f.Tag == "ULT, NO KILL")) throw new Exception("a healer's ult judged by kills");
                var none = FightEngine206.Build(null, "", double.NaN, null); if (none.Fights.Count + none.Findings.Count != 0) throw new Exception("findings from nothing");
                if (FightEngine206.Build(new[] { E206(10, "kill"), E206(15, "death") }, "Duelist", 300, null).Findings.Any(f => f.Tag == "OPENING KILL" || f.Tag == "FIRST TO DIE")) throw new Exception("said who won a fight nobody recorded");
            });
            step("2.0.6 collector events are kept with the game (hero ids only) and reach the headline; WRONG hides one, three stop the kind", () =>
            {
                var raw = new object[] {
                    new Dictionary<string, object> { { "at", 10.0 }, { "type", "fight" }, { "data", new Dictionary<string, object> { { "end", 40.0 }, { "result", "loss" } } } },
                    new Dictionary<string, object> { { "at", 12.0 }, { "type", "death" }, { "data", new Dictionary<string, object> { { "killerHeroId", "1036" }, { "killerName", "somebody" } } } },
                    new Dictionary<string, object> { { "at", 20.0 }, { "type", "note" }, { "data", null } } };
                var kept = KeepEvents206(raw); if (kept == null || kept.Length != 2 || js.Serialize(kept).Contains("somebody")) throw new Exception("kept: " + js.Serialize(kept));
                var rec = new LocalTimelineRecord { Result = "loss", Role = "Duelist", DurationSec = 300, Inbox = new Dictionary<string, object> { { "evs", kept } } };
                Func<string, string, Head206> line = (res, aw) => HeadlineOf206("line", new LocalTimelineRecord { Result = res, Award = aw, Role = "Duelist", DurationSec = 600,
                    Me = new Dictionary<string, object> { { "kills", 9.0 }, { "assists", 0.0 }, { "deaths", 3.0 }, { "damageDealt", 5000.0 } }, Ctx = new Dictionary<string, double> { { "usualD10", 6 }, { "usualK10", 14 }, { "usualA10", 0 } } });
                if (line("loss", "SVP").Tone != -1 || !line("loss", "SVP").Text.StartsWith("Main leak: Kills") || line("win", "").Tone != 1 || !line("win", "").Text.StartsWith("Strongest: Deaths")) throw new Exception("stat headline: " + line("loss", "SVP").Text + " / " + line("win", "").Text);
                string f = Path.Combine(Path.GetTempPath(), "timestream-feedback-" + Guid.NewGuid().ToString("N") + ".json"); var keep = feedback206;
                try
                {
                    feedbackTest206 = f; feedback206 = null; heads206.Clear();
                    var h = HeadlineOf206("g1", rec); if (h == null || h.Tag != "FIRST TO DIE" || h.At != 12 || h.Tone != -1) throw new Exception("headline: " + (h == null ? "none" : h.Tag));
                    if (AllVisualsLogical(FightBlock206("g1", rec)).OfType<FrameworkElement>().Count(e => Equals(e.Tag, "coach:wrong")) != 1) throw new Exception("no WRONG button");
                    var fd = FightRead206(rec).Findings[0]; MarkWrong206("g1", fd); feedback206 = null;   // re-read from the file
                    if (!IsWrong206("g1", fd) || HeadlineOf206("g1", rec) != null || HeadlineOf206("g2", rec) == null || WrongLine206("g1") == null) throw new Exception("one wrong");
                    MarkWrong206("g2", fd); MarkWrong206("g3", fd); if (WrongCount206("FIRST TO DIE") != 3 || HeadlineOf206("g4", rec) != null) throw new Exception("three wrong");
                    ClearWrong206("g1"); if (IsWrong206("g1", fd)) throw new Exception("undo");
                }
                finally { feedbackTest206 = null; feedback206 = keep; heads206.Clear(); foreach (var x in new[] { f, f + ".bak", f + ".tmp" }) try { File.Delete(x); } catch { } }
            });
            step("2.0.6 your usual (3+ games on the hero, median), team share and the ability trainer", () =>
            {
                Func<string, double, double, object> g = (h, dmg, dur) => new Dictionary<string, object> { { "dur", dur }, { "me", new Dictionary<string, object> { { "hero", h }, { "dmg", dmg } } } };
                var st = new Dictionary<string, object> { { "a", g("1036", 6000, 600) }, { "b", g("1036", 20000, 1200) }, { "c", g("10361", 8000, 600) }, { "x", g("1036", 99999, 600) }, { "d", g("1011", 1, 600) } };
                if (Usual206(st, "x", "1036", "dmg") != 8000 || !double.IsNaN(Usual206(st, "x", "1011", "dmg"))) throw new Exception("usual " + Usual206(st, "x", "1036", "dmg"));
                Func<string, int, double, object> pl = (u, camp, dmg) => new Dictionary<string, object> { { "uid", u }, { "camp", camp }, { "stats", new Dictionary<string, object> { { "damage", dmg } } } };
                var b = new LiveBoard(); foreach (var p in new[] { pl("7", 1, 3000), pl("8", 1, 6000), pl("9", 1, 1000), pl("10", 2, 90000) }) b.Players.Add(p);
                var sh = TeamShare206(b, "7"); if (sh.Count != 1 || Math.Abs((double)sh[0][1] - 0.3) > 1e-9 || (int)sh[0][2] != 2 || (int)sh[0][3] != 3 || TeamShare206(b, "none").Count != 0) throw new Exception("share");
                if (Seconds206("12 s") != 12 || !double.IsNaN(Seconds206("12 volleys")) || !double.IsNaN(Seconds206("no cooldown"))) throw new Exception("cooldown text");
                var rnd = new Random(5);
                for (int i = 0; i < 40; i++) { var q = NextQuiz206(rnd); if (q == null) { if (heroes.Count > 10) throw new Exception("no question"); break; } if (q.Options.Length != 4 || q.Options.Distinct().Count() != 4 || q.Right < 0) throw new Exception("options " + string.Join(",", q.Options)); }
                if (TrainerCard206() == null) throw new Exception("no trainer card");
            });
        }
    }
}
