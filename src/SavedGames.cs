// Timestream - your saved games: the row for one game (result, heroes, replay code, notes), the saved list, its tags and notes,
// the scoreboard-reader page's HOW TO, and short messages.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// Everything here comes from this PC: data\data.json (your own games) and data\replays.json (what you saved). Nothing is
// fetched, and nothing about other players is kept.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ---------------------------------------------------------------- state
        class LiveMatchRow { public string Id, Map, Mode, Hero, Out; public double T, Dur; public int K, D, A; }

        string liveStatus = "";   // "" = the game is closed, "open" = it is running, "in_game" = your collector sees a match (Auto206.cs)
        DateTime liveGameStart = DateTime.MinValue; bool liveWasInGame; List<LiveMatchRow> liveRows;   // liveRows: self-test only, a made-up list
        Border liveHost;

        string replaysPathTest;   // self-test only: a temp file (Local17.cs marker test), so data\replays.json is never touched
        string ReplaysPath { get { return replaysPathTest ?? System.IO.Path.Combine(root, "data", "replays.json"); } }
        Dictionary<string, object> replays;
        Dictionary<string, object> Replays()
        {
            if (replays != null) return replays;
            replays = (File.Exists(ReplaysPath) ? ReadJson(ReplaysPath) : null) ?? new Dictionary<string, object>();
            foreach (var k in new[] { "codes", "saved" }) if (!(replays.ContainsKey(k) && replays[k] is Dictionary<string, object>)) replays[k] = new Dictionary<string, object>();
            return replays;
        }
        Dictionary<string, object> ReplayCodes { get { return (Dictionary<string, object>)Replays()["codes"]; } }
        Dictionary<string, object> ReplaySaved { get { return (Dictionary<string, object>)Replays()["saved"]; } }
        bool SaveReplays()
        {
            if (SelfTest && replaysPathTest == null) return true;   // the self-test never writes the user's files
            try { WriteJsonFile(ReplaysPath, Replays(), badFiles.Contains(ReplaysPath), true); return true; }
            catch (Exception ex) { SetLiveNote("Couldn't save replays.json: " + ex.Message, P.Red); return false; }
        }
        // a game's replay code, from wherever it is known: your code list, the game you saved, or the game's own record (an imported replay
        // file, or the collector, which reads it under the scoreboard). "" = not known
        string CodeFor(string id)
        {
            object v; if (string.IsNullOrEmpty(id)) return ""; string c = ReplayCodes.TryGetValue(id, out v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; if (CodeOk303(c)) return c;
            c = J.S(J.G(ReplaySaved, id), "code"); if (CodeOk303(c)) return c; var g = OwnGame206(id); c = g == null ? "" : J.S(g.Raw, "replayId"); return CodeOk303(c) ? c : "";
        }
        // every known code by game, so an imported file finds its game by its code
        Dictionary<string, object> AllCodes303()
        {
            var o = new Dictionary<string, object>(ReplayCodes); foreach (var g in OwnGames206()) { string c = J.S(g.Raw, "replayId"); if (CodeOk303(c) && !o.ContainsKey(g.Id)) o[g.Id] = c; } return o;
        }

        static readonly Regex uidOk = new Regex(@"^\d{4,12}$"), matchIdOk = new Regex(@"^[0-9_]{8,80}$");


        // ---------------------------------------------------------------- actions
        // a short message about something you just did: the small notice at the bottom right
        void SetLiveNote(string t, Brush b) { if (!string.IsNullOrEmpty(t)) PartyToast(t, b); RenderLive(); }




        void CopyCode(string code)
        {
            try { Clipboard.SetText(code); SetLiveNote("Replay code " + code + " copied. In Marvel Rivals: Career → Replays → enter the code.", P.Green); }
            catch { SetLiveNote("Couldn't copy, the clipboard is busy. Try again.", P.Orange); }
        }

        void ToggleSaved(LiveMatchRow r)
        {
            var had206 = J.G(ReplaySaved, r.Id) as Dictionary<string, object>;
            if (had206 != null && J.A(had206, "marks").Any(AutoMark206))   // 2.0.6: the collector's own lines stay with the game either way
            {
                if (KeptByYou206(r.Id)) { had206.Remove("mine"); had206["note"] = ""; had206["tags"] = new object[0]; had206["marks"] = J.A(had206, "marks").Where(AutoMark206).ToArray(); } else had206["mine"] = true;
            }
            else if (had206 != null) ReplaySaved.Remove(r.Id);
            else ReplaySaved[r.Id] = new Dictionary<string, object> { { "code", CodeFor(r.Id) }, { "t", r.T }, { "map", r.Map }, { "mode", r.Mode }, { "hero", r.Hero }, { "out", r.Out }, { "k", r.K }, { "d", r.D }, { "a", r.A }, { "note", "" }, { "tags", new object[0] } };
            SaveReplays(); RenderLive();
        }

        // Rows for the list: the last check's matches, else the matches already saved by the hourly refresh (data.json).
        List<LiveMatchRow> LiveList()
        {
            if (liveRows != null) return liveRows;
            return J.A(J.G(D, "player"), "recent").Where(m => matchIdOk.IsMatch(J.S(m, "id")) || J.S(m, "id").StartsWith("inbox:")).Take(25).Select(LiveRowOf).ToList();
        }
        LiveMatchRow LiveRowOf(object m)
        {
                if (m == null) return null;
                Func<string, int> n = k => { double v = J.N(m, k); return double.IsNaN(v) ? 0 : (int)v; };
                return new LiveMatchRow { Id = J.S(m, "id"), T = J.N(m, "t"), Dur = J.N(m, "dur"), Map = J.S(m, "map"), Mode = J.S(m, "mode"), Hero = J.S(m, "h"), Out = J.S(m, "out"),
                    K = n("k"), D = n("d"), A = n("a") };
        }


        static bool GameUp() { return ProcRunning("Marvel-Win64-Shipping"); }


        static double UnixNow() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        static string F1s(double v) { return double.IsNaN(v) ? "0" : v.ToString("0.#", CultureInfo.InvariantCulture); }



        // ---------------------------------------------------------------- UI
        UIElement LiveCard()
        {
            liveHost = new Border();
            RenderLive();
            var c = U.Card(liveHost); return c;   // the default 7 margin lines it up with the cards below
        }

        static string LiveAgo(double unix)
        {
            if (double.IsNaN(unix) || unix <= 0) return "";
            return AgoText((DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - unix);
        }

        // Many things ask for a redraw at once (a check starts, ends, three replay codes load, an error note...). Each one rebuilt the
        // whole panel (plan chips, 10 rows), which showed as flicker. Now they are merged into one redraw per burst.
        bool liveRenderQueued;
        void RenderLive()
        {
            if (SelfTest) { RenderLiveNow(); return; }
            if (liveRenderQueued) return;
            liveRenderQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { liveRenderQueued = false; RenderLiveNow(); }), System.Windows.Threading.DispatcherPriority.Background);
        }
        void RenderLiveNow()
        {
            if (OnMatches206) FillGames();
            if (liveHost == null) { FillInspect(); return; }   // 2.1: the GAMES page has only the list and the match page
            // never rebuild the card while you're typing a note: hold the redraw until the note box loses focus (QC 1.6.0)
            if (!SelfTest && replayNoteBox != null && replayNoteBox.IsKeyboardFocusWithin) { liveRenderHeld = true; return; }
            replayNoteBox = null;
            var sp = new StackPanel(); HowToSection(sp); liveHost.Child = sp; FillMatchLists(sp);
        }

        // 1.6.8 MATCH overhaul: RECENT MATCHES and SAVED REPLAYS are their own cards (MatchPage makes the hosts); with no host (or
        // live match off / no UID) they still show: both are local data (replays.json, the last refresh's list)
        Border liveRecentHost, liveSavedHost; bool recentListTest;   // 2.1: your games are listed on GAMES only; the old list is drawn for the old live-match self-tests
        void FillMatchLists(StackPanel liveSp)
        {
            var rsp = liveRecentHost != null ? new StackPanel() : liveSp;
            var ssp = liveSavedHost != null ? new StackPanel() : liveSp;
            if (ReplaySaved.Values.Any(KeptByYou206)) SavedReplaysSection(ssp);
            else if (liveSavedHost != null) { var e = U.T("Press ☆ Save on a game, or write a note on it, and it stays here.", 12.5, P.Dim); e.TextWrapping = TextWrapping.Wrap; ssp.Children.Add(U.T("Saved games", 15, P.Text, FontWeights.SemiBold, true)); ssp.Children.Add(e); }
            if (liveRecentHost != null) RecentSection(rsp);   // 2.0.6: your saved games, live match or not
            if (liveRecentHost != null) liveRecentHost.Child = rsp;
            if (liveSavedHost != null) liveSavedHost.Child = ssp;
            FillInspect();   // 1.6.9 match breakdown (local data, works with live match off too)
        }
        void RecentSection(StackPanel sp)
        {

            // recent matches
            var list = LiveList();
            var rhd = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Tag = "live:recent" };
            var rh = U.T("Your recent matches", 12, P.Dim, FontWeights.Bold); rh.VerticalAlignment = VerticalAlignment.Center;
            Panel pills = U.Wrap();   // 1.6.8 overhaul: the pills sit under the title, left, at every width
            pills.Margin = new Thickness(0, 0, 0, 4); rhd.Children.Add(rh);
            foreach (var f in new[] { "All", "Ranked", "Quick Play", "Saved", "Solo", "Duo", "Stack" })
            {
                string ff = f; bool on = liveFilter == f;
                var pill = U.SubTab(f + "  " + LiveFilterRows(list, f).Count, on, () => { liveFilter = ff; RenderLive(); }, 11);   // CBI 6
                pill.Margin = new Thickness(0, 0, 6, 4); pill.Tag = "live:filter:" + f; pills.Children.Add(pill);
            }
            sp.Children.Add(rhd);
            sp.Children.Add(pills);
            var shown = LiveFilterRows(list, liveFilter);
            if (list.Count == 0) sp.Children.Add(U.T("No matches yet.", 13, P.Dim));
            else if (shown.Count == 0) sp.Children.Add(U.T("None of your recent matches are " + (liveFilter == "Saved" ? "saved (☆ Save keeps one)." : liveFilter == "Solo" || liveFilter == "Duo" || liveFilter == "Stack" ? "tagged " + liveFilter.ToUpperInvariant() + " (the chip on each game sets it)." : liveFilter + "."), 13, P.Dim));
            foreach (var r in shown.Take(liveShowAll ? 25 : 10)) sp.Children.Add(LiveRow(r, false));
            if (shown.Count > 10)   // 1.6.8: SHOW MORE, 10 <-> all 25
            {
                var more = U.Button(liveShowAll ? "Show less" : "Show more (" + Math.Min(25, shown.Count) + ")", () => { liveShowAll = !liveShowAll; RenderLive(); });
                more.Tag = "live:more"; var mr = U.Row(more); mr.Margin = new Thickness(-5, 6, 0, 0); sp.Children.Add(mr);
            }
            var pn = U.T("Your own saved games. Other players are never stored.", 11, P.Dim2);
            pn.TextWrapping = TextWrapping.Wrap; pn.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(pn);
        }

        // ---- 1.6.5 MATCH tab: filter pills over YOUR RECENT MATCHES, and this session's strip
        string liveFilter = "All"; bool liveShowAll;
        List<LiveMatchRow> LiveFilterRows(List<LiveMatchRow> all, string f)
        {
            if (f == "Ranked") return all.Where(r => r.Mode.IndexOf("ranked", StringComparison.OrdinalIgnoreCase) >= 0 || r.Mode.IndexOf("competitive", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (f == "Quick Play") return all.Where(r => r.Mode.IndexOf("quick", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (f == "Saved") return all.Where(r => KeptByYou206(r.Id)).ToList();
            if (f == "Solo" || f == "Duo" || f == "Stack") return PartyFilterRows(all, f.ToLowerInvariant());
            return all;
        }

        // ---- replay bookmarks (roadmap 4): each ☆ SAVE'd code can carry tags and a short note, kept with it in data\replays.json
        // ("tags": [..], "note": ".."). Only on this PC. The filter row shows the tags in use with how many codes have each.
        static readonly string[] ReplayTagSet = { "Good game", "Bad game", "Learn from it", "Clutch", "Throw", "Review later" };
        string replayFilter = "", replayEdit = ""; TextBox replayNoteBox; bool liveRenderHeld;
        static List<string> ReplayTags(object v) { return J.A(v, "tags").Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)).Where(t => t != "").ToList(); }
        void SetReplayTag(string id, string tag, bool on)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            var tags = ReplayTags(v); tags.Remove(tag); if (on) tags.Add(tag);
            v["tags"] = ReplayTagSet.Where(tags.Contains).Cast<object>().ToArray();
            SaveReplays(); RenderLive();
        }
        void SetReplayNote(string id, string note)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            note = (note ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); if (note.Length > 200) note = note.Substring(0, 200);
            v["note"] = note; SaveReplays();
        }
        void SavedReplaysSection(StackPanel sp)
        {
            var head = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
            var sh = U.T("Saved games", 15, P.Text, FontWeights.SemiBold, true); sh.VerticalAlignment = VerticalAlignment.Center;
            var all = ReplaySaved.Where(kv => KeptByYou206(kv.Value)).OrderByDescending(kv => J.N(kv.Value, "t")).ToList();
            var inUse = ReplayTagSet.Select(t => new { t, n = all.Count(kv => ReplayTags(kv.Value).Contains(t)) }).Where(x => x.n > 0).ToList();
            if (replayFilter != "" && !inUse.Any(x => x.t == replayFilter)) replayFilter = "";
            var filt = U.Wrap(); filt.Tag = "replays:filter";
            if (inUse.Count > 0)
            {
                Action<string, string> fb = (label, tag) =>
                {
                    var b = U.Chip(label, replayFilter == tag ? P.Black : P.Dim, replayFilter == tag ? (Brush)P.Yellow : P.Panel2, null, 11.5);
                    b.Cursor = System.Windows.Input.Cursors.Hand; U.Click(b, () => { replayFilter = tag; RenderLive(); }); filt.Children.Add(b);
                };
                fb("ALL " + all.Count, "");
                foreach (var x in inUse) fb(x.t + " " + x.n, x.t);
            }
            DockPanel.SetDock(sh, Dock.Left); head.Children.Add(sh);
            filt.Margin = new Thickness(12, 0, 0, 0); head.Children.Add(filt);
            sp.Children.Add(head);
            foreach (var kv in all.Where(kv => replayFilter == "" || ReplayTags(kv.Value).Contains(replayFilter)))
            {
                string id = kv.Key; var v = kv.Value;
                var row = new LiveMatchRow { Id = id, T = J.N(v, "t"), Map = MapName(J.S(v, "map")), Mode = J.S(v, "mode"), Hero = J.S(v, "hero"), Out = J.S(v, "out"),
                    K = (int)Math.Max(0, J.N(v, "k")), D = (int)Math.Max(0, J.N(v, "d")), A = (int)Math.Max(0, J.N(v, "a")) };
                sp.Children.Add(LiveRow(row, true));
                // tags + note under the row, and the editor when open
                var tags = ReplayTags(v); string note = J.S(v, "note");
                var line = U.Wrap(); line.Margin = new Thickness(34, 0, 0, 4); line.Tag = "replays:tags";
                foreach (var t in tags) line.Children.Add(U.Chip(t, P.Text, P.Panel2, null, 11));
                if (note != "") { var nt = StampText("“" + note + "”", id, 12, P.Dim); nt.VerticalAlignment = VerticalAlignment.Center; nt.Margin = new Thickness(0, 0, 8, 0); nt.TextWrapping = TextWrapping.Wrap; line.Children.Add(nt); }
                bool editing = replayEdit == id;
                var eb = U.Button(editing ? "Done" : (tags.Count + note.Length == 0 ? "+ Tags / note" : "Edit"), () => { replayEdit = editing ? "" : id; RenderLive(); });
                line.Children.Add(eb);
                sp.Children.Add(line);
                VaultMarksInto(sp, id, replayEdit == id);   // 1.6.5 timestamped notes
                if (editing)
                {
                    var ed = new StackPanel { Margin = new Thickness(34, 0, 0, 8), Tag = "replays:editor" };
                    var tw = U.Wrap();
                    foreach (var t in ReplayTagSet)
                    {
                        string tt = t; bool on = tags.Contains(t);
                        var c = U.Chip((on ? "✓ " : "+ ") + t, P.Text, on ? (Brush)P.Sel : P.Panel2, null, 11.5);
                        c.Cursor = System.Windows.Input.Cursors.Hand; U.Click(c, () => SetReplayTag(id, tt, !on)); tw.Children.Add(c);
                    }
                    ed.Children.Add(tw);
                    var tb = new TextBox { Text = note, FontSize = 13, MaxLength = 200, Padding = new Thickness(6, 4, 6, 4) };
                    replayNoteBox = tb;
                    tb.LostKeyboardFocus += (s0, e0) => { SetReplayNote(id, tb.Text); if (liveRenderHeld) { liveRenderHeld = false; RenderLive(); } };
                    tb.KeyDown += (s0, e0) => { if (e0.Key == System.Windows.Input.Key.Enter) { SetReplayNote(id, tb.Text); replayEdit = ""; RenderLive(); } };
                    var f = U.Field(tb); f.Margin = new Thickness(0, 4, 0, 0); f.Width = 520; f.MaxWidth = 520; f.HorizontalAlignment = HorizontalAlignment.Left;   // looks like an input even when empty
                    ed.Children.Add(U.T("Note (what to watch for in this replay; Enter saves)", 11.5, P.Dim2)); ed.Children.Add(f);
                    sp.Children.Add(ed);
                }
            }
        }

        UIElement LiveRow(LiveMatchRow r, bool savedList)
        {
            var col = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            var row = new DockPanel { LastChildFill = true };
            string code = ReplaySaved.ContainsKey(r.Id) ? CodeFor(r.Id) : "";
            bool saved = KeptByYou206(r.Id);
            var right = U.Row();
            if (code != "")
            {
                var ct = U.T(code, 12, P.Dim, FontWeights.SemiBold); ct.FontFamily = P.Mono; ct.VerticalAlignment = VerticalAlignment.Center; ct.Margin = new Thickness(0, 0, 4, 0);
                ct.ToolTip = "Replay code. In Marvel Rivals: Career → Replays → enter the code."; right.Children.Add(ct);
                right.Children.Add(RowAct("Copy", () => CopyCode(code)));
            }
            var star = RowAct(saved ? "★ Saved" : "☆ Save", () => ToggleSaved(r)); star.ToolTip = saved ? "Remove from your saved replays." : "Keep this replay code in your saved list."; right.Children.Add(star);
            { var bk = RowAct(inspectId == r.Id ? "● Breakdown" : "▸ Breakdown", () => InspectGame(r.Id, "analysis")); bk.Tag = "live:breakdown"; bk.ToolTip = "Open this game: the review, your numbers and your notes."; right.Children.Add(bk); }
            // 1.6.8 overhaul: the code and its small buttons sit right after the game (no wide gap), or on their own line when narrow

            string hsrc; var segs = SegsOf(r.Id, r.Hero, out hsrc);   // 1.6.8: one hero rule for MATCH and STATS (MatchHeroes.cs)
            var h = Get(segs.Count > 0 ? segs[0].Id : r.Hero);
            Brush oc = r.Out == "win" ? P.Green : r.Out == "loss" ? P.Red : P.Dim;
            var left = U.Row();
            if (h != null) { var av = U.Avatar(h, 26); av.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(av); }
            var info = U.Col(
                U.Row(U.T(r.Out == "win" ? "WIN" : r.Out == "loss" ? "LOSS" : r.Out == "" ? "—" : r.Out.ToUpperInvariant(), 12.5, oc, FontWeights.Bold),
                      U.T(h == null && r.K + r.D + r.A == 0 ? "   stats still processing" : "   " + SegsText(segs, hsrc) + "   " + r.K + "/" + r.D + "/" + r.A, 12.5, h == null && r.K + r.D + r.A == 0 ? P.Dim : hsrc == "inferred" ? P.Dim : P.Text),
                      h == null && r.K + r.D + r.A == 0 ? (UIElement)new Border() : HeroEditButton(r.Id),
                      savedList ? (UIElement)new Border() : QuickMarkButton(r.Id),   // 1.6.8 Phase 3 quick timestamped notes
                      PartyChip(r.Id, r.Map, r.T, RenderLive)),   // 1.6.7 solo / duo / stack
                U.Row(U.T((r.Map != "" ? r.Map : "Unknown map") + (r.Mode != "" ? "  ·  " + r.Mode : "") + (r.T > 0 ? "  ·  " + LiveAgo(r.T) : ""), 11.5, P.Dim), RowMarkers(r.Id)));
            if (saved && !savedList)
            {
                var sv = J.G(ReplaySaved, r.Id); var tg = ReplayTags(sv); string nt = J.S(sv, "note");
                if (tg.Count > 0 || nt != "") { var tl = U.T((tg.Count > 0 ? "🏷 " + string.Join(", ", tg) : "") + (nt != "" ? (tg.Count > 0 ? "  ·  " : "") + "“" + nt + "”" : ""), 11.5, P.Yellow); tl.TextTrimming = TextTrimming.CharacterEllipsis; info.Children.Add(tl); }
            }
            left.Children.Add(info);
            var ie = RowImpact(r.Id); if (ie != null) left.Children.Insert(1, ie);
            row.Children.Add(left);
            if (!narrow) { right.Margin = new Thickness(24, 0, 0, 0); right.VerticalAlignment = VerticalAlignment.Center; left.Children.Add(right); }
            col.Children.Add(row);
            { var hl206 = RowHeadline206(r); if (hl206 != null) col.Children.Add(hl206); }   // 2.0.6 (Pass206.cs): its own line, so the buttons stay lined up
            if (heroEdit == r.Id) col.Children.Add(HeroEditor(r.Id, r.Hero));   // 1.6.8 inline hero fix
            if (markAdd == r.Id && !savedList) col.Children.Add(QuickMarks(r.Id));   // 1.6.8 quick notes + your video
            if (narrow) { right.Margin = new Thickness(34, 2, 0, 6); col.Children.Add(right); }
            var wrap = new Border { Child = col, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(-6, 0, -6, 0) };
            return wrap;
        }

        static Border RowAct(string text, Action a) { var b = U.SubTab(text, false, a, 11); b.Margin = new Thickness(0, 0, 4, 0); b.VerticalAlignment = VerticalAlignment.Center; return b; }
        // the game's Impact Score from the last build (data.json player.recent[].ie), a small coloured box before the hero
        FrameworkElement RowImpact(string id)
        {
            var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id); double v = J.N(rec, "ie");
            if (double.IsNaN(v)) return null;
            var b = new Border { Width = 34, Height = 26, CornerRadius = new CornerRadius(4), Background = P.Panel2, BorderBrush = IeBrush(v), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Top, Tag = "live:ie", ToolTip = "Impact Score " + Math.Round(v) + " / 100 (the match page and You > Stats have the details)",
                Child = new TextBlock { Text = Math.Round(v).ToString(CultureInfo.InvariantCulture), Foreground = IeBrush(v), FontWeight = FontWeights.Bold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            return b;
        }
        // ⏱ notes, ☠ death causes and events you logged on this game
        UIElement RowMarkers(string id)
        {
            var marks = J.A(J.G(ReplaySaved, id), "marks").ToList(); var mom = J.A(LoadMomentsCached(), id).ToList();
            int notes = marks.Count, deaths = marks.Count(x => DeathKinds.Contains(J.S(x, "dc"))) + mom.Count(x => DeathKinds.Contains(J.S(x, "k"))), evs = mom.Count(x => J.N(x, "ev") == 1);
            bool vid = VideoOf(id) != "";
            string t = (notes > 0 ? "   ⏱ " + notes : "") + (deaths > 0 ? "   ☠ " + deaths : "") + (evs > 0 ? "   ⚡ " + evs : "") + (vid ? "   ▶" : "");
            if (t == "") return new Border();
            var tb = U.T(t, 11.5, P.Yellow); tb.Tag = "live:markers"; tb.ToolTip = (notes > 0 ? notes + " timestamped notes. " : "") + (deaths > 0 ? deaths + " deaths tagged. " : "") + (evs > 0 ? evs + " replay events. " : "") + (vid ? "Your video is attached. " : "") + "⏱ opens them.";
            return tb;
        }
        Dictionary<string, object> momentsCache; DateTime momentsCacheAt;
        Dictionary<string, object> LoadMomentsCached() { if (momentsCache == null || (DateTime.Now - momentsCacheAt).TotalSeconds > 5) { momentsCache = LoadMoments(); momentsCacheAt = DateTime.Now; } return momentsCache; }

        static string SafeHero(string id) { id = id ?? ""; return id.Length > 4 ? id.Substring(0, 4) : id; }

        // ---- MATCH tab: "▸ HOW TO" drop-down, under PLAN THIS MATCH. Where your games come from, step by step.
        bool howOpen;
        void HowToSection(StackPanel sp)
        {
            var hdr = U.Row(U.T((howOpen ? "▾" : "▸") + " HOW TO", 12.5, P.Orange, FontWeights.Bold),
                U.T("   where your games come from", 11.5, P.Dim2));
            hdr.Margin = new Thickness(0, 4, 0, 4); hdr.Tag = "match:howto"; U.Click(hdr, () => { howOpen = !howOpen; RenderLive(); });
            sp.Children.Add(hdr);
            if (!howOpen) return;
            var box = new StackPanel { Margin = new Thickness(14, 0, 0, 8) };
            Action<string> head = t => { var x = U.H(t, 13.5, P.Yellow); x.Margin = new Thickness(0, 10, 0, 3); box.Children.Add(x); };
            Action<string> line = t => { var x = U.T(t, 12.5, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 1); box.Children.Add(x); };
            Action<string> small = t => { var x = U.T(t, 11.5, P.Dim2); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 2, 0, 2); box.Children.Add(x); };

            head("1. LOCAL FIRST (on this PC, nothing sent anywhere)");
            line("• The collector (optional, off by default): a separate program that saves a file after each match. Turn it on in Settings > Collector. A file Timestream can't use is set aside with the reason." + (ingest != null ? "  It is on now." : "  It is off now."));
            line("• A replay file: export your own game from RivalsData's replay viewer and use \"+ Replay\" on the game. It gives the most detail.\n• The screen reader: press the hotkey on the end-of-match scoreboard, check your line, then save.");
            line("• Your own recording: attach it to a saved game under Coach & map. Every time you click there opens the video at that moment.");
            small("You > Stats lists which numbers are missing and what fills them.");

            head("2. AFTER A MATCH");
            line("• A new collector file shows up in Matches and You within a few seconds, without a click.");
            line("• A scoreboard gives your numbers next to your usual. A replay file, or the collector's in-match reading, adds the fights, who killed you, and what your ults got.");
            line("• Next game: Heroes > Counter pick shows what to play into their team.");
            small(InboxStatus());
            sp.Children.Add(box);
        }

        // a folder next to the app: replay files you export land here (Replay206.cs, Auto206.cs)
        internal string ImportsDir { get { return System.IO.Path.Combine(root, "imports"); } }

        // ---------------------------------------------------------------- self-test and pictures: one made-up game in your list, memory only
        string LiveUseSample()
        {
            const string mid = "4964513_1796850505_1310373_11001_12";
            liveRows = new List<LiveMatchRow> { new LiveMatchRow { Id = mid, T = 1797000000, Dur = 583, Map = "Krakoa", Mode = "Competitive", Hero = "1050", Out = "win", K = 11, D = 1, A = 22 } };
            liveStatus = ""; ReplayCodes[mid] = "106485119301"; return mid;
        }
        void LiveClearSample() { liveGameStart = DateTime.MinValue; replayFilter = ""; replayEdit = ""; liveRows = null; liveStatus = ""; replays = null; }
    }
}
