# Timestream ingest contract: `match-ingest.v1.json`

Status: **draft for v1.7** (2026-12-18). Only the inbox folder watcher has a stub in the app (`src/Ingest17.cs`,
off by default). The local endpoint is documented here and not built.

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
- No lookups of other players. A file may list the whole lobby, but Timestream **stores only your own row**. Other
  players' rows are shown for that match and then dropped, the same rule as the SCOREBOARD tab.

## Sources, in order of trust

| Source | Default | What it is |
|---|---|---|
| `LocalCaptureSource` | **on** | READ MY SCREEN / AUTO: the end-of-match scoreboard read from screen pixels, which you confirm or edit before saving. |
| Manual entry | **on** | You type or fix the numbers yourself (QUICK MARKS, notes, the scoreboard editor). |
| `ExternalIngestSource` (inbox folder) | **off** | Files dropped into `%AppData%\Timestream\inbox\` by a tool you run. Turned on in Settings > MATCH (v1.7). |
| Local endpoint `127.0.0.1` | **off, not built** | The same JSON sent with an HTTP POST to the user's own PC only. See below. |

When two sources describe the same match (same `matchId`, or same end time ±120 s with the same hero), the one higher
in this table wins field by field: a field that source left `null` is filled from the next one down.

## The file

- **Name:** anything ending in `.json`, for example `2026-12-18T21-14-03Z-match.json`. Timestream ignores other
  extensions and anything starting with `.` or `~` (a file still being written).
- **Encoding:** UTF-8, with or without a BOM. At most 512 KB.
- **Write it atomically:** write `name.json.tmp`, then rename it to `name.json`. The watcher only reacts to `.json`.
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
  "events": [ ... ]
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
| `match` | object | yes | See below. |
| `me` | object | yes | Your own stat line. The only player data Timestream keeps. |
| `lobby` | array | no | Up to 12 rows, shown for this match only and never stored. |
| `events` | array | no | Timeline events. Optional; see below. |

### `match`

| Field | Type | Required | Notes |
|---|---|---|---|
| `matchId` | string \| null | no | The game's match ID when known (e.g. from the end-of-match screen). Joins the file to a saved game. |
| `replayId` | string \| null | no | The replay code shown in-game. Digits only. |
| `endedAt` | string | yes | ISO 8601 with offset, e.g. `2026-12-18T21:14:03-05:00`. **When the match ended** (Timestream's own `t` means the same). |
| `durationSec` | number \| null | no | Match length in seconds. |
| `mode` | string | yes | `Quick Play`, `Competitive`, `18v18` or `Other`. Only the first two count for streaks, Tilt Guard and sessions. `18v18` goes to the 18v18 (Lord grind) log only. |
| `modeName` | string \| null | no | 2.0.1. The mode as the game names it, up to 40 characters. `Other` with a `modeName` matching `18v18` / `18 vs 18` is treated exactly like `mode: "18v18"`. |
| `map` | string \| null | no | Map name as the game shows it. |
| `result` | string | yes | `win`, `loss` or `draw`. |
| `score` | string \| null | no | e.g. `"2-1"`. |

### `me`

Every number is a whole-match total unless the name says otherwise. **Any field may be `null`**: `null` means "this
source doesn't know", and the app shows `—`. Never send `0` for unknown.

| Field | Type | Notes |
|---|---|---|
| `heroIds` | string[] | Required, at least one. 4-digit hero IDs, first = most played (e.g. `["1036"]`). |
| `role` | string \| null | `Vanguard`, `Duelist` or `Strategist`. |
| `kills`, `deaths`, `assists`, `finalHits` | int \| null | |
| `damageDealt` | int \| null | |
| `damageTaken` | int \| null | |
| `damageBlocked` | int \| null | |
| `healingGiven` | int \| null | |
| `healingReceived` | int \| null | **Server-only.** No screen or page Timestream may read shows it. Send `null` unless your tool gets it from an allowed source; the app shows `—` either way. |
| `damageBoostReceived` | int \| null | **Server-only**, same as above. |
| `accuracy` | number \| null | 0–100. |
| `abilities` | array \| null | **Server-only.** `[{ "name": string, "uses": int\|null, "damage": int\|null, "healing": int\|null }]`. Kept, but MATCH BREAKDOWN leaves the ability table out until a source fills it. |
| `rankPointsDelta` | int \| null | Competitive only. |

### `lobby[]` (optional, never stored)

`{ "team": 0|1, "isMe": bool, "name": string|null, "heroIds": string[], "kills", "deaths", "assists", "damageDealt", "healingGiven", "damageBlocked" }`,
each number `int|null`. Used only to draw that match's bars (EVERYONE IN THIS MATCH) while it's open.
`uid` fields are refused: a file containing any other player's UID is rejected.

### `events[]` (optional)

Each event: `{ "at": number, "type": string, "data": object|null }`, where `at` is seconds from match start.

| `type` | `data` |
|---|---|
| `kill` | `{ "victimHeroId": string\|null, "byMe": true }` |
| `death` | `{ "killerHeroId": string\|null, "cause": string\|null }`: `cause` is one of the death tags (`picked first`, `staggered`, `traded`, `enemy ult`, `out of position`, `caught alone`, `no escape`) |
| `assist` | `null` |
| `ult` | `{ "state": "ready" \| "used" }` |
| `round` | `{ "n": int, "result": "win"\|"loss"\|null }` |
| `objective` | `{ "text": string }` |
| `note` | `{ "text": string }` (max 160 characters, like a ⏱ note) |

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

## Enum values (2.0.1; the exact strings, case-sensitive)

- `source.kind`: `screen-capture`, `ocr`, `manual`, `replay-review`, `external_adapter`, `other`
  (collector mapping: `manual_import` -> `manual`, `local_cv` -> `ocr`, the REST adapter -> `external_adapter`)
- `match.mode`: `Quick Play`, `Competitive`, `18v18`, `Other` (send `18v18` directly; `Other` + `modeName: "18 vs 18"` also works)
- `match.result`: `win`, `loss`, `draw`

## OCR / screen-capture provenance (2.0.1)

For a tool that reads **your own** end-of-match or proficiency screen with Windows OCR (or Timestream's own READ MY SCREEN):

- Set `source.kind` to `ocr` (a picture you only cropped or tagged by hand stays `screen-capture`).
- `source.confidence` (0–1) and `source.needs_review` are optional; low confidence never rejects a file.
- Own player only: `me` is your row. Other rows of the scoreboard go in `lobby[]` (never stored) or nowhere, and never with
  a `uid`. A `uid` in `me` must be the player ID in this PC's config.json.
- Server-only fields (`healingReceived`, `damageBoostReceived`, `abilities`) are `null`: no screen shows them.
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

## The opt-in local endpoint (documented, not built)

- **Off by default.** Turned on only in Settings > MATCH, and only for this session unless "keep on" is ticked.
- Listens on `127.0.0.1` only (never `0.0.0.0`), port 47615 by default.
- `POST /ingest/v1` with the JSON above as the body (`Content-Type: application/json`), plus the header
  `X-Timestream-Key: <key>`. The key is made on first use and kept in `data\bridge.key` (already on the never-publish list).
- Replies `202` (accepted, same rules as the inbox), `400` with the reason, `401` (wrong key), `413` (too big).
- No CORS headers, so web pages can't call it.
- Everything it accepts goes through the same code path as an inbox file.

## Versioning

A breaking change makes `match-ingest.v2`. v1 files keep working for at least one major version after that.
New optional fields can be added to v1 at any time; readers must ignore fields they don't know.
