# Prior art: tools that sync WoW video with combat logs

Research for [#5](https://github.com/arteven/runwind/issues/5), part of the Replay MVP map ([#1](https://github.com/arteven/runwind/issues/1)).
Researched 2026-12-08. Terms follow `GLOSSARY.md`: Run, Pull, Enemy ability, Tracked player, Footage, Log, Sync, Replay.

**Question.** What existing tools already do part of what Runwind does? What can we borrow from them: ideas, UI patterns, libraries, and Sync techniques?

**Method.** Wherever possible I read the source code (cloned at the commits linked below) or the vendor's own pages. Several vendor sites block this sandbox, so a few claims come from Wayback Machine copies of first-party pages, and those are marked as such. I've also marked anything I could only see in a search-result snippet. The full list of blocked sites is at the end.

---

## TL;DR

1. **The product exists as a raid tool, not for M+.** [WCL VOD Review](#wcl-vod-review-koodattu) (Apache-2.0, 2025–26) takes a Warcraft Logs report URL plus a Twitch/YouTube VOD, aligns them, and shows a click-to-seek timeline with one row per NPC ability and a death row. It's the closest match to Runwind, but it's a web app built for raids, has no Raider.IO entry point, and has no player lanes. Its Sync UX is the best I found to copy.
2. **Warcraft Logs' owner is now building the recorder side.** In March 2026 the Archon App (Archon is the company behind Warcraft Logs) launched video recording with a timeline and Replay Map next to the video. In the same announcement Warcraft Recorder "is now part of the Archon Family" and its author joined Archon. Cloud Video (Aug 2026) adds a "Video" tab on log reports. It's Windows-centric, paid for cloud, and guild-scoped. So the "record your own run and watch it next to the Log" niche is taken on Windows. Runwind's angle (Raider.IO link → someone else's Footage, healer lanes, Linux) is still open.
3. **Every tool reduces Sync to one offset**: `footage_seconds = log_seconds − offset`. They differ only in how the offset gets set:
   - a recorder computes it from wall-clock time (Warcraft Recorder, wowarenalogs, SquadOV, Archon);
   - VOD metadata gives an estimate (Twitch `created_at`, in WCL VOD Review);
   - the user picks one shared moment, then nudges (WCL VOD Review, Vodon Pro, Ekko Chamber).

   This supports the map's settled decision (one manual anchor plus nudge). Twitch metadata could pre-fill that anchor.
4. **No code is directly reusable from C#.** All the WoW tools are TypeScript, PHP or C++, and most use copyleft or restrictive licences. The algorithms are small and easy to rewrite: Sync math, enemy-cast noise filter, multi-POV correlation. The only permissive WoW-specific code is WCL VOD Review (Apache-2.0) and the legacy SquadOV client (MIT). The one C#/Avalonia precedent, SquadOV NEXT (GPL-3.0, Avalonia 0.10, 2022), never got past scaffolding.
5. **Worth stealing for the Enemy-ability lane:** WoWAnalyzer's NPC-cast query and filter. It fetches `begincast`/`cast` from NPC/Boss sources, pairs begin-casts with casts so interrupted casts show, and drops abilities that never damaged a player, unless the caster is a boss. That's a ready answer to "thousands of events, which ones matter".

---

## Sync techniques found

| # | Technique | Who | How the offset is obtained | Precision / caveats |
|---|---|---|---|---|
| S1 | **Cut back into a replay buffer** | Warcraft Recorder | OBS records a rolling buffer all the time. When the log watcher sees `CHALLENGE_MODE_START` it computes `offset = now − logLineDate` and converts the buffer starting that many seconds back. Video t=0 is then key start, and every marker is `logEventDate − activityStartDate`. | Needs the recorder and WoW on the same clock. Log dates are parsed to whole seconds. The combat log is buffered, so an event can reach the file ~20 s late, which is why the buffer exists. |
| S2 | **Wall-clock bookkeeping + explicit conversion functions** | wowarenalogs | Stores `recordingBufferStartWallClockMs` (= stop time − buffer duration) and `recordingCutStartSeconds`. Exposes `combatTimeToVideoTime` and `videoTimeToCombatTime`. | Same clock assumption as S1. The clean two-way API is the bit to copy. |
| S3 | **NTP-corrected timestamps** | SquadOV (legacy) | The client keeps an NTP-adjusted clock and uses it for both VOD start and parsed log lines, so VODs from different machines line up. Seek = `event.time − vod.startTime`. | Only matters when footage and log come from different machines/clocks. |
| S4 | **Platform-metadata estimate** | WCL VOD Review | `offset = (twitch.created_at − report.startTime)/1000 − 4.5 s`. The 4.5 s is a hard-coded latency for Twitch, because stream creation comes before the first encoded frame. The result is labelled *"Timestamp estimate · check alignment"*. YouTube gets no estimate ("YouTube publication time is not recording time"). | Good starting guess for Twitch Footage. Always needs a human check. |
| S5 | **Manual shared-moment anchor + nudge** | WCL VOD Review, Vodon Pro, Ekko Chamber, xivodreview | The user pauses the video at a known moment (fight start) and clicks *Align fight start to current video time*. Then fine-tunes with Earlier/Later in 0.5 s steps, locks it, and it's saved per report+VOD (and shareable in the URL). Vodon Pro stores a `syncTime` per video and derives offsets between videos from it. | Matches Runwind's settled Sync. |
| S6 | **Multi-POV correlation** | Warcraft Recorder, Archon | Groups recordings by an MD5 of category + flavour + result + **sorted combatant names** whose start times are within 60 s. Start time is left out of the hash on purpose because client clocks differ. All POVs then seek to the same second. | Relevant if Runwind ever shows several Footage of one Run. Raider.IO already does the grouping for us. |

---

## Tool by tool

### Warcraft Recorder (aza547/wow-recorder)

- **What it does.** A desktop recorder that "watches the WoW combat log file for interesting events, records them, and presents a user interface in which the recordings can be viewed". It covers M+, raid, arena, BG and manual clips, plus optional cloud sharing. ([README](https://github.com/aza547/wow-recorder/blob/3c0d45e/README.md))
- **Sync (S1).** The class comment in [`Recorder.ts` L68–79](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/main/Recorder.ts#L68-L79) explains the buffer: "the combatlog doesn't write in real time, and we might actually see the ENCOUNTER_START event 20 seconds after it occured in game." The offset is computed in [`LogHandler.ts` L314–319](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/parsing/LogHandler.ts#L314-L319). M+ start is `CHALLENGE_MODE_START`'s date, and the timeline begins with a Trash segment at 0 ([`RetailLogHandler.ts` ~L200–228](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/parsing/RetailLogHandler.ts#L200-L228)). Log dates are parsed to whole seconds, using the TWW timezone suffix when present ([`LogLine.ts` L56–81](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/parsing/LogLine.ts#L56-L81)).
- **Data model.** A Run is a list of `ChallengeModeTimelineSegment {segmentType: Boss|Trash, logStart, logEnd, timestamp(sec from start), encounterId}` ([`keystone.ts`](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/main/keystone.ts)). Trash is one segment per gap between bosses, which is coarser than our Pull. Each video gets a JSON metadata file next to it containing `start` (epoch ms of activity start), `challengeModeTimeline`, `deaths`, `combatants` and `uniqueHash` ([`types.ts` Metadata](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/main/types.ts#L190-L220), [`ChallengeModeDungeon.getMetadata`](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/activitys/ChallengeModeDungeon.ts)).
- **Timeline UI worth stealing.**
  - Boss segments are painted as coloured spans directly on the seek bar via a CSS gradient ([`VideoPlayer.tsx` `markersToLinearGradient` L338](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/renderer/VideoPlayer.tsx#L338); [`getEncounterMarkers`](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/renderer/rendererutils.ts#L240)).
  - Death markers sit on the slider with a tooltip and are configurable as None / Own / All.
  - Playback rates are 0.25–2×.
  - Multi-POV players stay in lock-step (`seekAllPlayers`), with a POV picker.
  - Chat/comments turn `mm:ss` text into clickable seeks ([`VideoChat.tsx` L133](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/renderer/VideoChat.tsx#L133)). That's a cheap pattern for future notes.
  - The drawing overlay uses Excalidraw.
- **Multi-POV (S6).** [`Activity.getUniqueHash` L171](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/activitys/Activity.ts#L171), [`VideoCorrelator.ts`](https://github.com/aza547/wow-recorder/blob/3c0d45e/src/renderer/VideoCorrelator.ts).
- **Stack.** Electron + React (electron-react-boilerplate). Recording goes through [`noobs`](https://github.com/aza547/noobs), the author's native Node binding to a custom libobs fork that adds "replay_buffer to recording". noobs says "Windows is the only supported platform". The README platform table shows Windows: Yes, Mac/Linux: No.
- **License.** GPL-2.0 (repo `LICENSE`). noobs is GPL-2.0 on GitHub (`COPYING`) but listed as `LGPL-2.0` on npm (`registry.npmjs.org/noobs`), and that inconsistency is theirs. **Not reusable from C#.** Copying code would make Runwind GPL. Ideas are free to use.
- **Relevance.** This is the recorder blueprint for later. It also opens a cheap path: a **Warcraft Recorder (or Archon) video plus its JSON could be a local Footage source with automatic Sync**. Its `start` is the key-start wall clock, and WCL gives `report.startTime` as a UNIX timestamp, so the offset is a subtraction. This bears on the map's open question "Local video file as a Footage source". The clock caveat is that the uploader and recorder must run on the same PC.

### Archon App (Archon / Warcraft Logs) + Warcraft Recorder partnership

Source: first-party archon.gg articles, read through Wayback because archon.gg blocks this sandbox.

- **What it does.** The Archon App replaces the Warcraft Logs uploader. In March 2026 it added game recording: "Use the App to record video while you play. Combine these together… Watch back your video alongside a timeline… Reference the Replay Map to pinpoint where allies and enemies moved throughout the fight, even when they're out of view." The same article: "Warcraft Recorder is now part of the Archon Family… Alex, the creator of Warcraft Recorder, is also joining the Archon engineering team". WCR stays "fully supported, free and open source." There's also a cooldown timeline with a "Show Filters" toggle per ability. ([Introducing: Archon App, last updated 2026-03-10](https://web.archive.org/web/20260310220315/https://www.archon.gg/wow/articles/news/introducing-archon-app))
- **Cloud Video (2026-08).** Guild storage. A player icon marks POVs "with their videos synced to the encounter", with a dropdown to swap POV. A new **'Video' tab on the log report**, currently visible to guild members only. It needs the "Archon Video & Warcraft Recorder Patreon", and "our eventual goal is feature parity with Warcraft Recorder". ([Cloud Video Released, updated 2026-08-06](https://web.archive.org/web/20260809064658/https://www.archon.gg/wow/articles/news/archon-app-cloud-video-released); [Archon App: Video (beta), 2026-04-13](https://web.archive.org/web/20260704172713/https://www.archon.gg/wow/articles/help/archon-app-video))
- **Sync.** Not documented publicly. It's recorder-side ("We'll hook it all together for you"), presumably S1-style given the WCR lineage. That's an inference, not verified.
- **Stack / license.** Closed source. OS support isn't stated on pages I could reach. A search snippet mentions an unofficial Linux workaround, unverified.
- **Relevance.** This is the main competitor for recorder + Log on Windows. UI ideas to note: the Replay Map beside the video, the POV icon next to player names, and the video as a tab of the log report.

### wowarenalogs (wowarenalogs/wowarenalogs)

- **What it does.** An arena-focused desktop + web app with its own combat-log parser, an OBS recorder (it uses `noobs`, see [`packages/recorder/README.md`](https://github.com/wowarenalogs/wowarenalogs/blob/fcd8f22/packages/recorder/README.md)), a video player synced to the match, and a 2D PixiJS "CombatReplay".
- **Sync (S2).** [`VideoPlayerContext.tsx` L134–170](https://github.com/wowarenalogs/wowarenalogs/blob/fcd8f22/packages/shared/src/components/CombatReport/CombatVideo/VideoPlayerContext.tsx#L134-L170) defines `combatTimeToVideoTime(t) = (t − recordingBufferStartWallClockMs)/1000 − recordingCutStartSeconds` and its inverse. Buffer start is derived as `stopWallClock − bufferDuration` ([`videoProcessQueue.ts` L77–78](https://github.com/wowarenalogs/wowarenalogs/blob/fcd8f22/packages/recorder/src/videoProcessQueue.ts#L77-L78)). The recorder adds backtrack padding ([`recorder.ts` ~L778–789](https://github.com/wowarenalogs/wowarenalogs/blob/fcd8f22/packages/recorder/src/recorder.ts#L778-L789)).
- **UI.** A "Jump to First Blood" button seeks to the first death −3 s. The range slider is in combat time, not video time. A user-input/state-change event-emitter split sits between controls and player ([`VideoPlayerTimeline.tsx`](https://github.com/wowarenalogs/wowarenalogs/blob/fcd8f22/packages/shared/src/components/CombatReport/CombatVideo/VideoPlayerTimeline.tsx)). That's a close analogue of a player seam.
- **Stack.** Electron 38, Next.js, React, PixiJS.
- **License.** The root `LICENSE` says "WoW Arena Logs and all other code in this repository is licensed under CC BY-NC-ND 4.0". `packages/parser/package.json` declares `"license": "MIT"`. These conflict. **Treat as not reusable** without asking the authors.
- **Relevance.** Copy the idea of a Sync object with two conversion functions as the only way between the two time bases. Showing the slider in Log time while the player runs in Footage time is also a good model for our timeline.

### WCL VOD Review (Koodattu/wcl-vod-review)

- **What it does.** "Simply provide a Warcraft Logs report URL [and] a YouTube or Twitch VOD link". You get an interactive timeline ("one timeline row per NPC ability, with Warcraft Logs spell icons; one compact death row with named, class-colored markers; current video position indicator; zoom and pan"). It has click-to-seek, a searchable event list shared with the timeline, a 3/5/10 s lead-in before an event, notes at video time, and a Markdown debrief export with moment links. Reviews are stored in the browser, with no accounts. ([README](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/README.md)) Created 2025-09, last pushed 2026-11, 0 stars.
- **Sync (S4 + S5).**
  - Auto estimate: [`SuperTimeline.tsx` `getAutoOffset` L121–129](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/frontend/src/components/SuperTimeline.tsx#L121-L129), with Twitch latency 4.5 s set in [`timeline/page.tsx` L289](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/frontend/src/app/timeline/page.tsx#L289).
  - Manual: "Pause the video at the selected fight's start, then align it. Fine-tune with Earlier / Later." ([L971–975](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/frontend/src/components/SuperTimeline.tsx#L971-L975)). The timeline also draws a **"Video" bar and a "WCL" bar that can be dragged against each other** when unlocked, with a Locked/Unlocked toggle.
  - Seeking: `videoTime = reportSeconds − offset`. Events outside the video are refused with "This event falls outside the video. Adjust the sync" ([`page.tsx` L150–165](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/frontend/src/app/timeline/page.tsx#L150-L165)).
- **Event noise.** Tracks only deaths and non-melee casts ([`events.ts`](https://github.com/Koodattu/wcl-vod-review/blob/ea50dd6/frontend/src/lib/events.ts)).
- **Stack.** Next.js 16 / React 19 front end and an Express + MongoDB back end that caches WCL, YouTube Data, Twitch Helix and Battle.net responses. The timeline is drawn on a `<canvas>`, which is relevant to the open "custom-drawn control vs library" question.
- **License.** **Apache-2.0**, so permissive. Logic could be ported to C# with attribution, but there's little worth porting verbatim. The value is in the UX decisions.
- **Relevance.** This is the most direct inspiration for the Replay screen and the Sync flow:
  - the "estimate, then check" labelling;
  - the out-of-range seek message;
  - the lead-in on seek;
  - Fit report / Fit fight zoom buttons;
  - notes plus a Markdown export, which is also a natural input for later AI analysis.

### SquadOV (legacy client + SquadOV NEXT)

- **What it did.** A multi-game recorder and VOD platform, WoW included (arena, raid, dungeon, keystone views), that synced VODs to match data and to friends' VODs. The online-first hosted version was dropped: the NEXT README calls NEXT "an open-source rewrite… offline-first to avoid the heavy financial obligations with an online-first model". The legacy [client](https://github.com/SquadOV/SquadOVClient) (MIT, C++ service + Vue UI) and [server](https://github.com/SquadOV/SquadOVApiServer) are open source. [SquadOV NEXT](https://github.com/SquadOV/SquadOVNext) (GPL-3.0) was an offline-first rewrite in **C# + Avalonia 0.10** (`net6.0-windows`). It stopped in 2022 at scaffolding: settings, libraries and "UnderConstruction" views, with no WoW sync code.
- **Sync (S3).** VOD start and log timestamps both go through an NTP-adjusted clock ([`ntp_client.cpp`](https://github.com/SquadOV/SquadOVClient/blob/91eb091/client_service/shared/shared/time/ntp_client.cpp); [`wow_log_watcher.cpp` ~L149–163](https://github.com/SquadOV/SquadOVClient/blob/91eb091/client_service/game_event_watcher/game_event_watcher/wow/wow_log_watcher.cpp#L149-L163)). The UI seeks with `event.tm − vod.startTime` ([`WowMatch.vue` L385–391](https://github.com/SquadOV/SquadOVClient/blob/91eb091/client_ui/common_web/vue/log/WowMatch.vue#L385-L391)).
- **UI.** `WowTimeline.vue` (per-character stat graphs with a character chooser), `WowMatchEvents.vue` (event list), `WowVodPovPicker.vue`, `WowDeathRecap.vue`.
- **Relevance.** Shows that C#/Avalonia was tried for a game-VOD tool, though not far enough to learn from its code. The MIT C++ log watcher and NTP client are reference material for the recorder.

### WoWAnalyzer

- **What it does.** Analyses Warcraft Logs reports per spec with "relevant metrics and gameplay suggestions" ([README](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99/README.md)). It has M+ support through a **dungeon pull list**: per pull it shows cooldowns, defensives, Bloodlust and deaths ([`DungeonPullList/`](https://github.com/WoWAnalyzer/WoWAnalyzer/tree/313ee99/src/interface/report/DungeonPullList)). It reads WCL's `dungeonPulls` on a fight (`{id, boss, start_time, end_time, name, kill, enemyNPCs}`, [`Fight.ts`](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99/src/parser/core/Fight.ts)), which is exactly our **Pull**.
- **Sync.** None, since it has no video.
- **Timeline UI** ([`Results/Timeline/`](https://github.com/WoWAnalyzer/WoWAnalyzer/tree/313ee99/src/interface/report/Results/Timeline)):
  - lanes are stacked as Enemy casts → Auras → Casts (optionally split into several cast bars) → Cooldowns, with one row per spell and a cooldown bar after each cast;
  - zoom is a single `secondWidth` (px per second, [`Timeline.tsx` L129–131](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99/src/interface/report/Results/Timeline/Timeline.tsx#L129-L131));
  - you pan by dragging (`DragScroll`);
  - time ticks are thinned with `skipInterval`.
- **Enemy-ability filtering.** In [`EnemyCasts.tsx` L279–395](https://github.com/WoWAnalyzer/WoWAnalyzer/blob/313ee99/src/interface/report/Results/Timeline/EnemyCasts.tsx#L279-L395) this is opt-in (a toggle) and lazy-loaded. It:
  - queries WCL with `type in ('begincast','cast') and source.type in ('NPC','Boss') AND ability.id > 1 …`;
  - separately fetches NPC→player damage;
  - groups AoE hits within 300 ms;
  - pairs each `begincast` with its `cast`, so unmatched begin-casts render as interrupted/failed;
  - keeps a cast only if a same-named damage event from that NPC hit a player within 10 s, or it was interrupted, or the source is a boss.

  This maps directly onto our per-ability hide-list. It could give smart defaults for which Enemy abilities start hidden.
- **Stack / license.** React 19 + Vite + TypeScript, **AGPL-3.0**, and it explicitly doesn't accept AI-generated code from unknown contributors (README). **Not reusable as code.** The WCL filter expressions are API usage and worth re-deriving.
- **Relevance.** Healer spec modules and rule-based "suggestions" are prior art for the later AI-analysis direction: a deterministic rule layer whose output an LLM could explain.

### Warcraft Logs (and its own views)

- **Time model.** `Report.startTime`/`endTime` are "a UNIX timestamp representing the timestamp of the first [last] event contained in the report" ([v2 API Report schema, via Wayback](https://web.archive.org/web/20250828204915/https://www.warcraftlogs.com/v2-api-docs/warcraft/report.doc.html)). Fight and event times are milliseconds relative to the report, which is how both WCL VOD Review and WoWAnalyzer use them. So **WCL plus any wall-clock-stamped Footage gives an automatic Sync estimate**.
- **Views.** WCL reports have a positional **Replay** mode. A search snippet of an Icy Veins guide lists "Analyze, Compare, Mechanics, Rankings, and Replay modes", and I couldn't read the WCL help directly. WCL itself only *lists* Twitch streams on rankings, guild and RWF pages: "Warcraft Logs features streams on our Race to World First overview, guild pages, ranking pages, and on our streams page" ([help article, Wayback](https://web.archive.org/web/20260718091728/https://www.archon.gg/wow/articles/help/how-to-add-your-twitch-stream)). Video playback is now the Archon "Video" tab (above).
- **Relevance.** `dungeonPulls` gives our Pull list for free. WCL's spell icon CDN (`assets.rpglogs.com/img/warcraft/abilities/<icon>`, as used by WCL VOD Review) can supply ability icons.

### Raider.IO Mythic+ Replays

- **What it does.** Not video. You "race against past dungeons in real-time via the in-game addon": a selected run's timer, boss splits, trash % and deaths advance alongside your live key, shown green/red ahead/behind. It's powered by Live Tracking through the Raider.IO Desktop Client's combat-log tracking. Closed beta for Patreon from 2023-08-04, with privacy settings for who can replay your runs. ([INTRODUCING: Mythic+ Replays, via Wayback](https://web.archive.org/web/20261109171528/https://raider.io/news/543-introducing-mythic-plus-replays))
- **Sync.** Aligned by key timer (t=0 = key start), which is the same anchor Runwind uses.
- **Relevance.**
  - The **ahead/behind comparison against a reference Run** is a strong later feature idea: compare my Run with a top Run at the same key time.
  - Boss-split times plus trash-% progression are cheap overlays for the Pull lane.
  - **Naming clash:** Raider.IO's "Replay" means a ghost-race in-game. WCL/Archon's "Replay (Map)" means a positional 2D replay, and wowarenalogs has "CombatReplay". Our glossary's **Replay** means Footage + Log in Sync. Worth an `_Avoid_`/disambiguation note via `/domain-modeling`.

### Keystone.guru (now under RaiderIO org)

- **What it does.** M+ route planner on a Leaflet map. "In collaboration with Raider.IO", the **Auto Route Creator** builds routes from live-tracked runs, and there are death/enemy heatmaps ([README](https://github.com/RaiderIO/keystone.guru/blob/156593b/readme.md)). The source has a large combat-log pipeline (`app/Console/Commands/CombatLog/*`: split challenge modes, create dungeon routes, walk graphs and more).
- **API.** It has a public Swagger API (`keystone.guru/api/documentation`). `routes/api.php` has `POST /api/v1/combatlog/route` (scope `combatlog:write`) to create a route from combat-log data. Read endpoints for run segments and observations are limited to `admin|ai_agent` roles ([`routes/api.php`](https://github.com/RaiderIO/keystone.guru/blob/156593b/routes/api.php)).
- **Sync / video.** None.
- **Stack / license.** Laravel/PHP, jQuery, Leaflet. **No licence file**, so all rights reserved. Not reusable as code.
- **Relevance.** Later: a **map panel** showing where each Pull happened, using the Run's route, is the M+ counterpart of Archon's Replay Map. Map tiles aren't in the repo.

### Archon (archon.gg meta site)

The Archon meta/tier-list site aggregates Warcraft Logs data into builds and tier lists, with no video or timeline of a single Run. The useful Archon part is the app covered above.

### Smaller WoW / log-sync items

- **xivodreview** ([k0etsu/xivodreview](https://github.com/k0etsu/xivodreview), AGPL-3.0, Vue): the same idea for FFXIV, an FF Logs report plus a Twitch/YouTube VOD where picking a fight jumps the VOD. Its wishlist reads "multiple povs per report", "cache video and report so I don't get rate-limited". Credited as "inspiration from nnoggie", the MDT author.
- **noodle.tools**: only seen in a search snippet ("Sync raid VODs with Warcraft Logs… paste a YouTube or Twitch URL, optionally tag a player name… multiple player perspectives… clicking any encounter seeks the VOD"). The site blocks this sandbox, so this is **unverified**.
- **LLM log-coach tools** (WowCoach.gg, AskLogs, ParsePal, BrickReport): seen only in search snippets and directory listings. All of them work from logs only, with no video. Unverified, noted only as the AI landscape.

### VOD-review tools from other games / sports

| Tool | What to borrow | Sync | Stack / license |
|---|---|---|---|
| [Vodon Pro](https://github.com/Rodeoclash/vodon-pro) | Multiple synced POVs; frame step; bookmarks; TLDraw drawing; 10–200% speed; presentation mode | S5: each video stores `syncTime`, "the shared moment with the other videos", and offsets are derived ([`Video.ts` L44–54](https://github.com/Rodeoclash/vodon-pro/blob/bb67ffa/src/renderer/services/models/Video.ts#L44-L54)) | Electron, GPL-3.0, author says it's stalled (Electron upgrade) |
| [Ekko Chamber](https://github.com/Replays-lol/Ekko-Chamber) | Sync an external audio file to LoL's Replay API: "Navigate to a memorable moment… Set the audio to the same moment… Click Sync". The sync holds through pause, resume and speed changes | S5 (one anchor), then follows the replay's pause/resume/speed | Electron/TS, no licence |
| [Insights.gg](https://insights.gg) | Timestamps/comments, drawing on frames, live co-review sessions, upload from file or YouTube/Twitch URL (vendor claims, via search snippets) | n/a (manual tagging) | Closed |
| [LongoMatch](https://github.com/samirf/longomatch) (2011 mirror) | Sports tagging: categories become timeline rows, and each tagged play has a "lead and lag time" you adjust frame by frame. Same idea as our lead-in on seek | n/a | **C#**, GTK#, GPL-2.0+ |
| [Kinovea](https://github.com/Kinovea/Kinovea) | Sports video analysis: frame-accurate stepping, keyframes, annotations, side-by-side compare | n/a | **C#** (WinForms), GPL-2.0, active |

---

## Timeline UI patterns worth stealing (ranked)

1. **Two time bases, one conversion seam.** The timeline axis is Log time and the player runs on Footage time. All conversion goes through one Sync object (`ToFootage(logT)`, `ToLog(footageT)`), as in wowarenalogs. Out-of-range seeks give a clear message (WCL VOD Review).
2. **Sync affordances:** an "Align Pull/key start to current video frame" button, Earlier/Later nudges, a Locked/Unlocked toggle, and an *estimate vs confirmed* label (WCL VOD Review). Optionally show draggable "Footage" and "Log" bars so misalignment is visible.
3. **Pulls painted on the seek bar** (WCR gradient), with boss vs trash colours plus death markers and tooltips. Lets you navigate without opening the big timeline.
4. **Lanes:** Enemy abilities (one row per ability, icons) → Tracked players (casts and cooldown bars, WoWAnalyzer style) → deaths row (class colours). Zoom as px-per-second, drag-to-pan, *Fit Run / Fit Pull*.
5. **Enemy-ability defaults** from the WoWAnalyzer filter: hide abilities that never hurt a player, always keep boss casts and interrupted casts. The user's hide-list overrides.
6. **Seek with lead-in** (3/5/10 s before an event), plus "jump to first death −3 s" (wowarenalogs) and next/previous Pull.
7. **Event list ↔ timeline share one filter/search** (WCL VOD Review).
8. **Later:** timestamped notes with `mm:ss` auto-links (WCR chat) and Markdown export (WCL VOD Review); POV picker with an icon next to players who have Footage (Archon); map panel (Archon Replay Map / Keystone.guru); ahead/behind against a reference Run (Raider.IO).

## Reusable code / libraries (from C#)

- **Nothing is drop-in.** Every WoW project here is TS/JS, PHP or C++.
- **Licences, permissive to restrictive:**
  - Apache-2.0: WCL VOD Review.
  - MIT: SquadOV legacy client.
  - LGPL/GPL-2.0: noobs.
  - GPL-2.0: WCR, Kinovea, LongoMatch.
  - GPL-3.0: SquadOV NEXT, Vodon Pro.
  - AGPL-3.0: WoWAnalyzer, xivodreview.
  - CC BY-NC-ND 4.0 vs MIT, conflicting: wowarenalogs.
  - None / all rights reserved: Keystone.guru, Ekko Chamber.
- **What to reuse in practice:** algorithms and API usage, which are small enough to rewrite. That means the Sync math (S1–S6), WCL `filterExpression` strings for NPC casts, `dungeonPulls` for Pulls, the begincast↔cast pairing, the 300 ms AoE grouping, and the WCR multi-POV hash.
- **Recorder libraries:** libobs through noobs is Windows-only Node. A C# recorder would need its own libobs/FFmpeg/PipeWire route, which is out of scope here.

## Relevance to the future recorder and AI analysis

- **Recorder.**
  - The replay-buffer cut (S1) is the proven design. The combat log can lag ~20 s, so you can't start recording when you see the event; you cut back into the buffer.
  - On Windows, WCR and Archon already do this well and for free. Ingesting their recordings and JSON metadata as Footage, with automatic Sync from `start` vs `report.startTime`, may be worth more than writing our own Windows recorder.
  - A Linux recorder would be new territory: no tool here supports Linux.
- **AI analysis.**
  - Useful inputs: WoWAnalyzer-style deterministic rules, the WoWAnalyzer enemy-cast relevance filter, and time-anchored notes with Markdown export.
  - Keystone.guru already has an `ai_agent` API role for combat-log observations.
  - The LLM log coaches I found are log-only. Combining video with log for AI is unclaimed in what I could verify.

---

## Sources that couldn't be reached from the sandbox

Direct fetches returned HTTP 403. Some were "Approval required for <host>", others a Cloudflare block.

`www.archon.gg`, `www.warcraftlogs.com`, `articles.warcraftlogs.com`, `raider.io` / `raiderio.com`, `support.raider.io`, `www.icy-veins.com`, `www.reddit.com`, `old.reddit.com`, `www.warcraftrecorder.com`, `noodle.tools`, `dev.twitch.tv`, `archive.org` (API), `r.jina.ai`.

Workarounds used: GitHub through `gh`/`git clone`, plus `web.archive.org` snapshots for archon.gg, raider.io news and WCL API docs. Wayback started returning 429/403 partway through. Not covered because of this: the WCL help pages on the Replay mode, the Archon FAQ (platforms), noodle.tools, the Reddit threads, and the Twitch Helix `created_at` field definition (taken from WCL VOD Review's code comment instead).

To allow these on this sandbox, the user can run on the host:

```bash
sbx policy allow network --sandbox paseo-2u20ll3z-claude www.archon.gg,www.warcraftlogs.com,articles.warcraftlogs.com,raider.io,raiderio.com,support.raider.io,www.icy-veins.com,www.reddit.com,old.reddit.com,www.warcraftrecorder.com,noodle.tools,dev.twitch.tv
```

(`warcraftlogs.com` and `reddit.com` may still fail behind Cloudflare even when allowed.)
