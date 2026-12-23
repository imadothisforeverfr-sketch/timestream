// Timestream: HEROES > Who counters me and Counter pick.
// Split out of RivalsCompanion.cs in 2.1, code unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ WHO COUNTERS ME
        // Pick the hero you are on; it lists, by role, the enemies that shut you down and how to play into them.
        FrameworkElement ThreatsPage()
        {
            var sp = new StackPanel();
            var me = Get(meId) ?? heroes.FirstOrDefault();
            if (me == null) return U.Scroll(sp);
            var head = new StackPanel();
            head.Children.Add(U.Section("Who counters me"));
            head.Children.Add(U.T("Click the hero you're on, or \"Pick any hero\" for one outside your pool.", 13.5, P.Dim));
            var pick = U.Wrap(); pick.Margin = new Thickness(0, 8, 0, 4);
            var ids = pool.ToList(); if (!ids.Contains(me.Id)) ids.Insert(0, me.Id);
            foreach (var id in ids)
            {
                var h = Get(id); if (h == null) continue;
                bool on = h.Id == me.Id;
                var b = U.Slant(U.Row(U.Avatar(h, 30), U.H("  " + h.Name.ToUpperInvariant(), 16, on ? P.Text : P.Text)), on ? (Brush)P.Sel : P.Panel2, new Thickness(10, 4, 14, 4), -10);
                b.Margin = new Thickness(0, 0, 8, 6);
                string hid = h.Id;
                U.Click(b, () => { meId = hid; Show("threats"); });
                pick.Children.Add(b);
            }
            var change = U.Button(threatPick ? "Close ▲" : "Pick any hero ▼", () => { threatPick = !threatPick; Show("threats"); });
            change.Margin = new Thickness(0, 0, 0, 6);
            pick.Children.Add(change);
            head.Children.Add(pick);
            if (threatPick) head.Children.Add(RolePicker(x => x.Id == meId, id => { meId = id; threatPick = false; Show("threats"); }));
            // what you are weak to, at a glance
            var weak = me.Stopped.Where(c => c != "shield" && c != "barrier").ToList();
            if (weak.Count > 0) head.Children.Add(LabeledChips("YOU'RE WEAK TO", weak, false));
            foreach (var cr in Logic.CcRows(me).Where(x => x[1] == "U" || x[1] == "I" || x[1] == "P"))
                head.Children.Add(U.Row(U.T("YOUR SAFE WINDOW  ", 11.5, P.Green, FontWeights.Bold), U.T(cr[0] + (cr[2] != "" ? " (" + cr[2] + ")" : "") + ": " + (cr[1] == "U" ? "CC can't stop you" : cr[1] == "I" ? "nothing can hit you" : cr[3]), 14, P.Text, FontWeights.SemiBold)));
            // every counter, scored once: known counters (RivalsVision matchup notes) first, then hard answers, then win rate
            var scored = heroes.Where(t => t.Id != me.Id).Select(t =>
            {
                var a = Logic.Answers(t, me);
                int hard = a.Keys.Count(k => k != "shield" && k != "barrier");
                // RivalsVision's matchup notes are tips for playing t into me, not a verdict that t counters me (checked 2026-12-12:
                // Winter Soldier's note for The Thing is "Bionic Hook can't yank him"), so they no longer add to the score or make a row
                bool known = false;
                string kit = Logic.Kit(t, me);
                double s = hard + (known ? 1.5 : 0) + (kit != null ? 1.25 : 0) + (double.IsNaN(t.Wr) || t.G < MinWrGames ? 0 : (t.Wr - 50) / 4);
                return new { t, a, hard, known, kit, s };
            }).Where(x => x.hard > 0 || x.known || x.kit != null).ToList();
            // BIGGEST THREATS: the four to watch for, at a glance
            var top = scored.OrderByDescending(x => x.known).ThenByDescending(x => x.s).Take(4).ToList();
            if (top.Count > 0)
            {
                var tw = U.Wrap(); tw.Margin = new Thickness(0, 6, 0, 0);
                var tl = U.T("BIGGEST THREATS  ", 11.5, P.Dim, FontWeights.Bold); tl.VerticalAlignment = VerticalAlignment.Center; tl.Width = 150; tw.Children.Add(tl);
                foreach (var x in top)
                {
                    string why = Logic.AbilityText(x.a, 1, x.t); if (why == "" && x.kit != null) why = x.kit; if (why == "" && x.known) why = "known counter";
                    var chip = U.Row(U.Avatar(x.t, 26), U.T("  " + x.t.Name, 13, P.Text, FontWeights.SemiBold), U.T(why == "" ? "" : "  " + why, 11.5, P.Orange));
                    var cb = new Border { Child = chip, Background = P.B("#F2636F", 0.10), CornerRadius = new CornerRadius(14), Padding = new Thickness(4, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                    string tid0 = x.t.Id; U.Click(cb, () => SelectHero(tid0)); cb.ToolTip = "Open " + x.t.Name;
                    tw.Children.Add(cb);
                }
                head.Children.Add(tw);
            }
            sp.Children.Add(U.Card(head));

            // PLAYING <ME> (user, 2026-12-12: "add simple things to tips, like avoid small rooms on Spider-Man"): the quick tips, how to
            // play and what you're weak to, so the page says what to do and not only who to fear
            if (me.Simple.Count > 0 || me.Weak != "")
            {
                var tc = new StackPanel();
                var tg = U.Cols(1, 1);
                var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
                left.Children.Add(U.T("QUICK TIPS", 11.5, P.Yellow, FontWeights.Bold));
                foreach (var s in me.Simple) left.Children.Add(Bullet(s));
                tg.Children.Add(U.At(left, 0));
                var right = new StackPanel();
                if (me.Play != "") { right.Children.Add(U.T("HOW TO PLAY", 11.5, P.Dim, FontWeights.Bold)); var pt = U.T(me.Play, 13, P.Text); pt.TextWrapping = TextWrapping.Wrap; pt.Margin = new Thickness(0, 2, 0, 8); right.Children.Add(pt); }
                if (me.Weak != "") { right.Children.Add(U.T("YOUR WEAK SPOTS", 11.5, P.Orange, FontWeights.Bold)); var wt0 = U.T(me.Weak, 13, P.Text); wt0.TextWrapping = TextWrapping.Wrap; wt0.Margin = new Thickness(0, 2, 0, 0); right.Children.Add(wt0); }
                tg.Children.Add(U.At(right, 1));
                tc.Children.Add(R(tg));
                sp.Children.Add(FoldCard("threat-tips", "Playing " + me.Name, P.G(90, "#F1D08A", "#4CCB92"), tc));
            }

            var rg = U.Cols(1, 1, 1); int ri = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var col = new StackPanel();
                col.Children.Add(U.Section(role + "s that counter you", P.G(90, P.RoleHex(role), P.RoleHex(role))));
                var list = scored.Where(x => x.t.Is(role)).OrderByDescending(x => x.known).ThenByDescending(x => x.s).Take(narrow ? 6 : 8).ToList();
                if (list.Count == 0) col.Children.Add(U.T("Nothing in this role hard-counters you.", 13.5, P.Dim2));
                // a tip shared by 2+ rows is said once under the column instead of on every row
                var shared = list.Select(x => Logic.Notes(x.t).FirstOrDefault()).Where(t => t != null).GroupBy(t => t).Where(g => g.Count() >= 2).Select(g => g.Key).ToList();
                foreach (var x in list)
                {
                    var row = U.Cols(-54, 1);
                    row.Children.Add(U.At(U.Avatar(x.t, 44), 0));
                    var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
                    var nameRow = U.Row(U.H(x.t.Name, 18, P.Text));
                    if (x.known) { var badge = U.Slant(U.H("KNOWN COUNTER", 10.5, P.Black), P.B("#F2636F"), new Thickness(7, 1, 7, 1), -12); badge.Margin = new Thickness(10, 0, 0, 0); nameRow.Children.Add(badge); }
                    if (!double.IsNaN(x.t.Wr) && x.t.G >= MinWrGames)
                    {
                        var wt = U.T("   " + Pct(x.t.Wr) + " WR", 12.5, x.t.Wr >= 50 ? P.Green : P.Dim, FontWeights.SemiBold);
                        wt.ToolTip = x.t.Name + "'s win rate in all ranked games at " + RankLabel(statRank) + " (" + x.t.G.ToString("N0") + " games), not just against you.";
                        nameRow.Children.Add(wt);
                    }
                    info.Children.Add(nameRow);
                    var hitTxt = Logic.AbilityText(x.a, 3, x.t);
                    if (hitTxt != "") info.Children.Add(U.T("Stops you with: " + hitTxt, 13, P.Orange));
                    if (x.kit != null) { var kt = U.T((hitTxt != "" ? "Also: " : "") + Char.ToUpperInvariant(x.kit[0]) + x.kit.Substring(1), 13, hitTxt != "" ? P.Dim : P.Orange); kt.TextWrapping = TextWrapping.Wrap; info.Children.Add(kt); }
                    string tipT; if (me.Tips.TryGetValue(x.t.Id, out tipT)) { var tt2 = U.T("Their plan: " + tipT, 12, P.Dim); tt2.TextWrapping = TextWrapping.Wrap; info.Children.Add(tt2); }
                    else if (hitTxt == "" && x.known)
                        info.Children.Add(U.T("Known counter to " + me.Name + "", 13, P.Orange));
                    var tip = Logic.Notes(x.t).FirstOrDefault();
                    if (tip != null && !shared.Contains(tip)) info.Children.Add(U.T(tip, 12.5, P.Dim));
                    row.Children.Add(U.At(info, 1));
                    var rb = new Border { Child = row, Background = x.known ? P.B("#F2636F", 0.07) : Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 2) };
                    string tid = x.t.Id;
                    U.Click(rb, () => SelectHero(tid));
                    col.Children.Add(rb);
                }
                foreach (var t in shared)
                {
                    var st = U.T("Against most of these: " + t, 12, P.Dim); st.TextWrapping = TextWrapping.Wrap; st.Margin = new Thickness(0, 8, 0, 0); col.Children.Add(st);
                }
                rg.Children.Add(U.At(U.Card(col), ri++));
            }
            sp.Children.Add(R(rg));
            return U.Scroll(sp);
        }

        // ------------------------------------------------------------ COUNTER
        Panel pickerWrap; StackPanel counterResults;

        FrameworkElement CounterPage()
        {
            var sp = new StackPanel();
            var top = new StackPanel();
            var head = U.Wrap();
            head.Children.Add(U.Section("Counter pick"));
            // one mode (2026-12-12): starts with one enemy slot; every pick adds the next empty slot, up to 6, and the results grow with it
            counterOne = false;
            var modeRow = U.Row();
            var clear = U.Button("Clear", () => { enemies.Clear(); allies.Clear(); Show("counter"); });
            clear.Margin = new Thickness(12, 0, 0, 0);
            modeRow.Children.Add(clear);
            modeRow.Margin = new Thickness(24, 0, 0, 10);
            head.Children.Add(modeRow);
            top.Children.Add(head);

            var slots = U.Wrap();
            for (int i = 0; i < Math.Min(6, enemies.Count + 1); i++)
            {
                Hero e = i < enemies.Count ? Get(enemies[i]) : null;
                string id = e == null ? null : e.Id;
                slots.Children.Add(Slot(e, "ENEMY " + (i + 1), false, id == null ? (Action)(() => { pickAllies = false; pickerOpen = true; Show("counter"); }) : () => { enemies.Remove(id); Show("counter"); }));
            }
            top.Children.Add(slots);
            var ql = pickAllies ? null : CounterQuickLook(enemies.Select(Get).Where(x => x != null).ToList());
            if (ql != null) top.Children.Add(ql);
            MatchupSlots(top);
            var pickHint = U.T(pickAllies ? "Click the heroes on your team (optional). Click one again to take it out." : enemies.Count == 0 ? "Click the hero you want to beat. Keep clicking to add more of their team (up to 6): the picks below update as you go." : enemies.Count < 6 ? (pickerOpen ? "Click their next hero: the picks update for the whole team as you go. Click an enemy above to take it out; Done folds this list." : "Picks below. Click a hero in the strip to add the next enemy (one click each, the picks update for the whole team); click an enemy above or in the strip to take it out.") : "Their whole team is in. Click one to swap it out.", 13, P.Dim);
            pickHint.Margin = new Thickness(0, 10, 0, 8);
            top.Children.Add(pickHint);
            pickerWrap = new StackPanel();
            bool folded = !pickerOpen && (pickAllies ? allies.Count > 0 : true);   // 1.6.8 (user): the compact strip is the default, even before the first pick
            if (folded)
            {
                // one-click strip (user, 2026-12-12: "too clunky"): small avatars by role stay under the slots, so each further enemy is one click
                // and the picks below stay in view; the full list is still one click away (empty slot or SHOW BIG LIST)
                if (!pickAllies && enemies.Count < 6) top.Children.Add(QuickStrip());
                var again = U.Button(pickAllies ? "Edit my team ▼" : enemies.Count < 6 ? "Show big list ▼" : "Edit team ▼", () => { pickerOpen = true; Show("counter"); }, pickAllies || enemies.Count >= 6);
                again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(0, 6, 0, 0);
                top.Children.Add(again);
            }
            else
            {
                if (!pickAllies && enemies.Count > 0)
                {
                    var done = U.Button("Done ▲", () => { pickerOpen = false; Show("counter"); }, true);
                    done.HorizontalAlignment = HorizontalAlignment.Left; done.Margin = new Thickness(0, 0, 0, 8);
                    top.Children.Add(done);
                }
                top.Children.Add(pickerWrap); FillPicker();
            }
            sp.Children.Add(U.Card(top));
            counterResults = new StackPanel();
            sp.Children.Add(counterResults);
            FillCounterResults();
            { var lc = Safe("ledger enemies", () => LedgerCard("enemies")); if (lc != null) sp.Children.Add(lc); }   // 1.6.5 personal ledger
            return U.Scroll(sp);
        }

        FrameworkElement Slot(Hero h, string label, bool me, Action onClick)
        {
            double sz = narrow ? (me ? 104 : 88) : (me ? 130 : 112);
            var g = new Grid { Width = sz, Height = sz, Margin = new Thickness(narrow ? 3 : 5, 0, narrow ? 3 : 5, 0) };
            var img = h == null ? null : (U.Bmp(h.Card, 300) ?? U.Bmp(h.Avatar, 300));
            var bg = new Border
            {
                Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top } : P.Panel2,
                BorderBrush = h == null ? P.Line : (me ? (Brush)P.Hot : P.RoleB(h.Role)), BorderThickness = new Thickness(me ? 2 : 1),
                CornerRadius = new CornerRadius(10)
            };
            g.Children.Add(bg);
            if (h == null)
                g.Children.Add(new TextBlock { Text = "+", FontSize = 40, Foreground = P.Dim2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var strip = new Border
            {
                Tag = "slot:name", VerticalAlignment = VerticalAlignment.Bottom, Background = P.G(90, "#00000000", "#E6000000"), Padding = new Thickness(6, 14, 6, 4),
                CornerRadius = new CornerRadius(0, 0, 9, 9),
                // 1.6.0 polish (QC: the dim "ENEMY 1" sat on the name): the calm look drops it once a hero is in the slot
                Child = U.Col(U.Calm && !me && h != null ? new TextBlock { Height = 0 } : U.T(label, 9.5, me ? P.Yellow : P.Dim, FontWeights.Bold), U.H(h == null ? "EMPTY" : h.Name.ToUpperInvariant(), 13, h == null ? P.Dim2 : P.Text))
            };
            ((TextBlock)((StackPanel)strip.Child).Children[1]).TextTrimming = TextTrimming.CharacterEllipsis;
            ((TextBlock)((StackPanel)strip.Child).Children[1]).TextWrapping = TextWrapping.NoWrap;
            g.Children.Add(strip);
            if (onClick != null) U.Click(g, onClick);
            return g;
        }

        void FillPicker()
        {
            pickerWrap.Children.Clear();
            pickerWrap.Children.Add(RolePicker(h => pickAllies ? allies.Contains(h.Id) : enemies.Contains(h.Id), AddEnemy));
        }

        // Compact hero strip for Counter Pick: one row of small avatars per role; click adds (or takes out) an enemy without opening the big list.
        UIElement QuickStrip()
        {
            var col = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var w = U.Wrap(); w.Margin = new Thickness(0, 1, 0, 1);
                w.Children.Add(new Border { Width = 4, Height = 30, Background = P.RoleB(role), Margin = new Thickness(0, 2, 6, 2), ToolTip = role + "s" });
                foreach (var h in Filtered(true).Where(x => x.Is(role)))
                {
                    bool on = enemies.Contains(h.Id);
                    var av = U.Avatar(h, 30);
                    var b = new Border { Child = av, Margin = new Thickness(1, 2, 1, 2), Padding = new Thickness(1), CornerRadius = new CornerRadius(4),
                        BorderThickness = new Thickness(2), BorderBrush = on ? (Brush)P.Sel : Brushes.Transparent, Opacity = on ? 0.55 : 1,
                        ToolTip = (on ? "Take out " : "Add ") + h.Name + (on ? "" : " to their team") };
                    string id = h.Id;
                    U.Click(b, () =>
                    {
                        if (enemies.Contains(id)) enemies.Remove(id); else if (enemies.Count < 6) enemies.Add(id);
                        pickerOpen = false; Show("counter");
                    });
                    w.Children.Add(b);
                }
                col.Children.Add(w);
            }
            return col;
        }

        void AddEnemy(string id)
        {
            if (pickAllies) { AddAlly(id); return; }
            if (counterOne) { enemies = new List<string> { id }; pickerOpen = false; }
            else if (enemies.Contains(id)) enemies.Remove(id);
            else if (enemies.Count < 6) { enemies.Add(id); pickerOpen = false; }   // 1.6.8 (user): every pick folds to the compact strip, BEST SWAP in view; SHOW BIG LIST ▼ opens the grid
            Show("counter");
        }

        // HOW THEY PLAY on the hero page: goal, how to play, strong, weak (our own text, hero-text.json), then the natural
        // (kit) counters both ways from kit-counters.json.
        // the sub-role shown for a hero: a multi-role hero's is the one of the role being viewed
        string SubFor(Hero h)
        {
            string rv = HeroRoleView(h);
            var s = rv != "" ? KitExtraS("role_play", h.Name, rv, "sub") : "";
            return s != "" ? s : h.Sub;
        }
        // Vanguards: main tank (can protect the whole team) or off-tank (can't), from the sub-role label
        string TankType(Hero h)
        {
            string rv = HeroRoleView(h);
            if (!(rv == "Vanguard" || (rv == "" && h.Role == "Vanguard" && !h.Multi))) return "";
            var s = SubFor(h).ToLowerInvariant();
            return s.Contains("main tank") ? KitExtraS("tank_types", "main") : s.Contains("off-tank") ? KitExtraS("tank_types", "off") : "";
        }
        UIElement HowTheyPlay(Hero h)
        {
            if (h.Goal == "" && h.Play == "" && h.Weak == "" && h.Kit.Count == 0) return null;
            string rv = HeroRoleView(h);
            Func<string, string> rp = k => rv != "" ? KitExtraS("role_play", h.Name, rv, k) : "";
            string goal = rp("goal") != "" ? rp("goal") : h.Goal, play = rp("play") != "" ? rp("play") : h.Play;
            string extra = KitExtraS("play_notes", h.Name, "play"); if (extra != "") play = (play != "" ? play + " " : "") + extra;
            string dont = rp("dont") != "" ? rp("dont") : KitExtraS("play_notes", h.Name, "dont");
            var tips = rv != "" && KitExtra("role_play", h.Name, rv, "tips") != null ? J.Arr(KitExtra("role_play", h.Name, rv, "tips")).Select(x => Convert.ToString(x)).ToList() : h.Simple;
            var ups = rv != "" ? J.Arr(KitExtra("role_play", h.Name, rv, "upgrades")).Select(x => Convert.ToString(x)).ToList() : new List<string>();
            var c = new StackPanel();
            c.Children.Add(U.Section("How " + h.Name + " plays" + (rv != "" ? " as " + rv : "") + (SubFor(h) != "" ? "  ·  " + SubFor(h) : "")));
            Action<string, string, Brush> line = (label, text, col) =>
            {
                if (text == "") return;
                var row = U.Cols(-110, 1);
                var l = U.T(label, 11.5, col, FontWeights.Bold); l.Margin = new Thickness(0, 2, 0, 0); row.Children.Add(U.At(l, 0));
                var v = U.T(text, 13.5, P.Text); v.TextWrapping = TextWrapping.Wrap; row.Children.Add(U.At(v, 1));
                row.Margin = new Thickness(0, 3, 0, 3); c.Children.Add(row);
            };
            line("GOAL", goal, P.Yellow); line("HOW TO PLAY", play, P.Text); line("DON'T", dont, P.Red);
            line("TANK TYPE", TankType(h), P.RoleB("Vanguard"));
            line("STRONG", h.Strong, P.Green); line("WEAK", h.Weak, P.Orange);
            if (tips.Count > 0) { var tl = U.T("QUICK TIPS" + (rv != "" ? " AS " + rv.ToUpperInvariant() : ""), 11.5, P.Yellow, FontWeights.Bold); tl.Margin = new Thickness(0, 10, 0, 2); c.Children.Add(tl); foreach (var s in tips) c.Children.Add(Bullet(s)); }
            if (ups.Count > 0) { var ul = U.T("UPGRADES AS " + rv.ToUpperInvariant(), 11.5, P.HotV, FontWeights.Bold); ul.Margin = new Thickness(0, 10, 0, 2); ul.Tag = "dp:upgrades"; c.Children.Add(ul); foreach (var s in ups) c.Children.Add(Bullet(s)); }
            Action<string, IEnumerable<Hero>, Func<Hero, string>> pills = (label, list, why) =>
            {
                var l2 = list.Where(x => x != null).ToList(); if (l2.Count == 0) return;
                var lt = U.T(label, 11.5, P.Dim, FontWeights.Bold); lt.Margin = new Thickness(0, 10, 0, 4); c.Children.Add(lt);
                var w = U.Wrap();
                foreach (var x in l2) { var pl = HeroPill(x); pl.ToolTip = why(x); w.Children.Add(pl); }
                c.Children.Add(w);
            };
            pills("NATURALLY BEATEN BY", h.Kit.Keys.Select(Get), x => Logic.Kit(x, h));
            pills("NATURALLY GOOD INTO", heroes.Where(e => e.Id != h.Id && Logic.Kit(h, e) != null), e => Logic.Kit(h, e));
            var src = U.T((rv != "" ? "Goal, how to play, don't, tips and upgrades for " + rv + ": Timestream, from " + h.Name + "'s own " + rv + " kit." : "Timestream's own guide, checked against the hero's current abilities."), 11, P.Dim2); src.TextWrapping = TextWrapping.Wrap; src.Margin = new Thickness(0, 8, 0, 0); c.Children.Add(src);
            return U.Card(c);
        }

        // Heroes in three role columns (stacked when narrow), big enough to hit fast.
        UIElement RolePicker(Func<Hero, bool> isOn, Action<string> pick)
        {
            var all = Filtered(true);
            var cols = U.Cols(1, 1, 1); int ci = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var sec = new StackPanel { Margin = new Thickness(0, 4, 12, 4) };
                var hdr = U.Row(new Border { Width = 4, Height = 18, Background = P.RoleB(role), Margin = new Thickness(0, 0, 8, 0) }, U.H(role.ToUpperInvariant() + "S", 16, P.RoleB(role)));
                hdr.Margin = new Thickness(2, 0, 0, 6);
                sec.Children.Add(hdr);
                var w = U.Wrap();
                foreach (var h in all.Where(x => x.Is(role)))
                {
                    bool on = isOn(h);
                    var av = U.Avatar(h, 56); av.HorizontalAlignment = HorizontalAlignment.Center;
                    var name = U.T(h.Name, 12, on ? P.Text : P.B("#C9CCDA"), FontWeights.SemiBold);
                    name.TextAlignment = TextAlignment.Center; name.Width = 86; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
                    name.Margin = new Thickness(0, 4, 0, 0);
                    var b = new Border
                    {
                        Child = U.Col(av, name), Padding = new Thickness(2, 6, 2, 5), Margin = new Thickness(2), CornerRadius = new CornerRadius(10), Width = 92,
                        Background = on ? P.B("#F2636F", 0.22) : P.B("#FFFFFF", 0.03), BorderBrush = on ? P.B("#F2636F") : Brushes.Transparent, BorderThickness = new Thickness(1.5),
                        ToolTip = h.Name
                    };
                    string id = h.Id;
                    U.Click(b, () => pick(id));
                    w.Children.Add(b);
                }
                if (w.Children.Count == 0) w.Children.Add(U.T("no match", 12, P.Dim2));
                sec.Children.Add(w);
                cols.Children.Add(U.At(sec, ci++));
            }
            return R(cols);
        }

        // One clean row per suggested hero: who, why, and how many enemies they answer.
        Border PickRow(Hero c, int hits, List<Hero> en)
        {
            bool inPool = pool.Contains(c.Id);
            var row = U.Cols(-46, 1, -78);
            row.Children.Add(U.At(U.Avatar(c, 38), 0));
            var mid = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var nm = U.Row(U.H(c.Name, 17, P.Text));
            if (inPool) { var bd = U.Slant(U.H("YOUR POOL", 10.5, P.Black), P.Hot, new Thickness(7, 1, 7, 1), -12); bd.Margin = new Thickness(10, 0, 0, 0); nm.Children.Add(bd); }
            // 1.6.0 (roadmap 6): the team-up this hero makes with your typed-in team, with its win rate (the reserved badge slot)
            var tuB = BestTeamUpWith(c, allies.Select(Get).Where(x => x != null).ToList());
            double wrB = tuB == null ? double.NaN : TuWr(tuB.Name);
            if (tuB != null && (double.IsNaN(wrB) || wrB >= 48))   // a team-up that loses more than it wins gets no badge
            {
                bool strong = wrB >= 52;   // green only for team-ups that clearly win; the rest are plain
                var chip = U.Chip("TEAM-UP" + (double.IsNaN(wrB) ? "" : " · " + Math.Round(wrB) + "% win"), strong ? (Brush)P.Green : P.Dim, strong ? P.B("#4CCB92", 0.10) : P.B("#181B20", 0.6), strong ? P.B("#4CCB92", 0.45) : P.B("#9A9EA8", 0.35), 10.5);
                chip.Tag = "counter:teamup"; chip.Margin = new Thickness(8, 0, 0, 0); chip.VerticalAlignment = VerticalAlignment.Center;
                var other = tuB.For == c.Name ? tuB.With : tuB.For;
                chip.ToolTip = tuB.Name + " with " + other + (double.IsNaN(wrB) ? ": no win rate yet." : ": teams with it win " + wrB.ToString("0.#", CultureInfo.InvariantCulture) + "% (this season, Competitive, all ranks; not " + c.Name + "'s own win rate).") + " " + TuSource();
                nm.Children.Add(chip);
            }
            var lhc = LocalHistChip(c); if (lhc != null) nm.Children.Add(lhc);   // v1.7: your games on this hero (nothing on a fresh install)
            mid.Children.Add(nm);
            var ans1 = en.Count == 1 ? Logic.Answers(c, en[0]) : new Dictionary<string, List<string>>();
            string kit1 = en.Count == 1 ? Logic.Kit(c, en[0]) : null;
            string why = en.Count == 1 ? Logic.AbilityText(ans1, 2, c) : "";
            if (why == "" && kit1 != null) why = Char.ToUpperInvariant(kit1[0]) + kit1.Substring(1);
            if (why == "" && ans1.Count > 0) why = "Shields / barriers soak their damage";
            if (why == "" && en.Count == 1) why = double.IsNaN(c.Wr) ? "Solid pick this season" : "No hard answer · " + Pct(c.Wr) + " win rate at " + RankLabel(statRank);
            if (en.Count > 1) why = double.IsNaN(c.Wr) ? "" : Pct(c.Wr) + " win rate at " + RankLabel(statRank);
            var wt = U.T(why, 12.5, en.Count == 1 ? P.Orange : P.Dim); wt.TextTrimming = TextTrimming.CharacterEllipsis;
            // every reason in full on hover: CC answers and natural (kit) counters, per enemy
            var tips = new List<string>();
            foreach (var e in en)
            {
                string cc = Logic.AbilityText(Logic.Answers(c, e), 3, c), k = Logic.Kit(c, e);
                var parts = new[] { cc, k }.Where(s => !string.IsNullOrEmpty(s)).ToList();
                if (parts.Count > 0) tips.Add((en.Count > 1 ? "vs " + e.Name + ": " : "") + string.Join(" · ", parts));
            }
            if (tips.Count > 0) wt.ToolTip = string.Join("\n", tips);
            mid.Children.Add(wt);
            row.Children.Add(U.At(mid, 1));
            bool good = hits * 2 >= en.Count && hits > 0; bool some = en.Count == 1 && hits == 0 && ans1.Count > 0;
            var score = new Border
            {
                CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 3, 6, 3), VerticalAlignment = VerticalAlignment.Center,
                Background = good ? P.B("#4CCB92", 0.14) : some ? P.B("#E9BE62", 0.12) : P.B("#F2636F", 0.12),
                Child = U.Col(U.H(en.Count == 1 ? (hits > 0 ? "YES" : some ? "SOME" : "—") : hits + " / " + en.Count, 17, good ? P.Green : some ? P.Yellow : P.Red), U.T(en.Count == 1 ? (Logic.AbilityText(ans1, 1, c) == "" && kit1 != null ? "natural counter" : "hard counter") : "answered", 10, P.Dim)),
                ToolTip = en.Count == 1 ? "Yes: has CC that stops them, or a kit that naturally beats theirs. Some: only soaks their damage. A dash: no direct answer, so it is ranked by win rate." : "How many of the enemy heroes this pick has a direct answer to (CC that stops them, or a kit that naturally beats theirs)"
            };
            ((FrameworkElement)((StackPanel)score.Child).Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
            ((FrameworkElement)((StackPanel)score.Child).Children[1]).HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(U.At(score, 2));
            var b = new Border { Child = row, Background = inPool ? P.B("#E9BE62", 0.08) : P.B("#181B20", 0.6), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 3, 0, 3) };
            string id = c.Id;
            U.Click(b, () => SelectHero(id));
            return b;
        }

        // Counter Pick sections that fold (1.3.12): click the title row to hide or show the body; remembered while the app is open.
        readonly HashSet<string> cpFolded = new HashSet<string>();
        FrameworkElement cpNatural, cpBest, cpEnemies;
        Border FoldCard(string key, string title, Brush accent, UIElement body)
        {
            var c = new StackPanel();
            var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var arrow = U.H(cpFolded.Contains(key) ? "Show ▼" : "Hide ▲", 12.5, P.Dim); DockPanel.SetDock(arrow, Dock.Right); arrow.VerticalAlignment = VerticalAlignment.Top; arrow.Margin = new Thickness(10, 2, 0, 0);
            head.Children.Add(arrow); head.Children.Add(U.Section(title, accent));
            c.Children.Add(head);
            var wrap = new Border { Child = body, Visibility = cpFolded.Contains(key) ? Visibility.Collapsed : Visibility.Visible };
            c.Children.Add(wrap);
            head.ToolTip = "Click to hide or show this section";
            head.MouseLeftButtonUp += (s, e) =>
            {
                bool hide = wrap.Visibility == Visibility.Visible;
                wrap.Visibility = hide ? Visibility.Collapsed : Visibility.Visible; arrow.Text = hide ? "Show ▼" : "Hide ▲";
                if (hide) cpFolded.Add(key); else cpFolded.Remove(key);
                e.Handled = true;
            };
            head.MouseEnter += (s, e) => arrow.Foreground = P.Text; head.MouseLeave += (s, e) => arrow.Foreground = P.Dim;
            return U.Card(c);
        }

        // NATURAL COUNTERS (user, 2026-12-12): per enemy, the heroes whose kit beats theirs (kit-counters.json), grouped by the reason
        // ("The Thing has no shield: hitscan always lands" -> Punisher, Hood, Phoenix...), best win rate first, with each hitscan /
        // lock-on hero's damage per second, and your pool marked and summed up. Win rate = each hero's own at your rank: nobody
        // publishes hero-vs-hero win rates, so this says so instead of making one up.
        // hover text: each enemy's counter rating for this hero, and where it comes from
        string RatingTip(Hero c, IEnumerable<Hero> en)
        {
            var rows = en.Select(e => new { e, r = Logic.Rating(c, e) }).ToList();
            if (rows.All(x => double.IsNaN(x.r))) return "Open " + c.Name;
            return c.Name + ", counter rating:\n" + string.Join("\n", rows.Select(x => "  vs " + x.e.Name + ": " + (double.IsNaN(x.r) ? "no rating" : Logic.Signed1(x.r) + " (" + x.e.VsN[c.Id].ToString("N0", CultureInfo.InvariantCulture) + " players)")))
                + "\nFrom counterwatch.gg: duels and teamfights in community matches, each hero's general strength taken out. Positive = wins the matchup. Not a win rate.";
        }
        UIElement NaturalCountersCard(List<Hero> en)
        {
            var any = en.Where(e => e.Kit.Count > 0).ToList();
            if (any.Count == 0) return null;
            var c = new StackPanel();
            var note = U.T("Heroes whose kit beats theirs, your pool first, then the strongest counter first. The +/− number is counterwatch.gg's counter rating from duels and teamfights in community matches (positive = wins the matchup; not a win rate). DPS = main gun damage per second, body shots.", 12, P.Dim);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 0, 0, 6); c.Children.Add(note);
            var grid = new UniformGrid { Columns = narrow ? 1 : Math.Min(any.Count, 2) };
            foreach (var e in any)
            {
                var s = new StackPanel { Margin = new Thickness(0, 6, 16, 8) };
                s.Children.Add(U.Row(U.Avatar(e, 34), U.H("  " + e.Name.ToUpperInvariant(), 17, P.Text), U.T("   " + e.RoleLabel, 11.5, P.Dim)));
                var all = e.Kit.Select(kv => new { h = Get(kv.Key), w = kv.Value }).Where(x => x.h != null).ToList();
                var contra = all.Where(x => Logic.Rating(x.h, e) <= -3 && !Logic.IsTop(x.h, e)).ToList();   // the duel data says they lose this matchup (a top counter the user named stays)
                var groups = all.Except(contra).GroupBy(x => x.w).OrderByDescending(g => g.Any(x => Logic.IsTop(x.h, e))).ThenByDescending(g => g.Count()).ToList();
                foreach (var g in groups)
                {
                    var why = U.T(g.Key, 13, P.Green, FontWeights.SemiBold); why.TextWrapping = TextWrapping.Wrap; why.Margin = new Thickness(2, 8, 0, 4);
                    s.Children.Add(why);
                    var wrap = U.Wrap();
                    foreach (var x in g.OrderByDescending(x => Logic.IsTop(x.h, e)).ThenByDescending(x => pool.Contains(x.h.Id) ? 1 : 0).ThenByDescending(x => { double r = Logic.Rating(x.h, e); return double.IsNaN(r) ? -99 : r; }).ThenByDescending(x => double.IsNaN(x.h.Wr) ? 0 : x.h.Wr))
                    {
                        bool mine = pool.Contains(x.h.Id); double rt = Logic.Rating(x.h, e);
                        var chip = U.Row(U.Avatar(x.h, 26), U.T("  " + x.h.Name, 13, mine ? P.Yellow : P.Text, FontWeights.SemiBold));
                        if (!double.IsNaN(rt)) chip.Children.Add(U.T("  " + Logic.Signed1(rt), 12, rt >= 3 ? P.Green : rt < 0 ? P.Red : P.Dim, FontWeights.SemiBold));
                        else if (!double.IsNaN(x.h.Wr)) chip.Children.Add(U.T("  " + Pct(x.h.Wr), 12, x.h.Wr >= 52 ? P.Green : x.h.Wr < 48 ? P.Red : P.Dim));
                        if (x.h.Dps > 0) chip.Children.Add(U.T("  " + x.h.Dps.ToString("0", CultureInfo.InvariantCulture) + " DPS", 12, P.Orange));
                        var cb = new Border { Child = chip, Background = mine ? P.B("#E9BE62", 0.14) : P.Panel2, BorderBrush = mine ? P.B("#E9BE62", 0.6) : P.Line, BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(14), Padding = new Thickness(3, 2, 10, 2), Margin = new Thickness(0, 0, 6, 6) };
                        string id = x.h.Id; U.Click(cb, () => SelectHero(id));
                        cb.ToolTip = x.h.Name + (mine ? " (your pool)" : "") + "\n" + x.w + "\n" + RatingTip(x.h, new List<Hero> { e }) + (double.IsNaN(x.h.Wr) ? "" : "\nWin rate " + Pct(x.h.Wr)) + (x.h.Dps > 0 ? "\n" + x.h.Dps.ToString("0", CultureInfo.InvariantCulture) + " damage per second with the main gun" : "");
                        wrap.Children.Add(cb);
                    }
                    s.Children.Add(wrap);
                }
                if (contra.Count > 0)
                {
                    var cn = U.T("Left out: " + string.Join(", ", contra.Select(x => x.h.Name + " " + Logic.Signed1(Logic.Rating(x.h, e)))) + ". Their kit looks right, but the duel and teamfight data says they lose to " + e.Name + ".", 11.5, P.Dim2);
                    cn.TextWrapping = TextWrapping.Wrap; cn.Margin = new Thickness(2, 2, 0, 2); s.Children.Add(cn);
                }
                var mineAll = e.Kit.Keys.Where(k => pool.Contains(k) && !contra.Any(x => x.h.Id == k)).Select(Get).Where(h => h != null).ToList();
                var yp = U.T(mineAll.Count > 0 ? "YOUR POOL: " + string.Join(", ", mineAll.Select(h => h.Name)) : pool.Count > 0 ? "Nobody in your pool counters them by kit: see Best picks below." : "", 12.5, mineAll.Count > 0 ? P.Yellow : P.Dim, FontWeights.SemiBold);
                yp.TextWrapping = TextWrapping.Wrap; yp.Margin = new Thickness(2, 4, 0, 0);
                if (yp.Text != "") s.Children.Add(yp);
                grid.Children.Add(s);
            }
            c.Children.Add(grid);
            var card = FoldCard("natural", "Natural counters", P.G(90, "#4CCB92", "#2BB3FF"), c);
            cpNatural = card;
            return card;
        }

        // QUICK LOOK under the enemy slots: the answer at a glance (top picks, your best pool hero, the one thing to watch),
        // with jump links down to the full breakdown and the call outs.
        FrameworkElement cpCalls;
        UIElement CounterQuickLook(List<Hero> en)
        {
            if (en.Count == 0) return null;
            var ranked = heroes.Select(c => { int h; double sc = Logic.Score(c, en, out h); return new { c, sc, h }; }).OrderByDescending(x => x.sc).ToList();
            var box = new StackPanel();
            var head = U.Row(U.H("QUICK LOOK", 15, P.Yellow), U.T("   vs " + string.Join(", ", en.Select(e => e.Name)), 12.5, P.Dim));
            box.Children.Add(head);
            var picks = U.Wrap(); picks.Margin = new Thickness(0, 6, 0, 0);
            var pl = U.T("PLAY", 11.5, P.Dim, FontWeights.Bold); pl.Width = 64; pl.VerticalAlignment = VerticalAlignment.Center; picks.Children.Add(pl);
            foreach (var x in ranked.Take(3))
            {
                double rs = Logic.RatingSum(x.c, en);
                var chip = U.Row(U.Avatar(x.c, 28), U.T("  " + x.c.Name, 14, P.Text, FontWeights.SemiBold),
                    U.T(!double.IsNaN(rs) ? "  " + Logic.Signed1(rs) + (en.Count > 1 ? " · counters " + x.h + "/" + en.Count : "") : x.h > 0 ? "  answers " + x.h + "/" + en.Count : (double.IsNaN(x.c.Wr) ? "" : "  " + Pct(x.c.Wr) + " WR"), 12, (!double.IsNaN(rs) ? rs > 0 : x.h > 0) ? P.Green : P.Dim));
                var cb = new Border { Child = chip, Background = P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                string id = x.c.Id; U.Click(cb, () => SelectHero(id)); cb.ToolTip = RatingTip(x.c, en); picks.Children.Add(cb);
            }
            var bp = ranked.FirstOrDefault(x => pool.Contains(x.c.Id));
            if (bp != null && !ranked.Take(3).Any(x => x.c.Id == bp.c.Id))
            {
                var yl = U.T("  ·  your pool: ", 12.5, P.Dim); yl.VerticalAlignment = VerticalAlignment.Center; picks.Children.Add(yl);
                var chip = U.Row(U.Avatar(bp.c, 28), U.T("  " + bp.c.Name, 14, P.Yellow, FontWeights.SemiBold));
                var cb = new Border { Child = chip, Background = P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                string id = bp.c.Id; U.Click(cb, () => SelectHero(id)); picks.Children.Add(cb);
            }
            box.Children.Add(picks);
            // NATURAL: the kit counters at a glance (user, 2026-12-12: "quick look does not have the natural counter on it"),
            // the ones that beat the most enemies first, your pool before others, then win rate
            // a kit reason the duel data contradicts (rating -3 or worse) is left out; then most enemies beaten, highest rating
            Func<Hero, Hero, bool> kitOk = (c, e) => Logic.Kit(c, e) != null && (Logic.IsTop(c, e) || !(Logic.Rating(c, e) <= -3));
            var nat = heroes.Select(c => new { c, n = en.Count(e => kitOk(c, e)), r = Logic.RatingSum(c, en.Where(e => kitOk(c, e))) }).Where(x => x.n > 0)
                .OrderByDescending(x => x.n).ThenByDescending(x => en.Count(e => Logic.IsTop(x.c, e))).ThenByDescending(x => double.IsNaN(x.r) ? -99 : x.r).ThenByDescending(x => pool.Contains(x.c.Id)).ThenByDescending(x => double.IsNaN(x.c.Wr) ? 0 : x.c.Wr).Take(4).ToList();
            if (nat.Count > 0)
            {
                var nw = U.Wrap(); nw.Margin = new Thickness(0, 4, 0, 0);
                var nl = U.T("NATURAL", 11.5, P.Dim, FontWeights.Bold); nl.Width = 64; nl.VerticalAlignment = VerticalAlignment.Center; nw.Children.Add(nl);
                foreach (var x in nat)
                {
                    bool mine = pool.Contains(x.c.Id);
                    string why = en.Where(e => kitOk(x.c, e)).Select(e => Logic.Kit(x.c, e)).First();
                    var chip = U.Row(U.Avatar(x.c, 28), U.T("  " + x.c.Name, 14, mine ? P.Yellow : P.Text, FontWeights.SemiBold),
                        U.T(en.Count > 1 ? "  beats " + x.n + "/" + en.Count : !double.IsNaN(x.r) ? "  " + Logic.Signed1(x.r) : (x.c.Dps > 0 ? "  " + x.c.Dps.ToString("0", CultureInfo.InvariantCulture) + " DPS" : ""), 12, P.Green));
                    var cb = new Border { Child = chip, Background = mine ? P.B("#E9BE62", 0.14) : P.Panel2, CornerRadius = new CornerRadius(15), Padding = new Thickness(3, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                    string id = x.c.Id; U.Click(cb, () => SelectHero(id)); cb.ToolTip = x.c.Name + (mine ? " (your pool)" : "") + ": " + why + "\n" + RatingTip(x.c, en); nw.Children.Add(cb);
                }
                box.Children.Add(nw);
            }
            // the one thing to watch: dive, anti-heal, or an ult you can interrupt
            string watch = null;
            int dive = en.Count(e => (e.Tags.Contains("dash") || e.Tags.Contains("flight")) && e.Role != "Strategist");
            var ints = en.Where(e => e.UltStop.Count > 0).ToList();
            if (en.Count >= 3 && dive >= 3) watch = "Dive comp: stay with your tank and supports, save CC for their engage.";
            else if (en.Any(e => e.Tags.Contains("anti-heal"))) watch = en.First(e => e.Tags.Contains("anti-heal")).Name + " brings anti-heal: fight in short bursts, use cover.";
            else if (ints.Count > 0) { var st = ints[0].UltStop; watch = "Save a " + (st.Count == 1 ? st[0] : string.Join(", ", st.Take(st.Count - 1)) + " or " + st.Last()) + " for " + ints[0].Name + "'s ult: it stops it."; }
            if (watch != null)
            {
                var wr = U.Row(U.T("WATCH", 11.5, P.Dim, FontWeights.Bold), U.T(watch, 13.5, P.Orange, FontWeights.SemiBold));
                U.Kid<TextBlock>(wr, 0, k => k.Width = 64); U.Kid<TextBlock>(wr, 1, k => k.TextWrapping = TextWrapping.Wrap); wr.Margin = new Thickness(0, 4, 0, 0); box.Children.Add(wr);
            }
            var jumps = U.Row(); jumps.Margin = new Thickness(0, 8, 0, 0);
            Action<string, Func<FrameworkElement>> jump = (label, target) =>
            {
                var b = U.Button(label, () => { var t = target(); if (t != null) t.BringIntoView(new Rect(0, 0, 1, Math.Max(1, t.ActualHeight))); });
                b.Margin = new Thickness(0, 0, 8, 0); jumps.Children.Add(b);
            };
            jump("Natural counters ↓", () => cpNatural);
            jump("Best picks ↓", () => cpBest);
            jump("Call outs ↓", () => cpCalls);
            jump("Enemy cards ↓", () => cpEnemies);
            box.Children.Add(jumps);
            return new Border { Child = box, Margin = new Thickness(0, 12, 0, 4), Padding = new Thickness(14, 10, 14, 12), CornerRadius = new CornerRadius(10),
                Background = P.B("#F1D08A", 0.06), BorderBrush = P.B("#F1D08A", 0.35), BorderThickness = new Thickness(1) };
        }

        void FillCounterResults()
        {
            counterResults.Children.Clear();
            cpNatural = cpBest = cpCalls = cpEnemies = null;   // jump targets of this render only
            var en = enemies.Select(Get).Where(x => x != null).ToList();
            AddMyTeamCard(counterResults, en);
            if (en.Count == 0 && allies.Count > 0)
            {
                var t = U.T("Add the enemy team too (the Enemy team button above) to see who counters them.", 13, P.Dim); t.Margin = new Thickness(4, 4, 0, 0);
                counterResults.Children.Add(t);
                return;
            }
            if (en.Count == 0)
            {
                var t = U.Col(U.H("WHAT ARE THEY PLAYING?", 26, P.HotV), U.T("Click the heroes they're playing above. You get what to swap to, your pool first, grouped by role, then a card per enemy with what stops them and when to use it.", 14, P.Dim));
                counterResults.Children.Add(U.Card(t));
                return;
            }
            // 1.6.6: BEST SWAP by role: yours first (pool / ledger STRONG), then the best others, with counter rating, enemies beaten, rank win rate
            counterResults.Children.Add(BestSwapByRole(en));
            { var nc = NaturalCountersCard(en); if (nc != null) counterResults.Children.Add(nc); }
            var top = U.Cols(2, 1);
            // best answers
            var best = new StackPanel();
            best.Children.Add(U.Section(en.Count == 1 ? "Best picks into " + en[0].Name : "Swap to"));
            var rg = U.Cols(1, 1, 1);
            int col = 0;
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var rs = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                rs.Children.Add(U.H(role.ToUpperInvariant(), 14, P.RoleB(role)));
                var myTeam = allies.Select(Get).Where(x => x != null).ToList();
                var list = heroes.Where(c => c.Is(role)).Select(c => { int hits; double s = Logic.Score(c, en, out hits); if (pool.Contains(c.Id)) s += 0.75; var tu = BestTeamUpWith(c, myTeam); if (tu != null) s += 0.5 * TuB(tu.Name); return new { c, s, hits }; }).OrderByDescending(x => en.Count == 1 && x.hits > 0).ThenByDescending(x => en.Count(e => Logic.IsTop(x.c, e))).ThenByDescending(x => x.s).Take(5).ToList();
                foreach (var x in list) rs.Children.Add(PickRow(x.c, x.hits, en));
                rg.Children.Add(U.At(rs, col++));
            }
            best.Children.Add(R(rg));
            var bestCard = U.Card(best); cpBest = bestCard;
            top.Children.Add(U.At(bestCard, 0));
            // pool + shape
            var side = new StackPanel();
            side.Children.Add(U.Section("How your pool does"));
            foreach (var id in pool)
            {
                var c = Get(id); if (c == null) continue;
                int hits; Logic.Score(c, en, out hits);
                side.Children.Add(PickRow(c, hits, en));
            }
            if (pool.Count == 0) { var ph = U.T(J.S(cfg, "player_id") == "" ? "Add your UID with the player icon at the top and your best heroes show up here." : "No pool yet: play a few games, then press Update at the top.", 12.5, P.Dim); ph.TextWrapping = TextWrapping.Wrap; side.Children.Add(ph); }
            var shape = U.Section("Team shape"); ((FrameworkElement)shape).Margin = new Thickness(0, 12, 0, 8);
            side.Children.Add(shape);
            var rc = Logic.RoleCounts(en);
            side.Children.Add(U.T(rc[0] + " tank  ·  " + rc[1] + " DPS  ·  " + rc[2] + " support" + (rc[3] > 0 ? "  ·  " + rc[3] + " flex" : ""), 15, P.Text, FontWeights.SemiBold));
            int dive = en.Count(e => (e.Tags.Contains("dash") || e.Tags.Contains("flight")) && e.Role != "Strategist");
            if (dive >= 3) side.Children.Add(Bullet("Dive comp: stay close to your tank and supports and save CC for their engage."));
            if (en.Any(e => e.Tags.Contains("anti-heal"))) side.Children.Add(Bullet("They bring anti-heal: fight in short bursts and use cover."));
            var ints = en.Where(e => { var u = Logic.UltCc(e); return u.StartsWith("CC works") || u.StartsWith("stun or hook") || (e.UltStop.Count > 0 && !u.StartsWith("CC won't") && !u.StartsWith("they can't be hit")); }).ToList();
            if (ints.Count > 0) side.Children.Add(Bullet("Ults you can interrupt: " + string.Join(", ", ints.Select(e => e.Name))));
            top.Children.Add(U.At(U.Card(side), 1));
            counterResults.Children.Add(R(top));
            var calls = new StackPanel();
            calls.Children.Add(U.T("Say it short, hero name first, the moment it happens. Ping the target as you call it.", 12.5, P.Dim));
            var cg = new UniformGrid { Columns = narrow ? 1 : Math.Min(3, en.Count) };
            foreach (var e in en)
            {
                var cs = new StackPanel { Margin = new Thickness(0, 8, 14, 4) };
                cs.Children.Add(U.Row(U.Avatar(e, 28), U.H("  " + e.Name.ToUpperInvariant(), 15, P.Text)));
                foreach (var line in Logic.Callouts(e))
                {
                    var say = U.T("\u201C" + line[0] + "\u201D", 14, P.B("#F1D08A"), FontWeights.SemiBold); say.Margin = new Thickness(4, 6, 0, 0);
                    var why = U.T(line[1], 12, P.Dim); why.Margin = new Thickness(14, 0, 0, 0); why.TextWrapping = TextWrapping.Wrap;
                    cs.Children.Add(say); cs.Children.Add(why);
                }
                var ehero = e; var sug = U.Button("+ Suggest a call-out", () => ShowSubmitCallout(ehero)); sug.Tag = "callouts:submit";
                sug.ToolTip = "Send a call-out for " + e.Name + ", new or a fix: we check it against the kit before it goes in."; sug.Margin = new Thickness(0, 8, 0, 0); sug.HorizontalAlignment = HorizontalAlignment.Left;
                cs.Children.Add(sug);
                cg.Children.Add(cs);
            }
            calls.Children.Add(cg);
            var callCard = FoldCard("calls", "Call outs", P.G(90, "#F1D08A", "#F0934E"), calls);
            cpCalls = callCard;
            counterResults.Children.Add(callCard);

            // enemy cards
            var grid = new UniformGrid { Columns = Math.Min(en.Count, narrow ? 2 : 3) };
            foreach (var e in en)
            {
                var s = new StackPanel();
                var head = U.Row(U.Avatar(e, 48), U.Col(U.H(e.Name.ToUpperInvariant(), 22, P.Text), U.T(e.RoleLabel + (e.Hp != "" ? "  ·  " + e.Hp : ""), 11.5, P.Dim)));
                U.Kid<FrameworkElement>(head, 1, k => k.Margin = new Thickness(12, 0, 0, 0));
                head.Margin = new Thickness(0, 0, 0, 10);
                s.Children.Add(head);
                var answers = pool.Select(Get).Where(ph => ph != null).Select(ph => new { c = ph, a = Logic.Answers(ph, e), k = Logic.Kit(ph, e) }).Where(x => x.a.Count > 0 || x.k != null).ToList();
                Border verdict;
                if (answers.Count > 0)
                    verdict = new Border { Background = P.B("#4CCB92", 0.12), BorderBrush = P.B("#4CCB92", 0.5), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Child = U.Col(U.T("YOUR POOL ANSWERS WITH", 10.5, P.Green, FontWeights.Bold), U.Col(answers.Select(x => { var tb = U.T(x.c.Name + ": " + string.Join("; ", x.a.Select(kv => string.Join(", ", kv.Value.Take(2).Select(n => Logic.Plain(x.c, n))) + " (" + Logic.W(kv.Key).ToLowerInvariant() + ")").Concat(x.k != null ? new[] { x.k } : new string[0])), 13, P.Text); tb.TextWrapping = TextWrapping.Wrap; return (UIElement)tb; }).ToArray())) };
                else
                    verdict = new Border { Background = P.B("#F2636F", 0.12), BorderBrush = P.B("#F2636F", 0.5), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8), Child = U.T("Nobody in your pool hard-answers them. Check Swap to above, or leave them to your team.", 13, P.Text) };
                s.Children.Add(verdict);
                if (e.Weak != "") { var wk = U.T("WEAK  " + e.Weak, 12.5, P.Text); wk.TextWrapping = TextWrapping.Wrap; wk.Margin = new Thickness(0, 0, 0, 8); wk.ToolTip = "Timestream's own guide to " + e.Name; s.Children.Add(wk); }
                if (e.Stopped.Count > 0) s.Children.Add(LabeledChips("WHAT STOPS THEM", e.Stopped, true));
                if (e.Unreliable.Count > 0) s.Children.Add(LabeledChips("ONLY SOMETIMES", e.Unreliable, false));
                s.Children.Add(CcBlock(e, true));
                var keys = J.A(e.Raw, "keys");
                if (keys.Length > 0)
                {
                    var tl = U.T("TRACK", 11.5, P.Dim, FontWeights.Bold); tl.Margin = new Thickness(0, 8, 0, 2);
                    s.Children.Add(tl);
                    foreach (var k in keys) { var kr = U.Row(U.Key(J.S(k, "k")), U.T(J.S(k, "n"), 13, P.Text), U.T("  " + J.S(k, "cd"), 12, P.Orange)); kr.Margin = new Thickness(0, 2, 0, 2); s.Children.Add(kr); }
                }
                var ult = J.G(e.Raw, "ult");
                if (J.S(ult, "n") != "")
                {
                    var ul = U.Row(U.T("ULT  ", 11.5, P.Dim, FontWeights.Bold), U.T(J.S(ult, "n"), 13.5, P.Yellow, FontWeights.SemiBold));
                    ul.Margin = new Thickness(0, 8, 0, 2);
                    s.Children.Add(ul);
                    var uf = U.T(string.Join(" · ", J.SL(ult, "f").Take(3)), 12, P.Dim); s.Children.Add(uf);
                    var uc = U.T(Logic.UltCc(e), 12.5, P.Yellow); uc.TextWrapping = TextWrapping.Wrap; s.Children.Add(uc);
                }
                foreach (var n in Logic.Notes(e)) s.Children.Add(Bullet(n));
                var c = U.Card(s, 16);
                c.BorderBrush = P.RoleB(e.Role); c.BorderThickness = new Thickness(0, 3, 0, 0);
                grid.Children.Add(c);
            }
            var enemyCard = FoldCard("enemies", "Enemy cards", P.G(90, "#F2636F", "#9C86F2"), grid);
            enemyCard.Background = Brushes.Transparent; enemyCard.BorderThickness = new Thickness(0); enemyCard.Padding = new Thickness(0, 8, 0, 0);
            cpEnemies = enemyCard;
            counterResults.Children.Add(enemyCard);
        }
    }
}
