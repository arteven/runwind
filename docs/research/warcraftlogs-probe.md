# Warcraft Logs v2 API: live probe

> **Raw responses removed.** The Warcraft Logs API responses this note quotes as fixtures were taken out of the branch history: they need an API key to fetch, so they are not published. Re-fetch them in the sandbox with `fixtures/warcraftlogs/queries/wcl.sh` and `$WCL_TOKEN`.

Task ticket [#15](https://github.com/arteven/runwind/issues/15), part of the map [#1](https://github.com/arteven/runwind/issues/1). Probed on 2026-12-08 against `https://www.warcraftlogs.com/api/v2/client` with the user's client-credentials token, as the sandbox's `$WCL_TOKEN`. It answers the open questions in [the research file](https://github.com/arteven/runwind/blob/research/warcraftlogs-api/docs/research/warcraftlogs-api.md#open-questions-settle-with-introspection-or-a-live-probe-once-a-client-exists).

The sample Runs come from [#6](https://github.com/arteven/runwind/issues/6):
- **A:** Den of Nalorakk +24, US. The Log is report `CX2H3BzaRfc6gykG`, fight 6. The healer is Pookiexo, actor 3.
- **B:** Den of Nalorakk +24, EU. The Log is report `Rq8vjW6TXLaMwYPA`, fight 1. The healer is Xhanon, actor 3.

Every number below was measured unless it is marked **[Inferred]**. Fixtures are in [`fixtures/warcraftlogs/`](fixtures/warcraftlogs/). The queries and the two shell helpers are in `fixtures/warcraftlogs/queries/`.

## Answers

### 1. Schema drift

The live schema is saved as `fixtures/warcraftlogs/schema-2026-12-08.graphql`. A structural diff against the go-wcl snapshot from 2026-07-19 found these changes:
- **New in `RateLimitData`:** `currentRequest` (JSON), `databaseLimitPerHour`, `databasePointsSpentThisHour`, `userHasRemainingPoints` and `userPointsResetIn`.
- **New in `ReportFight`:** `countReached`, `countRequired` (enemy forces) and `npcCountMap` (NPC id → forces).
- **Report components:** `label` and `selectors`, with a `surface` of `report` or `video`.
- **Removed:** the `ArchonViewModels` type.
- **New directive:** `@onlySpendUserPoints`.
- **Argument defaults** are now explicit, for example `recentReports(limit: Int = 10, page: Int = 1)`.
- `reportComponentData` and `systemReportComponentData` are root fields.
- Nothing that Runwind uses was removed or renamed.

**Point labels (question 13).** Introspection **does** return the `[Database Points]` and `[User-Eligible Points]` labels, in field descriptions.
- `[Database Points]`: `Character.recentReports`, `encounterRankings` and `zoneRankings`; `Report.rankings`; `ReportData.reports`; `Encounter.characterRankings`; `Server.guilds` and `Server.characters`.
- `[User-Eligible Points]`: `Report.events`, `fights`, `masterData`, `table`, `graph` and `playerDetails`, plus `CharacterData.character`.

### 2. Key start: what `fight.startTime` marks

- **`fight.startTime` equals the timestamp of a `dungeonstart` event**, and the API returns that event (`dataType: All`). It carries `encounterID` 12825, `level` 24 and `affixes`. This is WCL's form of the log line `CHALLENGE_MODE_START`.
- **`fight.endTime` equals the `dungeonend` event.** That event carries `kill`, `medal`, `rating` and `loggerTotalRating`, but **no `completionTime`** (`completion: 0`).
- **`keystoneTime` is in ms** and is the official timer, death penalties included. It equals Raider.IO's `clear_time_ms`.
- **Fight duration does not equal `keystoneTime`.** That explains run A's mismatch noted in #6:

| Run | duration (end − start) | keystoneTime | deaths | duration − (keystoneTime − 15 s × deaths) |
|---|---|---|---|---|
| A | 1 685 419 | 1 707 217 | 2 | **8 202 ms** |
| B | 1 646 501 | 1 638 103 | 0 | **8 398 ms** |

**[Inferred]** A death adds 15 s to the timer. Read that way, the in-game timer starts about **8.2–8.4 s after `dungeonstart`**: inside the 10 s barrier countdown, which `dungeonstart` precedes. From the log alone I can't tell whether `dungeonstart` marks the start of the countdown, or a point ~1.7 s into it. Either way, the Sync anchor on the Log side should be **`fight.startTime` (= `dungeonstart`)**, and the Footage side should mark the same moment. The ~8.3 s offset from the timer start is a constant to check against frames in the Sync anchor ticket.

**Boss Pulls** start and end exactly on `dungeonencounterstart` and `dungeonencounterend` events, which also come back from `All`.

### 3. Unlisted and missing reports

**Couldn't determine.**
- No unlisted report was available. All 25 reports in each roster member's `recentReports` were `public`, and unlisted codes can't be discovered.
- `allowUnlisted: true` or `false` makes no difference on a public report.
- A code that doesn't exist returns a GraphQL error, `"This report does not exist."`, with `report: null` and HTTP 200 (fixture `nonexistent-report.json`).
- I couldn't probe a private report. The docs say client credentials can't read one.
- **Test this when the user has an unlisted Log.**

### 4. Enemy casts: `begincast` and `viewOptions`

- `Casts` with `hostilityType: Enemies` **includes `begincast` by default**: 429 `begincast` and 578 `cast` over Run A. An interrupted cast leaves a `begincast` with no `cast`, and the `interrupt` event (in `All`) names it via `extraAbilityGameID`.
- I tried `viewOptions` for every bit from 1 to 1024 on pull 1. Only **64** changed the output: it adds **melee swings** (ability `1`), taking 86 casts to 503. The other bits returned identical output.
- Runwind should leave `viewOptions` unset.

### 5. DamageTaken: what `sourceID` means

- With `dataType: DamageTaken`, the **`sourceID` argument selects the victim**. `sourceID: 3` returned 23 hits, each with event `targetID` 3 and event `sourceID` set to the attacking enemy.
- `targetID: 3` returned nothing.
- Inside each event, `sourceID` and `targetID` keep their combat-log meaning (attacker and victim).
- Fixtures: `A-pull1-damagetaken-sourceID3.json` and `A-pull1-damagetaken-targetID3.json`.

### 6. Can pull ids scope a query?

**No.**
- `fightIDs` takes only report fight ids. On report B, `fightIDs: [5]` selected fight 5, a training dummy, not pull 5.
- Scope Pulls by `startTime`/`endTime` taken from `dungeonPulls`.
- Pull ids can skip numbers: run A has no pull 9.

### 7. Cost and volume of a full Run

These figures are for run A: 28 min of key time, 12 Pulls, Pookiexo as the Tracked player. All streams were scoped by `fightIDs: [6]` and the fight's time window.

| Stream | Query | Pages | Events | Bytes |
|---|---|---|---|---|
| Enemy casts | `Casts`, `Enemies` | 1 | 1 007 | 124 KB |
| Enemy buffs | `Buffs`, `Enemies` | 1 | 416 | 61 KB |
| Party damage taken | `DamageTaken` | 1 | 5 632 | 1.4 MB |
| Party debuffs | `Debuffs` | 1 | 1 565 | 196 KB |
| Deaths | `Deaths` | 1 | 2 | 0.4 KB |
| Healer casts | `Casts`, `sourceID: 3` | 1 | 1 702 | 174 KB (504 KB with `includeResources`) |
| Healer healing | `Healing`, `sourceID: 3` | 1 | 17 077 | 4.6 MB |
| Healer buffs | `Buffs`, `sourceID: 3` | 1 | 5 118 | 529 KB |
| Healer mana | `Resources`, `sourceID: 3` | 1 | 555 | 117 KB |
| Whole party healing | `Healing` | 4 | 32 365 | 7.9 MB |
| Everything | `All` | 36 | 352 343 | 57 MB |

- **Cost: about 1 point per events page, whatever its size.** For example, 7 pages cost 7 points. Header and fights cost 2.02. `events` spends **no** database points.
- A full healer-focused Run (header plus the first nine streams above) costs **about 11 points**, roughly 7 MB of raw JSON. That is about 300 Runs per hour on the application budget.
- A page can exceed `limit`: healer healing came back as a single page of 17 077 events. Always follow `nextPageTimestamp` until it is `null`.
- A `sourceID` filter **includes the player's pets and totems**. Pookiexo's healing contains Healing Stream Totem (actor 31) and Spirit Link Totem redistribution, which shows up as `damage` events from actor 50.
- `masterData.actors` lists **every actor in the whole report** (run A: 60+ players across several keys and the city). Use `fight.friendlyPlayers` to find the five.

### 8. Rate limits

- `limitPerHour` = **3600** application points.
- **New: `databaseLimitPerHour` = 250.** Database points are spent on the roster search, at **about 10–14 database points per character** with `recentReports`:
  - one character, `limit: 10`: 14 points;
  - five aliased characters, `limit: 25`: 51 points.
- So a five-player roster search costs **50–70 of the 250 hourly database points**: only 3–4 automatic Log searches per hour. Runwind must cache search results, and should prefer a pasted WCL link or a single-character search.
- `currentRequest` breaks each request into `application`, `database` and `user` points.
- Without a signed-in user, `[User-Eligible Points]` (shown as `user`) are charged to the application. With user sign-in they would come from the user's own pool first. That is the schema's description; I didn't measure it.

### 9. Event field shapes

The fixtures are the `A-pull1-stream-*.ndjson` files: every event of run A's pull 1 in each stream, unedited.
- **`heal`:** `amount` is the effective heal, and `overheal` is present only when it is non-zero. HoTs carry `tick: true`. `hitType` 2 means a crit. `buffs` is a dot-separated string of active aura ids.
- **`absorbed`:** `sourceID` is the shield's caster, `targetID` the protected player, `abilityGameID` the shield. `attackerID` and `extraAbilityGameID` give the hit that was absorbed.
- **`removebuff` with `absorb`:** remaining shield when a shield expires. It appears in the `Healing` stream.
- **`damage`:** `amount`, `unmitigatedAmount`, `mitigated`, `absorbed`, `overkill` and `isAoE`.
- **`death`:** `targetID` is the dead player. `killerID` and `killingAbilityGameID` give the killer and the killing blow.
- **`resourcechange`:** `resourceChange`, `resourceChangeType` (0 = mana), `maxResourceAmount` (Resto Shaman: 250 000) and `waste`.
- **`includeResources: true`** adds these fields to each cast: `classResources: [{amount, max, type}]`, `hitPoints`, `maxHitPoints`, `absorb`, position (`x`, `y`, `facing`, `mapID`), `itemLevel` and stats. Mana is `type: 0`. This is the cheapest way to get the healer's mana over time: casts with resources, 504 KB.
- **Other types in `All`:**
  - `begincast`, `interrupt` (`extraAbilityGameID` = interrupted spell), `dispel`, `aurabroken`;
  - `summon`, `resurrect`, `combatantinfo` (gear and talents at key start);
  - `dungeonencounterstart` and `dungeonencounterend`.

### 10. Archive

**Couldn't determine.**
- `recentReports` allows only pages 1–5, so I couldn't reach old reports through it. Both samples report `archiveStatus.isArchived: false`.
- The schema says archived reports keep their header but not their events, tables or graphs. Those need a subscriber signed in, and `isAccessible` is always `false` with client credentials.
- Runwind caches finished reports forever, so archiving only matters for Logs opened long after the key.

### 11. Token lifetime

**Couldn't determine in the sandbox.** The proxy exchanges and holds the token, so `expires_in` never reaches the sandbox; the sbx secret refreshes every 12 h. Runwind should re-fetch the token on a 401, not trust a fixed lifetime.

### 12. Run → Log search

- **`recentReports` lists every report a character appears in, not just their own uploads.** Pookiexo uploaded nothing, yet both uploads of run A (`CX2H…`, owned by Shadarek, and `m4Hy…`, owned by Charrend) appear in **all five** roster members' lists. So one character is enough.
- Five aliased `character(...)` lookups work in a single request.
- `page` is capped at **1–5**.
- A report can hold several keys, abandoned ones included. Report B has an abandoned +25 Temple of Sethraliss (fight 3, 290 s) and a zero-length "Nalorakk" fight 2 straight after the key. **Pick the fight by `difficulty == 10`, dungeon, `keystoneLevel` and `keystoneTime`.**
- `keystoneTime` matched Raider.IO's `clear_time_ms` exactly on A and B (see #6).
- `encounterRankings` and `bracketData` were **not probed**, to save database points. Matching through `recentReports` plus `keystoneTime` already works.

## Facts for later tickets

- **Sync:** the Log-side anchor is `fight.startTime`, which equals `dungeonstart`. The in-game timer starts ~8.3 s later **[Inferred]**: check against Footage frames.
- **Pulls:** slice by time. Boss Pulls have `encounterID != 0` and match the `dungeonencounterstart` and `dungeonencounterend` events. Enemy forces are `countReached`/`countRequired` plus `npcCountMap`.
- **Enemy abilities:** one `Casts`/`Enemies` page per Run, `begincast` included, melee excluded.
- **Tracked player:** `sourceID` includes pets and totems. For damage taken, `sourceID` is the victim. Healing is the heaviest stream (4.6 MB for one healer).
- **Cache:** ~7 MB of raw JSON per Run for the healer-focused set. Database points (250/h) are the scarce budget, not application points.
