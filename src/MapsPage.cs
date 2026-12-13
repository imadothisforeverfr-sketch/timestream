// MAPS (user, 2026-12-12): how to read any map (main lane, off lanes, off angles, high ground, chokes, health packs), how each
// mode plays, the ranked map pool (RivalsVision's public meta page) with your own record on each, and which kinds of heroes
// open or tight maps favour. The general lessons are ours, written for this app. Per-map routes are NOT here: no source we can
// check publishes them (the wiki's gameplay sections are empty stubs), so nothing is made up map by map.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        static readonly string[][] MapBasics = {
            new[] { "Main lane", "The widest, most direct path from spawn to the objective. Your tank walks it and holds space; shields and brawl tanks belong here. Most of the damage in a fight flows through it, so don't stand in it without a reason." },
            new[] { "Off lanes (flank routes)", "Narrower paths to the side of the main lane: through buildings, side streets and ledges. Divers and flankers use them to hit supports from behind. Lost a teammate without seeing who did it? Someone came down an off lane. Glance at it between fights." },
            new[] { "Off angles", "A spot away from your team that shoots into the same fight from another direction. The enemy has to turn to face you, so one shield can't cover them from both sides. Hitscan and poke DPS take one, deal damage, and slide back to the team when they're focused." },
            new[] { "High ground", "Ledges, balconies and rooftops above the objective. You see more, and melee heroes can't reach you easily. Healers and snipers love it; flyers own it. Take it before the fight starts, not in the middle of it." },
            new[] { "Chokes", "Doorways and narrow gaps the attackers have to walk through. Defenders hold just behind the choke, not in it. Attackers group up and push through together, ideally behind a shield or with an ult." },
            new[] { "Health packs", "Small packs that heal you without a healer. Learn where they are near your off angle so a low-health moment doesn't mean a long walk back." },
            new[] { "Cover breaks", "Many walls and props in Rivals can be destroyed. Don't trust one piece of cover for a whole fight, and remember the enemy's cover breaks too." },
            new[] { "Regroup", "If two or more of your team are dead, don't walk in one by one. Wait at a safe corner, come back together, and fight 6 v 6." },
        };
        static readonly string[][] MapRoles = {
            new[] { "Vanguard", "Main lane. Take space, hold the choke, and turn back to peel when a diver jumps your supports." },
            new[] { "Duelist", "Hitscan and poke: an off angle or high ground with a clear line to the main lane. Dive: wait for your tank to engage, then come down the off lane onto their backline." },
            new[] { "Strategist", "Behind your tank with cover next to you, in sight of as many teammates as possible. Never in the open middle of the main lane; high ground if your hero can get there." },
        };
        static readonly string[][] MapModes = {
            new[] { "Domination", "Control point, best of three rounds. The first fight decides most rounds: walk in together and contest the point early. Don't stand on the point alone; when time runs low, someone always touches it so overtime keeps going." },
            new[] { "Convoy", "Escort the vehicle. Attackers: stay close to it, it only moves when you do. Defenders: fight ahead of it at the chokes and give ground slowly; every second you stall counts." },
            new[] { "Convergence", "First a point to capture, then the vehicle to escort. Attackers: take the point as six, then switch to pushing. Defenders: hold the point hard (it's the easiest place to win), then fall back to the next choke instead of fighting in the open." },
        };

        FrameworkElement MapsPage()
        {
            var sp = new StackPanel();
            Func<string[], Brush, UIElement> term = (t, col) =>
            {
                var r = new StackPanel { Margin = new Thickness(0, 6, 16, 4) };
                r.Children.Add(U.T(t[0], 14.5, col, FontWeights.SemiBold));
                var x = U.T(t[1], 13, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                return r;
            };
            // how to read any map
            var basics = new StackPanel();
            basics.Children.Add(U.Section("How to read any map"));
            var bg = new UniformGrid { Columns = narrow ? 1 : 2 };
            foreach (var t in MapBasics) bg.Children.Add(term(t, P.Yellow));
            basics.Children.Add(bg);
            sp.Children.Add(U.Card(basics));

            var two = U.Cols(1, 1);
            var roles = new StackPanel(); roles.Children.Add(U.Section("Where each role stands"));
            foreach (var t in MapRoles) roles.Children.Add(term(t, P.RoleB(t[0])));
            two.Children.Add(U.At(U.Card(roles), 0));
            // modes, with your record in each
            var mi = J.G(D, "mine");
            var modeRec = J.A(mi, "mapModes").ToDictionary(x => J.S(x, "n"), x => x, StringComparer.OrdinalIgnoreCase);
            var modes = new StackPanel(); modes.Children.Add(U.Section("How each mode plays"));
            object worst = modeRec.Values.Where(x => J.N(x, "g") >= 4).OrderBy(x => J.N(x, "wr")).FirstOrDefault();
            foreach (var t in MapModes)
            {
                modes.Children.Add(term(t, P.Hot));
                object rec; if (modeRec.TryGetValue(t[0], out rec))
                {
                    double wr = J.N(rec, "wr");
                    var y = U.T("You: " + J.S(rec, "w") + " wins in " + J.S(rec, "g") + " games (" + J.S(rec, "wr") + "%)" + (rec == worst && wr < 45 ? "  ·  your weakest mode: read this one twice" : ""), 12.5, wr >= 50 ? P.Green : P.Red, FontWeights.SemiBold);
                    y.Margin = new Thickness(0, 0, 0, 4); modes.Children.Add(y);
                }
            }
            two.Children.Add(U.At(U.Card(modes), 1));
            sp.Children.Add(R(two));

            // heroes and map shape: ties to Counter Pick's natural counters
            var shape = new StackPanel(); shape.Children.Add(U.Section("Which heroes a map favours"));
            Func<string, string[], string> list = (sub, names) => string.Join(", ", heroes.Where(h => names.Contains(h.Sub) || (sub != null && h.Sub.StartsWith(sub))).Select(h => h.Name).OrderBy(n => n));
            shape.Children.Add(term(new[] { "Open maps, long sightlines", "Hitscan, poke and flyers do best: they hit from far away and nothing hides them. " + list("Hitscan", new[] { "Projectile sniper", "Flyer" }) + "." }, P.Green));
            shape.Children.Add(term(new[] { "Tight maps, lots of corners", "Brawl tanks, dive and short-range heroes do best: every corner lets them get close without being shot first. " + list("Brawl tank", new[] { "Dive tank", "Brawler" }) + ", and the divers." }, P.Green));
            shape.Children.Add(term(new[] { "Lots of high ground", "Flyers and heroes who climb or jump get free angles; bring hitscan to shoot them down (see Natural counters in Counter Pick)." }, P.Green));
            sp.Children.Add(U.Card(shape));

            // the ranked map pool, with your record
            var pool = J.A(D, "maps");
            var mine = J.A(mi, "maps").ToDictionary(x => J.S(x, "n"), x => x, StringComparer.OrdinalIgnoreCase);
            var mp = new StackPanel(); mp.Children.Add(U.Section("Ranked maps"));
            var src = U.T("The ranked map pool from RivalsVision's meta page, with your record from your saved matches. Lanes for each map aren't in yet: no source we can check publishes them, and we won't guess.", 12, P.Dim);
            src.TextWrapping = TextWrapping.Wrap; src.Margin = new Thickness(0, 0, 0, 8); mp.Children.Add(src);
            if (pool.Length == 0) mp.Children.Add(U.T("No map list yet: press UPDATE.", 13, P.Dim));
            var wrap = U.Wrap();
            foreach (var m in pool.OrderBy(x => J.S(x, "mode")).ThenBy(x => J.S(x, "n")))
            {
                string n = J.S(m, "n"), mode = J.S(m, "mode");
                object rec; mine.TryGetValue(n, out rec);
                var tile = new StackPanel();
                tile.Children.Add(U.T(mode.ToUpperInvariant(), 10.5, mode == "Domination" ? (Brush)P.Yellow : mode == "Convoy" ? (Brush)P.Orange : P.Hot, FontWeights.Bold));
                tile.Children.Add(U.H(n, 16, P.Text));
                if (rec != null)
                {
                    double wr = J.N(rec, "wr");
                    tile.Children.Add(U.T("you: " + J.S(rec, "w") + "-" + (J.N(rec, "g") - J.N(rec, "w")) + "  (" + J.S(rec, "wr") + "%)", 12.5, wr >= 50 ? P.Green : P.Red, FontWeights.SemiBold));
                }
                else tile.Children.Add(U.T("no games saved here yet", 12, P.Dim2));
                var b = new Border { Child = tile, Width = narrow ? 200 : 230, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1) };
                var modeTip = MapModes.FirstOrDefault(x => x[0] == mode);
                if (modeTip != null) b.ToolTip = mode + ": " + modeTip[1];
                wrap.Children.Add(b);
            }
            mp.Children.Add(wrap);
            sp.Children.Add(U.Card(mp));
            return U.Scroll(sp);
        }
    }
}
