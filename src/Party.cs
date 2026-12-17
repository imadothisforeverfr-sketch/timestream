// Timestream - 1.6.7 solo / duo / stack tags (Social Aspect, item 1).
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   data\party.json = { "<match id>": { "p": "solo" | "duo" | "stack" | "none", "src": "you" | "guess" } }. stack = 3 or more.
//   Only the party SIZE of the player's own games: teammates are never named, looked up or saved.
//   MATCH   a SOLO / DUO / STACK chip on each of YOUR RECENT MATCHES, the saved replays and LAST GAME; a click cycles
//           solo > duo > stack > none. Filter pills Solo / Duo / Stack.
//   Guess   (Settings > MATCH, on unless set false) from the player's own public presence the live tracker already reads:
//           the largest party size seen while in a team before the match (in a match only when 1-5: RivalsVision may report
//           the whole team of 6 there). A tag the player set ("you", "none" included) is never overwritten by a guess.
//   STATS   the SOLO / DUO / STACK card (build.py party_split): Quick Play + Competitive, 3 games per group before numbers.
//   Nothing is read from the game. party.json is on release.py's PERSONAL list and in BACK UP / RESTORE.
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
        internal static readonly string[] PartyKinds = { "solo", "duo", "stack" };
        string partyPathTest;   // self-test only: a temp file, so the real party.json is never touched
        Dictionary<string, object> partyTags;
        string PartyPath { get { return partyPathTest ?? System.IO.Path.Combine(root, "data", "party.json"); } }
        bool PartyGuessOn { get { return RvLiveOn && J.G(cfg, "party_guess") as bool? != false; } }

        Dictionary<string, object> PartyTags()
        {
            if (partyTags != null) return partyTags;
            if (SelfTest && partyPathTest == null) return partyTags = new Dictionary<string, object>();   // self-test: never the real tags
            try { partyTags = System.IO.File.Exists(PartyPath) ? ReadJson(PartyPath) : null; } catch { partyTags = null; }
            return partyTags ?? (partyTags = new Dictionary<string, object>());
        }
        void SaveParty()
        {
            if (SelfTest && partyPathTest == null) return;   // the self-test clicks around: only its own temp file is ever written
            try { WriteJsonFile(PartyPath, PartyTags(), badFiles.Contains(PartyPath), true); }
            catch (Exception ex) { HookError("party.json save", ex); SetLiveNote("Couldn't save the tag: " + ex.Message, P.Red); }
        }
        // the tag of one game: "solo" / "duo" / "stack", or "" (none, or set to none)
        string PartyOf(string id, out bool guessed)
        {
            var v = J.G(PartyTags(), id); string p = J.S(v, "p");
            guessed = J.S(v, "src") == "guess";
            return PartyKinds.Contains(p) ? p : "";
        }
        internal static string NextParty(string cur) { int i = Array.IndexOf(PartyKinds, cur); return i < 0 ? "solo" : i + 1 < PartyKinds.Length ? PartyKinds[i + 1] : ""; }
        internal static string PartyFromSize(int n) { return n == 1 ? "solo" : n == 2 ? "duo" : n >= 3 && n <= 6 ? "stack" : ""; }
        // pure: a guess goes in only where nothing is set yet (a tag you set, "none" included, always wins)
        internal static bool ApplyPartyGuess(Dictionary<string, object> all, string id, string p)
        {
            if (all == null || string.IsNullOrEmpty(id) || !PartyKinds.Contains(p) || all.ContainsKey(id)) return false;
            all[id] = new Dictionary<string, object> { { "p", p }, { "src", "guess" } };
            return true;
        }
        // pure: one presence reading folded into the party size seen before the match. 0 = unknown.
        // In a team: the largest size since you were last seen alone. In a match: only 1-5 (6 may be the whole team).
        // Online and not in a team: alone (1). Offline: unknown again.
        internal static int PartyObserve(int seen, string status, int party)
        {
            if (status == "in_team") return party >= 1 && party <= 6 ? Math.Max(seen, party) : seen;
            if (status == "in_game") return party >= 1 && party <= 5 ? Math.Max(seen, party) : seen;
            if (status == "offline") return 0;
            if (status == "" || status == "in_game_old") return seen;
            return 1;
        }
        void CycleParty(string id)
        {
            bool g; string next = NextParty(PartyOf(id, out g));
            PartyTags()[id] = new Dictionary<string, object> { { "p", next == "" ? "none" : next }, { "src", "you" } };
            SaveParty();
            SetLiveNote(next == "" ? "Tag removed. A guess won't put it back." : "Tagged " + next.ToUpperInvariant() + ". STATS splits your games by it after the next refresh.", P.Green);
        }

        // ---- the guess: kept in memory while the game runs, saved once the game's row is listed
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
        void PartyApplyPending()
        {
            if (partyPending == "" || liveRows == null) return;
            if (UnixNow() - partyPendingAfter > 4 * 3600) { partyPending = ""; return; }   // the game never showed up: drop the guess
            var r = liveRows.Where(x => x.T >= partyPendingAfter).OrderBy(x => x.T).FirstOrDefault();
            if (r == null) return;
            if (ApplyPartyGuess(PartyTags(), r.Id, partyPending)) SaveParty();
            partyPending = "";
        }

        // ---- MATCH: the chip on a game row / LAST GAME
        FrameworkElement PartyChip(string id, Action after)
        {
            bool g; string p = PartyOf(id, out g);
            var b = U.Chip(p == "" ? "+ PARTY" : p.ToUpperInvariant(), p == "" ? (Brush)P.Dim2 : P.Black, p == "" ? (Brush)P.Panel2 : p == "solo" ? P.Blue : p == "duo" ? P.Purple : P.Yellow, null, 10.5);
            b.Padding = new Thickness(7, 1, 7, 1); b.Margin = new Thickness(8, 0, 0, 0);
            if (g) b.Opacity = 0.55;
            b.ToolTip = (p == "" ? "Tag this game solo, duo or stack (3+)." : g ? p.ToUpperInvariant() + ": guessed from your party size. Click to set it yourself." : p.ToUpperInvariant() + ": your tag.")
                + " A click goes solo > duo > stack > none. Only the party size is kept, never who was in it.";
            b.Cursor = System.Windows.Input.Cursors.Hand; b.Tag = "party:chip:" + id;
            U.Click(b, () => { CycleParty(id); if (after != null) after(); });
            System.Windows.Automation.AutomationProperties.SetName(b, "Party tag " + (p == "" ? "none" : p));
            return b;
        }
        List<LiveMatchRow> PartyFilterRows(List<LiveMatchRow> all, string kind)
        {
            return all.Where(r => { bool g; return PartyOf(r.Id, out g) == kind; }).ToList();
        }

        // ---- STATS: SOLO / DUO / STACK (build.py party_split)
        internal static string PartyGroupText(object grp)
        {
            double n = J.N(grp, "n"); if (double.IsNaN(n)) n = 0;
            double need = J.N(grp, "need"); if (double.IsNaN(need)) need = Math.Max(0, 3 - n);
            if (n == 0) return "No games tagged yet.";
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
                double n = J.N(grp, "n"), wr = J.N(grp, "wr"), gu = J.N(grp, "guessed");
                var col = U.Col(U.T(k.ToUpperInvariant(), 11.5, P.Dim, FontWeights.Bold),
                    U.H(double.IsNaN(wr) ? "—" : wr + "%", 22, double.IsNaN(wr) ? P.Dim : wr >= 50 ? P.Green : P.Red));
                var tb = U.T(PartyGroupText(grp), 12, P.Dim); tb.TextWrapping = TextWrapping.Wrap; col.Children.Add(tb);
                if (!double.IsNaN(gu) && gu > 0) col.Children.Add(U.T(gu + " guessed", 11, P.Dim2));
                if (i > 0) col.Margin = new Thickness(12, 0, 0, 0);
                col.Tag = "party:group:" + k;
                row.Children.Add(U.At(col, i++));
            }
            s.Children.Add(R(row));
            var hint = U.T(J.N(pt, "tagged") > 0 ? "Quick Play + Competitive games you tagged on the MATCH tab (or guessed from your party size). 3 games per group before numbers show."
                : "Tag your games SOLO, DUO or STACK on the MATCH tab (the chip on each game). Win rate and Impact Score split by party show here after 3 games each.", 12, P.Dim2);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(hint);
            s.Children.Add(SrcLine("your own tags in data\\party.json and your saved matches; only the party size is kept, never who was in it"));
            var c = U.Card(s); c.Tag = "mine:party"; return c;
        }
    }
}
