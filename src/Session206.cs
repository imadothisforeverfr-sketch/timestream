// Timestream 2.0.6: MATCHES > THIS SESSION. The games you played in one sitting (less than 45 minutes between games): totals on top,
// the games on the left, the full match page on the right. It keeps your last session until the first game of a new one is in.
// GAMES (Matches.cs) stays the library of everything.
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
        bool OnMatches206 { get { return page == "match" || page == "session"; } }
        List<object> SessionGames206()
        {
            var g = SessionGroups(Recent302(), 45 * 60); return g.Count == 0 ? new List<object>() : g[0];
        }
        // 3.0.2: every game for the lists: the saved ones, and those the collector saw without your numbers (you left before the scoreboard).
        // Those count as played, won or lost, but never towards kills, averages or scores: build.py doesn't get them.
        internal List<object> Recent302() { return WithBare302(J.A(J.G(D, "player"), "recent"), InboxMatchesRead()); }
        internal static List<object> WithBare302(object[] recent, Dictionary<string, object> inbox)
        {
            var l = recent.ToList(); int n = l.Count;
            foreach (var kv in inbox)
            {
                var e = kv.Value; if (!NoNumbers302(e) || IsGrindMode(J.S(e, "mode"))) continue; double t = J.N(e, "t"); string mid = J.S(e, "matchId"); if (double.IsNaN(t)) continue;
                if (recent.Any(m => mid != "" && J.S(m, "id") == mid || Math.Abs(J.N(m, "t") - t) <= 120)) continue;   // the match list has it, with numbers
                l.Add(new Dictionary<string, object> { { "id", "inbox:" + kv.Key }, { "h", J.S(e, "hero") }, { "t", t }, { "mode", J.S(e, "mode") }, { "map", MapName(J.S(e, "map")) }, { "out", J.S(e, "out") }, { "dur", J.N(e, "dur") }, { "bare", true } });
            }
            return l.Count == n ? l : l.OrderByDescending(m => J.N(m, "t")).ToList();
        }
        internal static bool NoNumbers302(object e) { return J.G(e, "nk") is bool && (bool)J.G(e, "nk"); }
        // still going: the last game ended less than 45 minutes ago (a long match is on: up to 75)
        internal static bool SessionIsNow206(double lastEnd, double now, bool playing) { return !double.IsNaN(lastEnd) && now - lastEnd <= (playing ? 75 : 45) * 60; }

        internal class SessionSums { public int G, W, L; public double K, D, A, Mins, Counted, Impact = double.NaN; public double Kda { get { return G == 0 || Counted == 0 ? double.NaN : (K + A) / Math.Max(1, D); } } }
        internal static SessionSums Sums206(IEnumerable<object> games)
        {
            var s = new SessionSums(); var ie = new List<double>(); Func<object, string, double> n = (m, k) => { double v = J.N(m, k); return double.IsNaN(v) ? 0 : v; };
            foreach (var m in games)
            {
                s.G++; if (J.S(m, "out") == "win") s.W++; else if (J.S(m, "out") == "loss") s.L++;
                s.K += n(m, "k"); s.D += n(m, "d"); s.A += n(m, "a"); s.Mins += n(m, "dur") / 60; if (!double.IsNaN(J.N(m, "k"))) s.Counted += n(m, "dur") / 60; if (!double.IsNaN(J.N(m, "ie"))) ie.Add(J.N(m, "ie"));
            }
            if (ie.Count > 0) s.Impact = ie.Average(); return s;
        }

        FrameworkElement SessionPage206()
        {
            var games = SessionGames206();
            if (games.Count == 0)
            {
                if (CollectorDir206 != "") return U.Scroll(U.Card(GamesEmpty("Your sessions")));
                var how = U.T("Want your games to come in by themselves? The collector reads your screen while you play and hands each match to Timestream.", 12.5, P.Dim); how.TextWrapping = TextWrapping.Wrap;
                return U.Scroll(U.Col(U.Card(GamesEmpty("Your sessions")), U.Card(U.Col(U.Section("Games by themselves (optional)"), how, InstallRow206(null)))));
            }
            if (!games.Any(m => J.S(m, "id") == inspectId)) { inspectId = J.S(games[0], "id"); inspectTab = HasReview206(inspectId) ? "review" : "analysis"; }
            sessionBar206 = new Border { Tag = "session:bar" }; FillSessionBar206();
            var body = GamesPage(); var dp = new DockPanel(); var c = U.Card(sessionBar206); DockPanel.SetDock(c, Dock.Top); dp.Children.Add(c); dp.Children.Add(body); return dp;
        }
        Border sessionBar206;
        void FillSessionBar206()
        {
            if (sessionBar206 == null) return; var games = SessionGames206(); if (games.Count == 0) { sessionBar206.Child = null; return; }
            var ids = new HashSet<string>(games.Select(m => J.S(m, "id"))); var s = Sums206(games); var usual = Sums206(J.A(J.G(D, "player"), "recent").Where(m => !ids.Contains(J.S(m, "id"))));
            var first = games[games.Count - 1]; double fd = J.N(first, "dur"); var from = UnixToLocal(J.N(first, "t") - (double.IsNaN(fd) ? 0 : fd)); var to = UnixToLocal(J.N(games[0], "t"));
            bool now = SessionIsNow206(J.N(games[0], "t"), UnixNow(), !SelfTest && RivalsRunning()); var inv = CultureInfo.InvariantCulture;
            var sp = new StackPanel(); var title = U.T(now ? "This session" : "Last session", 17, P.Text, FontWeights.SemiBold, true); title.Tag = "session:title";
            var when = U.T("   " + from.ToString("ddd, MMM d", inv) + "  ·  " + from.ToString("h:mm tt", inv) + " to " + (now ? "now" : to.ToString("h:mm tt", inv)) + (now ? "" : "  ·  your next game starts a new one"), 12, P.Dim); when.VerticalAlignment = VerticalAlignment.Center;
            var head = U.Wrap(); head.Children.Add(title); head.Children.Add(when); sp.Children.Add(head);
            var tiles = new UniformGrid { Columns = narrow ? 3 : 6, Margin = new Thickness(0, 10, 0, 0), Tag = "session:tiles" };
            Action<string, string, Brush, string> tile = (l, v, b, sub) =>
            {
                var t = U.Col(U.T(l, 11.5, P.Dim), U.T(v, 18, b, FontWeights.SemiBold, true), U.T(sub, 11.5, P.Dim2)); t.Margin = new Thickness(0, 0, 14, 4); tiles.Children.Add(t);
            };
            bool cmp = usual.G >= 3; Func<double, string> f1 = v => v.ToString("0.0", inv);
            tile("Won – lost", s.W + " – " + s.L, s.W > s.L ? (Brush)P.Green : s.L > s.W ? P.Red : P.Text, s.W + s.L == 0 ? s.G + (s.G == 1 ? " game" : " games") : Math.Round(100.0 * s.W / (s.W + s.L)) + "% won");
            tile("K / D / A", s.K + " / " + s.D + " / " + s.A, P.Text, s.G + (s.G == 1 ? " game" : " games"));
            tile("KDA", double.IsNaN(s.Kda) ? "–" : f1(s.Kda), !cmp || double.IsNaN(s.Kda) ? (Brush)P.Text : s.Kda >= usual.Kda ? P.Green : P.Orange, cmp ? "your usual " + f1(usual.Kda) : "kills + assists per death");
            bool per = s.Counted >= 1 && usual.Counted >= 1; double d10 = per ? s.D * 10 / s.Counted : double.NaN, u10 = per ? usual.D * 10 / usual.Counted : double.NaN;
            tile("Deaths / 10 min", per ? f1(d10) : "–", !per || !cmp ? (Brush)P.Text : d10 <= u10 ? P.Green : P.Orange, per && cmp ? "your usual " + f1(u10) : "");
            tile("Impact score", double.IsNaN(s.Impact) ? "–" : Math.Round(s.Impact).ToString(inv), double.IsNaN(s.Impact) ? (Brush)P.Dim : IeBrush(s.Impact), double.IsNaN(s.Impact) ? "no scored game yet" : double.IsNaN(usual.Impact) ? "average, of 100" : "your usual " + Math.Round(usual.Impact));
            tile("Time in matches", s.Mins >= 60 ? (int)(s.Mins / 60) + " h " + (int)(s.Mins % 60) + " min" : Math.Round(s.Mins) + " min", P.Text, "");
            sp.Children.Add(tiles); sessionBar206.Child = sp;
        }
        // the list on the left when THIS SESSION is open: only its games, newest first
        void FillSessionList206()
        {
            var games = SessionGames206(); var top = U.T("Games played", 15, P.Text, FontWeights.SemiBold, true); gamesHead.Children.Add(top);
            foreach (var m in games) gamesList.Children.Add(GameRow(m));
            var all = U.T("All your games ▸", 12, P.Yellow); all.Margin = new Thickness(0, 10, 0, 0); all.Tag = "session:all"; Link(all, "Open the library of every saved game", () => Show("match")); gamesList.Children.Add(all);
            FillSessionBar206();
        }

        // ---- READ & SAVED: only what you kept or wrote yourself. The collector writes its kills, deaths and ults on a game as notes
        // ("src": "inbox"); that game isn't one you saved, and its lines belong on the match page.
        static bool AutoMark206(object mark) { return J.S(mark, "src") == "inbox"; }
        internal static bool KeptByYou206(object saved)
        {
            if (saved == null) return false; var marks = J.A(saved, "marks");
            return J.G(saved, "mine") is bool || J.S(saved, "note") != "" || J.A(saved, "tags").Length > 0 || marks.Length == 0 || marks.Any(m => !AutoMark206(m));
        }
        bool KeptByYou206(string id) { object v; return ReplaySaved.TryGetValue(id, out v) && KeptByYou206(v); }

        void SessionSelfTests206(Action<string, Action> step)
        {
            step("2.0.6 this session: only the newest sitting, its totals, the last one stays until a new game", () =>
            {
                if (!SessionIsNow206(1000, 1000 + 44 * 60, false) || SessionIsNow206(1000, 1000 + 50 * 60, false) || !SessionIsNow206(1000, 1000 + 50 * 60, true) || SessionIsNow206(1000, 1000 + 80 * 60, true) || SessionIsNow206(double.NaN, 1, true)) throw new Exception("this or last session");
                Func<string, int, int, int, double, object> g = (o, k, d, a, mins) => new Dictionary<string, object> { { "out", o }, { "k", k }, { "d", d }, { "a", a }, { "dur", mins * 60 } };
                var s = Sums206(new[] { g("win", 10, 2, 5, 10), g("loss", 5, 3, 0, 20), g("", 1, 0, 0, 5) }); if (s.G != 3 || s.W != 1 || s.L != 1 || s.K != 16 || s.Mins != 35 || Math.Abs(s.Kda - 4.2) > 0.001) throw new Exception("totals");
                {   // 3.0.2: a game without your numbers counts as played and won, and changes no average; it goes when the match list has the game
                    var bare = new Dictionary<string, object> { { "m:x", new Dictionary<string, object> { { "nk", true }, { "t", 5000.0 }, { "hero", "1036" }, { "out", "win" }, { "dur", 600.0 }, { "mode", "Quick Play" }, { "matchId", "x" } } }, { "m:y", new Dictionary<string, object> { { "t", 9000.0 }, { "hero", "1036" }, { "k", 3 } } } };
                    var known = new Dictionary<string, object> { { "id", "a" }, { "t", 1000.0 }, { "out", "loss" }, { "k", 6 }, { "d", 3 }, { "a", 0 }, { "dur", 600.0 } };
                    var wb = WithBare302(new object[] { known }, bare); if (wb.Count != 2 || J.S(wb[0], "id") != "inbox:m:x") throw new Exception("a game without numbers isn't listed: " + wb.Count);
                    var sb = Sums206(wb); if (sb.G != 2 || sb.W != 1 || sb.Mins != 20 || sb.Counted != 10 || sb.Kda != 2) throw new Exception("a game without numbers changed the averages");
                    known["id"] = "x"; if (WithBare302(new object[] { known }, bare).Count != 1) throw new Exception("listed twice"); if (!double.IsNaN(Sums206(new[] { wb[0] }).Kda)) throw new Exception("KDA from nothing"); if (!(GameRow(wb[0]) is FrameworkElement)) throw new Exception("no row");
                }
                if (Sums206(new object[0]).G != 0) throw new Exception("no games");
                var games = SessionGames206(); string kp = page, ki = inspectId, kt = inspectTab; bool kn = narrow; if (games.Count == 0) return;
                Func<DependencyObject, IEnumerable<DependencyObject>> tree = null; tree = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => tree(c))); Func<string, int> count = t => tree(content).OfType<FrameworkElement>().Count(x => Equals(x.Tag, t));
                try
                {
                    foreach (bool nw in new[] { false, true })
                    {
                        narrow = nw; inspectId = ""; Show("session"); if (count("session:title") != 1 || count("sessions:row") != games.Count || count("match:inspectcard") != 1) throw new Exception("page: " + count("sessions:row") + " rows for " + games.Count + " games");
                        if (inspectId != J.S(games[0], "id")) throw new Exception("the newest game isn't open"); string last = J.S(games[games.Count - 1], "id"); InspectGame(last, "analysis"); if (page != "session" || inspectId != last) throw new Exception("a game of the session left the page");
                        RenderLiveNow(); if (count("sessions:row") != games.Count) throw new Exception("a redraw changed the list");
                    }
                    var old = J.A(J.G(D, "player"), "recent").FirstOrDefault(m => !games.Any(x => J.S(x, "id") == J.S(m, "id"))); if (old != null) { InspectGame(J.S(old, "id"), "analysis"); if (page != "match") throw new Exception("an older game belongs to the library"); }
                }
                finally { narrow = kn; inspectId = ki; inspectTab = kt; Show(kp); }
            });
            step("2.0.6 same match twice: a known mode replaces Other, never the other way round", () =>
            {
                Func<string, Dictionary<string, object>> e = m => new Dictionary<string, object> { { "mode", m }, { "map", "X" } };
                var a = e("Other"); if (!FillMissing(a, e("Quick Play")) || J.S(a, "mode") != "Quick Play" || FillMissing(a, e("Other")) || FillMissing(a, e("Competitive")) || J.S(a, "mode") != "Quick Play") throw new Exception("mode " + J.S(a, "mode"));
            });
            step("2.0.6 read & saved: games the collector filled in aren't listed as yours, your notes are", () =>
            {
                Func<string, object> mk = src => { var d = new Dictionary<string, object> { { "at", "1:09" }, { "n", "Kill" } }; if (src != "") d["src"] = src; return d; };
                Func<object[], Dictionary<string, object>> sv = marks => new Dictionary<string, object> { { "note", "" }, { "tags", new object[0] }, { "marks", marks } };
                if (KeptByYou206(sv(new[] { mk("inbox") })) || !KeptByYou206(sv(new[] { mk("inbox"), mk("") })) || !KeptByYou206(sv(new object[0])) || KeptByYou206((object)null)) throw new Exception("who saved it"); var n = sv(new[] { mk("inbox") }); n["note"] = "x"; if (!KeptByYou206(n)) throw new Exception("a note of yours");
                const string id = "selftest_auto_game"; string kp = page; ReplaySaved[id] = sv(new[] { mk("inbox") });
                try
                {
                    if (GamesWithNotes().Contains(id)) throw new Exception("automatic lines shown as your notes"); if (NotesFor(id).Count != 1) throw new Exception("the match page lost them");
                    ToggleSaved(new LiveMatchRow { Id = id }); if (!KeptByYou206(id)) throw new Exception("Save did nothing"); ToggleSaved(new LiveMatchRow { Id = id }); if (KeptByYou206(id) || !ReplaySaved.ContainsKey(id)) throw new Exception("un-saving must keep the match's lines");
                }
                finally { ReplaySaved.Remove(id); Show(kp); }
            });
        }
    }
}
