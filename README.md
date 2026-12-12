# Timestream

A free, fan-made Windows companion for **Marvel Rivals**: hero guides, counter picks, team counters, tier list and meta, and a ranked plan from your public profile.

**[⬇ Download the latest version](https://github.com/imadothisforeverfr-sketch/timestream/releases/latest)**: get `Timestream-Setup.exe` and run it.

## Screenshots
<p align="center"><img src="docs/screenshots/home.png" alt="HOME: days left in the season, the new hero, what's coming next and your season at a glance" width="100%"></p>
<p align="center"><i>HOME: days left in the season, the new and next hero, and your season at a glance</i></p>

<table>
<tr>
<td width="50%"><img src="docs/screenshots/heroes.png" alt="Heroes"><br><b>Heroes</b>: combos with the real ability names and keys, every ability and what stops it</td>
<td width="50%"><img src="docs/screenshots/counter-pick.png" alt="Counter pick"><br><b>Counter pick</b>: pick the enemies, get a quick look and who to swap to</td>
</tr>
<tr>
<td><img src="docs/screenshots/who-counters-me.png" alt="Who counters me"><br><b>Who counters me</b>: the heroes that beat yours and what they stop you with</td>
<td><img src="docs/screenshots/tier-and-meta.png" alt="Tier and meta"><br><b>Tier &amp; meta</b>: the tier list and ranked win, pick and ban rates by rank</td>
</tr>
<tr>
<td><img src="docs/screenshots/ranked-plan.png" alt="Ranked plan"><br><b>Ranked plan</b>: how far your goal is and what your replays say to fix</td>
<td><img src="docs/screenshots/stats.png" alt="Stats"><br><b>Stats</b>: last game recap, streaks, win rate by map and mode</td>
</tr>
<tr>
<td><img src="docs/screenshots/my-pool.png" alt="My pool"><br><b>My pool</b>: your best heroes by role, from your public profile</td>
<td></td>
</tr>
</table>

<sub>Screenshots show a demo player. Hero art in them is © Marvel / NetEase.</sub>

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
- Only downloads public pages: rivalsvision.com, rivalstracker.com and marvelrivals.com, plus the picture of the new season's official trailer (YouTube).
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
