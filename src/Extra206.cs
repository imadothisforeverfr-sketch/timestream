// Timestream 2.1: our own tier list, team-ups against their heroes' usual win rate, the trainer's questions, the season as cards, your crosshair
// codes and the stream overlay.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RivalsCompanion
{
    internal static class Tiers206
    {
        internal class Row { public string Id; public double Score; public string Tier; }
        // our rule, in points of win rate: how far from 50%, held back when few games back it up, plus a little for being picked and banned a lot
        // (strong heroes everyone knows sit lower in win rate because everybody plays them). Pick and ban add at most 1.5 each.
        internal const double Trust = 2000;
        internal static double Score(double wr, double pick, double ban, double games)
        {
            if (double.IsNaN(wr)) return double.NaN; double g = double.IsNaN(games) || games < 0 ? 0 : games; Func<double, double> small = v => double.IsNaN(v) || v <= 0 ? 0 : Math.Min(1.5, v / 20); return (wr - 50) * g / (g + Trust) + small(pick) + small(ban);
        }
        // letters by distance from the middle hero, so a flat season gives few S and D, a lopsided one more
        internal static List<Row> Make(IEnumerable<Row> rows)
        {
            var l = rows.Where(r => !double.IsNaN(r.Score)).OrderByDescending(r => r.Score).ToList(); if (l.Count == 0) return l; double mid = l[l.Count / 2].Score; foreach (var r in l) { double d = r.Score - mid; r.Tier = d >= 3.5 ? "S" : d >= 1.5 ? "A" : d >= -1.5 ? "B" : d >= -3.5 ? "C" : "D"; } return l;
        }
    }

    public partial class MainWindow
    {
        // ------------------------------------------------------------ HEROES > Tier list: ours next to the old one
        List<Tiers206.Row> OwnTiers206() { return Tiers206.Make(heroes.Where(h => h.G > 0).Select(h => new Tiers206.Row { Id = h.Id, Score = Tiers206.Score(h.Wr, h.Pr, h.Br, h.G) })); }
        bool OwnTiersOn206 { get { return J.S(state, "tierList") != "rv"; } }
        FrameworkElement TierPick206()
        {
            var w = U.Wrap(); w.Margin = new Thickness(0, 0, 0, 6); foreach (var t in new[] { new[] { "own", "TIMESTREAM" }, new[] { "rv", "RIVALSVISION" } }) { string k = t[0]; var b = U.SubTab(t[1], OwnTiersOn206 == (k == "own"), () => { state["tierList"] = k; SaveState(); Show("meta"); }, 12); b.Tag = "tiers:" + k; w.Children.Add(b); } return w;
        }
        FrameworkElement OwnTierList206()
        {
            var l = OwnTiers206(); if (l.Count < 10) return null; var s = new StackPanel { Tag = "meta:own" };
            s.Children.Add(Line206("Worked out by Timestream from ranked games (" + StatSource() + "): win rate first, held back when a hero has few games, plus a little for a high pick and ban rate. Letters show the distance from the middle hero. Our own rule, not an official list.", 12, P.Dim));
            foreach (string t in new[] { "S", "A", "B", "C", "D" })
            {
                var hs = l.Where(x => x.Tier == t).ToList(); if (hs.Count == 0) continue; var row = U.Cols(-70, 1); row.Margin = new Thickness(0, 10, 0, 0); var badge = U.Slant(TierLetter(t, 26), P.TierB(t), new Thickness(10, 4, 10, 4), -12); badge.VerticalAlignment = VerticalAlignment.Top; badge.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(U.At(badge, 0)); var w = U.Wrap();
                foreach (var x in hs) { var h = Get(x.Id); if (h == null) continue; var p = HeroPill(h, ""); p.ToolTip = Pct(h.Wr) + " won · " + Pct(h.Pr) + " picked · " + Pct(h.Br) + " banned · " + h.G.ToString("N0") + " games"; if (pool.Contains(h.Id)) p.Background = P.B("#E9BE62", 0.15); w.Children.Add(p); } row.Children.Add(U.At(w, 1)); s.Children.Add(row);
            }
            return s;
        }
        internal const string NoName206 = "Rival";   // what Home calls you until your profile is read (user, 2026-12-22)
        // the app as somebody sees it on the first start: no UID, no profile; put back after
        void AsNew206(Action a, bool uid)
        {
            var dd = D as Dictionary<string, object>; object kp = null, ku; bool hp = dd != null && dd.TryGetValue("player", out kp), hu = cfg.TryGetValue("player_id", out ku);
            try { if (dd != null) dd.Remove("player"); if (uid) cfg["player_id"] = "1234567890"; else cfg.Remove("player_id"); a(); } finally { if (hp) dd["player"] = kp; if (hu) cfg["player_id"] = ku; else cfg.Remove("player_id"); }
        }
        // the letter on every hero, from the rates of the rank in use. With too few rates (first start, no web) RivalsVision's stay, and the app says so
        bool ownLetters206;
        void SetTiers206()
        {
            var own = OwnTiers206(); ownLetters206 = own.Count >= 10; foreach (var h in heroes) h.Tier = ownLetters206 ? "" : h.TierRv; if (!ownLetters206) return; var by = own.ToDictionary(r => r.Id, r => r.Tier); foreach (var h in heroes) if (by.ContainsKey(h.Id)) h.Tier = by[h.Id];   // not Get(): at start the lookup is filled after this
        }
        // a card about "this tier list" goes by the list that is on screen: RivalsVision's when that one is picked
        FrameworkElement ByShownTiers206(Func<FrameworkElement> make)
        {
            if (OwnTiersOn206 || !ownLetters206) return make(); var was = heroes.ToDictionary(h => h, h => h.Tier); try { foreach (var h in heroes) h.Tier = h.TierRv; return make(); } finally { foreach (var kv in was) kv.Key.Tier = kv.Value; }
        }
        // a team-up's win rate next to what its two heroes win anyway: the site has no "without the partner" number, so this is the closest honest one
        internal class PairLift206 { public string Name; public string[] Ids; public double Wr, Usual, Pick, Games; public double Lift { get { return Wr - Usual; } } }
        internal static List<PairLift206> PairLifts206(IEnumerable<object> rows, Func<string, double> wr)
        {
            var l = new List<PairLift206>(); foreach (var r in rows) { var ids = J.A(r, "heroes").Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray(); double w = J.N(r, "wr"), m = J.N(r, "m"); if (ids.Length < 2 || double.IsNaN(w) || !(m >= 300)) continue; var u = ids.Select(wr).Where(v => !double.IsNaN(v)).ToList(); if (u.Count != ids.Length) continue; l.Add(new PairLift206 { Name = J.S(r, "n"), Ids = ids, Wr = w, Usual = u.Average(), Pick = J.N(r, "pr"), Games = m }); } return l.OrderByDescending(x => x.Lift).ToList();
        }
        bool pairsAll206;
        FrameworkElement TeamUpLift206()
        {
            var rows = J.G(J.G(D, "teamUps"), "rows") as Dictionary<string, object>; if (rows == null) return null; var l = PairLifts206(rows.Values, id => { var h = Get(id); return h == null ? double.NaN : h.Wr0; }); if (l.Count < 3) return null;
            var s = new StackPanel { Tag = "meta:teamups", Margin = new Thickness(0, 18, 0, 0) }; s.Children.Add(U.Section("Team-ups: worth it?")); s.Children.Add(Line206("Together = win rate when both are played with the team-up. Usual = the average of what the two heroes win anyway, all ranks. A big gap means the pair is better than its parts, though people who pick a pair on purpose also play better together.", 12, P.Dim));
            Func<Grid> cols = () => U.Cols(-64, 1.6, 0.8, 0.8, 0.8, 0.9); var hd = cols(); int i = 0; foreach (var t in new[] { "", "TEAM-UP", "TOGETHER", "USUAL", "GAP", "PICKED" }) { hd.Children.Add(CellH206(t, i, i > 1)); i++; } s.Children.Add(HoverRow(hd));
            foreach (var x in pairsAll206 ? l : l.Take(8)) { var r = cols(); r.Children.Add(Faces206(x.Ids, 24, 0, false)); r.Children.Add(Cell206(x.Name, P.Text, 1, false)); r.Children.Add(Cell206(Num(x.Wr, "0.0") + "%", P.Text, 2)); r.Children.Add(Cell206(Num(x.Usual, "0.0") + "%", P.Dim, 3)); r.Children.Add(Cell206(Pts(x.Lift), x.Lift >= 2 ? (Brush)P.Green : x.Lift <= -2 ? P.Red : P.Text, 4, true, true)); r.Children.Add(Cell206(Num(x.Pick, "0.00") + "%", P.Dim, 5)); var row = HoverRow(r); row.ToolTip = x.Games.ToString("N0") + " games"; s.Children.Add(row); }
            if (l.Count > 8) { var b = U.T(pairsAll206 ? "▴ show less" : "▾ show all " + l.Count, 12, P.Yellow); b.Tag = "teamups:all"; b.Margin = new Thickness(0, 6, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; U.Click(b, () => { pairsAll206 = !pairsAll206; Show("meta"); }); s.Children.Add(b); } s.Children.Add(Line206(TuSource(), 11.5, P.Dim2, 6)); return s;
        }

        // ------------------------------------------------------------ the trainer's questions
        internal static readonly string[][] QuizKinds206 = { new[] { "", "EVERYTHING" }, new[] { "Cooldown", "COOLDOWNS" }, new[] { "Damage", "DAMAGE" }, new[] { "Healing", "HEALING" }, new[] { "Duration", "DURATIONS" }, new[] { "Whose", "WHOSE ABILITY" }, new[] { "Pair", "TEAM-UPS" }, new[] { "Sense", "GAME SENSE" } };
        internal class Fact206 { public string Id, Kind, Ask, Unit, Hero, Why = ""; public double V; public string Answer; public string[] Wrong; }
        static readonly Regex factRx206 = new Regex(@"^\s*(\d+(?:\.\d+)?)\s*(/s|s|m|%)?(?: (?:damage|health) per round)?\s*$", RegexOptions.CultureInvariant);
        internal static bool FactValue206(string t, out double v, out string unit) { var m = factRx206.Match(t ?? ""); unit = m.Success ? m.Groups[2].Value : ""; v = double.NaN; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0; }
        List<Fact206> facts206; object factsFor206;
        internal List<Fact206> Facts206()
        {
            if (facts206 != null && ReferenceEquals(factsFor206, D)) return facts206; var l = new List<Fact206>(); var kinds = new Dictionary<string, string[]> { { "Cooldown", new[] { "Cooldown", "how long is the cooldown?" } }, { "Damage", new[] { "Damage", "how much damage does it do?" } }, { "Healing Amount", new[] { "Healing", "how much does it heal?" } }, { "Healing", new[] { "Healing", "how much does it heal?" } }, { "Duration", new[] { "Duration", "how long does it last?" } }, { "Ability Duration", new[] { "Duration", "how long does it last?" } } };
            foreach (var h in heroes) foreach (var a in J.A(J.G(h.Raw, "off"), "skills"))
            {
                string n = J.S(a, "n"), k = J.S(a, "k"); if (n == "") continue; if (!(J.G(a, "team") is bool && (bool)J.G(a, "team"))) l.Add(new Fact206 { Id = h.Id + "|" + n + "|whose", Kind = "Whose", Hero = h.Id, Ask = "Whose ability is \"" + n + "\"?", Answer = h.Name });
                foreach (var r in J.A(a, "st").Select(J.Arr).Where(r => r.Length == 2)) { string lab = Convert.ToString(r[0], CultureInfo.InvariantCulture), unit; string[] kd; double v; if (!kinds.TryGetValue(lab, out kd) || !FactValue206(Convert.ToString(r[1], CultureInfo.InvariantCulture), out v, out unit)) continue; l.Add(new Fact206 { Id = h.Id + "|" + n + "|" + lab, Kind = kd[0], Hero = h.Id, Unit = unit, V = v, Ask = h.Name + (k != "" ? " · " + k : "") + " · " + n + ": " + kd[1], Answer = FactText206(v, unit) }); }
            }
            var tu = J.G(J.G(D, "teamUps"), "rows") as Dictionary<string, object>; if (tu != null) foreach (var r in tu.Values) { var ids = J.A(r, "heroes").Select(x => Get(Convert.ToString(x, CultureInfo.InvariantCulture))).Where(x => x != null).ToList(); if (ids.Count == 2) l.Add(new Fact206 { Id = "pair|" + J.S(r, "n"), Kind = "Pair", Hero = ids[1].Id, Ask = "Who shares the team-up \"" + J.S(r, "n") + "\" with " + ids[0].Name + "?", Answer = ids[1].Name }); }
            for (int i = 0; i < Sense302.All.Length; i++) { var q = Sense302.All[i]; l.Add(new Fact206 { Id = "sense|" + q[0], Kind = "Sense", Hero = "", Unit = "", Ask = q[0], Answer = q[1], Wrong = new[] { q[2], q[3], q[4] }, Why = q[5] }); }   // 3.0.2 (Sense302.cs)
            facts206 = l.GroupBy(f => f.Id).Select(q => q.First()).ToList(); factsFor206 = D; return facts206;
        }
        static string FactText206(double v, string unit) { return v.ToString("0.##", CultureInfo.InvariantCulture) + (unit == "" ? "" : unit == "/s" ? " per second" : unit == "%" ? "%" : " " + unit); }
        // the next question: what you got wrong comes back up to 7 times as often, and once less for each right answer
        internal static Fact206 PickFact206(List<Fact206> l, IDictionary<string, object> miss, Random rnd)
        {
            if (l.Count == 0) return null; Func<Fact206, double> w = f => { double m = miss == null ? 0 : J.N(miss, f.Id); return 1 + (m > 0 ? Math.Min(3, m) * l.Count / 20.0 + Math.Min(3, m) : 0); }; double at = rnd.NextDouble() * l.Sum(w); foreach (var f in l) { at -= w(f); if (at <= 0) return f; } return l[l.Count - 1];
        }
        internal string[] FactOptions206(Fact206 f, List<Fact206> all, Random rnd)
        {
            if (f.Wrong != null) return f.Wrong.Concat(new[] { f.Answer }).OrderBy(x => rnd.Next()).ToArray();
            var names = f.Kind == "Whose" || f.Kind == "Pair"; List<string> wrong; if (names) { var me = Get(f.Hero); var other = heroes.Where(h => h.Name != f.Answer && !f.Ask.Contains(h.Name)).ToList(); wrong = other.Where(h => me != null && h.Role == me.Role).OrderBy(h => rnd.Next()).Concat(other.OrderBy(h => rnd.Next())).Select(h => h.Name).Distinct().Take(3).ToList(); return wrong.Concat(new[] { f.Answer }).OrderBy(x => rnd.Next()).ToArray(); }
            var vs = all.Where(x => x.Kind == f.Kind && x.Unit == f.Unit && x.V != f.V).Select(x => x.V).Distinct().OrderBy(v => Math.Abs(v - f.V)).Take(6).OrderBy(v => rnd.Next()).Take(3).Concat(new[] { f.V }).OrderBy(v => v).ToList(); return vs.Select(v => FactText206(v, f.Unit)).ToArray();
        }
        Dictionary<string, object> QuizMiss206 { get { var d = J.G(state, "quizMiss") as Dictionary<string, object>; if (d == null) state["quizMiss"] = d = new Dictionary<string, object>(); return d; } }
        internal static void QuizMark206(Dictionary<string, object> miss, string id, bool ok) { double m = J.N(miss, id); if (double.IsNaN(m)) m = 0; m = ok ? m - 1 : Math.Min(3, m + 2); if (m <= 0) miss.Remove(id); else miss[id] = m; }
        string quizKind206 = "";
        FrameworkElement TrainerCard206()
        {
            var host = new StackPanel { Tag = "guide:trainer206" }; Action draw = null; draw = () =>
            {
                host.Children.Clear(); host.Children.Add(U.Section("Trainer")); var kinds = U.Wrap(); kinds.Margin = new Thickness(0, 0, 0, 6); foreach (var k in QuizKinds206) { string key = k[0]; var b = U.SubTab(k[1], quizKind206 == key, () => { quizKind206 = key; draw(); }, 11); b.Tag = "trainer:kind:" + key; kinds.Children.Add(b); } host.Children.Add(kinds);
                var all = Facts206(); var l = all.Where(f => quizKind206 == "" || f.Kind == quizKind206).ToList(); Fact206 q = null; string[] op = null; for (int i = 0; i < 12 && (op == null || op.Length != 4 || op.Distinct().Count() != 4); i++) { q = PickFact206(l, QuizMiss206, quizRnd206); if (q == null) break; op = FactOptions206(q, all, quizRnd206); }
                if (q == null || op == null || op.Length != 4) { host.Children.Add(U.T("Needs the hero pages: press Update at the top once.", 13, P.Dim)); return; }
                var t = U.T(q.Ask, 14, P.Text, FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center; t.Tag = "trainer:q"; var hero = Get(q.Hero); if (hero != null && q.Kind != "Whose" && q.Kind != "Pair") { var r0 = U.Cols(-40, 1); r0.Children.Add(U.At(U.Avatar(hero, 30), 0)); r0.Children.Add(U.At(t, 1)); r0.Margin = new Thickness(0, 4, 0, 6); host.Children.Add(r0); } else { t.Margin = new Thickness(0, 4, 0, 6); host.Children.Add(t); }
                var res = U.T(quizTotal206 > 0 ? quizRight206 + " of " + quizTotal206 + " right" : "Pick an answer. What you get wrong comes back more often.", 12.5, P.Dim); res.Tag = "trainer:result"; res.TextWrapping = TextWrapping.Wrap; var row = U.Wrap(); row.Margin = new Thickness(0, 0, 0, 4); bool answered = false;
                for (int i = 0; i < 4; i++) { string o = op[i]; var b = U.Button(o, () => { if (answered) return; answered = true; quizTotal206++; bool ok = o == q.Answer; if (ok) quizRight206++; QuizMark206(QuizMiss206, q.Id, ok); SaveState(); res.Text = (ok ? "Right: " : "No, it's ") + q.Answer + ".  " + quizRight206 + " of " + quizTotal206 + " right" + (q.Why == "" ? "" : "\n" + q.Why); res.Foreground = ok ? (Brush)P.Green : P.Orange; }); b.Tag = "trainer:a" + i; row.Children.Add(b); }
                host.Children.Add(row); host.Children.Add(res); var nx = U.Button("Next", () => draw()); nx.Tag = "trainer:next"; var nr = U.Row(nx); nr.Margin = new Thickness(0, 6, 0, 0); int left = QuizMiss206.Count; if (left > 0) { var lt = U.T(left + (left == 1 ? " answer" : " answers") + " to practise", 12, P.Dim); lt.VerticalAlignment = VerticalAlignment.Center; lt.Margin = new Thickness(10, 0, 0, 0); nr.Children.Add(lt); } host.Children.Add(nr);
            }; draw(); return U.Card(host);
        }

        // ------------------------------------------------------------ the season as cards
        internal class Slide206 { public string Top = "", Big = "", Sub = "", Hero = ""; }
        internal List<Slide206> SeasonSlides206(object w)
        {
            var l = new List<Slide206>(); double g = J.N(w, "g"); if (!(g > 0)) return l; Action<string, string, string, string> add = (t, b, s, h) => l.Add(new Slide206 { Top = t, Big = b, Sub = s, Hero = h }); Func<double, string> n = v => Num(v, "0"); string se = J.S(w, "season"); add(se, n(g) + (g == 1 ? " game" : " games"), n(J.N(w, "w")) + " won, " + n(J.N(w, "l")) + " lost", ""); double h1 = J.N(w, "h"); if (h1 > 0) add("Time in matches", Num(h1, "0.#") + " hours", Num(h1 * 60 / g, "0.#") + " minutes a game", "");
            var top = J.A(w, "heroes").FirstOrDefault(); if (top != null && Get(J.S(top, "id")) != null) add("Your hero", Get(J.S(top, "id")).Name, n(J.N(top, "g")) + " games, " + n(J.N(top, "wr")) + "% won", J.S(top, "id")); double st = J.N(J.G(w, "streak"), "w"); if (st > 1) add("Best run", n(st) + " wins in a row", "until " + WrDate(J.N(J.G(w, "streak"), "wAt")), "");
            var b1 = J.G(w, "top"); if (b1 != null && Get(J.S(b1, "h")) != null) add("Best game", n(J.N(b1, "k")) + " / " + n(J.N(b1, "d")) + " / " + n(J.N(b1, "a")), Get(J.S(b1, "h")).Name + (J.S(b1, "map") == "" ? "" : ", " + MapName(J.S(b1, "map"))) + ", " + WrDate(J.N(b1, "t")) + ", Impact Score " + n(J.N(b1, "s")), J.S(b1, "h")); double mv = J.N(w, "mvp"); if (mv > 0) add("MVP or SVP", n(mv) + (mv == 1 ? " time" : " times"), "best of your team in " + n(100 * mv / g) + "% of your games", "");
            var mb = J.G(w, "mapBest"); if (mb != null) add("Best map", MapName(J.S(mb, "n")), n(J.N(mb, "wr")) + "% won in " + n(J.N(mb, "g")) + " games", ""); return l;
        }
        // one card, 600 by 600; the last is a summary of all. No player name on any of them
        internal FrameworkElement SlideCard206(List<Slide206> l, int i, string season)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(44) }; Action<string, double, Brush, FontWeight, double> t = (x, size, b, fw, top) => { var e = U.T(x, size, b, fw, true); e.TextWrapping = TextWrapping.Wrap; e.TextAlignment = TextAlignment.Center; e.HorizontalAlignment = HorizontalAlignment.Center; e.Margin = new Thickness(0, top, 0, 0); s.Children.Add(e); };
            if (i < l.Count) { var q = l[i]; var h = q.Hero == "" ? null : Get(q.Hero); if (h != null) { var a = U.Avatar(h, 150); a.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(a); } t(q.Top, 22, P.Dim, FontWeights.SemiBold, h != null ? 18 : 0); t(q.Big, 52, P.Yellow, FontWeights.Bold, 10); t(q.Sub, 20, P.Text, FontWeights.Normal, 14); }
            else { t(season, 30, P.Yellow, FontWeights.Bold, 0); foreach (var q in l) { t(q.Top == season ? q.Big : q.Top + ": " + q.Big, 18, P.Text, FontWeights.SemiBold, 14); t(q.Sub, 13, P.Dim, FontWeights.Normal, 1); } }
            var g = new Grid { Width = 600, Height = 600, Background = P.G(90, "#1A1D23", "#0B0C0F") }; g.Children.Add(s); var by = U.T("Timestream", 13, P.Dim2); by.HorizontalAlignment = HorizontalAlignment.Right; by.VerticalAlignment = VerticalAlignment.Bottom; by.Margin = new Thickness(0, 0, 18, 14); g.Children.Add(by); return g;
        }
        internal static byte[] Png206(FrameworkElement el) { el.Measure(new Size(600, 600)); el.Arrange(new Rect(0, 0, 600, 600)); el.UpdateLayout(); var bmp = new RenderTargetBitmap(1200, 1200, 192, 192, PixelFormats.Pbgra32); bmp.Render(el); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); } }
        void OpenSeasonCards206(object w)
        {
            var l = SeasonSlides206(w); if (l.Count < 2 || SelfTest) return; string season = J.S(w, "season"); int at = 0; StackPanel body; var win = MakeDialog(this, "Your season", season, 560, out body); var host = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true }; var note = U.T("", 12.5, P.Dim); note.Margin = new Thickness(0, 8, 0, 0); note.TextWrapping = TextWrapping.Wrap; Action draw = () => { host.Child = new Viewbox { Child = SlideCard206(l, at, season), Stretch = Stretch.Uniform }; note.Text = at < l.Count ? "Card " + (at + 1) + " of " + (l.Count + 1) : "The whole season on one card"; }; Action<int> go = d => { at = (at + d + l.Count + 1) % (l.Count + 1); draw(); };
            U.Click(host, () => go(1)); var row = U.Wrap(); row.Margin = new Thickness(0, 12, 0, 0); row.Children.Add(U.Button("Back", () => go(-1))); row.Children.Add(U.Button("Next", () => go(1), true)); row.Children.Add(U.Button("Save this card as a picture…", () => { var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Picture (*.png)|*.png", FileName = "Timestream " + season.Replace(":", "") + " " + (at < l.Count ? (at + 1).ToString(CultureInfo.InvariantCulture) : "all") + ".png" }; if (dlg.ShowDialog(win) != true) return; try { File.WriteAllBytes(dlg.FileName, Png206(SlideCard206(l, at, season))); note.Text = "Saved. It has no player name on it."; } catch (Exception ex) { note.Text = "Couldn't save it: " + ex.Message; } })); body.Children.Add(host); body.Children.Add(row); body.Children.Add(note); draw(); win.PreviewKeyDown += (s0, e0) => { if (e0.Key == System.Windows.Input.Key.Right) { go(1); e0.Handled = true; } else if (e0.Key == System.Windows.Input.Key.Left) { go(-1); e0.Handled = true; } }; win.ShowDialog();
        }

        // ------------------------------------------------------------ your crosshair codes
        List<object> Crosshairs206() { return J.A(state, "crosshairs").Where(c => J.S(c, "c") != "").ToList(); }
        internal static string CrosshairWhy206(string code, IEnumerable<object> have) { code = (code ?? "").Trim(); return code == "" ? "Paste a crosshair code first." : code.Length > 400 || code.Any(char.IsControl) ? "That doesn't look like a crosshair code." : have.Any(c => J.S(c, "c") == code) ? "You already saved this code." : ""; }
        FrameworkElement CrosshairCard206(Hero h)
        {
            var s = new StackPanel { Tag = "hero:crosshairs" }; s.Children.Add(U.Section("Crosshairs")); var all = Crosshairs206(); var l = all.Where(c => J.S(c, "h") == "" || J.S(c, "h") == h.Id).ToList(); if (l.Count == 0) s.Children.Add(Line206("Keep your own crosshair codes here. Copy the code from the game's crosshair settings, or from a page you like, and paste it below.", 12.5, P.Dim));
            foreach (var c in l) { var it = c; var r = U.Cols(1, 1.4, -82, -82); r.Children.Add(Cell206(J.S(c, "n") + (J.S(c, "h") == "" ? "" : " · " + h.Name), P.Text, 0, false, true)); r.Children.Add(Cell206(J.S(c, "c"), P.Dim, 1, false)); var cp = U.Button("Copy", () => { if (SelfTest) return; try { Clipboard.SetText(J.S(it, "c")); SetStatus("Crosshair code copied."); } catch { SetStatus("The clipboard is busy, try again."); } }); r.Children.Add(U.At(cp, 2)); var rm = U.Button("Remove", () => { if (SelfTest) return; if (MessageBox.Show(this, "Remove \"" + J.S(it, "n") + "\"?", "Timestream", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; state["crosshairs"] = Crosshairs206().Where(x => J.S(x, "c") != J.S(it, "c")).ToArray(); SaveState(); Show("heroes"); }); r.Children.Add(U.At(rm, 3)); s.Children.Add(HoverRow(r)); }
            var name = new TextBox { MaxLength = 40 }; var code = new TextBox { MaxLength = 500 }; var note = U.T("", 12, P.Orange); Action<bool> save = only => { string why = CrosshairWhy206(code.Text, Crosshairs206()); if (why != "") { note.Text = why; return; } if (SelfTest) return; string n = name.Text.Trim(); state["crosshairs"] = Crosshairs206().Concat(new object[] { M206("n", n == "" ? "Crosshair " + (Crosshairs206().Count + 1) : n, "c", code.Text.Trim(), "h", only ? h.Id : "") }).ToArray(); SaveState(); Show("heroes"); };
            var g = U.Cols(1, 1.8); g.Margin = new Thickness(0, 8, 0, 0); Action<TextBox, string, int> f = (tb, lab, col) => { var x = U.Col(U.T(lab, 11.5, P.Dim), U.Field(tb)); x.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(U.At(x, col)); }; f(name, "Name", 0); f(code, "Code", 1); s.Children.Add(g); var bs = U.Wrap(); bs.Margin = new Thickness(0, 8, 0, 0); bs.Children.Add(U.Button("Save for " + h.Name, () => save(true))); bs.Children.Add(U.Button("Save for every hero", () => save(false))); s.Children.Add(bs); s.Children.Add(note); return U.Card(s);
        }

        // ------------------------------------------------------------ stream overlay: a small page on this PC that OBS shows as a browser source
        string OverlayPath206 { get { return System.IO.Path.Combine(root, "data", "overlay.html"); } }
        bool OverlayOn206 { get { return J.G(cfg, "stream_overlay") is bool && (bool)J.G(cfg, "stream_overlay"); } }
        internal static string OverlayHtml206(List<One206> games, string rank, Func<string, string> hero, DateTime now)
        {
            Func<string, string> e = System.Net.WebUtility.HtmlEncode; var t = games.Where(g => UnixToLocal(g.T).Date == now.Date).OrderBy(g => g.T).ToList(); int w = t.Count(g => g.Out == "win"), l = t.Count(g => g.Out == "loss"); int run = 0; string last = ""; foreach (var g in games.Where(g => g.Out == "win" || g.Out == "loss").OrderBy(g => g.T)) { run = g.Out == last ? run + 1 : 1; last = g.Out; } var lg = games.OrderBy(g => g.T).LastOrDefault(); var b = new StringBuilder();
            b.Append("<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"refresh\" content=\"10\"><title>Timestream overlay</title><style>body{margin:0;background:transparent;font-family:'Segoe UI',sans-serif;color:#f2f3f5}.b{display:inline-flex;gap:26px;padding:12px 20px;border-radius:12px;background:rgba(12,13,16,.78)}.k{font-size:12px;color:#a9afba}.v{font-size:22px;font-weight:600;white-space:nowrap}.w{color:#4ccb92}.l{color:#f2636f}</style></head><body><div class=\"b\">"); Action<string, string> cell = (k, v) => b.Append("<div><div class=\"k\">" + e(k) + "</div><div class=\"v\">" + v + "</div></div>");
            cell("Today", "<span id=\"d\" data-day=\"" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\"><span class=\"w\">" + w + "</span> - <span class=\"l\">" + l + "</span></span>"); if (rank != "") cell("Rank", e(rank)); if (run > 1) cell("Streak", "<span class=\"" + (last == "win" ? "w" : "l") + "\">" + run + (last == "win" ? " wins" : " losses") + "</span>"); if (lg != null) cell("Last game", e(hero(lg.Hero)) + " " + Num(lg.K, "0") + "/" + Num(lg.D, "0") + "/" + Num(lg.A, "0"));
            b.Append("</div><script>var d=document.getElementById('d'),n=new Date(),s=n.getFullYear()+'-'+('0'+(n.getMonth()+1)).slice(-2)+'-'+('0'+n.getDate()).slice(-2);if(d.getAttribute('data-day')!==s)d.innerHTML='<span class=\"w\">0</span> - <span class=\"l\">0</span>';</script></body></html>"); return b.ToString();
        }
        void WriteOverlay206()
        {
            if (SelfTest || !OverlayOn206) return; try { string h = OverlayHtml206(AllGames206(), RankNow205(), HeroNameOf, DateTime.Now), tmp = OverlayPath206 + ".tmp"; File.WriteAllText(tmp, h, new UTF8Encoding(false)); if (File.Exists(OverlayPath206)) File.Delete(OverlayPath206); File.Move(tmp, OverlayPath206); } catch (Exception ex) { HookError("overlay", ex); }
        }
        void OpenOverlay206()
        {
            if (SelfTest) return; StackPanel body; var win = MakeDialog(this, "Stream overlay", "For OBS or any streaming app on this PC", 540, out body); body.Children.Add(Line206("A small bar with today's wins and losses, your rank, your streak and your last game. Your name is not on it. Timestream keeps it up to date after each match; nothing is uploaded.", 13, P.Text)); body.Children.Add(Line206("In OBS: add a source, pick Browser, tick Local file and choose the file below. Width 700, height 90.", 13, P.Text, 8)); var path = Line206("", 12, P.Dim, 8); body.Children.Add(path); var row = U.Wrap(); row.Margin = new Thickness(0, 12, 0, 0); body.Children.Add(row); Action draw = null;
            draw = () => { row.Children.Clear(); path.Text = OverlayOn206 ? OverlayPath206 : "The overlay is off."; row.Children.Add(U.Button(OverlayOn206 ? "Turn off" : "Turn on", () => { bool on = !OverlayOn206; cfg["stream_overlay"] = on; try { WriteCfg(); if (on) WriteOverlay206(); else if (File.Exists(OverlayPath206)) File.Delete(OverlayPath206); } catch (Exception ex) { path.Text = "Couldn't change it: " + ex.Message; return; } draw(); }, !OverlayOn206)); if (OverlayOn206) { row.Children.Add(U.Button("Copy the file's place", () => { try { Clipboard.SetText(OverlayPath206); path.Text = OverlayPath206 + "  (copied)"; } catch { } })); row.Children.Add(U.Button("Look at it", () => Open(OverlayPath206))); } }; draw(); win.ShowDialog();
        }

        void Extra206SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            step("2.1 our tier list and team-ups: few games are held back, letters go by distance from the middle, pairs against their heroes' usual", () =>
            {
                eq("many games", Num(Tiers206.Score(55, 0, 0, 98000), "0.0"), "4.9"); eq("few games", Num(Tiers206.Score(60, 0, 0, 100), "0.0"), "0.5"); eq("pick and ban are capped", Tiers206.Score(50, 90, 90, 5000), 3); eq("unknown", Tiers206.Score(double.NaN, 1, 1, 1), double.NaN); eq("letters", string.Join("", Tiers206.Make(new[] { 5.0, 2, 0, -2, -5 }.Select(v => new Tiers206.Row { Score = v })).Select(r => r.Tier)), "SABCD");
                var p = PairLifts206(new object[] { M206("n", "x", "wr", 60, "m", 500, "heroes", new object[] { "1", "2" }), M206("n", "few", "wr", 90, "m", 10, "heroes", new object[] { "1", "2" }), M206("n", "unknown", "wr", 60, "m", 500, "heroes", new object[] { "1", "9" }) }, id => id == "1" ? 50 : id == "2" ? 54 : double.NaN); eq("pairs", p.Count + " " + p[0].Lift, "1 8");
                if (heroes.Count > 40) { var own = OwnTierList206(); if (own == null || TeamUpLift206() == null || TierPick206() == null) throw new Exception("a part is missing"); own.Measure(new Size(600, 5000)); own.Arrange(new Rect(0, 0, 600, 5000)); }
            });
            step("2.1 tier letters: every hero has ours, they match our list at every rank, RivalsVision's only under its own button, and back again", () =>
            {
                if (heroes.Count < 40) return; if (heroes.Count(h => h.Tier != "") < 40) throw new Exception("letters missing"); var kb = byId; try { byId = new Dictionary<string, Hero>(); SetTiers206(); } finally { byId = kb; } if (heroes.Count(h => h.Tier != "") < 40) throw new Exception("letters missing at start"); string kr = statRank; object kt = J.G(state, "tierList"); try
                {
                    foreach (var rk in new[] { "all", "gold", "platinum", "diamond" }) { statRank = rk; ApplyRank(); if (!ownLetters206) throw new Exception("not ours at " + rk); foreach (var r in OwnTiers206()) if (Get(r.Id).Tier != r.Tier) throw new Exception(rk + ": " + Get(r.Id).Name + " " + Get(r.Id).Tier + ", list says " + r.Tier); if (heroes.Any(h => h.Tier != "" && !"SABCD".Contains(h.Tier))) throw new Exception("a letter that isn't ours"); }
                    var mine = string.Join(",", heroes.Select(h => h.Tier)); var theirs = string.Join(",", heroes.Select(h => h.TierRv)); if (mine == theirs) throw new Exception("both lists are the same"); string seen = ""; Func<FrameworkElement> look = () => { seen = string.Join(",", heroes.Select(h => h.Tier)); return null; };
                    state["tierList"] = "rv"; ByShownTiers206(look); eq("under their button", seen, theirs); eq("after it", string.Join(",", heroes.Select(h => h.Tier)), mine); state["tierList"] = "own"; ByShownTiers206(look); eq("under ours", seen, mine);
                    var rates = heroes.ToDictionary(h => h, h => h.G); try { foreach (var h in heroes) h.G = 0; SetTiers206(); eq("no rates", ownLetters206 + string.Join(",", heroes.Select(h => h.Tier)), "False" + theirs); } finally { foreach (var kv in rates) kv.Key.G = kv.Value; }
                }
                finally { statRank = kr; if (kt == null) ((IDictionary<string, object>)state).Remove("tierList"); else state["tierList"] = kt; ApplyRank(); }
            });
            step("2.1 first start: Home says Rival until your name is known, with and without a UID, and your own name after", () =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                Func<string> name = () => { Show("home"); return all((DependencyObject)Content).OfType<TextBlock>().First(x => Equals(x.Tag, "home:name")).Text; };
                AsNew206(() => eq("no UID", name(), "Rival"), false); AsNew206(() => eq("still loading", name(), "Rival"), true); string own = StripSiteName(J.S(J.G(D, "player"), "name")); if (own != "") eq("own name", name() == own, true);
            });
            step("2.1 trainer: values are read safely, every kind gives four different answers with the right one, misses come back", () =>
            {
                double v; string u; eq("read", string.Join(" ", new[] { "10s", "85 health per round", "250/s", "24 damage per round, for a total of 72 damage", "Yes", "0" }.Select(x => FactValue206(x, out v, out u) ? v + u : "-")), "10s 85 250/s - - -"); var miss = new Dictionary<string, object>(); QuizMark206(miss, "a", false); eq("miss", J.N(miss, "a"), 2); QuizMark206(miss, "a", true); QuizMark206(miss, "a", true); eq("learned", miss.Count, 0);
                var rnd = new Random(4); var two = Enumerable.Range(0, 100).Select(i => new Fact206 { Id = "f" + i }).ToList(); miss["f7"] = 3.0; eq("asked more often", Enumerable.Range(0, 2000).Count(i => PickFact206(two, miss, rnd).Id == "f7") > 200, true);
                var all = Facts206(); if (heroes.Count > 40) foreach (var k in QuizKinds206.Skip(1)) { var l = all.Where(f => f.Kind == k[0]).ToList(); if (l.Count < 10) throw new Exception("too few questions: " + k[0] + " " + l.Count); int bad = 0; for (int i = 0; i < 60; i++) { var f = l[rnd.Next(l.Count)]; var op = FactOptions206(f, all, rnd); if (op.Length != 4 || op.Distinct().Count() != 4) bad++; else if (!op.Contains(f.Answer)) throw new Exception("right answer missing: " + f.Ask); } if (bad > 20) throw new Exception("questions without four answers: " + k[0] + " " + bad); }
            });
            step("2.1 players to watch: every link is a YouTube or Twitch page, every hero id exists, other links are refused", () =>
            {
                eq("sites", string.Join("|", new[] { "https://www.youtube.com/@a", "https://www.twitch.tv/a", "http://twitch.tv/a", "https://twitch.tv.evil.com/a", "file:///c:/x", "" }.Select(CreatorLink206)), "YouTube|Twitch||||"); var all = Creators() as Dictionary<string, object>; if (all == null) throw new Exception("no list");
                foreach (var kv in all.Where(k => k.Key != "about" && k.Key != "checked")) { if (heroes.Count > 40 && Get(kv.Key) == null) throw new Exception("unknown hero " + kv.Key); foreach (var c in J.Arr(kv.Value)) { var l = new[] { J.S(c, "u"), J.S(c, "yt"), J.S(c, "tw") }.Where(u => u != "").ToList(); if (J.S(c, "n") == "" || l.Count == 0 || l.Any(u => CreatorLink206(u) == "")) throw new Exception("bad entry for " + kv.Key + ": " + J.S(c, "n")); } }
            });
            step("2.1 season cards, crosshairs and the stream overlay: right text, no name, a real picture", () =>
            {
                string h = heroes.Count > 0 ? heroes[0].Id : ""; var w = M206("season", "Season X", "g", 10, "w", 6, "l", 4, "h", 2.0, "mvp", 2, "heroes", new object[] { M206("id", h, "g", 7, "wr", 57.1) }, "streak", M206("w", 3, "wAt", 1797000000)); var l = SeasonSlides206(w); if (heroes.Count > 0) eq("cards", string.Join("|", l.Select(x => x.Big)), "10 games|2 hours|" + heroes[0].Name + "|3 wins in a row|2 times"); eq("empty season", SeasonSlides206(M206("g", 0)).Count, 0);
                var png = Png206(SlideCard206(l, l.Count, "Season X")); if (png.Length < 5000 || png[1] != 'P') throw new Exception("no picture"); eq("codes", string.Join("|", new[] { CrosshairWhy206(" ", new object[0]) != "", CrosshairWhy206("abc", new object[0]) != "", CrosshairWhy206("abc", new object[] { M206("c", "abc") }) != "" }), "True|False|True"); if (heroes.Count > 0 && CrosshairCard206(heroes[0]) == null) throw new Exception("no crosshair card");
                var now = DateTime.Now; double t = (now.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; string o = OverlayHtml206(new List<One206> { new One206 { T = t - 200000, Out = "win" }, new One206 { T = t - 2, Out = "win" }, new One206 { T = t - 1, Out = "win", Hero = "1", K = 5, D = 1, A = 2 } }, "Gold <I>", x => "A&B", now); foreach (var x in new[] { "Gold &lt;I&gt;", "A&amp;B 5/1/2", "3 wins" }) if (!o.Contains(x)) throw new Exception("overlay without " + x);
            });
        }
    }
}
