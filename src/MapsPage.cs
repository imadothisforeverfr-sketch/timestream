// MAPS (1.4, user 2026-12-12: "only analytics, research and pro-backed info"; keep it sleek).
// What is here, and where each piece comes from:
//  - Map detail (click a ranked map): stage-by-stage notes on routes, high ground, chokes, health packs and map mechanics,
//    written in our own words from the marvelrivals.gg map guides (MapGuides below; each shows its source and date). Hero picks
//    from those guides are left out on purpose: most guides are from 2025 and their picks are many patches old. Hero numbers
//    come from counterwatch.gg instead (see MapLifts). Celestial Husk has no guide yet ("under construction"), so no notes.
//  - Top-down layouts from marvelrivals.gg (DotGG) in data\maps2d\<map>-<mode>.webp: each PC downloads them itself on UPDATE
//    (update.py fetch_map_pics); they are never in the download (release.py stops if maps2d reaches the public folder). Shown
//    big with zoom/drag (MapViewer). Markers and lanes are Timestream's own (map-markers.json
//    next to the exe, shipped), the same on every PC.
//    With no pictures at all (before the first update) the page still works; it just shows no pictures.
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
            new[] { "Domination", "Hold the point to win. Best of three rounds, each on a different part of the map." },
            new[] { "Convoy", "Attackers escort the payload through each checkpoint while defenders hold them off. In ranked, each team attacks once." },
            new[] { "Convergence", "Attackers take a capture point, then escort the payload on from there." },
        };

        class MapStage { public string Name; public string[] Notes; public MapStage(string n, params string[] notes) { Name = n; Notes = notes; } }
        class MapGuide { public string Url, Updated; public MapStage[] Stages; public MapGuide(string u, string d, params MapStage[] s) { Url = u; Updated = d; Stages = s; } }
        // key: CwSlug(map name)
        static readonly Dictionary<string, MapGuide> MapGuides = new Dictionary<string, MapGuide>
        {
            { "arakko", new MapGuide("https://marvelrivals.gg/arakko/", "Jun 21, 2025", new MapStage("Section 1", "Main payload path plus three side routes: an outside flank to the bridge over the objective, a route under and behind the objective, and a lower tunnel (drop through the floor hole) with a health pack and a portal.", "The portal from spawn leads to an upper balcony with a long view of the payload: a sniper spot and an early flank.", "Breakable walls near spawn hide a small room with a health pack. A lava pit mid-section is a knock-off hazard."), new MapStage("Section 2 (factory)", "Closed in: harder for flyers, better for divers.", "Right upper level runs alongside the payload; a breakable wall in a side room opens a second angle on it.", "Breakable walls at the start hide a path defenders also use to flank. A jump pad on the ramp lifts you to the upper level."), new MapStage("Section 3 (to Ultron)", "Wide again: several routes, including a left-side ramp above the payload and a right route beside the defenders' spawn.", "A breakable wall and a portal near the bot statues put attackers right behind the payload's next turn.", "Most routes come together at the final sharp turn before the end, so attackers have several ways in there.")) },
            { "birnin-tchalla", new MapGuide("https://marvelrivals.gg/intergalactic-empire-of-wakanda-birnin-tchalla/", "Apr 29, 2025", new MapStage("Imperial Institute of Science", "Destroying the glowing center pillar opens a path under the point and raises walls on two sides of it.", "Side rooms off the spawn lead behind the point; one has glass you can break to shoot the point from a raised side angle (health pack inside).", "The front outside area leads up to a balcony over the point (jump pad from below, health pack); its platform can be destroyed under you."), new MapStage("Warrior Falls", "Breaking the three marked structures caves the ceiling in: new firing gaps and an upper path open, the middle stairs close.", "Toppling a pillar on the point makes a ramp to the upper route without the jump pad."), new MapStage("Stellar Spaceport", "Simpler map. A side route from spawn reaches a big room right behind the point (health pack).", "The map edge by the point is a knock-off spot, and enemies go for the nearby health pack.", "Shooting a marked staircase near spawn opens a hidden lower route.")) },
            { "central-park", new MapGuide("https://marvelrivals.gg/empire-of-eternal-night-central-park/", "Apr 29, 2025", new MapStage("Ritual site (capture point)", "High-ground route over the tower and bridge (health pack at the tower door), and a safer side route behind cover.", "A gap right of spawn can be crossed by movement heroes (or with Groot walls) for a whole-team flank onto the point.", "Shooting the fallen tower rebuilds it and opens a flank path and a perch over the point."), new MapStage("Castle", "Two flank routes from the attacker spawn, one branching up into the building for high ground.", "Defenders: a collapsed wall leads to a perch over the attackers that is hard to reach from below."), new MapStage("Final area", "A pit beside the stairs where the routes meet: knock-offs and pulls win fights here.", "Left and right flanks continue inside; stairs lead to another high perch for long-range heroes.")) },
            { "god-quarry", new MapGuide("https://marvelrivals.gg/god-quarry/", "Sep 25, 2026", new MapStage("Confessional Eternity", "Big open point with entries from the middle, the outdoor side and the Altar. Defenders: don't stand on it; hold the doors and the Altar ledge, one tank in the middle.", "Attackers: come in from two or three entries at once, not one.", "Outdoor side: narrow brawl lane, several health packs, a ledge for ranged heroes and a cliff for knock-offs.", "Altar side: quiet flank route; its upper stairs give a long sightline onto the point."), new MapStage("Halls of All-Knowing", "Wide point ringed by platforms: flyers and teleporters get around fastest.", "Serpent (closed) side: three health packs close together and a raised spot over the point with lots of cover.", "Tower (open) side: jump pads up to the highest perch, plus the widest cliff for knock-offs. Send a diver up if their sniper sits there."), new MapStage("House of Ideas", "Small, tight point: only the upper floor counts, the hole to the lower floor does not.", "Solid walls hide the point from the hallways, so ranged heroes have to come close: melee and mid-range win here.", "Balcony (sloped walkway) gives high ground on the point; the Loki library route is only for flanking.")) },
            { "hall-of-djalia", new MapGuide("https://marvelrivals.gg/intergalactic-empire-of-wakanda-hall-of-djalia/", "Apr 29, 2025", new MapStage("Capture point", "Open courtyard. Besides the main path: a covered route into the side building (bridge, glass or behind the point), a middle platform that punishes defenders who step up too far, and a right-side wrap into the center building.", "A breakable wall in the center building gives more sightlines on the point, so defenders can't just focus the doorway."), new MapStage("Escort", "The left route's early part has health packs and many flank options: good for divers.", "Rooftops and a small ledge overlook the payload; defenders can also hold an overlooked balcony near the end of this section."), new MapStage("Into the hall", "Left hallway ends at a tall ledge (climbers and flyers only) with a hidden door and a sightline into the final room.", "The final room has only a few entries and the defenders' spawn is right behind it: attackers need both side routes to break in.")) },
            { "heart-of-heaven", new MapGuide("https://marvelrivals.gg/kun-lun-heart-of-heaven/", "Sep 30, 2025", new MapStage("Map mechanic", "Fog rolls in during parts of the match and cuts how far you can see: long range gets weaker, scouting abilities get stronger. Don't push alone in the fog."), new MapStage("First capture area", "Only two small entries for attackers, so a held choke is strong on defense.", "Balconies around the plaza are the high ground that wins fights; the roofs hide you while you shoot or heal."), new MapStage("First checkpoint (temple)", "Short sightlines, many corners and doorways: close range and ambushes. A middle bridge and tunnels make it the flankers' area."), new MapStage("Triple choke", "Tight corners with doors all round: the most important defensive hold on the map. A ledge here allows knock-offs."), new MapStage("Palace (final area)", "Open team-fight zone with pagodas and half-walls for cover. Walk in with ults ready: both teams spend everything here.", "Everywhere: check balconies and lower paths, and keep away from ledges unless you mean to use them.")) },
            { "hells-heaven", new MapGuide("https://marvelrivals.gg/hydra-charteris-base-hells-heaven/", "Apr 29, 2025", new MapStage("Super-Soldier Factory", "Moving walls and a big lava pit by the point: knock-offs and pulls win fights here.", "Upper routes take high ground over the point; the lower floor is a quiet flank with a short bridge to the point.", "Some blocked doorways open when the room shifts and become new firing spots."), new MapStage("Frozen Airfield", "A breakable wall opens the middle flank: the most used alternative to the main path.", "Jump pads lead up to the upper route and a health pack.", "The point slides into the middle room partway through; a new doorway opens when the barrier breaks."), new MapStage("Eldritch Monument", "Very vertical: the top route and the structure over the point give high ground; a long low route flanks round behind.", "When the point rises, pillars appear and stay up: climbers get new perches.", "Cloak & Dagger's ult does not rise with the point, so enemies relying on it while it rises can be pressured.")) },
            { "krakoa", new MapGuide("https://marvelrivals.gg/hellfire-gala-krakoa/", "Apr 29, 2025", new MapStage("Map mechanic", "Each of the three rounds has three sets of teleporters to fixed spots. Learn the ones near the point: they are the fastest flank and the fastest way to a health pack."), new MapStage("Cradle", "Main path, a hidden north route behind a breakable wall (health pack), and a south route that wraps round the point and drops underneath it.", "Under the point, a jump pad brings you back up. A teleporter next to the point goes to a health pack on the north side: use it when you're losing the point fight."), new MapStage("Grove", "Open, around a big tree. A spawn teleporter skips most of the walk once it opens.", "Mirrored teleporters on each side of the point swap you to the enemy side: a quick flank.", "The south building's upper floor drops onto the point over the ledge or through the waterfall."), new MapStage("Carousel", "Half indoor, half outdoor. North route wraps above the point; an outdoor route ends on a tower that overlooks it.", "A teleporter on the tower goes down to ground level; another by the point goes to the north side.")) },
            { "lower-manhattan", new MapGuide("https://marvelrivals.gg/lower-manhattan/", "Apr 3, 2026", new MapStage("Map mechanic", "Every 1.5 to 3 minutes an alarm sounds and a scan shows every player's position, health and ult to both teams. Don't start a flank just before it."), new MapStage("Garden (first choke)", "Two ways in: the arch, or the deli on the left. Attackers take the deli if the arch is held, the arch if defenders sit back at the garden.", "Defenders: tank on the arch, the rest at the fountain covering both entries. Three health packs (deli, parking, left side door)."), new MapStage("Capture point (school)", "Tight inside with hallways and raised spots. Attackers push the middle door together; flankers use the right hallway or the left second floor.", "Defenders take the raised platforms around and behind the point. Health packs: small hallway, left second floor, right lab."), new MapStage("Streets to the end", "First street choke is narrow; the Union Allied building on the side is the attackers' pick route, so defenders watch its windows.", "Jeff statue roundabout and the fortress: fights are on the street, but whoever holds the balconies wins them. The fortress also has cliffs for knock-offs.", "Final area: wide and round with platforms. Attackers enter from several routes at once; defenders keep the high platforms.")) },
            { "midtown", new MapGuide("https://marvelrivals.gg/empire-of-eternal-night-midtown/", "Apr 29, 2025", new MapStage("Leaving the Baxter Building", "Upper floors (from the left spawn door over a sky bridge) give high ground over the street; the window route lets you shoot the payload with cover.", "The center building's ground floor flanks from across the road and becomes the fastest way back after a respawn.", "A small route into a building flanks behind the payload (two health packs). Send divers up high or through the middle for the healers."), new MapStage("Subway station", "Three ways into the station; the structure in the middle opens inside and can be stood on by climbers and flyers.", "A raised platform overlooks the defenders' usual hold; a quieter route next to it goes further round. Defenders can use the same routes to flank."), new MapStage("To the tower and the end", "Attackers can use the old defender respawn route and a raised path to avoid the narrow hallway under fire.", "Outside: fewer flanks. A fallen building makes a ramp (rebuild it to walk through), and a right-side route goes up to a roof or round to another building.", "That right-side route is the divers' way to the defending backline at the final stretch.")) },
            { "museum-of-contemplation", new MapGuide("https://marvelrivals.gg/museum-of-contemplation/", "Jan 31, 2026", new MapStage("First checkpoint", "First choke is the big door right in front of spawn, then a zigzag corridor as a second choke.", "Both have side doors that let mobile attackers get behind defenders. Close-range fights."), new MapStage("Second checkpoint", "Many rooms and side routes; close and mid range still win.", "Defenders: hold the side path with the bridge. It overlooks most entries and is the flankers' favorite way in."), new MapStage("Outside to the end", "Opens up: bridges, tall buildings and a cliff on one side. Range and flyers are stronger here.", "Hold the bridges for the sightlines. Few chokes: expect straight fights all the way to the end.")) },
            { "shin-shibuya", new MapGuide("https://marvelrivals.gg/tokyo-2099-shin-shibuya/", "Apr 29, 2025", new MapStage("Capture point", "Few routes out of spawn: a corridor under the roof, a shop route beside it, and rooftops for flyers only.", "The wall and building by the corridor can be destroyed. Attackers should break it, or the whole team funnels through one narrow corridor.", "Past the choke, routes open to flank the point and the roof defenders like to sit on. Health packs behind the middle building and in the left one."), new MapStage("Streets", "Rooftop/second-floor route from the new attacker spawn, plus a back alley that flanks the corner where defenders usually set up.", "A side building gives a hidden flank to the narrow street with a health pack inside. Defenders like the upper balcony (high ground, own health pack)."), new MapStage("Final push", "A jump pad gives defenders the high balcony again. Attackers can cut through the old defender spawn for a quiet route and flanks.", "The last room has few entries: use both side routes so your team isn't all stuck in one doorway.")) },
            { "spider-islands", new MapGuide("https://marvelrivals.gg/tokyo-2099-spider-islands/", "Apr 29, 2025", new MapStage("First zone", "Three attacker spawn doors: the upper one leads round behind the main route to the usual defense spot at the second bend; the rarely used third goes through the side building straight to it."), new MapStage("Garden", "A water pit beside the main path for knock-offs.", "A quiet back route from the attacker spawn has two ground-level ways in and stairs up to the bridge. A small route through the defenders' first spawn room gets behind their raised platform."), new MapStage("Inside the building", "A jump pad to a raised door reaches the finish and the defenders' spawn: the sneakiest flank (defenders use it the other way).", "A hidden route under the main path ends at a health pack. Defenders: your spawn has three exits, so don't always walk straight at the payload.")) },
            { "symbiotic-surface", new MapGuide("https://marvelrivals.gg/klyntar-symbiotic-surface/", "Apr 29, 2025", new MapStage("Map mechanic", "Symbiote piles you shoot or hit make short-lived bridges, walls or lifts. Walls can cut a route off for a few seconds and trap enemies."), new MapStage("Capture point", "Very open; three spawn doors. Main path, a quieter parallel route, and a long wrap-around that reaches the point from an odd angle.", "The upper route gives high ground over the point, a symbiote bridge to behind it, and a breakable wall with a safe sniper angle on healers."), new MapStage("Inside escort", "Left hallway runs beside the payload; a symbiote there can wall off the link back to the main path.", "An upper balcony over the last room of this section is the high ground. A symbiote at the bottom of the ramp can wall off the whole room for a moment."), new MapStage("Outside to the end", "Main path, a cliffside flank from the new attacker spawn, a sheltered cave under it (health pack, climb back up), and a far-right wrap.", "Defenders: your spawn has side exits and a second door nobody watches. Use them to hit attackers from the sides near the end.")) },
            { "thebes", new MapGuide("https://marvelrivals.gg/thebes/", "Jul 25, 2026", new MapStage("First checkpoint", "A choke right out of spawn that splits three ways: left to a raised room (two health packs), the narrow payload alley, right to a tower (two health packs).", "Lots of cover and side stairs that reach behind the main choke: defenders, watch the stairs for flankers."), new MapStage("Second checkpoint", "Indoor, several levels. Left upper platform is a shortcut behind the payload path: the flank route to watch.", "Right side leads up to the second floor: hold it for high ground over most of the area.", "A launch pad drops you down a slide to a health pack: a quick escape for divers."), new MapStage("Third checkpoint to the end", "Open ground with few platforms: straight team fights.", "Defenders: pull fights to the open left side (away from the payload, next to the cliff).", "Final room: defenders hold the side doors so attackers have to walk the narrow middle.")) },
            { "yggdrasill-path", new MapGuide("https://marvelrivals.gg/yggsgard-yggdrasill-path/", "Apr 29, 2025", new MapStage("Start", "Most attackers use the front door. The side spawn door leads out of the defenders' sightline to spots behind, above and beside them: the safest break.", "Another route next to the payload leads to a balcony right above the defenders (it doubles as a place to heal)."), new MapStage("The choke", "Small but full of routes: a side path with a health pack, and a long route behind the defense that matters early in the push.", "Breakable glass at the start of this section hides a raised walkway: a quiet sniper spot, and a flank for defenders."), new MapStage("Final stretch", "Mostly a straight push round bends: it needs coordination and timed ults.", "Doors right at the start lead down a hallway to a flank exit. Attackers use it to break a hold; defenders use it to get behind.")) },
        };

        // ---- top-down pictures (data\maps2d) ----
        // 1.6.0 (user, MAPS note: "the hell heavens map itself needs to be removed, just a combination of the maps"): these Domination
        // maps' own pictures are their three rounds drawn on top of each other, so they aren't shown. The map shows its rounds instead
        // (each has its own picture). Checked by eye against every picture in data\maps2d on 2026-12-15.
        internal static readonly Dictionary<string, string[]> CombinedMaps = new Dictionary<string, string[]> {
            { "hell-s-heaven", new[] { "Super-Soldier Factory", "Frozen Airfield", "Eldritch Monument" } },
            { "krakoa", new[] { "Cradle", "The Grove", "Carousel" } },
            { "birnin-t-challa", new[] { "Imperial Institute of Science", "Warrior Falls", "Stellar Spaceport" } },
            { "god-quarry", new[] { "Confessional Eternity", "Halls of All-Knowing", "House of Ideas" } },
            { "celestial-husk", new[] { "Celestial Codex", "Celestial Hand", "Celestial Vault" } } };
        static string MapSlug(string name) { return System.Text.RegularExpressions.Regex.Replace((name ?? "").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); }
        static bool IsCombinedPic(string file)
        {
            string b = System.IO.Path.GetFileNameWithoutExtension(file ?? "").ToLowerInvariant();
            return CombinedMaps.Keys.Any(k => b.StartsWith(k + "-"));
        }
        // the rounds of a combined map that have a picture ("Hell's Heaven" -> its 3 rounds), else empty
        static List<Tuple<string, string>> MapRounds(string name)
        {
            string[] rs; var l = new List<Tuple<string, string>>();
            if (!CombinedMaps.TryGetValue(MapSlug(name), out rs)) return l;
            // a round with no Domination layout of its own uses the arcade one (Eldritch Monument = Clone Rumble): the tab says so
            foreach (var r in rs) { var f = Map2D(r); if (f != null) l.Add(Tuple.Create(r + (System.IO.Path.GetFileNameWithoutExtension(f).EndsWith("-domination") ? "" : " (arcade layout)"), f)); }
            return l;
        }
        // the picture for a map, by name ("Arakko" -> maps2d\arakko-convoy.webp), or null (also for the combined pictures above)
        static string Map2D(string name)
        {
            var dir = System.IO.Path.Combine(U.Root, "data", "maps2d");
            if (string.IsNullOrEmpty(name) || !System.IO.Directory.Exists(dir)) return null;
            string slug = MapSlug(name);
            if (CombinedMaps.ContainsKey(slug)) return null;
            return System.IO.Directory.GetFiles(dir, slug + "-*.webp").OrderBy(x => x.Length).FirstOrDefault();
        }
        // 1.4.2 (friend's PC showed no pictures): why the layouts are missing, in plain words, or null when they are all fine.
        // Causes: setting off, no UPDATE yet, download refused/failed (update.py writes data\maps2d\status.json), or Windows
        // can't open .webp (WPF reads them through Windows' own WebP codec, missing on some PCs).
        FrameworkElement MapPicsNote(int rankedMissing)
        {
            var dir = System.IO.Path.Combine(U.Root, "data", "maps2d");
            var files = System.IO.Directory.Exists(dir) ? System.IO.Directory.GetFiles(dir, "*.webp") : new string[0];
            var st = new Dictionary<string, object>();
            try { var f = System.IO.Path.Combine(dir, "status.json"); if (System.IO.File.Exists(f)) st = (js.DeserializeObject(System.IO.File.ReadAllText(f)) as Dictionary<string, object>) ?? st; } catch (Exception ex_) { HookError("maps status.json read", ex_); }
            string state = J.S(st, "state"), err = J.S(st, "error"), head = null, body = null; Action fix = null; string fixText = null;
            if (files.Length > 0 && U.Bmp("maps2d/" + System.IO.Path.GetFileName(files[0]), 64) == null)
            {
                head = "Windows on this PC can't open the map pictures";
                body = "The " + files.Length + " layouts are downloaded, but they are .webp pictures and this copy of Windows has no WebP reader. Install Microsoft's free \"WebP Image Extensions\" from the Microsoft Store, then restart Timestream.";
                fix = () => Open("ms-windows-store://pdp/?ProductId=9PG2DK419DRG"); fixText = "Open microsoft store";
            }
            else if (J.S(cfg, "map_pictures").Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                if (files.Length > 0) return null;
                head = "Map pictures are turned off";
                body = "config.json has \"map_pictures\": \"off\", so Update doesn't download the layouts. Remove that line (or set it to \"on\") and press Update at the top to get them (about 7 MB, once).";
            }
            else if (state == "stopped" || state == "failed")
            {
                if (rankedMissing == 0) return null;
                head = state == "stopped" ? "marvelrivals.gg asked Timestream to slow down" : "The map pictures didn't download";
                body = (state == "stopped" ? "The picture site refused more downloads for now" : "The last try failed") + (err != "" ? " (" + err + ")" : "") + ", on " + At12(J.S(st, "at")) + ". " + J.S(st, "have") + " of the layouts are here. Press Update at the top later to fetch the rest; if it keeps failing, check that a firewall or antivirus isn't blocking static.dotgg.gg.";
                fix = () => UpdateData(); fixText = "Update now";
            }
            else if (files.Length == 0)
            {
                head = "No map pictures yet";
                body = "The top-down layouts aren't part of the download: each PC fetches them itself from marvelrivals.gg when you press Update (about 7 MB, once). Press Update at the top to get them.";
                fix = () => UpdateData(); fixText = "Update now";
            }
            else return null;
            var sp = new StackPanel();
            sp.Children.Add(U.T(head, 14, P.Orange, FontWeights.SemiBold));
            var t = U.T(body, 12.5, P.Text); t.Margin = new Thickness(0, 3, 0, fix != null ? 8 : 0); sp.Children.Add(t);
            if (fix != null) sp.Children.Add(U.Row(U.Button(fixText, fix)));
            return new Border { Child = sp, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 12), CornerRadius = new CornerRadius(8), BorderBrush = P.Orange, BorderThickness = new Thickness(1.5), Background = P.Panel2 };
        }
        static readonly string[] Map2DModes = { "bounty-annihilation-18-vs-18", "avengers-infinity-war", "resource-rumble", "clone-rumble", "doom-match", "blood-hunt", "convergence", "domination", "conquest", "convoy" };
        // file names lose the hyphens the game writes
        static readonly Dictionary<string, string> MapSpelling = new Dictionary<string, string> { { "spider-islands", "Spider-Islands" }, { "shin-shibuya", "Shin-Shibuya" }, { "super-soldier-factory", "Super-Soldier Factory" }, { "halls-of-all-knowing", "Halls of All-Knowing" } };
        static string[] Map2DName(string file)
        {
            string slug = System.IO.Path.GetFileNameWithoutExtension(file), mode = "";
            foreach (var m in Map2DModes) if (slug.EndsWith("-" + m)) { mode = m; slug = slug.Substring(0, slug.Length - m.Length - 1); break; }
            Func<string, string> title = x => string.Join(" ", x.Replace("-s-", "'s-").Split('-').Where(w => w.Length > 0).Select(w => w == "of" || w == "vs" ? w : char.ToUpperInvariant(w[0]) + w.Substring(1)));
            string nm; return new[] { MapSpelling.TryGetValue(slug, out nm) ? nm : title(slug), title(mode).Replace(" 18 vs 18", " 18v18") };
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

        // ---- map viewer: the layout big, with zoom, drag and Timestream's own markers (map-markers.json, shipped) ----
        // Lanes are drawn by Timestream from each layout's floor plan; other markers are placed in the MAPS marker editor.
        // A map with nothing in map-markers.json shows the plain layout.
        
        static readonly Dictionary<string, bool> mapLayers = new Dictionary<string, bool> { { "main", true }, { "flank", true }, { "high", true }, { "hp", true }, { "obj", true }, { "custom", true } };   // 1.6.5 layers
        static double Dn(object v) { try { return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); } catch { return double.NaN; } }
        // Timestream's OWN markers: map-markers.json next to the exe, placed in the marker editor. They ship with the
        // app, so every PC sees the same markers.
        static Dictionary<string, object> ownMarks; static bool ownRead;
        static string OwnMarksPath { get { return System.IO.Path.Combine(U.Root, "map-markers.json"); } }
        static Dictionary<string, object> OwnMarks()
        {
            if (!ownRead)
            {
                ownRead = true;
                try { if (System.IO.File.Exists(OwnMarksPath)) ownMarks = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(System.IO.File.ReadAllText(OwnMarksPath)) as Dictionary<string, object>; }
                catch { ownMarks = null; }
                if (ownMarks == null) ownMarks = new Dictionary<string, object>();
            }
            return ownMarks;
        }
        static void SaveOwnMarks()
        {
            var keep = OwnMarks().Where(kv => !kv.Key.StartsWith("_")).OrderBy(kv => kv.Key).ToList();
            var outd = new Dictionary<string, object> { { "_about", "Timestream's own map markers, placed by hand in the marker editor. Positions are percent of the layout picture (x from the left, y from the top). B/R = blue/red spawn, H = health pack, S = payload start, KA..KC = checkpoints, C/CA/CB = capture points, oa = off angle, hg = high ground, ch = choke, jp = jump pad / portal, bw = breakable wall, ks = pull-off spot ([x, y, \"heroes that can use it\"]); L = lines (m = main lane, f = off lane, o = payload route, b/r = spawn routes)." } };
            foreach (var kv in keep) outd[kv.Key] = kv.Value;
            string txt = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(outd);
            System.IO.File.WriteAllText(OwnMarksPath + ".part", txt); 
            if (System.IO.File.Exists(OwnMarksPath)) System.IO.File.Replace(OwnMarksPath + ".part", OwnMarksPath, null); else System.IO.File.Move(OwnMarksPath + ".part", OwnMarksPath);
        }
        // made-up positions for the self-test and QC pictures only (held in memory, never saved): two health packs, spawns, lanes
        static Dictionary<string, object> TestMarks()
        {
            return new Dictionary<string, object> {
                { "m", new Dictionary<string, object> { { "H", new object[] { new object[] { 30.0, 40.0 }, new object[] { 60.0, 55.0 } } }, { "B", new object[] { new object[] { 80.0, 30.0 } } }, { "R", new object[] { new object[] { 15.0, 45.0 } } }, { "KA", new object[] { new object[] { 45.0, 47.0 } } },
                    { "hg", new object[] { new object[] { 52.0, 35.0 } } }, { "oa", new object[] { new object[] { 38.0, 60.0 } } }, { "ch", new object[] { new object[] { 58.0, 49.0 } } },
                    { "jp", new object[] { new object[] { 70.0, 62.0 } } }, { "bw", new object[] { new object[] { 25.0, 52.0 } } }, { "ks", new object[] { new object[] { 66.0, 28.0, "Angela, Spider-Man, Wolverine" } } } } },
                { "L", new object[] { new object[] { "m", 20.0, 52.0, 35.0, 47.0, 50.0, 50.0, 65.0, 45.0, 80.0, 37.0 }, new object[] { "f", 25.0, 60.0, 45.0, 66.0, 62.0, 62.0, 75.0, 50.0 }, new object[] { "f", 30.0, 35.0, 48.0, 30.0, 68.0, 33.0 } } } };
        }
        // Only Timestream's own markers are drawn, here and on every PC (user, 2026-12-13: "they will look better").
        // The old local overlays.json (marvelrivals.gg's marker positions) is no longer read.
        static object MapOverlay(string file)
        {
            object own = null;
            if (file != null) OwnMarks().TryGetValue(System.IO.Path.GetFileNameWithoutExtension(file), out own);
            if (IsDraft(own)) return null;   // 1.5.0: the 1.4.1 draft lanes are hidden until they're reviewed in the editor
            return own;
        }
        static bool IsDraft(object entry) { return entry != null && J.G(entry, "draft") is bool && (bool)J.G(entry, "draft"); }
        // 1.5.0: players suggest markers in their own file (data\my-markers.json), never over map-markers.json. They show in
        // their editor only (user: nothing shows before review) and go to us with SEND FOR REVIEW.
        static Dictionary<string, object> myMarks; internal static string myMarksTest;   // self-test: a temp file
        static string MyMarksPath { get { return myMarksTest ?? System.IO.Path.Combine(U.Root, "data", "my-markers.json"); } }
        static Dictionary<string, object> MyMarks()
        {
            if (myMarks == null)
            {
                try { if (System.IO.File.Exists(MyMarksPath)) myMarks = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(System.IO.File.ReadAllText(MyMarksPath)) as Dictionary<string, object>; }
                catch { myMarks = null; }
                if (myMarks == null) myMarks = new Dictionary<string, object>();
            }
            return myMarks;
        }
        static void SaveMyMarks()
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MyMarksPath));
            // REVIEW-1.6 MNW 5: write a temp file and swap it in (keeping a .bak), so a crash mid-save can't wipe the markers
            string tmp = MyMarksPath + ".tmp";
            System.IO.File.WriteAllText(tmp, new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(MyMarks()));
            if (System.IO.File.Exists(MyMarksPath)) System.IO.File.Replace(tmp, MyMarksPath, MyMarksPath + ".bak"); else System.IO.File.Move(tmp, MyMarksPath);
        }
        // 1.6.8 Phase 7 bundles (Bundles.cs): your markers file, read and written through the same code as EDIT MARKERS
        Dictionary<string, object> MyMarksAll() { return MyMarks(); }
        static string MyMarksFile { get { return MyMarksPath; } }
        void SaveMyMarksAll() { SaveMyMarks(); }
        void ReloadMyMarks() { myMarks = null; }
        static bool MapsPageMarksTest() { return myMarksTest != null; }   // self-test: a temp markers file is in use
        // 1.5.0 clean view (user picked "bold overlay"): the layout picture dimmed, a soft grid, team colour round each
        // spawn and Timestream's markers drawn bolder on top. Nothing new is made from the picture itself.
        static bool mapClean;
        static string KindName(string k)
        {
            var sk = SpotKind(k); if (sk != null) return sk[1];
            var t = MarkerTools.FirstOrDefault(x => x[0] == k); return t != null ? t[1].Replace(" (line)", "") : k;
        }
        // 1.6.5 (user): six layers. Main = main lane, spawns and the routes out of them; Flank = off lanes and off angles;
        // High Ground = high ground and jump pads/portals; Health/Utility = health packs and breakable walls; Objective/Hazard =
        // the objective, payload route, chokes and pull-off spots; Custom = the markers YOU placed with EDIT MARKERS (data\my-markers.json).
        static readonly string[][] MapLayerInfo = {
            new[] { "main", "Main", "#7FDBFF", "#BFEFFF" },
            new[] { "flank", "Flank", "#C9A2FF", "" },
            new[] { "high", "High ground", "#4FC3F7", "" },
            new[] { "hp", "Health / utility", "#46C46E", "" },
            new[] { "obj", "Objective / hazard", "#E9BE62", "#E9A34E" },
            new[] { "custom", "Custom (yours)", "#F1D08A", "" },
        };
        internal static string LayerOf(string k)
        {
            switch (k)
            {
                case "m": case "B": case "R": case "P": case "b": case "r": case "w": return "main";
                case "f": case "oa": return "flank";
                case "hg": case "jp": return "high";
                case "H": case "bw": return "hp";
                default: return "obj";   // S, K*, C*, o (payload route), ch (choke), ks (pull-off)
            }
        }
        // 1.4.2 marker kinds (map review item): code, name, colour, glyph, layer, what it means (tooltip)
        static readonly string[][] SpotKinds = {
            new[] { "oa", "Off angle", "#E9A34E", "∠", "flank", "Off angle: hit the point or payload from the side, out of the main fight's line of fire." },
            new[] { "hg", "High ground", "#4FC3F7", "▲", "high", "High ground: see and shoot down onto the fight; harder to reach for ground heroes." },
            new[] { "ch", "Choke", "#FF6B70", "⋈", "obj", "Choke: a narrow way in. Area damage and crowd control are strongest here." },
            new[] { "jp", "Jump pad / portal", "#B388FF", "↑", "high", "Jump pad or portal: a fast way up or across." },
            new[] { "bw", "Breakable wall", "#BCAAA4", "▦", "hp", "Breakable wall: shoot it to open a new path or sightline." },
            new[] { "ks", "Pull-off spot", "#E0A046", "☠", "obj", "Pull-off spot: a ledge or pit where a grab, pull or knockback throws someone off the map for an instant kill." } };
        static string[] SpotKind(string code) { return SpotKinds.FirstOrDefault(x => x[0] == code); }
        static string mapHero = "";   // viewer filter for pull-off spots: "" = every hero
        static Brush Hex(string c, byte a = 255) { var col = (Color)ColorConverter.ConvertFromString(c); col.A = a; var b = new SolidColorBrush(col); b.Freeze(); return b; }
        static System.Windows.Shapes.Polygon HexShape(double r, Brush fill, Brush stroke, double th)
        {
            var pg = new System.Windows.Shapes.Polygon { Fill = fill, Stroke = stroke, StrokeThickness = th, StrokeLineJoin = PenLineJoin.Round };
            for (int i = 0; i < 6; i++) { double a = Math.PI / 3 * i + Math.PI / 6; pg.Points.Add(new Point(r + r * Math.Cos(a), r + r * Math.Sin(a))); }
            pg.Width = 2 * r; pg.Height = 2 * r; return pg;
        }

        // the viewer for one layout picture; null when the picture can't be read
        FrameworkElement MapViewer(string file, string name, double height)
        {
            if (U.Bmp("maps2d/" + System.IO.Path.GetFileName(file), 2048) == null) return null;
            var outer = new StackPanel();
            MapViewerInto(outer, file, name, height, false);
            return outer;
        }
        // the marker editor is for whoever maintains map-markers.json: config "marker_editor": true
        bool MarkerEditor { get { return J.G(cfg, "marker_editor") is bool && (bool)J.G(cfg, "marker_editor"); } }
        static readonly string[][] MarkerTools = {
            new[] { "B", "Blue spawn" }, new[] { "R", "Red spawn" }, new[] { "H", "Health pack" }, new[] { "S", "Payload start" },
            new[] { "KA", "Checkpoint A" }, new[] { "KB", "Checkpoint B" }, new[] { "KC", "Checkpoint C" },
            new[] { "C", "Capture point" }, new[] { "CA", "Point A" }, new[] { "CB", "Point B" },
            new[] { "oa", "Off angle" }, new[] { "hg", "High ground" }, new[] { "ch", "Choke" }, new[] { "jp", "Jump pad / portal" }, new[] { "bw", "Breakable wall" }, new[] { "ks", "Pull-off spot" },
            new[] { "m", "Main lane (line)" }, new[] { "f", "Off lane (line)" }, new[] { "o", "Payload route (line)" }, new[] { "b", "Blue spawn route (line)" }, new[] { "r", "Red spawn route (line)" }, new[] { "x", "Erase" } };
        static string markerTool = "H";

        // ---- 1.6.5 tactical pathing / rotations per phase. Timestream ships no map plans (no allowed source publishes them, and none are
        // made up): each phase has a box for YOUR route and rotation, kept in data\my-markers.json under "_notes" -> map -> phase.
        internal static string NoLayoutText(string map) { return "No public layout picture for " + map + " yet: marvelrivals.gg hasn't published one, and no other allowed source has it. It appears here on the first update after it does. Your pathing notes for each phase work already."; }
        // 1.6.6: modes that are never ranked (18v18, arcade, events): labelled as such in "Every map", in their own block after the ranked modes
        internal static bool RankedMode(string mode) { return mode == "Domination" || mode == "Convoy" || mode == "Convergence"; }
        internal static string ModeLabel(string mode) { return (mode ?? "").ToUpperInvariant().Replace(" 18 VS 18", " · 18v18").Replace(" 18V18", " · 18v18"); }
        internal static string[] MapPhases(string slug)
        {
            if (slug.EndsWith("-convoy")) return new[] { "Attack: to checkpoint A", "Attack: A to B", "Attack: final push", "Defense: first hold", "Defense: fall back and retake" };
            if (slug.EndsWith("-convergence")) return new[] { "Attack: take the point", "Attack: escort the payload", "Defense: hold the point", "Defense: stop the payload" };
            if (slug.EndsWith("-domination")) return new[] { "Opening: who gets there first", "Holding the point", "Retaking the point", "Between rounds: what changes" };
            return new[] { "Opening", "Mid-fight rotation", "Retake" };
        }
        bool pathOpen;
        UIElement MapPathNotes(string slug)
        {
            var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Tag = "maps:pathing" };
            var notes = J.G(J.G(MyMarks(), "_notes"), slug);
            int filled = MapPhases(slug).Count(ph => J.S(notes, ph) != "");
            var hdr = U.Row(U.T((pathOpen ? "▾" : "▸") + " PATHING & ROTATIONS", 12.5, P.Orange, FontWeights.Bold), U.T("   " + (filled > 0 ? filled + " of " + MapPhases(slug).Length + " phases planned" : "your route for each phase, in your own words"), 11.5, P.Dim2));
            box.Children.Add(hdr);
            U.Click(hdr, () => { pathOpen = !pathOpen; var parent = box.Parent as Panel; if (parent != null) { int i = parent.Children.IndexOf(box); parent.Children.RemoveAt(i); parent.Children.Insert(i, MapPathNotes(slug)); } });
            if (!pathOpen) return box;
            foreach (var ph in MapPhases(slug))
            {
                string phase = ph;
                var lab = U.T(phase, 12, P.Dim, FontWeights.SemiBold); lab.Margin = new Thickness(0, 8, 0, 2); box.Children.Add(lab);
                var tb = new TextBox { Text = J.S(notes, phase), FontSize = 13, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 44, ToolTip = "Where you walk, where you fight from, when you rotate. Saved when you leave the box." };
                tb.LostKeyboardFocus += (o, e) => SaveMapNote(slug, phase, tb.Text);
                box.Children.Add(U.Field(tb));
            }
            var hn = U.T("Only on this PC. Timestream doesn't write these for you: they're your plan, from your own games and reviews.", 11.5, P.Dim2); hn.TextWrapping = TextWrapping.Wrap; hn.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(hn);
            return box;
        }
        void SaveMapNote(string slug, string phase, string text)
        {
            try
            {
                var all = MyMarks();
                object nObj; if (!all.TryGetValue("_notes", out nObj) || !(nObj is Dictionary<string, object>)) { nObj = new Dictionary<string, object>(); all["_notes"] = nObj; }
                var byMap = (Dictionary<string, object>)nObj;
                object mObj; if (!byMap.TryGetValue(slug, out mObj) || !(mObj is Dictionary<string, object>)) { mObj = new Dictionary<string, object>(); byMap[slug] = mObj; }
                var m = (Dictionary<string, object>)mObj;
                string t = (text ?? "").Trim(); if (J.S(m, phase) == t) return;
                if (t == "") m.Remove(phase); else m[phase] = t;
                SaveMyMarks();
            }
            catch (Exception ex) { HookError("map note save", ex); }
        }
        static string killHeroes = "Angela, Spider-Man, Wolverine";

        void MapViewerInto(StackPanel outer, string file, string name, double height, bool editing)
        {
            outer.Children.Clear();
            var bmp = U.Bmp("maps2d/" + System.IO.Path.GetFileName(file), 2048);
            if (bmp == null) return;
            string slug = System.IO.Path.GetFileNameWithoutExtension(file);
            bool own = OwnMarks().ContainsKey(slug);
            bool mine = editing && !MarkerEditor;   // a player's suggestions: their own file, starting from Timestream's markers
            var ov = !editing ? MapOverlay(file) : mine ? (MyMarks().ContainsKey(slug) ? MyMarks()[slug] : MapOverlay(file)) : (own ? OwnMarks()[slug] : null);   // editing never starts from the DotGG copy
            bool draftHere = editing && !mine && own && IsDraft(OwnMarks()[slug]);
            double iw = bmp.PixelWidth, ih = bmp.PixelHeight;
            var img = new Image { Source = bmp, Width = iw, Height = ih, Stretch = Stretch.Fill, Opacity = mapClean && !editing ? 0.38 : 1 };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var mt = new MatrixTransform();
            var world = new Canvas { Width = iw, Height = ih, RenderTransform = mt, IsHitTestVisible = false };
            world.Children.Add(img);
            var marks = new Canvas();
            var host = new Grid { Height = height, ClipToBounds = true, Background = Hex("#0B0E16"), Cursor = System.Windows.Input.Cursors.SizeAll };
            var under = new Canvas(); under.Children.Add(world);
            host.Children.Add(under); host.Children.Add(marks);

            // what to draw, in picture percent
            var pts = new List<Tuple<string, double, double>>();
            var ptNote = new Dictionary<Tuple<string, double, double>, string>();   // pull-off spots: which heroes can use it
            var lines = new List<Tuple<string, List<Point>>>();
            if (ov != null)
            {
                var m = J.G(ov, "m") as Dictionary<string, object>;
                if (m != null) foreach (var kv in m) foreach (var p in J.Arr(kv.Value)) { var a = J.Arr(p); if (a.Length >= 2) { var t = Tuple.Create(kv.Key, Dn(a[0]), Dn(a[1])); pts.Add(t); if (a.Length >= 3) ptNote[t] = Convert.ToString(a[2]); } }
                foreach (var l in J.A(ov, "L"))
                {
                    var a = J.Arr(l); if (a.Length < 5) continue;
                    var ps = new List<Point>(); for (int i = 1; i + 1 < a.Length; i += 2) ps.Add(new Point(Dn(a[i]), Dn(a[i + 1])));
                    lines.Add(Tuple.Create(Convert.ToString(a[0]), ps));
                }
            }
            Func<string, string> layerOf = LayerOf;
            // 1.6.5 Custom layer: the markers in YOUR my-markers.json that Timestream's own set doesn't have (any player, no review needed to see them)
            var customPts = new HashSet<Tuple<string, double, double>>(); var customLines = new HashSet<Tuple<string, List<Point>>>();
            object myOv;
            if (!editing && MyMarks().TryGetValue(slug, out myOv) && myOv is Dictionary<string, object>)
            {
                var m2 = J.G(myOv, "m") as Dictionary<string, object>;
                if (m2 != null) foreach (var kv in m2) foreach (var p in J.Arr(kv.Value)) { var a = J.Arr(p); if (a.Length < 2) continue; var t = Tuple.Create(kv.Key, Dn(a[0]), Dn(a[1])); if (!pts.Contains(t)) { pts.Add(t); customPts.Add(t); } }
                foreach (var l in J.A(myOv, "L"))
                {
                    var a = J.Arr(l); if (a.Length < 5) continue;
                    var ps = new List<Point>(); for (int i = 1; i + 1 < a.Length; i += 2) ps.Add(new Point(Dn(a[i]), Dn(a[i + 1])));
                    if (lines.Any(x => x.Item1 == Convert.ToString(a[0]) && x.Item2.SequenceEqual(ps))) continue;
                    var tl = Tuple.Create(Convert.ToString(a[0]), ps); lines.Add(tl); customLines.Add(tl);
                }
            }
            Func<Tuple<string, double, double>, string> layP = q => customPts.Contains(q) ? "custom" : layerOf(q.Item1);
            Func<Tuple<string, List<Point>>, string> layL = q => customLines.Contains(q) ? "custom" : layerOf(q.Item1);
            var present = new HashSet<string>(pts.Select(layP).Concat(lines.Select(layL)));
            var callout = U.T("", 12.5, P.Text); callout.TextWrapping = TextWrapping.Wrap; callout.Tag = "maps:callout";

            Func<Tuple<string, double, double>, bool> forHero = q => { if (q.Item1 != "ks" || mapHero == "" || editing) return true; string n0; return !ptNote.TryGetValue(q, out n0) || n0.IndexOf(mapHero, StringComparison.OrdinalIgnoreCase) >= 0; };
            List<Point> curLine = null; string curCol = null;
            double s = 1, ox = 0, oy = 0, sMin = 1; bool userMoved = false;
            Action redraw = () =>
            {
                marks.Children.Clear();
                bool clean = mapClean && !editing;
                double k = Math.Max(1, Math.Min(1.5, Math.Sqrt(s / sMin))) * (clean ? 1.25 : 1);
                Func<double, double, Point> at = (px, py) => new Point(px / 100 * iw * s + ox, py / 100 * ih * s + oy);
                if (clean)
                {
                    // the picture's edge, a soft 5% grid (brighter every 25%), team colour round each spawn
                    Point a0 = at(0, 0), a1 = at(100, 100);
                    for (int gi = 5; gi < 100; gi += 5)
                    {
                        byte al = (byte)(gi % 25 == 0 ? 0x26 : 0x12);
                        Point gx = at(gi, 0), gy = at(0, gi);
                        marks.Children.Add(new System.Windows.Shapes.Line { X1 = gx.X, Y1 = a0.Y, X2 = gx.X, Y2 = a1.Y, Stroke = Hex("#FFFFFF", al), StrokeThickness = 1, IsHitTestVisible = false });
                        marks.Children.Add(new System.Windows.Shapes.Line { X1 = a0.X, Y1 = gy.Y, X2 = a1.X, Y2 = gy.Y, Stroke = Hex("#FFFFFF", al), StrokeThickness = 1, IsHitTestVisible = false });
                    }
                    var edge = new System.Windows.Shapes.Rectangle { Width = Math.Max(1, a1.X - a0.X), Height = Math.Max(1, a1.Y - a0.Y), Stroke = Hex("#FFFFFF", 0x40), StrokeThickness = 1.5, RadiusX = 6, RadiusY = 6, IsHitTestVisible = false };
                    Canvas.SetLeft(edge, a0.X); Canvas.SetTop(edge, a0.Y); marks.Children.Add(edge);
                    foreach (var sp0 in pts.Where(q => q.Item1 == "B" || q.Item1 == "R"))
                    {
                        var col = (Color)ColorConverter.ConvertFromString(sp0.Item1 == "B" ? "#3E8EF7" : "#E5484D");
                        double gr = Math.Max(30, iw * s * 0.09); var c0 = at(sp0.Item2, sp0.Item3);
                        var rg = new RadialGradientBrush(Color.FromArgb(0x70, col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B));
                        var glow = new System.Windows.Shapes.Ellipse { Width = 2 * gr, Height = 2 * gr, Fill = rg, IsHitTestVisible = false };
                        Canvas.SetLeft(glow, c0.X - gr); Canvas.SetTop(glow, c0.Y - gr); marks.Children.Add(glow);
                    }
                }
                // lanes under everything: the main lane is a soft band as wide as a corridor (it grows with the zoom), off lanes a dashed path
                foreach (var ln in lines.Where(l => l.Item1 == "m" || l.Item1 == "f").OrderBy(l => l.Item1 == "m" ? 0 : 1))
                {
                    bool on; if (!editing && (!mapLayers.TryGetValue(layL(ln), out on) || !on)) continue;
                    var pc = new PointCollection(ln.Item2.Select(p => at(p.X, p.Y)));
                    if (ln.Item1 == "m")
                    {
                        double band = Math.Max(12, Math.Min(90, iw * s * 0.018));
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#7FDBFF", (byte)(clean ? 0x50 : 0x30)), StrokeThickness = band, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#BFEFFF", 0xD0), StrokeThickness = 2 * k, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false, ToolTip = "Main lane" });
                    }
                    else
                    {
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#000000", 0x80), StrokeThickness = 4.5 * k, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#C9A2FF"), StrokeThickness = 2.5 * k, StrokeDashArray = new DoubleCollection { 3, 2 }, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                    }
                }
                foreach (var ln in lines.Where(l => l.Item1 != "m" && l.Item1 != "f"))
                {
                    string lay = layL(ln); bool on; if (!editing && (!mapLayers.TryGetValue(lay, out on) || !on)) continue;
                    var pc = new PointCollection(ln.Item2.Select(p => at(p.X, p.Y)));
                    if (ln.Item1 == "o")
                    {
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#E9A34E", 0x48), StrokeThickness = 10 * k, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#FFB347"), StrokeThickness = 3 * k, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false });
                    }
                    else
                    {
                        string c = ln.Item1 == "b" ? "#5AA2FF" : ln.Item1 == "r" ? "#FF6B70" : "#FFFFFF";
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex("#000000", 0x90), StrokeThickness = 4, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                        marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc, Stroke = Hex(c, 0xE6), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 2 }, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
                    }
                }
                if (curLine != null && curLine.Count > 0)
                {
                    var pc2 = new PointCollection(curLine.Select(p => at(p.X, p.Y)));
                    marks.Children.Add(new System.Windows.Shapes.Polyline { Points = pc2, Stroke = Hex("#FFFFFF"), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 1, 1 }, IsHitTestVisible = false });
                    foreach (var q in pc2) { var d = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Hex("#FFFFFF"), IsHitTestVisible = false }; Canvas.SetLeft(d, q.X - 3.5); Canvas.SetTop(d, q.Y - 3.5); marks.Children.Add(d); }
                }
                // health packs first, objectives on top
                foreach (var p in pts.OrderBy(x => x.Item1 == "H" ? 0 : SpotKind(x.Item1) != null ? 1 : x.Item1 == "B" || x.Item1 == "R" || x.Item1 == "P" ? 2 : 3))
                {
                    string kd = p.Item1, lay = layP(p); bool on; if (!editing && (!mapLayers.TryGetValue(lay, out on) || !on)) continue;
                    if (!forHero(p)) continue;
                    var c = at(p.Item2, p.Item3); FrameworkElement el; string tip;
                    var sk = SpotKind(kd);
                    if (sk != null)
                    {
                        double r = 9 * k; var g = new Grid { Width = 2 * r, Height = 2 * r };
                        if (kd == "ks") g.Children.Add(HexShape(r - 1, Hex("#0C111A", 0xE0), Hex(sk[2]), 2));
                        else g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Hex("#0C111A", 0xD8), Stroke = Hex(sk[2]), StrokeThickness = 1.8 });
                        g.Children.Add(new TextBlock { Text = sk[3], Foreground = Hex(sk[2]), FontFamily = new FontFamily("Segoe UI Symbol"), FontWeight = FontWeights.Bold, FontSize = 10.5 * k, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                        string who; ptNote.TryGetValue(p, out who);
                        el = g; tip = sk[5] + (kd == "ks" && !string.IsNullOrEmpty(who) ? "\nWorks for: " + who : "");
                    }
                    else if (kd == "H")
                    {
                        double r = 7.5 * k; var g = new Grid { Width = 2 * r, Height = 2 * r };
                        g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Hex("#0C111A", 0xD8), Stroke = Hex("#46C46E"), StrokeThickness = 1.5 });
                        g.Children.Add(new TextBlock { Text = "+", Foreground = Hex("#5BE08A"), FontWeight = FontWeights.Bold, FontSize = 12 * k, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2 * k, 0, 0) });
                        el = g; tip = "Health pack";
                    }
                    else if (kd == "B" || kd == "R" || kd == "P")
                    {
                        string col = kd == "B" ? "#3E8EF7" : kd == "R" ? "#E5484D" : "#E8ECF4";
                        double r = 11 * k; var g = new Grid { Width = 2 * r, Height = 2 * r };
                        g.Children.Add(HexShape(r - 1, Hex("#0C111A", 0xD8), Hex(col), 2));
                        g.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7 * k, Height = 7 * k, Fill = Hex(col) });
                        el = g; tip = kd == "B" ? "Blue team spawn" : kd == "R" ? "Red team spawn" : "Spawn";
                    }
                    else if (kd == "S")
                    {
                        double r = 8 * k; var g = new Grid { Width = 2 * r, Height = 2 * r };
                        g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Hex("#E9A34E"), Stroke = Hex("#0C111A"), StrokeThickness = 2 });
                        g.Children.Add(new TextBlock { Text = "▶", Foreground = Hex("#0C111A"), FontSize = 8 * k, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1.5, 0, 0, 0) });
                        el = g; tip = "Payload start";
                    }
                    else
                    {
                        string letter = kd.Length == 2 ? kd.Substring(1) : "";
                        double r = 13 * k; var g = new Grid { Width = 2 * r, Height = 2 * r };
                        g.Children.Add(HexShape(r - 1, Hex("#E9BE62"), Hex("#0C111A"), 2));
                        if (letter != "") g.Children.Add(new TextBlock { Text = letter, Foreground = Hex("#0C111A"), FontWeight = FontWeights.Black, FontSize = 12.5 * k, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                        else g.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8 * k, Height = 8 * k, Fill = Hex("#0C111A") });
                        el = g; tip = kd.StartsWith("K") ? "Checkpoint " + letter : letter != "" ? "Capture point " + letter : "Capture point";
                    }
                    if (lay == "custom") tip += " (yours)";
                    el.ToolTip = tip;
                    if (!editing)
                    {   // 1.6.5 clickable callouts: the marker's meaning stays under the map
                        string tipC = tip, layName = (MapLayerInfo.FirstOrDefault(x => x[0] == lay) ?? new[] { "", lay })[1];
                        el.Cursor = System.Windows.Input.Cursors.Hand;
                        el.MouseLeftButtonUp += (o, e) => { callout.Text = "● " + layName.ToUpperInvariant() + ":  " + tipC.Replace("\n", "  ·  "); e.Handled = true; };
                    }
                    Canvas.SetLeft(el, c.X - el.Width / 2); Canvas.SetTop(el, c.Y - el.Height / 2);
                    marks.Children.Add(el);
                }
            };
            Action apply = () =>
            {
                double W = host.ActualWidth, H = host.ActualHeight; if (W <= 0 || H <= 0) return;
                s = Math.Max(sMin, Math.Min(sMin * 8, s));
                ox = iw * s <= W ? (W - iw * s) / 2 : Math.Max(W - iw * s, Math.Min(0, ox));
                oy = ih * s <= H ? (H - ih * s) / 2 : Math.Max(H - ih * s, Math.Min(0, oy));
                mt.Matrix = new Matrix(s, 0, 0, s, ox, oy);
                redraw();
            };
            Action fit = () =>
            {
                double W = host.ActualWidth, H = host.ActualHeight; if (W <= 0 || H <= 0) return;
                sMin = Math.Min(W / iw, H / ih); s = sMin; userMoved = false; apply();
            };
            Action<double, Point> zoomAt = (f, p) =>
            {
                double ns = Math.Max(sMin, Math.Min(sMin * 8, s * f));
                ox = p.X - (p.X - ox) * ns / s; oy = p.Y - (p.Y - oy) * ns / s; s = ns; userMoved = true; apply();
            };
            host.SizeChanged += (o, e) => { double W = host.ActualWidth, H = host.ActualHeight; if (W <= 0 || H <= 0) return; double ms = Math.Min(W / iw, H / ih); if (!userMoved) { sMin = ms; s = ms; apply(); } else { s = s / sMin * ms; sMin = ms; apply(); } };
            // Ctrl + wheel zooms (a plain wheel keeps scrolling the page); double-click zooms in; drag moves
            host.PreviewMouseWheel += (o, e) =>
            {
                if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0) return;
                zoomAt(e.Delta > 0 ? 1.25 : 0.8, e.GetPosition(host)); e.Handled = true;
            };
            Point? drag = null; Point down = new Point();
            // editing: save the markers as they are now (the whole map's entry in map-markers.json)
            Action saveOwn = () =>
            {
                var m = new Dictionary<string, object>();
                foreach (var g in pts.GroupBy(x => x.Item1)) m[g.Key] = g.Select(x => { string n0; return ptNote.TryGetValue(x, out n0) && n0 != "" ? new object[] { Math.Round(x.Item2, 1), Math.Round(x.Item3, 1), n0 } : new object[] { Math.Round(x.Item2, 1), Math.Round(x.Item3, 1) }; }).ToArray();
                var L = lines.Select(l => (object)new object[] { l.Item1 }.Concat(l.Item2.SelectMany(q => new object[] { Math.Round(q.X, 1), Math.Round(q.Y, 1) })).ToArray()).ToArray();
                var entry = new Dictionary<string, object> { { "a", Math.Round(iw / ih, 4) }, { "m", m }, { "L", L } };
                if (mine)
                {
                    MyMarks()[slug] = entry;
                    try { SaveMyMarks(); SetStatus("Your markers for " + name + " are saved on this PC. Press Send for review when they're ready."); } catch (Exception ex) { SetStatus("Couldn't save your markers: " + ex.Message); }
                    return;
                }
                OwnMarks()[slug] = entry;   // saving a draft map makes it real (the "draft" flag is not kept)
                try { SaveOwnMarks(); SetStatus("Markers saved for " + name); } catch (Exception ex) { SetStatus("Couldn't save the markers: " + ex.Message); }
            };
            Action finishLine = () =>
            {
                if (curLine != null && curLine.Count >= 2) { lines.Add(Tuple.Create(curCol, curLine)); saveOwn(); }
                curLine = null; redraw();
            };
            Action<Point> placeAt = sp0 =>
            {
                double px = (sp0.X - ox) / (iw * s) * 100, py = (sp0.Y - oy) / (ih * s) * 100;
                if (px < 0 || py < 0 || px > 100 || py > 100) return;
                if (markerTool == "x")
                {
                    Func<double, double, double> dist = (qx, qy) => { var a = new Point(qx / 100 * iw * s + ox, qy / 100 * ih * s + oy); return (a - sp0).Length; };
                    var near = pts.OrderBy(q => dist(q.Item2, q.Item3)).FirstOrDefault();
                    if (near != null && dist(near.Item2, near.Item3) < 16) { pts.Remove(near); ptNote.Remove(near); }
                    else { var nl = lines.FirstOrDefault(l => l.Item2.Any(q => dist(q.X, q.Y) < 12)); if (nl != null) lines.Remove(nl); else return; }
                    saveOwn(); redraw(); return;
                }
                if (markerTool.Length == 1 && "obrmf".Contains(markerTool))
                {
                    if (curLine == null || curCol != markerTool) { curLine = new List<Point>(); curCol = markerTool; }
                    curLine.Add(new Point(px, py)); redraw(); return;
                }
                if (markerTool.StartsWith("K") || markerTool == "S" || markerTool.StartsWith("C") && markerTool.Length == 2) pts.RemoveAll(q => q.Item1 == markerTool);   // one of each
                var np = Tuple.Create(markerTool, px, py); pts.Add(np);
                if (markerTool == "ks" && killHeroes.Trim() != "") ptNote[np] = killHeroes.Trim();
                saveOwn(); redraw();
            };
            host.MouseLeftButtonDown += (o, e) =>
            {
                if (e.ClickCount == 2 && editing && curLine != null) { finishLine(); e.Handled = true; return; }
                if (e.ClickCount == 2 && !editing) { zoomAt(1.8, e.GetPosition(host)); e.Handled = true; return; }
                drag = e.GetPosition(host); down = drag.Value; host.CaptureMouse(); e.Handled = true;
            };
            host.MouseMove += (o, e) =>
            {
                if (drag == null || !host.IsMouseCaptured) return;
                var p = e.GetPosition(host); ox += p.X - drag.Value.X; oy += p.Y - drag.Value.Y; drag = p; userMoved = true; apply();
            };
            host.MouseLeftButtonUp += (o, e) =>
            {
                var up = e.GetPosition(host); bool click = drag != null && (up - down).Length < 4;
                drag = null; host.ReleaseMouseCapture();
                if (editing && click) placeAt(up);
            };
            host.LostMouseCapture += (o, e) => { drag = null; };
            // 1.5.0: right-click a spot (or a marker) to say something's off there
            Func<Point, string> nearName = sp0 =>
            {
                Func<double, double, double> dist = (qx, qy) => { var a = new Point(qx / 100 * iw * s + ox, qy / 100 * ih * s + oy); return (a - sp0).Length; };
                var near = pts.OrderBy(q => dist(q.Item2, q.Item3)).FirstOrDefault();
                if (near != null && dist(near.Item2, near.Item3) < 16) return KindName(near.Item1);
                var nl = lines.FirstOrDefault(l => l.Item2.Any(q => dist(q.X, q.Y) < 12)); return nl != null ? KindName(nl.Item1) : "";
            };
            host.MouseRightButtonUp += (o, e) =>
            {
                if (editing) return;
                var p = e.GetPosition(host); double px = (p.X - ox) / (iw * s) * 100, py = (p.Y - oy) / (ih * s) * 100;
                if (px < 0 || py < 0 || px > 100 || py > 100) return;
                e.Handled = true; ShowMapFeedback(name, Math.Round(px, 1), Math.Round(py, 1), nearName(p));
            };

            // zoom buttons, bottom right like a map app
            var btns = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 10, 10) };
            Action<string, string, Action> btn = (glyph, tipText, act) =>
            {
                var t = new TextBlock { Text = glyph, Foreground = P.Text, FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) };
                var b = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = Hex("#141824", 0xE8), BorderBrush = P.Line, BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0), Child = t, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tipText };
                b.MouseEnter += (o, e) => b.BorderBrush = P.Yellow; b.MouseLeave += (o, e) => b.BorderBrush = P.Line;
                b.MouseLeftButtonDown += (o, e) => e.Handled = true;
                b.MouseLeftButtonUp += (o, e) => { act(); e.Handled = true; };
                btns.Children.Add(b);
            };
            btn("+", "Zoom in (or Ctrl + scroll, or double-click the map)", () => zoomAt(1.4, new Point(host.ActualWidth / 2, host.ActualHeight / 2)));
            btn("−", "Zoom out", () => zoomAt(1 / 1.4, new Point(host.ActualWidth / 2, host.ActualHeight / 2)));
            btn("⤢", "Fit the whole map", () => fit());
            btn("⧉", "Open the picture full size", () => Open(file));
            host.Children.Add(btns);

            var frame = new Border { Child = host, CornerRadius = new CornerRadius(10), BorderBrush = P.Line, BorderThickness = new Thickness(1), Background = Hex("#0B0E16") };
            frame.Clip = null;
            if (editing)
            {
                var tw0 = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                var tipE = U.T(mine ? "SUGGEST MARKERS · " + name + ": pick a marker, click the map to place it (lines: click each bend, double-click to finish). Saved on this PC as you go, in your own file. They show only here in your editor until we've checked them and added them to a Timestream update: press Send for review when they're ready. Only the markers and your note are sent."
                    : "MARKER EDITOR · " + name + ": pick a marker, click the map to place it. Lines: click each bend, double-click to finish. Saved to map-markers.json as you go (it ships with Timestream). Place them from what you know in game." + (draftHere ? " These are the 1.4.1 DRAFT lanes, hidden from players: erase or redraw them; once you change anything, this map's markers show to everyone." : ""), 12, P.Orange, FontWeights.SemiBold);
                tipE.TextWrapping = TextWrapping.Wrap; tipE.Margin = new Thickness(0, 0, 0, 6); outer.Children.Add(tipE);
                var toolBs = new List<Tuple<string, Border>>();
                Action paintTools = () => { foreach (var t in toolBs) { bool on = t.Item1 == markerTool; t.Item2.Background = on ? P.Sel : P.Panel2; ((TextBlock)t.Item2.Child).Foreground = on ? P.Text : P.Text; } };
                foreach (var t in MarkerTools)
                {
                    string k = t[0];
                    var b = new Border { Child = U.T(t[1], 11.5, P.Text, FontWeights.SemiBold), Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 4), CornerRadius = new CornerRadius(6), BorderBrush = P.Line, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand };
                    b.MouseLeftButtonUp += (o, e) => { if (curLine != null) finishLine(); markerTool = k; paintTools(); };
                    toolBs.Add(Tuple.Create(k, b)); tw0.Children.Add(b);
                }
                paintTools();
                var khBox = new TextBox { Text = killHeroes, Width = 260, Margin = new Thickness(8, 0, 0, 4), Background = P.Panel2, Foreground = P.Text, BorderBrush = P.Line, Padding = new Thickness(6, 3, 6, 3), ToolTip = "Heroes that can use the next pull-off spot you place (comma-separated), e.g. Angela, Spider-Man, Wolverine" };
                khBox.TextChanged += (o, e) => killHeroes = khBox.Text;
                tw0.Children.Add(U.T("  Pull-off spot works for:", 11.5, P.Dim)); tw0.Children.Add(khBox);
                var doneB = U.Button("Done", () => { if (curLine != null) finishLine(); MapViewerInto(outer, file, name, height, false); });
                doneB.Margin = new Thickness(8, 0, 0, 4); tw0.Children.Add(doneB);
                if (mine)
                {
                    var sendB = U.Button("Send for review", () => { if (curLine != null) finishLine(); object me; MyMarks().TryGetValue(slug, out me); SendMarkersForReview(name, slug, me); }, true);
                    sendB.Margin = new Thickness(8, 0, 0, 4); sendB.Tag = "markers:send"; tw0.Children.Add(sendB);
                }
                outer.Children.Add(tw0);
            }
            // layers: the legend doubles as the switches
            if (!editing)
            {
                var lw = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                foreach (var li in MapLayerInfo.Where(x => present.Contains(x[0])))
                {
                    string lay = li[0];
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    FrameworkElement sw;
                    if (lay == "hp") { var g = new Grid { Width = 14, Height = 14 }; g.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = Hex(li[2]), StrokeThickness = 1.5, Fill = Hex("#0C111A") }); g.Children.Add(new TextBlock { Text = "+", Foreground = Hex("#5BE08A"), FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) }); sw = g; }
                    else if (lay == "spawn") { var g = new StackPanel { Orientation = Orientation.Horizontal }; g.Children.Add(HexShape(7, Hex("#0C111A"), Hex(li[2]), 1.5)); var h2 = HexShape(7, Hex("#0C111A"), Hex(li[3]), 1.5); h2.Margin = new Thickness(2, 0, 0, 0); g.Children.Add(h2); sw = g; }
                    else if (lay == "obj") { var g = new StackPanel { Orientation = Orientation.Horizontal }; g.Children.Add(HexShape(7, Hex(li[2]), Hex("#0C111A"), 1)); if (lines.Any(x => x.Item1 == "o")) g.Children.Add(new Border { Width = 16, Height = 3, CornerRadius = new CornerRadius(2), Background = Hex(li[3]), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }); sw = g; }
                    else if (lay == "main") { var g = new StackPanel { Orientation = Orientation.Horizontal }; g.Children.Add(new Border { Width = 18, Height = 8, CornerRadius = new CornerRadius(4), Background = Hex(li[2], 0x60), BorderBrush = Hex("#BFEFFF"), BorderThickness = new Thickness(0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }); g.Children.Add(new System.Windows.Shapes.Line { X1 = 0, Y1 = 7, X2 = 16, Y2 = 7, Stroke = Hex(li[3]), StrokeThickness = 2.5, StrokeDashArray = new DoubleCollection { 3, 2 }, Width = 16, Height = 14, Margin = new Thickness(4, 0, 0, 0) }); sw = g; }
                    else if (lay == "high")
                    {
                        var g = new StackPanel { Orientation = Orientation.Horizontal };
                        foreach (var kd2 in SpotKinds.Where(x => x[4] == lay && pts.Any(q => q.Item1 == x[0])))
                        {
                            var gg = new Grid { Width = 15, Height = 15, Margin = new Thickness(0, 0, 2, 0), ToolTip = kd2[1] };
                            gg.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Hex("#0C111A"), Stroke = Hex(kd2[2]), StrokeThickness = 1.4 });
                            gg.Children.Add(new TextBlock { Text = kd2[3], Foreground = Hex(kd2[2]), FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 9, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                            g.Children.Add(gg);
                        }
                        sw = g;
                    }
                    else sw = new System.Windows.Shapes.Line { X1 = 0, Y1 = 7, X2 = 18, Y2 = 7, Stroke = Hex(li[2]), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 2 }, Width = 18, Height = 14 };
                    sw.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(sw);
                    string label = li[1];
                    int cnt = lay == "hp" ? pts.Count(x => x.Item1 == "H") : 0;
                    var lt = U.T(label + (cnt > 0 ? "  " + cnt : ""), 12, P.Text, FontWeights.SemiBold); lt.Margin = new Thickness(7, 0, 0, 0); lt.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(lt);
                    var chip = new Border { Child = row, Padding = new Thickness(10, 5, 12, 5), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand };
                    Action paint = () => { bool on = mapLayers[lay]; chip.Background = on ? P.Panel2 : Brushes.Transparent; chip.BorderBrush = on ? P.Line : P.Line; chip.Opacity = on ? 1 : 0.45; chip.ToolTip = (on ? "Hide " : "Show ") + label.ToLowerInvariant(); };
                    paint();
                    chip.MouseLeftButtonUp += (o, e) => { mapLayers[lay] = !mapLayers[lay]; paint(); redraw(); };
                    lw.Children.Add(chip);
                }
                // pull-off spots: pick your hero to see only the spots that hero can use
                var killHeroesAll = pts.Where(q => q.Item1 == "ks").Select(q => { string n0; return ptNote.TryGetValue(q, out n0) ? n0 : ""; }).SelectMany(x => x.Split(',')).Select(x => x.Trim()).Where(x => x != "").Distinct().OrderBy(x => x).ToList();
                if (killHeroesAll.Count > 0)
                {
                    // a dark chip that opens a menu (the Windows drop-down looked white on the dark page)
                    if (!killHeroesAll.Contains(mapHero)) mapHero = "";
                    var ht = U.T("Pull-offs for: " + (mapHero == "" ? "every hero" : mapHero) + "  ▾", 12, P.Text, FontWeights.SemiBold);
                    var cb = new Border { Child = ht, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = Hex("#E0A046"), Background = P.Panel2, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Show only the pull-off spots your hero can use" };
                    System.Windows.Automation.AutomationProperties.SetName(cb, "Pull-off spots for hero");
                    var menu = new ContextMenu();
                    foreach (var hn in new[] { "" }.Concat(killHeroesAll))
                    {
                        string hv = hn; var mi = new MenuItem { Header = hv == "" ? "Every hero" : hv, IsCheckable = true, IsChecked = hv == mapHero };
                        mi.Click += (o, e) => { mapHero = hv; ht.Text = "Pull-offs for: " + (mapHero == "" ? "every hero" : mapHero) + "  ▾"; foreach (MenuItem x in menu.Items) x.IsChecked = (string)x.Header == (hv == "" ? "Every hero" : hv); redraw(); };
                        menu.Items.Add(mi);
                    }
                    cb.MouseLeftButtonUp += (o, e) => { menu.PlacementTarget = cb; menu.IsOpen = true; e.Handled = true; };
                    lw.Children.Add(cb);
                }
                // clean view switch (both ways)
                var ct = U.T(mapClean ? "◐  Clean view: on" : "◐  Clean view: off", 12, P.Text, FontWeights.SemiBold);
                var cc = new Border { Child = ct, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = mapClean ? P.Yellow : P.Line, Background = mapClean ? P.Panel2 : Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Switch between the plain layout picture and a clean view (picture dimmed, grid, team colors, markers bolder)", Tag = "maps:clean" };
                System.Windows.Automation.AutomationProperties.SetName(cc, "Clean map view");
                cc.MouseLeftButtonUp += (o, e) => { mapClean = !mapClean; ct.Text = mapClean ? "◐  Clean view: on" : "◐  Clean view: off"; cc.BorderBrush = mapClean ? P.Yellow : P.Line; cc.Background = mapClean ? P.Panel2 : Brushes.Transparent; img.Opacity = mapClean ? 0.38 : 1; redraw(); e.Handled = true; };
                lw.Children.Add(cc);
                outer.Children.Add(lw);
            }
            outer.Children.Add(frame);
            if (!editing) { callout.Margin = new Thickness(0, 6, 0, 0); callout.Text = present.Count > 0 ? "Click a marker for what it means." : ""; outer.Children.Add(callout); }
            bool onlyLanes = pts.Count == 0 && lines.All(l => l.Item1 == "m" || l.Item1 == "f");
            string credit = present.Count == 0 ? "Layout: marvelrivals.gg." : onlyLanes ? "Layout: marvelrivals.gg. Lanes: Timestream." : "Layout: marvelrivals.gg. Lanes and markers: Timestream.";
            var capRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (!editing)
            {
                var eb = U.Button("✎ Edit markers", () => MapViewerInto(outer, file, name, height, true));
                eb.ToolTip = MarkerEditor ? "Place Timestream's own markers on this layout (map-markers.json)" : "Place your own markers (saved on this PC; they show as the Custom layer). Send for review offers them for everyone.";
                eb.Tag = "markers:edit"; eb.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(eb, Dock.Right); capRow.Children.Add(eb);
                var fb = U.Button("⚑ Something's off?", () => ShowMapFeedback(name, null, null, "")); fb.ToolTip = "Tell us what's wrong on this map (or right-click the spot on the map)"; fb.Tag = "maps:feedback"; fb.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(fb, Dock.Right); capRow.Children.Add(fb);
            }
            var cap = U.T(editing ? "Editing: click to place, drag to move the map, Ctrl + scroll to zoom." : credit + " Drag to move, double-click or Ctrl + scroll to zoom" + (present.Count > 0 && !onlyLanes ? ", hover a marker for its name" : "") + ". Right-click a spot to report it.", 11.5, P.Dim2);
            cap.TextWrapping = TextWrapping.Wrap; cap.VerticalAlignment = VerticalAlignment.Center; capRow.Children.Add(cap);
            outer.Children.Add(capRow);
            if (!editing) outer.Children.Add(MapPathNotes(slug));   // 1.6.5 tactical pathing / rotation, per phase, in your words
            outer.Tag = "mapviewer:" + pts.Count + ":" + lines.Count;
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
            var byKey = heroes.GroupBy(h => HKey(h.Name)).ToDictionary(g => g.Key, g => g.First()); Hero hulk; if (byKey.TryGetValue("hulk", out hulk)) byKey["brucebanner"] = hulk;   // the site lists Hulk as Bruce Banner
            var all = ms.ToDictionary(kv => kv.Key, kv => J.A(kv.Value, "heroes").Where(x => J.S(x, "conf") != "Low").ToList());
            var avg = all.Values.SelectMany(l => l).GroupBy(x => J.S(x, "n")).Where(g => g.Count() >= 3).ToDictionary(g => g.Key, g => g.Average(x => J.N(x, "wr")));
            foreach (var kv in all)
                res[kv.Key] = kv.Value.Where(x => avg.ContainsKey(J.S(x, "n"))).Select(x =>
                {
                    Hero h; byKey.TryGetValue(HKey(J.S(x, "n")), out h);
                    return new MapLift { Name = h != null ? h.Name : MapName(J.S(x, "n")), Conf = J.S(x, "conf"), Wr = J.N(x, "wr"), Lift = Math.Round(J.N(x, "wr") - avg[J.S(x, "n")], 1), H = h };
                }).OrderByDescending(x => x.Lift).ToList();
            return res;
        }
        static string Pts(double v) { return (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.0"); }
        internal static string MapName(string n) { return (n ?? "").Replace(" Of ", " of ").Replace(" The ", " the "); }
        internal static string ModeName(string m) { return m == "Competitive" ? "Ranked" : m; }   // the saved name is the game's own; the app says Ranked everywhere
        static string WL(double w, double l) { return w + (w == 1 ? " win, " : " wins, ") + l + (l == 1 ? " loss" : " losses"); }
        static Brush ModeBrush(string mode) { return mode == "Domination" ? (Brush)P.Yellow : mode == "Convoy" ? (Brush)P.Orange : P.Hot; }

        string mapSel; string mapMode = "";   // the ranked map open in the detail panel

        FrameworkElement MapsPage()
        {
            var sp = new StackPanel();
            var mi = J.G(D, "mine");
            var pool = J.A(D, "maps");
            var mine = J.A(mi, "maps").ToDictionary(x => J.S(x, "n"), x => x, StringComparer.OrdinalIgnoreCase);
            var msd = J.G(D, "mapStats") as Dictionary<string, object>;
            var lifts = MapLifts();
            var ordered = pool.OrderBy(x => J.S(x, "mode")).ThenBy(x => J.S(x, "n")).ToList();
            bool anyPics = ordered.Any(x => Map2D(J.S(x, "n")) != null || MapRounds(J.S(x, "n")).Count > 0);
            var rvName = ordered.GroupBy(x => CwSlug(J.S(x, "n"))).ToDictionary(g => g.Key, g => MapName(J.S(g.First(), "n")));

            // ---- 1. map detail: the selected ranked map ----
            var detail = new Border();
            var tiles = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
            Action<string> select = null;
            select = n =>
            {
                mapSel = n;
                foreach (var kv in tiles) { bool on = kv.Key.Equals(n, StringComparison.OrdinalIgnoreCase); kv.Value.BorderBrush = on ? P.Yellow : P.Line; kv.Value.Background = on ? (Brush)P.G(90, "#2A2618", "#15181C") : P.Panel2; }
                var m = ordered.FirstOrDefault(x => J.S(x, "n").Equals(n, StringComparison.OrdinalIgnoreCase));
                if (m == null) { detail.Child = null; return; }
                string mode = J.S(m, "mode"), key = CwSlug(n);
                var body = new StackPanel();
                // header: mode, name, your record, sources
                body.Children.Add(MapPicker206(ordered, n, select));   // 2.0.6 (Data206.cs)
                var head = new StackPanel();
                head.Children.Add(U.T(mode.ToUpperInvariant(), 11, ModeBrush(mode), FontWeights.Bold));
                head.Children.Add(U.H(MapName(n), 26, P.Text));
                object rec; mine.TryGetValue(n, out rec);
                if (rec != null) head.Children.Add(U.T("Your record: " + WL(J.N(rec, "w"), J.N(rec, "g") - J.N(rec, "w")) + " (" + J.S(rec, "wr") + "%)", 13, J.N(rec, "wr") >= 50 ? P.Green : P.Red, FontWeights.SemiBold));
                else head.Children.Add(U.T("No games saved on this map yet", 13, P.Dim2));
                body.Children.Add(head);

                var cols = narrow ? U.Cols(1) : U.Cols(-500, 1);
                // the layout, big: the map's own layout, then (Domination) each round the guide names that has its own layout
                MapGuide g0; MapGuides.TryGetValue(key, out g0);
                var views = new List<Tuple<string, string>>();
                var f2 = Map2D(n); if (f2 != null) views.Add(Tuple.Create(MapName(n), f2));
                foreach (var rv in MapRounds(n)) if (!views.Any(v => v.Item2.Equals(rv.Item2, StringComparison.OrdinalIgnoreCase))) views.Add(rv);
                if (g0 != null) foreach (var st in g0.Stages) { var fs = Map2D(st.Name); if (fs != null && !views.Any(v => v.Item2.Equals(fs, StringComparison.OrdinalIgnoreCase))) views.Add(Tuple.Create(st.Name, fs)); }
                Action<int> showView = null; var viewBox = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
                if (views.Count > 0)
                {
                    var tabBs = new List<Border>(); var holder = new ContentControl { Focusable = false };
                    showView = i =>
                    {
                        for (int j = 0; j < tabBs.Count; j++) { bool on = j == i; tabBs[j].Background = on ? P.Sel : P.Panel2; tabBs[j].BorderBrush = on ? P.Yellow : P.Line; ((TextBlock)tabBs[j].Child).Foreground = on ? P.Text : P.Text; }
                        holder.Content = MapViewer(views[i].Item2, views[i].Item1, narrow ? 360 : 500);
                    };
                    if (views.Count > 1)
                    {
                        var tabsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                        for (int i = 0; i < views.Count; i++)
                        {
                            int ii = i;
                            var tb = new Border { Child = U.T(MapName(views[i].Item1).ToUpperInvariant(), 11.5, P.Text, FontWeights.Bold), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 4), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = i == 0 ? "This map's layout" : (views[i].Item1.StartsWith("The ") ? "" : "The ") + MapName(views[i].Item1) + ": this round's layout" };
                            tb.MouseLeftButtonUp += (s2, e2) => showView(ii);
                            tabBs.Add(tb); tabsRow.Children.Add(tb);
                        }
                        viewBox.Children.Add(tabsRow);
                    }
                    viewBox.Children.Add(holder);
                    showView(0);
                }
                else if (anyPics)
                {   // 1.6.5: no allowed source has this map's layout yet: say so plainly (no blank box, no stitched picture), keep your pathing notes
                    var nb = new Border { Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 14, 16, 14), Tag = "maps:nolayout" };
                    string md0 = J.S(ordered.FirstOrDefault(x => J.S(x, "n") == n), "mode");
                    var nbx = new StackPanel();
                    var tags = U.Wrap();   // 1.6.6: mode and phase tags, so the card says what kind of map it is even with no picture
                    Action<string, Brush> tag = (t0, col0) => { var ch = U.Chip(t0, col0, P.B("#181B20", 0.8), col0, 10.5); ch.Margin = new Thickness(0, 0, 6, 6); tags.Children.Add(ch); };
                    tag("RANKED", P.Yellow);
                    if (md0 != "") tag(md0.ToUpperInvariant(), ModeBrush(md0));
                    foreach (var ph in MapPhases(MapSlug(n) + "-" + md0.ToLowerInvariant())) tag(ph.ToUpperInvariant(), P.Dim);
                    nbx.Children.Add(tags);
                    var nt = U.T(NoLayoutText(MapName(n)), 13, P.Dim); nt.TextWrapping = TextWrapping.Wrap;
                    nbx.Children.Add(nt); nb.Child = nbx; viewBox.Children.Add(nb);
                    viewBox.Children.Add(MapPathNotes(MapSlug(n) + "-" + J.S(ordered.FirstOrDefault(x => J.S(x, "n") == n), "mode").ToLowerInvariant()));
                }
                var left = new StackPanel { Margin = new Thickness(0, 12, narrow ? 0 : 28, 0) };
                // numbers under the picture
                List<MapLift> ml; lifts.TryGetValue(key, out ml);
                if (ml != null && ml.Count > 0)
                {
                    var num = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                    num.Children.Add(U.T("WHO DOES WELL HERE", 11, P.Dim, FontWeights.Bold));
                    Action<string, IEnumerable<MapLift>, Brush> line = (lab, xs, col) =>
                    {
                        var l = xs.ToList(); if (l.Count == 0) return;
                        var t = U.T(lab + string.Join(",  ", l.Select(x => x.Name + " " + Pts(x.Lift))), 12.5, col); t.Margin = new Thickness(0, 4, 0, 0); num.Children.Add(t);
                    };
                    line("Stronger here:  ", ml.Where(x => x.Lift >= 1.0).Take(4), P.Green);
                    line("Weaker here:  ", ml.Where(x => x.Lift <= -1.0).OrderBy(x => x.Lift).Take(4), P.Red);
                    var why = U.T("+/− = win-rate points above or below the hero's own average across ranked maps. counterwatch.gg, all modes and ranks" + (msd != null && msd.ContainsKey(key) ? ", " + J.S(msd[key], "updated") : "") + ".", 11.5, P.Dim2);
                    why.Margin = new Thickness(0, 6, 0, 0); num.Children.Add(why);
                    left.Children.Add(num);
                }
                var yours = Safe("your heroes here", () => MapYours206(n, ml)) as FrameworkElement;   // 2.0.6: your heroes, the public number next to your own record
                bool side = !narrow && views.Count > 0;   // wide window: the picture on the left, the routes right next to it
                if (yours != null && !side) { if (left.Children.Count > 0) yours.Margin = new Thickness(0, 14, 0, 0); left.Children.Add(yours); }
                { var dmap = Safe("where you die", () => DeathMap206(n)) as FrameworkElement; if (dmap != null) { dmap.Margin = new Thickness(0, 16, 0, 0); left.Children.Add(dmap); } }   // 2.1 (Field206.cs)
                bool leftEmpty = left.Children.Count == 0;
                if (leftEmpty && !narrow) cols = U.Cols(1);
                if (!leftEmpty && !side) cols.Children.Add(U.At(left, 0));
                // right: the guide, stage by stage
                var right = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                MapGuide g;
                if (MapGuides.TryGetValue(key, out g))
                {
                    foreach (var st in g.Stages)
                    {
                        var sh = U.T(st.Name.ToUpperInvariant(), 12, P.Yellow, FontWeights.Bold); sh.Margin = new Thickness(0, right.Children.Count == 0 ? 0 : 12, 0, 2); right.Children.Add(sh);
                        int vi = views.FindIndex(v => v.Item1 == st.Name || v.Item1 == "The " + st.Name || v.Item1.StartsWith(st.Name + " ("));   // "Grove" = The Grove; "(arcade layout)" tabs
                        if (vi > 0 && showView != null)
                        {
                            sh.Inlines.Add(new System.Windows.Documents.Run("    "));
                            var hl = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("show on map")) { Foreground = P.Blue, FontSize = 11.5, FontWeight = FontWeights.Normal };
                            hl.Click += (s3, e3) => { showView(vi); viewBox.BringIntoView(); };
                            sh.Inlines.Add(hl);
                        }
                        foreach (var note in st.Notes)
                        {
                            var row = U.Cols(-14, 1);
                            row.Children.Add(U.At(new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = P.Dim2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 8, 0, 0) }, 0));
                            var t = U.T(note, 13, P.Text); t.Margin = new Thickness(0, 1, 0, 1); row.Children.Add(U.At(t, 1));
                            right.Children.Add(row);
                        }
                    }
                    var src = new TextBlock { Margin = new Thickness(0, 12, 0, 0), FontSize = 11.5, Foreground = P.Dim2, TextWrapping = TextWrapping.Wrap };
                    src.Inlines.Add(new System.Windows.Documents.Run("In our words, from the marvelrivals.gg map guide (updated " + g.Updated + "). "));
                    var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Read the full guide")) { Foreground = P.Blue }; var url = g.Url;
                    link.Click += (s, e) => Open(url); src.Inlines.Add(link);
                    right.Children.Add(src);
                }
                else right.Children.Add(U.T("Route guide coming: marvelrivals.gg hasn't written this map's guide yet. The layout and the hero numbers still apply.", 13, P.Dim));
                if (!side) cols.Children.Add(U.At(right, narrow || leftEmpty ? 0 : 1, narrow && !leftEmpty ? 1 : 0));
                if (narrow && !leftEmpty) { cols.RowDefinitions.Add(new RowDefinition()); cols.RowDefinitions.Add(new RowDefinition()); }
                if (side)
                {
                    cols = U.Cols(3, 2); var under = U.Cols(1); left.Margin = new Thickness(0, 14, 24, 0); under.Children.Add(U.At(left, 0));
                    var pic = U.Col(viewBox, under); right.Margin = new Thickness(28, 16, 0, 0); cols.Children.Add(U.At(pic, 0)); if (yours != null) { yours.Margin = new Thickness(0, 0, 0, 18); right.Children.Insert(0, yours); } cols.Children.Add(U.At(right, 1));
                }
                else if (views.Count > 0) body.Children.Add(viewBox);
                body.Children.Add(cols);
                var yn = YourNotes("maps-" + NoteSlug(n)); if (yn != null) { yn.Margin = new Thickness(0, 18, 0, 0); body.Children.Add(yn); }
                detail.Child = U.Card(body);
            };
            if (ordered.Count > 0) sp.Children.Add(detail);

            // ---- 2. ranked maps: pick one ----
            var mp = new StackPanel(); mp.Children.Add(U.Section("Ranked maps"));
            var srcT = U.T("This season's ranked pool and your record on each map. Pick one to see its layout, routes and the heroes that do best there.", 12.5, P.Dim);
            srcT.Margin = new Thickness(0, 0, 0, 10); mp.Children.Add(srcT);
            // mode tabs: All, then each mode with its count
            var modes = ordered.Select(x => J.S(x, "mode")).Where(x => x != "").Distinct().OrderBy(x => x == "Domination" ? 0 : x == "Convoy" ? 1 : x == "Convergence" ? 2 : 3).ThenBy(x => x).ToList();
            if (mapMode != "" && !modes.Contains(mapMode)) mapMode = "";
            var tabRow = U.Wrap(); tabRow.Margin = new Thickness(0, 0, 0, 10);
            var tabBorders = new Dictionary<string, Border>();
            Action paintTabs = null; Action<string> filter = null;
            foreach (var md in new[] { "" }.Concat(modes))
            {
                string mdl = md; int cnt = md == "" ? ordered.Count : ordered.Count(x => J.S(x, "mode") == md);
                var row = U.Row(U.T(md == "" ? "ALL MAPS" : md.ToUpperInvariant(), 12, P.Text, FontWeights.Bold), U.T("  " + cnt, 12, P.Dim, FontWeights.SemiBold));
                var tb = new Border { Child = row, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.5), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = md == "" ? "Every ranked map" : ModeFacts.Where(f => f[0] == md).Select(f => f[1]).FirstOrDefault() };
                tb.MouseLeftButtonUp += (s0, e0) => { mapMode = mdl; paintTabs(); filter(mdl); };
                tabBorders[md] = tb; tabRow.Children.Add(tb);
            }
            paintTabs = () => { foreach (var kv in tabBorders) { bool on = kv.Key == mapMode; kv.Value.Background = on ? (kv.Key == "" ? P.Yellow : ModeBrush(kv.Key)) : P.Panel2; kv.Value.BorderBrush = on ? kv.Value.Background : P.Line; foreach (var t in ((StackPanel)kv.Value.Child).Children.OfType<TextBlock>()) t.Foreground = on ? P.Black : (t.Text.StartsWith("  ") ? P.Dim : P.Text); } };
            if (modes.Count > 1) mp.Children.Add(tabRow);
            if (ordered.Count == 0) mp.Children.Add(U.T("No map list yet: press Update at the top.", 13, P.Dim));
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
                var f2 = Map2D(n) ?? MapRounds(n).Select(x => x.Item2).FirstOrDefault(); var bmp = f2 == null ? null : U.Bmp("maps2d/" + System.IO.Path.GetFileName(f2), (int)(tw * 2));
                if (!anyPics) { }
                else if (bmp != null) tile.Children.Add(new Border { Height = 86, Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(6), Background = new ImageBrush(bmp) { Stretch = Stretch.Uniform } });
                else tile.Children.Add(new Border { Height = 86, Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(6), BorderBrush = P.Line, BorderThickness = new Thickness(1), ToolTip = "The site Timestream gets map layouts from (dotgg) has no top-down picture of this map yet. The notes and your record still work.", Child = new TextBlock { Text = "No layout picture", FontSize = 11, Foreground = P.Dim2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
                var b = new Border { Child = tile, Width = tw, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1.5), Cursor = System.Windows.Input.Cursors.Hand };
                var nn = n; b.MouseLeftButtonUp += (s, e) => { select(nn); detail.BringIntoView(); };
                tiles[n] = b; wrap.Children.Add(b);
            }
            var picNote = MapPicsNote(ordered.Count(x => Map2D(J.S(x, "n")) == null && MapRounds(J.S(x, "n")).Count == 0));
            if (picNote != null) mp.Children.Insert(Math.Min(2, mp.Children.Count), picNote);
            mp.Children.Add(wrap);
            filter = md => { foreach (var m in ordered) { Border tb; if (tiles.TryGetValue(J.S(m, "n"), out tb)) tb.Visibility = md == "" || J.S(m, "mode") == md ? Visibility.Visible : Visibility.Collapsed; } };
            paintTabs(); filter(mapMode);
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
                    "Across all " + msd.Count + " ranked maps, poke teams win " + span("poke") + ", brawl " + span("rush") + ", dive " + span("dive") + " of games." + (neutral ? " Close to a coin flip everywhere, so don't swap into a \"map comp\": play heroes you're good on and answer the enemy team (Counter Pick)." : ""), P.Green);
                var big = lifts.SelectMany(kv => kv.Value.Where(x => x.Conf == "Good" || x.Conf == "High").Select(x => new { Map = rvName.ContainsKey(kv.Key) ? rvName[kv.Key] : MapName(J.S(msd[kv.Key], "n")), x })).OrderByDescending(z => Math.Abs(z.x.Lift)).Take(6).ToList();
                if (big.Count > 0)
                    term("Biggest map effects", string.Join(",  ", big.Select(z => z.x.Name + " on " + z.Map + " " + Pts(z.x.Lift))) + ". Most heroes shift less than 2 points between maps: how well you play matters far more than where.", P.Yellow);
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

            // ---- 5. every map, by mode: ranked ones open their full detail, the rest open their layout in the viewer ----
            var dir2d = System.IO.Path.Combine(U.Root, "data", "maps2d");
            var allPics = System.IO.Directory.Exists(dir2d) ? System.IO.Directory.GetFiles(dir2d, "*.webp").Where(f => !IsCombinedPic(f)).OrderBy(f => f).ToArray() : new string[0];
            if (allPics.Length > 0)
            {
                var rankedOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in ordered) { var f = Map2D(J.S(m, "n")); if (f != null && !rankedOf.ContainsKey(f)) rankedOf[f] = J.S(m, "n"); }
                foreach (var m in ordered) foreach (var rv in MapRounds(J.S(m, "n"))) if (!rankedOf.ContainsKey(rv.Item2)) rankedOf[rv.Item2] = J.S(m, "n");   // a round opens its ranked map
                Action<string> showLayout = f =>
                {
                    mapSel = null;
                    foreach (var kv in tiles) { kv.Value.BorderBrush = P.Line; kv.Value.Background = P.Panel2; }
                    var nm0 = Map2DName(f); var body = new StackPanel();
                    body.Children.Add(U.T(ModeLabel(nm0[1]), 11, ModeBrush(nm0[1]), FontWeights.Bold));
                    body.Children.Add(U.H(nm0[0], 26, P.Text));
                    var note = U.T(nm0[1] == "Domination" ? "A round of a Domination map. Ranked Domination maps play three of these rounds." : RankedMode(nm0[1]) ? "Not in this season's ranked pool." : "Not a ranked mode (" + nm0[1] + "): Quick Play, arcade or event only.", 13, P.Dim2);
                    body.Children.Add(note);
                    var v = MapViewer(f, nm0[0], narrow ? 360 : 500); if (v != null) { v.Margin = new Thickness(0, 16, 0, 0); body.Children.Add(v); }
                    detail.Child = U.Card(body);
                    detail.BringIntoView();
                };
                var more = new StackPanel(); more.Children.Add(U.Section("Every map"));
                var mt = U.T("Every layout in the game, by mode: the ranked maps, each round of the Domination maps, and the Quick Play, arcade and event maps. Click one to open it in the viewer above.", 12.5, P.Dim);
                mt.TextWrapping = TextWrapping.Wrap; mt.Margin = new Thickness(0, 0, 0, 6); more.Children.Add(mt);
                var groups = allPics.Select(f => new { f, nm = Map2DName(f) }).GroupBy(x => x.nm[1])
                    .OrderBy(g => g.Key == "Domination" ? 0 : g.Key == "Convoy" ? 1 : g.Key == "Convergence" ? 2 : 3).ThenBy(g => g.Key);
                bool nrShown = false;
                foreach (var g in groups.OrderBy(g => RankedMode(g.Key) ? 0 : 1))
                {
                    if (!RankedMode(g.Key) && !nrShown)
                    {
                        nrShown = true;
                        var nr = U.Row(U.Chip("NOT RANKED", P.Dim, P.B("#181B20", 0.8), P.Dim, 11), U.T("   Quick Play, arcade and event modes (18v18 included). Never in the ranked pool.", 12, P.Dim));
                        nr.Margin = new Thickness(0, 18, 0, 0); ((FrameworkElement)nr).Tag = "maps:notranked"; more.Children.Add(nr);
                    }
                    var gh = U.Row(U.T(ModeLabel(g.Key), 12.5, RankedMode(g.Key) ? ModeBrush(g.Key) : P.Dim2, FontWeights.Bold), U.T("  " + g.Count(), 12, P.Dim));
                    gh.Margin = new Thickness(0, 12, 0, 6); more.Children.Add(gh);
                    var w2 = U.Wrap();
                    foreach (var x in g.OrderBy(x => rankedOf.ContainsKey(x.f) ? 0 : 1).ThenBy(x => x.nm[0]))
                    {
                        var bmp = U.Bmp("maps2d/" + System.IO.Path.GetFileName(x.f), (int)((tw - 20) * 2));
                        if (bmp == null) continue;
                        bool ranked = rankedOf.ContainsKey(x.f);
                        var t = new StackPanel();
                        t.Children.Add(U.H(x.nm[0], 15, P.Text));
                        t.Children.Add(U.T(ranked ? "RANKED" : RankedMode(x.nm[1]) ? "" : "NOT RANKED", 10.5, ranked ? P.Yellow : P.Dim, FontWeights.Bold));
                        t.Children.Add(new Border { Height = 86, Margin = new Thickness(0, 4, 0, 0), CornerRadius = new CornerRadius(6), Background = new ImageBrush(bmp) { Stretch = Stretch.Uniform } });
                        var card = new Border { Child = t, Width = tw, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1.5), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = ranked ? "Open " + rankedOf[x.f] : "Open this layout in the viewer" };
                        string ff = x.f;
                        card.MouseEnter += (s0, e0) => card.BorderBrush = P.Yellow; card.MouseLeave += (s0, e0) => card.BorderBrush = P.Line;
                        card.MouseLeftButtonUp += (s0, e0) => { if (rankedOf.ContainsKey(ff)) { select(rankedOf[ff]); detail.BringIntoView(); } else showLayout(ff); };
                        w2.Children.Add(card);
                    }
                    more.Children.Add(w2);
                }
                sp.Children.Add(U.Card(more));
            }

            // open the last map you looked at, else the ranked map you've played most, else the first
            if (ordered.Count > 0)
            {
                string first = mapSel != null && tiles.ContainsKey(mapSel) ? mapSel
                    : ordered.Select(x => J.S(x, "n")).OrderByDescending(x => { object r; return mine.TryGetValue(x, out r) ? J.N(r, "g") : 0; }).First();
                select(first);
            }
            { var lc = Safe("ledger maps", () => LedgerCard("maps")); if (lc != null) sp.Children.Add(lc); }   // 1.6.5 personal ledger
            return U.Scroll(sp);
        }
    }
}
