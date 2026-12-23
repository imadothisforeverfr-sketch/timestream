// Timestream - 1.6.8 Phase 6: ImpactEngine replay-event mode, ONLY from a list you paste or type.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   One line per event: "04:12 First pick on enemy healer", "06:40 Wasted support ult", "08:15 Staggered death".
//   Each line is sorted into one of Timestream's moment kinds by plain words (ParseEvent), saved in YOUR data\moments.json on that
//   game (src "you", ev 1), so the Impact Score's Tier 2 (build.py moment_adjust, capped ±12) counts it like a typed moment.
//   Each kind has an ESTIMATED win swing (how much a moment like it usually moves a fight's odds): a rough guide, shown as such.
//   Nothing is read from the game or a replay file. Events name no players: "@name" is dropped and the box says not to type names.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal class ReplayEvent { public string At = "", K = "note", N = ""; }
        // estimated win swing per kind, in percentage points (rough guide)
        internal static readonly Dictionary<string, int> EventSwing = new Dictionary<string, int> {
            { "pick", 8 }, { "ult_win", 10 }, { "fight_win", 12 }, { "save", 4 }, { "fight_loss", -12 }, { "ult_waste", -6 }, { "first_death", -8 },
            { "dc_staggered", -4 }, { "dc_traded", 0 }, { "dc_ult", -3 }, { "dc_position", -5 }, { "dc_caught", -5 }, { "dc_cooldowns", -3 }, { "note", 0 } };
        static readonly Regex evLine = new Regex(@"^\s*\[?\s*((?:\d{1,2}:)?\d{1,2}[:.]\d{2})\s*\]?\s*[-–—:.,|]?\s*(.*)$");
        // first match wins: the order keeps "wasted ult" from reading as an ult win, and "first pick on them" from reading as your death
        static readonly string[][] EventRules = {
            new[] { "dc_staggered", @"\bstagger" }, new[] { "dc_traded", @"\btraded?\b|\btrade\b" }, new[] { "dc_position", @"out of position|bad position|overextend" },
            new[] { "dc_caught", @"\bcaught\b|\bflanked\b|got flanked|alone" }, new[] { "dc_cooldowns", @"no escape|no cooldown|cooldowns? (were |was )?(used|down|gone)|out of cooldowns" },
            new[] { "ult_waste", @"(wasted|whiffed|missed|dry|bad|useless)\b.*\bult|\bult\b.*\b(wasted|whiffed|missed|got nothing|for nothing|hit nobody)" },
            new[] { "dc_ult", @"(died|killed|dead|death)\b.*\b(their|enemy|an?)\b.*\bult|ult[- ]forced|forced by .*ult" },
            new[] { "pick", @"first pick on|opening pick|picked (their|the enemy|an enemy|enemy)|got the pick|killed (their|the enemy|enemy) (healer|support|strategist|tank|vanguard|dps|duelist)" },
            new[] { "first_death", @"first death|died first|got picked|i got picked|picked first|i was picked" },
            new[] { "ult_win", @"\bult\b.*\b(won|wipe|wiped|killed|kills|team ?kill)|(team ?wipe|wiped them).*\bult\b" },
            new[] { "fight_win", @"won (the |a )?(team ?)?fight|we wiped|team ?wipe|wiped them|took the point" },
            new[] { "fight_loss", @"lost (the |a )?(team ?)?fight|we got wiped|got team ?wiped|wiped us|lost the point" },
            new[] { "save", @"\bsaved?\b|\bpeel(ed)?\b|clutch" } };

        internal static ReplayEvent ParseEvent(string line)
        {
            line = Regex.Replace(line ?? "", @"@\S+", "").Trim();   // names never kept
            if (line == "") return null;
            var e = new ReplayEvent(); var m = evLine.Match(line);
            string text = line;
            if (m.Success) { e.At = NormalizeStamp(m.Groups[1].Value.Replace('.', ':')); text = m.Groups[2].Value.Trim(); if (e.At == "") text = line; }
            if (text == "") return null;
            e.N = text.Length > 120 ? text.Substring(0, 120) : text;
            string low = text.ToLowerInvariant();
            foreach (var r in EventRules) if (Regex.IsMatch(low, r[1])) { e.K = r[0]; break; }
            return e;
        }
        internal static List<ReplayEvent> ParseEvents(string text)
        {
            return (text ?? "").Replace("\r", "").Split('\n').Select(ParseEvent).Where(x => x != null).Take(40).ToList();
        }
        internal static string SwingText(string k) { int v; if (!EventSwing.TryGetValue(k, out v)) v = 0; return (v > 0 ? "+" : v < 0 ? "−" : "±") + Math.Abs(v) + "% win swing"; }

        string eventsOpen = "";
        UIElement EventsBox(string id)
        {
            var box = new StackPanel { Margin = new Thickness(0, 6, 0, 2), Tag = "events:box:" + id };
            // the breakdown of events already on this game
            var have = J.A(LoadMoments(), id).Where(x => J.S(x, "ev") == "1" || J.N(x, "ev") == 1).ToList();
            if (have.Count > 0)
            {
                int tot = have.Sum(x => { int v; return EventSwing.TryGetValue(J.S(x, "k"), out v) ? v : 0; });
                int pts = Math.Max(-MomentCap, Math.Min(MomentCap, have.Sum(x => MomentPoints(J.S(x, "k")))));
                box.Children.Add(U.T("EVENTS · " + have.Count + " · estimated net win swing " + (tot > 0 ? "+" : tot < 0 ? "−" : "±") + Math.Abs(tot) + "% · Impact " + (pts >= 0 ? "+" : "−") + Math.Abs(pts), 11.5, tot >= 0 ? P.Green : P.Red, FontWeights.Bold));
                foreach (var x in have.OrderBy(x => StampSec(J.S(x, "at"))))
                {
                    string k = J.S(x, "k"); int p = MomentPoints(k);
                    var r = U.Row(J.S(x, "at") != "" ? StampChip(id, J.S(x, "at")) : (FrameworkElement)new Border(),
                        U.T("  " + MomentLabel(k) + " · " + J.S(x, "n") + "   " + SwingText(k) + " · " + (p > 0 ? "+" + p : p < 0 ? "−" + (-p) : "0") + " Impact", 12, EventSwing.ContainsKey(k) && EventSwing[k] < 0 ? P.Red : EventSwing.ContainsKey(k) && EventSwing[k] > 0 ? P.Green : P.Dim));
                    r.Margin = new Thickness(-3, 0, 0, 1); r.Tag = "events:row"; box.Children.Add(r);
                }
            }
            if (eventsOpen != id)
            {
                var ob = U.Button(have.Count > 0 ? "+ Paste more events" : "Paste events", () => { eventsOpen = id; RenderLive(); }); ob.Tag = "events:open";
                ob.ToolTip = "Paste or type a list from your own replay watching, one per line: 04:12 First pick on enemy healer. Each counts in this game's Impact Score.";
                var w = U.Row(ob); w.Margin = new Thickness(-5, 2, 0, 0); box.Children.Add(w);
                return box;
            }
            var tb = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 13, Height = 96, MaxLength = 4000, Tag = "events:text", VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                ToolTip = "One event per line, time first: 04:12 First pick on enemy healer / 06:40 Wasted support ult / 08:15 Staggered death" };
            var prev = new StackPanel { Tag = "events:preview", Margin = new Thickness(0, 4, 0, 0) };
            Action draw = () =>
            {
                prev.Children.Clear();
                foreach (var e in ParseEvents(tb.Text))
                    prev.Children.Add(U.T((e.At != "" ? e.At + "  " : "(no time)  ") + MomentLabel(e.K) + " · " + e.N + "   " + SwingText(e.K), 12, e.K == "note" ? P.Dim : EventSwing[e.K] < 0 ? P.Red : P.Green));
            };
            tb.TextChanged += (s, e) => draw();
            box.Children.Add(U.T("Paste or type events from your own replay watching, one per line with its time. Don't type player names.", 11.5, P.Dim2));
            box.Children.Add(U.Field(tb)); box.Children.Add(prev);
            var acts = U.Row(); acts.Margin = new Thickness(-5, 4, 0, 0);
            var add = U.Button("Add events", () => AddEvents(id, ParseEvents(tb.Text)), true); add.Tag = "events:add"; acts.Children.Add(add);
            acts.Children.Add(U.Button("Cancel", () => { eventsOpen = ""; RenderLive(); }));
            box.Children.Add(acts);
            return box;
        }
        internal int eventsAdded;   // self-test
        void AddEvents(string id, List<ReplayEvent> evs)
        {
            evs = evs.Where(e => e != null).ToList();
            if (evs.Count == 0) { SetLiveNote("Nothing to add: one event per line, like 04:12 First pick on enemy healer.", P.Orange); return; }
            eventsAdded = evs.Count; eventsOpen = "";
            var all = LoadMoments(); var list = J.A(all, id).ToList();
            foreach (var e in evs) list.Add(new Dictionary<string, object> { { "at", e.At }, { "k", e.K }, { "n", e.N }, { "ev", 1 } });
            all[id] = list.ToArray();
            if (!(SelfTest && momentsPathTest == null))
            {
                try { WriteJsonFile(MomentsPath, all, badFiles.Contains(MomentsPath), true); }
                catch (Exception ex) { HookError("moments.json save", ex); SetLiveNote("Couldn't save the events: " + ex.Message, P.Red); return; }
            }
            else eventsTestStore = all;
            PartyToast(evs.Count + (evs.Count == 1 ? " event" : " events") + " added. Impact follows in a few seconds.");
            ScheduleLocalRebuild(); RenderLive();
        }
        internal Dictionary<string, object> eventsTestStore;   // self-test: what would have been written
    }
}
