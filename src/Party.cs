// Timestream - solo / duo / stack tags (Social Aspect, item 1). 1.6.7, reworked in 1.6.8 step 1.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   data\party.json = { "<match id>": { "p": "solo" | "duo" | "stack" | "none", "src": "confirmed" | "session" | "guess" | "none", "t": unix } }.
//   stack = 3 or more. Only the party SIZE of the player's own games: teammates are never named, looked up or saved.
//   Sources (1.6.8): Confirmed = you set it. SessionInherited = carried from your last confirmed tag to the next games within
//   90 minutes (Settings > MATCH, off by default). Guessed = from your own public party size (Settings > MATCH, off by default).
//   None = you cleared it (right-click > clear): nothing is guessed or inherited onto it again.
//   1.6.7 files ("src": "you" / "guess") are read as Confirmed / Guessed and written in the new form on the next save.
//   MATCH   a chip on each game: confirmed = SOLO / DUO / STACK (solid), unconfirmed = SOLO? / DUO? / STACK? (dashed border, also
//           on hover). The first click on an unconfirmed chip confirms it; later clicks cycle solo > duo > stack > solo.
//   STATS   the SOLO / DUO / STACK card counts Confirmed tags only (build.py party_split); unconfirmed ones are shown apart.
//   Nothing is read from the game. party.json is on release.py's PERSONAL list and in BACK UP / RESTORE.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal static readonly string[] PartyKinds = { "solo", "duo", "stack" };
        internal const double PartySessionWindow = 90 * 60;   // seconds after your last confirmed game
        string partyPathTest;   // self-test only: a temp file, so the real party.json is never touched
        Dictionary<string, object> partyTags;
        string PartyPath { get { return partyPathTest ?? System.IO.Path.Combine(root, "data", "party.json"); } }
        bool PartyGuessOn { get { return RvLiveOn && J.G(cfg, "party_autoguess") as bool? == true; } }
        bool PartySessionOn { get { return J.G(cfg, "party_session") as bool? == true; } }

        Dictionary<string, object> PartyTags()
        {
            if (partyTags != null) return partyTags;
            if (SelfTest && partyPathTest == null) return partyTags = new Dictionary<string, object>();   // self-test: never the real tags
            try { partyTags = System.IO.File.Exists(PartyPath) ? ReadJson(PartyPath) : null; } catch { partyTags = null; }
            partyTags = partyTags ?? new Dictionary<string, object>();
            MigrateParty(partyTags);
            return partyTags;
        }
        // pure: 1.6.7 sources to 1.6.8 ones ("you" -> confirmed, "you" + none -> none); unknown entries are left as they are
        internal static void MigrateParty(Dictionary<string, object> all)
        {
            foreach (var k in all.Keys.ToList())
            {
                var v = all[k] as Dictionary<string, object>; if (v == null) continue;
                string src = J.S(v, "src"), p = J.S(v, "p");
                if (src == "you") v["src"] = p == "none" ? "none" : "confirmed";
            }
        }
        void SaveParty()
        {
            if (SelfTest && partyPathTest == null) return;   // the self-test clicks around: only its own temp file is ever written
            try { WriteJsonFile(PartyPath, PartyTags(), badFiles.Contains(PartyPath), true); }
            catch (Exception ex) { HookError("party.json save", ex); SetLiveNote("Couldn't save the tag: " + ex.Message, P.Red); }
        }
        // the tag of one game: "solo" / "duo" / "stack", or "" (none, or cleared); src = "confirmed" / "session" / "guess" / "none" / ""
        string PartyOf(string id, out string src)
        {
            var v = J.G(PartyTags(), id); string p = J.S(v, "p"); src = J.S(v, "src");
            return PartyKinds.Contains(p) ? p : "";
        }
        internal static bool PartyConfirmed(string src) { return src == "confirmed" || src == "you"; }
        internal static string NextParty(string cur) { int i = Array.IndexOf(PartyKinds, cur); return i < 0 || i + 1 >= PartyKinds.Length ? "solo" : PartyKinds[i + 1]; }
        internal static string PartyFromSize(int n) { return n == 1 ? "solo" : n == 2 ? "duo" : n >= 3 && n <= 6 ? "stack" : ""; }
        // pure: what a click does. Unconfirmed (session / guess) -> the same tag, confirmed. Confirmed -> the next one. Nothing / cleared -> solo.
        internal static string PartyAfterClick(string p, string src)
        {
            if (p == "") return "solo";
            return PartyConfirmed(src) ? NextParty(p) : p;
        }
        // pure: a guess goes in only where nothing is set yet (any tag, a cleared one included, always wins over a guess)
        internal static bool ApplyPartyGuess(Dictionary<string, object> all, string id, string p, double t = 0)
        {
            if (all == null || string.IsNullOrEmpty(id) || !PartyKinds.Contains(p) || all.ContainsKey(id)) return false;
            all[id] = new Dictionary<string, object> { { "p", p }, { "src", "guess" }, { "t", t } };
            return true;
        }
        // pure: sticky session. Each game with no tag (or only a guess) that started within `window` seconds after your latest
        // confirmed game before it gets that tag as "session". Never writes "confirmed"; never touches confirmed or cleared games.
        // games: (match id, start time). Times of confirmed tags come from their "t", else from `games`.
        internal static int InheritParty(Dictionary<string, object> all, IList<Tuple<string, double>> games, double window)
        {
            if (all == null || games == null) return 0;
            Func<string, double> timeOf = id =>
            {
                double t = J.N(J.G(all, id), "t");
                if (!double.IsNaN(t) && t > 0) return t;
                var g = games.FirstOrDefault(x => x.Item1 == id); return g == null ? double.NaN : g.Item2;
            };
            var conf = all.Where(kv => PartyConfirmed(J.S(kv.Value, "src")) && PartyKinds.Contains(J.S(kv.Value, "p")))
                          .Select(kv => new { p = J.S(kv.Value, "p"), t = timeOf(kv.Key) }).Where(x => !double.IsNaN(x.t)).OrderBy(x => x.t).ToList();
            int n = 0;
            foreach (var g in games.OrderBy(x => x.Item2))
            {
                var v = J.G(all, g.Item1); string src = J.S(v, "src");
                if (v != null && src != "guess" && src != "session") continue;   // confirmed or cleared: never changed
                var last = conf.LastOrDefault(x => x.t < g.Item2);
                if (last == null || g.Item2 - last.t > window) continue;
                if (src == "session" && J.S(v, "p") == last.p) continue;
                all[g.Item1] = new Dictionary<string, object> { { "p", last.p }, { "src", "session" }, { "t", g.Item2 } };
                n++;
            }
            return n;
        }
        // pure: one presence reading folded into the party size seen before the match. 0 = unknown.
        // 1.6.8: the LATEST size seen in a team before the match (a friend who left no longer counts), in a match only 1-5
        // (6 may be the whole team). Online and not in a team: alone (1). Offline: unknown again.
        internal static int PartyObserve(int seen, string status, int party)
        {
            if (status == "in_team") return party >= 1 && party <= 6 ? party : seen;
            if (status == "in_game") return party >= 1 && party <= 5 ? Math.Max(seen, party) : seen;
            if (status == "offline") return 0;
            if (status == "" || status == "in_game_old") return seen;
            return 1;
        }
        double PartyTimeOf(string id)
        {
            var r = (liveRows ?? new List<LiveMatchRow>()).FirstOrDefault(x => x.Id == id);
            return r != null && r.T > 0 ? r.T : 0;
        }
        void ClickParty(string id, string map, double t)
        {
            string src, p = PartyOf(id, out src), next = PartyAfterClick(p, src);
            PartyTags()[id] = new Dictionary<string, object> { { "p", next }, { "src", "confirmed" }, { "t", t > 0 ? t : PartyTimeOf(id) } };
            PartyInheritNow();
            SaveParty(); ScheduleLocalRebuild();   // 1.6.8 Phase 2: STATS follows a tag within seconds
            PartyToast("Tagged " + next.ToUpperInvariant() + (map != "" ? ": " + map : ""));
        }
        void ClearParty(string id, string map)
        {
            PartyTags()[id] = new Dictionary<string, object> { { "p", "none" }, { "src", "none" }, { "t", PartyTimeOf(id) } };
            SaveParty(); ScheduleLocalRebuild();
            PartyToast("Tag cleared" + (map != "" ? ": " + map : "") + ". Nothing is guessed or carried onto it again.");
        }
        void PartyInheritNow()
        {
            if (!PartySessionOn || liveRows == null) return;
            InheritParty(PartyTags(), liveRows.Select(r => Tuple.Create(r.Id, r.T)).ToList(), PartySessionWindow);
        }

        // ---- the guess (off by default): kept in memory while the game runs, saved once the game's row is listed
        int partySeen; string partyPending = ""; double partyPendingAfter;
        void PartyOnStatus(string status, int party, bool wasInGame)
        {
            if (!PartyGuessOn) { partySeen = 0; partyPending = ""; return; }
            if (wasInGame && status != "in_game")
            {
                partyPending = PartyFromSize(partySeen);
                partyPendingAfter = liveGameStart == DateTime.MinValue ? UnixNow() - 1800 : ToUnix(liveGameStart) - 120;
                partySeen = 0;
            }
            partySeen = PartyObserve(partySeen, status, party);
        }
        // after every refresh of your match list: the pending guess, then the sticky session tags
        void PartyApplyPending()
        {
            bool changed = false;
            if (partyPending != "" && liveRows != null)
            {
                if (UnixNow() - partyPendingAfter > 4 * 3600) partyPending = "";   // the game never showed up: drop the guess
                else
                {
                    var r = liveRows.Where(x => x.T >= partyPendingAfter).OrderBy(x => x.T).FirstOrDefault();
                    if (r != null) { changed |= ApplyPartyGuess(PartyTags(), r.Id, partyPending, r.T); partyPending = ""; }
                }
            }
            if (PartySessionOn && liveRows != null) changed |= InheritParty(PartyTags(), liveRows.Select(x => Tuple.Create(x.Id, x.T)).ToList(), PartySessionWindow) > 0;
            if (changed) SaveParty();
        }

        // ---- a short notice after a click (bottom right, any tab, 3.5 s)
        Border partyToast; internal string lastPartyToast;
        void PartyToast(string text)
        {
            lastPartyToast = text;
            if (shell == null || SelfTest) return;
            if (partyToast != null) shell.Children.Remove(partyToast);
            var b = new Border { Child = U.T(text, 13, P.Text, FontWeights.SemiBold), Background = P.Panel, BorderBrush = P.Green, BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8, 14, 8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 24), IsHitTestVisible = false };
            Grid.SetRow(b, 1); partyToast = b; shell.Children.Add(b);
            var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            tm.Tick += (s, e) => { tm.Stop(); if (partyToast == b) { shell.Children.Remove(b); partyToast = null; } };
            tm.Start();
        }

        // ---- MATCH: the chip on a game row / LAST GAME
        static Brush PartyBrush(string p) { return p == "solo" ? (Brush)P.Blue : p == "duo" ? P.Purple : P.Yellow; }
        internal static string PartyChipText(string p, string src) { return p == "" ? "+ PARTY" : p.ToUpperInvariant() + (PartyConfirmed(src) ? "" : "?"); }
        FrameworkElement PartyChip(string id, string map, double t, Action after)
        {
            string src, p = PartyOf(id, out src); bool conf = p != "" && PartyConfirmed(src), unconf = p != "" && !conf;
            var txt = U.T(PartyChipText(p, src), 10.5, p == "" ? (Brush)P.Dim2 : conf ? P.Black : PartyBrush(p), FontWeights.SemiBold);
            txt.TextWrapping = TextWrapping.NoWrap; txt.Margin = new Thickness(7, 1, 7, 1); txt.VerticalAlignment = VerticalAlignment.Center;
            var g = new Grid { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { Background = p == "" || unconf ? (Brush)P.Panel2 : PartyBrush(p), CornerRadius = new CornerRadius(5) });
            if (unconf)   // dashed: drawn as its own shape, so hover (U.Click changes Opacity only) never makes it look confirmed
                g.Children.Add(new Rectangle { Stroke = PartyBrush(p), StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 3, 2 }, RadiusX = 5, RadiusY = 5, Tag = "party:dashed" });
            g.Children.Add(txt);
            string from = src == "session" ? "carried from your last confirmed game (within 90 minutes)" : "guessed from your party size";
            g.ToolTip = p == "" ? "Tag this game solo, duo or stack (3+). Clicks go solo > duo > stack > solo; right-click clears."
                : unconf ? PartyChipText(p, src) + " is not confirmed: " + from + ". Click once to confirm it; it only counts on STATS once confirmed."
                : p.ToUpperInvariant() + ": your tag. Click for the next one (solo > duo > stack > solo); right-click clears.";
            g.ToolTip += " Only the party size is kept, never who was in it.";
            g.Background = Brushes.Transparent; g.Tag = "party:chip:" + id;
            U.Click(g, () => { ClickParty(id, map, t); if (after != null) after(); });
            var cm = new ContextMenu(); var mi = new MenuItem { Header = "Clear the tag" }; mi.Click += (s, e) => { ClearParty(id, map); if (after != null) after(); }; cm.Items.Add(mi); g.ContextMenu = cm;
            System.Windows.Automation.AutomationProperties.SetName(g, "Party tag " + (p == "" ? "none" : PartyChipText(p, src)));
            return g;
        }
        // Solo / Duo / Stack pills: confirmed and unconfirmed both (an unconfirmed row shows its "?")
        List<LiveMatchRow> PartyFilterRows(List<LiveMatchRow> all, string kind)
        {
            return all.Where(r => { string s; return PartyOf(r.Id, out s) == kind; }).ToList();
        }

        // ---- STATS: SOLO / DUO / STACK (build.py party_split: confirmed tags only)
        internal static string PartyGroupText(object grp)
        {
            double n = J.N(grp, "n"); if (double.IsNaN(n)) n = 0;
            double need = J.N(grp, "need"); if (double.IsNaN(need)) need = Math.Max(0, 3 - n);
            if (n == 0) return "No confirmed games yet.";
            if (need > 0) return n + (n == 1 ? " game" : " games") + ", need " + need + " more.";
            double wr = J.N(grp, "wr"), ie = J.N(grp, "ie"), rp = J.N(grp, "rp");
            return n + " games · " + (double.IsNaN(wr) ? "?" : wr.ToString(CultureInfo.InvariantCulture)) + "% won"
                + (double.IsNaN(ie) ? "" : " · Impact " + ie.ToString(CultureInfo.InvariantCulture))
                + (double.IsNaN(rp) ? "" : " · " + (rp > 0 ? "+" : "") + rp.ToString("0.#", CultureInfo.InvariantCulture) + " rank points a ranked game");
        }
        FrameworkElement PartyCard(object mi)
        {
            var pt = J.G(mi, "party");
            var s = new StackPanel();
            s.Children.Add(U.Section("Solo / Duo / Stack"));
            var gs = J.A(pt, "groups").ToList();
            var row = U.Cols(1, 1, 1);
            int i = 0;
            foreach (var k in PartyKinds)
            {
                var grp = gs.FirstOrDefault(x => J.S(x, "p") == k);
                double wr = J.N(grp, "wr"), un = J.N(grp, "unconf");
                var col = U.Col(U.T(k.ToUpperInvariant(), 11.5, P.Dim, FontWeights.Bold),
                    U.H(double.IsNaN(wr) ? "—" : wr + "%", 22, double.IsNaN(wr) ? P.Dim : wr >= 50 ? P.Green : P.Red));
                var tb = U.T(PartyGroupText(grp), 12, P.Dim); tb.TextWrapping = TextWrapping.Wrap; col.Children.Add(tb);
                if (!double.IsNaN(un) && un > 0) { var ut = U.T("+" + un + " unconfirmed, not counted", 11, P.Dim2); ut.Tag = "party:unconf:" + k; col.Children.Add(ut); }
                if (i > 0) col.Margin = new Thickness(12, 0, 0, 0);
                col.Tag = "party:group:" + k;
                row.Children.Add(U.At(col, i++));
            }
            s.Children.Add(R(row));
            var hint = U.T(J.N(pt, "tagged") > 0 || J.N(pt, "unconfirmed") > 0 ? "Confirmed tags only (Quick Play + Competitive). A DUO? chip on the MATCH tab is unconfirmed until you click it. 3 games per group before numbers show."
                : "Tag your games SOLO, DUO or STACK on the MATCH tab (the chip on each game). Win rate and Impact Score split by party show here after 3 confirmed games each.", 12, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(hint);
            s.Children.Add(SrcLine("your own tags in data\\party.json and your saved matches; only the party size is kept, never who was in it"));
            var c = U.Card(s); c.Tag = "mine:party"; return c;
        }
    }
}
