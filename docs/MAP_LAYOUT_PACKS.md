# map-layout.v1: 2D map packs for Timestream

COACH'S READ → **2D MAP REPLAY** draws a map with your own markers on it. Timestream finds the layout for a map like this,
first match wins:

1. `assets\maps\<map-slug>.json`: a **map-layout.v1 pack** (this format).
2. `assets\maps\<map-slug>.svg`: an SVG blueprint (`polyline`/`polygon`/`line` = lanes, `circle` = points).
   `.png`/`.jpg` with the same name is shown as a picture.
3. Timestream's own lanes and points (`map-markers.json`) plus yours (`data\my-markers.json`).
4. This PC's own layout picture (`data\maps2d`, downloaded by UPDATE; it never ships).
5. A **schematic** made from the map's mode (Domination: one central point; Convoy: a payload route with
   two checkpoints; Convergence: a capture point, then a route). It's labelled as a schematic, never as the real map.

`<map-slug>` is the map name in lower case, with every run of other characters replaced by `-`:
`Hall Of Djalia` → `hall-of-djalia`, `Birnin T'Challa` → `birnin-t-challa`.

`assets\maps` sits next to `Timestream.exe`. It's empty in the release; nothing in it is uploaded or sent anywhere.

A Domination map has a picture for each round, so it has one pack per round, under the round's own name (`celestial-codex.json`).
The 2D map replay shows the rounds as buttons; a marker pinned on one round stays on that round.

## The pack

```json
{
  "schema": "map-layout.v1",
  "map": "Test Harbor",
  "license": "original",
  "author": "you",
  "aspect": 0.6,
  "lanes": [
    { "kind": "main",  "points": [[0.10, 0.50], [0.50, 0.50], [0.90, 0.50]] },
    { "kind": "flank", "points": [[0.20, 0.20], [0.80, 0.20]] }
  ],
  "points": [
    { "kind": "objective", "x": 0.50, "y": 0.50 },
    { "kind": "spawn-blue", "x": 0.05, "y": 0.50, "label": "B" }
  ],
  "calibration": {
    "picture": [1, 1, 0, 0],
    "minimap": [0.1, 0.1, 0.9, 0.9]
  }
}
```

| Field | Required | Meaning |
|---|---|---|
| `schema` | yes | Always `"map-layout.v1"`. |
| `license` | yes | `original` (you drew it), `cc0`, `cc-by` or `cc-by-sa`. Anything else is refused: **no ripped game files or copied tracker maps.** |
| `map`, `author` | no | Display name; credit. |
| `aspect` | no | Height ÷ width, 0.2 to 3 (default 0.6). |
| `lanes[]` | lanes or points | `kind`: `main`, `flank`, `route` (payload), `spawn-blue`, `spawn-red`. `points`: two or more `[x, y]`. |
| `points[]` | lanes or points | `kind`: `objective`, `checkpoint`, `spawn-blue`, `spawn-red`, `health`, `choke`, `highground`. `label`: up to 2 characters. |
| `calibration.picture` | no | `[scaleX, scaleY, offsetX, offsetY]`: how a point on the layout picture (where `map-markers.json`, `my-markers.json` and older pins live) lands on this pack: `x' = x·scaleX + offsetX`. |
| `calibration.minimap` | no | `[x0, y0, x1, y1]`: where the in-game minimap crop sits on this pack, for positions a collector reads from the minimap. |

All coordinates are **normalized**: `x` from the left, `y` from the top, both 0 to 1. A file with a coordinate outside 0..1,
a bad license, or a schema other than `map-layout.v1` is skipped, and the map replay says why.

A pack whose `calibration.picture` is `[1, 1, 0, 0]` is drawn on this PC's own layout picture, when it has one.

## Making one from a replay

`tools/make-map-pack.py` draws the lanes from where people walked in your own imported replays: the busiest way from each spawn
to the point, and a second way if there is one. It needs the map's line-up (LINE UP under the replay viewer).

## How positions are placed

Every position carries the space it was taken in:

- **picture**: a pin you placed on the layout picture, or a collector `pos` with no `space`.
- **minimap**: a collector `pos` with `"space": "minimap"` (see `INGEST_CONTRACT.md`).
- the active pack, blueprint or schematic: a pin you placed while that layout was showing.

A position is drawn only when it maps onto the layout on screen: the same space, or the pack's `calibration`.
Anything else is counted ("N positions are in another map space") and never guessed. Only **your own** positions exist;
there's no field for teammates or enemies. Without any, the map says "Position tracks: Not captured locally".

## Keeping packs public-safe

- Draw lanes yourself over your own screenshots or from memory; don't trace or ship the game's files or another site's maps.
- `assets\maps` isn't in the release zip. If you share a pack, share the `.json` with its `license` set.
- Packs hold no player names, IDs or paths.
