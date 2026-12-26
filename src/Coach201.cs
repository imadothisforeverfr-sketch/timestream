// Timestream 2.0.1: deeper COACH'S READ / ANALYSIS diagnostics, layer by layer, from what's on this PC only (your stat line, your
// markers, your usual and your lobby's role line). Each layer says how sure it is and what it's built on; a layer with nothing to
// stand on says which marker or capture would fill it. Server-only matrices stay "Not captured locally". ImpactEngine untouched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal class DiagLayer { public string Key = "", Title = "", Value = "", Read = "", Next = "", Conf = "LOW", Sample = ""; public bool Gap; public double Weight; }
        internal const double OpeningWindow = 8, PostUltWindow = 10;

        internal static string Pct(double a, double b) { return b > 0 ? Math.Round(100 * a / b) + "%" : "—"; }
        internal List<DiagLayer> CoachDiagnostics(LocalTimelineRecord rec)
        {
            var o = new List<DiagLayer>();
            var fights = MarkerSequence(rec);
            double dur = !double.IsNaN(rec.DurationSec) && rec.DurationSec > 0 ? rec.DurationSec : double.NaN;
            double k = rec.MeNum("kills"), d = rec.MeNum("deaths"), a = rec.MeNum("assists"), fh = rec.MeNum("finalHits"), dmg = rec.MeNum("damageDealt");

            // 1. fight openings + stagger risk: fights whose first marker is your death, deaths you tagged staggered / picked first
            {
                var L = new DiagLayer { Key = "opening", Title = "FIGHT OPENINGS · STAGGER RISK" };
                var withDeath = fights.Where(f => f.Ev.Any(e => e.Type == "death")).ToList();
                int opened = fights.Count(f => f.Ev.Where(e => e.Type == "death").Any(e => e.At - f.Start <= OpeningWindow));
                int stag = rec.Events.Count(e => e.Type == "death" && (e.Data.IndexOf("stagger", StringComparison.OrdinalIgnoreCase) >= 0 || e.Data.IndexOf("picked", StringComparison.OrdinalIgnoreCase) >= 0));
                if (fights.Count == 0) { L.Gap = true; L.Value = "—"; L.Read = NeedsCapture + ": add Death markers (and a round start) on this game to see how your fights open."; L.Next = ""; }
                else
                {
                    L.Value = opened + " of " + fights.Count + (fights.Count == 1 ? " fight" : " fights") + " opened with your death";
                    L.Read = (opened > 0 ? "You died in the first " + (int)OpeningWindow + " s of " + opened + (opened == 1 ? " fight" : " fights") + ": your team fought those a player down. " : "No fight opened with your death. ")
                        + (stag > 0 ? stag + (stag == 1 ? " death is" : " deaths are") + " tagged staggered or picked first." : "");
                    L.Next = opened > 0 || stag > 0 ? "Next game: walk in with your tank and take the first fight from your team's side, not ahead of it." : "Keep opening fights with your team; it's working.";
                    L.Conf = fights.Count >= 4 ? "HIGH" : fights.Count >= 2 ? "MED" : "LOW"; L.Sample = fights.Count + " fights from markers";
                    L.Weight = fights.Count > 0 ? (opened + stag * 0.5) / fights.Count : 0;
                }
                o.Add(L);
            }
            // 2. damage → final hit conversion. Not for a healer: letting others finish is the job
            if (rec.Role != "Strategist")
            {
                var L = new DiagLayer { Key = "conversion", Title = "DAMAGE → FINAL HITS" };
                if (double.IsNaN(dmg) || double.IsNaN(fh) || fh <= 0) { L.Gap = true; L.Value = "—"; L.Read = NeedsCapture + ": damage and final hits come from your match page or a confirmed scoreboard line."; }
                else
                {
                    double per = dmg / fh;
                    L.Value = Math.Round(per / 100) / 10 + "k damage per final hit" + (!double.IsNaN(k) && k > 0 ? " · " + Pct(fh, k) + " of your kills" : "");
                    bool low = !double.IsNaN(k) && k > 0 && fh / k < 0.4;
                    L.Read = low ? "You put damage in but others took most of the kills: you're softening targets nobody finishes, or spreading damage." : "Your damage turns into final hits at a normal rate.";
                    L.Next = low ? "Next game: pick one target with your team and stay on it until it drops." : "";
                    L.Conf = rec.Confirmed ? "HIGH" : "MED"; L.Sample = "this game's stat line"; L.Weight = low ? 0.6 : 0.1;
                }
                o.Add(L);
            }
            // 3. survivability vs engagement pacing
            {
                var L = new DiagLayer { Key = "pacing", Title = "SURVIVAL vs ENGAGEMENT" };
                if (double.IsNaN(d) || double.IsNaN(k) || double.IsNaN(dur) || dur < 120) { L.Gap = true; L.Value = "—"; L.Read = NeedsCapture + ": needs your K/D/A and the game's length."; }
                else
                {
                    double per10 = 600.0 / dur, d10 = d * per10, ka10 = (k + (double.IsNaN(a) ? 0 : a)) * per10;
                    double usual = rec.CtxOr("usualD10"), lobbyKA = rec.CtxOr("lobbyKA10");
                    L.Value = d10.ToString("0.0", CultureInfo.InvariantCulture) + " deaths / 10 min · " + ka10.ToString("0.0", CultureInfo.InvariantCulture) + " kills + assists";
                    bool dies = !double.IsNaN(usual) && d10 > usual * 1.25, quiet = !double.IsNaN(lobbyKA) && ka10 < lobbyKA * 0.8;
                    L.Read = dies && !quiet ? "You were in the fights but died more than your usual " + usual.ToString("0.0", CultureInfo.InvariantCulture) + ": over-committing."
                        : dies && quiet ? "You died more than usual and took part less than your lobby's role: caught out between fights."
                        : quiet ? "You stayed alive but took part less than your lobby's role (" + lobbyKA.ToString("0.0", CultureInfo.InvariantCulture) + "): too far back."
                        : double.IsNaN(usual) && double.IsNaN(lobbyKA) ? "Nothing to compare with yet: this needs a few more games on this hero."
                        : "Deaths and fight share in line with " + (double.IsNaN(lobbyKA) ? "your usual." : double.IsNaN(usual) ? "the lobby." : "your usual and the lobby.");
                    L.Next = dies ? "Next game: back off at half health; one less death a fight is worth more than one more kill." : quiet ? "Next game: be in range when your team engages, from cover." : "";
                    L.Conf = !double.IsNaN(usual) && !double.IsNaN(lobbyKA) ? "HIGH" : !double.IsNaN(usual) || !double.IsNaN(lobbyKA) ? "MED" : "LOW";
                    L.Sample = "this game vs " + (!double.IsNaN(usual) ? "your usual" : "") + (!double.IsNaN(usual) && !double.IsNaN(lobbyKA) ? " + " : "") + (!double.IsNaN(lobbyKA) ? "your lobby" : "") + (double.IsNaN(usual) && double.IsNaN(lobbyKA) ? "nothing to compare" : "");
                    L.Weight = dies ? 0.8 : quiet ? 0.5 : 0.1;
                }
                o.Add(L);
            }
            // 4. ult hold / value windows from markers: ready → used, deaths while holding, death right after using it
            {
                var L = new DiagLayer { Key = "ult", Title = "ULT HOLD · VALUE WINDOWS" };
                var ev = rec.Events.Where(e => e.At >= 0).OrderBy(e => e.At).ToList();
                var ready = ev.Where(e => EvKind(e) == "ultready").ToList(); var used = ev.Where(e => EvKind(e) == "ult").ToList();
                if (ready.Count + used.Count == 0) { L.Gap = true; L.Value = "—"; L.Read = NeedsCapture + ": add Ult ready / Ult used markers on this game."; }
                else
                {
                    var holds = new List<double>(); int lost = 0;
                    foreach (var r in ready)
                    {
                        var u = used.FirstOrDefault(x => x.At >= r.At);
                        var dieHolding = ev.FirstOrDefault(x => x.Type == "death" && x.At >= r.At && (u == null || x.At < u.At));
                        if (dieHolding != null) lost++; else if (u != null) holds.Add(u.At - r.At);
                    }
                    int diedAfter = used.Count(u => ev.Any(x => x.Type == "death" && x.At >= u.At && x.At - u.At <= PostUltWindow));
                    L.Value = used.Count + " used" + (holds.Count > 0 ? " · held " + Math.Round(holds.Average()) + " s on average" : "") + (lost > 0 ? " · " + lost + " lost holding it" : "");
                    L.Read = (lost > 0 ? "You died holding your ult " + lost + (lost == 1 ? " time" : " times") + ". " : "")
                        + (diedAfter > 0 ? diedAfter + " of " + used.Count + (used.Count == 1 ? " ult was" : diedAfter == 1 ? " ults was" : " ults were") + " followed by your death within " + (int)PostUltWindow + " s. " : "")
                        + (holds.Any(h => h > 60) ? "Some ults waited over a minute: fights went by without them." : lost == 0 && diedAfter == 0 ? "Your ults went out without throwing you away." : "");
                    L.Next = lost > 0 || holds.Any(h => h > 60) ? "Next game: use it in the next fight you're in once it's ready; a held ult wins nothing." : diedAfter > 0 ? "Next game: ult from cover or with an escape ready." : "";
                    L.Conf = ready.Count + used.Count >= 4 ? "MED" : "LOW"; L.Sample = (ready.Count + used.Count) + " ult markers";
                    L.Weight = (lost + diedAfter) * 0.4 + (holds.Any(h => h > 60) ? 0.3 : 0);
                }
                o.Add(L);
            }
            // 5. the prescription: the heaviest layer's next step, and a swap from your own heroes in this role when this hero is below your usual
            {
                var L = new DiagLayer { Key = "next", Title = "NEXT GAME" };
                var top = o.Where(x => !x.Gap && x.Next != "").OrderByDescending(x => x.Weight).FirstOrDefault();
                L.Value = top != null ? top.Title : "—";
                L.Read = top != null ? top.Next : "Add markers on this game and the layers above fill in.";
                string swap = SwapPrescription(rec);
                if (swap != "") L.Next = swap;
                L.Conf = top != null ? top.Conf : "LOW"; L.Sample = top != null ? top.Sample : ""; L.Gap = top == null;
                o.Add(L);
            }
            return o;
        }
        // your own heroes in this role with 3+ games and a higher Impact than this game's hero (ledger), never a guess about the enemy
        internal string SwapPrescription(LocalTimelineRecord rec)
        {
            if (string.IsNullOrEmpty(rec.HeroId) || rec.Role == "") return "";
            var led = J.A(J.G(J.G(D, "player"), "ledger"), "heroes").ToList();
            var mine = led.FirstOrDefault(x => J.S(x, "h") == rec.HeroId); double myIe = mine != null ? J.N(mine, "ie") : rec.CtxOr("ieUsual");
            var alt = led.Where(x => J.S(x, "h") != rec.HeroId && J.N(x, "g") >= 3 && !double.IsNaN(J.N(x, "ie")))
                .Select(x => new { e = x, h = Get(J.S(x, "h")) }).Where(x => x.h != null && x.h.Is(rec.Role))
                .OrderByDescending(x => J.N(x.e, "ie")).FirstOrDefault();
            if (alt == null || double.IsNaN(myIe) || J.N(alt.e, "ie") < myIe + 5) return "";
            return "If " + (rec.HeroName != "" ? rec.HeroName : "this hero") + " isn't working, swap to " + alt.h.Name + ": your Impact " + J.N(alt.e, "ie") + " over " + J.N(alt.e, "g") + " games (vs " + Math.Round(myIe) + ").";
        }
        // VOD prompt phase notes: the game in thirds, what you marked in each
        internal List<Dictionary<string, object>> PhaseNotes(LocalTimelineRecord rec)
        {
            var o = new List<Dictionary<string, object>>();
            var ev = rec.Events.Where(e => e.At >= 0).ToList();
            double dur = !double.IsNaN(rec.DurationSec) && rec.DurationSec > 0 ? rec.DurationSec : ev.Count > 0 ? ev.Max(e => e.At) + 30 : double.NaN;
            if (double.IsNaN(dur)) return o;
            string[] names = { "opening", "mid", "late" };
            for (int i = 0; i < 3; i++)
            {
                double a = dur * i / 3, b = dur * (i + 1) / 3;
                var x = ev.Where(e => e.At >= a && (i == 2 ? e.At <= b : e.At < b)).ToList();
                o.Add(new Dictionary<string, object> { { "phase", names[i] }, { "from", CoachsRead.Clock(a) }, { "to", CoachsRead.Clock(b) },
                    { "deaths", x.Count(e => e.Type == "death") }, { "ultsUsed", x.Count(e => EvKind(e) == "ult") }, { "markers", x.Count },
                    { "note", x.Count == 0 ? "no markers: watch this part for what decided it" : string.Join(", ", x.GroupBy(e => EvKind(e)).Select(g => g.Count() + " " + MarkKindLabel(g.Key).ToLowerInvariant())) } });
            }
            return o;
        }

        // the DIAGNOSTICS block (COACH'S READ zone and the ANALYSIS tab)
        UIElement DiagnosticsBlock(LocalTimelineRecord rec, bool compact)
        {
            var s = new StackPanel { Tag = "coach:diag" };
            s.Children.Add(U.T("DIAGNOSTICS", 11, P.Dim2, FontWeights.Bold));
            foreach (var L in CoachDiagnostics(rec))
            {
                var row = new StackPanel { Margin = new Thickness(0, 5, 0, 1), Tag = "coach:diag:" + L.Key };
                var hd = U.Row(U.T(L.Title, 10.5, L.Gap ? P.Dim2 : P.Yellow, FontWeights.Bold));
                if (!L.Gap) { var cf = U.T("  " + L.Conf + (L.Sample != "" ? " · " + L.Sample : ""), 10, L.Conf == "HIGH" ? P.Green : L.Conf == "MED" ? P.Yellow : P.Dim2); hd.Children.Add(cf); }
                row.Children.Add(hd);
                if (L.Value != "—") { var v = U.T(L.Value, 13, P.Text, FontWeights.SemiBold); v.TextWrapping = TextWrapping.Wrap; row.Children.Add(v); }
                var rd = U.T(L.Read, 12, L.Gap ? P.Dim2 : P.Dim); rd.TextWrapping = TextWrapping.Wrap; row.Children.Add(rd);
                if (!compact && L.Next != "") { var nx = U.T("→ " + L.Next, 12, P.Orange); nx.TextWrapping = TextWrapping.Wrap; nx.Tag = "coach:diag:todo"; row.Children.Add(nx); }
                s.Children.Add(row);
            }
            var nc = ServerLine("Who killed whom, damage by ability, healing and damage boost received: " + LocalTimelineRecord.NotCaptured, rec != null ? rec.Inbox : null, "coach:diag:server", 11); nc.Margin = new Thickness(0, 4, 0, 0);
            if (compact) s.Children.Add(nc);
            return s;
        }
    }
}
