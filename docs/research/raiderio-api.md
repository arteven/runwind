# Raider.IO API: what a Run link resolves to

Research for [#3](https://github.com/arteven/runwind/issues/3). Gathered 2026-12-08 against the live
API (`https://raider.io/api/v1/...`) during Midnight Season 2 (`season-mn-2`). Terms follow
`GLOSSARY.md`: **Run**, **Footage**, **Log**, **Pull**, **Sync**.

## TL;DR

- A Run link carries **season slug + numeric run id**: `.../mythic-plus-runs/<season>/<id>-<level>-<dungeon-slug>`.
  The id is **only unique within a season**, so a Run's identity is the pair `(season, keystone_run_id)`.
- One public, unauthenticated call resolves it: `GET https://raider.io/api/v1/mythic-plus/run-details?season=<season>&id=<id>`.
  You get dungeon, key level, timings, `completed_at` (absolute UTC), roster with role and spec, and the
  run's **videos**.
- **Footage is in the public API.** `videos[]` gives one entry per linked video: `videoType` (`twitch` or
  `youtube`), `videoId`, `startVideoTimeSeconds` (start offset into the VOD; Twitch only, `null` on
  YouTube), `duration`, and the **POV character** with spec and role. No scraping is needed.
- **There is no Warcraft Logs link.** `logged_run_id`, `logged_details` and `loggedSources` hold Raider.IO's
  *own* combat-log data, uploaded through the Raider.IO Desktop App. That data includes absolute boss pull
  start and end times, deaths and enemies, which helps when matching a WCL report, but it carries no
  WCL report code or fight id.
- Auth: none is needed. An optional `access_key` raises the rate limit. Unauthenticated requests are
  rate-limited; the older docs said 300/min, the current docs give no number. A 429 response carries
  `Retry-After`. The API rejects urllib's default User-Agent. Responses are CDN-cached (run-details
  `max-age=3600`).
- ToS: automated access is allowed **only through the public API**. Scraping beyond the published
  endpoints is explicitly prohibited. Personal or community use is fine. Public-facing apps must link
  back to raider.io.

## 1. Run URL formats

Observed forms:

| Form | Example | Notes |
|---|---|---|
| Canonical (current) | `https://raiderio.com/mythic-plus-runs/season-mn-2/26582959-24-den-of-nalorakk` | Returned as `url` in `characters/profile` → `mythic_plus_recent_runs[]` |
| Legacy domain | `https://raider.io/mythic-plus-runs/season-mn-2/26582959-24-den-of-nalorakk` | 301 → raiderio.com, same path |
| Id-only | `https://raider.io/mythic-plus-runs/season-mn-2/26582959` | 301 → `raiderio.com/.../26582959`; slug suffix is cosmetic |
| Older seasons | `https://raider.io/mythic-plus-runs/season-df-1/12499771-12-court-of-stars` | same shape |

The website moved from `raider.io` to `raiderio.com`. Page URLs on the old domain 301 to the new one, and
`raider.io/terms-of-use` started returning 301 in a Wayback capture of 2026-12-06. The **API still answers
directly on `raider.io/api/v1/...`** (HTTP 200, no redirect, verified 2026-12-08). I could not test
`raiderio.com/api/...` because the sandbox blocked it (see Access notes).

Parsing rule: match `/mythic-plus-runs/(?<season>[a-z0-9-]+)/(?<id>\d+)` on host `raider.io` or `raiderio.com`,
ignoring any `-<level>-<slug>` suffix, query string or fragment.

**The season is mandatory and part of the identity.** `run-details?season=season-mn-1&id=26582959` returns a
*different* run (a +8 Pit of Saron from 2026-05-16). Omitting `season` gives `400 {"message":"Invalid request query input"}`,
even though the docs say it defaults to the current season. Run ids look globally increasing but are scoped per season.

## 2. Endpoints

Official docs: Swagger UI at <https://raider.io/api>. The spec JSON now 301s to raiderio.com, which was blocked
here, so I read the Wayback capture of `https://raider.io/swagger.json` from 2026-08-16 (`info.version` 0.62.5).

| Endpoint | Use for Runwind |
|---|---|
| `GET /api/v1/mythic-plus/run-details?season&id[&access_key]` | **The one call that resolves a Run link.** |
| `GET /api/v1/mythic-plus/runs?season&region&dungeon&affixes&page` | Leaderboard pages (20 runs/page, `page` 0..~100). The list items carry the same `videos[]` and `logged_run_id`. Good for finding test Runs. |
| `GET /api/v1/characters/profile?region&realm&name&fields=mythic_plus_recent_runs` | A character's 10 most recent runs, each with `keystone_run_id` and the canonical `url`. Other `fields`: `mythic_plus_best_runs[:all]`, `mythic_plus_highest_level_runs`, `mythic_plus_weekly_highest_level_runs`, … |
| `GET /api/v1/live-tracking/user/activity/mythic-plus?season&run_id=<logged_run_id>` | Documented as "detailed information about a specific Mythic+ run from combat log data … from the Raider.IO Desktop App". Same shape as run-details, wrapped in `{keystoneRun: …}`. Adds an absolute **`started_at`** and `created_at`, `unfinished`, `correlationId`. In my test it returned `videos: []`, so it is not a Footage source. |
| `GET /api/v1/mythic-plus/static-data?expansion_id=11` | Season slugs with start and end dates, plus the dungeon list (Midnight = expansion 11; `season-mn-2` started 2026-08-19 EU). |

### run-details response (real, trimmed)

`GET https://raider.io/api/v1/mythic-plus/run-details?season=season-mn-2&id=26582959` (a +24 Den of Nalorakk with a
Resto Shaman POV on Twitch):

```json
{
  "season": "season-mn-2",
  "status": "finished",
  "keystone_run_id": 26582959,
  "mythic_level": 24,
  "clear_time_ms": 1638103,
  "keystone_time_ms": 1920999,
  "completed_at": "2026-11-27T20:19:57.000Z",
  "num_chests": 1,
  "time_remaining_ms": 282896,
  "logged_run_id": 8334237,
  "score": 550.5,
  "runPrivacyMode": "public",
  "dungeon": { "name": "Den of Nalorakk", "slug": "den-of-nalorakk", "wowInstanceId": 2825,
               "map_challenge_mode_id": 586, "keystone_timer_ms": 1920999, "num_bosses": 3 },
  "weekly_modifiers": "[fortified, tyrannical, xalataths-guile] (objects trimmed)",
  "videos": [
    {
      "id": 185753,
      "seasonSlug": "season-mn-2",
      "createdByUserId": 451642,
      "videoType": "twitch",
      "videoId": "2942510403",
      "startVideoTimeSeconds": 794,
      "duration": 2255,
      "thumbnailUrl": "https://static-cdn.jtvnw.net/cf_vods/.../thumb0-%{width}x%{height}.jpg",
      "character": { "id": 74166, "name": "Xhanon", "path": "/characters/eu/kazzak/Xhanon",
                     "spec": { "id": 264, "name": "Restoration", "role": "healer" },
                     "realm": { "slug": "kazzak" }, "region": { "slug": "eu" } }
    },
    "... 1 more (twitch, Outlaw Rogue POV)"
  ],
  "roster": [
    { "role": "healer",
      "character": { "id": 74166, "name": "Xhanon", "path": "/characters/eu/kazzak/Xhanon",
                     "spec": { "id": 264, "name": "Restoration", "role": "healer" },
                     "realm": { "slug": "kazzak" }, "region": { "slug": "eu" } },
      "items": "{...}", "ranks": "{...}", "guild": "{...}" },
    "... 4 more"
  ],
  "logged_details": {
    "route_key": "PJQtgX6",
    "correlationId": "2825-24-10-9-147-822ea09c...",
    "total_enemy_forces": 729,
    "deaths": [],
    "encounters": [
      { "id": 23874595, "status": "finished",
        "pull_started_at": "2026-11-27T19:57:01.037Z", "pull_ended_at": "2026-11-27T20:00:58.500Z",
        "duration_ms": 237463, "is_success": true,
        "approximate_relative_started_at": 261170, "approximate_relative_ended_at": 498633,
        "boss": { "wowEncounterId": 3207, "name": "The Hoardmonger", "ordinal": 0 },
        "roster": "[...]" },
      "... 2 more"
    ],
    "enemies": [
      { "name": "Bonded Beasttamer", "npc_id": 245145, "enemy_forces_value": 6, "count": 1,
        "started_at": "2026-11-27T20:19:32.521Z", "finished_at": "2026-11-27T20:19:32.521Z",
        "approximate_relative_ended_at": 1612654 },
      "... 131 more"
    ]
  },
  "loggedSources": [
    { "name": "tomelvis", "avatar": "inv_weapon_rifle_01", "characterName": "Tomelvis", "anonymized": false },
    { "name": "murtaz", "avatar": "", "characterName": "Murtaz", "anonymized": false }
  ]
}
```

Full top-level keys: `canManageOthersVideos, canManageOwnVideos, canViewPrivateDetails, clear_time_ms, completed_at,
deleted_at, dungeon, faction, isPatron, isTournamentProfile, isViewingPrivateDetails, keystone_platoon_id,
keystone_run_id, keystone_team_id, keystone_time_ms, loggedSources, logged_details, logged_run_id, mythic_level,
num_chests, num_modifiers_active, replay_limit, roster, runPrivacyMode, score, season, status, time_remaining_ms,
videos, weekly_modifiers`.

Roster member keys: `character, guild, interestingAuras, isBanned, isTransfer, isViewer, items, oldCharacter, ranks, role`.
Character keys: `class, faction, flags, id, level, name, path, persona_id, race, realm, recruitmentProfiles, region, spec, stream, talentLoadout`.
`character.stream` appears only when the player is live **now**, not at the time of the run, so it is not Footage.

Other community clients model the same shape:
[aovee/raiderio-api types](https://github.com/aovee/raiderio-api/blob/main/src/resources/mythic-plus/types.ts),
[sgade/swift-raiderio ExtendedDungeonRun](https://github.com/sgade/swift-raiderio/blob/main/Sources/RaiderIO/Undocumented/ExtendedDungeonRun.swift),
and the collector in
[MythiStone collectLeaderboardData.py](https://github.com/MythiStone/mythistone.github.io/blob/main/backend_scripts/collectLeaderboardData.py),
which reads `videos[]`, `logged_details.encounters` and `deaths` from run-details.

### Timestamps

- `completed_at` is absolute UTC at second precision (`.000Z`). `clear_time_ms` is the in-game timer.
  `completed_at - clear_time_ms` gives the approximate start: `19:52:38.9`.
- `logged_details.encounters[]` give **absolute** boss pull start and end (`pull_started_at`, ms precision) and
  `approximate_relative_started_at` (ms from the run start). For all 3 bosses, `pull_started_at − relative`
  gives the same base, `19:52:39.867`.
- live-tracking `started_at` = `19:52:30.867`, **exactly 9.000 s before** that base. I have seen this in one
  Run only. It looks like the combat-log `CHALLENGE_MODE_START` versus the timer start after the keystone
  countdown. This is relevant to #9 (Sync anchor) but unverified.
- Trash Pulls are not segmented. `enemies[]` give per-mob kill times only.
- `logged_details` exists only when somebody in the group ran the Raider.IO Desktop App (`logged_run_id`
  is non-null). Of 126 distinct top-leaderboard Runs sampled, 72 were logged.

## 3. Footage (videos)

**Exposed publicly** in `run-details` and in `mythic-plus/runs` list items. The run page shows the same data;
the site's own JSON (`/api/mythic-plus/runs/<season>/<id>` → `{keystoneRun}`, used by sgade/swift-raiderio
as "Undocumented") is not needed. Per video:

| Field | Meaning | Observed |
|---|---|---|
| `id` | Raider.IO video-link id | stable int |
| `videoType` | platform | only `twitch` and `youtube` seen |
| `videoId` | platform id: Twitch VOD id → `https://www.twitch.tv/videos/<id>`; YouTube id → `https://www.youtube.com/watch?v=<id>` | |
| `startVideoTimeSeconds` | offset into the VOD where the Run starts | Twitch: always set (e.g. 794, 11931); YouTube: always `null` (the upload is the run itself; `duration` ≈ `clear_time_ms`) |
| `duration` | video length in s | Twitch VODs: `start + clear_time` exceeds `duration` by 42–177 s in all 4 cases checked. It is probably measured while the stream was still live, so treat it as approximate. |
| `character` | **the POV player** (full character object with spec and role) | matches a roster member |
| `createdByUserId` | Raider.IO user who linked it | |
| `thumbnailUrl` | Twitch thumbnail template (`%{width}x%{height}`); null on YouTube | |

Sample from 126 distinct top `season-mn-2` leaderboard Runs (5 dungeons × 3 pages): 15 had videos, with 21
videos in total. 16 were Twitch (4 healer POV, 1 tank, 11 dps) and 5 YouTube (all dps). Several Runs have
2–3 POVs.

Caveats:
- Videos get linked **after** the Run is recorded. MythiStone notes that "raider.io links VODs after a run
  was first collected" and re-fetches. A cached run-details response can therefore be missing Footage.
- `startVideoTimeSeconds` is Raider.IO's estimate, and its reference point (timer start versus
  `CHALLENGE_MODE_START`) is unverified. Use it only to pre-seek before the user sets the manual Sync anchor.
- Twitch VOD availability and expiry are Twitch's business. Not researched here.

## 4. Log (Warcraft Logs) link

**Not exposed.** None of run-details, the runs list, the live-tracking activity or the profile response
contains a `warcraftlogs` URL, a report code or a fight id. I grepped all captured responses. The "logged"
fields come from Raider.IO's own pipeline:

- `logged_run_id`: id in Raider.IO's live-tracking store (the Desktop App combat-log upload). The swagger
  describes live-tracking as relying "on combat log data retrieved from the Raider.IO Desktop App".
- `loggedSources[]`: who uploaded (`name`, `avatar`, `characterName`, `anonymized`), not a log service.
- `logged_details.route_key`: a keystone.guru route key (keystone.guru is a Raider.IO property;
  `https://keystone.guru/api/v1/route/<key>`).

The best way to find the matching WCL report is outside this API (#4). Raider.IO supplies strong match keys:
dungeon (`map_challenge_mode_id` / `wowInstanceId`), `mythic_level`, affixes, roster names, realms and regions,
the absolute window (`completed_at`, `completed_at − clear_time_ms`), and, when logged, exact boss pull times.
These can be matched against WCL reports for a roster character or guild around that time window.

## 5. Auth, rate limits, terms, caching

From the swagger `info.description` (0.62.5, Wayback capture 2026-08-16 of `raider.io/swagger.json`):

> **Rate Limiting** Unauthenticated requests are rate limited. Exceeding the limit will result in HTTP 429 responses carrying a
> `Retry-After` header (whole seconds to wait) plus `X-RateLimit-Limit`, `X-RateLimit-Remaining` and `X-RateLimit-Reset` … To unlock
> higher request rates, register your application at raider.io/settings/apps.
>
> **Attribution** Public-facing applications that use data from this API must include a link back to raider.io.
>
> **Acceptable Use** This API is provided for community and personal use. You may not use it to build competing services, resell
> data, or engage in any activity that harms the Raider.IO platform or its users. Automated scraping beyond the published endpoints
> is prohibited. Raider.IO reserves the right to revoke API access at any time.

- An earlier 0.62.5 text, preserved in a generated client
  ([zwoooz/lidlgroovy raiderioApi.ts](https://github.com/zwoooz/lidlgroovy/blob/main/src/generated/raiderioApi.ts), April 2026),
  says: "Requests from unauthenticated applications to this API are limited to **300 requests per minute**." The current text
  gives no number.
- `access_key` is an optional query parameter on every endpoint ("Apps with API keys have higher rate limits"). Runwind's
  volume is a handful of calls per opened Run, so no key is needed.
- No `X-RateLimit-*` headers appeared on 200 responses, only on 429s per the docs.
- The **User-Agent** matters: `Python-urllib/3.14` gets HTTP 403, while a custom UA (`runwind-research/0.1`) gets 200. This
  matches MythiStone's note. Send a descriptive UA from the HttpClient.
- Terms of Use (raiderio.com/terms-of-use, "Last updated: November 28th, 2026", via Wayback 2026-12-06): content is licensed
  "solely for your personal, non-commercial use". You must not "access the Site through automated or non-human means … except
  in the case of our public facing API" and must not use "data mining, robots, or similar data gathering and extraction tools,
  except via our publicly available API". **Scraping run pages or the site's internal JSON is therefore off-limits. Use
  `/api/v1/...` only.**
- Cache headers observed (Cloudflare): `run-details` `max-age=3600`, `mythic-plus/runs` `max-age=600`, `static-data`
  `max-age=86400`. Suggested local cache (#12): finished-run metadata and roster forever; re-fetch `videos` when the user asks or
  when no Footage was found and the cached copy is recent.

## Gaps and unknowns

- Exact current unauthenticated rate limit (300/min is the last published figure).
- Exact reference point of `startVideoTimeSeconds` and of the `approximate_relative_*` base. The 9 s gap to `started_at` was seen
  on one Run.
- Whether `raiderio.com/api/v1/...` is the new canonical API host. It was not reachable from the sandbox, and `raider.io/api/v1`
  still works today, but the site migration suggests that host could change later.
- Other `videoType` values (e.g. Kick) were not observed.
- Behaviour for private Runs (`runPrivacyMode` ≠ `public`) was not tested.

## Access notes (this research)

- Reached: `raider.io` API, page redirects and robots.txt via curl. `web.archive.org` (CDX and `id_` captures) via curl. github.com via `gh`.
- Blocked by the sandbox firewall ("Approval required"): `raiderio.com` (current site, ToS, swagger), `support.raider.io`,
  `archive.org` (the availability API; `web.archive.org` worked). WebFetch to `raider.io` returned 403.
  To allow them: `sbx policy allow network --sandbox paseo-2u20ll3z-claude raiderio.com,support.raider.io,archive.org`.

## Sources

- Live API responses, 2026-12-08: `run-details?season=season-mn-2&id=26582959|26976463|26574661`, `run-details?season=season-mn-1&id=26582959`,
  `mythic-plus/runs?season=season-mn-2&dungeon={all,den-of-nalorakk,murder-row,windrunner-spire,magisters-terrace}&page={0,1,2}`,
  `characters/profile?region=eu&realm=kazzak&name=Xhanon&fields=mythic_plus_recent_runs`, `live-tracking/user/activity/mythic-plus?season=season-mn-2&run_id=8334237`,
  `mythic-plus/static-data?expansion_id=10|11`.
- Raider.IO API docs: <https://raider.io/api>. Swagger 0.62.5 via <https://web.archive.org/web/20260816025312/https://raider.io/swagger.json>.
- Raider.IO Terms of Use: <https://web.archive.org/web/20261206045032/https://raiderio.com/terms-of-use>.
- Community clients that confirm field shapes (linked inline above): aovee/raiderio-api, sgade/swift-raiderio, MythiStone collector and its
  [POV video notes](https://github.com/MythiStone/mythistone.github.io/blob/main/.claude/skills/collector-simc/ref/pov-video-collection-funnel.md).
