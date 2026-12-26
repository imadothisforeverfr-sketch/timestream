// Timestream - text and small helpers for the Guide page (the game: jobs, team styles, threats, ranked; the app: safety box, the pages, adding games, scores, words, common problems).
// Rewritten for 2.0.6 (user, 2026-12-22): short entries, today's page names, nothing about features that are switched off.
// Honesty rule: a term the sources do not define is marked "our reading" (our best guess at what it means), never
// presented as an official definition. Keep it short, plain and friendly.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        bool guideOpenAll;   // --shots draws the open version too

        // item = { term, text } or { term, text, "o" } (the "o" adds a small "our reading" tag)
        UIElement GuideTerms(string[][] items)
        {
            var c = new StackPanel();
            foreach (var it in items)
            {
                var r = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
                var head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(U.T(it[0], 14.5, P.Yellow, FontWeights.SemiBold));
                if (it.Length > 2 && it[2] == "o")
                {
                    var tag = U.T("our reading", 11, P.Orange, FontWeights.SemiBold); tag.Margin = new Thickness(8, 3, 0, 0); tag.FontStyle = FontStyles.Italic;
                    head.Children.Add(tag);
                }
                r.Children.Add(head);
                var x = U.T(it[1], 13, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                c.Children.Add(r);
            }
            return c;
        }

        // a card whose body opens and closes when you click its title
        Border GuideFold(string title, string note, string[][] items, bool open)
        {
            foreach (var it in items) GuideAdd303(title, it[0], it[1]);   // for the search on this page (Guide303.cs)
            var sp = new StackPanel();
            var body = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (note != "") { var n = U.T(note, 12.5, P.Dim); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(0, 0, 0, 2); body.Children.Add(n); }
            body.Children.Add(GuideTerms(items));
            bool isOpen = open || guideOpenAll;
            var arrow = U.T(isOpen ? "▾" : "▸", 16, P.Dim, FontWeights.Bold); arrow.Margin = new Thickness(0, 0, 8, 0); arrow.VerticalAlignment = VerticalAlignment.Center;
            var hd = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            hd.Children.Add(arrow); hd.Children.Add(U.Section(title));
            body.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
            hd.MouseLeftButtonUp += (s, e) => { bool v = body.Visibility != Visibility.Visible; body.Visibility = v ? Visibility.Visible : Visibility.Collapsed; arrow.Text = v ? "▾" : "▸"; };
            sp.Children.Add(hd); sp.Children.Add(body);
            return U.Card(sp);
        }

        // ------------------------------------------------------------ 3.0.3 (user, 2026-12-23): the game itself, "off tanks, dives, the whole shabang"
        // The job lists are filled from each hero's sub-role (kit-counters.json), so a new hero shows up by itself.
        // Threats are kit against kit, never ults (user, 2026-12-23): every ult is dangerous, so it says nothing about who counters you.
        string Who303(string text, Func<Hero, bool> is_)
        {
            var l = heroes.Where(h => h.Sub != "" && is_(h)).Select(h => h.Name).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            return l.Count == 0 ? text : text + "\nHeroes: " + string.Join(", ", l) + ".";
        }

        Border GuideStartFold()
        {
            return GuideFold("New to Rivals? Start here", "", new[] {
                new[] {"Three roles", "Vanguards are tanks: they make room and take the hits. Duelists get the kills. Strategists heal and help. Two of each is the usual team, but the game doesn't force it."},
                new[] {"Jobs inside a role", "Two tanks can have opposite jobs, and so can two healers. The game doesn't name these jobs, players do. They're explained under Roles, and every hero's page says which one they have."},
                new[] {"The objective wins, not the kills", "A kill is worth something because it gives your team a few seconds of six against five. Use them to take ground or the point."},
                new[] {"Play together", "Most fights are won by the team that arrives together. Walking in alone, even on a strong hero, usually means dying first."},
                new[] {"The ult (Q)", "Every hero has one. It charges slowly by itself and much faster from damage and healing. Everyone hears the voice line, so learn the lines."},
                new[] {"Team-ups", "Some heroes get a bonus ability when a certain teammate is on the team. Each hero's page lists theirs, and which partner is worth picking."},
                new[] {"Where to begin", "Pick two or three heroes in one role, and learn what each of their abilities is for before you learn combos."} }, true);
        }

        Border GuideMapsFold303()
        {
            return GuideFold("The three kinds of map", "", new[] {
                new[] {"Domination", "One point in the middle, best of three rounds. Hold it and your percentage climbs. If they're still touching it when you're about to finish, overtime starts, and it runs until one side is off the point."},
                new[] {"Convoy", "One team pushes a vehicle, the other stops it. Once it passes a checkpoint it can't be pushed back behind it."},
                new[] {"Convergence", "The attackers first take a point, then push a vehicle from there."},
                new[] {"In ranked", "On Convoy and Convergence both teams attack once. You don't have to reach the end, only get further than they did."},
                new[] {"After a won fight", "One or two stay on the objective and the rest stand in front of it, so the next fight starts further ahead."},
                new[] {"After a lost fight", "Leave, meet up, go back as six. Touch the point alone only when the round ends without it."} }, true);
        }

        Border GuideTanksFold303()
        {
            return GuideFold("Tanks: main tank and off-tank", "", new[] {
                new[] {"Main tank", Who303("Can cover the whole team at once with a shield, a bubble or walls. Holds the front and decides where the team stands.", h => h.Sub.Contains("main tank"))},
                new[] {"Off-tank", "Can't cover the whole team. Takes the space beside the main tank, helps kill whoever steps forward, or turns round to protect the healers. Three kinds, below."},
                new[] {"Dive off-tank", Who303("Jumps their back line so their healers look at you and not at their team. In, trade, out.", h => h.Sub.StartsWith("Dive off-tank"))},
                new[] {"Brawl off-tank", Who303("Wins up close, next to the main tank. Walks at people and makes them back off.", h => h.Sub.StartsWith("Brawl off-tank"))},
                new[] {"Zone off-tank", Who303("Owns one place and makes it a bad idea to walk in.", h => h.Sub.StartsWith("Zone off-tank"))},
                new[] {"Playing main tank", "Move from cover to cover and let your team follow. Step behind a corner before the shield breaks, because a broken one is gone for longer than a rested one."},
                new[] {"Playing off-tank", "Ask one thing before each fight: do our healers need me, or does their back line? Don't do both at once."} }, true);
        }

        Border GuideDuelistsFold303()
        {
            return GuideFold("Duelists: who does what", "", new[] {
                new[] {"Hitscan", Who303("Shots land the instant you click. Your first job is what others can't reach: flyers, and anyone left standing in the open. Star-Lord and Black Widow do it from the side.", h => h.Sub.StartsWith("Hitscan"))},
                new[] {"Projectile and area damage", Who303("Shots take time to land. Aim where they have to walk: doors, corners, the vehicle.", h => h.Sub.StartsWith("Projectile"))},
                new[] {"Dive", Who303("Picks one target at the back and kills it fast, then leaves.", h => h.Role == "Duelist" && (h.Sub.StartsWith("Dive") || h.Sub == "Brawler dive"))},
                new[] {"Brawler", Who303("Fights next to the tanks and lives longer than other duelists.", h => h.Sub == "Brawler")},
                new[] {"Flyer", Who303("Shoots from where most of them can't answer. Lives until someone on their team can reach the sky.", h => h.Sub == "Flyer")},
                new[] {"Anti-dive", Who303("Stays near your healers and punishes whoever jumps in.", h => h.Sub.StartsWith("Anti-dive"))},
                new[] {"Lock-on", Who303("A beam that needs no aim, good against heroes who never stand still.", h => h.Sub.StartsWith("Lock-on"))},
                new[] {"Deadpool", "Comes as a tank, a duelist or a healer. You pick the version, and his page explains each one."},
                new[] {"What a good duelist game looks like", "Kills that start a fight, not damage into tanks that gets healed straight back."} }, true);
        }

        Border GuideHealersFold303()
        {
            return GuideFold("Strategists: main healer and flex healer", "", new[] {
                new[] {"Main healer", Who303("Keeps the team alive all the time with steady healing.", h => h.Sub.StartsWith("Main healer"))},
                new[] {"Flex healer", Who303("Heals too, but the value is in one big moment, in damage or in utility.", h => h.Sub.StartsWith("Flex healer"))},
                new[] {"A good pair", "One of each. Two flex healers can leave the tanks dry in a long fight."},
                new[] {"Who to heal first", "Whoever dies next without it. Someone behind cover can wait."},
                new[] {"Where to stand", "Near a corner, where you see your tanks and one step hides you. Close enough to the other healer that you can save each other."},
                new[] {"Staying alive is the job", "Keep your escape or your stun for the dive that will come. A living healer with less healing beats a dead one with more."} }, false);
        }

        Border GuideStylesFold303()
        {
            return GuideFold("Team styles", "", new[] {
                new[] {"Dive", "Everyone fast goes for the same healer at the same second. Wins by speed. Falls apart when they go one by one."},
                new[] {"Brawl", "The whole team walks in together behind a tank and fights up close. Wins at corners, in small rooms and on the point. Struggles to reach a team that keeps its distance."},
                new[] {"Poke", "Long range from behind a shield, until someone is low or has to leave. Wins in long open lanes. Struggles when someone gets behind it."},
                new[] {"What tends to beat what", "Dive beats poke, poke beats brawl, brawl beats dive. It's a rule of thumb: playing your style together matters more."},
                new[] {"Mixed teams", "Most teams in ranked are a mix. Then agree on one thing: do we go in, or do we let them come?"},
                new[] {"Styles and maps", "On all 17 ranked maps the three styles win between 49% and 51% of the time. Let the place you're fighting in decide, not the name of the map."} }, true);
        }

        Border GuideDiveFold303()
        {
            return GuideFold("Playing dive", "", new[] {
                new[] {"Before you go", "Know your target, your way out, and which of their stuns is still ready. If you don't know the third one, wait."},
                new[] {"When to go", "Just after your tanks start the fight, when everyone looks forward. Not before, and not after two of yours are dead."},
                new[] {"Together", "A dive tank first, the duelist a moment later, on the same target. The tank takes the stun, the duelist takes the kill."},
                new[] {"Who to go for", "A healer standing alone, or one who just used their escape. A healer with a tank beside them isn't a target."},
                new[] {"When to leave", "When your burst is spent and they're alive. Keep one movement ability for the way home."},
                new[] {"Didn't get the kill?", "If two or three of them turned round for you, your team had an easier fight. Come home alive and it was worth it."} }, false);
        }

        Border GuideStopDiveFold303()
        {
            return GuideFold("Stopping a dive", "", new[] {
                new[] {"Stand closer", "Healers within reach of each other, and a tank or duelist who can turn round. Far apart, each of you is alone."},
                new[] {"Hold your CC", "Don't use it on the first thing you see. Use it when the diver has jumped and has nothing left to get away with."},
                new[] {"Turn round together", "Two people looking at a diver for two seconds is usually enough."},
                new[] {"Don't chase", "A diver who leaves is out of the fight. If you follow, so are you."},
                new[] {"Pick for it", "Namor, Elsa Bloodstone, Peni Parker and The Thing are good at it, and Mantis puts a diver to sleep. One or two swaps are enough."},
                new[] {"Small rooms help", "Swinging, flying and long dashes need space."} }, false);
        }

        Border GuideThreatsFold303()
        {
            return GuideFold("What really threatens you", "Every ult is dangerous, whoever has it. That's why ults don't tell you who counters you. Look at the normal abilities instead: what do they have all the time that takes away what you need?", new[] {
                new[] {"Grounding against flyers", "A flyer who can't fly is a slow target in the open. Thor's lightning dome stops flying for a moment if you cross its edge, and The Thing's haymaker knocks you out of the air."},
                new[] {"CC against divers", "Stuns, sleeps, freezes, hooks and roots. A diver lives by moving, so one stun at the wrong moment ends it. Think of Mantis' sleep, Luna Snow's freeze, Peni Parker's snare, Squirrel Girl's trap."},
                new[] {"Hitscan against flyers", "Nothing to dodge. Know where their hitscan is before you go up."},
                new[] {"Lock-on against heroes who jump around", "Moving well doesn't help against a beam that sticks."},
                new[] {"Range against close fighters", "If you have to get close, whoever hits you all the way there is your problem. Use corners, or let someone else go first."},
                new[] {"Anti-heal against heroes who heal themselves", "Dracula, Blade and Deadpool live off it. Blade, Gambit and Venom can cut it."},
                new[] {"Damage that grows with health, against big tanks", "Wolverine is the known one. More health doesn't save you, distance does."},
                new[] {"Shields against ranged burst", "If your kill needs every shot to land, a shield that drops in between ruins it. Shoot from another side."},
                new[] {"Splash against summons", "Peni Parker's nest, Loki's copies, Namor's squids and Gorr's helpers all go down to area damage."},
                new[] {"CC against heroes it doesn't work on", "Some abilities make a hero unstoppable. Wait until it's over, then stun. Their page lists those moments."},
                new[] {"Three questions for any matchup", "What do I need to do my job? Who over there can take that away? Have they used it yet?"} }, true);
        }

        Border GuideFightFold303()
        {
            return GuideFold("Winning a fight", "", new[] {
                new[] {"Before", "Everyone there, everyone healed, and one place to fight from. If one of you is missing, wait."},
                new[] {"The first kill", "Six against five is the best moment in a fight. Go forward together right away."},
                new[] {"One target", "Three people on one enemy is a kill. Three people on three enemies is healed."},
                new[] {"High ground", "You see more, you're harder to reach, and cover is one step back."},
                new[] {"Off-angle", "A few steps to the side of your team, so they can't face you both. Not so far that nobody can help you."},
                new[] {"Cooldowns", "When their stun, shield or escape has just been used, that's your opening. It's shorter than waiting for an ult, and it comes every fight."},
                new[] {"Ults", "One or two win a fight, four win the same fight and lose the next one. Don't use one in a fight that's already decided."},
                new[] {"When it's lost", "Two down and none of theirs: leave. Dying late costs more than the fight did."},
                new[] {"Swapping hero", "Swap when one of them stops your job every fight. Best while you wait to respawn, or right after you used your ult."} }, true);
        }

        Border GuideRankedFold303()
        {
            return GuideFold("Ranked", "", new[] {
                new[] {"Getting in", "Ranked opens at level 15."},
                new[] {"Ranks", "Bronze, Silver, Gold, Platinum, Diamond, Grandmaster and Celestial have three divisions each, III to I, at 100 points a division. Above them are Eternity and One Above All, which is the top 500."},
                new[] {"Placements", "Your first 10 ranked games of a season decide where you start. Your own play counts too, not only the wins. You keep that rank through the second half of the season."},
                new[] {"Bans", "From Gold III up. Each team bans three heroes, and nobody can play them that match. The teams take turns: one, two, two, one."},
                new[] {"What to ban", "The hero that takes away what your team wants to do, not simply the strongest one. Playing divers? Look at who stuns them."},
                new[] {"Party size", "Any size except five up to Grandmaster. From Celestial up, solo or duo only. During placements, three at most."},
                new[] {"Chrono Shield", "Fills up when you lose. Once full, it saves you from dropping a division one time, then has to fill again."},
                new[] {"Climbing", "Few heroes, one role you're good at and one you can fill. After two losses in a row, take a break."},
                new[] {"Season reward", "You need 10 ranked games in the half-season, and Gold or higher when it ends for the costume."} }, true);
        }

        Border GuideWordsFold303()
        {
            return GuideFold("What abilities do", "", new[] {
                new[] {"CC (crowd control)", "Anything that stops you from acting or moving: stuns, sleeps, freezes, hooks, pulls, roots, knock-ups, slows."},
                new[] {"Tenacity", "Makes CC on you shorter. After about 5.5 seconds of CC, or 6 CC hits, within 7 seconds, the game clears it and gives you 30% Tenacity for 3 seconds. Each CC after that adds 10%, and at 100% nothing can CC you until it ends. So don't put every stun on one person. The patch notes call this rule Chain-CC Protection."},
                new[] {"Unstoppable", "CC doesn't work on them for a moment. You can still shoot them, so save your stun."},
                new[] {"Unyielding", "Can't be knocked around, but stuns still work. The Thing and Devil Dinosaur always have it."},
                new[] {"Invulnerable / untouchable", "Nothing hurts them and CC doesn't work either. Wait it out."},
                new[] {"Grounded", "You can't use your flying abilities for a moment."},
                new[] {"Anti-heal", "Healing on you is cut for a few seconds. Back off when you get hit by it."},
                new[] {"Bonus health", "Extra health on top of your normal maximum, from an ability or a team-up."},
                new[] {"Burst", "A lot of damage in a moment, too fast to heal."},
                new[] {"Sustain", "How long a team or hero can keep fighting through damage."},
                new[] {"Cooldown", "The wait before an ability is back."} }, true);
        }

        Border GuideSayFold303()
        {
            return GuideFold("What players say", "", new[] {
                new[] {"Comp", "Which six heroes a team plays. 2-2-2 means two tanks, two duelists, two strategists."},
                new[] {"Dive", "Jumping onto their back line to kill someone fast."},
                new[] {"Peel", "Turning round to protect your own healers."},
                new[] {"Front line, back line", "The tanks and whoever fights beside them, and the healers and long range behind them."},
                new[] {"Flank", "Going round the side to attack from where they aren't looking."},
                new[] {"Off-angle", "A smaller flank: to the side, but still close to your team."},
                new[] {"Pick", "One kill before the real fight starts."},
                new[] {"Focus", "Everyone shoots the same target. Short calls like \"focus Luna\" win fights."},
                new[] {"Kite", "Moving back while you shoot, so a close fighter never reaches you."},
                new[] {"Trade", "They got one of yours and you got one of theirs."},
                new[] {"Stagger", "Coming back one at a time after a lost fight. Wait and group up."},
                new[] {"Ult tracking", "Remembering which of their ults were just used."},
                new[] {"Throw", "Losing a game you had, usually by going forward one by one."} }, true);
        }

        Border GuideSafeCard()
        {
            var c = new StackPanel(); c.Children.Add(U.Section("Is this OK for my account?", P.Green));
            var items = new[] {
                new[] {"What it reads", "Public web pages, the way a browser does, and files and pictures on this PC. Your UID is only used for your own public pages: rivalstracker.com for your rank and name, and one time also rivalsdata.com if you ask for your past games. Settings > Web turns the web pages off. Looking for a new version on GitHub is separate, see Settings and updates."},
                new[] {"The screen reader", "Off until you use it. It looks at a picture of your screen to copy the end-of-match scoreboard, using Windows' own text reader. The picture stays in memory and is then thrown away."},
                new[] {"Recording a replay", "Only after you press Save this replay. It records the game's window and the game's sound to a video on this PC, never your microphone."},
                new[] {"What it never does", "It never reads or changes the game's files or memory, never adds anything to the game, never draws over it, and never presses a key for you. The enemy team in Counter pick is only what you click."},
                new[] {"The honest part", "Timestream is made by a fan. NetEase and Marvel haven't checked or approved it, so nobody can promise what they will decide. It is built to stay well outside the game."} };
            c.Children.Add(GuideTerms(items)); foreach (var it in items) GuideAdd303("Is this OK for my account?", it[0], it[1]);
            var b = U.Card(c); b.BorderBrush = P.B("#4CCB92", 0.55); return b;
        }

        Border GuideFirstFold303()
        {
            return GuideFold("First steps with Timestream", "About five minutes, and most of it once.", new[] {
                new[] {"1. Add your UID", "You find it in the game on your profile. Timestream uses it for your name and rank, and your profile has to be public in the game for that. Without it everything else still works."},
                new[] {"2. Bring in your past games", "Say yes on the first window, or press the button on Home. Your last 100 or so games come in one time, so your pages aren't empty."},
                new[] {"3. Turn on the collector", "Settings > Collector > Install the collector. From then on your matches are saved while you play. This is the one that makes the most difference."},
                new[] {"4. Set your goal", "The person icon at the top: the rank you want. Home and Ranked then show how far it is."},
                new[] {"5. Play, then look", "After a match, open Home for the short version or Matches for the whole review. The You page gets better with every game: most conclusions need 5 to 20 games."},
                new[] {"It's a beta", "Some parts are new, and most were tried on few PCs. If something is wrong or unclear, the envelope at the top sends it to the person who makes Timestream. No account needed."} }, true);
        }

        Border GuideSettingsFold303()
        {
            return GuideFold("Settings and updates", "The gear at the top. Changes count once you press Save.", new[] {
                new[] {"Window and keys", "The three keys, keeping the window on top, the tray, starting with Windows, and the Start menu."},
                new[] {"Look", "Text size, and whether every card shows where its numbers come from."},
                new[] {"Web", "One switch for every web page Timestream reads. Off means it works with what's saved on this PC."},
                new[] {"Collector", "Install it, start it with the game, keep it up to date, and pick up replay files from Downloads."},
                new[] {"End-of-match screen", "Let Timestream's own screen reader read the scoreboard by itself. Not needed with the collector."},
                new[] {"Recording", "Video quality, sound, where saved replays go, and the folder of your own recorder."},
                new[] {"Updates", "Timestream looks on GitHub for a new version a few times a day, downloads the installer from there and checks that it's the right file. Your player, games and settings stay."},
                new[] {"An update that's needed", "During the beta, some updates install by themselves: you see it 20 seconds ahead and can put it off for 10 minutes. It never starts while Marvel Rivals is open or a replay is being recorded. If it fails twice, Timestream stops trying and you can go on using the version you have."},
                new[] {"Advanced", "How often data refreshes, and when a hero counts as yours."},
                new[] {"Reset to defaults", "Under More. Puts the settings back and keeps your player, goal, games and folders."} }, false);
        }

        Border GuideWatchFold303()
        {
            return GuideFold("Watch a game again", "Three ways, from least to most work.", new[] {
                new[] {"Fight player", "On every game the collector read: both teams, who is up, the kills and your ult on a time bar. It has no map, and the time until someone is back is estimated."},
                new[] {"Replay viewer", "On a game with a replay file: the map from above with every hero moving. Follow one hero, see where they spent their time, or draw on it."},
                new[] {"Keys in both", "Space plays and pauses, the arrows step, Shift + arrows jump from fight to fight, F11 fills the screen."},
                new[] {"Save this replay", "The game only keeps replays for the season. Press Save this replay on a match, then open that replay in the game yourself and play it. Recording starts when the game is in front, and F10 stops it. After 45 minutes it stops by itself. The video stays with that match."},
                new[] {"\"Game starts here\"", "Press it in the video when the match begins. Then the times of your notes, deaths and fights fit the video."},
                new[] {"How big it gets", "10 minutes take up to about 750 MB. Settings > Recording has smaller sizes and the folder. It needs 5 GB free to start."},
                new[] {"Your own recorder", "Attach my video adds one to a game. Or pick your recorder's folder in Settings > Recording, and each game shows the recordings made while it was played. Only names and dates are looked at."} }, true);
        }

        Border GuideTabsCard()
        {
            return GuideFold("Find your way around", "Five pages at the top. The small icons beside them open everything else.", new[] {
                new[] {"Home", "Your rank and the road to your goal, your last game, one thing to work on and your form. Below that: this season's roadmap, skins, new heroes and every past season."},
                new[] {"Matches", "\"This session\" has the games of your latest sitting and their totals. \"Games\" is every saved game, with the one you pick next to it. Filter by Ranked, Quick Play, Reviewed, Saved, Solo, Duo or Stack, and by one hero or one map. \"Read & saved\" has the screen reader and the games you kept."},
                new[] {"You", "Your own play on one page: what to work on, what keeps repeating, how fights go, when you play best, how your deaths split up, your bests and a calendar, then Stats, Hero pool and Proficiency. The buttons at the top jump to each part."},
                new[] {"Your record by", "On You. Your wins by map, party size, team-up, line-up, mode or banned hero. Party size lets you mark a whole sitting solo, duo or stack in one click. Banned hero fills from ranked games your collector watched."},
                new[] {"Heroes", "A page for every hero: how to play them, combos, techniques, abilities, team-ups and which partner to pick, how to beat them, best maps, their win rate against every hero, the last 180 days, earlier seasons, every buff and nerf of the last patches, a place for your crosshair codes, and your own games on them."},
                new[] {"Ranked", "Points to go, wins needed, your rank score over the season, what the first kill decides in your games, and what to fix first."},
                new[] {"Counter pick", "Click the enemy heroes and the best answers show at once, your own heroes first. Add your own team to see what it's missing and which team-ups are one hero away. At the bottom: how your games went against each enemy hero, with a verdict from 5 games."},
                new[] {"Who counters me", "Pick the hero you play. You see what you're weak to, who has it, and what to do about it."},
                new[] {"Tier list", "Who's strong right now in eight tiers, with overall win, pick and ban rates when you point at a hero. Also the rates at the rank you choose, how your own heroes fit in, and which team-ups win more than their two heroes do anyway. \"Season\" shows an earlier season's rates, for every player, and \"Buffs and nerfs\" what each balance patch did. Lower down: NetEase's own numbers, which role line-ups win, and which pairs of heroes win most together."},
                new[] {"Trainer and Challenge a friend", "Both under Practice in this guide. The trainer asks about cooldowns, damage, healing, whose ability it is, team-ups, game sense and trivia, and what you get wrong comes back more often. Pick one hero or role, and easy, normal or hard. In a challenge you and a friend get the same ten questions from a code. Nothing goes online."},
                new[] {"The icons at the top", "Update (what's old and what's new), your player and rank goal, notes, feedback, settings, and ? for this guide, the maps and the patch notes. The pin keeps Timestream above other windows."},
                new[] {"Maps", "Behind the ?. Pick a map at the top to see its layout, the routes, who does well there, and how your own heroes did on it."},
                new[] {"Keys", "F8 shows or hides Timestream over the game, F9 reads the scoreboard and F10 stops a replay recording: change all three in Settings. Esc goes back to the game. F5 updates everything. Ctrl+F searches, and so does just typing a hero's name. Alt+Left, Backspace or your mouse's back button goes back."} }, true);
        }

        Border GuideGamesFold()
        {
            return GuideFold("Get your games in", "A game from the collector, the screen reader or a replay file is a full game by itself: in your list, your stats, your Impact Score and your 7 areas. No website has to list it first. If two of them have the same match, it counts once.", new[] {
                new[] {"Your UID", "For your rank and your name, from your public rivalstracker.com page. If you ask for your past games, the collector reads your last 100 or so from rivalstracker.com and rivalsdata.com, one time. Every newer game comes from the three ways below."},
                new[] {"The collector", "A separate, optional program that reads your screen while you play and hands Timestream a file after each match. Press Install the collector in Settings > Collector (about 20 MB, nothing else to set up). It starts when the game opens and stops when you close it. The bottom line of Timestream says \"In a match\" while it sees one. Press Tab once or twice during the match and leave the end scoreboard up for about 10 seconds. It also saves how long you played each hero. A game you left early is listed as \"no numbers\": it counts as played, but never in your averages."},
                new[] {"The screen reader", "Press F9 while the end scoreboard is showing, or turn on \"Read it by itself\". If it finds your exact name and doubts nothing on your line, the game is added without a click. Otherwise check the orange boxes and confirm your line. Play in Borderless. Game screen picks the monitor if Auto gets it wrong."},
                new[] {"A replay file", "Optional. The most detail, and it works for games you already played. Press \"Open this game to export it\" on a match: your game opens in RivalsData's replay viewer, in your browser. Press Export there with every box ticked. Your Downloads folder is watched for the next half hour, so the file goes in by itself. If Timestream asks for the replay ID, you find it in the game under Career > History. You can also use \"+ Replay\" on a game or \"+ Add\" above the list. If the game isn't listed yet, Timestream asks when it ended and who won."},
                new[] {"Other players", "Kept only as heroes and numbers from replay files and collector files, never by name. A scoreboard you read and save yourself keeps the names on it, on this PC only."},
                new[] {"Fix a hero", "The ✎ on a game sets the hero you really played, or a swap and how much of the game each one got. Your stats follow in a few seconds."},
                new[] {"Solo, Duo, Stack", "\"+ Party\" on a game says how many you queued with. It's only the number, never who. After 3 games of each, You > Stats compares them."} }, false);
        }

        Border GuideMatchFold()
        {
            return GuideFold("Read a match page", "What you see depends on what was saved for that game. A game with only a scoreboard line says so.", new[] {
                new[] {"Full review", "The whole game: what went wrong and right first, then the fights, your deaths, your ults and who killed whom. The buttons at the top jump to a part. Click a fight to see every kill in it."},
                new[] {"Fight player and replay viewer", "The match played back, with who is ahead under the time bar. See Watch a game again. \"Moments to watch again\" jumps to what Coach's read found, and says what to look for."},
                new[] {"Abilities", "Which abilities got your final hits and which killed you. Needs the collector with its extras on. Icons it didn't recognize are counted too."},
                new[] {"Turning point", "The fight after which the winner was no longer behind. Only when nearly every kill was seen."},
                new[] {"Your team", "What your team did well or badly as six, shown when at least 80% of the kills are known."},
                new[] {"Objective, damage and ults", "With a replay file: how far each team got, damage per minute, and every ult with the kills it brought. Some modes don't write the objective into the file; then that part is left out."},
                new[] {"Where you went", "Your track from above, in meters, one round at a time. Click a finding or a death to see that moment on it."},
                new[] {"Scoreboard", "All 12 players, when the game has a replay file or the collector read the end scoreboard."},
                new[] {"Watched only in part", "The collector missed some of the match. A line at the top says which part it saw, and time it didn't see is grey. If it saw under 80% of the kills, the match score and the first kills are left out."},
                new[] {"Analysis", "Your numbers for this game next to your usual on that hero and the average of the lobby."},
                new[] {"Coach & map", "What to do next game, a checklist for watching the replay, a timeline of your deaths and ults, and the map. You can add your own markers and attach your own recording."},
                new[] {"Notes", "Everything you wrote about this game. The ⏱ adds a note with a time. If you attached a video, clicking the time opens it there."},
                new[] {"A fight", "Kills close together: under 15 seconds apart with a replay file, up to 20 seconds without one. With a replay file it counts as won when your team is 2 or more kills ahead."},
                new[] {"Data: \"Check deaths\"", "A number was read off the end scoreboard, but not surely. Point at it to see which numbers and how sure each one is. Compare them with the match in the game's own history."},
                new[] {"\"about 10 min\"", "Nobody read the length of that match, so it's worked out. Numbers per 10 minutes can be a little off."},
                new[] {"Players alive", "A dead player counts as down until the file shows them on the map again. That is read every 5 seconds, so it can be off for a moment."},
                new[] {"\"Wrong\" on a finding", "Press it when a finding isn't true for that game. It goes away, costs nothing in your score, and after three of the same kind that kind stops leading a game."} }, true);
        }

        Border GuideScoresFold()
        {
            return GuideFold("How the scores work", "These are Timestream's own scores. The game doesn't have or show them.", new[] {
                new[] {"Impact Score (0 to 100)", "How your numbers in one game compare with other players of your role in your own games. 50 is typical, 75 or more is a big game, under 25 is a rough one. It uses kills, deaths and assists per 10 minutes, plus final hits, damage, damage taken and healing when they were saved. A lot of damage with few final hits costs extra.", "o"},
                new[] {"Confidence", "How far to trust an Impact Score. High needs the full stat line and enough games on that hero. A score from kills, deaths and assists alone is never High."},
                new[] {"The green and red tags", "One number that was clearly better or worse than usual for your role, by about 30% or more. Point at a tag to see it."},
                new[] {"Match score", "Points per 10 minutes in four parts, compared with your own usual on that hero. Needs a replay file or the collector.", "o"},
                new[] {"Match score: Kills", "Final hit 1, a kill you helped with 0.5, assist 0.25. A kill in a fight you won gives 0.5 more."},
                new[] {"Match score: Staying alive", "A death costs 1. It costs 1 more if you died before getting a kill and the fight was lost, and 0.5 more right after coming back. A death that got a kill back returns 0.5."},
                new[] {"Match score: Ults", "An ult in a fight you won gives 1, and each kill in it 0.5. An ult with no kill costs 1. Holding it too long, or dying with it ready, costs 0.5."},
                new[] {"Match score: Damage or healing", "1 point for every 10% above or below your usual, 5 at most."},
                new[] {"Game impact", "Who did most in one match, for all 12 players. It counts like the match score: kills, assists and fights won, minus deaths. Damage and healing are compared with the same role in that match. Needs a replay file or a match the collector watched.", "o"},
                new[] {"Moments", "Something you add to a game yourself with \"+ Moment\", like a big save or a wasted ult. All of them together can move the Impact Score by 12 at most."},
                new[] {"Tilt Guard", "Shows on Ranked after 2 losses in a row. It also compares how you play after a losing run with how you usually play."},
                new[] {"Hidden MMR (local estimate)", "A guess at how the game rates you, worked out on your PC from how many points your wins give and your losses cost. It is not the game's exact internal MMR and not your lobby's average; the game never shows either. Under 20 ranked games it is a rough guess, and it never replaces your rank.", "o"} }, true);
        }

        Border GuideReviewWordsFold()
        {
            return GuideFold("Words in your match review", "The short reasons beside a death or an ult, and what to do about each.", new[] {
                new[] {"First to die", "You were the first on your team to die, or died before getting a kill, and the fight was lost. Let your tank or a teammate make first contact, then go in."},
                new[] {"Died alone", "No teammate was near when you died. Stay a short walk from someone who can help."},
                new[] {"Back-to-back deaths", "You died again right after coming back. Wait for a teammate before you go in."},
                new[] {"Stayed too long", "The fight was already lost when you died. When two teammates are down, leave and regroup."},
                new[] {"Deaths for nothing", "Most of your deaths got no kill back. If you can't finish the target, leave before your last escape is gone."},
                new[] {"Same killer", "One enemy keeps getting you. Look them up in Counter pick, and know where they are before you go in."},
                new[] {"Died while ahead", "Your team was two or more up when you died, and nobody got a kill back for it. Stay next to a teammate and let them come to you."},
                new[] {"Out of healer reach", "With a replay file: in at least half of your deaths the nearest healer was far away. Look where your healers are before you go in."},
                new[] {"Same place", "With a replay file: several of your deaths were in about the same spot. Come in from another side."},
                new[] {"One ability", "The same ability keeps killing you. Needs the collector's extras."},
                new[] {"The grey line under it", "Why it mattered: who got you, how many were up on each side, and what both teams did after it. It only counts kills when enough of the match was seen."},
                new[] {"Ult held", "Your ult sat ready for a long time. Plan it for the next fight as soon as it's charged."},
                new[] {"Ult, no kill", "It got nothing for you or your team. Wait until an enemy is low or a teammate has started the fight."},
                new[] {"Ult too late", "You used it when the fight was already lost. Use it while the numbers are even, or keep it."},
                new[] {"Died with ult", "You died with your ult ready. If you're about to go down and it can still help, press it."},
                new[] {"Opening kill", "You or your team got the first kill of a fight. Push together right away."} }, false);
        }

        Border GuideNumbersFold()
        {
            return GuideFold("Words on hero and ranked pages", "", new[] {
                new[] {"Tier (BIS, S, A, B, C, D, F, WIS)", "How strong a hero is right now, from BIS (best in slot, one per role) down to WIS (worst in slot). Timestream works it out from ranked games at Celestial and above, so it moves as the season goes. Win rate is half of it, picks and bans a quarter each. It's a guide, not a rule: play what you're good at."},
                new[] {"Win, pick and ban rate", "How often a hero wins, is picked or is banned. From rivalstracker.com, and for 48 hours after NetEase puts out a new set, from NetEase. Heroes with under 300 matches are faded, because small samples jump around."},
                new[] {"All ranks and Celestial+", "The same hero at every rank, and only in the top ranks. A big gap means the hero needs practice, or stops working against good players."},
                new[] {"Which partner to pick", "How often a team-up is picked with this hero, and how much it wins above or below the hero's usual."},
                new[] {"What the first kill decides", "How your fights end when you get the first kill, and when you die first. Under 15 fights it gives numbers and no conclusion."},
                new[] {"Counter rating (+ or −)", "How a hero does against another in duels and teamfights, from counterwatch.gg. Above 0 wins the matchup. It is not a win rate. Ratings from under 100 players are left out of the hero page."},
                new[] {"Best and worst maps", "A hero's win rate on a map, and how many points that is above or below their own average over all ranked maps. From counterwatch.gg, all modes and ranks. \"you 3-1\" is your own record there."},
                new[] {"Per 10 minutes", "Kills, deaths and assists as if every game lasted 10 minutes, so short and long games compare fairly. Yours turns green or red when it's 15% or more from the average player on that hero."},
                new[] {"Day by day", "A hero's ranked win, pick and ban rate for each day Timestream ran this season. A day it didn't run stays missing."},
                new[] {"Yes / Some / —", "Yes: they can stop or naturally beat that enemy. Some: they only soak the damage. A dash: no direct answer."},
                new[] {"Hero pool", "The heroes you do well on. By default that means 2 or more games, and a 50% win rate or a KDA of 3.5. Change it in Settings > Advanced."},
                new[] {"KDA", "Kills plus assists, divided by deaths."},
                new[] {"Wins needed", "Points to go, divided by what a win gives you on average. Losses aren't in it, so real life takes longer.", "o"},
                new[] {"eDPI and cm per 360°", "Your sensitivity times your mouse DPI, and how far you move the mouse for a full turn. Type yours on a hero's page to compare it with pros on that kind of hero. The pro list was typed in by hand and we haven't checked it."} }, true);
        }

        Border GuideProfFold()
        {
            return GuideFold("Proficiency", "", new[] {
                new[] {"Level", "Each hero's level goes up as you play them. The game decides it, Timestream only shows it. It says how much you played a hero, not how well."},
                new[] {"Level out of date?", "Set it by hand with − and +, or paste your RivalsData page: the steps are on the Proficiency part of You. You see every change before you press Apply."},
                new[] {"Points", "Come from repeatable missions: time played, damage, healing, damage blocked, final hits, KOs and assists. Arcade's daily missions aren't counted."},
                new[] {"Time to the next level", "Worked out from the missions and your own numbers. Type your points now and again and it learns your real pace. The line under it says how sure it is.", "o"} }, false);
        }

        Border GuideShareFold()
        {
            return GuideFold("Backups and sharing", "All of this is in Settings > More. Nothing is ever uploaded.", new[] {
                new[] {"Back up my files", "Saves your games, notes, markers and settings in one zip file on this PC. \"Restore a backup\" puts them back."},
                new[] {"Share", "Saves your map markers, coaching cues or a snapshot of your numbers as a file you can pass on yourself. A snapshot never holds your name, UID, replay codes or anything about other players."},
                new[] {"Import", "Shows what a file would add before anything changes. Merging only adds, it never overwrites yours."},
                new[] {"Saved replays", "Videos are too big for a backup. They stay in the folder set in Settings > Recording."},
                new[] {"Stream overlay", "A small page for OBS with today's record, rank, streak and last game. Off until you turn it on in Settings > More."} }, false);
        }

        Border GuideProblemsFold()
        {
            return GuideFold("Common problems", "", new[] {
                new[] {"\"Windows protected your PC\"", "Windows shows this for new programs it hasn't seen often. If you got Timestream from its own GitHub page, click More info, then Run anyway."},
                new[] {"My antivirus flags it", "That can happen to small programs without a paid signature. If you're not sure, don't run it."},
                new[] {"My new game isn't there", "If you pressed F9, look at Read & saved: your line may still need a click to confirm. With the collector, check that it's on in Settings > Collector. No website is asked for your games, so a match nothing on this PC saw needs a replay file."},
                new[] {"Some data says Old", "A website didn't answer or changed. Timestream keeps the last good copy, says so, and tries again."},
                new[] {"A game has no fights or deaths", "Only its scoreboard line was saved. Press \"+ Replay\" on the game to add the rest."},
                new[] {"The recording is black or has no sound", "Set the game to Borderless and don't minimize it. If the sound can't be recorded, Timestream says so and saves the picture alone."},
                new[] {"A key does nothing", "Another program has it. Timestream says so when you save: pick another key in Settings."},
                new[] {"An update won't install", "Get Timestream-Setup.exe from the GitHub page and run it. It installs over the old one, and your games and settings stay."},
                new[] {"Something went wrong", "A message like that means Timestream caught an error and goes on. The details are in data\\error.log (Settings > More > Open data folder). Sending feedback with what you clicked helps."},
                new[] {"\"Hero not recognized\"", "The collector didn't know the portrait, often because of a new skin. The player's numbers still count."},
                new[] {"The screen reader got it wrong", "Play in Borderless and press F9 while the whole scoreboard is showing. Boxes it isn't sure about are orange. It learns hero icons as you save games."},
                new[] {"I can't see Timestream over the game", "Set Marvel Rivals to Borderless, not Fullscreen, then press F8."} }, false);
        }
    }
}
