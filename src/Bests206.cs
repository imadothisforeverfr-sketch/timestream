// Timestream 2.1: your numbers over every saved game. Bests, the activity calendar, your record by map / party / team-up / line-up, and the per-hero part.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// One206 is one game whatever it came from: the match list, the saved scoreboard line, your collector or a replay file. A better source fills
// what the others lack. Places ("3rd best of 51") are only ever among your own games.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RivalsCompanion
{
    internal class One206
    {
        public string Id = "", Hero = "", Map = "", Mode = "", Out = ""; public double T = double.NaN, K = double.NaN, D = double.NaN, A = double.NaN, Dur = double.NaN, Ie = double.NaN, Dmg = double.NaN, Heal = double.NaN; public object Row; public object[] Lobby = new object[0], Bans = new object[0];
        double Per(double v) { return MainWindow.Per10(v, Dur); }
        bool Long { get { return Dur >= 300; } }   // a two-minute game would lead every per-10 list
        internal class Measure { public string Key, Label, Fmt; public bool Low; public Func<One206, double> Of; }
        internal static readonly Measure[] All =
        {
            new Measure { Key = "impact", Label = "Impact Score", Fmt = "0", Of = g => g.Ie }, new Measure { Key = "kills", Label = "kills", Fmt = "0", Of = g => g.K }, new Measure { Key = "assists", Label = "assists", Fmt = "0", Of = g => g.A },
            new Measure { Key = "kda", Label = "KDA", Fmt = "0.0", Of = g => double.IsNaN(g.K + g.A + g.D) ? double.NaN : (g.K + g.A) / Math.Max(1, g.D) }, new Measure { Key = "dmg", Label = "damage", Fmt = "#,0", Of = g => g.Dmg }, new Measure { Key = "heal", Label = "healing", Fmt = "#,0", Of = g => g.Heal >= 2000 ? g.Heal : double.NaN },
            new Measure { Key = "dmg10", Label = "damage per 10 min", Fmt = "#,0", Of = g => g.Long ? g.Per(g.Dmg) : double.NaN }, new Measure { Key = "heal10", Label = "healing per 10 min", Fmt = "#,0", Of = g => g.Long && g.Heal >= 2000 ? g.Per(g.Heal) : double.NaN }, new Measure { Key = "d10", Label = "deaths per 10 min", Fmt = "0.0", Low = true, Of = g => g.Long ? g.Per(g.D) : double.NaN }
        };
        internal static bool Has(double v, Measure m) { return !double.IsNaN(v) && !double.IsInfinity(v) && (m.Low || v > 0); }
        // your place with this game among the given ones, 1 = best; ties share the better place. of = how many have the number
        internal static int Place(IEnumerable<One206> games, One206 g, Measure m, out int of)
        {
            double v = m.Of(g); var l = games.Select(m.Of).Where(x => Has(x, m)).ToList(); of = l.Count; return Has(v, m) ? 1 + l.Count(x => m.Low ? x < v - 1e-9 : x > v + 1e-9) : 0;
        }
        // the longest run of one result, oldest game first; a game without a result doesn't end it
        internal static int Longest(IEnumerable<One206> games, string result) { int best = 0, now = 0; foreach (var g in games.Where(g => g.Out == "win" || g.Out == "loss").OrderBy(g => g.T)) { now = g.Out == result ? now + 1 : 0; best = Math.Max(best, now); } return best; }
        // vanguards-duelists-strategists of one side; "" unless all six are known
        internal static string LineUp(object[] lobby, double side, Func<string, string> role)
        {
            var r = lobby.Where(p => J.N(p, "s") == side).Select(p => J.A(p, "h").Select(h => role(Convert.ToString(h, CultureInfo.InvariantCulture))).FirstOrDefault() ?? "").ToList();
            return r.Count != 6 || r.Any(x => x != "Vanguard" && x != "Duelist" && x != "Strategist") ? "" : r.Count(x => x == "Vanguard") + "-" + r.Count(x => x == "Duelist") + "-" + r.Count(x => x == "Strategist");
        }
    }

    public partial class MainWindow
    {
        List<One206> ones206; object onesFor206; DateTime onesAt206;
        internal List<One206> AllGames206()
        {
            if (ones206 != null && ReferenceEquals(onesFor206, D) && (DateTime.Now - onesAt206).TotalSeconds < 5) return ones206;
            ones206 = MakeGames206(J.A(J.G(D, "player"), "recent"), MatchStats(), OwnGames206()); onesFor206 = D; onesAt206 = DateTime.Now; return ones206;
        }
        internal static List<One206> MakeGames206(object[] recent, object stats, List<You206.Game> own)
        {
            var l = new List<One206>(); Action<object, One206> line = (o, g) => { Func<string, double, double> f = (k, was) => { double v = J.N(o, k); return double.IsNaN(v) || v < 0 ? was : v; }; g.Dmg = f("dmg", g.Dmg); g.Heal = f("heal", g.Heal); };
            foreach (var m in recent) { string id = J.S(m, "id"); if (id == "" || IsGrindMode(J.S(m, "mode"))) continue; var g = new One206 { Id = id, Hero = H4(J.S(m, "h")), Map = J.S(m, "map"), Mode = J.S(m, "mode"), Out = J.S(m, "out"), T = J.N(m, "t"), K = J.N(m, "k"), D = J.N(m, "d"), A = J.N(m, "a"), Dur = J.N(m, "dur"), Ie = J.N(m, "ie"), Row = m }; line(J.G(J.G(stats, id), "me"), g); l.Add(g); }
            foreach (var o in own)
            {
                var g = l.FirstOrDefault(x => x.Id == o.Id) ?? l.FirstOrDefault(x => x.Hero == H4(o.Hero) && Math.Abs(x.T - o.T) <= 120); if (IsGrindMode(o.Mode)) continue;
                if (g == null) l.Add(g = new One206 { Id = o.Id, Hero = H4(o.Hero), Map = o.Map, Mode = o.Mode, Out = o.Won == true ? "win" : o.Won == false ? "loss" : "", T = o.T, K = o.Num("k"), D = o.Num("d"), A = o.Num("a"), Dur = o.Dur, Ie = o.Score });
                if (double.IsNaN(g.Dmg)) g.Dmg = o.Num("dmg"); if (double.IsNaN(g.Heal)) g.Heal = o.Num("heal"); g.Lobby = J.A(o.Raw, "lob"); g.Bans = J.A(o.Raw, "bn");
            }
            return l.Where(g => !double.IsNaN(g.T)).OrderBy(g => g.T).ToList();
        }
        static string Nth206(int n) { return n + OrdinalSuffix(n); }
        void Open206(FrameworkElement el, string id, string tip) { el.ToolTip = tip; el.Cursor = System.Windows.Input.Cursors.Hand; U.Click(el, () => InspectGame(id, "analysis")); }

        // ------------------------------------------------------------ bests: the game to click
        FrameworkElement BestRows206(List<One206> gs, bool hero)
        {
            var s = new StackPanel(); Func<Grid> cols = () => hero ? U.Cols(1.3, 0.8, 1.5, 0.7) : narrow ? U.Cols(1.3, 0.6, 1.7, 1.3, 0.6) : U.Cols(1.2, 0.8, 1.2, 1.4, 0.7);
            foreach (var m in One206.All)
            {
                var l = gs.Where(g => One206.Has(m.Of(g), m)).ToList(); if (l.Count < 3) continue; var b = m.Low ? l.OrderBy(m.Of).ThenByDescending(g => g.T).First() : l.OrderByDescending(m.Of).ThenByDescending(g => g.T).First(); var r = cols(); int c = 0;
                var what = Cell206(m.Low ? "Fewest " + m.Label : m.Key == "impact" || m.Key == "kda" ? "Best " + m.Label : "Most " + m.Label, P.Dim, c++, false); if (what is TextBlock) ((TextBlock)what).TextWrapping = TextWrapping.Wrap; r.Children.Add(what); r.Children.Add(Cell206(Num(m.Of(b), m.Fmt), P.Text, c++, true, true)); if (!hero) { var hc = HeroCell206(b.Hero); ((FrameworkElement)hc).Margin = new Thickness(18, 0, 0, 0); r.Children.Add(U.At(hc, c++)); }
                var mp = Cell206(b.Map == "" ? "" : MapName(b.Map), P.Dim, c++, false); if (hero) ((FrameworkElement)mp).Margin = new Thickness(18, 0, 0, 0); r.Children.Add(mp); r.Children.Add(Cell206(UnixToLocal(b.T).ToString("MMM d", CultureInfo.InvariantCulture), P.Dim, c)); var row = HoverRow(r); row.Tag = "best:" + m.Key; Open206(row, b.Id, "Best of " + GamesN206(l.Count) + " with this number. Click for the game"); s.Children.Add(row);
            }
            return s.Children.Count == 0 ? null : s;
        }
        List<One206> Picked206() { return AllGames206().Where(g => youHero206 == "" || g.Hero == H4(youHero206)).ToList(); }
        FrameworkElement YouBests206()
        {
            var gs = Picked206(); if (gs.Count < 5) return null; var rows = BestRows206(gs, youHero206 != ""); if (rows == null) return null; int w = One206.Longest(gs, "win"); var s = new StackPanel { Tag = "you:bests" }; s.Children.Add(U.Section("Your bests")); s.Children.Add(Line206("Out of " + GamesN206(gs.Count) + (youHero206 != "" ? " on " + HeroNameOf(youHero206) : "") + ", yours only. " + (w > 1 ? "Longest winning run: " + w + ". " : "") + "Click one for the game.", 12.5, P.Dim, 0)); s.Children.Add(rows); return s;
        }
        // one line on a game's page: where it stands among your games on that hero. Only what is worth saying
        internal string PlaceLine206(string id)
        {
            var all = AllGames206(); var g = all.FirstOrDefault(x => x.Id == id); if (g == null) return ""; var l = all.Where(x => x.Hero == g.Hero).ToList(); if (l.Count < 5) return ""; var says = new List<KeyValuePair<int, string>>();
            foreach (var m in One206.All.Where(m => m.Key != "dmg" && m.Key != "heal")) { int of, p = One206.Place(l, g, m, out of); if (p < 1 || of < 5 || p > Math.Max(1, Math.Min(5, of / 5))) continue; says.Add(new KeyValuePair<int, string>(p, (p == 1 ? "your " : "your " + Nth206(p) + " ") + (m.Low ? "fewest " : m.Key == "impact" || m.Key == "kda" ? "best " : "most ") + m.Label)); }
            return says.Count == 0 ? "" : Cap206(string.Join(", ", says.OrderBy(x => x.Key).Take(3).Select(x => x.Value))) + ", out of " + l.Count + " games on " + HeroNameOf(g.Hero) + ".";
        }

        // ------------------------------------------------------------ calendar: a square per day
        string calDay206 = "";
        FrameworkElement YouCalendar206()
        {
            var gs = Picked206(); if (gs.Count < 3) return null; var days = gs.GroupBy(g => UnixToLocal(g.T).Date).ToDictionary(q => q.Key, q => q.ToList()); DateTime today = DateTime.Now.Date, monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); int weeks = Math.Max(12, Math.Min(narrow ? 26 : 40, (int)Math.Ceiling((monday - days.Keys.Min()).TotalDays / 7) + 1)); DateTime from = monday.AddDays(-7 * (weeks - 1));
            var s = new StackPanel { Tag = "you:calendar" }; s.Children.Add(U.Section("Activity")); int played = days.Keys.Count(d => d >= from); s.Children.Add(Line206("You played on " + (played == 1 ? "1 day" : played + " days") + " since " + (days.Keys.Min() > from ? days.Keys.Min() : from).ToString("MMM d", CultureInfo.InvariantCulture) + ", as far as Timestream has your games. Green = won more than you lost, red = lost more, brighter = more games. Click a day for its games.", 12.5, P.Dim, 0));
            double step = 20; var c = new Canvas { Width = 34 + weeks * step, Height = 18 + 7 * step, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 4) }; foreach (int i in new[] { 0, 2, 4, 6 }) { var t = U.T(new[] { "Mon", "", "Wed", "", "Fri", "", "Sun" }[i], 10, P.Dim2); Canvas.SetTop(t, 19 + i * step); c.Children.Add(t); } int lastM = -1; double lastX = -99;
            for (int w = 0; w < weeks; w++)
            {
                DateTime ws = from.AddDays(7 * w); double x = 34 + w * step; if (ws.Month != lastM && x - lastX >= 30) { var t = U.T(ws.ToString("MMM", CultureInfo.InvariantCulture), 10, P.Dim2); Canvas.SetLeft(t, x); c.Children.Add(t); lastM = ws.Month; lastX = x; }
                for (int i = 0; i < 7; i++)
                {
                    var d = ws.AddDays(i); if (d > today) continue; List<One206> l; days.TryGetValue(d, out l); string key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); int wi = l == null ? 0 : l.Count(g => g.Out == "win"), lo = l == null ? 0 : l.Count(g => g.Out == "loss"); double op = l == null ? 0.05 : Math.Min(1, 0.35 + 0.08 * l.Count);
                    var b = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = P.B(l == null || wi == lo ? "#C9CDD5" : wi > lo ? "#4CCB92" : "#F2636F", op), BorderBrush = P.Yellow, BorderThickness = new Thickness(calDay206 == key ? 2 : 0), ToolTip = d.ToString("ddd, MMM d", CultureInfo.InvariantCulture) + ": " + (l == null ? "no games" : GamesN206(l.Count) + ", " + wi + " won, " + lo + " lost") }; Canvas.SetLeft(b, x); Canvas.SetTop(b, 18 + i * step); c.Children.Add(b);
                    if (l != null) { b.Tag = "cal:" + key; U.Click(b, () => { calDay206 = calDay206 == key ? "" : key; YouRedraw("you"); }); }
                }
            }
            s.Children.Add(new ScrollViewer { Content = c, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            DateTime pick; if (DateTime.TryParseExact(calDay206, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out pick) && days.ContainsKey(pick)) { s.Children.Add(Head206T(pick.ToString("dddd, MMMM d", CultureInfo.InvariantCulture), GamesN206(days[pick].Count))); foreach (var g in days[pick].OrderByDescending(g => g.T).Where(g => g.Row != null).Take(40)) s.Children.Add(GameRow(g.Row, true)); }
            return s;
        }

        // ------------------------------------------------------------ one table: map, party, team-up, line-up
        string recBy206 = "map";
        // the team-ups that were on your side in this game and include your hero
        IEnumerable<string> TeamUpsIn206(One206 g)
        {
            var team = new HashSet<string>(g.Lobby.Where(p => J.N(p, "s") == 1).SelectMany(p => J.A(p, "h").Take(1)).Select(h => H4(Convert.ToString(h, CultureInfo.InvariantCulture)))); var rows = J.G(J.G(D, "teamUps"), "rows") as Dictionary<string, object>; if (rows == null || team.Count < 2) return new string[0];
            return rows.Values.Where(r => { var hs = J.A(r, "heroes").Select(h => H4(Convert.ToString(h, CultureInfo.InvariantCulture))).ToList(); return hs.Count > 1 && hs.Contains(g.Hero) && hs.All(team.Contains); }).Select(r => J.S(r, "n")).Where(n => n != "");
        }
        FrameworkElement YouRecord206()
        {
            var gs = Picked206().Where(g => g.Out == "win" || g.Out == "loss").ToList(); if (gs.Count < 3) return null; if (recBy206 == "ban") gs = gs.Where(g => g.Mode == "Competitive").ToList(); var s = new StackPanel { Tag = "you:record" }; s.Children.Add(U.Section("Your record by")); var tabs = U.Wrap(); tabs.Margin = new Thickness(0, 0, 0, 6);
            foreach (var t in new[] { new[] { "map", "MAP" }, new[] { "party", "PARTY SIZE" }, new[] { "teamup", "TEAM-UP" }, new[] { "lineup", "LINE-UP" }, new[] { "mode", "MODE" }, new[] { "ban", "BANNED HERO" } }) { string k = t[0]; var b = U.SubTab(t[1], recBy206 == k, () => { recBy206 = k; YouRedraw("you"); }, 11); b.Tag = "record:" + k; tabs.Children.Add(b); } s.Children.Add(tabs);
            Func<string, string> role = hid => { var x = Get(hid); return x == null ? "" : x.Role; }; string src = ""; Func<One206, IEnumerable<string>> key = recBy206 == "map" ? g => new[] { g.Map == "" ? "" : MapName(g.Map) } : recBy206 == "mode" ? g => new[] { g.Mode } : recBy206 == "ban" ? g => BansIn303(g).Select(HeroNameOf) : recBy206 == "teamup" ? (Func<One206, IEnumerable<string>>)TeamUpsIn206 : recBy206 == "lineup" ? (Func<One206, IEnumerable<string>>)(g => new[] { One206.LineUp(g.Lobby, 1, role) }) : g => { string p = PartyOf(g.Id, out src); return new[] { !PartyConfirmed(src) || p == "" ? "" : p == "solo" ? "Solo" : p == "duo" ? "Duo" : "Stack of 3 or more" }; };
            var l = gs.SelectMany(g => key(g).Where(k => k != "").Select(k => new { K = k, G = g })).GroupBy(x => x.K).Select(q => new { q.Key, L = q.Select(x => x.G).ToList() }).OrderByDescending(q => q.L.Count).ThenBy(q => q.Key).ToList(); int known = l.SelectMany(q => q.L).Distinct().Count();
            Action bans = () => { var bs = recBy206 == "ban" ? BanSeason303(BanFile303()) : null; if (bs != null) s.Children.Add(bs); };
            if (l.Count == 0) { if (recBy206 == "party") { s.Children.Add(Line206("No game has a party tag you confirmed yet.", 13, P.Dim)); var pb0 = PartyBulk303(); if (pb0 != null) s.Children.Add(pb0); return s; } s.Children.Add(Line206(recBy206 == "ban" ? "Fills in from your ranked games once your collector has read the bans, after the match. None yet. It is new and hasn't seen a real ranked match." : "This needs to know who was on your team. Games from your collector's in-match reading or a replay file have that; none of these do yet" + (recBy206 == "teamup" ? ", or your hero had no partner in them." : "."), 13, P.Dim)); bans(); return s; }
            Func<Grid> cols = () => U.Cols(1.7, 0.6, 0.8, 0.7, 0.8); var h = cols(); int i = 0; foreach (var t in new[] { recBy206 == "lineup" ? "YOUR TEAM" : recBy206 == "map" ? "MAP" : recBy206 == "party" ? "PARTY" : recBy206 == "mode" ? "MODE" : recBy206 == "ban" ? "BANNED" : "TEAM-UP", "GAMES", "RECORD", "WON", "IMPACT" }) { h.Children.Add(CellH206(t, i, i > 0)); i++; } s.Children.Add(HoverRow(h));
            foreach (var q in l.Take(40)) { int w = q.L.Count(g => g.Out == "win"), n = q.L.Count; double pc = 100.0 * w / n, ie = You206.Mean(q.L.Select(g => g.Ie)); bool firm = n >= 5; var r = cols(); r.Children.Add(Cell206(q.Key, P.Text, 0, false)); r.Children.Add(Cell206(n.ToString(CultureInfo.InvariantCulture), P.Dim, 1)); r.Children.Add(Cell206(w + "-" + (n - w), P.Text, 2)); r.Children.Add(Cell206(Num(pc, "0") + "%", !firm ? (Brush)P.Dim : pc >= 55 ? P.Green : pc <= 45 ? P.Red : P.Text, 3, true, firm)); r.Children.Add(Cell206(Num(ie, "0"), double.IsNaN(ie) ? P.Dim : IeBrush(ie), 4)); var row = HoverRow(r); row.Tag = "record:row"; if (recBy206 == "map") { string mp = q.L[0].Map; row.ToolTip = "Open " + q.Key; U.Click(row, () => OpenMap206(mp)); } s.Children.Add(row); }
            if (recBy206 == "lineup")
            {   // the other team's line-up is a result too: theirs won when yours lost
                var both = gs.SelectMany(g => new[] { new { K = One206.LineUp(g.Lobby, 1, role), W = g.Out == "win" }, new { K = One206.LineUp(g.Lobby, 0, role), W = g.Out != "win" } }).Where(x => x.K != "").GroupBy(x => x.K).OrderByDescending(q => q.Count()).Take(4).Select(q => q.Key + " won " + q.Count(x => x.W) + " of " + q.Count()); s.Children.Add(Line206("Numbers are vanguards, duelists, strategists. Both teams counted: " + string.Join(", ", both) + ".", 12.5, P.Dim, 6));
            }
            s.Children.Add(Line206("From " + known + " of " + GamesN206(gs.Count) + " with a result" + (l.Any(q => q.L.Count < 5) ? ". Grey = under 5 games, mostly luck." : "."), 12, P.Dim2, 6)); if (recBy206 == "party") { var pb = PartyBulk303(); if (pb != null) s.Children.Add(pb); } bans(); return s;
        }

        // ------------------------------------------------------------ HEROES: your page for one hero
        FrameworkElement HeroYou206(Hero h)
        {
            var gs = AllGames206().Where(g => g.Hero == H4(h.Id)).ToList(); if (gs.Count < 3) return null; var s = new StackPanel { Tag = "hero:you206" }; s.Children.Add(U.Section("You on " + h.Name)); int w = gs.Count(g => g.Out == "win"), l = gs.Count(g => g.Out == "loss"), run = One206.Longest(gs, "win"); double hrs = gs.Where(g => g.Dur > 0).Sum(g => g.Dur) / 3600; var t = U.Wrap(); t.Children.Add(Tile206("RECORD", w + "-" + l, w > l ? (Brush)P.Green : l > w ? P.Red : P.Text, w + l == 0 ? "" : Num(100.0 * w / (w + l), "0") + "% won")); t.Children.Add(Tile206("LONGEST RUN", run + (run == 1 ? " win" : " wins"), P.Text, "in a row on this hero")); t.Children.Add(Tile206("TIME", Num(hrs, "0.0") + " h", P.Text, GamesN206(gs.Count))); var pls = gs.Select(g => J.N(g.Row, "pl")).Where(v => v >= 1 && v <= 12).ToList(); if (pls.Count >= 3) t.Children.Add(Tile206("AVERAGE PLACE", Num(pls.Average(), "0.0"), P.Text, "of 12, in " + pls.Count + " imported games")); s.Children.Add(t);
            var g2 = narrow ? U.Cols(1) : U.Cols(1, 1); var bests = BestRows206(gs, true); if (bests != null) { var box = new StackPanel { Margin = new Thickness(0, 0, narrow ? 0 : 28, 12) }; box.Children.Add(Head206T("YOUR RECORDS", "click one for the game")); box.Children.Add(bests); g2.Children.Add(U.At(box, 0)); }
            var line = HeroLine206(h, gs); if (line != null) { if (narrow) { g2.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g2.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g2.Children.Add(U.At(line, 0, 1)); } else g2.Children.Add(U.At(line, 1)); } s.Children.Add(g2); var c = U.Card(s); c.Tag = "jump:You on this hero"; return c;
        }
        // per 10 minutes game by game: healing for strategists, damage for the rest, kills when neither was saved
        FrameworkElement HeroLine206(Hero h, List<One206> gs)
        {
            var use = gs.Where(g => g.Dur >= 180).ToList(); var tries = new[] { new { N = "HEALING PER 10 MIN", F = "#,0", V = (Func<One206, double>)(g => g.Heal), On = h.Role == "Strategist" }, new { N = "DAMAGE PER 10 MIN", F = "#,0", V = (Func<One206, double>)(g => g.Dmg), On = true }, new { N = "KILLS PER 10 MIN", F = "0.0", V = (Func<One206, double>)(g => g.K), On = true } };
            foreach (var q in tries.Where(q => q.On))
            {
                var l = use.Select(g => new { G = g, V = Per10(q.V(g), g.Dur) }).Where(x => !double.IsNaN(x.V)).ToList(); if (l.Count < 4) continue; l = l.Skip(Math.Max(0, l.Count - 40)).ToList(); double wd = 520, ht = 130, max = Math.Max(1, l.Max(x => x.V)), avg = l.Average(x => x.V);
                var full = OwnFull206(h); var pk = Data206.Per10(full); double same = q.N.StartsWith("KILLS") ? (pk == null ? double.NaN : pk[0]) : Data206.Output(full)[q.N.StartsWith("HEALING") ? 1 : 0]; bool shared = !double.IsNaN(same); if (shared) avg = same; max = Math.Max(max, avg);   // 3.0.3: the same average as the Per 10 minutes table
                var c = new Canvas { Width = wd, Height = ht }; Func<int, double> X = i => 8 + (wd - 16) * (l.Count == 1 ? 0 : (double)i / (l.Count - 1)); Func<double, double> Y = v => 8 + (ht - 16) * (1 - v / max);
                c.Children.Add(new Line { X1 = 8, X2 = wd - 8, Y1 = Y(avg), Y2 = Y(avg), Stroke = P.B("#FFFFFF", 0.3), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 } }); c.Children.Add(new Polyline { Points = new PointCollection(l.Select((x, i) => new Point(X(i), Y(x.V)))), Stroke = P.B("#C9CDD5", 0.6), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                for (int i = 0; i < l.Count; i++) { var x = l[i]; var e = new Ellipse { Width = 9, Height = 9, Fill = x.G.Out == "win" ? P.Green : x.G.Out == "loss" ? (Brush)P.Red : P.Dim }; Canvas.SetLeft(e, X(i) - 4.5); Canvas.SetTop(e, Y(x.V) - 4.5); Open206(e, x.G.Id, Num(x.V, q.F) + " · " + (x.G.Map == "" ? "" : MapName(x.G.Map) + " · ") + UnixToLocal(x.G.T).ToString("MMM d", CultureInfo.InvariantCulture)); c.Children.Add(e); }
                var s = new StackPanel { Tag = "hero:line206" }; s.Children.Add(Head206T(q.N, "game by game, green = won, red = lost")); s.Children.Add(ChartBox206(c)); s.Children.Add(Line206("Dashed line = your average, " + Num(avg, q.F) + (shared ? ", over all your games without a swap." : "."), 12, P.Dim, 2)); return s;
            }
            return null;
        }

        void Bests206SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); };
            step("2.1 your numbers: one record per game from every source, places, runs and line-ups are right", () =>
            {
                var recent = new object[] { M206("id", "a", "h", "1036", "t", 1000, "out", "win", "k", 10, "d", 2, "a", 4, "dur", 600, "map", "M"), M206("id", "b", "h", "10361", "t", 5000, "out", "loss", "k", 20, "d", 0, "a", 1, "dur", 300), M206("id", "c", "h", "1036", "t", 9000, "out", "win", "k", 10, "dur", 100) };
                var own = new List<You206.Game> { new You206.Game { Id = "zz", Hero = "1036", T = 1050, Dur = 600, Raw = M206("lob", new object[] { M206("s", 1) }) }, new You206.Game { Id = "new", Hero = "1011", T = 20000, Dur = 600, Won = true, Raw = M206() } }; own[0].Line["heal"] = 77;
                var l = MakeGames206(recent, M206("a", M206("me", M206("dmg", 6000))), own); eq("games", string.Join(",", l.Select(g => g.Id)), "a,b,c,new"); eq("merged", l[0].Dmg + " " + l[0].Heal + " " + l[0].Lobby.Length, "6000 77 1"); int of; var kills = One206.All.First(m => m.Key == "kills"); eq("tie shares the place", One206.Place(l, l[2], kills, out of) + "/" + of, "2/3"); eq("no number, no place", One206.Place(l, l[3], kills, out of), 0); eq("fewest deaths", One206.Place(l, l[1], One206.All.First(m => m.Key == "d10"), out of) + "/" + of, "1/2");
                Func<string, double, One206> o = (r, t) => new One206 { Out = r, T = t }; eq("run", One206.Longest(new[] { o("win", 5), o("win", 1), o("", 2), o("win", 3), o("loss", 4) }, "win"), 2); Func<string, string> role = x => x == "1" ? "Vanguard" : x == "2" ? "Duelist" : x == "3" ? "Strategist" : ""; Func<string, object[]> lob = x => x.Select(q => (object)M206("s", 1, "h", new object[] { q.ToString() })).ToArray(); eq("line-up", One206.LineUp(lob("112233"), 1, role) + "," + One206.LineUp(lob("11223"), 1, role) + "," + One206.LineUp(lob("112239"), 1, role), "2-2-2,,");
            });
            step("2.1 your numbers: bests, calendar, every record tab and the hero part draw, wide and narrow", () =>
            {
                bool kn = narrow; string kr = recBy206, kd = calDay206, kh = youHero206; try
                {
                    var all = AllGames206(); foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; youHero206 = ""; foreach (string k in new[] { "map", "party", "teamup", "lineup", "mode", "ban" }) { recBy206 = k; var r = YouRecord206(); if (all.Count(g => g.Out != "") >= 3 && r == null) throw new Exception("no record table " + k); } if (all.Count > 0) calDay206 = UnixToLocal(all[all.Count - 1].T).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        foreach (var e in new[] { YouBests206(), YouCalendar206() }.Concat(heroes.Take(60).Select(h => HeroYou206(h))).Where(e => e != null)) { e.Measure(new Size(nw ? 700 : 1200, 4000)); e.Arrange(new Rect(0, 0, nw ? 700 : 1200, 4000)); } foreach (var g in all) PlaceLine206(g.Id);
                    }
                } finally { narrow = kn; recBy206 = kr; calDay206 = kd; youHero206 = kh; }
            });
        }
    }
}
