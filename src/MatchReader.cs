// Timestream - Match reader page, setup/upgrade flow, "What's new" popup and Patch notes.
// The reader only looks at a picture of the screen (or a screenshot file the user opens). See ScreenReader.cs for the safety rules.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public class PatchNote
    {
        public string Ver, Date, Title; public string[] Items;
        public PatchNote(string ver, string date, string title, params string[] items) { Ver = ver; Date = date; Title = title; Items = items; }
    }

    public partial class MainWindow
    {
        // Bump SetupVersion when a release adds something people should look at in the setup window:
        // everyone whose saved setup_version is lower is sent to the setup window once after updating.
        public const int SetupVersion = 2;

        // PATCH NOTES. Every release adds one entry at the TOP (release.py refuses to publish without an entry for the new version).
        // After updating, each person sees the newest entry once as a small "What's new" popup; all entries stay in the PATCH NOTES tab.
        static readonly PatchNote[] Notes = new[] {
            new PatchNote("3.0.2", "2026-12-23", "Time on every hero, and games without a scoreboard",
                "Swapped heroes? With collector 0.9.2 the match page shows how long you played each one, and your stats count each hero by its real share of the game.",
                "A game you left before the scoreboard is now listed too, marked \"no numbers\". It counts as played, won or lost, but never in your averages.",
                "The trainer has a new part, Game sense: 36 situations with the reason behind the best answer.",
                "Collector 0.9.2 finds the killer more often when the name in the kill feed was only partly read. It installs by itself while the collector is on."),
            new PatchNote("3.0.1", "2026-12-23", "The collector updates itself, and saves games it used to lose",
                "While the collector is on, Timestream keeps it up to date by itself: it looks when Timestream starts, right after a game and every four hours, never during a game. A switch in Settings > Collector turns that off.",
                "Collector 0.9.1: a game is no longer lost when the end scoreboard closes before VICTORY or DEFEAT is up.",
                "Swapping heroes: a game now counts for the hero you played longest, and lists the others. Before, it counted for the last one.",
                "Quick Play and Competitive are told apart without needing the loading screen.",
                "More of your own deaths are found, also after a swap.",
                "The collector now reads ultrawide screens (21:9 and 32:9). This is new and hasn't been tried in many games yet."),
            new PatchNote("3.0.0", "2026-12-23", "A new look, five tabs, and a full page for every match",
                "New look: calmer colors, tighter spacing and less text on every page. The old Classic look is gone.",
                "Five tabs: Home, Matches, You, Heroes and Ranked. The guide, maps and patch notes are behind the ? at the top.",
                "The text is rewritten all over the app: a new guide, plain words, and the same names everywhere. Most buttons no longer shout in capitals.",
                "Home starts with your last game, one thing to work on and your form. Skins and the season are below.",
                "This session: a page in Matches with the games of your latest sitting, their totals next to your usual, and the full page of each game. It stays until you start a new one.",
                "One update button: the round arrow at the top (or F5) gets everything, and most of it happens by itself. Right-click it to see how old everything is.",
                "Read & saved is short now: the games you saved, your notes, and the screen reader.",
                "Matches: every saved game in a list, and the game you pick next to it. The score puts your team first, and rows show your place, MVP or SVP, and rank points. Filter by Ranked, Quick Play, Reviewed, Saved, Solo, Duo or Stack.",
                "Full review: what cost you the game or won it, every fight, every death with who was alive and how far help was, what each ult got, and who killed whom. How much you see depends on what was saved for that game.",
                "Replay files: export your own game from RivalsData's replay viewer and add it with + Replay. It fills the whole review, even for games you already played. If the game isn't in your list yet, Timestream asks when it ended and who won. Other players' names are never kept.",
                "Match score: kills, staying alive, ults, and damage or healing, against your usual on that hero. Click a part to see every point in it. A game with a replay file, or one your collector watched, also shows everyone's impact, with their place out of 12.",
                "Is a finding not true for your game? Press Wrong. It goes away, and three of the same kind stop it leading a game.",
                "You is one page: what to work on first, what keeps repeating, then your stats, hero pool and proficiency.",
                "Heroes: how to play, combos, techniques and matchup tips are now Timestream's own text for all 56 heroes. Each page also shows your own games on that hero.",
                "Hero pages show best and worst maps, who the hero beats and loses to, your kills, deaths and assists next to the average player, and win, pick and ban rates day by day (saved from now on).",
                "Maps: buttons for every ranked map at the top, the routes next to the picture, and how your own heroes did there.",
                "The guide has a search box.",
                "Fix: a hero could vanish from the app when a website sent an empty page for them. The last good copy stays now.",
                "Ranked says your rank once, at the top, then how far your goal is.",
                "The full review of a replay file also shows the objective, both teams' damage over time, every ult in the match and where you went. Click a finding or a death and the match flow and your track jump to that moment.",
                "You: a calendar of the days you played, your best games, and your record by map, party size, team-up, line-up and mode. A game that ranks among your best on a hero says so.",
                "Hero pages: your records and a line of your games on that hero, players to watch on YouTube and Twitch, and a place for your crosshair codes.",
                "Tier list: Timestream's own list from ranked win, pick and ban rates, for the rank you choose. Hero pages and the hero list use the same letters. The RivalsVision list is one click away. Below it: which team-ups win more than their two heroes do anyway.",
                "Maps: where you die, from every game with a replay file on that map.",
                "Drop many replay files, or a whole folder, on the window to add them in one go.",
                "Install the collector with one click in Settings: it reads your screen while you play, fills in your games by itself and keeps itself up to date. Optional.",
                "Less to do by hand: replay files you export are picked up from your Downloads folder by themselves, the collector starts and stops with the game, a new game opens first in Matches, and Timestream can start with Windows in the tray. Each has a switch in Settings.",
                "Fix: damage blocked from your end-of-match screen was counted as damage taken, and a number nobody read was sometimes judged as a zero.",
                "Season Wrapped as cards you can click through and save as a picture. Your name isn't on them.",
                "Stream overlay for OBS: today's record, rank, streak and last game. Off until you turn it on in Settings.",
                "The guide has an ability trainer: cooldowns, damage, healing, durations, whose ability it is and team-ups. What you get wrong comes back more often.",
                "Gone: RivalsVision's live status, replay codes, scoreboards, browser helper and buttons. Hero facts, the tier list and your match list still come from public web pages.",
                "Fix: with your points just under a division and demotion protection holding, Timestream now shows the division the game shows. 2.0.4 and 2.0.5 showed the one below."),
            new PatchNote("2.0.5", "2026-12-19", "One rank everywhere, optional collector switch",
                "HOME shows the same rank as RANKED PLAN and YOUR SEASON: it comes from your rank points (for example Gold I (3876 pts)), not the profile's division label. The rank crests and the tier list's rank filter use it too.",
                "Fix: HOME showed no rank line at all when the rank crest picture was missing.",
                "Settings > COLLECTOR (OPTIONAL): \"Use optional local collector (inbox mode)\". Off by default. It explains what the separate Timestream-Collector does (screen OCR of your scoreboard and HUD, match files into %AppData%\\Timestream\\inbox) and what it never does (no game memory, no injection, nothing bundled in Timestream), with OPEN INBOX FOLDER, VIEW INGEST_CONTRACT.md and a live inbox status.",
                "HOME asks about it once (USE THE INBOX / NOT NOW). Once you answer or close it, it never shows again."),
            new PatchNote("2.0.4", "2026-12-18", "Coach's Read always has a read, pace bands, your rank first",
                "COACH'S READ never says \"Nothing stood out\": it compares your deaths, kills + assists, damage, final hits or healing per 10 minutes with your usual and the lobby, adds MVP / SVP, losing runs and the collector's openings, fights and ults, and gives a headline, 2-3 next-game directives for the hero you played and a VOD checklist with clickable times.",
                "Fix: COACH'S READ compared your deaths with a lobby number that had been converted to per 10 minutes twice (it was already per 10 minutes), which made the lobby look worse on short games.",
                "2D MAP REPLAY: PACE bands cut the game into time slices coloured by your markers (click = jump there), your markers sit on a time lane on the map when no position was captured, and play is smoother.",
                "MATCH > ANALYSIS fills from your collector file or your confirmed screen read when there is no match page, and says where the numbers came from.",
                "RANKED PLAN: YOUR RANK comes from your rank points (100 a division) and leads the page; the local SR estimate is shown as calibration only, with its confidence weight.",
                "PROFICIENCY says which saved games its counters include (collector, screen read); typed levels say MANUAL OVERRIDE.",
                "TIER & META: YOUR POOL AGAINST THIS TIER LIST: comfort swaps, low samples, role gaps and team-up gaps from your own ranked, Quick Play and 18v18 games.",
                "Ingest contract: a capture expansion audit for the collector (lossless own-row fallback, multi-crop passes, Tab-screen death times, award banner, replay menu, confidence hints). Window capture and OCR only."),
            new PatchNote("2.0.3", "2026-12-18", "Collector games show up in about 2 seconds",
                "A game from your collector now reaches STATS, Impact, the 18v18 log and COACH'S READ about 2 seconds after the file lands (it waited over 4 s before). If a web update is running, it goes in as soon as that update finishes.",
                "Pages that use your collector games (COACH'S READ on every game, RANKED PLAN tiles, STATS) read the saved games once per change instead of once per row, so they stay quick as the season fills up."),
            new PatchNote("2.0.2", "2026-12-18", "Collector games, Impact bar details, FORCE UPDATE and capture paths",
                "Files from your own collector (the inbox, when it's on) now become your games: saved on this PC, merged with what's already saved (the same game is never counted twice, and a better record updates it in place). 18v18 games still go to the 18v18 log only.",
                "Collector files keep more than K/D/A: damage, healing, blocked, final hits, and who you killed and who killed you by hero. COACH'S READ, ANALYSIS and RANKED PLAN (opening kills, what your ults got) use them when they're there.",
                "Proficiency levels in a collector file are saved as readings on PROFICIENCY.",
                "STATS > IMPACT SCORE: hover a bar to see that game: when, map, mode, hero, result, K/D/A and the score against 50.",
                "FORCE UPDATE (STATS, or Ctrl+F5) works everything out again from what's saved on this PC and re-reads the inbox, with counts of new, updated and rejected files. Downloads nothing.",
                "STATS > CAPTURE PATHS (inbox on): every number that says \"Not captured locally\" now lists what fills it and how many of your games have it. The same text is on each of those lines' hover.",
                "Pages keep their scroll position across tabs, sorts, filters and refreshes."),
            new PatchNote("2.0.1", "2026-12-18", "Local-first fixes: proficiency on your PC, 18v18 tracking, deeper COACH'S READ",
                "PROFICIENCY keeps your levels on this PC: each hero says LOCAL ONLY, OCR (READ MY SCREEN) or MANUAL, and manual levels live in their own file. The refresh and paste-from-tracker buttons are gone, and your UID is no longer in the header.",
                "New 18v18 scope on PROFICIENCY and STATS for Lord grinding: log sessions by hand (games, minutes, a note). 18v18 never counts toward Tilt Guard, Ranked Read, Impact or your Quick Play and ranked numbers. ALL MODES shows everything together.",
                "STATS: sort YOUR HEROES by most played, highest Impact, proficiency level or win rate. Clicking a hero glides to that hero instead of jumping to the top. SEASON WRAPPED now splits each hero's games into Quick Play and ranked, so its counts match YOUR HEROES.",
                "RANKED PLAN > NOT ON THIS PC splits what your markers and OCR can estimate from what isn't available locally, with buttons to add markers, attach your video, open the inbox folder or read the ingest contract. Sample sizes read the same everywhere (\"last 10 of N games\").",
                "MATCH puts the game breakdown and COACH'S READ before your sessions. COACH'S READ adds diagnostics: fight openings, damage to final hits, survival vs engagement, ult holds and a next-game or swap pick. COPY AI VOD PROMPT includes phase notes and those diagnostics.",
                "2D map replay: PREV / NEXT steps through your markers, rings show where each fight happened, and a fight list jumps to each one. Every map has a built-in layout, so there is nothing to set up, and markers fill in by themselves from READ MY SCREEN / collector files in your inbox. Adjusting a marker on the map by hand is optional.",
                "Wording: empty RANKED PLAN tiles now say \"Not captured locally\", and the rank card is called Local SR / recent-window trend (worked out only from your own rank-score changes; nothing is looked up).",
                "Outside tracker links were removed from the player menu, hero pages, TIER & META and MATCH.",
                "New WEB switch (Settings > WEB, and asked in the first-run setup): reading public pages is now opt-in for new installs (web_updates is off by default). Off: UPDATE rebuilds from your saved games only, and live match and the RivalsVision links are hidden. Existing installs keep working as before.",
                "Tilt Guard reads two ways on purpose: STATS counts your Quick Play and ranked games together, while RANKED PLAN counts ranked games only (so it can say \"too few to judge\" when STATS has plenty).",
                "Collector inbox: accepts source.kind \"ocr\" (with optional confidence / needs_review), \"external_adapter\" (an outside tool's opt-in lookup of your own match history; Timestream itself calls no API) and mode \"18v18\" (or Other + modeName \"18 vs 18\"), which goes to your 18v18 log only. The first file for a game wins; the exact allowed values are in docs\\INGEST_CONTRACT.md. With the inbox on, COACH'S READ can SEND OCR SNAPSHOT TO INBOX from a confirmed YOUR LINE."),
            new PatchNote("2.0.0", "2026-12-18", "Local first: your own data drives RANKED PLAN, COACH'S READ and a 2D map replay",
                "RANKED PLAN runs on what's saved on your PC: tiles for opening kills, avoidable deaths, ult markers and Tilt Guard; a GAMEPLAY BRIEFING and WHY YOU DIED from your own games and the death causes you tag; STRENGTHS and WHAT'S LOSING GAMES from your local grades. Anything your PC can't see says \"Not captured locally\" instead of borrowing another site's numbers.",
                "New RANKED READ card: one line that puts your rank score trend, your streak (with Tilt Guard) and the local SR / recent-window estimate together, so they never tell you different things.",
                "MATCH > COACH'S READ: a verdict with a confidence level, COPY STRUCTURED SUMMARY and COPY AI VOD PROMPT on top, then a TIMELINE bar (rounds, fights, your markers; click a mark to play your video from there or copy the time), then local analytics, matchup, Impact factors and your replay side by side.",
                "2D MAP REPLAY on COACH'S READ: the map's lanes and points with your markers on it. Pin a marker where it happened, filter by fight, play or scrub through the game; clicks stay in sync with the timeline and your video. Only your own markers are placed, never other players.",
                "Map packs: drop a map-layout.v1 file (your own or CC-licensed) in assets\\maps to use your own layout; maps without one get a clean schematic from their mode. The format is in docs/MAP_LAYOUT_PACKS.md.",
                "Replay markers with kinds (death, ult ready / used, round start, clip, note), LOCAL ANALYTICS with confidence and sample size, and MY POOL with a QP + RANKED view.",
                "Optional: a separate collector program can drop match files (match-ingest.v1) into an inbox folder; off unless you turn it on, and files about another account are refused.",
                "MATCH > HOW TO starts with the local ways; RivalsVision is an optional fallback behind its own menu. The top tabs fit on one row at 1440 px."),
            new PatchNote("1.6.10", "2026-12-18", "Works out of the box, clearer Tilt Guard, QP + RANKED on STATS",
                "TILT GUARD: the long paragraph is now a short YOU / USUAL table (win rate and Impact Score) with one verdict line each. Rows with under 3 games say \"needs 3 games (2/3)\" instead of a percentage.",
                "RANKED PLAN's Tilt Guard counts ranked games only. The Quick Play + ranked version stays on STATS.",
                "STATS: a third scope, QP + RANKED, adds your Quick Play and ranked numbers together (QUICK PLAY / QP + RANKED / RANKED).",
                "New players: every empty card says what to do next and has the button for it (ADD MY UID, ⟳ UPDATE, READ MY SCREEN, COUNTER PICK).",
                "A missing config.json no longer stops Timestream from opening: it starts with the default settings."),
            new PatchNote("1.6.9", "2026-12-17", "Cleaner MY POOL, match breakdown, your notes in the app",
                "MY POOL: roles with no games under the filter get a small card instead of a tall empty box, and the REFRESH buttons are no longer cut off. YOUR LEDGER lines up games, win rate, Impact and verdict in columns, highlights the row under the mouse, opens a hero's STATS on click, and HIDE FEW-GAME ROWS hides heroes with fewer than 3 games.",
                "MATCH: YOUR SESSIONS groups your games into sessions with games, wins and losses, win rate and Impact against your usual, and the heroes you played on each game. Older sessions fold to one line.",
                "MATCH BREAKDOWN: pick ▸ BREAKDOWN on any game for its result, K/D/A, KDA, map, length, Impact and Replay ID (with COPY), then SCOREBOARD, ANALYSIS (your damage, damage taken and healing against your role's lobby average, and a stat table) and NOTES. Numbers that aren't recorded show as —. With the match's scoreboard loaded, ANALYSIS also shows damage dealt and healing given for everyone in that match (shown, never saved).",
                "In a match before it has an ID: a clear status line instead of empty rows, with COUNTER PICK, READ MY SCREEN and a note box. Notes you write there join the game once it is listed.",
                "YOUR NOTES on MATCH lists every note you wrote: replay notes, timestamped notes, death causes, moments and pasted events. STATS shows your notes on the hero you're looking at."),
            new PatchNote("1.6.8", "2026-12-17", "Party tags you can trust",
                "MATCH: a tag you set is CONFIRMED (solid chip). Guessed or carried tags show as SOLO? / DUO? / STACK? with a dashed border, and the first click confirms them. After that a click goes solo > duo > stack > solo; right-click clears a tag.",
                "The party-size guess is now off by default (on 11 real games it caught 1 of 10 duos). New in Settings > MATCH: carry your last confirmed tag to your next games within 90 minutes, shown as unconfirmed until you click.",
                "YOUR RECENT MATCHES: SHOW MORE lists all 25 recent games. A short note says which game a click tagged.",
                "MATCH, laid out again: live status and this session, LAST GAME, then YOUR RECENT MATCHES and SAVED REPLAYS as their own cards, then reading a scoreboard off your screen. Each game shows its Impact Score and what you logged on it (⏱ notes, ☠ deaths, ⚡ events, ▶ video); COPY / SAVE / SCOREBOARD are smaller and sit right after the game; the filters sit under the title.",
                "COUNTERS > COUNTER PICK always opens on the small hero strip with BEST SWAP right below. SHOW BIG LIST ▼ opens the full list when you want it.",
                "Your own end-of-match screen now comes first for your own numbers in the Impact Score and grades; RivalsVision's match page only fills in what the screen doesn't show. Sub-roles: Elsa Bloodstone, and Deadpool by version (tank, DPS or healer), are measured too.",
                "STATS: the SOLO / DUO / STACK card counts confirmed tags only and shows unconfirmed ones apart.",
                "MATCH: ✎ next to a game's hero fixes it: the main hero, a hero you swapped to and how much of the game each was played. Games where you switched hero show both. STATS (your ledger, Impact by hero, targets, last game) uses your fix and catches up within seconds, without downloading anything.",
                "PLAN THIS MATCH no longer assumes the hero from a game more than 3 hours old.",
                "MATCH: ⏱ next to a game opens a quick note box: a time (3:40 or 1:02:03) and what happened. Adding a note saves the replay to your list.",
                "Times in your replay notes are links. Attach your own recording of the game (▶ ATTACH MY VIDEO, a file you pick) and a time plays it from there; without one, a time copies \"3:40 · Replay ID …\" for the in-game replay. Only the file's path is kept, never the video, and files in game or launcher folders are refused.",
                "Impact Score: ranked games are now measured against your ranked lobbies and Quick Play against Quick Play. A game where you swapped hero is measured against each role by its share, and STATS' Impact by hero counts each hero by its share too.",
                "Impact Score: a CONFIDENCE badge (High / Medium / Low) on each game, from how complete its data is (match page, end-of-match screen or only K/D/A; hero confirmed; your notes) and how many games back it up. Hover it for the reasons.",
                "Sub-role benchmarks (dive, anchor, hitscan, main healer…): subroles.json next to Timestream.exe has a draft. Only heroes you move into \"checked\" are used.",
                "Death causes, your own: tag a death on a ⏱ note (or with + MOMENT): picked first, staggered, traded, enemy ult, out of position, caught alone, no escape left. Each moves the Impact Score a little, and STATS > HOW YOU DIE shows your most common cause after 3 tagged games, with a tip.",
                "Your own moments now replace RivalsVision's review moments in the Impact Score; theirs count only on games where you logged none.",
                "Replay events: in the ⏱ box, PASTE EVENTS takes a list you type or paste from watching your replay, one per line (04:12 First pick on enemy healer). Each line becomes a moment with an estimated win swing, counts in that game's Impact Score, and shows as a breakdown with its time as a link.",
                "Settings > SHARE / IMPORT: save your map markers, your coaching cues (pinned focus + one-game habit) or a snapshot of your own numbers to a file you move yourself, and import one. Nothing is uploaded or synced. An import is checked first, shows a preview, and a merge only adds what you don't have."),
            new PatchNote("1.6.7", "2026-12-17", "Solo, duo or stack",
                "MATCH: each of your games gets a SOLO / DUO / STACK chip (also on LAST GAME and your saved replays). Click it to tag the game: solo > duo > stack > none. New Solo, Duo and Stack pills filter YOUR RECENT MATCHES by it.",
                "With the live tracker on, Timestream guesses the tag from your own public party size (Settings > MATCH turns the guess off). A guessed chip looks lighter, and a tag you set is never overwritten. Only the size is kept, never who was in your party.",
                "STATS: a new SOLO / DUO / STACK card shows your win rate, Impact Score and rank points per ranked game for each, from Quick Play and Competitive games (3 games per group before numbers show). Your tags stay on your PC (data\\party.json) and are in BACK UP / RESTORE."),
            new PatchNote("1.6.6", "2026-12-16", "Right skin pictures, best swap by role, clearer maps",
                "HOME and HEROES: a skin tile never shows another hero any more (a trailer's picture is only used when it is the costume; Nightcrawler and Gorr now show their own art), and a tile waiting for its picture says so instead of \"no official picture yet\".",
                "COUNTER PICK: BEST SWAP is split into Vanguard, Duelist and Strategist. Your own heroes that counter the lineup come first (your pool, or a hero your ledger rates STRONG), then the best others, each with its counter rating, how many enemies it beats and its win rate at your rank.",
                "MAPS: a ranked map with no public layout picture yet (Museum of Contemplation, Lower Manhattan) shows its mode and phases as tags and keeps your pathing notes. In Every map, 18v18, arcade and event modes sit in their own NOT RANKED block."),
            new PatchNote("1.6.5", "2026-12-16", "Impact in two tiers, a sharper MATCH tab and your own ledger",
                "Impact Score now uses your own end-of-match screen when a game has no match page, shows how sure it is (TIER 1 badge), and during a match shows a labelled provisional score from your usual. Add moments to a game (MATCH > LAST GAME > + MOMENT) to fine-tune it (TIER 2).",
                "MATCH: a THIS SESSION strip, filters on your recent matches, stat pills, SCOREBOARD and COPY RECAP on the last game, a tidier screen reader (low-confidence cells in orange) and a search over saved scoreboards.",
                "RANKED PLAN: the checklist is now a GAMEPLAY BRIEFING (FIX FIRST, LEAKS ONLY, PIN AS FOCUS), plus your 7 areas graded from your own games next to RivalsVision's and a one-game habit tracker.",
                "MAPS: six layers including your own markers, click a marker for what it means, EDIT MARKERS for everyone, and a pathing plan for each phase. MY POOL, COUNTERS and MAPS show your own ledger; TIER & META shows what changed; MY TEAM suggests bans and spots missing utility.",
                "Settings > MORE can back up and restore your own files. HOME: names in any script show properly, and the season hero's art opens their page."),
            new PatchNote("1.6.4", "2026-12-16", "Your hidden MMR, estimated",
                "RANKED PLAN: a Hidden MMR (estimate) card. Marvel Rivals never shows the rating it matches you by, but when your wins give more points than your losses cost, it rates you above your rank. Timestream works it out from your own saved ranked games: estimated MMR with a range, how sure it is, your streaks and the trend of your last 10 games.",
                "It also says how many games to the next division at your ranked win rate, or that you're not climbing yet. Nothing is read from the game; the GUIDE explains the formula."),
            new PatchNote("1.6.3", "2026-12-16", "Things line up",
                "Fixed items that sat a few pixels off the text around them: the HERO GUIDE button on STATS and RANKED PLAN, the Impact Score bar strip (it also ran past its card in narrow windows; its label now sits under it), the rank-road bar and note, the skin list headings on HOME and HEROES, the map caption row on MAPS, and the notes in the CC card and under COUNTERS.",
                "Every check of Timestream now measures every page at full width, 1440 and 860 px wide, so nothing drifts out of line again."),
            new PatchNote("1.6.2", "2026-12-16", "Trends, long sessions and days to your next level",
                "STATS: the Impact Score card shows your trend (your last 10 games against the 20 before them) and, per role, your kills, deaths and assists per 10 minutes next to what your role usually does.",
                "TILT GUARD: the card now says whether long sessions cost you (games 1-3 of a session against game 4 onwards) and how you do right after a win or a loss. If you do worse late in a session, the after-match note warns you from game 4.",
                "PROFICIENCY: the time to your goal also shows in days, at how much you've played that hero over the last 14 days.",
                "SENS: cm per 360° now uses 52,251 ÷ eDPI (2.54 × 360 ÷ 0.0175); 52,260 was a rounding slip. Pro numbers don't change.",
                "UPDATE: if one site's page changes or fails to load, only that part keeps its last good copy; everything else still updates. With live match tracking off, the MATCH tab checks every 10 minutes, as the GUIDE says."),
            new PatchNote("1.6.1", "2026-12-16", "Sens on every hero, next to the pros",
                "SENS: the SENS tab is gone; each hero page has a Sens card instead. Type your sens and mouse DPI (Timestream never reads the game's files) and see your eDPI and cm per 360°, next to pros who play that style (hitscan / precision, flex, dive) and the median of all pros. The \"set in-game\" tick moved there too.",
                "Pro numbers come from a hand-curated list shipped with the app (pro-sens.json: name, team, playstyle, DPI, sens, eDPI, cm/360, source, date), user-supplied on 2026-12-16 and not checked by us. cm per 360° = 52,260 ÷ eDPI.",
                "MATCH: when a match starts and YOU is filled in from your last game, PLAN THIS MATCH and your targets are marked PROVISIONAL until the game's data confirms the hero.",
                "HEROES: Spider-Man's Movement card has a bunny-hop tutorial by TheTrunkinator (watch ↗)."),
            new PatchNote("1.6.0", "2026-12-15", "Impact Score: every game scored 0 to 100",
                "STATS: a new Impact Score card scores your last 30 Quick Play and Competitive games from 0 to 100 (50 = a typical player of your role in your games), with wins vs losses, a game-by-game strip, a score per hero and a CHECK of how well it agrees with RivalsVision.",
                "Each game's score says what moved it most: ▲ what went well and ▼ what cost you (deaths, damage without final hits...). On STATS' last game recap and in a new LAST GAME card on the MATCH tab.",
                "Insight pills under each game's score: green for what you did clearly better than your role's typical (stayed alive, traded well, finished fights, big healing...) and red for what went clearly worse (died a lot, damage not converting...). Point at a pill for the numbers.",
                "Live match tracker (on for everyone; Settings > MATCH turns it off): checks your own public profile every 60 seconds while Marvel Rivals is running and every 10 minutes otherwise, from any tab. During a match the MATCH tab shows how long it has run, this session's wins and losses, and your targets per 10 minutes for your usual heroes. When it ends, your profile is refreshed and the game's Impact Score and pills show (also as a tray note).",
                "Tilt Guard: after a match, a short nudge when you've lost 2 in a row or your last 3 games scored well below your usual Impact Score (Settings > MATCH turns it off). The tilt card on RANKED PLAN and STATS now compares your Impact Score after losing runs with your usual.",
                "Proficiency: the time to your next tier now learns from your own games. Enter your points now and again (type them, or READ POINTS FROM A SCREENSHOT of the hero's Proficiency tab), and Timestream works out your real pace from the points you gained and the minutes you played in between. It says how sure it is; until it's sure, the time comes from the game's mission rewards as before. STATS, MY POOL and PROFICIENCY show the same estimate.",
                "Team-ups weigh in by how often they win: COUNTER PICK's ADD NEXT and SWAP TO now favour team-ups with your typed-in team that win more this season (rivalstracker.com's public team-up stats, Competitive, all ranks), SWAP TO marks them with a TEAM-UP badge and its win rate, and hero pages show each team-up's win rate and tier.",
                "Impact Score card: a new LATEST SESSION line, your games less than 45 minutes apart: how many you won, their Impact Score against your usual, the change from the game before, rank points, and the two stats per 10 minutes furthest from your role's typical. After each match the MATCH tab's note adds the same session line. The live tracker only learns that you're in a match, so these are game-to-game swings, not round by round.",
                "Every card opens somewhere: tiles and cards on every tab open the page that goes deeper (last game opens MATCH, rank opens RANKED PLAN, a roadmap hero opens that hero...). The few with nowhere to go say so when you hover.",
                "RANKED PLAN: VS PLAYERS AT YOUR RANK is filled again from RivalsVision's area ratings in your synced analysis, labelled with its source; without them it uses the last saved copy, then your numbers against your rank (fewer deaths counts as better). Ranked heroes with under 3 games say \"too few to say\" instead of 0% or 100%.",
                "MATCH: when a game ends, LAST GAME says it's waiting for the new one (and which try) instead of showing the game before it. A new match fills YOU in PLAN THIS MATCH with your last game's hero, marked as a guess (mid-match nothing Timestream may read says which hero you're on).",
                "Impact Score: says plainly when there are no games or only a few (it settles from 10), never shows NaN or a blank.",
                "HEROES: new YOU MAY LIKE, three heroes to try if you like this one, each with the reason, and a link to tell us when a pick makes no sense. COUNTER PICK: + SUGGEST A CALL-OUT under each hero's call-outs, like + SUBMIT A COMBO.",
                "Feedback starts on the tab and page you're on (both can be changed). Season Wrapped's best game opens on MATCH when its replay code is saved.",
                "Live tracker: checks every 60 seconds while Marvel Rivals is running (the process name only) and every 10 minutes otherwise. Browser helper: a busy port now says how to fix it. Map markers save safely; data\\error.log stays small.",
                "STATS: new Season Wrapped card, your season so far from the games Timestream saved: games and wins, time played, best streak, MVP/SVP, top heroes, best hero by Impact Score, Impact Score by week, your best game, best and hardest map, and the replay codes you saved this season.",
                "Counters: Namor, Elsa Bloodstone and White Fox now show as answers to Spider-Man, and Wolverine is listed first against Dracula.",
                "Phoenix: the ult note now says how to avoid it: shoot the 500 HP Firebird down, leave its 10 m circle, or be more than 10 m above where it lands.",
                "MAPS: Hell's Heaven, Krakoa, Birnin T'Challa, God Quarry and Celestial Husk no longer show a picture made of their three rounds drawn on top of each other; each shows its rounds' own layouts instead.",
                "Replay bookmarks: give each ☆ SAVE'd replay code tags (Good game, Learn from it, Clutch...) and a short note, and filter your saved codes by tag on the MATCH tab.",
                "Hero pages: new quick tips for all 56 heroes. Each says when to go in, what to save and how to reset, with the reason from the hero's kit and one habit to practise.",
                "GUIDE: new glossary of the reasons RivalsVision's replay notes give for your deaths and good moments (opening pick, outgunned 2v1, overextended, dove without follow-up, drew attention, peeled …), and every stats term now ends with one thing to do.",
                "RANKED PLAN: every checklist point now ends with one concrete habit instead of general advice. A red insight pill also suggests one habit to try (point at it).",
                "Combos: removed Spider-Man's \"Binding Ties\" combo, because Binding Ties is Black Cat's team-up ability, not a Spider-Man key.",
                "To score final hits, damage, damage taken and healing too, each REFRESH reads a few of your own recent games' public match pages (slowly, your games only). Other players' numbers are kept only as role averages, never with names."),
            new PatchNote("1.5.2", "2026-12-15", "Your full RivalsVision data, passed on by your browser",
                "RivalsVision now loads your replay analysis (impact, game reviews, how you died) only in your browser. A small browser helper passes your own data from your RivalsVision tab to Timestream on this PC: install it from MATCH > ▸ HOW TO (needs the free Tampermonkey extension).",
                "Two backups need no setup: the helper copies your data to the clipboard when it can't reach Timestream (or from its menu), and Timestream picks it up; or save a network log (.har) of your RivalsVision profile into Timestream's imports folder and it's read in, then deleted.",
                "MATCH > ▸ HOW TO explains live match, replay codes and all three ways step by step. Settings > MATCH says what live match does."),
            new PatchNote("1.5.1", "2026-12-15", "Live match for everyone, and REFRESH really refreshes",
                "LIVE MATCH is on for everyone: on the MATCH tab, your status, recent replay codes with COPY and SAVE, and each game's scoreboard and bans. Settings > MATCH turns it off.",
                "Every ⟳ REFRESH button now re-reads everything RivalsVision and rivalstracker have on you (games, stats, proficiency, win rates, tier list, all seasons), not just part of it. Hero guides still come with the full UPDATE.",
                "UPDATE window: RivalsVision's replay analysis (impact, game reviews, how you died) is no longer on its public pages, so it can't refresh; the window now says so and shows the date of the copy in use."),
            new PatchNote("1.5.0", "2026-12-13", "Send combos and map fixes, favorites in MY POOL, truer rank road",
                "Hero page: one combo list (creators' combos first, credited, then RivalsVision's playbook, no repeats). New \"+ SUBMIT A COMBO\": click the hero's own keys to build the steps, add a note and credit, and send it for review. Nothing you send shows in the app until it has been checked.",
                "Gorr the God Butcher's \"Support Isolator\" combo: corrected steps and note (you only need his Hela team-up, not Hela on your team).",
                "MAPS: \"⚑ SOMETHING'S OFF?\" (or right-click the map) to report a wrong spot, \"◐ Clean view\" for a bolder, cleaner map, and \"✎ SUGGEST MARKERS\" to place your own spots, saved on your PC, and send them for review. The unfinished lanes from 1.4.1 are hidden until they're checked.",
                "MY POOL: a ♥ FAVORITES tab laid out like the others, and every hero now shows its proficiency level and about how long to Lord (or the next tier), the same estimate as STATS.",
                "Road to your rank goal (HOME and RANKED PLAN): points per win and per loss now come from your own rank changes, and \"games to go\" uses your win rate, so the numbers match what really happens to your score.",
                "STATS, ALL SEASONS: TOTAL TIME on each hero, ranked plus quick play, with what each part covers.",
                "COUNTERS / THREATS: double-click a hero to open their page at the combos. A MOVEMENT section on hero pages is ready for checked, credited tricks.",
                "UPDATE now opens a small window showing how old each kind of data is, with Quick and Full update buttons.",
                "Settings asks before throwing away unsaved changes, and the mouse wheel scrolls every pop-up.",
                "Fixed: on some window sizes (for example a portrait monitor) Windows drew its own grey buttons over the top bar, and the bottom line wrapped onto three lines."),
            new PatchNote("1.4.22", "2026-12-13", "A new Gorr combo",
                "Gorr the God Butcher: a new combo on his hero page, \"The Support Isolator\" by Vai: E twice, Living Abyss (Shift) onto the enemy support, two All-Black swings (LMB), the Hela team-up Ragnar\u00f6k (C), one more LMB, then E to get back to safety."),
            new PatchNote("1.4.21", "2026-12-13", "Streak fix and a more reliable skins list",
                "HOME's STREAK tile: a win streak showed as a losing streak (for example \"2 losses in a row\" right after two wins). It now matches STATS.",
                "Streaks, the tilt check and the \"you've lost N in a row\" warning now count only Quick Play and Competitive games. Arcade and event games no longer start or break a streak.",
                "Skins: the store list now also reads Marvel Rivals' patch notes on Steam, as a second source next to marvelrivals.com (and the only one when that site is down). The same bundle from both is merged by name, and older posts are read too, so month-long bundles aren't missed.",
                "Skins: a bundle leaves the list as soon as its store time ends (before, it stayed 2 more days), and tiles in the store say \"In store until\" and the date."),
            new PatchNote("1.4.2", "2026-12-13", "BACK button, creator combos, a tidier hero page, clearer numbers",
                "BACK: a \u25C0 BACK button at the start of the tab row (also Alt + Left, Backspace and your mouse's back button) takes you straight back to the page, sub-tab, hero, map and scroll position you were on, for when you misclick.",
                "Tabs: bigger click targets, a short description when you hover each tab, and they work from the keyboard (Tab or the arrow keys, then Enter) and with screen readers.",
                "Hero list: scrolling and then clicking always picks the hero under the mouse. Before, the list could still treat the mouse as over the hero that was there before the scroll. The same fix applies to every button: a click only counts if you press and let go on the same thing.",
                "Combos from creators: 51 combos from content creators (Sekkombo, FFAme Stack, Ghost Dash loop, Soul Cracker and more) on 26 heroes' pages, each with the creator's own name for it and the creator credited. Every step was checked against the hero's current abilities and keys; damage numbers are the creator's own.",
                "Hero page: easier to read. A JUMP TO row under the banner, your numbers and how the hero plays come first, long combo lists show 3 with \"N more\", and the official stat sheet folds away until you ask for it.",
                "MAPS: new marker kinds for the map viewer and editor: off angles, high ground, chokes, jump pads and portals, breakable walls, and pull-off spots (ledges and pits where a grab or knockback is an instant kill). A pull-off spot names the heroes that can use it, and you can pick your hero to see only yours. They show up as markers get placed.",
                "MAPS: if the layout pictures are missing, the page now says why and what to do: no UPDATE yet, turned off in config.json, the download was refused or failed, or Windows on that PC can't open .webp pictures (with a button to Microsoft's free WebP Image Extensions).",
                "Clearer small print: RANKED PLAN's checklist and cards, HOME, STATS (last game, tilt check), MY POOL, COUNTER PICK and PROFICIENCY now say what each number measures in plain words, your number next to a typical player's at your rank, which way is better, and one thing to do."),
            new PatchNote("1.4.1", "2026-12-13", "A big map viewer, counters backed by matchup data, skins you own",
                "MAPS: every layout opens in a big viewer you can zoom (double-click, Ctrl + scroll or the + and - buttons) and drag around. Domination maps get a tab per round, and each guide stage has a \"show on map\" link.",
                "MAPS: the layout pictures are downloaded by each PC on UPDATE (about 7 MB, once; refreshed monthly), from marvelrivals.gg. Turn it off with \"map_pictures\": \"off\" in config.json.",
                "MAPS: main lanes (a soft band that widens as you zoom) and off lanes (dashed) on the 15 ranked maps that have a layout, drawn by Timestream from each map's floor plan. They have their own switch and sit under the other markers.",
                "MAPS: tabs for each mode (Domination, Convoy, Convergence) over the ranked maps, and a new EVERY MAP list below: every layout in the game, by mode, including Quick Play, arcade and event maps.",
                "MAPS: clearer wording all through (\"Who does well here\", \"Stronger here\" and \"Weaker here\", plainer mode descriptions).",
                "Counters are now backed by matchup data: counterwatch.gg's counter rating (duels and teamfights from community matches, with each hero's general strength taken out) decides who counters whom; win rate only breaks near-ties. Every pick shows its rating, like \"The Punisher +10.2\".",
                "Counters: The Thing's and Devil Dinosaur's hardest counters are now The Punisher and Phoenix, as the data shows. Ultron is only suggested into melee and brawl heroes, and kit picks the data says lose (like Gorr into The Thing) are left out, with the reason shown.",
                "HOME: the Season 11.5 roadmap, week by week (new hero, modes, events, costumes), with the week you're in highlighted. Its upcoming costumes are on the Skins card too.",
                "PLAY RIVALS: if Steam or the Rivals launcher is the slow step launch after launch, the status line says so with a tip.",
                "Settings: the old \"read_game_settings\" option is gone. It did nothing, and its name made it sound like Timestream reads game files (it never does).",
                "Live match: old matches that RivalsVision no longer keeps are asked about once and then marked, instead of being retried and showing an error. The panel redraws once instead of flickering, and a redraw of the page you are on no longer fades the screen.",
                "Live match: if RivalsVision's own copy of your status is a few minutes old, it says \"last seen in a match\" instead of claiming you are in one; if its page layout ever changes you get a clear message instead of an empty list. PLAN THIS MATCH is available even before you add your UID.",
                "Match reader: the automatic screen read no longer looks at your screen while RivalsVision says you are in a match.",
                "Tray icon: right-click opens its menu again (also from the hidden-icons flyout), and Quit really quits.",
                "Skins you own: MY SKINS on HOME's Skins card reads a copy of your RivalsData page (your browser shows it, you copy it, nothing is downloaded) and marks the skins you own; or click the round \u2713 on any skin. Owned skins say OWNED and drop off COMING SOON.",
                "Skin reminders: a small notice by the clock when a skin for one of your top 5 heroes or your favourites comes out, and 3 days before a store skin leaves. Skins you own are left out; the bell on the Skins card turns it off.",
                "Skin pictures: reveal videos that are YouTube Shorts now show a sharp picture of the costume instead of a narrow frame with blurred sides."),
            new PatchNote("1.4.0", "2026-12-12", "Map guides and map numbers, a cleaner look, quick tips for every hero",
                "MAPS: click a ranked map for its route guide, stage by stage (16 of the 17 ranked maps; Celestial Husk's guide isn't written yet): chokes, flank routes, high ground, health packs and map tricks (fog, scans, breakable walls, teleporters). Summarised from the marvelrivals.gg map guides, with a link to each full guide.",
                "MAPS: hero numbers for every ranked map from counterwatch.gg, refreshed with your updates (at most once a day): who does better or worse there than on their average map, and how your pool does there.",
                "MAPS: the numbers show no team shape (poke, rush or dive) has an edge on any ranked map, so the old \"which heroes a map favours\" advice is gone, along with the general map tips that had no source behind them. Your record by mode stays.",
                "New top bar: the tabs, the search box and the tools each keep their own place, so the bar no longer breaks into a messy second row. UPDATE, PLAYER, feedback, settings and pin are one tidy group (hover for what each does), the open tab glows, and the other tabs are easier to read. Click the T logo for HOME.",
                "Easier to read everywhere: the grey text is lighter, the smallest text is bigger, and every card has the same corners, spacing and section titles.",
                "Quick tips for all 56 heroes, in plain words (like \"On Spider-Man, avoid small rooms and tight corners: they limit your swinging\"). They're on each hero's page and on Who Counters Me.",
                "Who Counters Me: a new PLAYING card for the hero you're on, with your quick tips, how to play and your weak spots, above the heroes that counter you.",
                "Counter Pick: Quick Look has a NATURAL row (the heroes whose kit beats the enemy, your pool first), jump buttons to every section (natural counters, best picks, call outs, enemy cards), and the long sections fold away (click their title).",
                "Heroes list shows each hero's sub-role (Duelist · Hitscan, Vanguard · Brawl...); Stats tiles light up under the mouse."),
            new PatchNote("1.3.11", "2026-12-12", "Natural counters, maps, how every hero plays, a new HOME",
                "Counters: natural counters that come from the heroes' kits now count, whatever the win rates say. Hitscan into tanks with no shield (The Thing, Venom, Thor, Peni), hitscan, lock-on beams and anti-air abilities into flyers, long-range poke into short-range heroes, divers into supports who can't escape, splash damage into summoners (Gorr, Loki, Namor, Peni), shields into Black Widow and Psylocke, anti-heal into lifesteal, Wolverine and Gorr into every tank. Each one says why, like \"The Thing has no shield: hitscan always lands\".",
                "Counters: abilities are called what players call them, like \"charge\" and \"ground slam\" instead of \"Yancy Street Charge\" and \"Clobberin' Time\". Launches are now called knock-ups.",
                "Counters: RivalsVision's matchup notes were shown as \"KNOWN COUNTER\", but they are tips for playing one hero into another, not verdicts. Who Counters Me now shows them as their plan against you and no longer ranks heroes by them.",
                "Every hero has a sub-role (Dive off-tank, Shield main tank, Hitscan, Anti-dive, Flyer, Main healer...) and a HOW THEY PLAY card on their page: goal, how to play, strengths, weaknesses, and who naturally beats them and who they beat. Counter Pick's enemy cards show each enemy's weakness.",
                "Fixed: The Thing, Magneto, Hulk, Rogue and Emma Frost were missing CC that stops them (stuns, freezes and roots on The Thing; hooks and grabs on Magneto).",
                "Counter Pick: a new NATURAL COUNTERS card for each enemy, grouped by why (\"The Thing has no shield: hitscan always lands\" -> Punisher, Hood, Phoenix...), best win rate first, with each hitscan hero's damage per second and your pool marked at the top.",
                "New MAPS tab (under GUIDE): main lane, off lanes, off angles, high ground, chokes and health packs; where each role stands; how Domination, Convoy and Convergence play, with your record in each; which heroes open or tight maps favour; and the ranked map pool with your record on every map.",
                "HOME: the banner shows the road to your goal (your rank badge, your goal badge, wins to go). Click it for the Ranked plan.",
                "Skins: the 5 skins with no reveal video (Polar Panther, Snowy Sparkler, Crimson Count, Immortal Scourge, Will of Galacta) now show the costume, cut from Marvel Rivals' official Season 11.5 images. Click one to open the official post.",
                "HOME has a new order: big shortcut buttons under the banner, then your season, skins, this season's heroes, and the season roadmap at the bottom.",
                "New T logo for Timestream.",
                "Settings: new switch to show Timestream in the Start menu with your other apps (Windows lists them A to Z)."),
            new PatchNote("1.3.10", "2026-12-12", "Skins show up right away",
                "Skins on HOME and the hero pages now show from the first start: the installer brings the current list, and every quick refresh checks Marvel Rivals' patch notes for new ones (before, they only came with the next full refresh, hours later).",
                "Fixed: on installed copies, updates downloaded everything and then failed at the last step (\"Update failed\"), so data and skins never refreshed. Updates finish again.",
                "Skins: 11 of the 16 now open their official showcase video from Marvel Rivals' YouTube channel; the rest open a search for that costume on the channel. Right-click a skin for its patch notes."),
            new PatchNote("1.3.9", "2026-12-12", "Smarter match reader, clearer Proficiency paste",
                "Match reader: hero guesses never put the same hero twice on one team, and every checked game you save teaches it what the in-game portraits look like, so guesses get better as you play.",
                "Match reader: the name and hero boxes suggest as you type. Heroes come from the full hero list; names come from the games you saved, your own name and the other reading of the screen. Up/Down and Enter pick one.",
                "Proficiency: when every pasted level already matches, it now says so in green (\"already up to date\") instead of showing a greyed-out APPLY."),
            new PatchNote("1.3.8", "2026-12-12", "One-click Counter Pick, APPLY where you can see it, match reader fixes",
                "Counter Pick: after the first enemy, a strip of small hero pictures stays under the slots. One click adds the next enemy (or takes one out) and the picks below update right away, with no list to open and fold. SHOW BIG LIST still opens the full list.",
                "Proficiency: APPLY now sits next to START OVER, always visible. It is greyed out until a paste has levels to change.",
                "Match reader: hero pictures are guessed from the hero portraits from the first game on (shown orange, so you check them), and learned for good once you save. With live match on, FILL FROM RIVALSVISION looks the game up on RivalsVision's public match page and fills in heroes, names and numbers, so garbled names get fixed too.",
                "Match reader: with automatic reading on, a clean read (all 12 players, nothing to check) is now saved by itself, with a small \"Match saved\" notice: UNDO takes it out, CHECK IT opens it to fix. Settings → MATCH turns this off.",
                "Narrow windows: the tab bar wraps onto a second line instead of losing GUIDE off the right edge.",
                "PLAY RIVALS times each step of starting the game (Steam, the Rivals launcher, the game, its window) and says which one took longest. The times go to data\\launch.log, handy if the game is slow to start.",
                "HOME and each hero's page show skins coming soon and in the store now (store, events, rank rewards, Twitch drops), with their dates, read from Marvel Rivals' own weekly patch notes. Each has a link to the patch notes it came from, and skins with an official reveal video show the costume's picture (click it to watch). Costumes revealed before their patch notes show up as \"revealed\".",
                    "HOME's welcome banner fits narrow windows, and a last game RivalsVision has no hero or stats for no longer shows as \"None 0/0/0\".",
                "Stats → ALL SEASONS now reaches back to Season 1: ranked games, wins, end-of-season rank and peak for every season you played, from your rivalstracker profile (RivalsVision's public page only goes back to Season 9.5). Seasons before 5 only kept your wins. Until your rivalstracker profile has data, ALL SEASONS shows how to get it: open your profile there, press Update once, then ⟳ REFRESH here."),
            new PatchNote("1.3.7", "2026-12-12", "Starting Rivals through Timestream works again, quicker Counter Pick, clearer REFRESH",
                "⟳ REFRESH now tells you what it got: how many new games were added (or that RivalsVision has nothing new yet, with your newest game's time) and how long ago RivalsVision itself last read your profile.",
                "When RivalsVision's copy of your profile is old, Stats, My Pool and Ranked Plan show REFRESH ON RIVALSVISION ↗ next to ⟳ REFRESH. It opens your profile on RivalsVision in your browser, which makes it read your account again; then press ⟳ REFRESH.",
                "Counter Pick: your first enemy still shows the picks right away. From the second enemy on, the hero list stays open until their whole team is in, so each enemy is one click, and the page no longer jumps back to the top after each pick. DONE folds the list early.",
                "If Marvel Rivals' Steam launch option starts it through Timestream (Timestream.exe --with-rivals %command%), the game now really starts. Windows refused to open Rivals' launcher that way because it asks for administrator rights, and the game silently never opened. If it still can't start, Timestream now says so and writes why to data\\error.log."),
            new PatchNote("1.3.6", "2026-12-12", "Easier Settings, patch notes in the Guide",
                "Settings is easier to find your way around: cards for Window and hotkey, Look, Match and Updates, with the data refresh and pool rules folded under ADVANCED.",
                "Patch notes moved into the GUIDE tab (GUIDE › PATCH NOTES), next to the guide. The What's new link at the bottom right still opens them.",
                "The Guide is up to date with HOME, the merged COUNTERS and STATS tabs and the new Counter Pick.",
                "Proficiency: heroes missing from RivalsVision's list (like Dracula, when your levels were last read before he came out) now get their own box that says why, with a field to type your level. A new hero RivalsVision does have a level for is no longer dropped.",
                "Proficiency: the Paste from RivalsData steps now spell out every click and key (click the page, hold Ctrl and press A, hold Ctrl and press C), plus what to do if nothing shows up, and a START OVER button that empties the box if a paste went wrong."),
            new PatchNote("1.3.5", "2026-12-12", "A cleaner HOME, fewer tabs, clearer RivalsData steps",
                "HOME: Doctor Doom's official Season 12 trailer picture is the banner background, with a WATCH THE TRAILER button (Marvel Rivals' own YouTube video).",
                "Timestream always opens on HOME.",
                "HOME looks cleaner: the season's new hero in official art, your rank emblem, the season name (Season 11.5 · Doomsday), and a new ALL SEASONS list with every season's name and heroes.",
                "Counter Pick: no more ONE HERO / WHOLE TEAM switch. Pick one enemy and you get picks against them; keep picking and it adds slots and updates for their whole team (up to 6).",
                "Counter Pick: a QUICK LOOK box right under the enemies with the top 3 picks, your best pool hero and the one thing to watch, plus FULL BREAKDOWN and CALL OUTS links that jump down to the details.",
                "Fewer tabs: COUNTERS holds Who Counters Me and Counter Pick, STATS holds Stats and Proficiency. A switch at the top of each picks the page.",
                "HOME: your in-game name shows even before your next update (it said \"Agent\" for some people).",
                "Proficiency: Paste from RivalsData is now four plain steps with the keys drawn out: open your page, click Proficiency, press Ctrl+A then Ctrl+C, come back and press APPLY. Pasting the link alone doesn't work, because RivalsData doesn't allow apps to read its pages, and the card now says so."),
            new PatchNote("1.3.4", "2026-12-12", "A HOME screen",
                "HOME: Timestream now opens on a welcome screen. It counts down the days left in the season, shows the season's new hero (Dracula) and what's coming next (Season 12: The Emperor Returns, Doctor Doom, January 8, both announced at The Game Awards). A next hero or date only shows once it's officially announced; until then it says \"not announced yet\".",
                "HOME with your UID: it greets you by your in-game name and shows your rank, how many wins your rank goal needs (and per day until the season ends), your last game, your streak, your top heroes and the one thing your replays say to work on.",
                "HEROES is still one click away, and keys 1 to 9 jump to the same tabs as before."),
            new PatchNote("1.3.3", "2026-12-12", "Easier to read, real combos",
                "Proficiency: Paste from RivalsData is now 1 · OPEN MY RIVALSDATA, 2 · click its Proficiency tab and press Ctrl+A, Ctrl+C, 3 · done: the levels show up by themselves, no Ctrl+V. Pasting your rivalsdata.com address into the box opens it for you. For 10 minutes Timestream watches only for a copy with hero levels; anything else you copy is ignored and not kept. Nothing changes until you press APPLY.",
                "Heroes: SOMJUU added as a Black Panther streamer.",
                "Heroes: every combo now has its steps (some were empty), each step shows its key (RMB, Shift, Q…), and a short line under each combo says its damage and time or what it's for.",
                "Who Counters Me: a BIGGEST THREATS strip at the top, known counters listed first, and a tip shared by several heroes is said once instead of on every row.",
                "Counter Pick: one line at the top with the BEST SWAP and the best pick FROM YOUR POOL.",
                "Easier to read: the small \"Source:\" lines are now an ⓘ you point at (Settings can show them in full), My Pool's header is one line, and Stats' hero list no longer says \"no ranked games\" on every row.",
                "Heroes: TECHNIQUES TO PRACTICE now say how to do each one and what it gets you. Payoffs RivalsVision hasn't confirmed say \"Payoff not confirmed yet\" instead of a claim, and a trick that relies on a bug says it may get patched. The first 5 show; the rest are one click away.",
                "Heroes: every hero's move speed now shows in m/s (12 heroes showed \"600\").",
                "Settings: new PATCH NOTES button (also the \"What's new\" link at the bottom right)."),
            new PatchNote("1.3.2", "2026-12-12", "Second-screen reading and Replay IDs",
                "Match: READ MY SCREEN NOW reads the screen Marvel Rivals is on, so Timestream can stay open on your other screen (it no longer hides itself unless it's on the same screen). With two or more screens there's a GAME SCREEN picker: AUTO, or pick the screen yourself.",
                "Match: the match reader picks up the Replay ID under the end-of-match scoreboard and shows it with a COPY button. It's kept with the match when you save it.",
                "Match: fixed a crash on some scoreboards (a nearly all-white part of the picture), found by testing on real end-of-match screens. All 12 rows read correctly on them.",
                "Match: live status, replay codes and scoreboards from RivalsVision are paused in this version while we ask RivalsVision if that's OK. PLAN THIS MATCH and the screen Replay ID still work.",
                "Heroes: Kingsman265 added as a Magik streamer."),
            new PatchNote("1.3.1", "2026-12-12", "Plan this match",
                "Match: LIVE MATCH has a new PLAN THIS MATCH box. Click your hero and the heroes on their team (the Tab screen shows them) and it shows their comp, what on their team stops your hero, and who to swap to: your role first, then any role. It opens by itself when a match starts. Nothing is read from the game: you click it in, and it shares the lists with Counter Pick and Who Counters Me."),
            new PatchNote("1.3.0", "2026-12-12", "Live match, replay codes and pasted proficiency",
                "Match: new LIVE MATCH section at the top. It shows when you're in a match, lists your recent matches with their replay codes (COPY, ☆ SAVE to keep them), and opens any match's scoreboard: both teams' heroes, K/D/A, damage, healing, ranks and bans. It all comes from your public RivalsVision profile and match pages; nothing is read from the game, and only your own replay codes are saved.",
                "Proficiency: new \"Paste from RivalsData\" box. On RivalsData in your own browser, open the Proficiency tab, press Ctrl+A and Ctrl+C, and paste it in; Timestream picks out the hero names (from the hero pictures) and levels and shows each change (current level → new level) before anything is saved. Names it doesn't know are skipped and listed, levels are kept between 1 and the max, and APPLY saves them as manual levels. A COPY MY UID button copies your UID so you can paste it into RivalsData's search. Timestream never opens or reads RivalsData itself: it only reads the text you paste.",
                "Typing a level (or anything else) into a box on a page no longer jumps to another tab or the hero search.",
                "The orange \"manual levels in use\" note now shows only on the Proficiency page.",
                "If Timestream can't save your settings it now tells you once, instead of failing silently."),
            new PatchNote("1.2.1", "2026-12-12", "More creators, safer saving and manual proficiency",
                "Proficiency: RivalsVision's levels can be days old, so you can now set a hero's level by hand (click the level, or − / +). Manual levels are marked MANUAL, have a RESET, show in every page that uses your proficiency, and drop on their own once RivalsVision reaches them. They are saved in state.json; RivalsVision's data is never changed.",
                "The \"Skip Rivals launcher\" option is gone: Timestream never starts the game executable itself, only Steam's normal launch.",
                "Safety and reliability: Timestream no longer reads Marvel Rivals' settings file at all (the optional in-game sensitivity check is gone; your own sens list stays). A typo in config.json or state.json is no longer overwritten (a .bad copy is kept and you get a message), data files are saved safely, one bad data file no longer stops a refresh, and update downloads are checked more strictly.",
                "Proficiency, My Pool, Stats and Ranked Plan now say when RivalsVision last read your profile and your proficiency levels (from its own page data; orange when old or expired), so stale source data is not mistaken for an app bug. New REFRESH ON RIVALSVISION button on the Proficiency page; REFRESH buttons now wait a few seconds between presses.",
                "Hero pages: Twitch buttons added for more heroes (Spider-Man, Wolverine, and a second Peni Parker player). Only channels confirmed from public pages are listed.",
                "GUIDE tab grown: a plain \"Is this OK for my account?\" box, what each tab does, a glossary of stat and rank words (anything the sources don't define is marked \"our reading\"), and common problems.",
                "Ranked Plan: the goal picker now lists every division (Gold III, Gold II, Gold I, Platinum III...) up to One Above All, and only ranks ahead of you. A goal you have already reached moves up to your next rank, and at the top rank the page says so.",
                "Match reader: player names are now read a second way (the name cell enlarged) and compared with the first read. A name is marked orange whenever the two reads disagree or the spelling is easy to misread (O/0, l/I/1, S/5, B/8, Z/2, a hyphen that may be an underscore). Under a flagged name you get one-click suggestions: your saved spelling of that player from earlier games, or the other reading. Clicking a name box selects it so you can type straight over it."),
            new PatchNote("1.2.0", "2026-12-12", "Matchup helper, rank crests and streamer links",
                "Hero pages: \"Learn advanced tech\" now has one-click Twitch buttons for players who are very good with that hero or known one-tricks. Only channels confirmed from public pages are listed, so it starts small (Peni Parker, Rogue, Hawkeye, The Punisher, Mantis) and grows with updates.",
                "Your own picks still work: add them under \"creators\" in config.json.",
                "Counter Pick has a new MY TEAM button: click the heroes on your own team (typed by hand, nothing is read from the game) and get your team's balance (no tank, no healer, too many damage dealers), the team-ups you already have, and who to add next.",
                "With both teams filled in, the \"add next\" list also weighs who counters the enemy team. Team-only works too.",
                "Ranked Plan shows your current rank crest and your goal's crest in the banner, so progress to the goal reads at a glance. The crests are small pictures downloaded onto your PC on UPDATE; if one is missing the page just shows the rank name.",
                "Tidier top bar: the PLAYER button is now a menu that also holds your RivalsVision, RivalsData and Tracker.gg profile links, and A− / A+ are gone from the bar (text size is still in Settings, or Ctrl + / Ctrl −).",
                "Settings: the end-of-match auto-read switch moved from UPDATES to APP. Stats: a gap between the \"By mode\" and \"By queue\" lists. The installer is about 1.4 MB smaller (unused parts of the built-in Python removed)."),
            new PatchNote("1.1.1", "2026-12-12", "Faster refresh and a tidier app",
                "Refresh on My Pool, Proficiency, Stats and Ranked Plan now takes about 2 seconds (it only fetches your profile) instead of about 10.",
                "Proficiency missions are checked for changes on every refresh with one tiny request, so a new hero or changed mission shows up within the hour.",
                "Hero pages: better Twitch and YouTube links (newest videos, most-watched live streams, top clips this week).",
                "Patch notes moved out of the tab bar: click \"What's new\" at the bottom right.",
                "\"Stay out of dead lanes\" tip now says what it means."),
            new PatchNote("1.1.0", "2026-12-12", "Read the end-of-match screen",
                "NEW: MATCH tab. Press F9 (or the button) on the end-of-match scoreboard and Timestream reads all 12 players: name, hero, kills / deaths / assists, damage, healing and damage blocked. You check and fix anything, then save it.",
                "It only looks at a picture of your screen with Windows' own text reader. It never touches Marvel Rivals' files or memory, never draws over the game, and nothing leaves your PC. It works best with the game in Borderless mode.",
                "Optional: 'Read the end-of-match screen automatically' (off until you switch it on, in the setup window or Settings).",
                "Timestream learns hero icons from the matches you save, so hero names fill in by themselves after a few games.",
                "NEW: this Patch notes tab, and a small 'What's new' note the first time you open a new version.",
                "The setup window now shows new features once after an update, so you can choose what you want."),
            new PatchNote("1.0.5 to 1.0.9", "2026-12", "Earlier updates",
                "My Favorites: a heart on each hero (Heroes tab) and a Favorites filter.",
                "Refresh buttons on My Pool, Tier & Meta, Proficiency, Stats and Ranked Plan; everything in Settings now applies on Save.",
                "Stats follows the season being played (Season 11.5).",
                "Per-hero numbers count every stint, ranked heroes beyond RivalsVision's top 5 come from your saved games, and Deadpool's three versions are rated on their own.",
                "Impact (beta) on Stats, and new views built from your saved games: last-game recap, rank score graph, streaks and tilt check, win rate by map and mode, role profile.",
                "Typos fixed everywhere.")
        };

        int SetupSeen() { double n = J.N(cfg, "setup_version"); return double.IsNaN(n) ? 0 : (int)n; }

        // After updating: the setup window opens once, with the new feature(s) at the top.
        void ShowUpgradeSetup()
        {
            try { ShowSetup(false, true); }
            finally
            {
                cfg["setup_version"] = SetupVersion; state["seenVersion"] = AppVer;
                try { WriteCfg(); } catch { }
                SaveState(); ApplyMatchAuto();
                if (refreshTimer == null) StartRefreshTimer();
            }
        }

        void MaybeWhatsNew()
        {
            if (SelfTest || J.S(state, "seenVersion") == AppVer) return;
            state["seenVersion"] = AppVer; SaveState();
            var n = Notes.FirstOrDefault(x => x.Ver == AppVer);
            if (n != null) WhatsNewDialog(n);
        }

        void WhatsNewDialog(PatchNote n)
        {
            StackPanel sp; var w = MakeDialog(this, "New in " + n.Ver, n.Title, 480, out sp);
            foreach (var it in n.Items.Take(4))
            {
                var t = U.T("•  " + it, 13, P.Text); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(t);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(U.Button("All patch notes", () => { w.Close(); Show("notes"); }));
            row.Children.Add(U.Button("Got it", () => w.Close(), true));
            sp.Children.Add(row);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        FrameworkElement NotesPage()
        {
            var sp = new StackPanel { MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            // a title, so the page says what it is (no tab is lit for it); Settings > PATCH NOTES and "What's new" both open it
            var title = U.Card(U.Col(U.Section("Patch notes"), U.T("What changed in each version, newest first.", 13, P.Dim)), 14);
            sp.Children.Add(title);
            bool first = true;
            foreach (var n in Notes)
            {
                var c = new StackPanel();
                var head = U.Row(U.H(n.Ver.ToUpperInvariant(), 22, first ? P.Yellow : P.Text), U.T("   " + n.Date, 12.5, P.Dim));
                c.Children.Add(head);
                var tt = U.T(n.Title, 14, P.Text, FontWeights.SemiBold); tt.Margin = new Thickness(0, 2, 0, 8); c.Children.Add(tt);
                foreach (var it in n.Items) { var t = U.T("•  " + it, 13, P.Text); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 5); c.Children.Add(t); }
                sp.Children.Add(U.Card(c)); first = false;
            }
            var note = U.T("You are on " + AppVer + ". " + AppName() + " shows the newest entry once after each update.", 12, P.Dim2); note.Margin = new Thickness(10, 6, 0, 10); sp.Children.Add(note);
            return U.Scroll(sp);
        }

        // The setup-window section for the match reader. Returns the "automatic" toggle.
        CheckBox AddMatchFeature(StackPanel sp, Func<string, TextBlock> para, Func<string, TextBlock> lab, bool upgrade)
        {
            sp.Children.Add(lab(upgrade ? "New:  read the end-of-match screen" : "4.  Read the end-of-match screen (optional)"));
            sp.Children.Add(para("After a match, press " + MatchHotkeyText() + " or use + Add in Matches, and Timestream reads all 12 lines of the scoreboard off your screen. Fix anything it got wrong, then save. It works best with the game in Borderless."));
            var auto = U.Toggle(new CheckBox { IsChecked = J.S(cfg, "match_auto") == "True", Foreground = P.Text, Margin = new Thickness(0, 4, 0, 4),
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = P.Text, FontSize = 13, Text = "Read the end-of-match screen automatically (off by default). While Marvel Rivals is the window in front, Timestream checks every few seconds whether the end-of-match scoreboard is showing, using a small picture of your screen that is never saved or sent. When it is, it reads the scoreboard and tells you from the tray; you check it and save." } });
            sp.Children.Add(auto);
            var safe = para("Safe by design: it only looks at screen pixels, like a screenshot. It never reads Marvel Rivals' memory or files, never injects into or hooks the game, never talks to NetEase and never draws over the game. Unofficial: NetEase hasn't approved or banned this kind of tool.");
            safe.FontSize = 11.5; sp.Children.Add(safe);
            return auto;
        }

        // ------------------------------------------------------------ hotkey, capture
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        delegate bool EnumWinProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWinProc f, IntPtr l);
        const int MATCH_HOTKEY_ID = 0x5244;
        bool matchHotkeyOk;

        string MatchHotkeyText() { var t = J.S(cfg, "match_hotkey"); return t == "" ? "F9" : t; }

        void SetupMatchHotkey(IntPtr hwnd)
        {
            matchHotkeyOk = RegisterHotkeyText(hwnd, MatchHotkeyText(), MATCH_HOTKEY_ID);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                try { if (msg == 0x0312 && w.ToInt64() == MATCH_HOTKEY_ID) { handled = true; Dispatcher.BeginInvoke(new Action(ReadScreenNow)); } } catch (Exception ex) { HookError("match hotkey hook", ex); }
                return IntPtr.Zero;
            });
        }

        static string WindowTitle(IntPtr h) { if (h == IntPtr.Zero) return ""; var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
        static bool IsGameTitle(string t) { return (t ?? "").Replace(" ", "").IndexOf("MarvelRivals", StringComparison.OrdinalIgnoreCase) >= 0; }

        // Only window titles and rectangles are looked at (like the taskbar does): the game's process is never opened.
        // The window in front first, then any visible top-level window whose title has "Marvel Rivals" in it.
        IntPtr GameWindow()
        {
            var fg = GetForegroundWindow(); if (IsGameTitle(WindowTitle(fg))) return fg;
            foreach (var t in new[] { "Marvel Rivals", "MarvelRivals" }) { var h = FindWindow(null, t); if (h != IntPtr.Zero) return h; }
            IntPtr found = IntPtr.Zero;
            EnumWindows((h, l) => { if (IsWindowVisible(h) && IsGameTitle(WindowTitle(h))) { found = h; return false; } return true; }, IntPtr.Zero);
            return found;
        }

        // Which monitor the game is on, so Timestream can sit on a second screen. Order: the GAME SCREEN you picked on the MATCH tab,
        // then the monitor the game window is on (remembered in config.json as game_monitor), then the last remembered one, then the
        // monitor Timestream is NOT on (with two or more screens), then the main one.
        static System.Drawing.Rectangle MonRect(IntPtr mon)
        {
            var mi = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            return mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi) ? new System.Drawing.Rectangle(mi.Monitor.L, mi.Monitor.T, mi.Monitor.R - mi.Monitor.L, mi.Monitor.B - mi.Monitor.T) : System.Drawing.Rectangle.Empty;
        }
        static System.Windows.Forms.Screen[] Screens() { return System.Windows.Forms.Screen.AllScreens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToArray(); }
        string gameScreenWhy = "";
        System.Drawing.Rectangle GameScreen(IntPtr game, IntPtr self)
        {
            var all = Screens();
            int pick; if (int.TryParse(J.S(cfg, "game_screen"), out pick) && pick >= 1 && pick <= all.Length) { gameScreenWhy = "screen " + pick + " (you picked it)"; return all[pick - 1].Bounds; }
            if (game != IntPtr.Zero && !IsIconic(game))
            {
                var r = MonRect(MonitorFromWindow(game, 2));
                if (!r.IsEmpty)
                {
                    string key = r.Left + "," + r.Top + "," + r.Width + "," + r.Height;
                    if (J.S(cfg, "game_monitor") != key && !SelfTest) { cfg["game_monitor"] = key; try { WriteCfg(); } catch { } }
                    gameScreenWhy = "the screen Marvel Rivals is on"; return r;
                }
            }
            var mem = J.S(cfg, "game_monitor").Split(',');
            int a, b, c, d;
            if (mem.Length == 4 && int.TryParse(mem[0], out a) && int.TryParse(mem[1], out b) && int.TryParse(mem[2], out c) && int.TryParse(mem[3], out d))
            {
                var r = new System.Drawing.Rectangle(a, b, c, d);
                if (all.Any(s => s.Bounds == r)) { gameScreenWhy = "the screen Marvel Rivals was last on"; return r; }
            }
            var mine = MonRect(MonitorFromWindow(self, 2));
            if (all.Length >= 2 && !mine.IsEmpty) { var other = all.FirstOrDefault(s => s.Bounds != mine && s.Primary) ?? all.First(s => s.Bounds != mine); gameScreenWhy = "the screen Timestream isn't on"; return other.Bounds; }
            gameScreenWhy = "your main screen"; return System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        }

        // A plain copy of what one monitor shows.
        static System.Drawing.Bitmap CaptureRect(System.Drawing.Rectangle r)
        {
            var bmp = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
            return bmp;
        }
        System.Drawing.Bitmap CaptureMonitorOf(IntPtr hwnd)
        {
            var r = hwnd == IntPtr.Zero ? System.Drawing.Rectangle.Empty : MonRect(MonitorFromWindow(hwnd, 2));
            return CaptureRect(r.IsEmpty ? System.Windows.Forms.Screen.PrimaryScreen.Bounds : r);
        }

        // ------------------------------------------------------------ reading
        List<string> testSavedNames;   // --shots / self-test only: pretend these names are in the saved games
        MatchRead curRead; List<PlayerRow> curRows; string curResult = ""; string curStamp = "";
        volatile bool matchBusy; string matchMsg = ""; Brush matchMsgBrush = null;
        DispatcherTimer autoTimer; DateTime lastAuto = DateTime.MinValue, lastAutoLook = DateTime.MinValue; bool balloonHooked;

        string[] Markers()
        {
            var t = J.S(cfg, "match_markers"); if (t == "") t = "MEDALS, FINAL HITS";
            return t.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 2).ToArray();
        }

        string[] AutoMarkers() { return Markers().Concat(new[] { "MEDALS", "FINAL HITS" }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); }

        ReadOptions MakeOptions()
        {
            LoadIconTemplates(); SeedAssetSigs();
            return new ReadOptions { Markers = Markers(), HeroMatcher = MatchHero, HeroScores = h => { SeedAssetSigs(); if (learnedHist == null) learnedHist = LoadLearnedHists(root); return HeroLikeness(h, assetSig, learnedHist); } };
        }

        void ReadScreenNow()
        {
            if (matchBusy || SelfTest) return;
            var self = new WindowInteropHelper(this).Handle;
            var game = GameWindow();
            if (game != IntPtr.Zero && IsIconic(game) && J.S(cfg, "game_screen") == "")
            {
                SetMatchMsg("Marvel Rivals is minimized, so its screen can't be copied. Set the game to Borderless (Settings > Display) so it stays on its screen while you use Timestream on another one.", P.Red);
                return;
            }
            var rect = GameScreen(game, self);
            // Only step out of the way when Timestream is on the same screen as the game: on a second screen it stays put.
            var mine = MonRect(MonitorFromWindow(self, 2));
            bool restore = IsVisible && WindowState != WindowState.Minimized && IsActive && (mine.IsEmpty || mine.IntersectsWith(rect));
            matchBusy = true; SetMatchMsg("Reading " + gameScreenWhy + "…", P.Yellow);
            if (restore) Hide();
            new Thread(() =>
            {
                System.Drawing.Bitmap shot = null; string err = null;
                try { Thread.Sleep(restore ? 450 : 50); shot = CaptureRect(rect); }
                catch (Exception ex) { err = "Couldn't copy the screen: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(() => { if (restore) BringUp(); }));
                if (shot != null) RunRead(shot, false); else Dispatcher.BeginInvoke(new Action(() => { matchBusy = false; SetMatchMsg(err, P.Red); }));
            }) { IsBackground = true }.Start();
        }

        // GAME SCREEN: AUTO / 1 / 2 ... (only shown with two or more monitors). AUTO finds the game's screen by itself.
        FrameworkElement GameScreenPicker()
        {
            var all = SelfTest && shotsTwoScreens ? new System.Windows.Forms.Screen[2] : Screens();
            var row = U.Wrap(); row.Margin = new Thickness(0, 2, 0, 4);
            if (all.Length < 2) return row;
            row.Children.Add(U.T("Game screen  ", 11.5, P.Dim, FontWeights.Bold));
            string cur = J.S(cfg, "game_screen");
            for (int i = 0; i <= all.Length; i++)
            {
                string v = i == 0 ? "" : i.ToString(); bool on = cur == v;
                string label = i == 0 ? "AUTO" : i + (all[i - 1] != null && all[i - 1].Primary ? " (MAIN)" : "");
                var b = U.Slant(U.H(label, 12, on ? P.Text : P.Dim), on ? (Brush)P.Sel : P.Panel2, new Thickness(10, 2, 10, 2), -12); b.Margin = new Thickness(0, 0, 6, 0);
                U.Click(b, () => { if (v == "") cfg.Remove("game_screen"); else cfg["game_screen"] = v; if (!SelfTest) try { WriteCfg(); } catch { } Show("matchlog"); });
                row.Children.Add(b);
            }
            var hint = U.T("   Auto reads the screen Marvel Rivals is on, so Timestream can stay open on your other screen.", 11.5, P.Dim2); hint.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(hint);
            return row;
        }
        bool shotsTwoScreens;   // --shots: draw the picker as if there were two screens

        void OpenScreenshotFile()
        {
            if (matchBusy) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a screenshot of the end-of-match scoreboard", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            System.Drawing.Bitmap shot;
            try { using (var raw = new System.Drawing.Bitmap(dlg.FileName)) shot = new System.Drawing.Bitmap(raw); }
            catch (Exception ex) { SetMatchMsg("Couldn't open that picture: " + ex.Message, P.Red); return; }
            matchBusy = true; SetMatchMsg("Reading the picture…", P.Yellow);
            RunRead(shot, false);
        }

        void RunRead(System.Drawing.Bitmap shot, bool auto)
        {
            new Thread(() =>
            {
                MatchRead res = null; string err = null;
                try
                {
                    err = ScreenReader.OcrError();
                    if (err == null) { res = ScreenReader.Read(shot, MakeOptions()); if (res.Rows.Count == 0 && res.Note == "") res.Note = "No scoreboard found on that picture."; }
                }
                catch (Exception ex) { err = "Reading failed: " + ex.Message; }
                finally { shot.Dispose(); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    matchBusy = false;
                    if (err != null) { SetMatchMsg(err, P.Red); return; }
                    if (auto) lastAuto = DateTime.Now;                    // also after a miss: don't re-read every few seconds while the same screen is up
                    if (auto && (res.Rows.Count < 8 || curRows != null)) { ScreenReader.DisposeIcons(res.Rows); return; }   // not the scoreboard (yet), or you have an unsaved read or edits on screen: say nothing, change nothing
                    LoadRead(res);
                    // clean automatic read + "match_autosave" (Settings, on unless set false): save it now and say so, with UNDO (user, 2026-12-12)
                    if (auto && J.S(cfg, "match_autosave") != "False" && curRows.Count == 12 && curRows.All(x => x.Low.Count == 0 && x.HeroId != "") && (curResult ?? "") != "")
                    {
                        string sid = SaveCurrentId();
                        if (sid != null) { ShowSavedToast(sid); if (tray != null && !IsActive) { try { tray.ShowBalloonTip(6000, AppName(), "Match saved. Open " + AppName() + " to undo or check it.", System.Windows.Forms.ToolTipIcon.Info); } catch { } } return; }
                    }
                    if (auto && tray != null) { try { tray.ShowBalloonTip(8000, AppName(), "Scoreboard read. Click here to check it and save it.", System.Windows.Forms.ToolTipIcon.Info); } catch { } }
                    else { BringUp(); Show("matchlog"); }
                }));
            }) { IsBackground = true }.Start();
        }

        void LoadRead(MatchRead r)
        {
            ScreenReader.DisposeIcons(curRows); curRead = r; curRows = r.Rows; curResult = r.Result; curStamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); GuessMyRow();
            string n = r.Rows.Count + " players read" + (r.Note != "" ? ". " + r.Note : ".") + (r.ReplayId != "" ? " Replay ID " + r.ReplayId + " (Copy is next to the result)." : "");
            int low = r.Rows.Sum(x => x.Low.Count), lowNames = r.Rows.Count(x => x.Low.Contains("name"));
            SetMatchMsg(n + (low > 0 ? " Orange boxes are the ones I'm not sure about: please check them." + (lowNames > 0 ? " " + lowNames + " name" + (lowNames == 1 ? "" : "s") + " to check: click a yellow ↺ suggestion under it, or just type over it." : "") :" Everything looks consistent, but have a quick look."), r.Rows.Count == 12 ? P.Green : P.Yellow);
            if (page == "matchlog") Show("matchlog");
        }

        void SetMatchMsg(string text, Brush b) { matchMsg = text ?? ""; matchMsgBrush = b ?? P.Dim; if (page == "matchlog" && content != null && !matchBusy) Show("matchlog"); else if (page == "matchlog") UpdateMatchMsgOnly(); }
        TextBlock matchMsgBlock;
        void UpdateMatchMsgOnly() { if (matchMsgBlock != null) { matchMsgBlock.Text = matchMsg; matchMsgBlock.Foreground = matchMsgBrush; } }

        // ------------------------------------------------------------ automatic mode
        void StartMatchAuto()
        {
            if (autoTimer != null || SelfTest) return;
            autoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            autoTimer.Tick += (s, e) => AutoTick();
            autoTimer.Start();
            if (tray != null && !balloonHooked) { balloonHooked = true; tray.BalloonTipClicked += (s, e) => { BringUp(); Show("matchlog"); }; }
        }
        void StopMatchAuto() { if (autoTimer != null) { autoTimer.Stop(); autoTimer = null; } }
        void ApplyMatchAuto() { if (page == "matchlog") Show("matchlog"); }
        bool MatchAutoOn { get { return J.S(cfg, "match_auto") == "True"; } }

        // Only runs when switched on AND Marvel Rivals is the window in front. It takes a small picture, looks for the
        // user's end-screen words (Victory / Defeat), and throws the picture away. Only then does it read the scoreboard.
        void AutoTick()
        {
            if (!MatchAutoOn || matchBusy || curRows != null || (DateTime.Now - lastAuto).TotalSeconds < 120) return;
            var fg = GetForegroundWindow(); if (!IsGameTitle(WindowTitle(fg))) return;
            // The screen is NOT grabbed while RivalsVision says you are in a match (no end screen exists then). Every look is a full-screen
            // grab of the game's monitor, which showed as flicker over the game (user 2026-12-12). When the match ends the status changes
            // (checked every 2 minutes while the game is open) and the looks resume; with no status at all, look at most every 30 s.
            if (liveStatus == "in_game") return;
            if (liveStatus == "" && (DateTime.Now - lastAutoLook).TotalSeconds < 30) return;
            lastAutoLook = DateTime.Now;
            // Automatic mode always needs the built-in end-of-match words too ("MEDALS" + "FINAL HITS", never on the Tab screen), even if
            // config.json changes match_markers: custom words can only make it stricter, never let it fire during a match (QC 2026-12-12).
            matchBusy = true; var markers = AutoMarkers();
            var th = new Thread(() =>
            {
                bool go = false; System.Drawing.Bitmap shot = null;
                try
                {
                    using (var look = CaptureMonitorOf(fg)) { if (ScreenReader.OcrError() == null) go = ScreenReader.HasMarker(look, markers); }
                    if (go) { Thread.Sleep(1800); shot = CaptureMonitorOf(fg); }
                }
                catch { go = false; }
                if (go && shot != null) RunRead(shot, true);
                else Dispatcher.BeginInvoke(new Action(() => { matchBusy = false; }));
            }) { IsBackground = true, Priority = ThreadPriority.Lowest };
            th.Start();
        }

        // ------------------------------------------------------------ hero icons (learned from the matches you save)
        Dictionary<string, List<float[]>> iconTpl; Dictionary<string, double[]> assetSig; Dictionary<string, List<double[]>> learnedHist;
        string TplPath { get { return System.IO.Path.Combine(root, "data", "hero-icons.json"); } }
        string histPathTest;   // self-test only: a temp file, so data\screen-matches.json is never touched
        string HistPath { get { return histPathTest ?? System.IO.Path.Combine(root, "data", "screen-matches.json"); } }

        // Type-ahead for the match table (user, 2026-12-12): a small list under a box that filters as you type. Up/Down + Enter or a click
        // picks; Esc closes. "list" gets the box's text and returns the suggestions, best first.
        static void AttachSuggest(TextBox tb, Func<string, IEnumerable<string>> list, Action<string> picked)
        {
            var lb = new ListBox { MaxHeight = 240, MinWidth = 180, Background = P.Panel2, Foreground = P.Text, BorderBrush = P.Hot, BorderThickness = new Thickness(1), FontSize = 13, Focusable = false };
            var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = tb, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = lb };
            bool picking = false;
            Action refill = () =>
            {
                var items = list(tb.Text ?? "").Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(12).ToList();
                lb.ItemsSource = items; lb.SelectedIndex = items.Count > 0 ? 0 : -1;
                pop.IsOpen = items.Count > 0 && tb.IsKeyboardFocusWithin && !(items.Count == 1 && items[0] == tb.Text);
            };
            Action<string> pick = v => { if (v == null) return; picking = true; tb.Text = v; tb.CaretIndex = v.Length; picking = false; pop.IsOpen = false; picked(v); };
            tb.TextChanged += (s, e) => { if (!picking && tb.IsKeyboardFocusWithin) refill(); };
            tb.GotKeyboardFocus += (s, e) => tb.Dispatcher.BeginInvoke(new Action(refill));
            tb.LostKeyboardFocus += (s, e) => { if (!lb.IsMouseOver) pop.IsOpen = false; };
            tb.PreviewKeyDown += (s, e) =>
            {
                if (!pop.IsOpen) return;
                int n = lb.Items.Count;
                if (e.Key == Key.Down) { lb.SelectedIndex = Math.Min(n - 1, lb.SelectedIndex + 1); lb.ScrollIntoView(lb.SelectedItem); e.Handled = true; }
                else if (e.Key == Key.Up) { lb.SelectedIndex = Math.Max(0, lb.SelectedIndex - 1); lb.ScrollIntoView(lb.SelectedItem); e.Handled = true; }
                else if (e.Key == Key.Enter || e.Key == Key.Tab) { if (lb.SelectedItem != null) { pick(lb.SelectedItem as string); if (e.Key == Key.Enter) e.Handled = true; } }
                else if (e.Key == Key.Escape) { pop.IsOpen = false; e.Handled = true; }
            };
            lb.PreviewMouseLeftButtonUp += (s, e) => { var it = ItemsControl.ContainerFromElement(lb, e.OriginalSource as DependencyObject) as ListBoxItem; if (it != null) pick(it.Content as string); };
        }

        void LoadIconTemplates()
        {
            if (iconTpl != null) return;
            iconTpl = new Dictionary<string, List<float[]>>();
            try
            {
                var d = ReadJson(TplPath); if (d == null) return;
                foreach (var kv in d)
                    iconTpl[kv.Key] = J.Arr(kv.Value).Select(x => { var b = Convert.FromBase64String(Convert.ToString(x)); var f = new float[b.Length / 4]; Buffer.BlockCopy(b, 0, f, 0, b.Length); return f; }).ToList();
            }
            catch { }
        }

        void SaveIconTemplates()
        {
            try
            {
                var d = new Dictionary<string, object>();
                foreach (var kv in iconTpl) d[kv.Key] = kv.Value.Select(f => { var b = new byte[f.Length * 4]; Buffer.BlockCopy(f, 0, b, 0, b.Length); return Convert.ToBase64String(b); }).ToArray();
                WriteJsonFile(TplPath, d, badFiles.Contains(TplPath), true);
            }
            catch { }
        }

        void SeedAssetSigs()
        {
            if (assetSig != null) return;
            assetSig = AvatarHists(root, heroes.ToDictionary(h => h.Id, h => h.Avatar ?? ""));
        }

        // hero id -> avatar file (relative to data\), straight from data.json (for the --readshot developer check)
        public static Dictionary<string, string> AvatarPathsFromData(string root)
        {
            var o = new Dictionary<string, string>();
            try
            {
                var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var d = js.DeserializeObject(File.ReadAllText(System.IO.Path.Combine(root, "data", "data.json")));
                foreach (var h in J.A(d, "heroes")) o[J.S(h, "id")] = J.S(J.G(h, "img"), "avatar");
            }
            catch { }
            return o;
        }

        // Learned icons only come from saved games, so before that the avatars Timestream already has give a first guess. Their art is not
        // the in-game portrait (other crop, other drawing, team-coloured background), so the 16x16 fingerprint never matched (0.1-0.6 against
        // the 0.88 it needed, checked 2026-12-12 on a real 2560x1440 scoreboard). A colour histogram without the background got 4 of 7 right
        // first and most others in the top 3, so it is only a guess: the row is always orange ("check") and never saved automatically.
        public static Dictionary<string, double[]> AvatarHists(string root, Dictionary<string, string> avatars)
        {
            var o = new Dictionary<string, double[]>();
            foreach (var kv in avatars)
            {
                try
                {
                    string p = System.IO.Path.Combine(root, "data", (kv.Value ?? "").Replace('/', '\\'));
                    if (kv.Value == "" || !File.Exists(p)) continue;
                    using (var b = new System.Drawing.Bitmap(p))
                    {
                        double w = b.Width * 0.5, h = w / 1.69;   // the face band, shaped like the scoreboard's portrait
                        var h0 = ScreenReader.ColourHist(b, new System.Drawing.Rectangle((int)(b.Width * 0.5 - w / 2), (int)Math.Max(0, b.Height * 0.55 - h / 2), (int)w, (int)h));
                        if (h0 != null) o[kv.Key] = h0;
                    }
                }
                catch { }
            }
            return o;
        }
        // Portraits from saved (checked) games, as colour fingerprints: data\hero-hists.json, hero id -> up to 8. They are the real in-game
        // pictures, so they beat the avatar art; every saved game makes the next guess better.
        static string HistFile(string root) { return System.IO.Path.Combine(root, "data", "hero-hists.json"); }
        public static Dictionary<string, List<double[]>> LoadLearnedHists(string root)
        {
            var o = new Dictionary<string, List<double[]>>();
            try
            {
                if (!File.Exists(HistFile(root))) return o;
                var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(HistFile(root))) as Dictionary<string, object>;
                if (d != null) foreach (var kv in d)
                    o[kv.Key] = J.Arr(kv.Value).Select(x => { var b = Convert.FromBase64String(Convert.ToString(x)); var f = new double[b.Length / 8]; Buffer.BlockCopy(b, 0, f, 0, b.Length); return f; }).ToList();
            }
            catch { }
            return o;
        }
        // hero id -> how alike: the best of its learned portraits, else its avatar (avatars count a little less: other art, other crop)
        public static Dictionary<string, double> HeroLikeness(double[] h, Dictionary<string, double[]> avatars, Dictionary<string, List<double[]>> learned)
        {
            var o = new Dictionary<string, double>();
            if (h == null) return o;
            if (avatars != null) foreach (var kv in avatars) o[kv.Key] = ScreenReader.HistSim(h, kv.Value) * 0.9;
            if (learned != null) foreach (var kv in learned) foreach (var t in kv.Value) { double v = ScreenReader.HistSim(h, t), c; if (!o.TryGetValue(kv.Key, out c) || v > c) o[kv.Key] = v; }
            return o;
        }

        KeyValuePair<string, double> MatchHero(float[] sig)
        {
            string bk = null; double bs = -1;
            foreach (var kv in iconTpl) foreach (var t in kv.Value) { double s = ScreenReader.Sim(sig, t); if (s > bs) { bs = s; bk = kv.Key; } }
            return new KeyValuePair<string, double>(bk, bs);
        }

        void LearnIcons()
        {
            if (curRows == null) return;
            LoadIconTemplates();
            foreach (var r in curRows)
            {
                if (r.Icon == null || r.HeroId == "") continue;
                List<float[]> l; if (!iconTpl.TryGetValue(r.HeroId, out l)) iconTpl[r.HeroId] = l = new List<float[]>();
                if (l.Any(t => ScreenReader.Sim(t, r.Icon) > 0.985)) continue;
                l.Add(r.Icon); while (l.Count > 8) l.RemoveAt(0);
            }
            SaveIconTemplates();
            // and the portrait's colour fingerprint, for the guesser
            try
            {
                if (learnedHist == null) learnedHist = LoadLearnedHists(root);
                foreach (var r in curRows)
                {
                    if (r.Hist == null || r.HeroId == "" || r.Low.Contains("hero") || heroes.All(h => h.Id != r.HeroId)) continue;   // only heroes that were sure or checked
                    List<double[]> l; if (!learnedHist.TryGetValue(r.HeroId, out l)) learnedHist[r.HeroId] = l = new List<double[]>();
                    if (l.Any(t => ScreenReader.HistSim(t, r.Hist) > 0.995)) continue;
                    l.Add(r.Hist); while (l.Count > 8) l.RemoveAt(0);
                }
                var d = new Dictionary<string, object>();
                foreach (var kv in learnedHist) d[kv.Key] = kv.Value.Select(f => { var b = new byte[f.Length * 8]; Buffer.BlockCopy(f, 0, b, 0, b.Length); return (object)Convert.ToBase64String(b); }).ToArray();
                WriteJsonFile(HistFile(root), d, badFiles.Contains(HistFile(root)), true);
            }
            catch { }
        }

        Hero HeroFromText(string t)
        {
            t = (t ?? "").Trim(); if (t == "") return null;
            var ex = heroes.FirstOrDefault(h => h.Name.Equals(t, StringComparison.OrdinalIgnoreCase)); if (ex != null) return ex;
            var pre = heroes.Where(h => h.Name.StartsWith(t, StringComparison.OrdinalIgnoreCase)).ToList(); return pre.Count == 1 ? pre[0] : null;
        }

        // ------------------------------------------------------------ saved matches
        List<object> LoadHistory()
        {
            try { var d = ReadJson(HistPath); if (d != null) return J.A(d, "matches").ToList(); } catch { }
            return new List<object>();
        }

        void SaveCurrent() { SaveCurrentId(); }
        // Returns the saved entry's id (null if nothing was saved).
        string SaveCurrentId()
        {
            if (curRows == null) return null;
            if (histPathTest == null) LearnIcons();
            var list = LoadHistory();
            var players = curRows.Select(r => (object)new Dictionary<string, object> { { "team", r.Team }, { "name", r.Name }, { "hero", r.HeroId }, { "k", r.K }, { "d", r.D }, { "a", r.A }, { "damage", r.Damage }, { "healing", r.Healing }, { "blocked", r.Blocked } }).ToArray();
            string newId = Guid.NewGuid().ToString("N");
            var entry = new Dictionary<string, object> { { "id", newId }, { "at", curStamp }, { "result", curResult }, { "replay", curRead != null ? curRead.ReplayId : "" }, { "players", players } };
            // v1.7 YOUR LINE (Engine17.cs): only a row you confirmed counts as your stat line for that game
            if (myRowConfirmed && myRowIdx >= 0 && myRowIdx < curRows.Count) { entry["me"] = myRowIdx; entry["meConfirmed"] = true; entry["myLine"] = MyLineOf(curRows[myRowIdx]); }
            list.Insert(0, entry);
            try { WriteJsonFile(HistPath, new Dictionary<string, object> { { "matches", list.ToArray() } }, badFiles.Contains(HistPath), true); }
            catch (Exception ex) { SetMatchMsg("Couldn't save: " + ex.Message, P.Red); return null; }
            ScreenReader.DisposeIcons(curRows); curRows = null; curRead = null; ResetMyRow();
            SetMatchMsg("Saved ✔ It is in your list below, and the hero icons were learned for next time.", P.Green);
            if (page == "matchlog") Show("matchlog");
            return newId;
        }

        // Small "Match saved" notice (bottom right, any tab) after an automatic save: UNDO takes it out again, CHECK opens it. Goes away after 20 s.
        Border savedToast;
        void ShowSavedToast(string id)
        {
            if (shell == null) return;
            if (savedToast != null) shell.Children.Remove(savedToast);
            Border toast = null;
            Action close = () => { if (toast != null) shell.Children.Remove(toast); if (savedToast == toast) savedToast = null; };
            var row = U.Wrap();
            var t = U.H("MATCH SAVED ✔", 15, P.Green); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(t);
            row.Children.Add(U.Button("Undo", () =>
            {
                var m = LoadHistory().FirstOrDefault(x => J.S(x, "id") == id);
                if (m != null) DeleteSaved(m);
                SetMatchMsg("Took the automatic save out again.", P.Dim); close();
            }));
            row.Children.Add(U.Button("Check it", () => { var m = LoadHistory().FirstOrDefault(x => J.S(x, "id") == id); close(); if (m != null) { OpenSavedForCheck(m, id); } else Show("matchlog"); }));
            var x0 = U.T("✕", 14, P.Dim); x0.Cursor = Cursors.Hand; x0.Margin = new Thickness(8, 0, 0, 0); x0.VerticalAlignment = VerticalAlignment.Center; x0.MouseLeftButtonUp += (s, e) => close(); row.Children.Add(x0);
            var note = U.T("Read automatically from the end-of-match screen. Settings > Match turns this off.", 11, P.Dim2); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
            toast = new Border { Child = U.Col(row, note), Background = P.Panel, BorderBrush = P.Green, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Width = 380,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 24),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black } };
            Grid.SetRow(toast, 1);
            savedToast = toast; shell.Children.Add(toast);
            var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            tm.Tick += (s, e) => { tm.Stop(); if (savedToast == toast && !toast.IsMouseOver) close(); };
            tm.Start();
        }
        // CHECK IT: the saved copy goes back on the reader for editing and the automatic copy is taken out, so saving again doesn't leave two
        void OpenSavedForCheck(object m, string id) { OpenSaved(m); DeleteSaved(m); SetMatchMsg("The automatic save is back on the reader: fix anything and press Save this game.", P.Yellow); }

        // ------------------------------------------------------------ fill the read from RivalsVision's public /match/<id> page (user, 2026-12-12)
        // Same rules as Live Match (LiveMatch.cs): only with live match on, public pages only (never /api/), one request at a time. The game is
        // found among YOUR matches (replay codes you have, then your match list by time); the page's heroes, names and numbers replace what the
        // picture got wrong. Nothing is fetched or saved beyond what SAVE THIS GAME already keeps.
        bool rvFillBusy;
        void FillFromRv()
        {
            if (curRows == null || rvFillBusy) return;
            string uid = J.S(cfg, "player_id"); if (!RvLiveOn || !uidOk.IsMatch(uid)) return;
            string code = curRead != null ? curRead.ReplayId ?? "" : "";
            DateTime at; if (!DateTime.TryParseExact(curStamp, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out at)) at = DateTime.Now;
            double readT = (at.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var cands = new List<string>();
            if (code != "") foreach (var kv in ReplayCodes) if (Convert.ToString(kv.Value) == code && matchIdOk.IsMatch(kv.Key)) cands.Add(kv.Key);
            var byTime = new Dictionary<string, double>();
            if (liveRows != null) foreach (var r in liveRows) if (!double.IsNaN(r.T)) byTime[r.Id] = r.T + (double.IsNaN(r.Dur) ? 0 : r.Dur);
            try { var hd = ReadJson(System.IO.Path.Combine(root, "data", "history.json")); var hm = J.G(hd, "matches") as Dictionary<string, object>; if (hm != null) foreach (var kv in hm) { double t = J.N(kv.Value, "t"), du = J.N(kv.Value, "dur"); if (!double.IsNaN(t)) byTime[kv.Key] = t + (double.IsNaN(du) ? 0 : du); } } catch { }
            cands.AddRange(byTime.Where(kv => Math.Abs(kv.Value - readT) < 25 * 60 && matchIdOk.IsMatch(kv.Key)).OrderBy(kv => Math.Abs(kv.Value - readT)).Select(kv => kv.Key).Take(2));
            cands = cands.Distinct().Take(3).ToList();
            if (cands.Count == 0) { SetMatchMsg("RivalsVision doesn't list a game of yours from around " + at.ToString("HH:mm") + " yet. It usually shows up a few minutes after the match: press Check now at the top, then try again.", P.Orange); return; }
            rvFillBusy = true; SetMatchMsg("Looking the game up on RivalsVision…", P.Yellow);
            var rows = curRows; var names = rows.Select(r => r.Name).ToList();
            new Thread(() =>
            {
                LiveBoard found = null; string err = null;
                foreach (var id in cands)
                {
                    bool back; string e1; var html = RvGet("/match/" + id, out e1, out back);
                    if (back) { err = "RivalsVision asked us to slow down; try again in a few minutes"; break; }
                    if (html == null) { err = e1; continue; }
                    LiveBoard b = null; try { var boot = RvBoot(html); b = boot == null ? null : ParseMatchBoot(boot, uid); } catch { }
                    if (b == null) continue;
                    bool codeOk = code != "" && b.Code != "" && b.Code == code;
                    int same = b.Players.Count(p => names.Any(n => NameSim(n, J.S(p, "name")) >= 0.75));
                    if (codeOk || ((code == "" || b.Code == "") && same >= 4)) { found = b; break; }
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    rvFillBusy = false;
                    if (curRows != rows) return;   // the read on screen changed meanwhile
                    if (found == null) { SetMatchMsg(err != null ? "Couldn't look it up: " + err : "None of your recent games on RivalsVision matches this scoreboard (Replay ID or names differ).", P.Orange); return; }
                    SetMatchMsg(ApplyRvBoard(found), P.Green);
                    Show("matchlog");
                }));
            }) { IsBackground = true }.Start();
        }

        // name likeness 0..1 (letters and digits only, case ignored)
        static double NameSim(string a, string b)
        {
            Func<string, string> n = x => new string((x ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            a = n(a); b = n(b); if (a == "" || b == "") return 0; if (a == b) return 1;
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i; for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++) for (int j = 1; j <= b.Length; j++) d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            double s = 1 - (double)d[a.Length, b.Length] / Math.Max(a.Length, b.Length);
            if (a.Length >= 4 && (a.Contains(b) || b.Contains(a))) s = Math.Max(s, 0.8);   // a name with extra screen text around it
            return s;
        }

        // Pairs each read row with a page player (K/D/A match + name likeness), then fills hero, name and numbers. Returns what changed.
        string ApplyRvBoard(LiveBoard b)
        {
            var left = b.Players.ToList(); int heroes0 = 0, names0 = 0, nums0 = 0, paired = 0;
            Func<object, string, int> st = (p, k) => { double v = J.N(J.G(p, "stats"), k); return double.IsNaN(v) ? -1 : (int)v; };
            var pairs = new List<Tuple<double, PlayerRow, object>>();
            foreach (var r in curRows) foreach (var p in left)
            {
                double sc = NameSim(r.Name, J.S(p, "name")) + (r.K >= 0 && r.K == st(p, "kills") && r.D == st(p, "deaths") && r.A == st(p, "assists") ? 1 : 0);
                if (sc >= 0.6) pairs.Add(Tuple.Create(sc, r, p));
            }
            var usedR = new HashSet<PlayerRow>(); var usedP = new HashSet<object>();
            foreach (var t in pairs.OrderByDescending(x => x.Item1))
            {
                if (usedR.Contains(t.Item2) || usedP.Contains(t.Item3)) continue;
                usedR.Add(t.Item2); usedP.Add(t.Item3); paired++;
                var r = t.Item2; var p = t.Item3;
                string hid = SafeHero(J.S(p, "hero"));
                if (hid == "") hid = J.A(p, "heroes").Select(x => SafeHero(J.S(x, "id"))).FirstOrDefault(x => x != "") ?? "";
                if (hid != "" && Get(hid) != null && hid != r.HeroId) { r.HeroId = hid; heroes0++; }
                if (hid != "" && Get(hid) != null) r.Low.Remove("hero");
                string pn = J.S(p, "name");
                if (pn != "" && pn != r.Name) { r.NameAlt = r.Name; r.Name = pn; names0++; }
                if (pn != "") r.Low.Remove("name");
                Action<string, int, Action<int>> num = (f, v, set) => { if (v >= 0) { set(v); r.Low.Remove(f); } };
                int k = st(p, "kills"), d = st(p, "deaths"), a = st(p, "assists"), dm = st(p, "damage"), he = st(p, "healing");
                if ((k >= 0 && k != r.K) || (d >= 0 && d != r.D) || (a >= 0 && a != r.A) || (dm >= 0 && dm != r.Damage) || (he >= 0 && he != r.Healing)) nums0++;
                num("k", k, v => r.K = v); num("d", d, v => r.D = v); num("a", a, v => r.A = v); num("damage", dm, v => r.Damage = v); num("healing", he, v => r.Healing = v);
            }
            if ((curResult ?? "") == "" && b.MyCamp >= 0 && b.Winner >= 0) curResult = b.Winner == b.MyCamp ? "Victory" : "Defeat";
            if (curRead != null && (curRead.ReplayId ?? "") == "" && b.Code != "") curRead.ReplayId = b.Code;
            return "Filled from RivalsVision's match page: " + paired + " of " + curRows.Count + " players found, " + heroes0 + " hero" + (heroes0 == 1 ? "" : "es") + ", " + names0 + " name" + (names0 == 1 ? "" : "s") + " and " + nums0 + " row" + (nums0 == 1 ? "" : "s") + " of numbers corrected. Blocked damage isn't on that page, so it stays as read. Check, then Save this game.";
        }

        void OpenSaved(object m)
        {
            var rows = new List<PlayerRow>();
            foreach (var po in J.A(m, "players"))
            {
                var r = new PlayerRow { Team = (int)J.N(po, "team"), Name = J.S(po, "name"), HeroId = J.S(po, "hero"), K = (int)J.N(po, "k"), D = (int)J.N(po, "d"), A = (int)J.N(po, "a"), Damage = (long)J.N(po, "damage"), Healing = (long)J.N(po, "healing"), Blocked = (long)J.N(po, "blocked") };
                rows.Add(r);
            }
            ScreenReader.DisposeIcons(curRows); curRead = new MatchRead { Rows = rows, ReplayId = J.S(m, "replay") }; curRows = rows; curResult = J.S(m, "result"); curStamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");   // saving again is a new copy with its own time and id
            SetMatchMsg("Opened a saved game. Change anything and save again to add it as a new copy.", P.Dim);
            Show("matchlog");
        }

        void DeleteSaved(object m)
        {
            var list = LoadHistory(); string did = J.S(m, "id");
            if (did != "") list.RemoveAll(x => J.S(x, "id") == did);          // entries saved by this version have an id
            else list.RemoveAll(x => J.S(x, "id") == "" && J.S(x, "at") == J.S(m, "at") && J.A(x, "players").Length == J.A(m, "players").Length);   // older entries: by time and size
            try { WriteJsonFile(HistPath, new Dictionary<string, object> { { "matches", list.ToArray() } }, badFiles.Contains(HistPath), true); } catch (Exception ex) { SetMatchMsg("Couldn't delete: " + ex.Message, P.Red); return; }
            Show("matchlog");
        }

        // ------------------------------------------------------------ the page
        FrameworkElement MatchPage()
        {
            var sp = new StackPanel();
            // 1.6.8 overhaul: live status + this session, LAST GAME, then RECENT MATCHES and SAVED REPLAYS as their own cards,
            // then reading a scoreboard off your screen and your saved scoreboards
            liveRecentHost = recentListTest ? new Border { Tag = "match:recentcard" } : null; liveSavedHost = new Border { Tag = "match:savedcard" };
            liveInspectHost = null; gamesList = null; gamesHead = null; whyCard = null;   // 2.1: the games and their page are GAMES (Matches.cs)
            var liveC = LiveCard();   // fills the hosts; with live match off it is only the HOW TO line, at the very bottom
            if (RvLiveOn) sp.Children.Add(liveC);
            if (liveRecentHost != null) sp.Children.Add(U.Card(liveRecentHost));
            // the reader: one row of buttons, the explanations are tooltips
            var top = new StackPanel(); top.Children.Add(U.Section("Read a scoreboard"));
            var btns = U.Wrap(); btns.Tag = "match:controlbar";   // 1.6.5: one control bar
            var readBtn = U.Button("Read my screen now  (" + MatchHotkeyText() + ")", ReadScreenNow, true); readBtn.Margin = new Thickness(0, 0, 8, 6);
            readBtn.ToolTip = "Open the end-of-match scoreboard in Marvel Rivals and press " + MatchHotkeyText() + ". " + AppName() + " reads all 12 players from a picture of your screen, you fix anything it got wrong, then save it. Play in Borderless mode so the screen can be copied. Nothing is read from the game's memory or files, and nothing is sent anywhere.";
            btns.Children.Add(readBtn);
            var openBtn = U.Button("Open a screenshot…", OpenScreenshotFile); openBtn.Margin = new Thickness(0, 0, 8, 6); btns.Children.Add(openBtn);
            var auto = U.Toggle(new CheckBox { IsChecked = MatchAutoOn, Margin = new Thickness(5, 0, 8, 6), VerticalAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = "Read it by itself", Foreground = P.Text, FontSize = 13, FontWeight = FontWeights.SemiBold } });
            auto.ToolTip = "While Marvel Rivals is in front, a small picture of the screen is checked every few seconds for the scoreboard (" + string.Join(" + ", AutoMarkers()) + ") and thrown away. When it's there it is read, and you get a note to check and save it. With the collector on you don't need this.";
            btns.Children.Add(auto); auto.Checked += (s, e) => SetMatchAuto(true); auto.Unchecked += (s, e) => SetMatchAuto(false);
            top.Children.Add(btns); top.Children.Add(GameScreenPicker());
            matchMsgBlock = U.T(matchMsg, 13, matchMsgBrush ?? P.Dim, FontWeights.SemiBold); matchMsgBlock.TextWrapping = TextWrapping.Wrap; matchMsgBlock.Margin = new Thickness(0, string.IsNullOrEmpty(matchMsg) ? 0 : 8, 0, 0);
            top.Children.Add(matchMsgBlock); sp.Children.Add(U.Card(top));

            if (curRows != null && curRows.Count > 0)
            {
                int lowN = curRows.Sum(x => x.Low.Count);
                if (lowN > 0) { var lw = U.T("⚠ " + lowN + (lowN == 1 ? " cell" : " cells") + " read with low confidence: they're highlighted orange below. Check them against your screen before saving.", 13, P.Orange, FontWeights.SemiBold); lw.TextWrapping = TextWrapping.Wrap; lw.Tag = "match:lowconf"; top.Children.Add(lw); }
                sp.Children.Add(MyLineCard());   // v1.7: confirm which row is you before it counts as your stat line
                sp.Children.Add(U.Card(PreviewTable()));
            }

            sp.Children.Add(U.Card(liveSavedHost));
            if (SelfTest || PendingNotes().Count > 0 || GamesWithNotes().Count > 0) { var nc = Safe("your notes", NotesCard); if (nc != null) sp.Children.Add(nc); }   // 1.6.9 your notes; an empty card isn't shown
            // history
            var hist = LoadHistory();
            var hc = new StackPanel(); hc.Children.Add(U.Section("Your saved scoreboards"));
            if (hist.Count == 0) { var t = U.T("Nothing saved yet. Your first read will show up here once you press Save.", 13, P.Dim); hc.Children.Add(t); }
            else
            {   // 1.6.5: scan and filter: a search over names and heroes, and the result
                var bar = U.Wrap(); bar.Margin = new Thickness(0, 0, 0, 6); bar.Tag = "match:boardfilter";
                var q = new TextBox { Width = 220, FontSize = 13, Text = boardQuery, ToolTip = "Search a player name, hero or date" };
                q.TextChanged += (o, e) => { boardQuery = q.Text; if (boardListHost != null) boardListHost.Child = SavedBoardList(LoadHistory()); };
                var qf = U.Field(q); qf.Margin = new Thickness(0, 0, 10, 4); bar.Children.Add(qf);
                foreach (var f in new[] { "All", "Victory", "Defeat" })
                {
                    string ff = f; bool on = boardResult == f;
                    var pill = U.SubTab(f, on, () => { boardResult = ff; Show("matchlog"); }, 11); pill.Margin = new Thickness(0, 0, 6, 4); bar.Children.Add(pill);   // CBI 6
                }
                hc.Children.Add(bar);
            }
            boardListHost = new Border { Child = SavedBoardList(hist) }; hc.Children.Add(boardListHost);
            if (hist.Count > 0) sp.Children.Add(U.Card(hc));
            if (!RvLiveOn) sp.Children.Add(liveC);
            return U.Scroll(sp);
        }

        string boardQuery = "", boardResult = "All"; Border boardListHost;
        internal static bool BoardMatches(object m, string query, string result, Func<string, string> heroName)
        {
            if (result != "All" && J.S(m, "result") != result) return false;
            string q = (query ?? "").Trim(); if (q == "") return true;
            if (J.S(m, "at").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return J.A(m, "players").Any(p => J.S(p, "name").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (heroName(J.S(p, "hero")) ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        UIElement SavedBoardList(List<object> hist)
        {
            var hc = new StackPanel();
            var shown = hist.Where(m => BoardMatches(m, boardQuery, boardResult, id => { var h = Get(id); return h == null ? "" : h.Name; })).ToList();
            if (hist.Count > 0 && shown.Count == 0) hc.Children.Add(U.T("No saved scoreboard matches that.", 13, P.Dim));
            foreach (var m in shown.Take(30))
            {
                var mm = m; var ps = J.A(mm, "players");
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var del = U.Button("Delete", () => DeleteSaved(mm)); DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                var open = U.Button("OPEN", () => OpenSaved(mm)); DockPanel.SetDock(open, Dock.Right); row.Children.Add(open);
                string res = J.S(mm, "result"); var rb = res == "Victory" ? P.Green : res == "Defeat" ? P.Red : P.Dim;
                row.Children.Add(U.Row(U.T(J.S(mm, "at"), 13, P.Text), U.T("   " + (res == "" ? "result not set" : res) + "   ·   " + ps.Length + " players", 13, rb)));
                hc.Children.Add(row);
            }
            return hc;
        }

        void SetMatchAuto(bool on)
        {
            cfg["match_auto"] = on;
            try { WriteCfg(); } catch { }
            if (on) StartMatchAuto();
        }

        FrameworkElement PreviewTable()
        {
            var c = new StackPanel(); c.Children.Add(U.Section("Check it, then save"));
            // result + date
            var rr = U.Wrap(); rr.Margin = new Thickness(0, 0, 0, 8);
            rr.Children.Add(U.T("Result  ", 13, P.Dim));
            var resBtns = new List<Border>(); string[] resNames = { "Victory", "Defeat", "Draw" };
            for (int i = 0; i < resNames.Length; i++)
            {
                string rn = resNames[i]; int ii = i;
                var b = U.Slant(U.H(rn.ToUpperInvariant(), 12.5, curResult == rn ? P.Black : P.Dim), curResult == rn ? (Brush)P.Hot : P.Panel2, new Thickness(10, 3, 10, 3), -12); b.Margin = new Thickness(0, 0, 6, 0); resBtns.Add(b);
                U.Click(b, () => { curResult = rn; for (int k = 0; k < resBtns.Count; k++) U.SetPill(resBtns[k], k == ii); });
                rr.Children.Add(b);
            }
            rr.Children.Add(U.T("    " + curStamp, 12, P.Dim2));
            if (curRead != null && curRead.ReplayId != "")
            {
                string rid = curRead.ReplayId;
                rr.Children.Add(U.T("      REPLAY ID  ", 11.5, P.Dim, FontWeights.Bold));
                rr.Children.Add(U.H(rid, 15, P.Yellow));
                var cp = U.Button("Copy", () => CopyCode(rid)); cp.Margin = new Thickness(8, 0, 0, 0); rr.Children.Add(cp);
            }
            c.Children.Add(rr);

            double[] w = { 34, 170, 130, 52, 52, 52, 92, 92, 92 };
            string[] hd = { "", "NAME", "HERO", "K", "D", "A", "DAMAGE", "HEALING", "BLOCKED" };
            Func<Grid> newRow = () => { var g = new Grid { Margin = new Thickness(0, 2, 0, 2) }; foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(x + 6) }); return g; };
            var hg = newRow();
            for (int i = 0; i < hd.Length; i++) { var t = U.T(hd[i], 11.5, P.Dim2, FontWeights.Bold); t.Margin = new Thickness(6, 0, 0, 0); Grid.SetColumn(t, i); hg.Children.Add(t); }
            var table = new StackPanel(); table.Children.Add(hg);
            int lastTeam = -1;
            // names from your saved games, newest first: a read name that is close to one of them gets a one-click "use my saved spelling"
            var savedNames = new List<string>();
            try { foreach (var m in LoadHistory()) foreach (var po in J.A(m, "players")) { string sn = J.S(po, "name"); if (sn != "" && !savedNames.Contains(sn)) savedNames.Add(sn); } } catch { }
            if (testSavedNames != null) savedNames.AddRange(testSavedNames);          // --shots only
            foreach (var r in curRows)
            {
                var pr = r;
                if (r.Team != lastTeam) { var tl = U.H(r.Team == 0 ? "YOUR TEAM (top)" : "OTHER TEAM (bottom)", 14, P.Yellow); tl.Margin = new Thickness(2, lastTeam < 0 ? 4 : 12, 0, 2); table.Children.Add(tl); lastTeam = r.Team; }
                var g = newRow();
                if (r.IconBmp != null) { var im = new Image { Width = 30, Height = 30, Source = ToSource(r.IconBmp), Stretch = Stretch.UniformToFill, ToolTip = "What I saw here" }; Grid.SetColumn(im, 0); g.Children.Add(im); }
                Action<int, string, string, Action<string>> cell = (col, key, text, set) =>
                {
                    var tb = new TextBox { Text = text, FontSize = 13 }; var f = U.Field(tb); f.Margin = new Thickness(3, 0, 3, 0); tb.Padding = new Thickness(6, 4, 6, 4);
                    Action paint = () => { bool lo = pr.Low.Contains(key); f.BorderBrush = lo ? P.Orange : P.Line; f.Background = lo ? P.B("#E9A34E", 0.14) : null; tb.ToolTip = lo ? "Low confidence: check this against your screen" : null; };   // 1.6.5: low-confidence cells stand out
                    paint(); tb.LostKeyboardFocus += (s, e) => paint();
                    tb.TextChanged += (s, e) => { if (tb.IsKeyboardFocusWithin) { pr.Low.Remove(key); set(tb.Text); } };
                    Grid.SetColumn(f, col); g.Children.Add(f);
                };
                Func<long, string> num = v => v < 0 ? "" : v.ToString(CultureInfo.InvariantCulture);
                Func<string, long> parse = s => { long v; return long.TryParse(new string((s ?? "").Where(char.IsDigit).ToArray()), out v) ? v : -1; };
                cell(1, "name", r.Name, s => pr.Name = s);
                {
                    // name box + one-click fixes underneath: your saved spelling, or the other way the screen was read
                    var nf = g.Children[g.Children.Count - 1] as Border; var ntb = nf.Child as TextBox;
                    ntb.GotKeyboardFocus += (s, e) => ntb.SelectAll();                      // type straight over a wrong name
                    // type-ahead from names you have saved before, your own name and the other reading: closest to what was read first
                    {
                        string me = J.S(J.G(D, "player"), "name"), alt = r.NameAlt, read0 = r.Name;
                        AttachSuggest(ntb, t =>
                        {
                            var pool = new List<string>(savedNames); if (!string.IsNullOrEmpty(me)) pool.Insert(0, me); if (!string.IsNullOrEmpty(alt)) pool.Insert(0, alt);
                            string q = (t ?? "").Trim(); if (q == read0 && !pr.Low.Contains("name")) return new string[0];
                            if (q == "" ) return pool;
                            return pool.Where(n => n != q).Select(n => new { n, sc = n.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 2 : n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ? 1.5 : NameSim(q, n) })
                                .Where(x => x.sc >= 0.55).OrderByDescending(x => x.sc).Select(x => x.n);
                        }, v => { pr.Name = v; pr.Low.Remove("name"); nf.BorderBrush = P.Line; });
                    }
                    string saved = ScreenReader.SavedSpelling(r.Name, savedNames);
                    var opts = new List<KeyValuePair<string, string>>();
                    if (saved != null) opts.Add(new KeyValuePair<string, string>("saved", saved));
                    if (r.Low.Contains("name") && !string.IsNullOrEmpty(r.NameAlt) && r.NameAlt != r.Name && r.NameAlt != saved) opts.Add(new KeyValuePair<string, string>("other read", r.NameAlt));
                    if (opts.Count > 0)
                    {
                        g.Children.Remove(nf); var col = new StackPanel(); col.Children.Add(nf); Grid.SetColumn(col, 1); g.Children.Add(col);
                        var chips = new StackPanel { Margin = new Thickness(6, 1, 0, 0) }; col.Children.Add(chips);
                        foreach (var o in opts)
                        {
                            string val = o.Value;
                            var chip = U.T("↺ " + (o.Key == "saved" ? "saved: " : "other read: ") + val, 11.5, P.Yellow, FontWeights.SemiBold);
                            chip.ToolTip = o.Key == "saved" ? "Use the spelling from your saved games" : "Use the other reading of this name";
                            U.Click(chip, () => { ntb.Text = val; pr.Name = val; pr.Low.Remove("name"); nf.BorderBrush = P.Line; chips.Visibility = Visibility.Collapsed; });
                            chips.Children.Add(chip);
                        }
                    }
                }
                // hero: type the name; the box next to it shows who it is
                var hero = byId.ContainsKey(r.HeroId ?? "") ? byId[r.HeroId] : null;
                var htb = new TextBox { Text = hero != null ? hero.Name : "", FontSize = 13 }; var hf = U.Field(htb); hf.Margin = new Thickness(3, 0, 3, 0); htb.Padding = new Thickness(6, 4, 6, 4);
                Action hpaint = () => hf.BorderBrush = pr.Low.Contains("hero") ? P.Orange : P.Line;
                hpaint(); htb.LostKeyboardFocus += (s, e) => hpaint();
                htb.ToolTip = "Type the hero's name (Spider-Man, Luna...). Timestream remembers the icon for next time.";
                htb.TextChanged += (s, e) => { if (!htb.IsKeyboardFocusWithin) return; var h = HeroFromText(htb.Text); pr.HeroId = h != null ? h.Id : ""; if (h != null) pr.Low.Remove("hero"); };
                // type-ahead: every hero, names that start with what you typed first, then names containing it
                AttachSuggest(htb, t => { t = t.Trim(); var all = heroes.Select(h => h.Name).OrderBy(n => n); if (t == "" || (hero != null && t == hero.Name && pr.Low.Contains("hero"))) return all;
                        return all.Where(n => n.StartsWith(t, StringComparison.OrdinalIgnoreCase)).Concat(all.Where(n => n.IndexOf(t, StringComparison.OrdinalIgnoreCase) > 0)); },
                    v => { var h = HeroFromText(v); if (h != null) { pr.HeroId = h.Id; pr.Low.Remove("hero"); hpaint(); } });
                htb.GotKeyboardFocus += (s, e) => htb.SelectAll();
                Grid.SetColumn(hf, 2); g.Children.Add(hf);
                cell(3, "k", r.K < 0 ? "" : "" + r.K, s => pr.K = (int)parse(s)); cell(4, "d", r.D < 0 ? "" : "" + r.D, s => pr.D = (int)parse(s)); cell(5, "a", r.A < 0 ? "" : "" + r.A, s => pr.A = (int)parse(s));
                cell(6, "damage", num(r.Damage), s => pr.Damage = parse(s)); cell(7, "healing", num(r.Healing), s => pr.Healing = parse(s)); cell(8, "blocked", num(r.Blocked), s => pr.Blocked = parse(s));
                foreach (UIElement ge in g.Children) if (Grid.GetColumn(ge) != 0) ((FrameworkElement)ge).VerticalAlignment = VerticalAlignment.Top;   // a row with suggestion links is taller: keep its other boxes the normal size
                table.Children.Add(g);
            }
            c.Children.Add(new ScrollViewer { Content = table, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var note = U.T("Orange boxes are the ones I'm not sure about. Type over anything that's wrong.", 12, P.Dim);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 10, 0, 0); c.Children.Add(note);
            var bar = U.Wrap(); bar.Margin = new Thickness(0, 12, 0, 0);
            bar.Children.Add(U.Button("Save this game", SaveCurrent, true));
            var d1 = U.Button("Discard", () => { ScreenReader.DisposeIcons(curRows); curRows = null; curRead = null; ResetMyRow(); SetMatchMsg("", P.Dim); Show("matchlog"); }); bar.Children.Add(d1);
            if (RvLiveOn && uidOk.IsMatch(J.S(cfg, "player_id")))
            {
                var fill = U.Button(rvFillBusy ? "Filling…" : "Fill from RivalsVision", FillFromRv); fill.ToolTip = "Finds this game in your RivalsVision match list (by its Replay ID or time) and fills heroes, names and numbers from its public match page. Only when live match is on.";
                bar.Children.Add(fill);
            }
            var names = U.Button("Copy all names", () => { try { Clipboard.SetText(string.Join("\r\n", curRows.Select(x => x.Name))); SetMatchMsg("Names copied: one per line.", P.Dim); } catch { } }); bar.Children.Add(names);
            c.Children.Add(bar);
            return c;
        }

        static BitmapSource ToSource(System.Drawing.Bitmap b)
        {
            try
            {
                using (var ms = new MemoryStream())
                {
                    b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0;
                    var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze(); return bi;
                }
            }
            catch { return null; }
        }
    }
}
