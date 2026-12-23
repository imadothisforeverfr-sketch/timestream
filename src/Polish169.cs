// Timestream - 1.6.9 polish pass (user GO, 2026-12-17): MATCH roster card, the no-live-match-ID strip, the local match
// breakdown, and your saved notes shown in the app.
//
// Everything here is read from files on this PC that Timestream already keeps:
//   data\match-stats.json   your own stat line per game + the per-role lobby averages (never names), read only
//   data\replays.json       saved replays: note, tags, timestamped marks ("marks"), and (new) "pending": notes typed during a
//                           match before it has an ID; they move onto the game's marks once the game is listed
//   data\moments.json       moments, death causes and pasted replay events (Impact.cs / ReplayEvents.cs)
//   data.json               player.recent (your games), player.ie (your usual Impact Score)
// No other players are looked up and nothing new is fetched. ImpactEngine and subroles.json are not touched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ---------------------------------------------------------------- reusable grouped roster card
        // A card of groups. Each group: a header (title + sub on the left, summary chips on the right: games, win rate, delta),
        // then compact rows (hero icon strip, label + sub line, a right-hand value). Used by MATCH > YOUR SESSIONS.
        internal class RosterRow { public string Label, Sub, Right, RightTip; public Brush LabelBrush, RightBrush; public List<Hero> Heroes = new List<Hero>(); public Action Click; public string Tag; }
        internal class RosterGroup { public string Title, Sub; public List<Tuple<string, Brush, string>> Chips = new List<Tuple<string, Brush, string>>(); public List<RosterRow> Rows = new List<RosterRow>(); public bool Folded; public Action Toggle; }

        UIElement RosterCard(string title, string tag, string intro, List<RosterGroup> groups, string empty, Func<FrameworkElement> emptyView = null)
        {
            var s = new StackPanel { Tag = tag };
            s.Children.Add(U.Section(title));
            if (intro != "") { var it = U.T(intro, 12, P.Dim); it.TextWrapping = TextWrapping.Wrap; it.Margin = new Thickness(0, -4, 0, 8); s.Children.Add(it); }
            if (groups.Count == 0) { s.Children.Add(emptyView != null ? emptyView() : U.T(empty, 13, P.Dim)); return U.Card(s); }
            foreach (var g in groups)
            {
                var gb = new StackPanel();
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6), Tag = tag + ":head" };
                var chips = U.Wrap(); chips.HorizontalAlignment = HorizontalAlignment.Right;
                foreach (var c in g.Chips)
                {
                    var ch = U.Chip(c.Item1, c.Item2, P.Panel, null, 11.5); ch.Margin = new Thickness(6, 0, 0, 0); if (c.Item3 != "") ch.ToolTip = c.Item3; chips.Children.Add(ch);
                }
                DockPanel.SetDock(chips, Dock.Right); head.Children.Add(chips);
                var tl = U.Row(U.T((g.Toggle != null ? (g.Folded ? "▸ " : "▾ ") : "") + g.Title, 13.5, P.Text, FontWeights.Bold));
                if (g.Folded)
                {   // folded: the heroes played, as a compact strip beside the title
                    var seen = new HashSet<string>();
                    foreach (var h in g.Rows.SelectMany(r => r.Heroes)) { if (!seen.Add(h.Id) || seen.Count > 6) continue; var av = U.Avatar(h, 20); av.Margin = new Thickness(seen.Count == 1 ? 10 : 2, 0, 0, 0); av.ToolTip = h.Name; av.VerticalAlignment = VerticalAlignment.Center; tl.Children.Add(av); }
                }
                var ht = U.Col(tl); if (g.Sub != "") ht.Children.Add(U.T(g.Sub, 11.5, P.Dim2));
                ht.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ht);
                if (g.Toggle != null) { var tg = g.Toggle; U.Click(head, tg); head.Background = Brushes.Transparent; head.ToolTip = g.Folded ? "Show the games" : "Fold"; }
                if (g.Folded) head.Margin = new Thickness(0);
                gb.Children.Add(head);
                if (!g.Folded) foreach (var r in g.Rows) gb.Children.Add(RosterRowView(r));
                var frame = new Border { Child = gb, Background = P.B("#181B20", 0.45), BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 8), Margin = new Thickness(0, 0, 0, 8) };
                s.Children.Add(frame);
            }
            return U.Card(s);
        }
        UIElement RosterRowView(RosterRow r)
        {
            var g = U.Cols(-84, 1, -64);
            var strip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var h in r.Heroes.Take(3)) { var av = U.Avatar(h, 24); av.Margin = new Thickness(0, 0, 3, 0); av.ToolTip = h.Name; strip.Children.Add(av); }
            g.Children.Add(U.At(strip, 0));
            var mid = U.Col(U.T(r.Label, 12.5, r.LabelBrush ?? P.Text, FontWeights.SemiBold)); if (r.Sub != "") mid.Children.Add(U.T(r.Sub, 11, P.Dim2));
            mid.VerticalAlignment = VerticalAlignment.Center; ((TextBlock)mid.Children[0]).TextTrimming = TextTrimming.CharacterEllipsis;
            g.Children.Add(U.At(mid, 1));
            var rt = U.T(r.Right ?? "", 14, r.RightBrush ?? P.Text, FontWeights.Bold); rt.HorizontalAlignment = HorizontalAlignment.Right; rt.VerticalAlignment = VerticalAlignment.Center;
            if (!string.IsNullOrEmpty(r.RightTip)) rt.ToolTip = r.RightTip;
            g.Children.Add(U.At(rt, 2));
            var b = HoverRow(g); b.Tag = r.Tag;
            if (r.Click != null) U.Click(b, r.Click);
            return b;
        }
        // a row with a soft highlight under the mouse (MY POOL ledger, roster rows)
        static Border HoverRow(UIElement child)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(-6, 1, -6, 1), Background = Brushes.Transparent };
            var hover = P.B("#2A2F4A", 0.55);
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            return b;
        }

        // ---- MATCH > YOUR SESSIONS: your games grouped into sessions (less than 45 minutes between games), newest first
        internal static List<List<object>> SessionGroups(IEnumerable<object> recent, double gapSecs)
        {
            var list = recent.Where(m => !double.IsNaN(J.N(m, "t"))).OrderByDescending(m => J.N(m, "t")).ToList();
            var groups = new List<List<object>>();
            foreach (var m in list)
            {
                var last = groups.Count == 0 ? null : groups[groups.Count - 1];
                if (last != null)
                {
                    // 't' is when a game ENDED (build.py: played_at = start + duration): the gap runs from this game's end to the newer game's start
                    var newer = last[last.Count - 1]; double nd = J.N(newer, "dur"); if (double.IsNaN(nd)) nd = 0;
                    if (J.N(newer, "t") - nd - J.N(m, "t") <= gapSecs) { last.Add(m); continue; }
                }
                groups.Add(new List<object> { m });
            }
            return groups;
        }
        UIElement SessionsCard()
        {
            var recent = J.A(J.G(D, "player"), "recent");
            double usual = J.N(J.G(J.G(D, "player"), "ie"), "avg");
            var groups = new List<RosterGroup>();
            int gi = -1;
            foreach (var sess in SessionGroups(recent, 45 * 60).Take(3))
            {
                gi++; int gix = gi;
                int w = sess.Count(m => J.S(m, "out") == "win"), l = sess.Count(m => J.S(m, "out") == "loss");
                var ies = sess.Select(m => J.N(m, "ie")).Where(v => !double.IsNaN(v)).ToList();
                var first = sess[sess.Count - 1]; double fd = J.N(first, "dur"); var t0 = UnixToLocal(J.N(first, "t") - (double.IsNaN(fd) ? 0 : fd));   // the first game's start
                var g = new RosterGroup
                {
                    Title = t0.ToString("ddd MMM d", CultureInfo.InvariantCulture) + "  ·  from " + t0.ToString("HH:mm", CultureInfo.InvariantCulture),
                    Sub = string.Join(" + ", sess.Select(m => J.S(m, "mode")).Where(x => x != "").Distinct())
                };
                g.Chips.Add(Tuple.Create(sess.Count + (sess.Count == 1 ? " game" : " games") + " · " + w + "W " + l + "L", (Brush)P.Text, ""));
                if (w + l > 0) { double wr = 100.0 * w / (w + l); g.Chips.Add(Tuple.Create(Math.Round(wr) + "% WR", wr >= 50 ? (Brush)P.Green : P.Red, "Win rate in this session")); }
                if (ies.Count > 0)
                {
                    double avg = ies.Average(); string dt = double.IsNaN(usual) ? "" : "  " + (avg - usual >= 0 ? "+" : "−") + Math.Abs(Math.Round(avg - usual));
                    g.Chips.Add(Tuple.Create("Impact " + Math.Round(avg) + dt, IeBrush(avg), "Average Impact Score of the scored games in this session" + (double.IsNaN(usual) ? "" : ", against your usual " + Math.Round(usual))));
                }
                g.Folded = gi == 0 ? sessionsFolded.Contains(0) : !sessionsFolded.Contains(gi);   // newest open, older folded; a click flips it
                g.Toggle = () => { if (!sessionsFolded.Remove(gix)) sessionsFolded.Add(gix); Show("match"); };
                foreach (var m in sess.Take(8))
                {
                    string id = J.S(m, "id"), src; var segs = SegsOf(id, J.S(m, "h"), out src);
                    var hs = segs.Select(x => Get(x.Id)).Where(x => x != null).ToList(); if (hs.Count == 0 && Get(J.S(m, "h")) != null) hs.Add(Get(J.S(m, "h")));
                    string o = J.S(m, "out"); double ie = J.N(m, "ie");
                    g.Rows.Add(new RosterRow
                    {
                        Label = (o == "win" ? "WIN" : o == "loss" ? "LOSS" : "—") + "   " + (hs.Count > 0 ? string.Join(" → ", hs.Select(x => x.Name)) : "Unknown hero") + "   " + J.S(m, "k") + "/" + J.S(m, "d") + "/" + J.S(m, "a"),
                        LabelBrush = o == "win" ? (Brush)P.Green : o == "loss" ? (Brush)P.Red : P.Text,
                        Sub = (J.S(m, "map") != "" ? J.S(m, "map") : "Unknown map") + "  ·  " + J.S(m, "mode") + "  ·  " + UnixToLocal(J.N(m, "t")).ToString("HH:mm", CultureInfo.InvariantCulture) + (MarkerCount(id) > 0 ? "  ·  ⏱ " + MarkerCount(id) : ""),
                        Right = double.IsNaN(ie) ? "—" : Math.Round(ie).ToString(CultureInfo.InvariantCulture), RightBrush = IeBrush(ie), RightTip = double.IsNaN(ie) ? "No Impact Score for this game yet" : "Impact Score " + Math.Round(ie) + " / 100",
                        Heroes = hs, Tag = "sessions:row", Click = () => InspectGame(id, "analysis")
                    });
                }
                groups.Add(g);
            }
            return RosterCard("Your sessions", "match:sessions", "Your saved games grouped into sessions (less than 45 minutes apart). Click a game for its breakdown.", groups, "No saved games yet. They show here after a refresh.", () => GamesEmpty("Sessions"));
        }
        readonly HashSet<int> sessionsFolded = new HashSet<int>();   // flipped from the default (newest open, older folded)
        static DateTime UnixToLocal(double t) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(double.IsNaN(t) ? 0 : t).ToLocalTime(); }

        // ---------------------------------------------------------------- in a match with no live match ID
        // RivalsVision's public status says "in a match" but a match has no ID until it is listed afterwards. Instead of empty rows,
        // a small status strip says so and keeps COUNTER PICK, a note for this match, and the end-of-match capture one click away.
        internal static string NoIdText(string status, string err)
        {
            if (err != "") return "Live status unavailable right now. Counter pick, notes and the end-of-match capture still work.";
            if (status == "in_game_old") return "Last seen in a match. No live match ID yet: the game gets one once it is listed after it ends.";
            return "In game. No live match ID yet: the game gets one once it is listed after it ends. Everything below still works now.";
        }
        string liveNoteDraft = "";
        void LiveNoIdStrip(StackPanel sp, string status)
        {
            var box = new StackPanel();
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = liveErr != "" ? P.Orange : P.Yellow, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var tx = U.T(NoIdText(status, liveErr), 12.5, P.Text); tx.TextWrapping = TextWrapping.Wrap; tx.VerticalAlignment = VerticalAlignment.Center;
            var top = new DockPanel(); DockPanel.SetDock(dot, Dock.Left); top.Children.Add(dot); top.Children.Add(tx);
            box.Children.Add(top);
            var acts = U.Wrap(); acts.Margin = new Thickness(11, 6, 0, 0);
            var cp = RowAct("COUNTER PICK", () => Show("counter")); cp.Tag = "live:noid:counter"; acts.Children.Add(cp);
            var rs = RowAct("Read my screen (" + MatchHotkeyText() + ")", ReadScreenNow); rs.ToolTip = "After the match, on the end-of-match scoreboard: reads it off your screen (pixels only)."; acts.Children.Add(rs);
            // a note for this match: kept as "pending" in replays.json and moved onto the game when it is listed
            var nt = new TextBox { Width = 280, FontSize = 12.5, MaxLength = 160, Text = liveNoteDraft, Tag = "live:noid:note", ToolTip = "A note for this match. It joins the game's notes once the game is listed." };
            nt.TextChanged += (s, e) => liveNoteDraft = nt.Text;
            Action add = () => { if (AddPendingNote(nt.Text)) { liveNoteDraft = ""; RenderLive(); } };
            nt.KeyDown += (s, e) => { if (e.Key == Key.Enter) { add(); e.Handled = true; } };
            var nl = U.T("Note for this match", 10.5, P.Dim, FontWeights.Bold); nl.VerticalAlignment = VerticalAlignment.Center; nl.Margin = new Thickness(10, 0, 0, 4); acts.Children.Add(nl);
            var nf = U.Field(nt); nf.Margin = new Thickness(6, 0, 4, 4); acts.Children.Add(nf);
            var ab = RowAct("+ Note", add); ab.Tag = "live:noid:add"; acts.Children.Add(ab);
            box.Children.Add(acts);
            var pend = PendingNotes();
            if (pend.Count > 0)
            {
                var pl = U.T("Notes waiting for this game: " + string.Join("  ·  ", pend.Select(p => (J.S(p, "at") != "" ? J.S(p, "at") + " " : "") + J.S(p, "n"))), 11.5, P.Yellow);
                pl.TextWrapping = TextWrapping.Wrap; pl.Margin = new Thickness(11, 2, 0, 0); pl.Tag = "live:noid:pending"; box.Children.Add(pl);
            }
            var b = new Border { Child = box, Tag = "live:noid", Background = P.B("#E9BE62", 0.05), BorderBrush = P.B("#E9BE62", 0.28), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 6), Margin = new Thickness(0, 0, 0, 8) };
            sp.Children.Add(b);
        }
        List<Dictionary<string, object>> PendingNotes()
        {
            return J.A(Replays(), "pending").OfType<Dictionary<string, object>>().ToList();
        }
        bool AddPendingNote(string text)
        {
            string n = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); if (n == "") return false; if (n.Length > 160) n = n.Substring(0, 160);
            string at = "";
            if (liveGameStart != DateTime.MinValue) { var ts = DateTime.Now - liveGameStart; at = ts.TotalHours >= 1 ? ((int)ts.TotalHours) + ":" + ts.Minutes.ToString("00") + ":" + ts.Seconds.ToString("00") : ((int)ts.TotalMinutes) + ":" + ts.Seconds.ToString("00"); }
            var l = PendingNotes(); l.Add(new Dictionary<string, object> { { "t", UnixNow() }, { "at", at }, { "n", n } });
            Replays()["pending"] = l.Skip(Math.Max(0, l.Count - 20)).Cast<object>().ToArray();
            SaveReplays();
            return true;
        }
        // called after a reload: pending notes written before the newest listed game ended go onto that game (as ⏱ marks)
        // gameEnd is the game's 't' (when it ENDED); a note counts from 2 minutes before its start to 10 minutes after its end
        internal static List<Dictionary<string, object>> PendingFor(List<Dictionary<string, object>> pending, double gameEnd, double dur)
        {
            double start = gameEnd - (double.IsNaN(dur) ? 1800 : dur);
            return pending.Where(p => J.N(p, "t") >= start - 120 && J.N(p, "t") <= gameEnd + 600).ToList();
        }
        void AttachPendingNotes()
        {
            var pend = PendingNotes(); if (pend.Count == 0) return;
            var r = J.G(J.G(D, "mine"), "recap"); string uid = J.S(J.G(r, "ie"), "uid"); if (uid == "") uid = J.S(J.A(J.G(D, "player"), "recent").FirstOrDefault(), "id");
            var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == uid); if (rec == null) return;
            var mine = PendingFor(pend, J.N(rec, "t"), J.N(rec, "dur")); if (mine.Count == 0) return;   // no match yet: they stay readable on MATCH > YOUR NOTES
            var e = SavedEntry(uid); if (e == null) return;
            var marks = J.A(e, "marks").ToList();
            foreach (var p in mine) marks.Add(new Dictionary<string, object> { { "at", J.S(p, "at") == "" ? "0:00" : J.S(p, "at") }, { "n", J.S(p, "n") } });
            e["marks"] = marks.Take(50).ToArray();
            Replays()["pending"] = pend.Where(p => !mine.Contains(p)).Cast<object>().ToArray();
            SaveReplays();
            PartyToast(mine.Count + (mine.Count == 1 ? " note" : " notes") + " from the match added to the game (★ saved replays).");
        }

        // ---------------------------------------------------------------- local match breakdown (MATCH > MATCH BREAKDOWN)
        string inspectId = "", inspectTab = "analysis";
        Border liveInspectHost;
        Dictionary<string, object> matchStatsCache; DateTime matchStatsAt;
        Dictionary<string, object> MatchStats()
        {
            if (matchStatsCache != null && (DateTime.Now - matchStatsAt).TotalSeconds < 30) return matchStatsCache;
            string p = System.IO.Path.Combine(root, "data", "match-stats.json");   // read only
            try { matchStatsCache = System.IO.File.Exists(p) ? (ReadJson(p) ?? new Dictionary<string, object>()) : new Dictionary<string, object>(); }
            catch { matchStatsCache = new Dictionary<string, object>(); }
            matchStatsAt = DateTime.Now; return matchStatsCache;
        }
        void InspectGame(string id, string tab)
        {
            inspectId = id; inspectTab = tab == "analysis" && HasReview206(id) ? "review" : tab;   // 2.0.6: a game with a full review opens on it
            if (page == "session" && !SessionGames206().Any(m => J.S(m, "id") == id)) Show("match"); else if (!OnMatches206) Show("match"); else { RenderLive(); if (gamesPageScroll != null) gamesPageScroll.ScrollToTop(); }
        }
        // per 10 minutes; NaN when the value or the length is missing
        internal static double Per10(double v, double dur) { return double.IsNaN(v) || double.IsNaN(dur) || dur <= 0 ? double.NaN : v * 600 / dur; }
        internal static string Num(double v, string fmt) { return double.IsNaN(v) ? "—" : v.ToString(fmt, CultureInfo.InvariantCulture); }
        internal static string KdaText(double k, double d, double a) { if (double.IsNaN(k) || double.IsNaN(d) || double.IsNaN(a)) return "—"; return ((k + a) / Math.Max(1, d)).ToString("0.0", CultureInfo.InvariantCulture); }

        void FillInspect()
        {
            if (liveInspectHost == null) return;
            var list = LiveList();
            if (inspectId == "" || (!list.Any(r => r.Id == inspectId) && !ReplaySaved.ContainsKey(inspectId) && J.G(MatchStats(), inspectId) == null && !HasReview206(inspectId)))
            {
                inspectId = list.Count > 0 ? list[0].Id : "";
                if (inspectTab == "analysis" && HasReview206(inspectId)) inspectTab = "review";
            }
            liveInspectHost.Child = Safe("match breakdown", () => MatchInspect(inspectId));
        }
        UIElement MatchInspect(string id)
        {
            var sp = new StackPanel { Tag = "inspect:card" };
            var head = new DockPanel();
            if (id == "") { sp.Children.Add(GamesEmpty("Breakdowns (result, K/D/A, damage and healing against your lobby)")); return sp; }
            var row = LiveList().FirstOrDefault(r => r.Id == id);
            var sv = J.G(ReplaySaved, id); var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id);
            var ms = J.G(MatchStats(), id); var me = J.G(ms, "me");
            string outc = row != null ? row.Out : J.S(sv ?? rec, "out"); string map = row != null ? row.Map : J.S(sv ?? rec, "map"), mode = row != null ? row.Mode : J.S(sv ?? rec, "mode");
            double k = row != null ? row.K : J.N(sv ?? rec, "k"), d = row != null ? row.D : J.N(sv ?? rec, "d"), a = row != null ? row.A : J.N(sv ?? rec, "a");
            if (me != null) { if (!double.IsNaN(J.N(me, "k"))) k = J.N(me, "k"); if (!double.IsNaN(J.N(me, "d"))) d = J.N(me, "d"); if (!double.IsNaN(J.N(me, "a"))) a = J.N(me, "a"); }
            // 2.0.6: a game older than the match list, opened from YOU: its full review still knows the result and the line
            var rv = ReviewOf206(id); if (row == null && rv != null) { var rm = J.G(rv, "me"); if (outc == "") outc = J.S(rv, "out"); if (map == "") map = J.A(rv, "rounds").Select(x => J.S(x, "map")).FirstOrDefault(x => x != "") ?? ""; if (double.IsNaN(k)) k = J.N(rm, "k"); if (double.IsNaN(d)) d = J.N(rm, "d"); if (double.IsNaN(a)) a = J.N(rm, "a"); }
            var og = OwnGame206(id); if (row == null && og != null) { if (outc == "") outc = J.S(og.Raw, "out"); if (map == "") map = og.Map; if (mode == "") mode = og.Mode; if (double.IsNaN(k)) k = og.Num("k"); if (double.IsNaN(d)) d = og.Num("d"); if (double.IsNaN(a)) a = og.Num("a"); }
            double dur = J.N(ms, "dur"); if (double.IsNaN(dur) && row == null && rv != null) dur = J.N(rv, "end"); if (double.IsNaN(dur) && og != null) dur = og.Dur; if (double.IsNaN(dur)) dur = row != null ? row.Dur : J.N(rec, "dur");
            string src; var segs = SegsOf(id, row != null ? row.Hero : J.S(rec, "h"), out src); var h = Get(segs.Count > 0 ? segs[0].Id : J.S(me, "hero")) ?? Get(J.S(rv, "hero")) ?? Get(og != null ? og.Hero : "");

            // top summary strip: result + score, K/D/A, KDA, map / mode, length, Impact, replay ID
            var strip = U.Wrap(); strip.Tag = "inspect:strip"; strip.Margin = new Thickness(0, 0, 0, 8);
            Func<string, string, Brush, UIElement> tile = (label, value, fg) =>
            {
                var c = U.Col(U.T(label.Length < 6 && label != "DATA" ? label.Trim() : label.Substring(0, 1) + label.Substring(1).ToLowerInvariant(), 11, P.Dim2), U.T(value, 15.5, fg, FontWeights.SemiBold, true));
                return new Border { Child = c, Margin = new Thickness(0, 0, 26, 6) };   // 2.1: no boxes
            };
            if (h != null) { var av = U.Avatar(h, 44); av.Margin = new Thickness(0, 0, 14, 6); av.VerticalAlignment = VerticalAlignment.Center; strip.Children.Add(av); }
            LiveBoard bd; liveBoards.TryGetValue(id, out bd);
            string score = bd != null ? "  " + ScoreText(bd.Score[bd.MyCamp >= 0 ? bd.MyCamp : 0], bd.Score[bd.MyCamp >= 0 ? 1 - bd.MyCamp : 1], outc) : "";
            var rsc = J.A(ReviewOf206(id), "sc"); if (score == "" && rsc.Length == 2) score = "  " + ScoreText(rsc[0], rsc[1], outc);   // 2.0.6
            var rts = J.A(rec, "ts"); if (score == "" && rts.Length == 2) score = "  " + ScoreText(rts[0], rts[1], outc);   // your match list knows it for most games
            strip.Children.Add(tile("RESULT", (outc == "win" ? "WIN" : outc == "loss" ? "LOSS" : "—") + score, outc == "win" ? (Brush)P.Green : outc == "loss" ? (Brush)P.Red : P.Text));
            strip.Children.Add(tile("K/D/A", Num(k, "0") + " / " + Num(d, "0") + " / " + Num(a, "0"), P.Text));
            strip.Children.Add(tile("KDA ", KdaText(k, d, a), P.Text));
            strip.Children.Add(tile("MAP · MODE", (map != "" ? map : "—") + (mode != "" ? " · " + mode : ""), P.Text));
            if (segs.Count > 1 && src != "inferred" && dur > 0) strip.Children.Add(tile("HEROES", string.Join(" · ", segs.Select(x => { var he = Get(x.Id); int sc = (int)Math.Round(x.W * dur); return (he == null ? "?" : he.Name) + " " + sc / 60 + ":" + (sc % 60).ToString("00"); })), P.Text));   // 3.0.2
            strip.Children.Add(tile("LENGTH", double.IsNaN(dur) || dur <= 0 ? "—" : ((int)(dur / 60)) + ":" + ((int)(dur % 60)).ToString("00"), P.Text));
            double ie = J.N(rec, "ie"); strip.Children.Add(tile("IMPACT SCORE", double.IsNaN(ie) ? "—" : Math.Round(ie) + " / 100", IeBrush(ie)));
            // v1.7 pass 2: how complete this game's data is, and your markers (same numbers as COACH'S READ)
            bool ownLine = og != null && !double.IsNaN(og.Num("dmg")); var conf = tile("DATA", me != null || ownLine ? "Full line" : (sv ?? rec) != null && !double.IsNaN(k) ? "K/D/A only" : "—", me != null || ownLine ? (Brush)P.Green : P.Dim);
            ((FrameworkElement)conf).Tag = "inspect:conf"; ((FrameworkElement)conf).ToolTip = me != null || ownLine ? "Your stat line from your collector's file, your own match page or a scoreboard line you confirmed." : "Only kills, deaths and assists from the match list: low confidence.";
            strip.Children.Add(conf);
            if (MarkerCount(id) > 0) { var mt = tile("MARKERS", "⏱ " + MarkerCount(id), P.Yellow); ((FrameworkElement)mt).Tag = "inspect:markers"; strip.Children.Add(mt); }
            // codes fetched from public match pages show only while live match is on; a code you saved (★) is yours and always shows
            string code = RvLiveOn ? CodeFor(id) : ""; if (code == "") code = J.S(sv, "code");
            var idBox = U.Col(U.T("Replay ID", 11, P.Dim2));
            var idLine = U.Row(); var ct = U.T(code == "" ? "—" : code, 14, P.Text, FontWeights.Bold); ct.FontFamily = P.Mono; ct.VerticalAlignment = VerticalAlignment.Center; idLine.Children.Add(ct);
            if (code != "") { var cb = RowAct("Copy", () => CopyCode(code)); cb.Margin = new Thickness(8, 0, 0, 0); cb.Tag = "inspect:copy"; idLine.Children.Add(cb); }
            else if (row != null && row.HasReplay && RvLiveOn) { var gb = RowAct(liveFetching.Contains(id) ? "Getting…" : "Get code", () => LoadBoard(id, false)); gb.Margin = new Thickness(8, 0, 0, 0); idLine.Children.Add(gb); }
            idBox.Children.Add(idLine);
            strip.Children.Add(new Border { Child = idBox, Margin = new Thickness(0, 0, 8, 6), Visibility = code == "" && !(row != null && row.HasReplay && RvLiveOn) ? Visibility.Collapsed : Visibility.Visible });
            { var mp = MapThumb(map); if (mp != null && !narrow) { var hr = new DockPanel(); DockPanel.SetDock(mp, Dock.Right); hr.Children.Add(mp); hr.Children.Add(strip); sp.Children.Add(hr); } else sp.Children.Add(strip); }
            { string pl206 = PlaceLine206(id); if (pl206 != "") { var pt = Line206(pl206, 13, P.Yellow); pt.Tag = "inspect:place"; pt.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(pt); } }   // 2.1 (Bests206.cs)
            if (whyCard != null && OnMatches206) whyCard.Visibility = LivePostPending || id == "" || id == J.S(J.G(J.G(J.G(D, "mine"), "recap"), "ie"), "uid") ? Visibility.Visible : Visibility.Collapsed;   // the score's reasons belong to the newest game
            var tools = (row ?? LiveRowOf(rec)) != null ? Safe("game tools", () => GameTools(row ?? LiveRowOf(rec))) as StackPanel : null;

            // tabs
            var tabs = U.Wrap(); tabs.Margin = new Thickness(0, 0, 0, 8); tabs.Tag = "inspect:tabs";
            foreach (var t in new[] { new[] { "review", "Full review" }, new[] { "scoreboard", "Scoreboard" }, new[] { "analysis", "Analysis" }, new[] { "coach", "Coach & map" }, new[] { "notes", "Notes" + (NotesFor(id).Count > 0 ? " " + NotesFor(id).Count : "") } })
            {
                string key = t[0]; var tb = U.SubTab(t[1], inspectTab == key, () => { inspectTab = key; RenderLive(); }, 12); tb.Tag = "inspect:tab:" + key; tabs.Children.Add(tb);
            }
            // one line: the parts of the page on the left, what you can do with the game on the right; an open editor goes under it
            if (tools != null && !narrow && tools.Children.Count > 0)
            {
                var tw = tools.Children[0] as FrameworkElement; tools.Children.RemoveAt(0); tw.Margin = new Thickness(12, 0, 0, 8); tw.VerticalAlignment = VerticalAlignment.Center;
                var line = new DockPanel(); DockPanel.SetDock(tw, Dock.Right); line.Children.Add(tw); line.Children.Add(tabs); sp.Children.Add(line); if (tools.Children.Count > 0) sp.Children.Add(tools);
            }
            else { if (tools != null) sp.Children.Add(tools); sp.Children.Add(tabs); }
            if (inspectTab == "scoreboard") sp.Children.Add(BoardTab206(id) ?? InspectScoreboard(id, row, bd));   // 2.0.6: a replay file has everyone (Board206.cs)
            else if (inspectTab == "notes") sp.Children.Add(InspectNotes(id));
            else if (inspectTab == "review") sp.Children.Add(Safe("full review", () => ReviewTab206(id)));   // 2.0.6 (Review206.cs)
            else if (inspectTab == "coach") sp.Children.Add(Safe("coach's read", () => InspectCoach(id, mode, map, outc)));   // v1.7 (Engine17.cs)
            else { sp.Children.Add(InspectAnalysis(ms, me, dur, h, InboxEntryFor(id, h != null ? h.Id : "", double.NaN), id)); { var dg = Safe("diagnostics", () => DiagnosticsBlock(CoachRecord(id, mode, map, outc), true)); if (dg != null) { ((FrameworkElement)dg).Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(dg); } } sp.Children.Add(LobbyInsights(id, row, bd)); }   // 2.0.1 diagnostics
            return sp;
        }
        UIElement InspectScoreboard(string id, LiveMatchRow row, LiveBoard bd)
        {
            if (bd != null) return BoardView(bd, id);
            var s = new StackPanel { Tag = "inspect:board" };
            string why = !RvLiveOn ? "Both teams' scoreboard isn't saved for this game. Your own numbers are under Full review and Analysis."
                : row != null && !row.HasReplay ? "This game has no public match page any more. Your own numbers are under Analysis."
                : liveFetching.Contains(id) ? "Loading the scoreboard…" : "Not loaded. Names and numbers of other players are shown, never saved.";
            var t = U.T(why, 12.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
            if (RvLiveOn && row != null && row.HasReplay && !liveFetching.Contains(id)) { var lb = U.Button("Load scoreboard", () => LoadBoard(id, false)); var lr = U.Row(lb); lr.Margin = new Thickness(-5, 8, 0, 0); s.Children.Add(lr); }
            return s;
        }
        // bars: your number per 10 minutes against the lobby average for your role (from the same match page), side by side
        UIElement InspectAnalysis(object ms, object me, double dur, Hero h, object inboxEntry = null, string gameId = null)
        {
            var s = new StackPanel { Tag = "inspect:analysis" };
            if (me == null)
            {   // 2.0.4: no match page: your collector line or your confirmed screen read fills the breakdown, with where it came from
                string prov204; double dur204; var syn = SynthMe204(gameId, inboxEntry, out prov204, out dur204);
                if (syn != null) { me = syn; if (double.IsNaN(dur) || dur <= 0) dur = dur204; s.Children.Add(ProvChip(prov204, "inspect:prov204")); }
            }
            if (me == null)
            {
                s.Children.Add(EmptyState("", "No stat line saved for this game yet. Add a replay file, or read the end-of-match scoreboard after your next game.", ActUpdate(), ActReadScreen())); return s;
            }
            string role = J.S(me, "role"); if (role == "" && h != null) role = h.Role;
            var lob = J.G(J.G(ms, "lobby"), role);
            Func<string, double> mine10 = key => Per10(J.N(me, key), dur);
            Func<string, double> lob10 = key => J.N(lob, key);
            var cols = narrow ? U.Cols(1) : U.Cols(1, 1);
            var left = new StackPanel { Margin = new Thickness(0, 0, narrow ? 0 : 14, 0) }; var right = new StackPanel();
            left.Children.Add(CompareBar("Damage dealt", mine10("dmg"), lob10("dmg"), true));
            left.Children.Add(CompareBar("Healing given", mine10("heal"), lob10("heal"), true));
            right.Children.Add(CompareBar("Damage taken", mine10("tk"), lob10("tk"), null));
            // v1.7: the two numbers only the game's servers have, as one line instead of two empty bars
            var nc = new DockPanel { Tag = "inspect:notcaptured", Margin = new Thickness(0, 2, 0, 8) };
            double hrv = J.N(J.G(inboxEntry, "ln"), "hr"), brv = J.N(J.G(inboxEntry, "ln"), "br");   // 2.0.2: from the collector record when it had them
            string hrs = "collector"; if (double.IsNaN(hrv)) { hrv = J.N(J.G(ReviewOf206(gameId), "me"), "hr"); if (!double.IsNaN(hrv)) hrs = "full review"; }   // 2.0.6
            var ncv = U.T(double.IsNaN(hrv) && double.IsNaN(brv) ? LocalTimelineRecord.NotCaptured : (double.IsNaN(hrv) ? "—" : N0(hrv)) + " · " + (double.IsNaN(brv) ? "—" : N0(brv)) + " (" + hrs + ")", 12, P.Dim2); DockPanel.SetDock(ncv, Dock.Right); nc.Children.Add(ncv);
            nc.Children.Add(U.T("Healing received · Damage boost received", 12, P.Dim));
            nc.ToolTip = "The scoreboard doesn't show these. How they get filled:\n" + CaptureTip("hr", "br");
            right.Children.Add(nc);
            if (narrow) { s.Children.Add(left); s.Children.Add(right); }
            else { cols.Children.Add(U.At(left, 0)); cols.Children.Add(U.At(right, 1)); s.Children.Add(cols); }
            var lg = U.T("Per 10 minutes. The thin line is the lobby average for " + (role == "" ? "your role" : role.ToLowerInvariant() + "s") + " in this game.", 11, P.Dim2);
            lg.TextWrapping = TextWrapping.Wrap; lg.Margin = new Thickness(0, 2, 0, 10); s.Children.Add(lg);

            // the stat table
            var th = U.T("STAT BREAKDOWN", 11.5, P.Dim, FontWeights.Bold); th.Margin = new Thickness(0, 0, 0, 4); s.Children.Add(th);
            Func<Grid> newRow = () => U.Cols(1, -92, -92, -92, -110, -76);   // 2.0.6: YOUR USUAL
            string uh206 = h != null ? h.Id : J.S(me, "hero");
            var hg = newRow(); int ci = 0;
            foreach (var x in new[] { "", "THIS GAME", "PER 10 MIN", "YOUR USUAL", "LOBBY " + (role == "" ? "ROLE" : role.ToUpperInvariant()), "VS LOBBY" })
            { var t = U.T(x, 10, P.Dim2, FontWeights.Bold); if (ci > 0) t.HorizontalAlignment = HorizontalAlignment.Right; hg.Children.Add(U.At(t, ci++)); }
            s.Children.Add(hg);
            var stats = new[] { new[] { "k", "Kills", "0" }, new[] { "d", "Deaths", "0" }, new[] { "a", "Assists", "0" }, new[] { "fh", "Final hits", "0" }, new[] { "dmg", "Damage", "#,0" }, new[] { "tk", "Damage taken", "#,0" }, new[] { "heal", "Healing", "#,0" } };
            foreach (var st in stats)
            {
                double v = J.N(me, st[0]), p10 = Per10(v, dur), l10 = J.N(lob, st[0]);
                bool lowerBetter = st[0] == "d" || st[0] == "tk";
                double diff = double.IsNaN(p10) || double.IsNaN(l10) || l10 <= 0 ? double.NaN : (p10 - l10) / l10 * 100;
                var g = newRow();
                g.Children.Add(U.At(U.T(st[1], 12.5, P.Text), 0));
                var cells = new[] { Num(v, st[2]), Num(p10, st[2] == "0" ? "0.0" : "#,0"), Num(Usual206(MatchStats(), gameId, uh206, st[0]), st[2] == "0" ? "0.0" : "#,0"), Num(l10, st[2] == "0" ? "0.0" : "#,0"), double.IsNaN(diff) ? "—" : (diff >= 0 ? "+" : "−") + Math.Abs(Math.Round(diff)) + "%" };
                for (int i = 0; i < cells.Length; i++)
                {
                    Brush fg = i == 2 ? (Brush)P.Dim : i < 4 ? P.Text : double.IsNaN(diff) || Math.Abs(diff) < 10 ? P.Dim : ((diff > 0) != lowerBetter ? (Brush)P.Green : P.Red);
                    if (st[0] == "tk" && i == 4 && h != null && h.Is("Vanguard")) fg = P.Dim;   // a tank taking damage is the job
                    var t = U.T(cells[i], 12.5, fg, i == 4 ? FontWeights.SemiBold : FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(U.At(t, i + 1));
                }
                s.Children.Add(HoverRow(g));
            }
            double acc = J.N(me, "acc"), lacc = J.N(lob, "acc");
            if (!double.IsNaN(acc))
            {
                var g = newRow(); g.Children.Add(U.At(U.T("Accuracy", 12.5, P.Text), 0));
                var c1 = U.T(Math.Round(acc * 100) + "%", 12.5, P.Text); c1.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(U.At(c1, 1));
                var c3 = U.T(double.IsNaN(lacc) ? "—" : Math.Round(lacc * 100) + "%", 12.5, P.Text); c3.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(U.At(c3, 4));
                double ua206 = Usual206(MatchStats(), gameId, uh206, "acc"); var c2 = U.T(double.IsNaN(ua206) ? "—" : Math.Round(ua206 * 100) + "%", 12.5, P.Dim); c2.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(U.At(c2, 3));
                s.Children.Add(HoverRow(g));
            }
            // per-ability numbers: no allowed source lists them, so the table is left out rather than shown empty
            return s;
        }
        // ---- per-player insights (user GO, 2026-12-17): damage dealt and healing given by everyone in YOUR match, from the scoreboard
        // already loaded from that match's public page (liveBoards: memory only, never written to a file, the same rule as SCOREBOARD).
        // Damage taken, healing received, damage boost received and per-ability numbers aren't on any page Timestream may read: not shown.
        internal class LobbyBar { public string Name, Hero; public double V; public bool Me, Mine; }
        static List<LobbyBar> LobbyBars(LiveBoard b, string stat, string myUid)
        {
            var o = new List<LobbyBar>(); if (b == null) return o;
            int myCamp = b.MyCamp;
            foreach (var p in b.Players)
            {
                double v = J.N(J.G(p, "stats"), stat); if (double.IsNaN(v) || v <= 0) continue;
                var heroes = J.A(p, "heroes").Select(x => SafeHero(J.S(x, "id"))).Where(x => x != "").ToList();
                o.Add(new LobbyBar { Name = J.S(p, "name"), Hero = heroes.Count > 0 ? heroes[0] : SafeHero(J.S(p, "hero")), V = v, Me = J.S(p, "uid") == myUid && myUid != "", Mine = myCamp >= 0 && (int)Math.Max(-1, J.N(p, "camp")) == myCamp });
            }
            return o.OrderByDescending(x => x.V).ToList();
        }
        UIElement LobbyInsights(string id, LiveMatchRow row, LiveBoard bd)
        {
            var s = new StackPanel { Tag = "inspect:insights", Margin = new Thickness(0, 14, 0, 0) };
            var th = U.T("EVERYONE IN THIS MATCH", 11.5, P.Dim, FontWeights.Bold); th.Margin = new Thickness(0, 0, 0, 2); s.Children.Add(th);
            if (bd == null)
            {
                string why = !RvLiveOn ? "Damage and healing by player aren't saved for this game."
                    : row != null && !row.HasReplay ? "This match's public page is gone, so there's no scoreboard to compare."
                    : liveFetching.Contains(id) ? "Loading the scoreboard…" : "Load the scoreboard to compare damage and healing for all 12 players. Shown here, never saved.";
                var t = U.T(why, 12, P.Dim2); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
                if (RvLiveOn && row != null && row.HasReplay && !liveFetching.Contains(id)) { var lb = U.Button("Load scoreboard", () => LoadBoard(id, false)); lb.Tag = "inspect:insights:load"; var lr = U.Row(lb); lr.Margin = new Thickness(-5, 6, 0, 0); s.Children.Add(lr); }   // same wrapper as SHOW MORE: lines up with the text
                return s;
            }
            var note = U.T("From this match's public scoreboard: shown here, never saved. Your team in blue, the other team in red, you in yellow.", 11, P.Dim2); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 0, 0, 8); s.Children.Add(note);
            { var sh206 = TeamShareRow206(bd); if (sh206 != null) s.Children.Add(sh206); }   // 2.0.6
            string uid = J.S(cfg, "player_id");
            var dmg = LobbyBars(bd, "damage", uid); var heal = LobbyBars(bd, "healing", uid);
            var left = LobbyColumn("Damage dealt", dmg); var right = LobbyColumn("Healing given", heal);
            if (narrow) { s.Children.Add(left); s.Children.Add(right); }
            else { var g = U.Cols(1, 1); left.Margin = new Thickness(0, 0, 14, 0); g.Children.Add(U.At(left, 0)); g.Children.Add(U.At(right, 1)); s.Children.Add(g); }
            return s;
        }
        FrameworkElement LobbyColumn(string title, List<LobbyBar> bars)
        {
            var c = new StackPanel();
            c.Children.Add(U.T(title, 12.5, P.Text, FontWeights.SemiBold));
            if (bars.Count == 0) { c.Children.Add(U.T("—", 12, P.Dim2)); return c; }
            double max = Math.Max(1, bars.Max(x => x.V));
            foreach (var b in bars)
            {
                var r = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Tag = "inspect:lobbybar" };
                var top = new DockPanel();
                var v = U.T(b.V >= 1000 ? (b.V / 1000).ToString("0.0", CultureInfo.InvariantCulture) + "k" : b.V.ToString("0", CultureInfo.InvariantCulture), 12, P.Text, FontWeights.Bold);
                DockPanel.SetDock(v, Dock.Right); top.Children.Add(v);
                var left = U.Row(); var h = Get(b.Hero);
                if (h != null) { var av = U.Avatar(h, 20); av.Margin = new Thickness(0, 0, 6, 0); av.ToolTip = h.Name; left.Children.Add(av); }
                else left.Children.Add(new Border { Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0) });   // unknown hero: keep names in line
                var nm = U.T(b.Name == "" ? "Player" : b.Name, 12, b.Me ? P.Yellow : P.Text, b.Me ? FontWeights.Bold : FontWeights.Normal); nm.VerticalAlignment = VerticalAlignment.Center; nm.TextTrimming = TextTrimming.CharacterEllipsis; left.Children.Add(nm);
                top.Children.Add(left); r.Children.Add(top);
                r.Children.Add(U.Bar(b.V / max, b.Me ? (Brush)P.Yellow : b.Mine ? (Brush)P.Blue : P.Red, 4));
                c.Children.Add(r);
            }
            return c;
        }

        // one comparison bar; higherBetter null = neither (damage taken)
        UIElement CompareBar(string label, double mine, double lobby, bool? higherBetter)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Tag = "inspect:bar" };
            var top = new DockPanel();
            var val = U.T(double.IsNaN(mine) ? "—" : mine.ToString("#,0", CultureInfo.InvariantCulture) + (double.IsNaN(lobby) ? "" : "   lobby " + lobby.ToString("#,0", CultureInfo.InvariantCulture)), 12, double.IsNaN(mine) ? P.Dim2 : P.Text, FontWeights.SemiBold);
            DockPanel.SetDock(val, Dock.Right); top.Children.Add(val);
            top.Children.Add(U.T(label, 12, P.Dim));
            s.Children.Add(top);
            if (double.IsNaN(mine)) { s.Children.Add(new Border { Height = 7, Margin = new Thickness(0, 6, 0, 2), CornerRadius = new CornerRadius(3.5), Background = P.B("#1E2126", 0.5) }); return s; }
            double max = Math.Max(1, Math.Max(mine, double.IsNaN(lobby) ? 0 : lobby)) * 1.1;
            bool good = double.IsNaN(lobby) || higherBetter == null ? true : (mine >= lobby) == higherBetter.Value;
            var g = new Grid { Height = 7, Margin = new Thickness(0, 6, 0, 2) };
            g.Children.Add(new Border { Background = P.B("#1E2126"), CornerRadius = new CornerRadius(3.5) });
            var fill = new Border { Background = higherBetter == null ? (Brush)P.Blue : good ? (Brush)P.G(0, "#38A877", "#4CCB92") : P.G(0, "#C84A62", "#F2636F"), CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left };
            g.Children.Add(fill);
            var mark = new Border { Width = 2, Background = P.Text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -3, 0, -3), Visibility = double.IsNaN(lobby) ? Visibility.Collapsed : Visibility.Visible };
            g.Children.Add(mark);
            g.SizeChanged += (o, e) => { fill.Width = Math.Max(7, g.ActualWidth * mine / max); if (!double.IsNaN(lobby)) mark.Margin = new Thickness(Math.Max(0, g.ActualWidth * lobby / max - 1), -3, 0, -3); };
            s.Children.Add(g);
            return s;
        }

        // ---------------------------------------------------------------- your notes, read in the app
        // One game's notes: the saved replay's note, its ⏱ marks (with death causes), and moments / events from moments.json.
        internal class NoteLine { public string Id, At, Text, Kind; public double Sort; public bool Auto; }
        List<NoteLine> NotesFor(string id)
        {
            var o = new List<NoteLine>();
            var sv = J.G(ReplaySaved, id);
            string note = J.S(sv, "note"); if (note != "") o.Add(new NoteLine { Id = id, At = "", Text = note, Kind = "note", Sort = -1 });
            foreach (var m in J.A(sv, "marks"))
                o.Add(new NoteLine { Id = id, At = J.S(m, "at"), Text = (J.S(m, "dc") != "" ? "☠ " + MomentLabel(J.S(m, "dc")) + ": " : "") + J.S(m, "n"), Kind = "mark", Auto = AutoMark206(m), Sort = StampSec(J.S(m, "at")) });
            foreach (var m in J.A(LoadMomentsCached(), id))
            {
                string k = J.S(m, "k"), n = J.S(m, "n");
                o.Add(new NoteLine { Id = id, At = J.S(m, "at"), Text = (k != "" ? MomentLabel(k) : "") + (n != "" ? (k != "" ? ": " : "") + n : ""), Kind = J.N(m, "ev") == 1 ? "event" : "moment", Sort = StampSec(J.S(m, "at")) });
            }
            return o.Where(x => x.Text.Trim() != "").OrderBy(x => x.Sort).ToList();
        }
        UIElement NoteLineView(NoteLine n)
        {
            var r = U.Row();
            if (n.At != "") r.Children.Add(StampChip(n.Id, n.At));
            string icon = n.Kind == "note" ? "“" : n.Kind == "event" ? "⚡ " : n.Kind == "moment" ? "◆ " : "";
            var t = StampText((n.At != "" ? "  " : "") + icon + n.Text + (n.Kind == "note" ? "”" : ""), n.Id, 12, n.Kind == "note" ? P.Yellow : P.Text);
            t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center; r.Children.Add(t);
            r.Margin = new Thickness(0, 1, 0, 1);
            return r;
        }
        UIElement InspectNotes(string id)
        {
            var s = new StackPanel { Tag = "inspect:notes" };
            var ns = NotesFor(id);
            if (ns.Count == 0) { var t = U.T("No notes on this game yet. Add one with a time below (it saves the replay to your ★ list with it).", 12.5, P.Dim); t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t); }
            foreach (var n in ns) s.Children.Add(NoteLineView(n));
            if (markAdd == id) { var q = QuickMarks(id) as FrameworkElement; if (q != null) q.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(q); }
            else { var ab = U.Button("+ Add a note", () => { markAdd = id; RenderLive(); }); ab.HorizontalAlignment = HorizontalAlignment.Left; ab.Margin = new Thickness(-5, 8, 0, 0); ab.Tag = "inspect:addnote"; s.Children.Add(ab); }
            return s;
        }
        // games with notes, newest first (saved replays, moments, and any game in your list)
        List<string> GamesWithNotes()
        {
            var ids = new HashSet<string>(ReplaySaved.Keys); foreach (var k in LoadMomentsCached().Keys) ids.Add(k);
            Func<string, double> when = id =>
            {
                var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id); double t = J.N(rec, "t");
                if (double.IsNaN(t)) t = J.N(J.G(ReplaySaved, id), "t");
                return double.IsNaN(t) ? 0 : t;
            };
            return ids.Where(id => NotesFor(id).Any(n => !n.Auto)).OrderByDescending(when).ToList();
        }
        UIElement NotesCard()
        {
            var s = new StackPanel { Tag = "match:notes" };
            s.Children.Add(U.Section("Your notes"));
            var pend = PendingNotes();
            if (pend.Count > 0)
            {
                var pl = U.Row(U.T("Waiting for the game to be listed:  ", 12, P.Dim, FontWeights.Bold), U.T(string.Join("  ·  ", pend.Select(p => (J.S(p, "at") != "" ? J.S(p, "at") + " " : "") + J.S(p, "n"))), 12, P.Yellow));
                var clr = U.T("   ✕ clear", 11.5, P.Dim2); U.Click(clr, () => { Replays()["pending"] = new object[0]; SaveReplays(); Show("matchlog"); }); pl.Children.Add(clr);
                pl.Margin = new Thickness(0, 0, 0, 8); s.Children.Add(pl);
            }
            var games = GamesWithNotes();
            if (games.Count == 0 && pend.Count == 0)
            {
                s.Children.Add(J.A(J.G(D, "player"), "recent").Length == 0 ? GamesEmpty("Notes")
                    : EmptyState("No notes yet", "Notes you write show here: ⏱ on a game, the note on a saved replay, moments and pasted events, and notes typed during a match.", null));
                return U.Card(s);
            }
            foreach (var id in games.Take(notesShowAll ? 40 : 6))
            {
                string gid = id;
                var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id); var sv = J.G(ReplaySaved, id);
                var src = rec ?? sv; string hsrc; var segs = SegsOf(id, J.S(rec, "h") != "" ? J.S(rec, "h") : J.S(sv, "hero"), out hsrc); var h = Get(segs.Count > 0 ? segs[0].Id : J.S(sv, "hero"));
                string o = J.S(src, "out"); double t = J.N(src, "t");
                var hd = U.Row();
                if (h != null) { var av = U.Avatar(h, 22); av.Margin = new Thickness(0, 0, 8, 0); hd.Children.Add(av); }
                hd.Children.Add(U.T((o == "win" ? "WIN" : o == "loss" ? "LOSS" : "GAME") + "  ", 12, o == "win" ? (Brush)P.Green : o == "loss" ? (Brush)P.Red : P.Dim, FontWeights.Bold));
                hd.Children.Add(U.T((h != null ? h.Name + "  ·  " : "") + (J.S(src, "map") != "" ? J.S(src, "map") : "Unknown map") + (double.IsNaN(t) ? "" : "  ·  " + LiveAgo(t)), 12, P.Dim));
                var open = U.T("   OPEN ▸", 11, P.Orange, FontWeights.Bold); hd.Children.Add(open);
                var hb = HoverRow(hd); hb.Tag = "notes:game"; U.Click(hb, () => InspectGame(gid, "notes"));
                s.Children.Add(hb);
                var body = new StackPanel { Margin = new Thickness(30, 0, 0, 6) };
                foreach (var n in NotesFor(id).Where(x => !x.Auto).Take(6)) body.Children.Add(NoteLineView(n));
                s.Children.Add(body);
            }
            if (games.Count > 6) { var mb = U.Button(notesShowAll ? "Show less" : "Show all (" + games.Count + ")", () => { notesShowAll = !notesShowAll; Show("matchlog"); }); mb.HorizontalAlignment = HorizontalAlignment.Left; mb.Margin = new Thickness(-5, 4, 0, 0); s.Children.Add(mb); }
            return U.Card(s);
        }
        bool notesShowAll;
        // STATS: your notes from games on this hero
        UIElement HeroNotesCard(string heroId)
        {
            if (string.IsNullOrEmpty(heroId)) return null;
            var games = GamesWithNotes().Where(id =>
            {
                var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id); string src;
                var segs = SegsOf(id, J.S(rec, "h") != "" ? J.S(rec, "h") : J.S(J.G(ReplaySaved, id), "hero"), out src);
                return segs.Any(x => SafeHero(x.Id) == SafeHero(heroId)) || SafeHero(J.S(J.G(ReplaySaved, id), "hero")) == SafeHero(heroId);
            }).Take(5).ToList();
            if (games.Count == 0) return null;
            var h = Get(heroId);
            var s = new StackPanel { Tag = "stats:notes" };
            s.Children.Add(U.Section("Your notes on " + (h != null ? h.Name : "this hero")));
            foreach (var id in games)
            {
                string gid = id; var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id) ?? J.G(ReplaySaved, id);
                var hd = U.T((J.S(rec, "map") != "" ? J.S(rec, "map") : "A game") + (double.IsNaN(J.N(rec, "t")) ? "" : "  ·  " + LiveAgo(J.N(rec, "t"))) + "   OPEN ON MATCH ▸", 11.5, P.Dim, FontWeights.SemiBold);
                var hb = HoverRow(hd); U.Click(hb, () => InspectGame(gid, "notes")); s.Children.Add(hb);
                foreach (var n in NotesFor(id).Where(x => !x.Auto).Take(4)) { var v = NoteLineView(n) as FrameworkElement; v.Margin = new Thickness(12, 1, 0, 1); s.Children.Add(v); }
            }
            return U.Card(s);
        }

        // ---------------------------------------------------------------- self-test (no user file is written: SaveReplays is a no-op)
        void Polish169SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
            all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<List<string>> tags = () => all((DependencyObject)Content).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(x => x != null).ToList();
            step("1.6.9 sessions: grouping, roster card on MATCH", () =>
            {
                Func<double, double, object> g = (t, dur) => new Dictionary<string, object> { { "t", t }, { "dur", dur } };
                var gs = SessionGroups(new[] { g(10000, 600), g(9000, 600), g(1000, 600), g(500, 100) }, 45 * 60);
                if (gs.Count != 2 || gs[0].Count != 2 || gs[1].Count != 2) throw new Exception("sessions: " + string.Join(",", gs.Select(x => x.Count)));
                if (SessionGroups(new object[0], 60).Count != 0) throw new Exception("empty sessions");
                // 't' is the END: a 2000 s game ending at 10000 started at 8000, 2400 s after a game that ended at 5600 = same session
                if (SessionGroups(new[] { g(10000, 2000), g(5600, 600) }, 45 * 60).Count != 1) throw new Exception("session gap measured from the wrong end of the game");
                Show("match"); var tg = tags();
                if (!tg.Contains("match:sessions")) throw new Exception("no YOUR SESSIONS card");
                if (J.A(J.G(D, "player"), "recent").Length > 0 && !tg.Contains("sessions:row")) throw new Exception("sessions card has no rows");
                int ir = tg.IndexOf("match:sessions"), rc = tg.IndexOf("match:recentcard"); if (rc >= 0 && ir > rc) throw new Exception("sessions should sit above RECENT MATCHES");
            });
            step("1.6.9 no live match ID: status strip, counter pick and a note stay usable", () =>
            {
                if (!NoIdText("in_game", "").Contains("No live match ID")) throw new Exception("in-game text");
                if (!NoIdText("in_game", "timeout").Contains("still work")) throw new Exception("error text");
                var keepS = liveStatus; var keepC = liveChecked; var keepE = liveErr; var keepP = Replays().ContainsKey("pending") ? Replays()["pending"] : null;
                try
                {
                    if (!uidOk.IsMatch(J.S(cfg, "player_id")) || !RvLiveOn) return;   // no UID (the public copy) or live off: the card asks for a UID / says it's off instead
                    liveStatus = "in_game"; liveChecked = DateTime.Now; liveErr = ""; Show("matchlog"); var tg = tags();
                    if (!tg.Contains("live:noid") || !tg.Contains("live:noid:counter") || !tg.Contains("live:noid:note")) throw new Exception("strip or its actions missing");
                    if (!AddPendingNote("watch the left flank") || PendingNotes().Count == 0) throw new Exception("pending note not kept");
                    var p = PendingNotes(); double now = UnixNow();
                    // the note was written now: a game that ends in 5 minutes (it is in progress) and one that ended 5 minutes ago both take it;
                    // a game that ended a day ago, or one that starts later, does not
                    if (PendingFor(p, now + 300, 600).Count != 1 || PendingFor(p, now - 300, 600).Count != 1 || PendingFor(p, now - 90000, 600).Count != 0 || PendingFor(p, now + 3000, 600).Count != 0) throw new Exception("pending notes matched to the wrong game");
                    liveErr = "timeout"; Show("matchlog"); if (!tags().Contains("live:noid")) throw new Exception("no strip when the status check fails");
                    liveStatus = "offline"; liveErr = ""; Show("matchlog"); if (tags().Contains("live:noid")) throw new Exception("strip shown while offline");
                }
                finally { liveStatus = keepS; liveChecked = keepC; liveErr = keepE; if (keepP == null) Replays().Remove("pending"); else Replays()["pending"] = keepP; }
            });
            step("1.6.9 match breakdown: strip, tabs, bars, table; missing values show —", () =>
            {
                if (Per10(5, 300) != 10 || !double.IsNaN(Per10(5, 0)) || !double.IsNaN(Per10(double.NaN, 600))) throw new Exception("per 10");
                if (KdaText(6, 0, 3) != "9.0" || KdaText(double.NaN, 1, 1) != "—" || Num(double.NaN, "0") != "—") throw new Exception("kda / dash");
                var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    var rows = LiveList(); if (rows.Count == 0) return;
                    foreach (var tab in new[] { "analysis", "scoreboard", "notes" })
                    {
                        inspectId = rows[0].Id; inspectTab = tab; Show("match"); var tg = tags();
                        if (!tg.Contains("inspect:card") || !tg.Contains("inspect:strip") || !tg.Contains("inspect:tab:analysis")) throw new Exception(tab + ": breakdown parts missing");
                        if (tab == "notes" && !tg.Contains("inspect:notes")) throw new Exception("notes tab empty");
                    }
                    var withStats = rows.FirstOrDefault(r => J.G(MatchStats(), r.Id) != null);
                    if (withStats != null) { inspectId = withStats.Id; inspectTab = "analysis"; Show("match"); if (tags().Count(x => x == "inspect:bar") != 3 || !tags().Contains("inspect:notcaptured")) throw new Exception("expected 3 comparison bars + the not-captured line"); }
                    // a game with no stat line at all: no error, no bars
                    inspectId = "no_such_game_1"; FillInspect(); if (inspectId == "no_such_game_1") throw new Exception("unknown game should fall back to the newest");
                    var el = MatchInspect("no_such_game_2"); if (el == null) throw new Exception("no view for a game without data");
                }
                finally { inspectId = keepI; inspectTab = keepT; }
            });
            step("1.6.9 insights: damage and healing by player from the loaded scoreboard, nothing saved", () =>
            {
                var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    string mid = LiveUseSample(); var b = liveBoards[mid];
                    var dm = LobbyBars(b, "damage", ""); if (dm.Count == 0) throw new Exception("no damage bars from the sample scoreboard");
                    for (int i = 1; i < dm.Count; i++) if (dm[i].V > dm[i - 1].V) throw new Exception("bars not sorted");
                    if (LobbyBars(null, "damage", "").Count != 0) throw new Exception("no scoreboard should give no bars");
                    inspectId = mid; inspectTab = "analysis"; Show("match"); var tg = tags();
                    if (!tg.Contains("inspect:insights") || tg.Count(x => x == "inspect:lobbybar") < dm.Count) throw new Exception("insights not drawn (" + tg.Count(x => x == "inspect:lobbybar") + ")");
                    liveBoards.Remove(mid); Show("match"); tg = tags();
                    if (!tg.Contains("inspect:insights") || tg.Contains("inspect:lobbybar")) throw new Exception("without a scoreboard: a load note, no bars");
                }
                finally { inspectId = keepI; inspectTab = keepT; LiveClearSample(); }
            });
            step("1.6.9 pending notes: written before the game is listed, they land in YOUR NOTES and BREAKDOWN > NOTES", () =>
            {
                var r = J.G(J.G(D, "mine"), "recap"); string uid = J.S(J.G(r, "ie"), "uid"); if (uid == "") uid = J.S(J.A(J.G(D, "player"), "recent").FirstOrDefault(), "id");
                var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == uid);
                if (rec == null || LiveList().All(x => x.Id != uid)) return;   // no saved games (the public copy)
                bool had = ReplaySaved.ContainsKey(uid); object keepMarks = had ? J.G(J.G(ReplaySaved, uid), "marks") : null;
                var keepP = Replays().ContainsKey("pending") ? Replays()["pending"] : null; var keepI = inspectId; var keepT = inspectTab;
                try
                {
                    double during = J.N(rec, "t") - 60;   // a minute before the game ended
                    Replays()["pending"] = new object[] { new Dictionary<string, object> { { "t", during }, { "at", "6:40" }, { "n", "selftest pending note" } }, new Dictionary<string, object> { { "t", during - 86400 }, { "at", "" }, { "n", "a note from yesterday" } } };
                    AttachPendingNotes();
                    if (!NotesFor(uid).Any(n => n.Text == "selftest pending note" && n.At == "6:40")) throw new Exception("pending note not on the game");
                    if (PendingNotes().Count != 1 || J.S(PendingNotes()[0], "n") != "a note from yesterday") throw new Exception("the other game's note should stay pending");
                    Show("matchlog"); var tg = tags();
                    if (!GamesWithNotes().Contains(uid) || !tg.Contains("notes:game")) throw new Exception("not in YOUR NOTES");
                    inspectId = uid; inspectTab = "notes"; Show("match");
                    var texts = all((DependencyObject)Content).OfType<TextBlock>().Select(x => new System.Windows.Documents.TextRange(x.ContentStart, x.ContentEnd).Text).ToList();   // Text is empty once Inlines are used
                    if (!tags().Contains("inspect:notes") || !texts.Any(x => x.Contains("selftest pending note"))) throw new Exception("not in BREAKDOWN > NOTES");
                }
                finally
                {
                    if (had) ((Dictionary<string, object>)ReplaySaved[uid])["marks"] = keepMarks ?? new object[0]; else ReplaySaved.Remove(uid);
                    if (keepP == null) Replays().Remove("pending"); else Replays()["pending"] = keepP;
                    inspectId = keepI; inspectTab = keepT;
                }
            });
            step("1.6.10 tilt guard: lines instead of a paragraph; few games, missing and partial data", () =>
            {
                Func<List<FrameworkElement>, string, int> cnt = (l, tg) => l.Count(x => (x.Tag as string) == tg);
                Func<List<FrameworkElement>, string> txt = l => string.Join("|", l.SelectMany(x => all(x)).OfType<TextBlock>().Select(x => x.Text ?? ""));
                var none = TiltLines(new Dictionary<string, object>());
                if (cnt(none, "tilt:none") != 1 || cnt(none, "tilt:row") != 0 || cnt(none, "tilt:verdict") != 0) throw new Exception("empty data: one 'no games yet' line, nothing else");
                if (cnt(TiltLines(null), "tilt:none") != 1) throw new Exception("null data");
                var few = TiltLines(new Dictionary<string, object> { { "g", 2 }, { "wr", 0 }, { "allWr", 55 }, { "ieAfterN", 0 }, { "ieAll", 50 } });
                string ft = txt(few);
                if (cnt(few, "tilt:row") != 1 || !ft.Contains("needs 3 games (2/3)") || cnt(few, "tilt:verdict") != 0) throw new Exception("few games: a row saying it needs 3 games, no verdict (" + ft + ")");
                if (ft.Contains("NaN") || !ft.Contains("|—|55% · 50")) throw new Exception("few games: no number under 3 games (" + ft + ")");
                var full = TiltLines(new Dictionary<string, object> { { "g", 16 }, { "wr", 69 }, { "allWr", 58 }, { "rg", 2 }, { "rwr", 50 }, { "rAllWr", 50 }, { "ieAfter", 42 }, { "ieAfterN", 16 }, { "ieAll", 51 },
                    { "fatigue", new Dictionary<string, object> { { "early", 58 }, { "earlyN", 36 }, { "late", 58 }, { "lateN", 52 }, { "ieEarly", 55 }, { "ieLate", 48 }, { "from", 4 }, { "tired", false } } },
                    { "afterWin", 59 }, { "afterWinN", 51 }, { "afterLoss", 56 }, { "afterLossN", 36 } });
                string fu = txt(full);
                if (cnt(full, "tilt:row") != 5 || cnt(full, "tilt:verdict") != 2) throw new Exception("full data: 5 rows, 2 verdicts (" + cnt(full, "tilt:row") + "/" + cnt(full, "tilt:verdict") + ")");
                if (!fu.Contains("69% · 42|58% · 51") || !fu.Contains("Game 4+ of a session") || !fu.Contains("After a losing run you still win more, but your Impact Score drops (42 vs 51)") || fu.Contains("NaN")) throw new Exception("full data text: " + fu);
                var part = TiltLines(new Dictionary<string, object> { { "g", 6 }, { "wr", 50 }, { "allWr", 50 }, { "fatigue", new Dictionary<string, object> { { "early", 60 }, { "earlyN", 3 }, { "late", 40 }, { "lateN", 9 } } }, { "afterWin", 60 }, { "afterWinN", 4 } });
                string pt = txt(part);
                if (cnt(part, "tilt:row") != 3 || !pt.Contains("Game 4+ of a session|3 games: too few to judge") || !pt.Contains("Right after a win|4 games: too few to judge") || pt.Contains("Right after a loss") || cnt(part, "tilt:verdict") != 1)
                    throw new Exception("partial data: thin rows shown as too few, no session verdict (" + pt + ")");
            });
            step("1.6.9 notes: read in the app (MATCH card, breakdown, STATS)", () =>
            {
                Show("matchlog"); if (!tags().Contains("match:notes")) throw new Exception("no YOUR NOTES card");
                const string fake = "selftest_notes_game";
                ReplaySaved[fake] = new Dictionary<string, object> { { "t", UnixNow() }, { "hero", heroes[0].Id }, { "out", "win" }, { "map", "X" }, { "note", "trade ults" }, { "marks", new object[] { new Dictionary<string, object> { { "at", "3:40" }, { "n", "dove alone" }, { "dc", "dc_position" } } } } };
                try
                {
                    var ns = NotesFor(fake); if (ns.Count != 2 || ns[0].Kind != "note" || !ns[1].Text.Contains("dove alone") || !ns[1].Text.StartsWith("☠")) throw new Exception("notes for a game: " + ns.Count);
                    if (!GamesWithNotes().Contains(fake)) throw new Exception("game with notes not listed");
                    Show("matchlog"); if (!tags().Contains("notes:game")) throw new Exception("notes card shows no game");
                    if (HeroNotesCard(heroes[0].Id) == null) throw new Exception("STATS has no notes for the hero");
                }
                finally { ReplaySaved.Remove(fake); }
            });
            step("1.6.9 MY POOL: compact empty roles, ledger columns and the few-games toggle", () =>
            {
                bool keep = LedgerHideFew;
                try
                {
                    LedgerHideFew = false; Show("pool"); var tg = tags();
                    if (!tg.Contains("pool:refresh")) throw new Exception("refresh row not docked in the header");
                    if (tg.Contains("ledger:heroes") && !tg.Contains("ledger:hidefew")) throw new Exception("no hide toggle on the ledger");
                    int few = tg.Count(x => x == "ledger:few");
                    LedgerHideFew = true; Show("pool"); tg = tags();
                    if (tg.Count(x => x == "ledger:few") != 0) throw new Exception("few-game rows still shown");
                    if (few > 0 && !tg.Contains("ledger:hiddennote")) throw new Exception("no note saying rows are hidden");
                    var cards = all((DependencyObject)Content).OfType<FrameworkElement>().Where(x => Equals(x.Tag, "pool:rolecard")).ToList();
                    if (cards.Any(c => c.VerticalAlignment != VerticalAlignment.Top)) throw new Exception("role cards stretch to the tallest one");
                }
                finally { LedgerHideFew = keep; }
            });
        }
    }
}
