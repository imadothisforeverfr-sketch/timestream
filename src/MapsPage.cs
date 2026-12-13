// MAPS (1.4, user 2026-12-12: "only analytics, research and pro-backed info"; keep it sleek).
// What is here, and where each piece comes from:
//  - Map detail (click a ranked map): stage-by-stage notes on routes, high ground, chokes, health packs and map mechanics,
//    written in our own words from the marvelrivals.gg map guides (MapGuides below; each shows its source and date). Hero picks
//    from those guides are left out on purpose: most guides are from 2025 and their picks are many patches old. Hero numbers
//    come from counterwatch.gg instead (see MapLifts). Celestial Husk has no guide yet ("under construction"), so no notes.
//  - Top-down layouts from marvelrivals.gg (DotGG) in data\maps2d\<map>-<mode>.webp: LOCAL ONLY (release.py stops if maps2d
//    reaches the public folder). With no pictures the page still works; it just shows no pictures.
//  - counterwatch.gg map stats (update.py fetch_cw_maps -> build.py map_stats -> data.json mapStats), all modes and all ranks.
//    Finding behind the "What the numbers say" card: poke, rush and dive win 49-51% on every ranked map, so 1.3's hand-written
//    "open maps favour hitscan" card and the general map-reading / role-position cards (no source) were removed in 1.4.
//  - your own record per map and per mode, from your saved matches.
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
        // the rules of each mode (game facts), shown with your record in that mode
        static readonly string[][] ModeFacts = {
            new[] { "Domination", "Hold the point. Best of three rounds; each round is a different part of the map." },
            new[] { "Convoy", "Attackers escort the vehicle through checkpoints; defenders stop it. Each team attacks once in ranked." },
            new[] { "Convergence", "Attackers capture a point first, then escort the vehicle from it." },
        };

        class MapStage { public string Name; public string[] Notes; public MapStage(string n, params string[] notes) { Name = n; Notes = notes; } }
        class MapGuide { public string Url, Updated; public MapStage[] Stages; public MapGuide(string u, string d, params MapStage[] s) { Url = u; Updated = d; Stages = s; } }
        // key: CwSlug(map name)
        static readonly Dictionary<string, MapGuide> MapGuides = new Dictionary<string, MapGuide>
        {
            { "arakko", new MapGuide("https://marvelrivals.gg/arakko/", "Jun 21, 2025", new MapStage("Section 1", "Main payload path plus three side routes: an outside flank to the bridge over the objective, a route under and behind the objective, and a lower tunnel (drop through the floor hole) with a health pack and a portal.", "The portal from spawn leads to an upper balcony with a long view of the payload: a sniper spot and an early flank.", "Breakable walls near spawn hide a small room with a health pack. A lava pit mid-section is a knock-off hazard."), new MapStage("Section 2 (factory)", "Closed in: harder for flyers, better for divers.", "Right upper level runs alongside the payload; a breakable wall in a side room opens a second angle on it.", "Breakable walls at the start hide a path defenders also use to flank. A jump pad on the ramp lifts you to the upper level."), new MapStage("Section 3 (to Ultron)", "Wide again: several routes, including a left-side ramp above the payload and a right route beside the defenders' spawn.", "A breakable wall and a portal near the bot statues put attackers right behind the payload's next turn.", "Most routes come together at the final sharp turn before the end, so attackers have several ways in there.")) },
            { "birnin-tchalla", new MapGuide("https://marvelrivals.gg/intergalactic-empire-of-wakanda-birnin-tchalla/", "Apr 29, 2025", new MapStage("Imperial Institute of Science", "Destroying the glowing centre pillar opens a path under the point and raises walls on two sides of it.", "Side rooms off the spawn lead behind the point; one has glass you can break to shoot the point from a raised side angle (health pack inside).", "The front outside area leads up to a balcony over the point (jump pad from below, health pack); its platform can be destroyed under you."), new MapStage("Warrior Falls", "Breaking the three marked structures caves the ceiling in: new firing gaps and an upper path open, the middle stairs close.", "Toppling a pillar on the point makes a ramp to the upper route without the jump pad."), new MapStage("Stellar Spaceport", "Simpler map. A side route from spawn reaches a big room right behind the point (health pack).", "The map edge by the point is a knock-off spot, and enemies go for the nearby health pack.", "Shooting a marked staircase near spawn opens a hidden lower route.")) },
            { "central-park", new MapGuide("https://marvelrivals.gg/empire-of-eternal-night-central-park/", "Apr 29, 2025", new MapStage("Ritual site (capture point)", "High-ground route over the tower and bridge (health pack at the tower door), and a safer side route behind cover.", "A gap right of spawn can be crossed by movement heroes (or with Groot walls) for a whole-team flank onto the point.", "Shooting the fallen tower rebuilds it and opens a flank path and a perch over the point."), new MapStage("Castle", "Two flank routes from the attacker spawn, one branching up into the building for high ground.", "Defenders: a collapsed wall leads to a perch over the attackers that is hard to reach from below."), new MapStage("Final area", "A pit beside the stairs where the routes meet: knock-offs and pulls win fights here.", "Left and right flanks continue inside; stairs lead to another high perch for long-range heroes.")) },
            { "god-quarry", new MapGuide("https://marvelrivals.gg/god-quarry/", "Sep 25, 2026", new MapStage("Confessional Eternity", "Big open point with entries from the middle, the outdoor side and the Altar. Defenders: don't stand on it; hold the doors and the Altar ledge, one tank in the middle.", "Attackers: come in from two or three entries at once, not one.", "Outdoor side: narrow brawl lane, several health packs, a ledge for ranged heroes and a cliff for knock-offs.", "Altar side: quiet flank route; its upper stairs give a long sightline onto the point."), new MapStage("Halls of All-Knowing", "Wide point ringed by platforms: flyers and teleporters get around fastest.", "Serpent (closed) side: three health packs close together and a raised spot over the point with lots of cover.", "Tower (open) side: jump pads up to the highest perch, plus the widest cliff for knock-offs. Send a diver up if their sniper sits there."), new MapStage("House of Ideas", "Small, tight point: only the upper floor counts, the hole to the lower floor does not.", "Solid walls hide the point from the hallways, so ranged heroes have to come close: melee and mid-range win here.", "Balcony (sloped walkway) gives high ground on the point; the Loki library route is only for flanking.")) },
            { "hall-of-djalia", new MapGuide("https://marvelrivals.gg/intergalactic-empire-of-wakanda-hall-of-djalia/", "Apr 29, 2025", new MapStage("Capture point", "Open courtyard. Besides the main path: a covered route into the side building (bridge, glass or behind the point), a middle platform that punishes defenders who step up too far, and a right-side wrap into the centre building.", "A breakable wall in the centre building gives more sightlines on the point, so defenders can't just focus the doorway."), new MapStage("Escort", "The left route's early part has health packs and many flank options: good for divers.", "Rooftops and a small ledge overlook the payload; defenders can also hold an overlooked balcony near the end of this section."), new MapStage("Into the hall", "Left hallway ends at a tall ledge (climbers and flyers only) with a hidden door and a sightline into the final room.", "The final room has only a few entries and the defenders' spawn is right behind it: attackers need both side routes to break in.")) },
            { "heart-of-heaven", new MapGuide("https://marvelrivals.gg/kun-lun-heart-of-heaven/", "Sep 30, 2025", new MapStage("Map mechanic", "Fog rolls in during parts of the match and cuts how far you can see: long range gets weaker, scouting abilities get stronger. Don't push alone in the fog."), new MapStage("First capture area", "Only two small entries for attackers, so a held choke is strong on defense.", "Balconies around the plaza are the high ground that wins fights; the roofs hide you while you shoot or heal."), new MapStage("First checkpoint (temple)", "Short sightlines, many corners and doorways: close range and ambushes. A middle bridge and tunnels make it the flankers' area."), new MapStage("Triple choke", "Tight corners with doors all round: the most important defensive hold on the map. A ledge here allows knock-offs."), new MapStage("Palace (final area)", "Open team-fight zone with pagodas and half-walls for cover. Walk in with ults ready: both teams spend everything here.", "Everywhere: check balconies and lower paths, and keep away from ledges unless you mean to use them.")) },
            { "hells-heaven", new MapGuide("https://marvelrivals.gg/hydra-charteris-base-hells-heaven/", "Apr 29, 2025", new MapStage("Super-Soldier Factory", "Moving walls and a big lava pit by the point: knock-offs and pulls win fights here.", "Upper routes take high ground over the point; the lower floor is a quiet flank with a short bridge to the point.", "Some blocked doorways open when the room shifts and become new firing spots."), new MapStage("Frozen Airfield", "A breakable wall opens the middle flank: the most used alternative to the main path.", "Jump pads lead up to the upper route and a health pack.", "The point slides into the middle room partway through; a new doorway opens when the barrier breaks."), new MapStage("Eldritch Monument", "Very vertical: the top route and the structure over the point give high ground; a long low route flanks round behind.", "When the point rises, pillars appear and stay up: climbers get new perches.", "Cloak & Dagger's ult does not rise with the point, so enemies relying on it while it rises can be pressured.")) },
            { "krakoa", new MapGuide("https://marvelrivals.gg/hellfire-gala-krakoa/", "Apr 29, 2025", new MapStage("Map mechanic", "Each of the three rounds has three sets of teleporters to fixed spots. Learn the ones near the point: they are the fastest flank and the fastest way to a health pack."), new MapStage("Cradle", "Main path, a hidden north route behind a breakable wall (health pack), and a south route that wraps round the point and drops underneath it.", "Under the point, a jump pad brings you back up. A teleporter next to the point goes to a health pack on the north side: use it when you're losing the point fight."), new MapStage("Grove", "Open, around a big tree. A spawn teleporter skips most of the walk once it opens.", "Mirrored teleporters on each side of the point swap you to the enemy side: a quick flank.", "The south building's upper floor drops onto the point over the ledge or through the waterfall."), new MapStage("Carousel", "Half indoor, half outdoor. North route wraps above the point; an outdoor route ends on a tower that overlooks it.", "A teleporter on the tower goes down to ground level; another by the point goes to the north side.")) },
            { "lower-manhattan", new MapGuide("https://marvelrivals.gg/lower-manhattan/", "Apr 3, 2026", new MapStage("Map mechanic", "Every 1.5 to 3 minutes an alarm sounds and a scan shows every player's position, health and ult to both teams. Don't start a flank just before it."), new MapStage("Garden (first choke)", "Two ways in: the arch, or the deli on the left. Attackers take the deli if the arch is held, the arch if defenders sit back at the garden.", "Defenders: tank on the arch, the rest at the fountain covering both entries. Three health packs (deli, parking, left side door)."), new MapStage("Capture point (school)", "Tight inside with hallways and raised spots. Attackers push the middle door together; flankers use the right hallway or the left second floor.", "Defenders take the raised platforms around and behind the point. Health packs: small hallway, left second floor, right lab."), new MapStage("Streets to the end", "First street choke is narrow; the Union Allied building on the side is the attackers' pick route, so defenders watch its windows.", "Jeff statue roundabout and the fortress: fights are on the street, but whoever holds the balconies wins them. The fortress also has cliffs for knock-offs.", "Final area: wide and round with platforms. Attackers enter from several routes at once; defenders keep the high platforms.")) },
            { "midtown", new MapGuide("https://marvelrivals.gg/empire-of-eternal-night-midtown/", "Apr 29, 2025", new MapStage("Leaving the Baxter Building", "Upper floors (from the left spawn door over a sky bridge) give high ground over the street; the window route lets you shoot the payload with cover.", "The centre building's ground floor flanks from across the road and becomes the fastest way back after a respawn.", "A small route into a building flanks behind the payload (two health packs). Send divers up high or through the middle for the healers."), new MapStage("Subway station", "Three ways into the station; the structure in the middle opens inside and can be stood on by climbers and flyers.", "A raised platform overlooks the defenders' usual hold; a quieter route next to it goes further round. Defenders can use the same routes to flank."), new MapStage("To the tower and the end", "Attackers can use the old defender respawn route and a raised path to avoid the narrow hallway under fire.", "Outside: fewer flanks. A fallen building makes a ramp (rebuild it to walk through), and a right-side route goes up to a roof or round to another building.", "That right-side route is the divers' way to the defending backline at the final stretch.")) },
            { "museum-of-contemplation", new MapGuide("https://marvelrivals.gg/museum-of-contemplation/", "Jan 31, 2026", new MapStage("First checkpoint", "First choke is the big door right in front of spawn, then a zigzag corridor as a second choke.", "Both have side doors that let mobile attackers get behind defenders. Close-range fights."), new MapStage("Second checkpoint", "Many rooms and side routes; close and mid range still win.", "Defenders: hold the side path with the bridge. It overlooks most entries and is the flankers' favourite way in."), new MapStage("Outside to the end", "Opens up: bridges, tall buildings and a cliff on one side. Range and flyers are stronger here.", "Hold the bridges for the sightlines. Few chokes: expect straight fights all the way to the end.")) },
            { "shin-shibuya", new MapGuide("https://marvelrivals.gg/tokyo-2099-shin-shibuya/", "Apr 29, 2025", new MapStage("Capture point", "Few routes out of spawn: a corridor under the roof, a shop route beside it, and rooftops for flyers only.", "The wall and building by the corridor can be destroyed. Attackers should break it, or the whole team funnels through one narrow corridor.", "Past the choke, routes open to flank the point and the roof defenders like to sit on. Health packs behind the middle building and in the left one."), new MapStage("Streets", "Rooftop/second-floor route from the new attacker spawn, plus a back alley that flanks the corner where defenders usually set up.", "A side building gives a hidden flank to the narrow street with a health pack inside. Defenders like the upper balcony (high ground, own health pack)."), new MapStage("Final push", "A jump pad gives defenders the high balcony again. Attackers can cut through the old defender spawn for a quiet route and flanks.", "The last room has few entries: use both side routes so your team isn't all stuck in one doorway.")) },
            { "spider-islands", new MapGuide("https://marvelrivals.gg/tokyo-2099-spider-islands/", "Apr 29, 2025", new MapStage("First zone", "Three attacker spawn doors: the upper one leads round behind the main route to the usual defence spot at the second bend; the rarely used third goes through the side building straight to it."), new MapStage("Garden", "A water pit beside the main path for knock-offs.", "A quiet back route from the attacker spawn has two ground-level ways in and stairs up to the bridge. A small route through the defenders' first spawn room gets behind their raised platform."), new MapStage("Inside the building", "A jump pad to a raised door reaches the finish and the defenders' spawn: the sneakiest flank (defenders use it the other way).", "A hidden route under the main path ends at a health pack. Defenders: your spawn has three exits, so don't always walk straight at the payload.")) },
            { "symbiotic-surface", new MapGuide("https://marvelrivals.gg/klyntar-symbiotic-surface/", "Apr 29, 2025", new MapStage("Map mechanic", "Symbiote piles you shoot or hit make short-lived bridges, walls or lifts. Walls can cut a route off for a few seconds and trap enemies."), new MapStage("Capture point", "Very open; three spawn doors. Main path, a quieter parallel route, and a long wrap-around that reaches the point from an odd angle.", "The upper route gives high ground over the point, a symbiote bridge to behind it, and a breakable wall with a safe sniper angle on healers."), new MapStage("Inside escort", "Left hallway runs beside the payload; a symbiote there can wall off the link back to the main path.", "An upper balcony over the last room of this section is the high ground. A symbiote at the bottom of the ramp can wall off the whole room for a moment."), new MapStage("Outside to the end", "Main path, a cliffside flank from the new attacker spawn, a sheltered cave under it (health pack, climb back up), and a far-right wrap.", "Defenders: your spawn has side exits and a second door nobody watches. Use them to hit attackers from the sides near the end.")) },
            { "thebes", new MapGuide("https://marvelrivals.gg/thebes/", "Jul 25, 2026", new MapStage("First checkpoint", "A choke right out of spawn that splits three ways: left to a raised room (two health packs), the narrow payload alley, right to a tower (two health packs).", "Lots of cover and side stairs that reach behind the main choke: defenders, watch the stairs for flankers."), new MapStage("Second checkpoint", "Indoor, several levels. Left upper platform is a shortcut behind the payload path: the flank route to watch.", "Right side leads up to the second floor: hold it for high ground over most of the area.", "A launch pad drops you down a slide to a health pack: a quick escape for divers."), new MapStage("Third checkpoint to the end", "Open ground with few platforms: straight team fights.", "Defenders: pull fights to the open left side (away from the payload, next to the cliff).", "Final room: defenders hold the side doors so attackers have to walk the narrow middle.")) },
            { "yggdrasill-path", new MapGuide("https://marvelrivals.gg/yggsgard-yggdrasill-path/", "Apr 29, 2025", new MapStage("Start", "Most attackers use the front door. The side spawn door leads out of the defenders' sightline to spots behind, above and beside them: the safest break.", "Another route next to the payload leads to a balcony right above the defenders (it doubles as a place to heal)."), new MapStage("The choke", "Small but full of routes: a side path with a health pack, and a long route behind the defence that matters early in the push.", "Breakable glass at the start of this section hides a raised walkway: a quiet sniper spot, and a flank for defenders."), new MapStage("Final stretch", "Mostly a straight push round bends: it needs coordination and timed ults.", "Doors right at the start lead down a hallway to a flank exit. Attackers use it to break a hold; defenders use it to get behind.")) },
        };

        // ---- top-down pictures (data\maps2d) ----
        // the picture for a map, by name ("Hell's Heaven" -> maps2d\hell-s-heaven-domination.webp), or null
        static string Map2D(string name)
        {
            var dir = System.IO.Path.Combine(U.Root, "data", "maps2d");
            if (string.IsNullOrEmpty(name) || !System.IO.Directory.Exists(dir)) return null;
            string slug = System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            return System.IO.Directory.GetFiles(dir, slug + "-*.webp").OrderBy(x => x.Length).FirstOrDefault();
        }
        static readonly string[] Map2DModes = { "bounty-annihilation-18-vs-18", "avengers-infinity-war", "resource-rumble", "clone-rumble", "doom-match", "blood-hunt", "convergence", "domination", "conquest", "convoy" };
        static string[] Map2DName(string file)
        {
            string slug = System.IO.Path.GetFileNameWithoutExtension(file), mode = "";
            foreach (var m in Map2DModes) if (slug.EndsWith("-" + m)) { mode = m; slug = slug.Substring(0, slug.Length - m.Length - 1); break; }
            Func<string, string> title = x => string.Join(" ", x.Replace("-s-", "'s-").Split('-').Where(w => w.Length > 0).Select(w => w == "of" || w == "vs" ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)));
            return new[] { title(slug), title(mode) };
        }
        // a picture that opens full size on click
        static FrameworkElement Map2DThumb(string file, double w, double h, string name)
        {
            var bmp = U.Bmp("maps2d/" + System.IO.Path.GetFileName(file), (int)(w * 2));
            if (bmp == null) return null;
            var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(8), Background = new ImageBrush(bmp) { Stretch = Stretch.Uniform }, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Top-down map of " + name + ": click for full size" };
            b.MouseLeftButtonUp += (s, e) => { Open(file); e.Handled = true; };
            return b;
        }

        // ---- counterwatch.gg numbers ----
        // keyed the way update.py names the pages: "Hell's Heaven" -> hells-heaven
        static string CwSlug(string n) { return System.Text.RegularExpressions.Regex.Replace((n ?? "").ToLowerInvariant().Replace("'", "").Replace("’", ""), "[^a-z0-9]+", "-").Trim('-'); }
        static string HKey(string n) { return System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace((n ?? "").ToLowerInvariant(), "\\(.*?\\)", ""), "[^a-z0-9]", ""); }
        class MapLift { public string Name, Conf; public double Wr, Lift; public Hero H; }
        // each hero's win rate on a map minus that hero's average over every ranked map (same source, same days): what the MAP
        // changes, not how strong the hero is everywhere. Low-confidence numbers (few matches) are left out.
        Dictionary<string, List<MapLift>> MapLifts()
        {
            var ms = J.G(D, "mapStats") as Dictionary<string, object>;
            var res = new Dictionary<string, List<MapLift>>(StringComparer.OrdinalIgnoreCase);
            if (ms == null || ms.Count < 3) return res;
            var byKey = heroes.GroupBy(h => HKey(h.Name)).ToDictionary(g => g.Key, g => g.First());
            var all = ms.ToDictionary(kv => kv.Key, kv => J.A(kv.Value, "heroes").Where(x => J.S(x, "conf") != "Low").ToList());
            var avg = all.Values.SelectMany(l => l).GroupBy(x => J.S(x, "n")).Where(g => g.Count() >= 3).ToDictionary(g => g.Key, g => g.Average(x => J.N(x, "wr")));
            foreach (var kv in all)
                res[kv.Key] = kv.Value.Where(x => avg.ContainsKey(J.S(x, "n"))).Select(x =>
                {
                    Hero h; byKey.TryGetValue(HKey(J.S(x, "n")), out h);
                    return new MapLift { Name = J.S(x, "n"), Conf = J.S(x, "conf"), Wr = J.N(x, "wr"), Lift = Math.Round(J.N(x, "wr") - avg[J.S(x, "n")], 1), H = h };
                }).OrderByDescending(x => x.Lift).ToList();
            return res;
        }
        static string Pts(double v) { return (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.0"); }
        static string MapName(string n) { return (n ?? "").Replace(" Of ", " of ").Replace(" The ", " the "); }
        static string WL(double w, double l) { return w + (w == 1 ? " win, " : " wins, ") + l + (l == 1 ? " loss" : " losses"); }
        static Brush ModeBrush(string mode) { return mode == "Domination" ? (Brush)P.Yellow : mode == "Convoy" ? (Brush)P.Orange : P.Hot; }

        string mapSel;   // the ranked map open in the detail panel

        FrameworkElement MapsPage()
        {
            var sp = new StackPanel();
            var mi = J.G(D, "mine");
            var pool = J.A(D, "maps");
            var mine = J.A(mi, "maps").ToDictionary(x => J.S(x, "n"), x => x, StringComparer.OrdinalIgnoreCase);
            var msd = J.G(D, "mapStats") as Dictionary<string, object>;
            var lifts = MapLifts();
            var ordered = pool.OrderBy(x => J.S(x, "mode")).ThenBy(x => J.S(x, "n")).ToList();
            bool anyPics = ordered.Any(x => Map2D(J.S(x, "n")) != null);
            var rvName = ordered.GroupBy(x => CwSlug(J.S(x, "n"))).ToDictionary(g => g.Key, g => MapName(J.S(g.First(), "n")));

            // ---- 1. map detail: the selected ranked map ----
            var detail = new Border();
            var tiles = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
            Action<string> select = null;
            select = n =>
            {
                mapSel = n;
                foreach (var kv in tiles) { bool on = kv.Key.Equals(n, StringComparison.OrdinalIgnoreCase); kv.Value.BorderBrush = on ? P.Yellow : P.Line; kv.Value.Background = on ? (Brush)P.G(90, "#2A2618", "#1A1D2E") : P.Panel2; }
                var m = ordered.FirstOrDefault(x => J.S(x, "n").Equals(n, StringComparison.OrdinalIgnoreCase));
                if (m == null) { detail.Child = null; return; }
                string mode = J.S(m, "mode"), key = CwSlug(n);
                var body = new StackPanel();
                // header: mode, name, your record, sources
                var head = new StackPanel();
                head.Children.Add(U.T(mode.ToUpperInvariant(), 11, ModeBrush(mode), FontWeights.Bold));
                head.Children.Add(U.H(MapName(n), 26, P.Text));
                object rec; mine.TryGetValue(n, out rec);
                if (rec != null) head.Children.Add(U.T("Your record: " + WL(J.N(rec, "w"), J.N(rec, "g") - J.N(rec, "w")) + " (" + J.S(rec, "wr") + "%)", 13, J.N(rec, "wr") >= 50 ? P.Green : P.Red, FontWeights.SemiBold));
                else head.Children.Add(U.T("No games saved on this map yet", 13, P.Dim2));
                body.Children.Add(head);

                var cols = narrow ? U.Cols(1) : U.Cols(-500, 1);
                // left: picture
                var f2 = Map2D(n);
                var pic = f2 == null ? null : Map2DThumb(f2, narrow ? 420 : 466, narrow ? 300 : 330, n);
                var left = new StackPanel { Margin = new Thickness(0, 12, narrow ? 0 : 28, 0) };
                if (pic != null)
                {
                    left.Children.Add(new Border { Child = pic, Background = P.Bg, CornerRadius = new CornerRadius(10), BorderBrush = P.Line, BorderThickness = new Thickness(1), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left });
                    var cap = U.T("Spawns, routes and health packs. Click for full size. Layout: marvelrivals.gg", 11.5, P.Dim2); cap.Margin = new Thickness(2, 6, 0, 0); left.Children.Add(cap);
                }
                // numbers under the picture
                List<MapLift> ml; lifts.TryGetValue(key, out ml);
                if (ml != null && ml.Count > 0)
                {
                    var num = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                    num.Children.Add(U.T("HERO NUMBERS ON THIS MAP", 11, P.Dim, FontWeights.Bold));
                    Action<string, IEnumerable<MapLift>, Brush> line = (lab, xs, col) =>
                    {
                        var l = xs.ToList(); if (l.Count == 0) return;
                        var t = U.T(lab + string.Join(",  ", l.Select(x => x.Name + " " + Pts(x.Lift))), 12.5, col); t.Margin = new Thickness(0, 4, 0, 0); num.Children.Add(t);
                    };
                    line("Better here:  ", ml.Where(x => x.Lift >= 1.0).Take(4), P.Green);
                    line("Worse here:  ", ml.Where(x => x.Lift <= -1.0).OrderBy(x => x.Lift).Take(4), P.Red);
                    var mineHere = ml.Where(x => x.H != null && this.pool.Contains(x.H.Id)).OrderByDescending(x => x.Lift).ToList();
                    if (mineHere.Count > 0)
                    {
                        var t = U.T("Your pool:  " + string.Join(",  ", mineHere.Select(x => x.Name + " " + x.Wr.ToString("0.0") + "% (" + Pts(x.Lift) + ")")), 12.5, P.Text); t.Margin = new Thickness(0, 4, 0, 0); num.Children.Add(t);
                    }
                    var why = U.T("Points = win rate here minus the hero's average ranked map. counterwatch.gg, all modes and ranks" + (msd != null && msd.ContainsKey(key) ? ", " + J.S(msd[key], "updated") : "") + ".", 11.5, P.Dim2);
                    why.Margin = new Thickness(0, 6, 0, 0); num.Children.Add(why);
                    left.Children.Add(num);
                }
                bool leftEmpty = left.Children.Count == 0;
                if (leftEmpty && !narrow) cols = U.Cols(1);
                if (!leftEmpty) cols.Children.Add(U.At(left, 0));
                // right: the guide, stage by stage
                var right = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                MapGuide g;
                if (MapGuides.TryGetValue(key, out g))
                {
                    foreach (var st in g.Stages)
                    {
                        var sh = U.T(st.Name.ToUpperInvariant(), 12, P.Yellow, FontWeights.Bold); sh.Margin = new Thickness(0, right.Children.Count == 0 ? 0 : 12, 0, 2); right.Children.Add(sh);
                        foreach (var note in st.Notes)
                        {
                            var row = U.Cols(-14, 1);
                            row.Children.Add(U.At(new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = P.Dim2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 8, 0, 0) }, 0));
                            var t = U.T(note, 13, P.Text); t.Margin = new Thickness(0, 1, 0, 1); row.Children.Add(U.At(t, 1));
                            right.Children.Add(row);
                        }
                    }
                    var src = new TextBlock { Margin = new Thickness(0, 12, 0, 0), FontSize = 11.5, Foreground = P.Dim2, TextWrapping = TextWrapping.Wrap };
                    src.Inlines.Add(new System.Windows.Documents.Run("Summarised from the marvelrivals.gg map guide (updated " + g.Updated + "). "));
                    var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Read the full guide")) { Foreground = P.Blue }; var url = g.Url;
                    link.Click += (s, e) => Open(url); src.Inlines.Add(link);
                    right.Children.Add(src);
                }
                else right.Children.Add(U.T("No route guide for this map yet: the marvelrivals.gg guide is still being written. The picture and numbers still apply.", 13, P.Dim));
                cols.Children.Add(U.At(right, narrow || leftEmpty ? 0 : 1, narrow && !leftEmpty ? 1 : 0));
                if (narrow && !leftEmpty) { cols.RowDefinitions.Add(new RowDefinition()); cols.RowDefinitions.Add(new RowDefinition()); }
                body.Children.Add(cols);
                detail.Child = U.Card(body);
            };
            if (ordered.Count > 0) sp.Children.Add(detail);

            // ---- 2. ranked maps: pick one ----
            var mp = new StackPanel(); mp.Children.Add(U.Section("Ranked maps"));
            var srcT = U.T("The ranked map pool (RivalsVision) with your record from your saved matches. Click a map for its routes, picture and hero numbers.", 12, P.Dim);
            srcT.Margin = new Thickness(0, 0, 0, 8); mp.Children.Add(srcT);
            if (ordered.Count == 0) mp.Children.Add(U.T("No map list yet: press UPDATE.", 13, P.Dim));
            var wrap = U.Wrap();
            double tw = narrow ? 168 : 190;
            foreach (var m in ordered)
            {
                string n = J.S(m, "n"), mode = J.S(m, "mode");
                object rec; mine.TryGetValue(n, out rec);
                var tile = new StackPanel();
                tile.Children.Add(U.T(mode.ToUpperInvariant(), 10.5, ModeBrush(mode), FontWeights.Bold));
                tile.Children.Add(U.H(MapName(n), 15, P.Text));
                if (rec != null) tile.Children.Add(U.T("you " + J.S(rec, "w") + "-" + (J.N(rec, "g") - J.N(rec, "w")) + "  (" + J.S(rec, "wr") + "%)", 12, J.N(rec, "wr") >= 50 ? P.Green : P.Red, FontWeights.SemiBold));
                else tile.Children.Add(U.T("no games yet", 12, P.Dim2));
                var f2 = Map2D(n); var bmp = f2 == null ? null : U.Bmp("maps2d/" + System.IO.Path.GetFileName(f2), (int)(tw * 2));
                if (!anyPics) { }
                else if (bmp != null) tile.Children.Add(new Border { Height = 86, Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(6), Background = new ImageBrush(bmp) { Stretch = Stretch.Uniform } });
                else tile.Children.Add(new Border { Height = 86, Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(6), BorderBrush = P.Line, BorderThickness = new Thickness(1), Child = new TextBlock { Text = "No layout picture", FontSize = 11, Foreground = P.Dim2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
                var b = new Border { Child = tile, Width = tw, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1.5), Cursor = System.Windows.Input.Cursors.Hand };
                var nn = n; b.MouseLeftButtonUp += (s, e) => select(nn);
                tiles[n] = b; wrap.Children.Add(b);
            }
            mp.Children.Add(wrap);
            sp.Children.Add(U.Card(mp));

            // ---- 3. what the numbers say ----
            if (msd != null && msd.Count >= 3)
            {
                var num = new StackPanel(); num.Children.Add(U.Section("What the numbers say about maps"));
                Func<string, string> span = k => { var v = msd.Values.Select(x => J.N(J.G(x, "comp"), k)).ToList(); return v.Min().ToString("0.0") + "–" + v.Max().ToString("0.0") + "%"; };
                bool neutral = msd.Values.All(x => new[] { "poke", "rush", "dive" }.All(k => Math.Abs(J.N(J.G(x, "comp"), k) - 50) < 1.5));
                Action<string, string, Brush> term = (h, t, col) =>
                {
                    var r = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
                    r.Children.Add(U.T(h, 14.5, col, FontWeights.SemiBold));
                    var x = U.T(t, 13, P.Text); x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                    num.Children.Add(r);
                };
                term(neutral ? "Team shape doesn't decide ranked maps" : "Team shape by map",
                    "Across all " + msd.Count + " ranked maps, poke teams win " + span("poke") + ", rush " + span("rush") + ", dive " + span("dive") + " of games." + (neutral ? " A coin flip everywhere: don't swap to a \"map comp\". Play heroes you're good on and answer the enemy team (Counter Pick)." : ""), P.Green);
                var big = lifts.SelectMany(kv => kv.Value.Where(x => x.Conf == "Good" || x.Conf == "High").Select(x => new { Map = rvName.ContainsKey(kv.Key) ? rvName[kv.Key] : MapName(J.S(msd[kv.Key], "n")), x })).OrderByDescending(z => Math.Abs(z.x.Lift)).Take(6).ToList();
                if (big.Count > 0)
                    term("Biggest map effects", string.Join(",  ", big.Select(z => z.x.Name + " on " + z.Map + " " + Pts(z.x.Lift))) + ". Most heroes move less than 2 points from map to map: how well you play a hero matters far more than the map.", P.Yellow);
                var s2 = U.T("Source: counterwatch.gg map stats, all modes and all ranks (the only cut its public pages show), updated " + J.S(msd.Values.First(), "updated") + ". Low-confidence numbers (few games) are left out.", 11.5, P.Dim2);
                s2.Margin = new Thickness(0, 6, 0, 0); num.Children.Add(s2);
                sp.Children.Add(U.Card(num));
            }

            // ---- 4. your record by mode ----
            var modeRec = J.A(mi, "mapModes").ToDictionary(x => J.S(x, "n"), x => x, StringComparer.OrdinalIgnoreCase);
            var mc = narrow ? U.Cols(1) : U.Cols(1, 1, 1);
            int ci = 0;
            foreach (var t in ModeFacts)
            {
                var c = new StackPanel { Margin = new Thickness(0, 4, narrow ? 0 : 16, 8) };
                c.Children.Add(U.T(t[0].ToUpperInvariant(), 12, ModeBrush(t[0]), FontWeights.Bold));
                object rec;
                if (modeRec.TryGetValue(t[0], out rec)) c.Children.Add(U.H(J.S(rec, "w") + "-" + (J.N(rec, "g") - J.N(rec, "w")) + "  ·  " + J.S(rec, "wr") + "%", 22, J.N(rec, "wr") >= 50 ? P.Green : P.Red));
                else c.Children.Add(U.H("no games", 22, P.Dim2));
                var x = U.T(t[1], 12.5, P.Dim); x.Margin = new Thickness(0, 2, 0, 0); c.Children.Add(x);
                if (narrow) { mc.RowDefinitions.Add(new RowDefinition()); mc.Children.Add(U.At(c, 0, ci)); } else mc.Children.Add(U.At(c, ci));
                ci++;
            }
            var mw = new StackPanel(); mw.Children.Add(U.Section("Your record by mode")); mw.Children.Add(mc);
            sp.Children.Add(U.Card(mw));

            // ---- 5. every other map with a layout picture ----
            var dir2d = System.IO.Path.Combine(U.Root, "data", "maps2d");
            var used = new HashSet<string>(pool.Select(x => Map2D(J.S(x, "n"))).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
            var rest = System.IO.Directory.Exists(dir2d) ? System.IO.Directory.GetFiles(dir2d, "*.webp").Where(f => !used.Contains(f)).OrderBy(f => f).ToArray() : new string[0];
            if (rest.Length > 0)
            {
                var more = new StackPanel(); more.Children.Add(U.Section("More map layouts"));
                var mt = U.T("Every other layout: the separate rounds of the Domination maps (Krakoa, Hell's Heaven, Birnin T'Challa and others), plus Quick Match, arcade and event maps. Click one for full size. Layouts: marvelrivals.gg.", 12, P.Dim);
                mt.Margin = new Thickness(0, 0, 0, 8); more.Children.Add(mt);
                var w2 = U.Wrap();
                foreach (var f in rest)
                {
                    var nm = Map2DName(f); var th = Map2DThumb(f, tw - 20, 86, nm[0]);
                    if (th == null) continue;
                    var t = new StackPanel();
                    var ml2 = U.T(nm[1].Replace(" 18 vs 18", "").ToUpperInvariant(), 10.5, ModeBrush(nm[1]), FontWeights.Bold); ml2.TextWrapping = TextWrapping.NoWrap; ml2.TextTrimming = TextTrimming.CharacterEllipsis; t.Children.Add(ml2);
                    t.Children.Add(U.H(nm[0], 15, P.Text));
                    th.Margin = new Thickness(0, 6, 0, 0); t.Children.Add(th);
                    w2.Children.Add(new Border { Child = t, Width = tw, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1.5) });
                }
                more.Children.Add(w2);
                sp.Children.Add(U.Card(more));
            }

            // open the last map you looked at, else the ranked map you've played most, else the first
            if (ordered.Count > 0)
            {
                string first = mapSel != null && tiles.ContainsKey(mapSel) ? mapSel
                    : ordered.Select(x => J.S(x, "n")).OrderByDescending(x => { object r; return mine.TryGetValue(x, out r) ? J.N(r, "g") : 0; }).First();
                select(first);
            }
            return U.Scroll(sp);
        }
    }
}
