// Timestream - text and small helpers for the GUIDE tab (what each tab does, safety box, glossary, common problems).
// Honesty rule: a term the sources do not define is marked "our reading" (our best guess at what it means), never
// presented as an official definition. Keep it short, plain and friendly.
using System;
using System.Collections.Generic;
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

        Border GuideSafeCard()
        {
            var c = new StackPanel(); c.Children.Add(U.Section("Is this OK for my account?", P.Green));
            c.Children.Add(GuideTerms(new[] {
                new[] {"What Timestream does", "It opens public web pages the way a browser would and shows them in its own window: rivalsvision.com, rivalstracker.com and marvelrivals.com, counterwatch.gg (counter ratings, hero numbers per map), static.dotgg.gg (map layout pictures), Steam news (skins and store), GitHub (update check) and the official season trailer's picture from YouTube. Timestream never contacts RivalsVision's /api/ itself; the optional browser helper (MATCH > ▸ HOW TO) passes on your own data that your browser already loaded, on this PC only. Your UID is only used to open your public profile page."},
                new[] {"The optional screen reader", "The MATCH tab can look at a picture of your screen, with Windows' own text reader, to copy the end-of-match scoreboard. It only looks at pixels. The picture stays in memory and is thrown away."},
                new[] {"What it never does", "It does not touch Marvel Rivals' memory or process: nothing injected or hooked, and no game files read or changed. It draws nothing inside the game and never shows anything the game hides (like enemy picks). LIVE MATCH only reads your own public RivalsVision profile and public match pages, the same pages anyone can open in a browser. Heroes you type into Counter Pick are only what you click."},
                new[] {"The honest part", "Timestream is a fan-made, unofficial tool. It is not made, checked or approved by NetEase or Marvel, so we can't speak for them or promise what they will decide. We built it to stay well outside the game."} }));
            var b = U.Card(c); b.BorderBrush = P.B("#3DDC97", 0.55); return b;
        }

        Border GuideTabsCard()
        {
            return GuideFold("What each tab does", "Keys 1 to 9 jump between tabs. Typing anywhere searches heroes.", new[] {
                new[] {"HOME", "Where Timestream opens: days left in the season, the season's new hero and the next one once it's officially announced. With your UID it's your page: your rank, the wins your goal needs before the season ends, your last game, your top heroes and the one thing to work on. At the bottom: ALL SEASONS, every season's name and the heroes it added, with WATCH THE TRAILER for the next one."},
                new[] {"HEROES", "One page per hero: combos, abilities, ult, what stops them, team-ups (each with its win rate and tier this season) and what to call out. \"Learn advanced tech\" also has Twitch buttons for players who are great on that hero. Only channels we could confirm are listed, so it grows slowly. The Sens card on each hero page: type your sens and mouse DPI (Timestream never reads the game's files) to see your eDPI (DPI × sens) and cm per 360°, next to pros who play that style (hitscan / precision, flex, dive) and the median of all pros. Pro numbers come from pro-sens.json, a user-supplied list that Timestream hasn't checked. cm per 360° = 52,251 ÷ eDPI (Marvel Rivals turns 0.0175° per mouse count at sens 1). Tick \"set in-game\" once it's set in Marvel Rivals."},
                new[] {"COUNTERS · WHO COUNTERS ME", "COUNTERS has two pages, picked with the switch at the top. Pick the hero you play. It lists the enemy heroes that cause you trouble and why."},
                new[] {"COUNTERS · COUNTER PICK", "ENEMY TEAM: click the hero you want to beat and the picks show at once. Press + to add more of their team (up to 6) and everything updates. QUICK LOOK under the enemies gives the top 3 picks, your best pool hero and the one thing to watch; FULL BREAKDOWN and CALL OUTS jump down to the details. MY TEAM: click your own team (typed by hand, nothing is read from the game) to see what it is missing, which team-ups you already have and who to add next. With your team typed in, ADD NEXT and SWAP TO favour heroes that switch on a team-up with it, more for team-ups that win more this season, and SWAP TO marks them with a green TEAM-UP badge and its win rate."},
                new[] {"TIER & META", "RivalsVision's tier list, plus win, pick and ban rates by rank from rivalstracker.com."},
                new[] {"MY POOL", "The heroes you play most, with advice on what to play. Needs your UID."},
                new[] {"STATS · PROFICIENCY", "STATS has two pages too (STATS and PROFICIENCY). Your in-game hero levels, from your public profile. If they are out of date, set a level by hand, or use \"Paste from RivalsData\": 1) press OPEN MY RIVALSDATA (it opens in your web browser), 2) click the word Proficiency on that page, 3) click once on an empty part of the page, 4) hold Ctrl and press A (the page turns blue), 5) hold Ctrl and press C (copies it), 6) come back to Timestream: the levels show up by themselves, then press APPLY. If nothing shows, click in the box and hold Ctrl and press V to paste. Pasting the link alone doesn't work: RivalsData doesn't allow apps to read its pages, so it needs your copy. For 10 minutes Timestream watches for that copy; anything else you copy is ignored and not kept. You see every change before you press APPLY. Timestream never downloads or reads RivalsData itself: your browser shows the page and you copy it."},
                new[] {"STATS · YOUR STATS", "Your numbers on one hero, your saved games, and a proficiency goal: how long to the next level. The time now learns from your own games: enter your points now and again (type them in POINTS INTO LV, or READ POINTS FROM A SCREENSHOT of the hero's Proficiency tab in the game; Windows reads the picture on this PC). From the points you gained and the minutes you played in between, Timestream works out your real pace, and the line under the TIME tile says how sure it is (rough, low, medium, high). Until it's medium, the time comes from the game's mission rewards. MY POOL and PROFICIENCY show the same time. The Impact Score card scores your last 30 games 0-100 (see the glossary), and the last game recap says what moved its score. LATEST SESSION on the same card groups games less than 45 minutes apart: games and wins, their Impact Score against your usual, the change from the game before, rank points, and up to two per-10-minute stats furthest from what your role usually does. Under it, SEASON WRAPPED tells your season so far from the games Timestream saved (Quick Play + Competitive): games and wins, time played, best streak, MVP/SVP, top heroes, best hero by Impact Score, Impact Score by week, your best game, best and hardest map (3+ games), and the replay codes you saved this season with their tags. Click its title to fold it."},
                new[] {"RANKED PLAN", "Your road to a rank goal, with rank crests, a score graph, and a checklist built from your own replays' numbers. Crests are small pictures fetched on UPDATE; if one is missing you just see the rank name."},
                new[] {"MATCH: LIVE MATCH", "Top of the MATCH tab. Shows whether you're in a match (from your public RivalsVision profile: every 60 seconds while Marvel Rivals is running (only the process name is checked) and every 10 minutes otherwise, from any tab; Settings > MATCH turns the tracker off), your last 10 matches with their replay codes (COPY, ☆ SAVE to keep a code; each saved code can get tags and a short note (+ TAGS / NOTE), and the tags above the list filter them), a SOLO / DUO / STACK chip on each game (click to tag it; the Solo / Duo / Stack pills filter by it), and ▸ SCOREBOARD for both teams' heroes, K/D/A, damage, healing, ranks and bans. While you're in a match, THIS MATCH shows how long it has run, this session's wins and losses, and your targets per 10 minutes for your usual heroes (what you average in your good games). When the match ends, Timestream refreshes your profile and shows the game's Impact Score and pills, also as a tray note; once this session has 2 or more games, the note adds \"This session: …\". ▸ PLAN THIS MATCH: click your hero and their heroes to see their comp, what stops you and who to swap to (you click it in; nothing is read from the game). Replay codes go into Marvel Rivals under Career → Replays. Only your own codes are saved (data\\replays.json); other players are shown, never stored. If live match is switched off in Settings, the card says so: PLAN THIS MATCH still works, and the match reader below reads the Replay ID off your end-of-match screen. ▸ HOW TO (under it) explains everything, including the browser helper that passes your replay analysis from your RivalsVision tab to Timestream. Under it, LAST GAME shows your latest game's Impact Score and what moved it."},
                new[] {"MATCH: SECOND SCREEN", "Keep Timestream on your other monitor: READ MY SCREEN NOW (and the hotkey) reads the screen Marvel Rivals is on, found by its window title (the game itself is never touched). With two or more screens, GAME SCREEN lets you pick AUTO or a screen number. Play in Borderless so the game stays on its screen when you click over to Timestream."},
                new[] {"MATCH (beta)", "Press F9 on the end-of-match scoreboard. Timestream reads the 12 players from a picture of your screen; you fix any mistakes and save it. It is a beta: it can miss or misread, which is why you check it. Automatic mode is OFF unless you switch it on (setup window or Settings). When on, only while Marvel Rivals is the window in front, it takes a small picture every few seconds to look for the scoreboard headings \"Medals\" and \"Final Hits\". Only if both are there does it read the board and tell you from the tray. It never saves or sends that picture, and it never clicks or presses anything in the game."},
                new[] {"GUIDE", "This page. Its PATCH NOTES switch (top of the page) lists what changed in every version."},
                new[] {"The PLAYER menu", "Top bar. Change your UID, rank goal and permissions (the setup window) and open your RivalsVision, RivalsData and Tracker.gg profiles."},
                new[] {"What's new", "Bottom-right link, or GUIDE › PATCH NOTES: the patch notes for every version. A small note also shows once after an update."},
                new[] {"F8 and F9", "F8 shows or hides Timestream over the game (play in Borderless so it can show). Esc goes back to the game. F9 reads the scoreboard."} }, true);
        }

        Border GuideStatsFold()
        {
            return GuideFold("Glossary: your stats", "These come from RivalsVision's replay review of your games. RivalsVision doesn't explain most of them, so \"our reading\" is our best guess, not an official meaning. \"Typical\" is RivalsVision's average for players at your rank. Each one ends with one thing to do about it.", new[] {
                new[] {"In a dead lane", "How often you were in a \"dead lane\" during fights. Not defined by RivalsVision. We read it as being cut off from where the fight is happening. A small number for most players. Do this: before you peek, check that at least one teammate could reach you in a few seconds.", "o"},
                new[] {"Exposed without healer sight", "Fights where you were somewhere a healer could not see or reach you. Do this: before you take an angle, look back once and find your healer.", "o"},
                new[] {"Focus with team", "How much of your damage goes on the same enemy your team is hitting. Do this: when a teammate's shots land on someone, switch to that target.", "o"},
                new[] {"Shot the low target / Damage that finished", "Did you go for the enemy who was already low, and how much of your damage ended up finishing kills. Do this: after every hit you land, check the health bars and switch to the lowest one in reach.", "o"},
                new[] {"Time to damage", "How quickly you start dealing damage once a fight starts. Lower is faster. Do this: stand where you can already see the enemy's path before they arrive, not around a corner.", "o"},
                new[] {"Caught in crossfire", "How often you were hit from two sides at once. Do this: pick spots with a wall at your back or side, so only one direction can shoot you.", "o"},
                new[] {"Punished after a cooldown", "Dying soon after you used an escape or big ability and it was still recharging. Do this: after you use your escape, step back until it is ready again.", "o"},
                new[] {"On target while firing / Accuracy / Crosshair placement", "Aim numbers. Crosshair placement looks like the angle between your crosshair and where enemies are; smaller is better. Do this: while you walk, keep your crosshair at head height on the corner they will come from.", "o"},
                new[] {"Fight swings", "Fights where you changed who was winning. Do this: keep one big cooldown for the moment a fight is close, instead of opening with everything.", "o"},
                new[] {"Ults that got something / Kills during ult / Advantage gained in ult / Died with ult up", "How useful your ults were, and how often you died with one ready. \"+0.9 players\" means roughly one more player on your side after the ult. An ult with no kills that still forced 2 or more enemy cooldowns or stopped their push was a good trade. Do this: if you are about to die with ult ready, use it; otherwise wait until enemies are grouped or their escape is used.", "o"},
                new[] {"Opening kill → fight won", "When you or your team got the first kill of a fight, how often that fight was won. Do this: when your team gets the first kill, push forward together right away instead of waiting.", "o"},
                new[] {"Avoidable deaths", "Deaths RivalsVision's review marks as mistakes, with a reason such as \"dove without follow-up\" or \"overextended\". The next glossary explains each reason.", "o"},
                new[] {"Died after the fight was lost", "Deaths that came after the fight was already decided, so staying cost you. Do this: when two teammates are down and you can't win, back off to the next fight.", "o"} }, false);
        }

        // RivalsVision's replay notes on deaths and moments (TODO 2026-12-13: explain "outgunned" and the other titles).
        // Meanings come from how RivalsVision itself groups them in its replay data: "Opening pick: …" moments sit beside
        // "First dead, …" notes and its count of first deaths per fight; "overextended" is its "chased" cause; "fought far
        // ahead of their tank" is its "frontPressure" cause. RivalsVision gives no definitions, so each is marked "our reading".
        Border GuideDeathsFold()
        {
            return GuideFold("Glossary: how you died, and good moments", "RivalsVision's replay notes name the reason for each death and each good moment, for example \"Opening pick: outgunned 2v1\". RivalsVision doesn't define these words; the meanings below are our reading of how it uses them. Each ends with one thing to do.", new[] {
                new[] {"Opening pick", "You were the first player to die in that fight. The first death decides most fights, so this is the death to fix first. The words after the colon say why. Do this: in the next fight, be the second player to take damage, not the first.", "o"},
                new[] {"Outgunned (2v1, 3v1 …)", "You died fighting more enemies than there were teammates helping you: \"2v1\" means two enemies on you and nobody on your side close enough to help. Do this: before you shoot, count who can see you and who can help you; if they have more, back off.", "o"},
                new[] {"Overextended", "You kept chasing or pushing past where your team could follow, and got caught there. Do this: after each pick, walk back to your team before you look for the next one.", "o"},
                new[] {"Too far ahead of the tank / Way too far ahead / Fought far ahead of their tank", "You were fighting in front of your own frontline, so you took the hits your tank should take. Do this: keep your tank between you and the enemy; if you can see their backs, you're too far.", "o"},
                new[] {"Pushed ahead while the supports were dived", "You kept pushing while enemies were on your healers, so nobody was healing you. Do this: when your healers are jumped, turn around and help them first.", "o"},
                new[] {"Dove without follow-up / Dove in alone", "You jumped into the enemy before anyone on your team could join you. Do this: go in when your tank goes in, or when their escape or stun is already used.", "o"},
                new[] {"Arrived early, alone / Went in early, alone / Caught alone / Drifted alone from the stack", "You reached the fight or an angle before your team, or wandered away from it, and were picked off on your own. Do this: walk to the next fight with at least one teammate.", "o"},
                new[] {"Walked into a locked lane / Entering an uncovered lane", "You walked into a lane the enemy was already watching, with no cover and no teammate covering it. Do this: if you can't see a way to cover before you step out, don't step out.", "o"},
                new[] {"No healer sight (for 6 s, 8 s …)", "For that many seconds before you died, none of your healers could see you. Do this: count to three while you're out of their sight, then step back into it.", "o"},
                new[] {"Stayed after the fight turned / Kept fighting as the team backed up", "Your team had lost the fight or was backing off, and you stayed. Do this: when your team backs up, back up with them and regroup for the next fight.", "o"},
                new[] {"Died with ult ready / Unused ult in a lost fight", "You died in a lost fight with your ult charged. Do this: if the fight is lost and you can still change it, use the ult; if not, leave alive and keep it for the next fight.", "o"},
                new[] {"Drew attention (from 3, including both healers …)", "Good: that many enemies turned to deal with you, and your team got kills meanwhile. A death here can still be a good trade. Do this: keep doing it when your team is ready to follow, and leave once they have the kills.", "o"},
                new[] {"Peeled (X off Y)", "Good: you made an enemy stop attacking your teammate, usually your healer. Do this: keep checking on your healers between your own fights.", "o"},
                new[] {"Shut down / Stopped (X's flank)", "Good: you stopped an enemy who was coming at your team from the side. Do this: keep watching that same side the next time the fight starts.", "o"},
                new[] {"Baited out an ult / Ult forced cooldowns", "Good: the enemy used an ult, or two or more cooldowns, on you, so they no longer have them for the fight. Do this: tell your team right away so they push while it's gone.", "o"},
                new[] {"Pressured healers / Hit their healers, broke the stall", "Good: your damage on their healers stopped them healing, and the fight that was stuck in place started moving your way. Do this: when a fight stalls, look for their healers first.", "o"} }, false);
        }

        Border GuideNumbersFold()
        {
            return GuideFold("Glossary: tiers, ranks and numbers", "", new[] {
                new[] {"Tier list (S+, S, A, B…)", "RivalsVision's ranking of heroes from strongest to weakest. It moves with patches and with what players do. A guide, not a rule. Pick what you play well.", "o"},
                new[] {"Win rate, pick rate, ban rate", "Share of games a hero won, was picked in, or was banned in. Rows with fewer than 300 matches are faded because small samples jump around."},
                new[] {"Counter: YES / SOME / -", "YES: a hard counter. SOME: only soaks damage, doesn't beat them. -: no direct answer. Ranked by win rate."},
                new[] {"Team shape", "Whether your team has a tank and healer and not too many damage heroes, and which enemy ults you can interrupt."},
                new[] {"Rank score, points to go, net wins", "Points inside your rank. \"Net wins needed\" is wins minus losses, an estimate that assumes about the same points per win each time. Real games vary.", "o"},
                new[] {"KDA", "(kills + assists) ÷ deaths. If you had no deaths it divides by 1."},
                new[] {"Impact Score (0-100)", "Timestream's own score for one game, not the game's. Your kills, deaths and assists per 10 minutes (and final hits, damage, damage taken and healing once your public match page has been read) against what players of your role did in your own games. 50 is typical, 75+ a big game, under 25 a rough one. Dealing lots of damage with few final hits costs extra. ▲ and ▼ lines show what moved the score most. CHECK on STATS says how well it agrees with RivalsVision. It has one automatic mode: per-10-minute stats against your role (the full stat line when your public match page was read, kills, deaths and assists otherwise); it never reads replay events.", "o"},
                new[] {"Latest session", "Games less than 45 minutes apart count as one session. The Impact Score card on STATS shows how many you played and won, their Impact Score against your usual, the change from the game before and your rank points, plus up to two ▲/▼ lines: the stats per 10 minutes furthest from what your role usually does. The live tracker only knows whether you're online or in a match, and stats arrive once per finished game, so these are game-to-game swings, never round by round. Fights, setups and saves need replays, which Timestream doesn't read. Do this: before you queue again, read the ▼ line and pick that one stat to fix next game.", "o"},
                new[] {"Insight pills", "The green ✓ and red ✗ tags under a game's Impact Score. Each compares one ratio with the typical for your role in your games: deaths per 10 minutes, kills + assists per death, final hits per 10k damage, healing or damage taken per 10 minutes, healing per death. Only clear differences (about 30% or more) get a pill. Point at one for the numbers.", "o"},
                new[] {"Impact (beta)", "The older score (−3 to +3), still shown for ranked if no Impact Score could be worked out: kills + half your assists − deaths per 10 minutes, lined up with RivalsVision's replay score. No longer used on the Tilt Guard card.", "o"},
                new[] {"How sure (proficiency)", "How much of your own play the proficiency time is based on. Rough = no readings yet (mission rewards only). Low = some, not used yet. Medium = 30+ minutes of play between readings, used. High = 90+ minutes and 2+ readings that agree.", "o"},
                new[] {"Local SR / recent-window trend (estimate)", "Marvel Rivals never shows the rating it matches you by. The card on RANKED PLAN estimates a local SR from your own saved ranked games: when your wins give more points than your losses cost, the game rates you above your rank, and the other way round. Estimate = your rank points + 400 × (points per win − points per loss) ÷ (both added), at most 3 divisions either way, with a range that narrows as games add up (rough under 10 games, low under 20, medium under 40, high after). It also shows your ranked streaks, the trend of the last 10 games and how many games to the next division at your win rate. Nothing is read from the game. Do this: when it says above your rank, keep queuing; when it says below, stop after 2 losses.", "o"},
                new[] {"Tilt Guard", "After a match, a short nudge when you've lost 2 in a row (Quick Play + Competitive) or your last 3 games scored 15 or more below your usual Impact Score. The card on RANKED PLAN and STATS compares your win rate and Impact Score right after losing runs with your usual. Settings > MATCH turns the nudge off. Do this: when it shows, take 10 minutes away before the next ranked game.", "o"},
                new[] {"Share files", "Settings > SHARE / IMPORT saves one file you move yourself (USB stick, a chat you pick): MY MAP MARKERS (your markers and route notes), MY COACHING CUES (pinned focus and one-game habit) or MY SNAPSHOT (your rank, Impact, hero and map results, party split, how you die). A snapshot never holds your player id, name, replay codes, match ids or anything about other players, and Timestream refuses to save a file that does. IMPORT A FILE checks the file (size, shape, every entry), shows what it would add, and changes nothing until you press MERGE. A merge only adds: maps, markers and route notes you don't have; your coaching cues are replaced only if you tick it. Your markers file is copied to data\\backups first. A snapshot is only shown, never saved. Nothing is ever uploaded or synced.", "o"},
                new[] {"Replay events", "While or after you watch your replay, type or paste what happened, one line each with its time: 04:12 First pick on enemy healer · 06:40 Wasted support ult · 08:15 Staggered death. ⏱ on MATCH > PASTE EVENTS shows how each line is read before you add it. Each becomes a moment on that game: it moves the Impact Score (at most ±12 in all) and shows an estimated win swing, a rough guide to how much a moment like it usually moves a fight (first pick +8%, wasted ult −6%, staggered death −4%…). Don't type player names (anything after @ is dropped). Nothing is read from the game or the replay file.", "o"},
                new[] {"How you die", "Optional: when a note on MATCH (⏱) is about a death, pick why: picked first, staggered (came back alone), traded, forced by an enemy ult, out of position, caught alone / flanked, or no escape left. + MOMENT on LAST GAME has the same list. Each tag adds or takes a point or two from that game's Impact Score (traded = 0), and STATS > HOW YOU DIE counts them; after 3 tagged games it names your most common cause with a tip. Your own tags replace RivalsVision's review moments for that game. Nothing is read from the game.", "o"},
                new[] {"Impact confidence", "The badge next to a game's Impact Score says how far to trust it. HIGH needs a full stat line (your public match page) plus enough games on that hero and enough lobby players to compare with; a confirmed hero (✎ on MATCH) and your own notes on the game raise it; a hero swap with an unknown split lowers it. A score from kills, deaths and assists alone is never HIGH. Ranked games are compared with your ranked lobbies, Quick Play with Quick Play. Deaths always count against you: fewer per 10 minutes = higher. Sub-role factors (dive, anchor, hitscan, main healer…) come from subroles.json next to Timestream.exe and are used only for heroes you move into \"checked\" there.", "o"},
                new[] {"Replay notes and your video", "⏱ next to a game on MATCH opens a quick note box: the time in the replay (3:40, or 1:02:03 for a long recording) and what happened. Adding a note saves that replay to your list (★), so the code stays with your notes. Every time in a note is a link. With your own recording attached (▶ ATTACH MY VIDEO: you pick the file; Timestream keeps only its path, never copies it, never looks in folders, and refuses files in game, Steam or launcher folders) a time opens it at that moment in a small player, with your notes as jump buttons. Without a video, a time copies \"3:40 · Replay ID …\" so you can open the replay in Marvel Rivals (Career → Replays) and scrub there. BACK UP keeps the path only.", "o"},
                new[] {"Hero fix and swaps", "The hero on each game comes from one rule, the same on MATCH and STATS: your own fix first (✎ next to the hero on MATCH), then the heroes your own public match page lists when you switched (shown as \"Spider-Man + Rogue?\": the page doesn't say for how long, so it counts as an even split), then RivalsVision's one hero. A fix can name a swap and how much of the game each was played (75 / 50 / 25%); your ledger counts each hero by that share. After a fix, Timestream rebuilds STATS from your saved files within seconds (no downloads). RESET goes back to RivalsVision's hero. Do this: fix games where you switched early, so your hero win rates stay true.", "o"},
                new[] {"Solo / Duo / Stack", "Your own tag on a game: SOLO (alone), DUO (2) or STACK (3 or more in your party). Click the chip on a game on the MATCH tab: solo > duo > stack > solo; right-click clears it. A tag you set is confirmed (solid chip). SOLO? / DUO? / STACK? with a dashed border is unconfirmed: guessed from your own public party size, or carried from your last confirmed game within 90 minutes (both off by default, Settings > MATCH). One click confirms it. Only the size is kept, never who was in it. The STATS card splits win rate, Impact Score and rank points by confirmed tags only (Quick Play + Competitive, 3 games per group first). Do this: if STACK is well above SOLO, queue ranked with your friends.", "o"},
                new[] {"\"saved\" on a hero", "Numbers from games you saved in the MATCH tab, not from RivalsVision."} }, false);
        }

        Border GuideProfFold()
        {
            return GuideFold("Glossary: proficiency and missions", "", new[] {
                new[] {"Proficiency", "Each hero has a level that goes up as you earn points playing it. The game decides the levels; Timestream just shows them."},
                new[] {"Missions", "Repeatable tasks that give points. Types: time played, damage, healing, damage + healing, damage blocked, final hits (the killing blow), KOs, and KOs + assists. Arcade's daily missions aren't counted."},
                new[] {"Time to next level", "Our estimate from the mission list and your own numbers per 10 minutes. If a mission has no numbers yet, the time shows longer than it really is.", "o"} }, false);
        }

        Border GuideProblemsFold()
        {
            return GuideFold("Common problems", "", new[] {
                new[] {"Windows says \"Windows protected your PC\"", "That is SmartScreen. It shows this for any new program it hasn't seen many times. Click More info, then Run anyway, only if you got Timestream from where you meant to."},
                new[] {"My antivirus flags it", "Small unsigned programs sometimes get flagged by mistake. You can check the file yourself or skip it. If you're unsure, don't run it."},
                new[] {"Stats aren't updating", "Press UPDATE (top bar). The sites update on their own schedule, so a game can take a while to show. Check that your UID is right in the PLAYER menu. If a page changed shape, Timestream keeps the last good copy and says the data is old."},
                new[] {"The match reader missed or got something wrong", "It's a beta. Play in Borderless, press F9 while the full scoreboard is showing, then fix the names and numbers by hand. It gets better at hero icons as you save games."},
                new[] {"Can't see Timestream over the game", "Play Marvel Rivals in Borderless, not Fullscreen, then press F8."} }, false);
        }
    }
}
