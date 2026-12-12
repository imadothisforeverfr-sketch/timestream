# Timestream

A free, fan-made Windows companion for **Marvel Rivals**: hero guides, counter picks, team counters, tier list and meta, and a ranked plan from your public profile.

**[⬇ Download the latest version](https://github.com/imadothisforeverfr-sketch/timestream/releases/latest)**: get `Timestream-Setup.exe` and run it.

## What it does
- **Heroes**: combos, abilities, ultimates and what stops them.
- **Who counters me / Counter pick**: pick the enemies and see who to swap to and what to call out.
- **Tier & meta**: current win and pick rates by rank.
- **My pool, Proficiency, Ranked plan**: from your public RivalsVision profile (UID optional).
- **F8** shows it over the game; **Esc** goes back. Change the hotkey in **⚙ Settings**.
- Tells you when a new version is out; the installer updates it and keeps your settings.

## Safe and private
- Does not touch the game or its files (it can optionally *read* your settings file to show sensitivity).
- Only downloads public pages: rivalsvision.com, rivalstracker.com and marvelrivals.com.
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
