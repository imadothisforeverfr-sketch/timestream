// Timestream 2.1: MATCHES (docs/OVERHAUL_PLAN.md step 1). Every saved game on the left, one full match page on the right.
// The tools around it (screen reader, saved replays, notes, plan for a match) are the second page, READ & SAVED (MatchPage).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        Panel gamesList; ScrollViewer gamesPageScroll; int gamesShown = 40; bool gamesOpenNarrow;
        static readonly string[] GameFilters = { "All", "Ranked", "Quick Play", "Reviewed", "Saved", "Solo", "Duo", "Stack" };   // the last four only when a game has it
        string gamesFilter = "All";

        FrameworkElement GamesPage()
        {
            liveHost = null; liveRecentHost = null; liveSavedHost = null;   // those cards live on READ & SAVED
            liveInspectHost = new Border { Tag = "match:inspectcard" };
            var body = new StackPanel(); body.Children.Add(U.Card(liveInspectHost));
            var why = Safe("last game", () => MatchLastGameCard()); if (why != null) { whyCard = why as FrameworkElement; body.Children.Add(why); } else whyCard = null;
            gamesPageScroll = U.Scroll(body);
            var left = new DockPanel(); var head = new StackPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(head, Dock.Top); left.Children.Add(head); gamesHead = head;
            gamesList = new StackPanel { Tag = "match:sessions" }; var ls = U.Scroll(gamesList); left.Children.Add(ls);
            FillInspect(); FillGames();
            // the match page comes first in the tree: BACK and the scroll memory follow the first scroller they find
            if (narrow)
            {
                var v = new Grid(); v.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); v.RowDefinitions.Add(new RowDefinition());
                ls.MaxHeight = gamesOpenNarrow ? 420 : 148; v.Children.Add(U.At(gamesPageScroll, 0, 1)); v.Children.Add(U.At(U.Card(left), 0, 0)); return v;
            }
            var g = U.Cols(-350, 1); g.Children.Add(U.At(gamesPageScroll, 1)); g.Children.Add(U.At(U.Card(left), 0)); return g;
        }
        StackPanel gamesHead; FrameworkElement whyCard;

        List<object> GamesFor(string f)
        {
            var all = Recent302(); Func<object, string, bool> mode = (m, w) => J.S(m, "mode").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            if (f == "Ranked") return all.Where(m => mode(m, "ranked") || mode(m, "competitive")).ToList(); if (f == "Quick Play") return all.Where(m => mode(m, "quick")).ToList();
            if (f == "Saved") return all.Where(m => KeptByYou206(J.S(m, "id"))).ToList(); if (f == "Solo" || f == "Duo" || f == "Stack") { var ids = new HashSet<string>(LiveFilterRows(all.Select(LiveRowOf).Where(x => x != null).ToList(), f).Select(x => x.Id)); return all.Where(m => ids.Contains(J.S(m, "id"))).ToList(); }
            if (f == "Reviewed") return all.Where(m => HasReview206(J.S(m, "id"))).ToList(); return all;
        }
        static string ShortMode(string m) { return m.IndexOf("quick", StringComparison.OrdinalIgnoreCase) >= 0 ? "Quick" : m.IndexOf("competitive", StringComparison.OrdinalIgnoreCase) >= 0 ? "Ranked" : m; }
        void FillGames()
        {
            if (gamesList == null || gamesHead == null) return; gamesHead.Children.Clear(); gamesList.Children.Clear();
            if (page == "session") { FillSessionList206(); return; }
            var top = new DockPanel(); var add = U.Button("+ Add", AddGameMenu); add.Tag = "games:add"; add.ToolTip = "Import a replay file, read the end-of-match screen, or open a screenshot"; add.Margin = new Thickness(0); DockPanel.SetDock(add, Dock.Right); top.Children.Add(add); gamesAdd = add;
            var title = U.T("Your games", 15, P.Text, FontWeights.SemiBold, true); top.Children.Add(title); gamesHead.Children.Add(top);
            var pills = U.Wrap(); pills.Margin = new Thickness(0, 8, 0, 0);
            foreach (var f in GameFilters) { string ff = f; int n = GamesFor(f).Count; if (n == 0 && gamesFilter != f && Array.IndexOf(GameFilters, f) > 3) continue; var p = U.SubTab(f, gamesFilter == f, () => { gamesFilter = ff; gamesShown = 40; FillGames(); }, 11.5); p.Tag = "games:filter:" + f; p.ToolTip = n + (n == 1 ? " game" : " games"); p.Margin = new Thickness(0, 0, 5, 4); pills.Children.Add(p); }
            gamesHead.Children.Add(pills);
            { var gp = Safe("hero and map", () => GamePicks303()); if (gp != null) gamesHead.Children.Add(gp); }   // 3.0.3 (Site303.cs)
            var all = Narrow303(GamesFor(gamesFilter)); bool narrowed = gamesHero303 != "" || gamesMap303 != "";
            if (narrowed) { var cl = U.T("Show every hero and map", 12, P.Yellow); cl.Tag = "games:clear303"; cl.HorizontalAlignment = HorizontalAlignment.Left; U.Click(cl, () => { gamesHero303 = gamesMap303 = ""; FillGames(); }); gamesHead.Children.Add(cl); }
            if (all.Count == 0 && narrowed) { gamesList.Children.Add(Line206("No game fits both choices.", 12.5, P.Dim)); return; }
            if (all.Count == 0) { gamesList.Children.Add(gamesFilter == "All" ? GamesEmpty("Your games") : (UIElement)Line206(gamesFilter == "Reviewed" ? "No game has a full review yet. Add a replay file to a game." : "No " + gamesFilter + " games saved yet.", 12.5, P.Dim)); return; }
            int left = gamesShown;
            foreach (var sess in SessionGroups(all, 45 * 60))
            {
                if (left <= 0) break; int w = sess.Count(m => J.S(m, "out") == "win"), l = sess.Count(m => J.S(m, "out") == "loss"); var t0 = UnixToLocal(J.N(sess[0], "t"));
                var hd = U.Row(); hd.Margin = new Thickness(0, gamesList.Children.Count == 0 ? 0 : 12, 0, 3); var wl = U.T(w + "–" + l, 11.5, w > l ? (Brush)P.Green : l > w ? P.Red : P.Dim, FontWeights.SemiBold); wl.ToolTip = w + " won, " + l + " lost in this session";
                hd.Children.Add(U.T(t0.ToString(t0.Year == DateTime.Now.Year ? "ddd, MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture), 11.5, P.Dim2, FontWeights.SemiBold)); wl.Margin = new Thickness(8, 0, 0, 0); hd.Children.Add(wl); gamesList.Children.Add(hd);
                foreach (var m in sess) { if (left-- <= 0) break; gamesList.Children.Add(GameRow(m)); }
            }
            if (all.Count > gamesShown) { var more = U.Button("Show older (" + (all.Count - gamesShown) + ")", () => { gamesShown += 60; FillGames(); }); more.Tag = "games:more"; more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 10, 0, 4); gamesList.Children.Add(more); }
            if (narrow) { var t = U.T(gamesOpenNarrow ? "▴ shorter list" : "▾ longer list", 12, P.Yellow); t.Margin = new Thickness(0, 6, 0, 0); U.Click(t, () => { gamesOpenNarrow = !gamesOpenNarrow; Show("match"); }); gamesHead.Children.Add(t); }
        }
        UIElement GameRow(object m, bool plain = false)
        {
            string id = J.S(m, "id"), src, o = J.S(m, "out"); bool on = !plain && id == inspectId; var segs = SegsOf(id, J.S(m, "h"), out src); var h = Get(segs.Count > 0 ? segs[0].Id : J.S(m, "h")); double ie = J.N(m, "ie");
            var g = U.Cols(-3, -38, 1, -34); g.Children.Add(new Border { Background = o == "win" ? (Brush)P.Green : o == "loss" ? P.Red : P.Dim2, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 4) });
            if (h != null) { var av = U.Avatar(h, 28); av.HorizontalAlignment = HorizontalAlignment.Center; av.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(U.At(av, 1)); }
            var name = U.T((h == null ? "Unknown hero" : h.Name) + (segs.Count > 1 ? " +" + (segs.Count - 1) : ""), 13, P.Text, FontWeights.SemiBold); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var kda = U.T(double.IsNaN(J.N(m, "k")) ? "  no numbers" : "  " + J.S(m, "k") + "/" + J.S(m, "d") + "/" + J.S(m, "a"), 12.5, P.Dim); if (double.IsNaN(J.N(m, "k"))) kda.ToolTip = "You left before the scoreboard, so your kills, deaths and assists aren't known. The game counts as played, not in your averages."; kda.TextWrapping = TextWrapping.NoWrap; var l1 = new DockPanel(); DockPanel.SetDock(kda, Dock.Right); l1.Children.Add(kda); l1.Children.Add(name);
            var sub = U.T((J.S(m, "map") != "" ? J.S(m, "map") : "Unknown map") + " · " + ShortMode(J.S(m, "mode")), 11.5, P.Dim2); sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
            bool rev = HasReview206(id); var l2 = new DockPanel(); Action<string, Brush, string, string> bit = (x, br, tip, tag) => { var t = U.T(x, 11, br, FontWeights.SemiBold); t.TextWrapping = TextWrapping.NoWrap; t.Margin = new Thickness(7, 0, 0, 0); t.ToolTip = tip; t.Tag = tag; DockPanel.SetDock(t, Dock.Right); l2.Children.Add(t); };
            // right to left: how much we know about the game, rank points, place, MVP / SVP
            if (rev) bit("●", P.Yellow, "Full review: fights, deaths and ults", "row:full");
            else if (on) { bit("+ Replay", P.Yellow, "Only the scoreboard line is saved for this game. Import its replay file for fights, deaths and ults.", "row:import"); var im = (TextBlock)l2.Children[l2.Children.Count - 1]; U.Click(im, () => { if (!SelfTest) PickReplay206(); }); }
            else bit("○", P.Dim2, "Scoreboard line only, no fights or deaths. Open the game and press + Replay to add them.", "row:basic");
            double rd = J.N(m, "rd"), pl = J.N(m, "pl"); if (!double.IsNaN(rd) && Math.Round(rd) != 0) bit((rd > 0 ? "+" : "−") + Math.Abs(Math.Round(rd)).ToString(CultureInfo.InvariantCulture), rd > 0 ? (Brush)P.Green : P.Red, "Rank points from this game", "row:points");
            if (pl >= 1 && pl <= 12) bit(pl.ToString(CultureInfo.InvariantCulture) + OrdinalSuffix(pl), pl == 1 ? (Brush)P.Yellow : P.Dim, "Your place on the scoreboard, of 12", "row:place"); if (J.S(m, "aw") != "") bit(J.S(m, "aw"), P.Yellow, J.S(m, "aw") == "MVP" ? "Best player of the match" : "Best player of the losing team", "row:award");
            l2.Children.Add(sub);
            var mid = U.Col(l1, l2); mid.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(U.At(mid, 2));
            var sc = U.T(double.IsNaN(ie) ? "–" : Math.Round(ie).ToString(CultureInfo.InvariantCulture), 15, IeBrush(ie), FontWeights.SemiBold, true); sc.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(U.At(sc, 3));
            var b = new Border { Child = g, Tag = "sessions:row", Padding = new Thickness(0, 5, 6, 5), Margin = new Thickness(0, 1, 0, 1), CornerRadius = new CornerRadius(8), Background = on ? P.B("#FFFFFF", 0.08) : Brushes.Transparent, ToolTip = (J.S(m, "map") != "" ? MapName(J.S(m, "map")) + " · " + ModeName(J.S(m, "mode")) + "\n" : "") + (o == "win" ? "Win" : o == "loss" ? "Loss" : "No result") + ", " + UnixToLocal(J.N(m, "t")).ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) + (double.IsNaN(ie) ? "" : ". Impact " + Math.Round(ie) + " of 100") };
            System.Windows.Automation.AutomationProperties.SetName(b, (o == "" ? "game" : o) + " " + (h == null ? "" : h.Name) + " " + J.S(m, "map")); U.Click(b, () => InspectGame(id, HasReview206(id) ? "review" : "analysis")); MakeKeyButton(b, () => InspectGame(id, "analysis")); return b;
        }
        Border gamesAdd;
        // your team's rounds first. A scoreboard doesn't always say which side was yours; the result does.
        internal static string ScoreText(object mine, object theirs, string result)
        {
            double a, b; var c = CultureInfo.InvariantCulture; string x = Convert.ToString(mine, c), y = Convert.ToString(theirs, c);
            if (double.TryParse(x, NumberStyles.Any, c, out a) && double.TryParse(y, NumberStyles.Any, c, out b) && (result == "win" && a < b || result == "loss" && a > b)) { var t = x; x = y; y = t; }
            return x + "–" + y;
        }
        // the map from above, small, on the match header
        FrameworkElement MapThumb(string map)
        {
            var bmp = Safe2(() => { var f = Map2D(map) ?? MapRounds(map).Select(x => x.Item2).FirstOrDefault(); return f == null ? null : U.Bmp("maps2d/" + System.IO.Path.GetFileName(f), 360); }); if (bmp == null) return null;
            var mt = new Border { Width = 168, Height = 62, CornerRadius = new CornerRadius(8), Margin = new Thickness(12, 0, 0, 6), VerticalAlignment = VerticalAlignment.Top, Opacity = 0.85, ToolTip = map, Tag = "inspect:map", Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill } };
            Link(mt, map + ": open the map for this game", () => { inspectTab = "coach"; RenderLive(); }); return mt;
        }
        static T Safe2<T>(Func<T> f) where T : class { try { return f(); } catch { return null; } }
        void AddGameMenu()
        {
            if (SelfTest) return; ShowMenu(gamesAdd, new object[] { "Import a replay file…", (Action)PickReplay206, "Read the end-of-match screen  (" + MatchHotkeyText() + ")", (Action)ReadScreenNow, "Open a screenshot…", (Action)OpenScreenshotFile, "All tools: reader, saved replays, notes", (Action)(() => Show("matchlog")) });
        }
        // HEROES: how this hero goes for you, and your last games on them (each opens its match page)
        FrameworkElement HeroGamesCard(Hero h)
        {
            var l = J.A(J.G(D, "player"), "recent").Where(m => H4(J.S(m, "h")) == H4(h.Id)).ToList(); if (l.Count == 0) return null; int w = l.Count(m => J.S(m, "out") == "win"), n = l.Count(m => J.S(m, "out") == "win" || J.S(m, "out") == "loss");
            var ie = l.Select(m => J.N(m, "ie")).Where(v => !double.IsNaN(v)).ToList(); var all = J.A(J.G(D, "player"), "recent").Where(m => H4(J.S(m, "h")) != H4(h.Id)).Select(m => J.N(m, "ie")).Where(v => !double.IsNaN(v)).ToList();
            Func<string, double> sum = k => l.Sum(m => { double v = J.N(m, k); return double.IsNaN(v) ? 0 : v; }); var s = new StackPanel { Tag = "hero:mygames" }; s.Children.Add(U.Section("Your games on " + h.Name));
            var t = U.Wrap(); t.Children.Add(Tile206("GAMES", l.Count.ToString(), P.Text, w + " won, " + (n - w) + " lost")); if (n >= 3) t.Children.Add(Tile206("WIN RATE", Math.Round(100.0 * w / n) + "%", w * 2 >= n ? P.Green : P.Red, "of " + n + " games"));
            if (ie.Count >= 3) t.Children.Add(Tile206("IMPACT SCORE", Math.Round(ie.Average()) + " / 100", IeBrush(ie.Average()), all.Count >= 3 ? Math.Round(all.Average()) + " on your other heroes" : "average")); t.Children.Add(Tile206("KDA", KdaText(sum("k"), sum("d"), sum("a")), P.Text, "all saved games")); s.Children.Add(t);
            var g = new UniformGrid { Columns = narrow ? 1 : 3, Margin = new Thickness(0, 4, 0, 0) }; foreach (var m in l.Take(3)) { var r = GameRow(m) as FrameworkElement; r.Margin = new Thickness(0, 0, 14, 0); g.Children.Add(r); } s.Children.Add(g); return U.Card(s);
        }
        // what you can do with the open game: party size, played heroes, a timed note, keep it
        UIElement GameTools(LiveMatchRow r)
        {
            var w = U.Wrap(); w.Tag = "inspect:tools"; w.Margin = new Thickness(0, 0, 0, 8); { var pc = PartyChip(r.Id, r.Map, r.T, RenderLive); pc.Margin = new Thickness(0); w.Children.Add(pc); } w.Children.Add(HeroEditButton(r.Id)); w.Children.Add(QuickMarkButton(r.Id)); bool saved = KeptByYou206(r.Id); var star = RowAct(saved ? "★ Saved" : "☆ Save", () => ToggleSaved(r)); star.ToolTip = saved ? "Remove from your saved games" : "Keep this game with your tags and notes"; star.Margin = new Thickness(8, 0, 0, 0); w.Children.Add(star); w.Children.Add(RowMarkers(r.Id));
            var s = U.Col(w); if (heroEdit == r.Id) s.Children.Add(HeroEditor(r.Id, r.Hero)); if (markAdd == r.Id) s.Children.Add(QuickMarks(r.Id)); return s;
        }

        // ------------------------------------------------------------ our own match list: a replay file whose game isn't saved yet
        // The file has your numbers, heroes, length and map; it has no date and no result. Those two are asked once, never guessed.
        readonly Queue<Replay206> replayAsk206 = new Queue<Replay206>();
        static readonly Dictionary<string, string> MapAlias = new Dictionary<string, string> { { "1317", "1318" }, { "1413", "1418" } };   // ids seen in real files, checked against the saved games they belong to
        string ReplayMap(Replay206 r) { string id = r.MapId, al; if (MapAlias.TryGetValue(id, out al)) id = al; var m = id == "" ? null : J.A(D, "maps").FirstOrDefault(x => J.S(x, "id") == id); return m == null ? "" : J.S(m, "n"); }
        internal static bool GameEnd(string date, string time, DateTime now, out DateTime end, out string why)
        {
            end = now; why = ""; DateTime d, t; var c = CultureInfo.InvariantCulture;
            if (!DateTime.TryParseExact((date ?? "").Trim(), new[] { "yyyy-M-d", "M/d/yyyy", "M/d" }, c, DateTimeStyles.None, out d)) { why = "Type the date like " + now.ToString("yyyy-MM-dd", c) + "."; return false; }
            if (!DateTime.TryParseExact((time ?? "").Trim().ToUpperInvariant(), new[] { "H:mm", "h:mm tt", "h:mmtt", "h tt", "htt" }, c, DateTimeStyles.None, out t)) { why = "Type the time like 9:30 PM or 21:30."; return false; }
            end = d.Date + t.TimeOfDay; if (end > now.AddMinutes(5)) { why = "That time hasn't happened yet."; return false; } if (end.Year < 2024) { why = "That's before Marvel Rivals came out."; return false; } return true;
        }
        internal string AddReplayGame(Replay206 r, DateTime end, string result, string mode, string map, out string id, out string code)
        {
            id = ""; code = ""; if (!r.Ok) return r.Why; if (result != "win" && result != "loss" && result != "draw") return "Pick win, loss or draw."; if (r.Heroes.Count == 0) return "The file doesn't say which hero you played.";
            var off = new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Local)); long t = off.ToUnixTimeSeconds(); string h = H4(r.Heroes[0]);
            var near = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => H4(J.S(x, "h")) == h && Math.Abs(J.N(x, "t") - t) <= 120); if (near != null) return "You already have a game on this hero at that time, with other numbers. Check the time.";
            var me = new Dictionary<string, object>(r.Me); me["heroIds"] = r.Heroes.Cast<object>().ToArray();
            var match = new Dictionary<string, object> { { "endedAt", off.ToString("o", CultureInfo.InvariantCulture) }, { "mode", mode }, { "map", map }, { "result", result }, { "durationSec", Math.Round(r.Dur) } }; if (r.Code != "") match["replayId"] = r.Code;
            code = SaveInboxMatch(new IngestResult { Ok = true, Source = Replay206.Source, Kind = Replay206.Kind, Confidence = 1, Match = match, Me = me, EventList = r.Events.ToArray(), Replay = r.Parts() });
            if (code != "saved" && code != "upgraded" && code != "filled") { string bad = code; code = ""; return bad == "dup" ? "This game is already saved." : "The game couldn't be saved: " + bad; } SaveMoves303(r);   // the viewer needs the positions here too
            var all = InboxMatches(); string key = all.Keys.FirstOrDefault(x => r.Code != "" ? J.S(all[x], "replayId") == r.Code : J.N(all[x], "t") == t && J.S(all[x], "hero") == h) ?? ""; if (key != "") { ((Dictionary<string, object>)all[key])["typed"] = true; WriteJsonFile(InboxMatchesPath, all, false, true); id = "inbox:" + key; }
            return "Game added ✔ It shows in your list in a few seconds.";
        }
        // a game you typed a time for, and the same game found later in the match list (same hero, K/D/A and length, within 36 hours): it becomes that game
        internal int AdoptTypedGames(object[] recent)
        {
            var all = InboxMatches(); int n = 0;
            foreach (var kv in all.ToList())
            {
                var e = kv.Value as Dictionary<string, object>; if (e == null || !(J.G(e, "typed") is bool) || J.S(e, "matchId") != "") continue;
                var l = recent.Where(x => !J.S(x, "id").StartsWith("inbox:") && H4(J.S(x, "h")) == J.S(e, "hero") && J.N(x, "k") == J.N(e, "k") && J.N(x, "d") == J.N(e, "d") && J.N(x, "a") == J.N(e, "a") && (J.G(e, "durq") != null || Math.Abs(J.N(x, "dur") - J.N(e, "dur")) <= 20) && Math.Abs(J.N(x, "t") - J.N(e, "t")) <= 36 * 3600).ToList();
                if (l.Count != 1) continue; var g = l[0]; e["matchId"] = J.S(g, "id"); e["t"] = J.N(g, "t"); e["map"] = J.S(g, "map"); e["mode"] = J.S(g, "mode"); if (J.S(g, "out") != "") e["out"] = J.S(g, "out"); if (J.G(e, "durq") != null && J.N(g, "dur") > 0) { e["dur"] = J.N(g, "dur"); e.Remove("durq"); } e.Remove("typed"); n++;
            }
            if (n > 0) { WriteJsonFile(InboxMatchesPath, all, false, true); own206 = null; } return n;
        }
        void AskReplayGame()
        {
            if (SelfTest || replayAsk206.Count == 0) return; var r = replayAsk206.Dequeue(); StackPanel body; var w = MakeDialog(this, "Add this game", "It isn't in your list yet. The file has no date or result.", 560, out body); FillReplayGame(w, body, r); w.ShowDialog(); if (replayAsk206.Count > 0) AskReplayGame();
        }
        void FillReplayGame(Window w, StackPanel body, Replay206 r)
        {
            string res = "", mode = "Quick Play", map = ReplayMap(r); var h = r.Heroes.Count > 0 ? Get(r.Heroes[0]) : null; var c = CultureInfo.InvariantCulture;
            var top = U.Row(); if (h != null) { var av = U.Avatar(h, 40); av.Margin = new Thickness(0, 0, 12, 0); top.Children.Add(av); } top.Children.Add(U.Col(U.T(h == null ? "Your game" : h.Name, 15, P.Text, FontWeights.SemiBold, true), U.T(r.K + "/" + r.D + "/" + r.A + " · " + CoachsRead.Clock(r.Dur), 12.5, P.Dim))); body.Children.Add(top);
            Action<string, UIElement> row = (l, e) => { var t = U.T(l, 12, P.Dim2, FontWeights.SemiBold); t.Margin = new Thickness(0, 14, 0, 5); body.Children.Add(t); body.Children.Add(e); };
            Action<WrapPanel, string[], Func<string>, Action<string>> pick = null; pick = (p, os, get, set) => { p.Children.Clear(); foreach (var o in os) { string oo = o; var b = U.SubTab(o, get() == o, () => { set(oo); pick(p, os, get, set); }, 12); b.Margin = new Thickness(0, 0, 5, 5); p.Children.Add(b); } };
            var pr = U.Wrap(); pr.Tag = "addgame:result"; pick(pr, new[] { "Win", "Loss", "Draw" }, () => res, v => res = v); row("Result", pr);
            var date = new TextBox { Text = DateTime.Now.ToString("yyyy-MM-dd", c), Width = 120, FontSize = 13 }; var time = new TextBox { Width = 100, FontSize = 13, Tag = "addgame:time", ToolTip = "Like 21:30 or 9:30 PM" }; var fd = U.Field(date); fd.Margin = new Thickness(0, 0, 8, 0); row("When it ended (date, then time)", U.Row(fd, U.Field(time)));
            var pm = U.Wrap(); pick(pm, new[] { "Quick Play", "Competitive" }, () => mode, v => mode = v); row("Mode", pm);
            var pp = U.Wrap(); pick(pp, J.A(D, "maps").Select(x => J.S(x, "n")).OrderBy(x => x).ToArray(), () => map, v => map = v); row(map != "" ? "Map, read from the file" : "Map", pp);
            var err = U.T("", 12.5, P.Orange); err.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(err);
            var ok = U.Button("Add game", () =>
            {
                DateTime end; string why, id, code; if (res == "") { err.Text = "Pick win, loss or draw."; return; } if (!GameEnd(date.Text, time.Text, DateTime.Now, out end, out why)) { err.Text = why; return; } if (map == "") { err.Text = "Pick the map."; return; }
                string m = AddReplayGame(r, end, res.ToLowerInvariant(), mode, map, out id, out code); if (code == "") { err.Text = m; return; }
                own206 = null; if (id != "") { inspectId = id; inspectTab = "review"; AskPlay303(id); } replayMsg206 = m; SetStatus(m); ScheduleLocalRebuild(FastRebuildSecs, "Your game is in the list ✔"); w.Close();
            }); ok.Tag = "addgame:ok"; ok.HorizontalAlignment = HorizontalAlignment.Left; ok.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(ok);
        }

        void MatchesSelfTests(Action<string, Action> step)
        {
            SessionSelfTests206(step);
            step("2.1 matches: list and page side by side, filters, picking a game, narrow window", () =>
            {
                bool kn = narrow; string kp = page, ki = inspectId, kt = inspectTab, kf = gamesFilter; Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c)));
                Func<string, int> count = t => tree(content).OfType<FrameworkElement>().Count(x => Equals(x.Tag, t));
                try
                {
                    foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; gamesFilter = "All"; gamesShown = 40; Show("match"); var all = GamesFor("All"); if (count("match:inspectcard") != 1 || count("match:sessions") != 1) throw new Exception("list or page missing"); if (count("sessions:row") != Math.Min(40, all.Count)) throw new Exception(count("sessions:row") + " rows for " + all.Count + " games");
                        if (all.Count > 1) { string id = J.S(all[1], "id"); InspectGame(id, "analysis"); if (inspectId != id || count("inspect:strip") != 1) throw new Exception("picking a game didn't open it"); if (count("sessions:row") == 0) throw new Exception("the list went away"); }
                        foreach (var f in GameFilters) { gamesFilter = f; FillGames(); if (count("sessions:row") != Math.Min(40, GamesFor(f).Count)) throw new Exception(f + " shows " + count("sessions:row")); }
                    }
                    if (GamesFor("Ranked").Count + GamesFor("Quick Play").Count > GamesFor("All").Count) throw new Exception("filters overlap"); if (ShortMode("Competitive") != "Ranked" || ShortMode("Quick Play") != "Quick" || ShortMode("18v18") != "18v18") throw new Exception("mode names");
                }
                finally { narrow = kn; inspectId = ki; inspectTab = kt; gamesFilter = kf; Show(kp); }
            });
            step("2.1 matches: the score puts your team first, rows show place, medal, rank points and what's saved", () =>
            {
                foreach (var x in new[] { new[] { "2", "0", "loss", "0–2" }, new[] { "0", "2", "loss", "0–2" }, new[] { "1", "3", "win", "3–1" }, new[] { "3", "1", "win", "3–1" }, new[] { "1", "1", "draw", "1–1" }, new[] { "2", "0", "", "2–0" }, new[] { "?", "0", "win", "?–0" } })
                    if (ScoreText(x[0], x[1], x[2]) != x[3]) throw new Exception(string.Join(" ", x) + " gave " + ScoreText(x[0], x[1], x[2]));
                Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(tree)); string hid = heroes[0].Id;
                Func<object, object, string, string> row = (pl, rd, aw) => { var m = new Dictionary<string, object> { { "id", "row_test" }, { "h", hid }, { "out", "win" }, { "k", 1.0 }, { "d", 1.0 }, { "a", 1.0 }, { "map", "Arakko" }, { "mode", "Competitive" }, { "aw", aw } }; if (pl != null) m["pl"] = pl; if (rd != null) m["rd"] = rd; return string.Join("|", tree((DependencyObject)GameRow(m)).OfType<TextBlock>().Where(t => t.Tag is string && ((string)t.Tag).StartsWith("row:")).Select(t => t.Text)); };
                if (row(4.0, 18.4, "SVP") != "○|+18|4th|SVP") throw new Exception("full row: " + row(4.0, 18.4, "SVP")); if (row(null, null, "") != "○") throw new Exception("bare row: " + row(null, null, "")); if (row(1.0, -24.3, "MVP") != "○|−24|1st|MVP") throw new Exception("loss row: " + row(1.0, -24.3, "MVP"));
            });
            step("2.1 matches: a replay file whose game isn't listed is added with the time and result you type, and joins the real game later", () =>
            {
                DateTime e; string why, id, code; var now = new DateTime(2026, 12, 22, 20, 0, 0);
                if (!GameEnd("2026-12-21", "9:30 pm", now, out e, out why) || e != new DateTime(2026, 12, 21, 21, 30, 0)) throw new Exception("time: " + why + " " + e); if (!GameEnd("12/22/2026", "19:59", now, out e, out why)) throw new Exception("24 h time: " + why);
                foreach (var x in new[] { new[] { "2026-12-22", "21:00" }, new[] { "", "21:00" }, new[] { "2026-12-21", "" }, new[] { "2026-12-21", "25:00" }, new[] { "2019-01-01", "10:00" } }) if (GameEnd(x[0], x[1], now, out e, out why) || why == "") throw new Exception("accepted " + x[0] + " " + x[1]);
                var kP = inboxMatchesTest; var kO = own206; string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "timestream-selftest-add-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json"); inboxMatchesTest = tmp;
                try
                {
                    var r = Replay206.Read(new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(SampleReplay206()), "me"); if (!r.Ok) throw new Exception(r.Why); r.MapId = "1317"; if (J.A(D, "maps").Any(x => J.S(x, "id") == "1318") && ReplayMap(r) != "Celestial Husk") throw new Exception("map: " + ReplayMap(r));
                    var end = new DateTime(2025, 1, 5, 21, 30, 0); AddReplayGame(r, end, "", "Quick Play", "Arakko", out id, out code); if (code != "") throw new Exception("saved without a result");
                    AddReplayGame(r, end, "win", "Quick Play", "Arakko", out id, out code); if (code != "saved" || !id.StartsWith("inbox:")) throw new Exception("not saved: " + code + " " + id); string txt = System.IO.File.ReadAllText(tmp); if (txt.Contains("Secret") || txt.Contains("uid")) throw new Exception("a name or ID was saved");
                    var en = InboxMatches().Values.First(); if (J.S(en, "out") != "win" || J.S(en, "map") != "Arakko" || J.N(en, "k") != r.K || J.N(en, "dur") != Math.Round(r.Dur)) throw new Exception("fields");
                    Func<double, double, object> real = (dt, k) => new Dictionary<string, object> { { "id", "real1" }, { "h", J.S(en, "hero") }, { "t", J.N(en, "t") + dt }, { "k", k }, { "d", r.D }, { "a", r.A }, { "dur", r.Dur }, { "map", "Krakoa" }, { "mode", "Competitive" }, { "out", "loss" } };
                    if (AdoptTypedGames(new[] { real(3600, r.K + 1) }) != 0 || AdoptTypedGames(new[] { real(40 * 3600, r.K) }) != 0) throw new Exception("joined another game"); if (AdoptTypedGames(new[] { real(3600, r.K) }) != 1) throw new Exception("didn't join its game");
                    en = InboxMatches().Values.First(); if (J.S(en, "matchId") != "real1" || J.S(en, "map") != "Krakoa" || J.S(en, "out") != "loss") throw new Exception("the match list's facts should win"); if (AdoptTypedGames(new[] { real(0, r.K) }) != 0) throw new Exception("joined twice");
                    StackPanel body; var w = MakeDialog(null, "t", "", 560, out body); FillReplayGame(w, body, r); if (body.Children.Count < 10) throw new Exception("form"); w.Close();
                }
                finally { inboxMatchesTest = kP; own206 = kO; try { System.IO.File.Delete(tmp); } catch { } }
            });
        }
    }
}
