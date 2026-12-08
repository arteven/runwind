# Warcraft Logs v2 API: data for a Mythic+ Run

Research for [#4](https://github.com/arteven/runwind/issues/4). Researched 2026-12-08, with no API credentials, so nothing here comes from a live query.

## How to read this

Every claim is tagged with where it comes from. Before building on a claim, check how strong its source is.

| Tag | Source | Trust |
|---|---|---|
| **[Docs]** | **Primary.** The official page `https://www.warcraftlogs.com/api/docs`, as the user saw it on 2026-12-08 (screenshot relayed by the coordinator). It covers OAuth URIs, the client management page, the three flows with their parameters, the `/api/v2/client` and `/api/v2/user` endpoints, GraphQL, and fetching the schema by introspection. **That page says nothing about rate limits.** | Highest. |
| **[Docs-copy]** | A verbatim copy of an API docs page vendored in [yay5a/wclogs.recap `docs/v2-api-docs/wcl-api-v2-oauth-docs.md`](https://github.com/yay5a/wclogs.recap/blob/6ec4f900b4e62cbc58ffeb38e131220683be7b98/docs/v2-api-docs/wcl-api-v2-oauth-docs.md). It matches [Docs] on OAuth, and it also has a "Quota Management" section (caching, hourly resets, `rateLimitData`) that the current page lacks. It is probably an older or Classic version of the page (it says "Warcraft Logs Classic"). | Medium-high. |
| **[SDK]** | **Primary.** [RPGLogs/RPGLogsApiSdk](https://github.com/RPGLogs/RPGLogsApiSdk/tree/c55b13b2a327cb67add08ccb53a27873bdbab522), the official TypeScript SDK from the company behind WCL (last commit 2026-07-21). Its `src/queries/*.graphql` are first-party example queries. `src/queries/__snapshots__/*.snap` hold **real API responses** recorded by its tests. | High. |
| **[Schema]** | The WCL v2 GraphQL schema, with WCL's own field descriptions, vendored in [math280h/go-wcl `schema/schema.graphql`](https://github.com/math280h/go-wcl/blob/5b07433ed049452b71fbdcf96ea2fe508b3cc90f/schema/schema.graphql). The repo describes it as generated "from the live schema"; that file was **last changed 2026-07-19**, the freshest vendored WoW copy I found. It is the same content as the graphdoc site `https://www.warcraftlogs.com/v2-api-docs/warcraft/`. [ToppleTheNun/warcraftwogs `app/wcl/gql/schema.graphql`](https://github.com/ToppleTheNun/warcraftwogs/blob/main/app/wcl/gql/schema.graphql) was also checked: the repo was pushed 2026-12-07, but **that schema file was last committed 2023-09-04**, so it is older. | High, but a snapshot. |
| **[Schema-FF]** | The FF Logs schema (same platform, same company), from [fflogs-log-comparison `schema.graphql`](https://github.com/Mathias-Bergmann-Guimaraes/fflogs-log-comparison/blob/f4310e4cbf397b3d4c12cbd5854db97d1e21cbe8/fflogs-compare/schema.graphql). Used only for rate-limit fields that are newer than the go-wcl snapshot. | Medium. Confirm on the WoW schema. |
| **[Components]** | `RpgLogs.d.ts`, the TypeScript definitions for WCL Report Components (scripts that run inside WCL), from [Krealle/WCL-TS-Components](https://github.com/Krealle/WCL-TS-Components/blob/ee1ab79bc01d68a44532a1e0a80fe714d0174316/definitions/RpgLogs.d.ts) (2023). It is WCL's in-site event model, not the GraphQL API, but it shows which event types and fields WCL derives. | Medium. |
| **[OSS]** | Queries in well-used open-source WCL v2 consumers: [threechest](https://github.com/acornellier/threechest) (an M+ route tool on the client endpoint), [WoWAnalyzer](https://github.com/WoWAnalyzer/WoWAnalyzer), and [Details!](https://github.com/Tercioo/Details-Damage-Meter) (an in-game addon, cited for M+ timer behaviour). | Medium-high. This is how WCL is used in practice. |
| **[Measured]** | Measurements other projects made against the live API, mainly [TheDastard/KhadBot `docs/wcl/`](https://github.com/TheDastard/KhadBot/tree/c6171cff33865ff0e5e61c355485da1be591fd82/docs/wcl) (raid logs, updated 2026-12-02) and one probe file in [necropsy](https://github.com/David-c0degeek/necropsy/blob/2b7e7f16a84fc40b1366b56f7d942f4a79f5fcf5/tasks/naxx-completion/research/capture-scaling-20261104/probes.json). | Medium. Real numbers, but from raid logs, not M+. |
| **[Inferred]** | My own reasoning or estimate. | Low. Verify it. |

The authoritative check is GraphQL introspection against `https://www.warcraftlogs.com/api/v2/client`, once there is a client. Both that endpoint and `/oauth/token` answer from the sandbox: an unauthenticated token request returns `400 invalid_request ... Check the client_id parameter`, not a block page. So a live probe is possible as soon as credentials exist. The questions it should settle are listed under "Open questions".

## TL;DR for Runwind

- **Auth.** Use client credentials with the user's own client ID and secret, against `/api/v2/client`. That reads **public** reports only. **Private** reports need the user to sign in (authorization code or PKCE) and go through `/api/v2/user`. **[Docs]**
- **Finding the report for a Run.** Raider.IO gives no WCL link. Two routes:
  - Most reliable: the user pastes the WCL report link.
  - Automatic: `character(...).recentReports` for the roster, in one aliased request; then match a fight by dungeon, key level, roster and completion time; about 5-15 points per Run, once.
  - Section 2a. **[Schema] [Inferred]**
- **Finding the Run in a report.** It is one `ReportFight` with `difficulty == 10` and `keystoneLevel != null`. The whole key is a single fight, and its `dungeonPulls` are the **Pulls**. **[Schema] [OSS]**
- **Times.** `Report.startTime` is a Unix timestamp in ms. Fight, pull and event times are **ms relative to report start**. To get absolute time, add `report.startTime`. **[Schema]**
- **Key start for Sync.** The fight's `startTime` is the candidate anchor. WCL also derives `dungeonstart` and `dungeonend` events (keystone level, affixes, completion time). In WoW, the visible key timer starts about **10 s after** `CHALLENGE_MODE_START` (the countdown). Which of those moments `fight.startTime` marks has to be checked on a real log. **[Schema] [Components] [OSS] [Inferred]**
- **Enemy abilities.** `events(dataType: Casts, hostilityType: Enemies, fightIDs: [run])`. **[Schema] [OSS]**
- **Tracked player.** `events(dataType: Casts | Healing | DamageTaken | Deaths | Buffs | Debuffs | Resources, sourceID/targetID, includeResources)`, paged with `nextPageTimestamp`, up to 10,000 events per page. **[Schema]**
- **Cost.** Measured at about 1 point per events page, plus about 1 per request. **[Measured]** An estimated full healer-focused Run is a few dozen points. **[Inferred]** API keys created on or after 2026-09-29 reportedly start on a new, smaller budget of 1,000 points per hour. **[Measured]** Finished reports never change, so Runwind should cache everything for good. **[Docs-copy]**

## 1. Authentication

**[Docs]** (official page, seen 2026-12-08):

- **OAuth URIs.** The API uses OAuth 2.0. `authorize_uri`: `https://www.warcraftlogs.com/oauth/authorize`. `token_uri`: `https://www.warcraftlogs.com/oauth/token`.
- **Creating a client.** Log in, open the client management page, click **Create Client**, then give it a name and redirect URIs (comma-separated).
- **(1) Client credentials, for the public API** at `https://www.warcraftlogs.com/api/v2/client`. The page says "only public information is accessible, i.e., no private reports may be accessed".
  ```sh
  curl -u {client_id}:{client_secret} -d grant_type=client_credentials https://www.warcraftlogs.com/oauth/token
  curl --header "Authorization: Bearer <access_token>" https://www.warcraftlogs.com/api/v2/client
  ```
- **(2) Authorization code, for the private API** at `https://www.warcraftlogs.com/api/v2/user` (the user's private reports).
  - Authorize request parameters: `client_id`, `state`, `redirect_uri`, `response_type=code`.
  - Token POST: HTTP basic auth with the client ID and secret, plus `redirect_uri`, `grant_type=authorization_code` and `code`.
- **(3) PKCE, also for `/api/v2/user`**, for apps that cannot keep a client secret secure.
  - Authorize request parameters: `code_challenge` (base64url SHA-256 of the verifier, no `=` padding), `code_challenge_method=S256`, `state`, `redirect_uri`, `response_type=code`.
  - Token POST: `client_id`, `code_verifier` (43-128 characters, per RFC 7636), `redirect_uri`, `grant_type=authorization_code`, `code`.
- **GraphQL.** The API is GraphQL. The page suggests a GraphQL client (Insomnia) and fetching the schema by introspection, and links a browser view of the schema (the graphdoc site).
- **Rate limits.** The page does not cover them (see section 8 for other sources).
- **[Docs-copy]** also says commercial applications need prior approval.

**Desktop-app implications** **[Inferred]**:
- Client credentials covers **public** reports, using the client ID and secret the user puts in local config. No browser, no redirect.
- **Private** reports need a user sign-in. For a desktop app that is PKCE, or an authorization-code flow, with a **loopback redirect URI** such as `http://localhost:<port>/callback` registered on the client. Runwind opens the system browser, listens on the loopback port, and exchanges the code.
- Keep the refresh token, which KhadBot reports the token response includes **[Measured]**.
- See the PKCE caveat below: WCL may still require the secret at the exchange.

**Visibility.** `Report.visibility` is one of `public`, `private` or `unlisted`. **[Schema]**

**Unlisted reports and the client API.** Not settled by any source I could reach.
- The docs only separate "public" from "private". **[Docs]**
- The schema has `reportData.report(code, allowUnlisted: Boolean)`, described as: "Whether to allow viewing of unlisted logs. If you have a multi-user application where you cache codes, set this to true to avoid accidentally giving away unlisted codes to unauthorized users." **[Schema]**
- No open-source consumer I found passes `allowUnlisted` (GitHub code search returned no WCL hits), and web searches found nothing.
- **Best reading** **[Inferred]**: an unlisted report is the site's "anyone with the link" setting, so a client-credentials token that knows the code can probably read it, possibly only with `allowUnlisted: true`.
- How to settle it: one live call per variant (with and without `allowUnlisted`) on a known unlisted code (Open questions #3).
- Since Runwind is single-user and the user pastes or picks the code, passing `allowUnlisted: true` costs nothing. Note that unlisted reports **won't be found by search** (`recentReports`, `reports(...)`, rankings), so automatic Run → report matching (section 2a) would miss them. **[Inferred]**

**Archived reports.** `Report.archiveStatus { isArchived isAccessible archiveDate }`: "Events, tables, and graphs for archived reports are inaccessible unless the retrieving user has a subscription including archive access." `isAccessible` is "always false if not using user authentication". **[Schema]** WCL's subscriber-benefits pages say logs older than **2 years** are archived, and that Gold or higher subscribers can view them. This comes from search snippets of [archon.gg subscriber benefits](https://www.archon.gg/wow/articles/help/subscriber-benefits) and [articles.warcraftlogs.com](https://articles.warcraftlogs.com/help/subscriber-benefits); the pages themselves were blocked, and an older post said 1 year. **[Secondary]** In practice: the events of a Run older than about 2 years cannot be fetched with client credentials. Runwind should cache everything it fetches.

**PKCE caveat.** KhadBot reports that WCL treats a client as confidential and **refuses the PKCE code exchange without the client secret** (HTTP 400 `invalid_request`), and that the token response includes a refresh token. **[Measured]** This contradicts the docs' "no secret" framing. It only matters if Runwind adds user sign-in; with a client secret already in local config, a plain authorization-code flow with a loopback redirect works either way. **[Inferred]**

**Recommendation for the MVP** **[Inferred]**: client credentials with the user's own client, which matches the map's "user supplies own WCL API client in local config". This handles public reports, which is how most M+ logs are uploaded. Show a clear message when `report` comes back null or with an error (private or missing), and when `archiveStatus.isAccessible` is false. User sign-in for private logs can come later, behind the same seam, because only the endpoint and token source change.

## 2. Locating the Run in a report

A report covers a whole logging session. An entire M+ key is one `ReportFight`; its pulls are listed inside it. "Fights can be encounters or trash. An entire dungeon is considered one Fight as well, but you can access individual dungeon pulls within the Fight if needed." **[Components]** (`RpgLogs.d.ts` lines 187-190)

`ReportFight` fields that matter for a Run **[Schema]** (go-wcl schema lines 3296-3466):

| Field | Meaning (WCL's description) |
|---|---|
| `id` | Fight ID. Pass it as `fightIDs` to scope events, tables and graphs. |
| `startTime`, `endTime` | "timestamp with millisecond precision that is relative to the start of the report" |
| `encounterID` | The dungeon's WCL encounter ID. The M+ fight has a non-zero ID; threechest maps it to a dungeon (`wclEncounterId`). |
| `difficulty` | WoWAnalyzer's `DIFFICULTIES.MYTHIC_PLUS_DUNGEON = 10` **[OSS]** ([`src/game/DIFFICULTIES.ts`](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99ced09368d356003a7f744248e76aafe2a/src/game/DIFFICULTIES.ts)) |
| `keystoneLevel`, `keystoneAffixes`, `keystoneBonus` (1-3 upgrade levels), `keystoneTime` ("completion time ... the official time used on Blizzard leaderboards"), `rating` | M+ metadata |
| `kill` | Whether the key was timed or completed (failed runs are `false`). |
| `friendlyPlayers`, `friendlySpecs` | Player actor IDs for the fight, matched index for index. KhadBot found `friendlyPlayers` accurate per fight, unlike `masterData.actors`, which lists everyone in the report. **[Measured]** |
| `dungeonPulls` | The **Pulls** (section 4). |
| `inProgress` | Live log still uploading. Do not cache it permanently while this is true. **[Docs-copy]** |
| `talentImportCode(actorID)` | Talent string for a player. |

Report-level fields: `startTime` and `endTime` are UNIX timestamps of the first and last event; `code`, `title`, `visibility`, `zone`, `revision`, `archiveStatus`; `masterData { actors abilities }`. **[Schema]**

## 2a. Finding the WCL report for a Raider.IO Run

The Raider.IO research found that a Raider.IO Run carries **no WCL report code or fight ID**. What it does give: the roster (name, realm, region, spec), the dungeon, the key level, the absolute UTC completion time, and often absolute boss-pull times. WCL has **no "search fights by character + time" query**, so matching takes two steps: first find candidate reports, then match a fight inside them.

### Search entry points in the schema

All from **[Schema]**:

| Entry point | What it gives | Notes |
|---|---|---|
| `characterData.character(name, serverSlug, serverRegion) { recentReports(limit ≤ 100, page) { data { code startTime endTime zone { id } visibility } } }` | "Recent reports for the character": reports this character appears in, newest first. | The best fit. Can be done for all 5 roster members in one request with aliases. Whether it includes reports where the character merely appears, rather than ones they uploaded, is **unconfirmed** but implied by "for the character". Probably public only on the client endpoint. **[Inferred]** |
| `characterData.character(...) { encounterRankings(encounterID: <WCL dungeon encounter ID>, ...) }` (JSON) | Ranked parses, each with `report { code fightID startTime }`, `startTime`, `duration`, `bracketData` (key level for M+), `spec`. The shape is confirmed by a real raid response in the official SDK snapshot (`getCharacterEncounterRankings.test.ts.snap`). **[SDK]** | A **direct** link to report + fight. But it only covers *ranked* runs: public, processed, and probably not every run (depleted keys, bracket and partition rules). These are rankings fields, so they spend **database points** under the new scheme (250/h). **[Measured: KhadBot]** "Not considered frozen". |
| `reportData.reports(userID \| guildID \| guildTagID \| guildName+guildServerSlug+guildServerRegion, zoneID, gameZoneID, startTime, endTime, limit ≤ 100, page)` | Reports by uploader (user) or guild, in a time window (Unix ms). | **Cannot filter by character.** Useful if Runwind knows the user's own WCL user ID (from `userData.currentUser` after sign-in, or from config) or the guild. Rankings-style filtering is a `[Database Points]` example in KhadBot's notes. **[Measured]** |
| `reportData.report(code) { fights { ... } }` | The fight list for one candidate (section 2). | About 2 points per report for metadata. **[Measured]** |

### Recommended strategy, most reliable first

All of this is **[Inferred]**; it needs a live test.

1. **The user pastes a WCL report link** (`…/reports/<code>#fight=<id>` or `?fight=`). This is the only fully reliable route: no search, it works for unlisted reports, and with sign-in for private ones. Runwind then fetches the header and checks the fight against the Run (same dungeon, key level, end time). Keep this as the fallback even after automatic matching exists.
2. **Automatic: roster `recentReports`, then fight match.**
   1. In **one request**, alias `character(...)` for all 5 roster members (healer first) with `recentReports(limit: 10–25)`.
   2. Keep reports whose `[startTime, endTime]` (Unix ms) covers the Run's UTC completion time, give or take a tolerance.
   3. Fetch `fights` for each candidate (about 2 points each). Pick the fight that matches on all of:
      - `difficulty == 10`;
      - `keystoneLevel` equals the Run's key level;
      - `encounterID` is the Run's dungeon (map Raider.IO dungeon → WCL encounter ID once; `worldData.zone(...).encounters` lists them);
      - `report.startTime + fight.endTime` is within a few minutes of the completion time;
      - the actor names in `friendlyPlayers` / `masterData.actors(type: "Player")` match the Raider.IO roster.
   4. If Raider.IO gave boss-pull times, they make a strong extra check: compare with the `dungeonPulls` where `encounterID != 0`.
3. **Fallback: `encounterRankings`.** For each roster member, look up the dungeon's encounter, filter `ranks[]` by `bracketData == keyLevel` and `startTime` near the Run, and read `report.code` and `report.fightID` directly. This is cheap in requests but spends database points, and it only finds ranked runs.

### Reliability and multiple loggers

- **Several players often log the same key.** Each upload is a separate report with its own code and fight ID. Any of them is fine for a Replay because the combat log content is near-identical; the differences are logging range, missing events and wall-clock offset.
- **Which one to prefer:**
  1. The user's own upload, which they know and can make private.
  2. Otherwise one where the Tracked healer is in `friendlyPlayers`.
  3. Otherwise the one with `fight.startTime` closest to `CHALLENGE_MODE_START` (complete coverage).
  4. Otherwise any public one.
- Store the chosen `(code, fightID)` with the Run in the local library, so the search runs only once.
- **The time tolerance must be generous**, so absolute time can't be the only key. Combat-log lines carry the logging PC's local wall-clock time; an older-format example, `1/24 16:47:38.068 CHALLENGE_MODE_START,...` ([wowmate](https://github.com/jonny-rimek/wowmate/blob/master/services/upload/convert/normalize/challenge_mode_start.go)), has no year and no time zone. `Report.startTime` therefore depends on that clock and on how the uploader resolved the time zone. Expect possible drift, or whole-hour offsets. **[Inferred]** Use dungeon + key level + roster as the primary keys, and time only as a tiebreaker.
- **Things that hide a Run from search:**
  - private or unlisted reports;
  - archived reports (older than about 2 years), where `isAccessible` is false on the client endpoint;
  - characters that renamed or transferred (`canonicalID` helps);
  - hidden rankings (`Character.hidden`);
  - a roster where nobody logged.
  When nothing is found, Runwind should say which of these is likely and offer the paste-a-link fallback.

### Cost estimate

**[Inferred]**, based on KhadBot's measured costs per request and per page.
- One aliased `recentReports` request for 5 characters: a few points. Its exact cost is **unmeasured**, and whether character fields are `[User-Eligible]` or database points is unconfirmed.
- 1-3 candidate reports × about 2 points for `fights` metadata.
- So automatic matching costs roughly **5-15 points per Run**, once; then it is cached.
- `encounterRankings` costs an unmeasured amount of **database** points per character.

### Query: report header and Run fight

```graphql
query RunHeader($code: String!) {
  reportData {
    report(code: $code) {
      code title visibility startTime endTime revision
      archiveStatus { isArchived isAccessible }
      zone { id name }
      fights {                       # optionally fights(fightIDs: [N]) or fights(killType: Encounters)
        id name encounterID difficulty kill inProgress
        startTime endTime
        keystoneLevel keystoneAffixes keystoneBonus keystoneTime rating
        friendlyPlayers friendlySpecs
        dungeonPulls {
          id name encounterID kill startTime endTime
          enemyNPCs { id gameID minimumInstanceID maximumInstanceID }
        }
      }
      masterData {
        actors(type: "Player") { id name server subType icon }
        abilities { gameID name icon type }
      }
    }
  }
  rateLimitData { limitPerHour pointsSpentThisHour pointsResetIn }
}
```

The official SDK's [`getReportFights.graphql`](https://github.com/RPGLogs/RPGLogsApiSdk/blob/c55b13b2a327cb67add08ccb53a27873bdbab522/src/queries/getReportFights.graphql) requests the same M+ fields: `keystoneAffixes keystoneBonus keystoneLevel keystoneTime rating`, and `dungeonPulls { id encounterID name startTime endTime kill enemyNPCs {…} maps { id } x y }` behind an `@include(if: $includeDungeonPulls)` flag. Its companion [`getReportEvents.graphql`](https://github.com/RPGLogs/RPGLogsApiSdk/blob/c55b13b2a327cb67add08ccb53a27873bdbab522/src/queries/getReportEvents.graphql) exposes every `events` argument. **[SDK]** The SDK's recorded fights snapshot is a raid report, so it has no M+ values.

threechest runs nearly the same `fights { ... dungeonPulls { ... enemyNPCs {...} } }` query on `/api/v2/client` and picks the M+ fight as the last fight with a non-zero `encounterID` ([`server/wcl.ts` `getFight`](https://github.com/acornellier/threechest/blob/d84dee5b4ed7b8a1291fb83eb8274da10b12f144/server/wcl.ts)). **[OSS]**

## 3. Key start and time bases (the Sync anchor)

**Time bases** **[Schema]**:
- `Report.startTime` and `Report.endTime`: Unix epoch, ms.
- `ReportFight.startTime/endTime`, `ReportDungeonPull.startTime/endTime`, and the `events(startTime, endTime)` arguments: ms relative to report start.
- Event `timestamp`: "The time offset of the event in milliseconds from the start of the report" **[Components]** (`RpgLogs.d.ts` line 721). The GraphQL events use the same base, which is why `nextPageTimestamp` can be passed straight back as `startTime`. **[Schema] [OSS]**
- So `absoluteMs = report.startTime + relativeMs`. **[Inferred]** For Sync this barely matters: the map settles on a single manual anchor at key start, so Runwind only needs the key-start moment in Log time, which is relative. The wall-clock accuracy of the uploader's PC does not enter into it. **[Inferred]**

**What marks key start:**
- The raw combat log has a `CHALLENGE_MODE_START,"<zone>",<instanceID>,<challengeModeID>,<keystoneLevel>,[affixes]` line ([keystone.guru `ChallengeModeStart.php`](https://github.com/RaiderIO/keystone.guru/blob/master/app/Logic/CombatLog/SpecialEvents/ChallengeModeStart.php)) and a matching `CHALLENGE_MODE_END`. **[OSS]**
- WCL derives these event types **[Components]** (`RpgLogs.d.ts` lines 1325-1390):
  - `dungeonstart` (with `keystoneLevel`, `affixes`, encounter ID and name)
  - `dungeonend` (with `medal`, `completionTime`, `rating`, `isKill`)
  - `dungeonencounterstart` and `dungeonencounterend` for bosses inside the key
  - `encounterstart` and `encounterend`
- **The 10-second countdown.** Details! starts its M+ timer 10 s after `CHALLENGE_MODE_START`: `-- challenge mode start is triggered when the loading screen is done` → `NewTimer(10, ... "CHALLENGE_MODE_START timer ended, starting the dungeon.")` ([`core/parser.lua` lines 6204-6230](https://github.com/Tercioo/Details-Damage-Meter/blob/2b3ebda377111be0a25ebcdc6dc4acfe14fdcea6/core/parser.lua#L6204-L6230)). **[OSS]** So the on-screen key timer reading 0:00 is about **10 s after** the `CHALLENGE_MODE_START` moment.
- **Not confirmed:** whether `fight.startTime` equals the `CHALLENGE_MODE_START` timestamp, and whether `dungeonstart` events come back from the GraphQL `events` field at all. The obvious query is `events(fightIDs: [run], dataType: All, startTime: fight.startTime, endTime: fight.startTime + 15000)`, then look for `type == "dungeonstart"`. A cheap check: `(fight.endTime - fight.startTime) - keystoneTime` should be about 10,000 ms if the fight starts at `CHALLENGE_MODE_START` and the timer 10 s later. **[Inferred]**

**Implication for Sync** **[Inferred]**: anchor on "key start" defined as one known Log moment, either `fight.startTime` or `fight.startTime + countdown`, once the probe confirms it. Show the user the moment the in-game timer starts in the Footage. The manual nudge absorbs any remaining offset.

## 4. Pulls (boss vs trash)

`ReportFight.dungeonPulls: [ReportDungeonPull]`: "For a dungeon, a list of pulls that occurred in the dungeon." **[Schema]** (lines 3202-3281)

| Field | Meaning |
|---|---|
| `id` | Pull ID. The description says it "can be used to fetch only events, tables or graphs for this fight", but whether `fightIDs` accepts pull IDs is **unconfirmed**. Slicing the Run fight by `startTime/endTime` is the safe approach. |
| `encounterID` | **0 = trash**, non-zero = boss. |
| `kill` | Boss killed. |
| `name` | Pull name (boss name, or the main trash mob). |
| `startTime`, `endTime` | ms relative to report start. |
| `enemyNPCs { id gameID minimumInstanceID maximumInstanceID minimumInstanceGroupID maximumInstanceGroupID }` | The enemies in the pull. `id` is the report actor ID (it matches event `sourceID`/`targetID`); `gameID` is the NPC ID. There is no name field: resolve names via `masterData.actors` or `gameData.npc`. |
| `x`, `y`, `maps`, `boundingBox` | Map position of the pull. |

Quirks **[OSS]**:
- WoWAnalyzer drops "an extra junk 'pull' at the end when combat drops on completion" (`end - start < 100 ms`) ([`useEvents.ts`](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99ced09368d356003a7f744248e76aafe2a/src/interface/report/hooks/useEvents.ts)).
- WoWAnalyzer's pull list hides pulls shorter than a minimum duration.
- A WCL pull merges chain-pulled packs into one while combat continues (keystone-review notes this).

Pulls are combat segments; gaps between them are out of combat. Runwind can show both on the **Pull** timeline.

## 5. Enemy abilities

Enemy casts use the `Casts` data type with enemy hostility. threechest does exactly this on the client endpoint ([`server/wclRoute.ts`](https://github.com/acornellier/threechest/blob/d84dee5b4ed7b8a1291fb83eb8274da10b12f144/server/wclRoute.ts) lines 63-83): `dataType: Casts`, `hostilityType: Enemies`, `limit: 10000`, `viewOptions: 1`, `filterExpression: "source.id IN (...)"`. **[OSS]**

```graphql
query EnemyCasts($code: String!, $fight: Int!, $start: Float!, $end: Float!) {
  reportData {
    report(code: $code) {
      events(fightIDs: [$fight], dataType: Casts, hostilityType: Enemies,
             startTime: $start, endTime: $end, limit: 10000) {
        data              # JSON array of events
        nextPageTimestamp # null when done; otherwise pass back as startTime
      }
    }
  }
}
```

- Event types to expect: `begincast` (cast with a cast time started) and `cast` (cast completed).
- **A real response confirms the shape.** The official SDK's `getReportEvents` test queries an enemy ability by `filterExpression: 'ability.name in ("Lava Geysers")'` with `includeResources: true` and no `dataType`. Its recorded response has `begincast` and `cast` rows **[SDK]** ([snapshot](https://github.com/RPGLogs/RPGLogsApiSdk/blob/c55b13b2a327cb67add08ccb53a27873bdbab522/src/queries/__snapshots__/getReportEvents.test.ts.snap)):
  ```json
  {"abilityGameID":422691,"fight":26,"sourceID":135,"targetID":-1,"timestamp":4247776,"type":"begincast"}
  {"abilityGameID":422691,"fight":26,"sourceID":135,"targetID":-1,"timestamp":4249764,"type":"cast",
   "hitPoints":1839754742,"maxHitPoints":2037296917,"classResources":[{"amount":43,"max":100,"type":3}],
   "resourceActor":1,"absorb":0,"armor":5024,"attackPower":0,"spellPower":0,"itemLevel":73,
   "mapID":2233,"x":-1311624,"y":403040,"facing":-586}
  {"abilityGameID":422823,"fight":26,"sourceID":135,"targetID":3,"timestamp":4277777,"type":"damage",
   "amount":0,"absorbed":660556,"mitigated":99285,"unmitigatedAmount":759841,"hitType":1,"isAoE":false}
  ```
  - `timestamp` is ms from report start.
  - IDs are actor and ability IDs, to be resolved via `masterData`.
  - With `includeResources`, the resource snapshot sits on the event, and `resourceActor: 1` appears to mean it describes the source.
- Whether `dataType: Casts` returns `begincast` by default, or only with some `viewOptions` bit, is **unconfirmed**. `viewOptions` is "a bitfield set of options used in the site UI" with no documented values. **[Schema]**
- KhadBot's measured quirks **[Measured]**:
  - A channelling NPC logs one `cast`, then nothing until the channel ends.
  - Some enemy damage has no cast at all (an enrage).
  - A `filterExpression` on `ability.id IN (...)` returns only those IDs.
- Interrupts and dispels are separate data types (`Interrupts`, `Dispels`), useful for showing "kicked" casts. **[Schema]**
- Ability metadata: each event carries `abilityGameID`. Resolve it with `masterData.abilities { gameID name icon type }` (all abilities in the report, fetched once) or `gameData.ability(id) { id name icon }`. **[Schema]**

The per-ability hide-list in the map fits naturally: fetch all enemy casts once, cache them, and filter locally. **[Inferred]**

## 6. Tracked player data (healer-focused)

`Report.events(...)` arguments **[Schema]** (lines 2585-2700): `abilityID`, `dataType`, `death`, `difficulty`, `encounterID`, `startTime`, `endTime`, `fightIDs`, `filterExpression`, `hostilityType`, `includeResources`, `killType`, `limit` ("100-10000. The default value is 300"), `sourceID`, `sourceInstanceID`, `sourceClass`, `sourceAurasPresent/Absent`, `targetID`, `targetInstanceID`, `targetClass`, `targetAurasPresent/Absent`, `translate`, `useAbilityIDs`, `useActorIDs`, `viewOptions`, `wipeCutoff`.

The description warns: "This data is not considered frozen, and it can change without notice. Use at your own risk." Parse event JSON defensively.

`EventDataType` values: `All`, `Buffs`, `Casts`, `CombatantInfo`, `DamageDone`, `DamageTaken`, `Deaths`, `Debuffs`, `Dispels`, `Healing`, `Interrupts`, `Resources`, `Summons`, `Threat`. **[Schema]**

| Healer need | How to get it |
|---|---|
| Who the healers are | `fight.friendlyPlayers` and `friendlySpecs` **[Schema]**. Or `report.playerDetails(fightIDs: [run])` (JSON, grouped by role) **[Schema]**. Or `table(fightIDs: [run], dataType: Summary)` → `data.composition[].specs[].role` (threechest `fetchFightTeam`) **[OSS]**. |
| Casts and cooldown usage | `events(dataType: Casts, sourceID: <player>)`. Cooldowns are casts of known spell IDs: filter locally, or with `filterExpression: "ability.id IN (…)"`. **[Schema] [OSS]** Friendly casts carry the aimed `targetID` **[Measured]**. |
| Heals | `events(dataType: Healing, sourceID: <player>)`. Rows include `heal`, plus `absorbed` (a shield soaking a hit), shield `removebuff`, and redistribution `damage` (Spirit Link and similar) **[Measured]**. |
| Damage taken (per player) | `events(dataType: DamageTaken, ...)`. Whether `sourceID` or `targetID` selects the victim for this data type is **unconfirmed**. `filterExpression: "target.id = N"` is unambiguous. Damage events carry `amount`, `absorbed`, `overkill`, `hitType`, and a `buffs` string of aura IDs active on the target **[OSS]** (pochana357/keys types) **[Inferred]**. |
| Deaths | `events(dataType: Deaths, fightIDs: [run])`. Rows look like `{"type":"death","sourceID":-1,"targetID":10,"abilityGameID":0,"killerID":233,"killingAbilityGameID":1301122}`: the killing blow is in `killingAbilityGameID` and `killerID` **[Measured]**. For a death recap, use `events(death: N)` / `table(dataType: Deaths)` / `eventsPriorToDeath` **[Schema] [Components]**. |
| Buffs and debuffs | `events(dataType: Buffs | Debuffs, targetID or sourceID: <player>)`: `applybuff`, `removebuff`, `applybuffstack`, `refreshbuff` and the debuff equivalents **[OSS]**. Unfiltered Buffs are the biggest stream after Healing **[Measured]**. Filter to a cooldown or externals list with `filterExpression` when needed. |
| Mana and HP | `includeResources: true` adds resource snapshots to events: `hitPoints`, `maxHitPoints`, `classResources: [{amount, max, type}]`, `resourceActor`, and more **[SDK]** (see the snapshot in section 5). Present on about 85-90% of friendly damage events in KhadBot's data **[Measured]**. `dataType: Resources` gives `resourcechange` events (`resourceChange`, `resourceChangeType`, `maxResourceAmount`, `waste`) **[Schema] [Components]**. Mana should be the `classResources` entry with WoW power type 0, per WoW's Enum.PowerType; the snapshot's `type: 3` with max 100 looks like Energy **[Inferred]**. |
| Interrupts and dispels by the healer | `Interrupts` / `Dispels` data types. **[Schema]** |
| Gear and talents | `CombatantInfo` events, `playerDetails(includeCombatantInfo: true)`, `talentImportCode(actorID)`. **[Schema]** |

Example: one tracked player, one data type, paged.

```graphql
query PlayerStream($code: String!, $fight: Int!, $player: Int!, $type: EventDataType!, $start: Float!, $end: Float!) {
  reportData {
    report(code: $code) {
      events(fightIDs: [$fight], dataType: $type, sourceID: $player,
             startTime: $start, endTime: $end, limit: 10000, includeResources: true) {
        data
        nextPageTimestamp
      }
    }
  }
  rateLimitData { pointsSpentThisHour limitPerHour pointsResetIn }
}
```

Several data types fit in one HTTP request through GraphQL aliases (`casts: events(dataType: Casts …) heals: events(dataType: Healing …)`), each with its own `nextPageTimestamp`. **[Inferred]** This is standard GraphQL; the points are charged per field either way.

**Batching** **[Measured]**: one request can cover several fights (`fightIDs: [..]`; each row has a `fight` field). Omitting `sourceID` and splitting rows locally by `sourceID`/`targetID` cuts requests. KhadBot saved 62-82% of points on small streams this way. For Runwind, fetching one stream per data type for the **whole party** and splitting locally is likely cheaper than one stream per Tracked player, and it makes adding a Tracked player later free. **[Inferred]**

## 7. Pagination and volume

- `events` returns `{ data: JSON, nextPageTimestamp: Float }`. "A timestamp to pass in as the start time when fetching the next page of data." Loop until it is null. `limit` is 100-10000 (default 300). **[Schema]** threechest and others use `limit: 10000` with `endTime: 9999999999` or the fight's end. **[OSS]**
- `useActorIDs` and `useAbilityIDs` both default to true: events carry IDs, not embedded objects. Resolve the IDs against `masterData` once. **[Schema]**
- **Volume measured on raids** **[Measured]** (20-man, 526 s pull):
  - Unfiltered Buffs: 82.7k events, 9 pages, about 10 points.
  - Healing: 89.7k events, 9 pages, about 37 MB of JSON.
  - A 10-minute raid pull is about 60 MB of compact JSON, mostly Healing.
  - Raw pages compress about 15-20x with zstd.
- **Estimate for one M+ Run** **[Inferred, needs a real probe]**: 5 players, about 30-40 min, so roughly 1/4 the players and 3-4x the duration of that raid pull.
  - Party Healing: tens of thousands of events.
  - Party Buffs: similar.
  - Party DamageTaken: lower.
  - Enemy Casts: low thousands.
  - Deaths and Interrupts: small.
  - Total: roughly 5-15 pages of 10k per big stream, so maybe 20-50 pages and tens of MB of raw JSON for a full party fetch. That is a few dozen points.

## 8. Rate limits and cost

**[Docs-copy]** (the "Quota Management" section; the current official page has no rate-limit content):
- "Rate-limiting is done on 1-hour cycles, meaning your points are fully reset every hour."
- Monitor with `rateLimitData { limitPerHour pointsSpentThisHour pointsResetIn }`, which "you can append to any of your queries".
- Caching advice:
  - Game data (abilities, classes): "cache indefinitely".
  - Report metadata: cache for 5-10 minutes if the report has recent fights, otherwise "indefinitely".
  - "Report data (events, tables, graphs): if a fight does not have the inProgress flag set to true, cache indefinitely."
- If the limit is hit, queue requests and wait for the reset.

**[Schema]** `RateLimitData { limitPerHour: Int! pointsSpentThisHour: Float! pointsResetIn: Int! }`. The newer FF Logs schema adds `currentRequest: JSON!`, a per-request breakdown `{ total, application, user, database }`, and the `@onlySpendUserPoints(enabled)` query directive **[Schema-FF]**. The necropsy probe saw `databaseLimitPerHour`, `databasePointsSpentThisHour`, `userHasRemainingPoints`, `userPointsResetIn` and `currentRequest` on a WCL endpoint on 2026-11-04 **[Measured]**. Asking for `rateLimitData { currentRequest }` in the same request as a query returns **that query's own cost**. This is the tool for measuring Runwind's real costs.

**Point schemes** **[Measured: KhadBot, citing WCL's client settings page and its "Rate Limits"/"Point Types" docs; I could not read those pages]**:

| | Current limits | New limits |
|---|---|---|
| Application points | 3,600 / h | 1,000 / h |
| Database points (fields labelled `[Database Points]`: rankings, report search) | not tracked | 250 / h |
| User points (user-token requests on `[User-Eligible Points]` fields, such as report events, tables and graphs) | — | a small per-user pool, spent before application points |

- Limits are **per account**; every client on the account shares one budget.
- **API keys created on or after 2026-09-29 start on the new scheme.** A client the user creates now will almost certainly be on **1,000 points/hour**.
- Subscriptions multiply the budget (Gold 3x, Platinum 9x).
- Every request costs at least 1 point.
- The necropsy probe read `limitPerHour: 3000`, `databaseLimitPerHour: 1050` on a Gold account, which does not match the table above. Treat the exact numbers as unsettled.

**Measured costs** (raid, current scheme) **[Measured]**:
- Report metadata (fights, actors, abilities, phases): **2.01 points**. Metadata plus playerDetails for one fight: **about 4 points**.
- One-page events request: **about 1 point**. Multi-page: **about 2 plus 1 per extra page**.
- A whole 25-pull raid night, fully ingested: about 350 points.
- A `rateLimitData`-only read: about 1 point.

**Implications for Runwind** **[Inferred]**:
- A full Run costs roughly 3-5 points for metadata plus 20-50 points for events. That is about 2-5% of a 1,000-point hour. A personal tool will not hit the limit in normal use, but re-fetching on every open would add up. **Cache every response permanently** once the fight is not `inProgress` (and the report is not live), keyed by report code, fight ID, data type, filter and page start. Store `revision`: WCL increments it on re-export, so a cheap metadata re-check could invalidate the cache if ever needed.
- Fetch per Run, not per Tracked player (section 6, batching). Adding a Tracked player then costs nothing.
- Fetch `masterData` abilities and actors once per report; game data once per ability ID, forever.
- Append `rateLimitData` to every request, and show points remaining or the reset time in the UI when low. This fits the map's "Error & loading UX" note.
- Expect HTTP 429 when the budget runs out (go-wcl maps 429 to a rate-limited error, per its [pkg.go.dev docs](https://pkg.go.dev/github.com/math280h/go-wcl)). The fix is to wait `pointsResetIn`.

## 9. Ability metadata and icons

- **Names and icons from WCL.**
  - `masterData.abilities { gameID name icon type }`: every ability in the report; `type` is the spell school **[Schema]**.
  - `gameData.ability(id) { id name icon }` and the paginated `gameData.abilities` (max 100 per page) **[Schema]**.
  - The docs say game data changes only on content patches and can be cached for good **[Docs-copy]**.
  - `masterData(translate: true)` (the default) returns localized names **[Schema]**.
- **Icon images.** `icon` is a file name (for example `spell_holy_heal.jpg`).
  - WCL-based tools load it from `https://assets.rpglogs.com/img/warcraft/abilities/<icon>` **[OSS]** (pochana357/keys `link.ts`, WoWAnalyzer, wcl-compare and others).
  - Wowhead's CDN `https://wow.zamimg.com/images/wow/icons/<size>/<icon-without-ext>.jpg` is the common alternative. wcl-compare tries zamimg first and falls back to rpglogs **[OSS]**.
  - Neither CDN is a documented API, so cache icons on disk. **[Inferred]**
- **Links and tooltips.** `https://www.wowhead.com/spell=<id>` is the convention **[OSS]**. Not relevant to a desktop app beyond "open in browser".
- **NPC names** for `enemyNPCs`: `masterData.actors(type: "NPC") { id gameID name }` or `gameData.npc(id)`. **[Schema]**

## 10. Notes for a C# client

These are **[Inferred]** suggestions, not researched in depth.
- Plain `HttpClient` POST of `{ "query", "variables" }` JSON plus a Bearer token is enough. The token comes from client credentials and its lifetime has to be read from the token response's `expires_in` (unverified). A typed GraphQL client such as StrawberryShake could generate types from the introspected schema.
- `events.data`, `table`, `graph` and `playerDetails` are the `JSON` scalar: untyped. Model events as a discriminated union on `type`, keep unknown fields, and store the raw pages in the cache so that parsing can change later without re-fetching.
- The C# GraphQL consumer [Seriousnes/FellowshipAnalyzer](https://github.com/Seriousnes/FellowshipAnalyzer) vendors a schema for the same platform (another game) and may be a useful reference.

## Open questions (settle with introspection or a live probe once a client exists)

The endpoints `POST https://www.warcraftlogs.com/oauth/token` and `POST https://www.warcraftlogs.com/api/v2/client` are reachable from the sandbox, with no Cloudflare challenge:
- An unauthenticated token request returns `400 invalid_request`.
- An unauthenticated API POST returns `404`.

The official docs recommend fetching the schema by introspection **[Docs]**. With a token, an introspection query on `/api/v2/client` returns the **current, complete schema**. That is the reliable way to verify every **[Schema]** claim here, and to replace the 2026-07-19 go-wcl snapshot. Questions:

1. **Schema drift.** Diff the introspected schema against the go-wcl snapshot. Specifically check:
   - `RateLimitData` fields (`currentRequest`, database and user counters) on the WoW endpoint;
   - which `Report` fields carry `[Database Points]` or `[User-Eligible Points]` labels in their descriptions;
   - the `reportComponentData` root field.
2. **Key start.** On a real public M+ log:
   - Does `events(dataType: All)` near `fight.startTime` return `dungeonstart`, and what is its timestamp relative to `fight.startTime`?
   - What is `(fight.endTime - fight.startTime) - keystoneTime` (about 10 s countdown?)?
   - Is `keystoneTime` in ms?
   - Does a `dungeonend` event carry `completionTime`?
3. **Unlisted reports.** Can a client-credentials token read an *unlisted* report with `allowUnlisted: true`? What exactly does a private report return: null, or an error?
4. **Casts content.** Does `Casts` with `hostilityType: Enemies` include `begincast`? What does `viewOptions: 1` (used by threechest for Casts) change?
5. **DamageTaken filters.** Does `sourceID` mean the victim or the attacker for `dataType: DamageTaken`?
6. **Pull-scoped queries.** Is `ReportDungeonPull.id` accepted in `fightIDs`, or must pulls be sliced by time?
7. **Cost of a Run.** Measure with `rateLimitData { currentRequest }`:
   - metadata;
   - each data type for the whole party versus a single player;
   - total pages and bytes for a typical 30-35 min key.
8. **The new limits.** Read `limitPerHour` on the user's new client (1,000 expected). Does user sign-in shift event costs onto the user's pool?
9. **Event field shapes.** Exact fields on `heal`, `damage`, `absorbed`, `resourcechange` and `death` events in GraphQL JSON, including `classResources` layout and resource-type IDs for mana. Record real responses as test fixtures (this also feeds the map's "Testing strategy" note).
10. **Archive.** Current archive age (1 vs 2 years), and the response shape for an archived report on the client endpoint.
11. **Token lifetime.** `expires_in` of a client-credentials token.
12. **Run → report search.** Live tests to run:
    - Does `character(...).recentReports` list reports the character only *appears* in, or only ones they uploaded? Does it include unlisted reports, and what does it cost?
    - Does a 5-character aliased request work in one call?
    - How many points does `encounterRankings` for an M+ dungeon cost (database points)? Does it list every completed key, or only the best or timed ones?
    - What does `bracketData` hold for M+ (key level)?
13. **Point labels.** None of the vendored schemas (go-wcl, warcraftwogs, the FF Logs copy) contains the `[Database Points]` / `[User-Eligible Points]` description labels KhadBot cites. Check whether introspection shows them, or whether they appear only on the graphdoc pages.

## Blocked domains (sandbox `paseo-2u20ll3z-claude`)

| Domain | Result | Needed for |
|---|---|---|
| `www.warcraftlogs.com` (`/api/docs`, `/v2-api-docs/warcraft/`) | curl: 403 "Approval required for www.warcraftlogs.com:443" (sandbox proxy). WebFetch: 403 (Cloudflare). The API and OAuth paths do respond. | Official docs and schema pages |
| `tw.warcraftlogs.com` | WebFetch 403 | Docs mirror |
| `www.archon.gg` | curl: "Approval required"; WebFetch 403 | WCL help and news articles (Archon now hosts WCL's articles) |
| `assets.rpglogs.com` | curl 403 (proxy) | Ability icons |
| `wow.zamimg.com` | curl 403 (proxy) | Wowhead icons |

To let a future agent read the docs and icons directly, the user can run this on the host:

```sh
sbx policy allow network --sandbox paseo-2u20ll3z-claude www.warcraftlogs.com,www.archon.gg,assets.rpglogs.com,wow.zamimg.com
```

Cloudflare may still challenge non-browser clients on the docs pages.
