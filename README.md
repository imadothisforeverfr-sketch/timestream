# Timestream

A free, fan-made Windows companion for **Marvel Rivals**: reviews of your own games, hero guides, counter picks, the tier list and your road to the rank you want.

**[⬇ Download the latest version](https://github.com/imadothisforeverfr-sketch/timestream/releases/latest)**: get `Timestream-Setup.exe` and run it.

[Overview](#overview) · [Screenshots](#screenshots) · [What it does](#what-it-does) · [How it works](#how-it-works) · [Privacy](#private-and-hands-off-the-game) · [Known issues](#known-issues)

> **📌 Timestream Collector** (optional)
>
> A companion program that records your matches from the screen while you play. Install it from **Settings > Collector** in Timestream.
>
> [Project page and documentation](https://github.com/imadothisforeverfr-sketch/timestream-collector)

## Overview

Timestream is a personal match tracker and review tool. It keeps your games on your own PC and helps you see what to work on.

- **Match reviews**: fights, deaths, ults and the scoreboard for each game, as far as they were recorded
- **Your trends**: recurring mistakes, form, and your record by hero, map and mode
- **Preparation**: guides and matchups for all 56 heroes, counter picks, and notes on the ranked maps
- **Automatic tracking (optional)**: the [collector](https://github.com/imadothisforeverfr-sketch/timestream-collector) saves your matches while you play

It covers your own games only. There are no player lookups or leaderboards. Timestream is free, has no ads and needs no account.

## Screenshots

**This session**: the games of your latest sitting next to your usual, and the review of the game you pick

<img src="docs/screenshots/session.png" alt="This session with a match review" width="100%">

**Home**: your last game, one thing to work on, your form, and the season roadmap with new skins

<img src="docs/screenshots/home.png" alt="Home" width="100%">

**Counter pick**: pick the enemies and get a quick look: who to play, what to watch, who to swap to

<img src="docs/screenshots/counter-pick.png" alt="Counter pick" width="100%">

**Heroes**: combos with the real ability names and keys, every ability and what stops it

<img src="docs/screenshots/heroes.png" alt="Heroes" width="100%">

<details>
<summary><b>More screenshots</b> (Matches, Maps, Who counters me, Tier list, Ranked, You, Season Wrapped)</summary>

**Matches**: further down the same review: every fight, and who killed whom

<img src="docs/screenshots/match.png" alt="Matches" width="100%">

**Maps**: every map's layout with notes per round, your record there and who does well on it

<img src="docs/screenshots/maps.png" alt="Maps" width="100%">

**Who counters me**: the heroes that beat yours and what they stop you with

<img src="docs/screenshots/who-counters-me.png" alt="Who counters me" width="100%">

**Tier list**: the tiers, and ranked win, pick and ban rates by rank

<img src="docs/screenshots/tier-and-meta.png" alt="Tier list" width="100%">

**Ranked**: how far your goal is, your rank score over the season and what to fix first

<img src="docs/screenshots/ranked-plan.png" alt="Ranked" width="100%">

**You**: your Impact Score, what keeps repeating, and your win rate by hero, map, mode and queue

<img src="docs/screenshots/stats.png" alt="You" width="100%">

**Season Wrapped**: your season so far: games, time played, best streak, top heroes, best game and Impact Score by week

<img src="docs/screenshots/season-wrapped.png" alt="Season Wrapped" width="100%">

</details>

<sub>Screenshots show a demo player ("Rival"). Hero art in them is © Marvel / NetEase.</sub>

## What it does
- **Home**: your last game, the one thing to work on, your form, and what's coming this season.
- **Matches**: every game you played, with a review of the one you pick. Export a **replay file** yourself from RivalsData's replay viewer and Timestream picks it up from your Downloads folder: every fight, your deaths, every ult, damage and the objective over time, where you went, the scoreboard and who killed whom.
- **You**: Impact Score, what keeps repeating, a calendar of your games, your best games, your record by map, mode and party size, and proficiency levels, from your public profile (UID optional) and your saved games. **Season Wrapped** comes as cards you can save as pictures.
- **Heroes**: how to play all 56, combos, techniques, abilities and what stops them. **Counter pick** shows who to swap to against the enemies you click, and **Who counters me** shows who beats your hero. The **Tier list** is Timestream's own, worked out from ranked win, pick and ban rates for the rank you choose. Hero pages also have players to watch and a place for your crosshair codes.
- **Maps**: every ranked map with its routes, how your heroes did there and where you die. The guide has a **trainer** for abilities and game sense that asks what you got wrong more often.
- **Ranked**: points to go, wins needed, and your rank score over the season.
- **Stream overlay (optional)**: today's record, rank and streak for OBS. Off until you turn it on.
- **Screen reader (optional)**: press **F9** on the end-of-match scoreboard to save it. You check it before it counts.
- **Collector (optional)**: reads your screen while you play and saves every match by itself. It is [its own project](https://github.com/imadothisforeverfr-sketch/timestream-collector) and not part of this download: one button in **Settings > Collector** gets it. Timestream starts it with the game, and it stops when you close the game.
- **This session**: the games of your latest sitting with their totals, next to your usual.
- **F8** shows Timestream over the game, **Esc** goes back. Change the key in **Settings**. The **?** at the top opens the guide, which explains every page and score.
- Can start with Windows, in the tray, so there is nothing to open. Off until you turn it on.
- Tells you when a new version is out. The installer updates it and keeps your settings.

## How it works

```mermaid
flowchart LR
    W["Public web pages<br/>heroes, maps, rates,<br/>your public profile"] --> T["Timestream<br/>on your PC"]
    G["Marvel Rivals<br/>on your screen"] -. "optional" .-> C["Collector"]
    C -- "one file per match" --> T
    R["Your replay files<br/>(optional)"] --> T
    T --> Y["Match reviews, your stats,<br/>hero guides, rank plan"]
```

**Timestream** is the app you look at. It downloads public hero, map and rate pages, adds your own games, and works everything out on your PC. The scores, the tier list and the advice are its own calculations, and the guide in the app (**?**) explains each one.

**The collector** is a separate program with one job: turning what's on your screen into a match file.

1. Timestream sees that Marvel Rivals is running, by the program's name, and starts the collector in the background.
2. The collector looks at the game's window: the loading screen, the kill feed, your ult charge, the Tab scoreboard and the end scoreboard.
3. When the match ends it writes one file to a folder on your PC, in a [published format](docs/INGEST_CONTRACT.md).
4. Timestream checks the file, adds the match and opens its review: what cost you the game or won it, every fight it saw, your deaths and your ults.
5. When you close the game, the collector stops.

**Ways to add your games**

| | What you do | What you get |
|---|---|---|
| Public profile | add your player ID once | your match list and season stats, when your profile is public |
| Collector | install it once | the scoreboard of all 12 players, fights, deaths and ults |
| Replay file | export a game from RivalsData's replay viewer | the most detail: positions, every ult, damage and the objective over time |

They work together: the same match from two of them becomes one game with the details of both.

## Private, and hands off the game
- Never touches the game: nothing injected, no game memory, files or settings read or changed, nothing drawn over it. It only checks whether the game is running, by the program's name. The screen reader looks at a picture of your screen. NetEase has not reviewed or approved it.
- Never shows anything the game hides, like enemy picks. In Counter pick, the enemy team is only what you click.
- In your Downloads folder it only looks at files named `replay*.json`, and copies them; a switch in Settings turns that off.
- Other players from a replay file are kept as heroes and numbers, never names or IDs. A scoreboard you read with F9 and save keeps the names on it, on your PC only.
- Only downloads public pages: rivalsvision.com, rivalstracker.com and marvelrivals.com (including the weekly patch notes, for skins), counterwatch.gg (counter ratings and hero numbers per map), map layout pictures from static.dotgg.gg, the public hero data on GitHub (mr-calculator), Steam's public news feed for Marvel Rivals (skins and the store), and Marvel Rivals' official YouTube video list and the pictures of their trailer and costume reveal videos. One switch in Settings turns all of it off.
- Downloads the collector from its GitHub page only when you press Install. While the collector is on, it then looks there every few hours for a newer version and installs it, never during a game. A switch in Settings turns that off.
- Never contacts RivalsVision's private /api/, and never contacts RivalsData.
- No account, and nothing about you is sent. Feedback is anonymous.
- Hero art is © Marvel / NetEase and is downloaded from the official site onto your own PC; it is not included here.

## Known issues

Current limitations, as of version 3.0.2 with collector 0.9.2.

| What | Where it stands |
|---|---|
| The collector misses some kills | It caught 74 to 84 of every 100 kills in real matches so far. The page shows how much was seen, and gives no match score under 80 %. |
| Quick Play or Competitive can show as "Other" | This can happen on a map newer than your collector. Games marked "Other" get no Impact Score. |
| A match can be missing if you leave early | The game shows the end scoreboard for about three seconds. If you leave before that, the match is still listed, but without your numbers unless you looked at Tab near the end. |
| Heroes in new skins can show as unknown | The collector never guesses. It learns a skin once it has seen it clearly. |
| Ultrawide screens | Reading them is new and has only been tried with test pictures so far. |
| 18v18 | Only your own row is read. |
| Celestial Husk | No routes for this map yet. |
| Your match list from the web can lag or stay empty | It comes from public pages, and your profile has to be public in the game. |
| Windows or an antivirus may warn about the installer | It isn't signed with a paid certificate. See below. |

To report a problem, [open an issue](https://github.com/imadothisforeverfr-sketch/timestream/issues) or use **Feedback** in the app.

If Windows says "Windows protected your PC", click **More info > Run anyway**. Some antivirus programs flag small new unsigned programs by mistake; see [READ ME FIRST](docs/READ%20ME%20FIRST.txt).

## Building from source
For reference only (see License). Windows only, no extra tools needed for the app:
```
src\build-exe.cmd
```
uses the C# compiler that ships with Windows (.NET Framework 4). Data scripts (`update.py`, `build.py`) need Python 3.13; release builds bundle it. The installer is made with [Inno Setup 6](https://jrsoftware.org/isinfo.php) from `installer/Timestream.iss`.

## License
**© 2026 imadothisforeverfr-sketch. All rights reserved.** This is not open-source software. You may download and use the official releases for free and read the code, but copying, modifying, redistributing or re-uploading it, or any part of it, requires written permission. See [LICENSE.txt](LICENSE.txt).

*Timestream is not affiliated with Marvel, NetEase or Marvel Rivals.*
