# Public hero rates: `data/meta-snapshot.v1.json`

Written by build.py on every data build (`snapshot`), checked first (`snapshot_bad`), swapped in whole. It holds public totals per hero. It never holds
anything about a person, and never a key: a file with a field named like uid, player, nick, account or key is refused.
Your own trios, picks, bans and MMR estimate stay in your match files and are worked out in the app.

## Where the numbers come from
| Source | What | Refreshed |
|---|---|---|
| `rivalstracker` (rivalstracker.com/heroes, public page) | win, pick, ban rate and games per hero, 14 rank groups, this season | every 12 hours (full refresh) |
| `netease-hot-list` (marvelrivals.com/heroes_data, official) | win and pick rate, ban rate in Competitive, PC and console, 7 rank groups | looked at every 12 hours; NetEase changes it now and then |

This is the same on every build: no key and no collector needed. It needs web updates on (Settings > Web); a new install asks. Offline or when a page
fails, the last good copy stays, with its own date.

## The file
- `schema` (`meta-snapshot.v1`), `createdAt` (UTC), `writer`.
- `sources[]`: `id`, `kind` (`official-page`, `public-page`, `keyed-api`), `url`, `needsKey`, `fetchedAt`, `status` (`fresh`, `cached`, `failed`, `off`).
- `tables[]`: `source`, `season`, `gameVersion`, `period {start, end}`, `platform` (`pc`, `console`, `all`, `unknown`), `mode` (`competitive`, `quick`), `rank`,
  `pickBasis` (`share-of-role`, `share-of-team`, `share-of-matches`), `mirrors` (`included`, `excluded`, `unknown`), `totalMatches`, `heroes[]`.
- `heroes[]`: `heroId` (4 digits), `role`, `winRate`, `pickRate`, `banRate`, `games`, `avgDamage`, `avgHealing`. Deadpool has a row per role.
- `patches[]`: `date`, `kind`, `title`, `url`. Today: the last four season starts.

Unknown is `null`, never 0. Tables with a different `pickBasis` are never combined: NetEase's pick rates add up to 100% within a role, rivalstracker's to 600% per team.
Numbers from before the running season are labeled in the app ("Season 11, before Season 11.5").

## The tier list
Not stored: `tier_list` in build.py works it out from rivalstracker's Celestial and above.
1. Win rate, pulled toward 50%: `50 + (win - 50) * games / (games + 200)`.
2. Win rate, square root of the pick rate (within the role) and square root of the ban rate, each as its distance from the average hero in standard deviations.
3. Score = 0.50 win + 0.25 pick + 0.25 ban.
4. Under 300 games: not listed. Under 1% picked and under 5% banned: last.
5. BIS = the best hero of each role. The rest in order: S 10, A 10, B 14, C 8, D 6, F 4, WIS 3 (of 58).
Under 40 listed heroes (a season's first days): the last good list stays, with its date.

## The official 48 hours
NetEase puts out a new set about every two weeks. From 13 days after the last one, every hourly refresh looks for it (one small request). `official` in data.json holds
`release` (the script file's own date), `until` (48 hours later) and `tiers` (the same formula on NetEase's PC, Celestial and above). In between, the app shows those
rates and tiers, with a note; then rivalstracker's come back by themselves (src/Hot303.cs). NetEase gives no game counts, so nothing is pulled to 50% or left out, and
"hardly picked" is 0.5% of the role. Daily rates, "What changed" and this file's tables are never switched.
