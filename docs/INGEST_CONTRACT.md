# Timestream ingest contract: `match-ingest.v1.json`

Status: **live since 2.0.1, extended in 2.0.2** (2026-12-18). The inbox folder watcher is built (`src/Ingest17.cs`, off by
default; `"external_ingest": true` in config.json turns it on). Accepted files are saved as your games (`src/Pass202.cs`,
`data\inbox-matches.json`) and their extra parts feed COACH'S READ / ANALYSIS / RANKED PLAN (`src/Capture202.cs`). The local
endpoint is documented here and not built.

## Why this exists

Timestream gets your matches from your own saved data first: games saved from your public match pages, your
end-of-match scoreboard read off the screen (READ MY SCREEN), and what you type in by hand. This contract lets a tool
**you run yourself** hand Timestream a finished match as a JSON file, in one fixed format, without Timestream
reaching into anything.

### What this contract never allows

- No Overwolf or any other in-game overlay framework.
- No reading of game files, game memory, logs or process internals. The only check Timestream makes on the game is
  whether its process is running, by name.
- **Timestream itself** does no scraping and calls no unofficial NetEase or RivalsVision API endpoints
  (`rivalsvision.com/api` included), and no Cloudflare workarounds. Timestream makes no API calls at all for this
  contract, and no collector code ships in its public zip. An outside tool you run may do an opt-in REST lookup of your
  **own** post-match history and send the result as `source.kind: "external_adapter"` (see "Opt-in external adapter").
- No lookups of other players. A file may list the whole lobby; Timestream keeps the other rows of that match **only as team,
  hero and numbers** (for its scoreboard), never a name or an ID.

## Sources, in order of trust

| Source | Default | What it is |
|---|---|---|
| `LocalCaptureSource` | **on** | READ MY SCREEN / AUTO: the end-of-match scoreboard read from screen pixels, which you confirm or edit before saving. |
| Manual entry | **on** | You type or fix the numbers yourself (QUICK MARKS, notes, the scoreboard editor). |
| `ExternalIngestSource` (inbox folder) | **off** | Files dropped into `%AppData%\Timestream\inbox\` by a tool you run. Turned on with `"external_ingest": true` in config.json. |
| Local endpoint `127.0.0.1` | **off, not built** | The same JSON sent with an HTTP POST to the user's own PC only. See below. |

When two sources describe the same match (same `matchId`, or same end time ±120 s with the same hero), the one higher
in this table wins field by field: a field that source left `null` is filled from the next one down.

## The file

- **Name:** anything ending in `.json`, for example `2026-12-18T21-14-03Z-match.json`. Timestream ignores other
  extensions and anything starting with `.` or `~` (a file still being written).
- **Encoding:** UTF-8, with or without a BOM. At most 512 KB.
- **Write it atomically:** write `name.json.tmp`, then rename it to `name.json`. The watcher only reacts to `.json`.
- **When it's read:** as soon as it lands (file watcher), and every 30 s as a safety poll (a watcher can miss events), and
  again on FORCE UPDATE (STATS, Ctrl+F5), which also reports new / updated / already saved / rejected counts.
- **After reading:** a good file moves to `inbox\done\`, a bad one to `inbox\rejected\` with a `name.json.why.txt`
  next to it saying why. Nothing in the inbox is ever deleted.

### Top level

```json
{
  "schema": "match-ingest.v1",
  "source": { "name": "my-tool", "version": "0.3.1", "kind": "screen-capture" },
  "match": { ... },
  "me": { ... },
  "lobby": [ ... ],
  "events": [ ... ],
  "timeline": { ... }
}
```

| Field | Type | Required | Notes |
|---|---|---|---|
| `schema` | string | yes | Exactly `"match-ingest.v1"`. Any other value is rejected. |
| `source.name` | string | yes | Shown in the app as where the match came from. 1–40 characters. |
| `source.version` | string | no | |
| `source.kind` | string | yes | Exactly one of `screen-capture`, `ocr`, `manual`, `replay-review`, `external_adapter`, `other` (see "Enum values" below). |
| `source.confidence` | number \| null | no | 2.0.1. 0–1, how sure the capture is (OCR). Kept for display; never a reason to reject. |
| `source.needs_review` | bool \| null | no | 2.0.1. `true` when a person should check the numbers. Never a reason to reject. |
| `source.confidenceDetail.fields`, or `me.confidence` | object | no | 3.5.0. How sure each number of your line is, `{ "deaths": 0.62 }`, 0–1, by the names used in `me` (`kills`, `deaths`, `assists`, `finalHits`, `damageDealt`, `damageBlocked`, `healingGiven`, `accuracy`). Under 0.75 the match page names it. Never a reason to reject. |
| `match` | object | yes | See below. |
| `me` | object | yes | Your own stat line. The only player data Timestream keeps. |
| `lobby` | array | no | Up to 12 rows. Kept with the match as team, hero and numbers only; names are never stored. |
| `events` | array | no | Timeline events. Optional; see below. |
| `proficiency` | array | no | 2.0.2. Your own hero proficiency, read off the game's proficiency screen. See "Proficiency (2.0.2)". |
| `timeline` | object | no | 2.1. The whole match as read off your screen, for the full match page. See "`timeline`". |

### `match`

| Field | Type | Required | Notes |
|---|---|---|---|
| `matchId` | string \| null | no | The game's match ID when known (e.g. from the end-of-match screen). Joins the file to a saved game. |
| `replayId` | string \| null | no | The replay code shown in-game. Digits only. |
| `endedAt` | string | yes | ISO 8601 with offset, e.g. `2026-12-18T21:14:03-05:00`. **When the match ended** (Timestream's own `t` means the same). |
| `durationSec` | number \| null | no | Match length in seconds. |
| `mode` | string | yes | `Quick Play`, `Competitive`, `18v18` or `Other`. Only the first two count for streaks, Tilt Guard and sessions. `18v18` goes to the 18v18 (Lord grind) log only. |
| `modeName` | string \| null | no | 2.0.1. The mode as the game names it, up to 40 characters. `Other` with a `modeName` matching `18v18` / `18 vs 18` is treated exactly like `mode: "18v18"`. |
| `bans` | string[] | no | 3.5.0, collector 0.9.3. The heroes banned in a ranked match: up to 12 different 4-digit hero IDs. Read off the screen after the match, never in the ban and pick phase. Left out when nothing was read. Timestream drops bad entries and never refuses a file for them; kept as `bn`, used only for your ranked record by banned hero. |
| `map` | string \| null | no | Map name as the game shows it. |
| `result` | string | yes | `win`, `loss` or `draw`. |
| `score` | string \| null | no | Rounds won, yours first: `"2-1"`, `"0-2"`. 3.5.0: kept and shown when it fits the result (one digit each). Collector 0.9.3 sends it for Domination, where the rounds say it. |

### `me`

Every number is a whole-match total unless the name says otherwise. **Any field may be `null`**: `null` means "this
source doesn't know", and the app shows `—`. Never send `0` for unknown.

| Field | Type | Notes |
|---|---|---|
| `heroIds` | string[] | Required, at least one. 4-digit hero IDs, first = most played (e.g. `["1036"]`). |
| `heroSeconds` | object | Optional (app 3.0.2, collector 0.9.2). Seconds played per hero in `heroIds`, e.g. `{"1038": 275, "1024": 35}`. Leave it out when most of the match wasn't watched. Your stats then count each hero by its share; your own fix in the app always wins. |
| `role` | string \| null | `Vanguard`, `Duelist` or `Strategist`. |
| `kills`, `deaths`, `assists`, `finalHits` | int \| null | |
| `damageDealt` | int \| null | |
| `damageTaken` | int \| null | |
| `damageBlocked` | int \| null | What the scoreboard calls blocked. It is the damage you took, and Timestream keeps it as damage taken (`tk`), also from `lob` rows (`blk`). `damageTaken` wins when both are there. |
| `healingGiven` | int \| null | |
| `healingReceived` | int \| null | Not on any screen Timestream reads itself. Send it only when your tool reads **your own** value from an allowed source (your match detail screen, or the opt-in external adapter); otherwise `null`. 2.0.2: shown on ANALYSIS / COACH'S READ when present. |
| `damageBoostReceived` | int \| null | Same as `healingReceived`. |
| `accuracy` | number \| null | 0–100. After a hero swap the game's scoreboard does not show the whole game's accuracy, so Timestream leaves it out when `heroSeconds` names two or more heroes, or when it is 0 next to damage dealt. |
| `abilities` | array \| null | `[{ "name": string, "uses": int\|null, "damage": int\|null, "healing": int\|null }]`, your own only. 2.0.2: kept (up to 24) and the top three show on COACH'S READ. `null` unless a source really has it. |
| `finalHitsByAbility`, `deathsByAbility` | array \| null | Optional (app 3.5.0, collector 0.9.4 with its extras on). `[{ "heroId": string, "name": string\|null, "count": int }]`: the killer's hero and the ability of the final hit, on your final hits and on your deaths. `name` = the ability's official English name, `null` = not recognized. Final hits, never damage. Up to 60 rows, `count` 1 to 200; a row that doesn't fit is left out, the file is kept. A name that is no ability of that hero counts as unknown. Saved as `fa` and `da`. |
| `rankPointsDelta` | int \| null | Competitive only. |

### `lobby[]` (optional; kept as team, hero and numbers)

`{ "team": 0|1, "isMe": bool, "name": string|null, "heroIds": string[], "kills", "deaths", "assists", "damageDealt", "healingGiven", "damageBlocked", "award" }`,
each number `int|null`; `award` is `"MVP"`, `"SVP"` or `null` (3.5.0). Used only to draw that match's bars (EVERYONE IN THIS MATCH) while it's open.
`uid` fields are refused: a file containing any other player's UID is rejected.

### `events[]` (optional)

Each event: `{ "at": number, "type": string, "data": object|null }`, where `at` is seconds from match start.

| `type` | `data` |
|---|---|
| `kill` | `{ "victimHeroId": string\|null, "byMe": true }` |
| `death` | `{ "killerHeroId": string\|null, "cause": string\|null }`: `cause` is one of the death tags (`picked first`, `staggered`, `traded`, `enemy ult`, `out of position`, `caught alone`, `no escape`). 3.0.0, optional: `"us"`, `"them"` = players alive on each side at that moment, you included; `"life"` = seconds since you came back. |
| `assist` | `null` |
| `ult` | `{ "state": "ready" \| "used" }`. 3.0.0, optional on `used`: `"team"` = your team's kills while it ran; `"us"`, `"them"` = players alive. |
| `round` | `{ "n": int, "result": "win"\|"loss"\|null }` |
| `objective` | `{ "text": string }` |
| `note` | `{ "text": string }` (max 160 characters, like a ⏱ note) |
| `fight` | 2.0.2. `{ "end": number, "result": "win" \| "loss" \| "even" }` (`even` since 3.0.0): a team fight from `at` to `end` (seconds) and who won it. 3.0.0, optional: `"us"`, `"them"` = kills by each side; `"open"` = 1 you got the first kill, -1 you died first on your team, 0 neither. Used for OPENING KILL → FIGHT WON. Without it, fights are grouped from your kill / death times (20 s apart = a new fight) with no result. |

Optional on any event (Timestream 2.0): `"pos": { "x": number, "y": number }`, **your own** position at that moment, normalized
to the map's layout (`x` from the left, `y` from the top, both 0..1). Add `"space": "minimap"` when it comes from the minimap crop (a map pack's `calibration.minimap` places it; see `MAP_LAYOUT_PACKS.md`). The 2D MAP REPLAY on COACH'S READ draws it. There is no field
for teammates' or enemies' positions: other players are never placed. Without `pos`, the map says "Position tracks: Not captured locally".

Events are added to that game's marks (the same list ⏱ QUICK MARKS writes to), so they show in NOTES, YOUR NOTES, the
TIMELINE and the 2D MAP REPLAY with no pinning by hand (2.0.1). The file is matched to a saved game by `matchId`, else by
`endedAt` within 120 s and the same hero. `kill` becomes a "Kill" note, `ult` a Ult ready / Ult used marker, `round` a
Round start, `death` a Death marker (with `cause`), `note` / `objective` a note; `assist` is not shown. Your own markers
and pins are never changed; pinning or editing by hand is an optional fix on top.

**First file wins.** Reconcile before writing to the inbox: once a game has markers from an inbox file, later files for
that game add nothing, and an 18v18 game (same `matchId`, else same `endedAt`) is logged once.
Unknown `type` values are kept but not shown.

### `timeline` (optional, 2.1; Timestream-Collector 0.7.0 on)

Fills the full match page (scoreboard of everyone, match flow, fights, who killed whom, ult charge). Only numbers and hero IDs:
there is no field for a name. Times are seconds from match start (under 7200). A player is a row number in `lob`, -1 = unknown.
**Leave out what wasn't read**: a missing number shows as a dash or its column isn't shown; a 0 counts as a real 0.

| Key | What |
|---|---|
| `v` | 1. Any other value: the timeline is left out. |
| `lob` | Up to 24 rows `{s, me, h, k, d, a, fh, dmg, heal, blk, fk, fd, kw, aw}`: `s` 1 = your team, 0 = theirs; `me` 1 = you (one row at most); `h` = hero IDs (empty = not recognized); kills, deaths, assists, final hits, damage, healing, blocked, first kills of a fight, first to die in a lost fight, final hits in won fights; `aw` = `"MVP"` / `"SVP"` (3.5.0), left out for everyone else. |
| `kl` | Up to 1000 kills `[time, 1 = an enemy died / -1 = one of yours died, killer row, victim row, killer hero ID or "", victim hero ID or ""]`. |
| `ft` | Up to 200 fights `{s start, e end, w 1 won / 0 lost / -1 even, us, th}` (kills by each side). |
| `uc` | Up to 1500 readings of your ult charge `[time, percent 0-100]`. |
| `tm` | `{us, them}` = each team's final hits; `{kp, dmg, heal}` = your share of your team in percent. |
| `rounds` | Up to 10 `{at, w}`; `w` 1 / 0 only when known. |
| `seen` | `{from, to, gap, kills, of}`: watched from / to, seconds not seen in between, kills seen, kills in the match (or null). |

- **All or nothing.** `kl` points into `lob`, so one wrong row could blame the wrong player. If anything doesn't fit, the whole
  timeline is left out and the app says so. The match itself is still saved. Unknown keys are ignored and never stored.
- `lob`, `kl`, `ft` and `seen` of one file stay together: they are never mixed with another record's.
- Under 80 % of the match's kills seen: first kills and kills in won fights aren't shown, and the game gets no match score.
- `seen` with a part missing puts one line on top of the match page saying what was watched.
- The full page needs at least one `ft` row and two `lob` rows. With less, the scoreboard and your numbers still show.

## What Timestream keeps from an accepted file (2.0.2)

Saved in `data\inbox-matches.json` (never published, never written into history.json; build.py adds the games for each build):

- The game: end time, mode, map, hero, result, K/D/A, length, matchId / replayId, source kind + name, a quality score.
- `ln`: your stat line where the file has it: `damageDealt`, `healingGiven`, `damageTaken`, `damageBlocked`, `finalHits`,
  `accuracy`, `healingReceived`, `damageBoostReceived`, `rankPointsDelta` (`null` stays out, `0` is kept). A line with damage or
  healing gives that game a stat-line Impact Score (the same tier as a screen read; with final hits, a full line). Your own
  confirmed screen read still wins over it.
- `ab`: `me.abilities` (up to 24, `name` + `uses` / `damage` / `healing`).
- `ev`: a digest of `events`: kills by enemy hero and deaths by enemy hero (hero IDs only, never names), fights, opening kills /
  deaths, fight results (from `fight` events), ults used / ready, your kills in the 8 s after each Ult used, how many positions.
- `evs` (3.0.0): the `kill`, `death`, `ult` and timed `fight` events themselves, up to 400, for FIGHT BY FIGHT and the match
  headline: second, type, enemy hero ID, fight end and result. No names, no positions; other event types are not kept here.
- `lob`, `kl`, `ft`, `uc`, `tm`, `rounds`, `seen` (2.1): the cleaned `timeline`. `rv` marks a replay file's record and is never set from it.

Same game = same `matchId`, same `replayId`, or the same hero ending within 120 s (two different `matchId`s are two games). A
better record (reviewed > needs_review, typed / looked-up > screen read, then confidence) replaces the saved one and keeps the
parts only the old one had; an equal or weaker record only **adds parts the saved one lacks** (field by field) and changes
nothing it has. Sample / test files (`source.name` containing `sample`, `selftest` or `smoke`) are never saved as games.

## Proficiency (2.0.2)

```json
"proficiency": [ { "heroId": "1036", "level": 12, "points": 340, "pointsToNext": 60 } ]
```

| Field | Type | Notes |
|---|---|---|
| `heroId` | string | 4-digit hero ID. |
| `level` | int | 1–999, the level the screen shows. |
| `points` | int \| null | Points into the current level. |
| `pointsToNext` | int \| null | Kept for display only. |

Your own screen only. Each row becomes an OCR reading on PROFICIENCY (`data\prof-readings.json`: one per hero per 10 minutes,
the same level and points twice is skipped). A row that doesn't fit (no 4-digit `heroId`, `level` outside 1–999 or not whole,
negative `points`) is skipped; it never rejects the file. A file may carry only proficiency: `match` / `me` are still required,
so send the last game's match with it.

## Capture paths: what fills each "Not captured locally" (2.0.2)

STATS > CAPTURE PATHS (inbox on) shows this table with how many saved collector games have each part; every
"Not captured locally" line has the same text on hover.

| What the app shows as missing | Contract field | How the collector captures it (own player only) | Without it |
|---|---|---|---|
| Position tracks (2D MAP REPLAY) | `events[].pos {x, y, space: "minimap"}` | Minimap crop (window capture) at each event; your own arrow only; normalized with the map pack's `calibration.minimap` (`MAP_LAYOUT_PACKS.md`). | Pinning a marker on the map by hand. |
| Kill matrix (who you killed / who killed you) | `events[]` `kill {victimHeroId}`, `death {killerHeroId}` | Kill-feed region (top right), only rows that show your own name; hero portraits matched to hero IDs. No names kept. | Death causes you tag. |
| Opening kills / deaths | derived from `kill` / `death` events | Worked out by Timestream: your own first kill or death in each fight, not always the fight's first. The real first kill needs the timeline (`kl`, `ft`). | — |
| Fight windows and results | `events[]` `fight {end, result}` | Kill-feed team colours over a fight window, or the round banner. | Fights grouped by time, no result. |
| Ult markers and what an ult got | `events[]` `ult {state}` (+ `kill` events) | Ult charge ring (bottom centre): 100% = ready, drop to 0 = used. Kills within 8 s after = what it got. | Ult markers by hand. |
| Per-ability damage / healing | `me.abilities` | Only from a screen of your own that lists it (the in-game match detail page, if it shows abilities) or the opt-in external adapter when its API returns your own ability numbers. | Stays empty. |
| Healing received | `me.healingReceived` | Your own match detail page if it shows it, or the opt-in external adapter. Never guessed. | Stays empty. |
| Damage boost received | `me.damageBoostReceived` | Same as healing received. | Stays empty. |
| Damage / healing / blocked / final hits | `me.damageDealt`, `healingGiven`, `damageTaken`, `damageBlocked`, `finalHits`, `accuracy` | End-of-match scoreboard OCR (your row), or the external adapter. READ MY SCREEN does the same in the app. | K/D/A Impact Score. |
| Proficiency level (and why it differs from Impact) | `proficiency[]` | The hero's proficiency screen OCR (level + points). | Typing it on PROFICIENCY. |
| Rank points change | `me.rankPointsDelta` | Post-match rank screen. Saved with the game; not used in RANKED PLAN yet. | RANKED PLAN uses your saved rank history. |

## Collector sync checklist (2.0.2, for Timestream-Collector)

All additions are optional v1 fields: today's collector files keep working unchanged.

1. `contract.py`: allow top-level `proficiency` (rows `{heroId, level, points, pointsToNext}`) and the `fight` event type
   (`data: {end, result}`); keep the same "skip, don't reject" rule for bad proficiency rows.
2. `contract.py`: `me.killMatrix` is not read by Timestream. Send who-killed-whom as `kill` / `death` events with
   `victimHeroId` / `killerHeroId` (hero IDs only) instead; leave `killMatrix` out or `null`.
3. `contract.py` / `SERVER_ONLY`: rename the idea to "only when your own source has it": `healingReceived`,
   `damageBoostReceived` and `abilities` may be filled when your own match detail screen or the external adapter really
   returns your own value; otherwise `null` (never `0`).
4. `local_cv`: kill-feed crop → `kill` / `death` events with hero IDs (rows naming you only); ult ring → `ult` events;
   minimap crop → `pos` with `space: "minimap"`; proficiency screen → `proficiency[]`; optional `fight` windows.
5. Keep sample / test files' `source.name` containing `sample`, `selftest` or `smoke`: Timestream never saves those as games.
6. Write `.json.tmp`, then rename; Timestream also re-checks the inbox every 30 s and on FORCE UPDATE.
7. Never put `uid` keys outside `me`, other players' names in `events`, or another account's UID in `me`.

## Enum values (2.0.1; the exact strings, case-sensitive)

- `source.kind`: `screen-capture`, `ocr`, `manual`, `replay-review`, `external_adapter`, `other`
  (collector mapping: `manual_import` -> `manual`, `local_cv` -> `ocr`, the REST adapter -> `external_adapter`)
- `match.mode`: `Quick Play`, `Competitive`, `18v18`, `Other` (send `18v18` directly; `Other` + `modeName: "18 vs 18"` also works)
- `match.result`: `win`, `loss`, `draw`

## OCR / screen-capture provenance (2.0.1)

For a tool that reads **your own** end-of-match or proficiency screen with Windows OCR (or Timestream's own READ MY SCREEN):

- Set `source.kind` to `ocr` (a picture you only cropped or tagged by hand stays `screen-capture`).
- `source.confidence` (0–1) and `source.needs_review` are optional; low confidence never rejects a file.
- Own player only: `me` is your row. Other rows of the scoreboard go in `lobby[]` (team, hero and numbers are kept) or nowhere, and never with
  a `uid`. A `uid` in `me` must be the player ID in this PC's config.json.
- `healingReceived`, `damageBoostReceived` and `abilities` are `null` unless the screen you read shows **your own** value.
- A field the OCR couldn't read is `null`, never `0`.
- Write `name.json.tmp`, then rename it to `name.json` (the inbox ignores `.tmp` files).

Timestream writes this itself: with `"external_ingest": true`, MATCH > BREAKDOWN > COACH'S READ has **SEND OCR SNAPSHOT TO
INBOX**. It sends a game whose YOUR LINE you confirmed after READ MY SCREEN, as `source.name: "timestream"`, `kind: "ocr"`.

## Opt-in external adapter (2.0.1, user decision 2026-12-18)

An outside tool (for example Timestream-Collector's `external_adapter.py`) may look up **your own** post-match history
through a third-party REST API, only after you turn it on in that tool (its API key and your own UID set). Timestream
never makes that call; it only checks the file it writes, with the same rules as every other source:

- `source.kind: "external_adapter"`; `source.name` names the tool (e.g. `"collector"`). `kind: "other"` with an extra
  field such as `"method": "api"` is also accepted (unknown fields are ignored), but `external_adapter` is the one to use.
- Own player only: the UID goes in `me` (`uid`, `playerId`, `player_id` or `player_uid`) and must be the player ID in this
  PC's config.json. Any key ending in `uid` outside `me` (`mvp_uid`, `svp_uid`, a lobby row's `uid` ...) rejects the file,
  so leave those out.
- Fields the API doesn't give are `null` (for example `replayId`, `damageBlocked`, `finalHits`): Timestream shows them as
  "Not captured locally" / `—`, never as 0. Server-only fields stay `null` unless the API really returns your own value.
- Modes it can't name: `mode: "Other"` with `modeName`; 18v18 as `mode: "18v18"` (or `Other` + `modeName: "18v18"`), which
  goes to the 18v18 grind log only.
- Same atomic write (`.tmp`, then rename) and the same inbox folder.

## 18v18 routing (2.0.1)

An accepted `18v18` file adds one game (with `durationSec` as its minutes, 0 when unknown) to the 18v18 grind log
(`data\grind-18v18.json`, shown under the 18v18 scope on PROFICIENCY and STATS). It never counts toward ranked, Tilt
Guard, Ranked Read, Impact or Quick Play numbers.

## Validation (what gets a file rejected)

- Not JSON, over 512 KB, or `schema` isn't `match-ingest.v1`.
- Missing `source.name`, `source.kind`, `match.endedAt`, `match.mode`, `match.result` or `me.heroIds`.
- A `source.kind`, `match.mode` or `match.result` outside the enum values above, or a `modeName` that isn't text up to 40 characters.
- `endedAt` more than 10 minutes in the future, or before 2024-12-01.
- A number that's negative, or a string where a number belongs.
- Any `uid`/`playerId`/`player_id` field, or any key ending in `uid`, outside `me`.
- More than 12 lobby rows or 500 events.
- A `uid`/`playerId`/`player_id`/`player_uid` inside `me` that isn't the player ID in this PC's config.json (a file about another account).
- An event `pos` without numeric `x` and `y` between 0 and 1.

A `timeline` that doesn't fit never rejects the file (it is left out). A player ID in it does, as anywhere else.

## The opt-in local endpoint (documented, not built)

- **Off by default.** Turned on only in Settings > MATCH, and only for this session unless "keep on" is ticked.
- Listens on `127.0.0.1` only (never `0.0.0.0`), port 47615 by default.
- `POST /ingest/v1` with the JSON above as the body (`Content-Type: application/json`), plus the header
  `X-Timestream-Key: <key>`. The key is made on first use and kept in `data\bridge.key` (already on the never-publish list).
- Replies `202` (accepted, same rules as the inbox), `400` with the reason, `401` (wrong key), `413` (too big).
- No CORS headers, so web pages can't call it.
- Everything it accepts goes through the same code path as an inbox file.

## Capture expansion audit (2.0.4, proposals for Timestream-Collector)

An audit of every place Timestream 2.0.4 still says "Not captured locally", with a non-intrusive way to fill each one.
Every capture below uses window capture of the game's own screen plus OCR or template matching only. None of them reads
memory, injects a DLL or overlay, touches anti-cheat or calls a game API. Files still arrive as `.json.tmp` and are renamed
to `.json` in `%AppData%\Timestream\inbox\`. Nothing here changes v1. Fields marked *proposed* are ignored by Timestream
2.0.4 (readers ignore fields they don't know) until a later version reads them.

| Still missing in 2.0.4 | Where it shows | Proposed capture (own player only) | Field |
|---|---|---|---|
| Your stat line when the lossy screenshot fails | MATCH > ANALYSIS, COACH'S READ signals | **Lossless own-row fallback**: grab the end-of-match scoreboard as PNG straight from the window (no JPEG step), crop only the highlighted own row, and OCR each column with **multi-crop passes** (3 crops a few pixels apart, majority vote). | `me.*` as today; *proposed* `source.passes` (int) |
| How sure each number is | COACH'S READ confidence, needs_review | **Confidence-scored hints**: per-field OCR confidence 0..1; below 0.6 = `needs_review`. | *proposed* `me.confidence {field: 0..1}` |
| Death times (VOD checklist, PACE bands) | COACH'S READ, 2D MAP REPLAY | **Tab-screen snapshots**: when Tab is held, read your own row's K/D/A; a deaths +1 between two snapshots = a `death` event at that time (±snapshot gap). Kill-feed rows naming you stay the precise source. | `events[] death {}` (existing) |
| Fight windows with results | PACE bands, fight rings | Kill-feed team colours over a window (existing plan) plus the round / point-capture banner as a fight end. | `events[] fight {end, result}` (existing) |
| Ult timing and value | ULT MARKERS, VOD checklist | Ult ring crop (existing plan); add a second crop pass at 2 Hz around 100% so ready → used is never missed. | `events[] ult {state}` (existing) |
| Position tracks | 2D MAP REPLAY (now shows a time lane instead) | Minimap crop at each event (existing plan); also one every 10 s while alive, so routes show between fights. | `events[].pos` (existing) |
| MVP / SVP award | COACH'S READ headline | End-of-match award banner OCR ("MVP" / "SVP" next to your name). | *proposed* `me.award` |
| Rank points change | RANKED PLAN | Post-match rank screen OCR (existing); RANKED PLAN can read `ln.rpd` once it's in real files. | `me.rankPointsDelta` (existing) |
| Proficiency level and points | PROFICIENCY (OCR badge) | Hero proficiency screen OCR (existing) plus the **career / hero list screen** for every hero at once. | `proficiency[]` (existing) |
| Replay ID | MATCH replay slot | **Replay-menu capture**: OCR of the replay code shown in the in-game Replays list for the newest game. | `match.replayId` (existing; also used to match the same game) |
| Per-ability damage, healing received, damage boost received | ANALYSIS, COACH'S READ server line | Only from an own-player screen that shows them (the in-game match detail page) or the opt-in external adapter. If neither has them, they stay `null`. They are never estimated. | `me.abilities`, `me.healingReceived`, `me.damageBoostReceived` (existing) |
| Other players' positions and lines | — | Not captured, by design. | — |

State 2026-12-23: collector 0.9.3 does the own row from the window's own pixels (each number read three ways, then over several frames; `confidenceDetail.frames`
says how many, so there is no `source.passes`), the confidence per number, the Tab death times (`events[]` death with `hint.src: "tab"`, plus `kl` rows)
and the replay ID (from the scoreboard of a match opened in CAREER > HISTORY: a second file for the same match that only adds `match.replayId`; it has
`confidence` 0 and `needs_review`, so it never replaces anything). MVP / SVP is sent since 0.9.3. Rank points come from rivalstracker on the app's side. The minimap is out: the game's HUD, as measured, has none.

Order to build (the biggest gain for the least screen reading): 1. lossless own-row fallback + multi-crop passes,
2. tab-screen death times, 3. award banner, 4. replay-menu code, 5. confidence hints, 6. periodic minimap positions.

## Versioning

A breaking change makes `match-ingest.v2`. v1 files keep working for at least one major version after that.
New optional fields can be added to v1 at any time; readers must ignore fields they don't know.

## `state\live.json` (collector 0.9.3)
The collector's own folder, not the inbox: `{"v": 1, "t": <unix seconds>, "playing": true | false}`. Written (temp file, then rename) when a
match starts or ends, and every 10 s while one runs. Timestream only reads it while Marvel Rivals is running; `playing: true` older than 45 s
counts as unknown. It never holds anything about the match or its players.

## `state\rank.json` and `state\baseline.json` (collector 0.9.3, 2026-12-24; read by Timestream 3.5.0's build.py)
Both hold the user's own numbers only: no names, no IDs of anyone.
- `rank.json`: `{"v":1,"readings":[{"t","matchId","result","level","name","points","delta","score","fits"}]}`, the last 60 ranked matches. `t` = the match's end in unix seconds. `level` 1 = Bronze III to 21 = Celestial I, 22 = Eternity,
  23 = One Above All. `points` = in the division, null when not on the screen. `delta` = won or lost. `score` = 3000 + 100 per division below + points, null when points are missing and from Eternity up; the same total as rivalstracker's.
  `fits` = it follows from the last total known; missing when there was none.
- `baseline.json`: written once by `collector.py --import-me <player ID>` (ID also from `TIMESTREAM_COLLECTOR_UID`); its last line of output is `{"ok", "fresh", "games", "seasons", "from", "heroes"}`. When the file is there, the import has been done.
  `games`: `{id, t (end), map, mode, result, hero, dur, k, d, a}` and, when known, `score` / `add` (the total after the match and the change; ranked points for Competitive, the Quick Play rating otherwise), `level`, `award`, `place`,
  `score_text`. Any of the first ten can be null. `seasons`: `{games, wins, level, peakLevel, score, peakScore, at}` per season number. `heroes`: totals per hero, `ranked` and `quick`.
  Timestream adds the games it lacks and replaces nothing. It leaves out `Other` modes and games without a hero, length or K/D/A, and reads the file only when `who` (first 12 hex digits of SHA-256 of `timestream:` + ID) fits the ID in Settings.
  Rank: the newest reading of rivalstracker, `baseline.json` and `rank.json` wins. A reading with `fits: false` is ignored.
