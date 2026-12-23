// Timestream - Ranked Impact (1.6.0, user: "i want this impact menu for specifically ranked, and anything that can be highlighted
// shows something or clicks into something").
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// RivalsVision's replay analysis of YOUR ranked games (build.py player.rvRanked, from the copy your browser passes on): the
// rating against players of your rank and job, the 7 areas of play, fights, ultimates, how you died and your moments.
// Every area, cause and moment explains itself on hover; clicking an area or cause opens its details under the grid; a moment
// or an example game opens that match on RivalsVision. Shown on STATS when RANKED is picked.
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
        // what each area means (RivalsVision rates it; these are Timestream's plain words) and one habit to try
        static readonly Dictionary<string, string[]> RvAreaText = new Dictionary<string, string[]> {
            { "aim", new[] { "How well your shots land: where your crosshair is when an enemy shows up, how fast your damage starts and how much of your fire hits.", "Keep your crosshair at head height on the corner an enemy will come from." } },
            { "priority", new[] { "Whether your damage goes on the targets that decide fights (low, isolated or key enemies such as healers) rather than on tanks and shields.", "Before you shoot, pick the lowest or most important enemy you can reach, not the closest." } },
            { "impact", new[] { "How much you add to team fights: damage, kills and assists in the fights themselves, and how the fights you're in go.", "Arrive with your team and commit when they commit." } },
            { "ultimates", new[] { "Whether your ultimates swing fights: kills and won fights after them, against ults that hit nobody or that you die holding.", "Use your ult to win an even fight, not to clean up one that's already won." } },
            { "utility", new[] { "What your abilities do besides damage: crowd control, saves, shields, healing and movement used at the right moment.", "Keep one escape or control ability for when the enemy engages." } },
            { "positioning", new[] { "Where you stand in fights: how far from your team, how exposed you are, and how often you get caught out of position.", "Fight from where a teammate can help you within a second." } },
            { "survival", new[] { "Staying alive: how often you die, how often you're the first to die in a fight, and how many deaths were avoidable.", "Back off to heal before you're low, not after." } } };
        // death causes that belong to positioning (the rest show under Survival)
        static readonly HashSet<string> RvPosCauses = new HashSet<string> { "doveAlone", "chased", "stayed", "alone", "early", "exposed", "flanked", "frontPressure" };

        // One-line meaning of a RivalsVision death / moment title (TODO 2026-12-13 "explain outgunned"): the first sentence of the
        // GUIDE glossary entry (GuideText.cs GuideDeathsFold, "our reading"). Null when the title isn't one we know.
        static readonly string[][] RvMeanings = {
            new[] { "opening pick", "You were the first player to die in that fight; the first death decides most fights." },
            new[] { "outgunned", "You died fighting more enemies than there were teammates helping you (2v1 = two on you, nobody close)." },
            new[] { "overextended", "You kept chasing or pushing past where your team could follow, and got caught there." },
            new[] { "far ahead", "You were fighting in front of your own frontline, taking the hits your tank should take." },
            new[] { "ahead of the tank", "You were fighting in front of your own frontline, taking the hits your tank should take." },
            new[] { "supports were dived", "You kept pushing while enemies were on your healers, so nobody was healing you." },
            new[] { "dove", "You jumped into the enemy before anyone on your team could join you." },
            new[] { "alone", "You reached the fight before your team, or wandered off, and were picked off on your own." },
            new[] { "locked lane", "You walked into a lane the enemy was already watching, with no cover." },
            new[] { "uncovered lane", "You walked into a lane the enemy was already watching, with no cover." },
            new[] { "healer sight", "For those seconds before you died, none of your healers could see you." },
            new[] { "stayed after", "Your team had lost the fight or was backing off, and you stayed." },
            new[] { "kept fighting", "Your team had lost the fight or was backing off, and you stayed." },
            new[] { "ult ready", "You died in a lost fight with your ult charged." },
            new[] { "unused ult", "You died in a lost fight with your ult charged." },
            new[] { "hit nobody", "Your ultimate didn't hit anyone, so the fight got nothing from it." },
            new[] { "drew attention", "Good: several enemies turned on you and your team got kills meanwhile." },
            new[] { "peeled", "Good: you made an enemy stop attacking your teammate." },
            new[] { "shut down", "Good: you stopped an enemy coming at your team from the side." },
            new[] { "baited", "Good: the enemy spent an ult or cooldowns on you, so they don't have them for the fight." },
            new[] { "ult won the fight", "Good: your ultimate decided the fight." },
            new[] { "healers", "Good: your damage on their healers stopped them healing." } };
        public static string RvMeaning(string title)
        {
            var t = (title ?? "").ToLowerInvariant();
            foreach (var m in RvMeanings) if (t.Contains(m[0])) return m[1];
            return null;
        }

        static string RvSigned(double v) { return double.IsNaN(v) ? "—" : (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture); }
        static Brush RvBrush(double v) { return double.IsNaN(v) ? (Brush)P.Dim : v >= 0.5 ? (Brush)P.Green : v <= -0.5 ? (Brush)P.Red : P.Text; }
        static string RvClock(double t) { if (double.IsNaN(t) || t < 0) return ""; int s = (int)t; return (s / 60) + ":" + (s % 60).ToString("00"); }
        void OpenRvMatch(string uid) { if (rvPages206 && !string.IsNullOrEmpty(uid) && System.Text.RegularExpressions.Regex.IsMatch(uid, @"^[A-Za-z0-9_]+$")) Open("https://rivalsvision.com/match/" + uid); }

        // a hoverable, clickable row (the same look everywhere in this card)
        Border RvRow(UIElement child, string tip, Action click)
        {
            var b = new Border { Child = child, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, ToolTip = tip };
            if (click != null)
            {
                b.Cursor = System.Windows.Input.Cursors.Hand;
                b.MouseEnter += (s, e) => b.Background = P.Panel2; b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                U.Click(b, click);
            }
            return b;
        }

        UIElement RankedImpactCard(object r)
        {
            if (r == null) return null;
            var sp = new StackPanel();
            sp.Children.Add(U.Section("Ranked Impact"));
            double rating = J.N(r, "rating"), players = J.N(r, "players");
            string grp = J.S(r, "group");
            // headline: the rating and what it's measured against
            var big = U.H(J.S(r, "text"), 40, RvBrush(rating));
            big.ToolTip = "Your impact in ranked fights compared with " + grp + (double.IsNaN(players) ? "" : " (" + players.ToString("N0", CultureInfo.InvariantCulture) + " players)") + ". " + J.S(r, "meaning") + " " + J.S(r, "note");
            var sub = U.Col(U.T("vs " + grp + (double.IsNaN(players) ? "" : " · " + players.ToString("N0", CultureInfo.InvariantCulture) + " players"), 13, P.Text, FontWeights.SemiBold),
                            U.T("0 is typical, ±3 is rare · your last " + J.S(r, "games") + " analysed ranked games", 12, P.Dim));
            sub.Margin = new Thickness(14, 0, 0, 0); sub.VerticalAlignment = VerticalAlignment.Center;
            var head = U.Row(big, sub);
            // per-game strip, oldest to newest; each bar says its game's number
            var seq = J.A(r, "seq");
            if (seq.Length > 0)
            {
                var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                foreach (var o in seq)
                {
                    double v = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                    var cg = new Grid { Width = 9, Height = 52, Margin = new Thickness(1, 0, 1, 0), ToolTip = RvSigned(v) + " in that game", Background = Brushes.Transparent };
                    cg.RowDefinitions.Add(new RowDefinition()); cg.RowDefinitions.Add(new RowDefinition());
                    var b = new Border { Background = v >= 0 ? (Brush)P.Green : P.Red, Opacity = 0.85, Height = Math.Max(2, 25 * Math.Min(1, Math.Abs(v) / 2)), CornerRadius = new CornerRadius(2), VerticalAlignment = v >= 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top };
                    Grid.SetRow(b, v >= 0 ? 0 : 1); cg.Children.Add(b); strip.Children.Add(cg);
                }
                head.Children.Add(strip);
            }
            sp.Children.Add(head);

            // areas of play: hover = what it means, click = details below
            var detail = new Border { Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed, Tag = "rvr:detail", Padding = new Thickness(12, 10, 12, 10), CornerRadius = new CornerRadius(8), Background = P.Panel2 };
            string openKey = null;
            Action<string, UIElement> showDetail = (key, body) =>
            {
                if (openKey == key && detail.Visibility == Visibility.Visible) { detail.Visibility = Visibility.Collapsed; openKey = null; return; }
                openKey = key; detail.Child = body; detail.Visibility = Visibility.Visible;
            };
            var ah = U.H("AREAS OF PLAY", 12, P.Dim); ah.Margin = new Thickness(0, 14, 0, 4); sp.Children.Add(ah);
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = narrow ? 1 : 2 };
            var deaths = J.G(r, "deaths");
            foreach (var a in J.A(r, "areas"))
            {
                string k = J.S(a, "k"), lab = J.S(a, "l"); double v = J.N(a, "r"), mean = J.N(a, "mean");
                string[] tx; RvAreaText.TryGetValue(k, out tx);
                var row = new DockPanel();
                var val = U.T(RvSigned(v), 14, RvBrush(v), FontWeights.SemiBold); DockPanel.SetDock(val, Dock.Right); row.Children.Add(val);
                row.Children.Add(U.T(lab, 14, P.Text));
                string tip = lab + "\n" + (tx != null ? tx[0] + "\n" : "") + "How it's measured: RivalsVision rates it from your replays against " + grp + "; 0 is typical." + (double.IsNaN(mean) ? "" : " Your average score: " + Math.Round(mean) + " / 100.") + "\nClick for details.";
                var ka = a; string kk = k;
                var cell = RvRow(row, tip, () => showDetail("area:" + kk, RvAreaDetail(ka, grp, deaths)));
                cell.Tag = "rvr:area:" + k;
                grid.Children.Add(cell);
            }
            sp.Children.Add(grid);
            sp.Children.Add(detail);

            // fights and ults at a glance (hover explains each number)
            var f = J.G(r, "fights"); var u = J.G(r, "ults");
            var facts = U.Wrap(); facts.Margin = new Thickness(0, 10, 0, 0);
            Action<string, string> fact = (text, tip) => { var c = U.Chip(text, P.Text, P.Panel2, P.Line, 12); c.ToolTip = tip; c.Margin = new Thickness(0, 0, 6, 6); facts.Children.Add(c); };
            if (f != null)
            {
                fact(J.S(f, "played") + " fights", "Team fights RivalsVision found in these games.");
                if (!double.IsNaN(J.N(f, "firstDeathRate"))) fact("first to die in " + Math.Round(J.N(f, "firstDeathRate") * 100) + "%", "How often you were the first player to die in a fight (" + J.S(f, "firstDeaths") + " times). The first death decides most fights.");
                if (!double.IsNaN(J.N(f, "openingKills"))) fact(J.S(f, "openingKills") + " opening kills, " + J.S(f, "openingKillsWon") + " won", "Fights you started with the first kill, and how many of those your team then won.");
            }
            if (u != null)
            {
                fact(J.S(u, "used") + " ults · " + J.S(u, "kills") + " kills", "Ultimates you used and the kills that came from them.");
                if (J.N(u, "nothing") > 0) fact(J.S(u, "nothing") + " ults did nothing", "Ults that got no kill and didn't change the fight.");
                if (J.N(u, "diedWithFull") > 0) fact("died " + J.S(u, "diedWithFull") + "× with ult ready", "Deaths while your ultimate was charged: that's an ult your team never got.");
            }
            if (facts.Children.Count > 0) sp.Children.Add(facts);

            // how you died: biggest causes, click for example games
            var causes = J.A(deaths, "causes").Take(5).ToList();
            if (causes.Count > 0)
            {
                var dh = U.H("HOW YOU DIED", 12, P.Dim); dh.Margin = new Thickness(0, 8, 0, 4);
                dh.ToolTip = "From " + J.S(deaths, "total") + " deaths, " + J.S(deaths, "mistake") + " were marked as avoidable. The guide explains each reason.";
                sp.Children.Add(dh);
                var cw = U.Wrap();
                foreach (var c in causes)
                {
                    var cc = c;
                    var chip = RvRow(U.Row(U.T(J.S(c, "t"), 13, P.Text), U.T("  " + J.S(c, "c"), 13, P.Orange, FontWeights.SemiBold)), (RvMeaning(J.S(c, "t")) != null ? RvMeaning(J.S(c, "t")) + "\n" : "") + "Died like this " + J.S(c, "c") + " times. Click for example games.", () => showDetail("cause:" + J.S(cc, "t"), RvCauseDetail(cc)));
                    chip.BorderBrush = P.Line; chip.BorderThickness = new Thickness(1); chip.Tag = "rvr:cause";
                    cw.Children.Add(chip);
                }
                sp.Children.Add(cw);
            }

            // moments: click opens the game on RivalsVision
            var moms = J.A(r, "moments").Take(5).ToList();
            if (moms.Count > 0)
            {
                var mh = U.H("MOMENTS", 12, P.Dim); mh.Margin = new Thickness(0, 8, 0, 4); sp.Children.Add(mh);
                foreach (var m in moms)
                {
                    var h = Get(J.S(m, "h")); string uid = J.S(m, "u");
                    var line = U.Row(h != null ? U.Avatar(h, 22) : null, U.T("  " + J.S(m, "title"), 13, P.Text, FontWeights.SemiBold),
                                     U.T("   " + (h != null ? h.Name + " · " : "") + WrDate(J.N(m, "at")) + (RvClock(J.N(m, "t")) != "" ? " · " + RvClock(J.N(m, "t")) + " into the game" : ""), 12, P.Dim));
                    var mean = RvMeaning(J.S(m, "title"));
                    var row = RvRow(line, (mean != null ? mean + "\n" : "") + "Click to open this game on RivalsVision and watch the moment in its replay review.", () => OpenRvMatch(uid));
                    row.Tag = "rvr:moment"; sp.Children.Add(row);
                }
            }
            sp.Children.Add(SrcLine("RivalsVision's replay analysis of your ranked games (read " + J.S(r, "read") + ", passed on by your browser); the plain-word explanations are Timestream's"));
            var card = U.Card(sp); card.Tag = "rvr:card"; return card;
        }

        UIElement RvAreaDetail(object a, string grp, object deaths)
        {
            var sp = new StackPanel();
            string k = J.S(a, "k"); double v = J.N(a, "r"), mean = J.N(a, "mean");
            string[] tx; RvAreaText.TryGetValue(k, out tx);
            sp.Children.Add(U.Row(U.H(J.S(a, "l").ToUpperInvariant(), 14, P.Text), U.T("   " + RvSigned(v), 14, RvBrush(v), FontWeights.SemiBold)));
            Action<string, Brush> para = (t, b) => { var tb = U.T(t, 12.5, b); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(tb); };
            if (tx != null) para(tx[0], P.Text);
            para((v >= 0.5 ? "Better than typical for " : v <= -0.5 ? "Below typical for " : "About typical for ") + grp + " (0 = typical, ±3 is rare)." + (double.IsNaN(mean) ? "" : " Average score " + Math.Round(mean) + " / 100.") + " " + J.S(a, "note"), P.Dim);
            if (k == "survival" || k == "positioning")
            {
                var cs = J.A(deaths, "causes").Where(c => (k == "positioning") == RvPosCauses.Contains(J.S(c, "id"))).Take(4).ToList();
                if (cs.Count > 0) para("Most common: " + string.Join(", ", cs.Select(c => J.S(c, "t") + " (" + J.S(c, "c") + ")")) + ". Click a cause under HOW YOU DIED for example games.", P.Text);
            }
            if (tx != null) para("Try: " + tx[1], P.Green);
            return sp;
        }

        UIElement RvCauseDetail(object c)
        {
            var sp = new StackPanel();
            sp.Children.Add(U.Row(U.H(J.S(c, "t").ToUpperInvariant(), 14, P.Text), U.T("   " + J.S(c, "c") + " deaths", 13, P.Orange, FontWeights.SemiBold)));
            var mn = RvMeaning(J.S(c, "t")); if (mn != null) { var mt = U.T(mn, 12.5, P.Text); mt.TextWrapping = TextWrapping.Wrap; mt.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(mt); }
            var ex = J.A(c, "ex");
            if (ex.Length == 0) { sp.Children.Add(U.T("No example games in this copy of your analysis.", 12.5, P.Dim)); return sp; }
            var t0 = U.T("Example games (click to open on RivalsVision):", 12, P.Dim); t0.Margin = new Thickness(0, 4, 0, 2); sp.Children.Add(t0);
            int i = 1;
            foreach (var e in ex)
            {
                string uid = J.S(e, "u");
                var row = RvRow(U.T("Game " + (i++) + (RvClock(J.N(e, "t")) != "" ? " · " + RvClock(J.N(e, "t")) + " into the game" : "") + "  ↗", 12.5, P.Blue), "Open this game on RivalsVision", () => OpenRvMatch(uid));
                row.Tag = "rvr:example"; sp.Children.Add(row);
            }
            return sp;
        }
    }
}
