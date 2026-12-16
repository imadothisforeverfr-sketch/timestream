# Timestream

A free, fan-made Windows companion for **Marvel Rivals**: hero guides, counter picks, team counters, tier list and meta, and a ranked plan from your public profile.

**[⬇ Download the latest version](https://github.com/imadothisforeverfr-sketch/timestream/releases/latest)**: get `Timestream-Setup.exe` and run it.

## Screenshots

**HOME**: days left in the season, the new and next hero, skins in the store and coming soon, and your season at a glance

<img src="docs/screenshots/home.png" alt="HOME" width="100%">

**Counter pick**: pick the enemies and get a quick look: who to play, what to watch, who to swap to

<img src="docs/screenshots/counter-pick.png" alt="Counter pick" width="100%">

**Heroes**: combos with the real ability names and keys, every ability and what stops it

<img src="docs/screenshots/heroes.png" alt="Heroes" width="100%">

<details>
<summary><b>More screenshots</b> (Match, Maps, Who counters me, Tier &amp; meta, Ranked plan, Stats, Season Wrapped)</summary>

**Match**: live match from your public profile, your recent games with replay codes and scoreboards, and each game's Impact Score with what went well

<img src="docs/screenshots/match.png" alt="Match" width="100%">

**Maps**: every map's layout with notes per round, your record there and who does well on it

<img src="docs/screenshots/maps.png" alt="Maps" width="100%">

**Who counters me**: the heroes that beat yours and what they stop you with

<img src="docs/screenshots/who-counters-me.png" alt="Who counters me" width="100%">

**Tier & meta**: the tier list and ranked win, pick and ban rates by rank

<img src="docs/screenshots/tier-and-meta.png" alt="Tier & meta" width="100%">

**Ranked plan**: how far your goal is, your rank score and what your replays say to fix

<img src="docs/screenshots/ranked-plan.png" alt="Ranked plan" width="100%">

**Stats**: last game recap with its Impact Score, streaks, win rate by map, mode and queue

<img src="docs/screenshots/stats.png" alt="Stats" width="100%">

**Season Wrapped**: your season so far: games, time played, best streak, top heroes, best game and Impact Score by week

<img src="docs/screenshots/season-wrapped.png" alt="Season Wrapped" width="100%">

</details>

<sub>Screenshots show a demo player ("Rival"). Hero art in them is © Marvel / NetEase.</sub>

## What it does
- **Heroes**: combos, abilities, ultimates and what stops them.
- **Who counters me / Counter pick**: pick the enemies and see who to swap to and what to call out.
- **Tier & meta**: current win and pick rates by rank.
- **My pool, Proficiency, Stats, Ranked plan**: from your public RivalsVision profile (UID optional). Out-of-date proficiency? Set levels by hand or paste them from RivalsData.
- **Match**: *Live match* shows when you're in a match, your recent matches with their **replay codes** (copy, save) and each match's scoreboard, all from your public RivalsVision profile. Plus an optional end-of-match screen reader (beta).
- **F8** shows it over the game; **Esc** goes back. Change the hotkey in **⚙ Settings**.
- Tells you when a new version is out; the installer updates it and keeps your settings.

## Private, and hands off the game
- Never touches the game: nothing injected, no game memory, files or settings read or changed, nothing drawn over it. The optional match reader only looks at a picture of your screen. NetEase has not reviewed or approved it.
- Never shows anything the game hides (like enemy picks). Live match only uses your own public profile and public match pages.
- Only downloads public pages: rivalsvision.com, rivalstracker.com and marvelrivals.com (including the weekly patch notes, for skins), counterwatch.gg (counter ratings and hero numbers per map), map layout pictures from static.dotgg.gg, the public hero data on GitHub (mr-calculator), Steam's public news feed for Marvel Rivals (skins and the store), and Marvel Rivals' official YouTube video list and the pictures of their trailer and costume reveal videos.
- Never contacts RivalsVision's private /api/ itself. The optional browser helper passes on your own data that your browser already loaded from RivalsVision, to Timestream on this PC only.
- No account, nothing about you is sent. Feedback is anonymous.
- Hero art is © Marvel / NetEase and is downloaded from the official site onto your own PC; it is not included here.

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
