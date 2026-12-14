# The game's own combat log: what it gives and how it behaves while you play

Research for [#139](https://github.com/arteven/runwind/issues/139), part of the recorder map [#137](https://github.com/arteven/runwind/issues/137). Researched on 2026-12-14.

**Question.** Can `WoWCombatLog.txt` drive the recorder and feed a Replay, on the current retail patch?

**Retail patch.** 12.1.7, build 71423 ([Blizzard UI source mirror, `live`](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/version.txt)).

## Answer in brief

- **Yes, for both jobs, with gaps.** The file still carries full combat data in Midnight and in Mythic+. The restrictions are on what addons can read, not on the file.
- **Driving the recorder:** `CHALLENGE_MODE_START` and `CHALLENGE_MODE_END` reach disk within about a second. **An abandoned key writes no line at all**, so stopping needs fallbacks. Most other lines arrive late, in batches.
- **Logging** is off until something turns it on. An addon can still do that (`LoggingCombat(true)`), and can set Advanced Combat Logging.
- **Feeding a Replay:** casts, damage with health after, deaths, auras, interrupts, dispels, resources and the roster are there. **Missing:** trash Pulls, spell icons, who is a boss, what killed a player, and the dungeon's timer.

## Evidence and its limits

No log from the user's machine was read ([#140](https://github.com/arteven/runwind/issues/140) asks for one). Nothing was run in the game. Claims rest on, strongest first:

| Mark | Source |
|---|---|
| **B** | Blizzard's own UI code and generated API documentation, in the [mirror above](https://github.com/Gethe/wow-ui-source/tree/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32). |
| **L** | Real log lines published by other projects: [linux-wow-recorder's anonymised fixtures](https://github.com/Visner-org/linux-wow-recorder/tree/824143afa7aff69a63acaf413a2fe4521552856b/tests/fixtures/logs) (27 key starts and 28 completed keys, September to November 2026, cut down to a few event types), [a 12.1.5 key excerpt](https://github.com/garethmsuarez/wowcoach/blob/557061c867e217c4dc309ef4ae0ba38e65012d29/crates/core/tests/fixtures/den-of-nalorakk-excerpt.txt), [wow-recorder's test logs](https://github.com/aza547/wow-recorder/tree/20aa7efd8d724e340faa922db7d3c86006d880cc/tests/logs/retail) (some spliced by hand; the 2026 ones used here are single raid pulls), and diagnostic logs that users attached to [wow-recorder's issues](https://github.com/aza547/wow-recorder/issues) (analysed in a scratch folder, nothing copied here). |
| **S** | Source and notes of open-source tools: [wow-recorder](https://github.com/aza547/wow-recorder/tree/20aa7efd8d724e340faa922db7d3c86006d880cc) (Windows; read for behaviour only), [linux-wow-recorder](https://github.com/Visner-org/linux-wow-recorder/tree/824143afa7aff69a63acaf413a2fe4521552856b), [wowdps's format notes](https://github.com/kriswill/wowdps/blob/b8f5981644916de318fc35708d3570dcdd18081c/crates/core/fixtures/FORMAT-NOTES.md), [SimpleCombatLogger](https://github.com/csutcliff/SimpleCombatLogger/tree/d699b51d79c42f83db36a4db566cc7292f69d2c7). |
| **P** | Press. |

Warcraft Wiki and Blizzard's news, forum and support sites were not read: the research sandbox's network policy blocked them.

## Where the file is and how it is named

- `World of Warcraft/_retail_/Logs/WoWCombatLog-MMDDYY_HHMMSS.txt`, named after when it was opened (L: [an attached log](https://github.com/aza547/wow-recorder/issues/750) named `101225_101322` starts at 10:13:22 on 10/12/2025).
- Under Lutris the folder is inside the prefix, for example `~/Games/battlenet/drive_c/Program Files (x86)/World of Warcraft/_retail_/Logs` (S: [linux-wow-recorder user guide](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/user-guide.md)).
- A watcher should follow every `WoWCombatLog*.txt` in the folder, read only up to the last newline (a write can end mid-line) and accept `\r\n` (S: wow-recorder's `CombatLogWatcher`). Other tools may move old logs into subfolders (S: linux-wow-recorder searches them).
- The game never deletes logs. Expect tens of MB a key (L: 35 MB for a 19-minute key with advanced logging, patch 10.2.5).

## How soon lines reach disk

The game buffers. Since patch 10.2 it no longer writes each line as it happens (P: [Wowhead, on the 10.2 test realm](https://www.wowhead.com/news/combat-log-changes-with-patch-10-2-measures-to-prevent-out-of-game-overlays-335813): "only writes it to the file once combat ends"). Live behaviour is chunkier than that: linux-wow-recorder measured lines up to 75 s old and writes up to 33 s apart mid-fight (S/L: [development notes](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/development.md#desktop-app-notes), measured 2026-10-26 on Linux).

The key and boss markers are different. wow-recorder's diagnostic log stamps the moment it handled a line beside the line's own time. Taking the attached logs dated March to November 2026 (L, Windows):

| Line | Samples | Median delay | 90th percentile | Worst |
|---|---|---|---|---|
| `CHALLENGE_MODE_START` | 23 | 0.01 s | 0.4 s | 0.6 s |
| `CHALLENGE_MODE_END` | 30 | 0.02 s | 0.4 s | 0.6 s |
| `ENCOUNTER_START` | 63 | 0.1 s | 0.5 s | 1.1 s |
| `ENCOUNTER_END` | 65 | 0.2 s | 0.6 s | 0.9 s |
| `ZONE_CHANGE` | 123 | 14 s | 4 min | 5 min |

So key and boss lines appear to flush the buffer; a zone change does not. Older logs in the same set (2025) have worse outliers for `ENCOUNTER_START` (227 s) and `ENCOUNTER_END` (17 s), so no delay is guaranteed.

What follows for the recorder (inference):

- Start on `CHALLENGE_MODE_START`, keeping a replay buffer of a minute or so to cut back into (wow-recorder's default is 60 s).
- Stop on `CHALLENGE_MODE_END`. Writes are sequential, so the whole key should be on disk by then. Parsers should still order by timestamp.
- Do not rely on `ZONE_CHANGE` to notice that the player left, and do not expect a live view of the fight.
- A crash or reload can lose whatever was still buffered (P: the same Wowhead article).

## Turning logging on

- `/combatlog` toggles `LoggingCombat()` (B: [`SlashCommands.lua`](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/Interface/AddOns/Blizzard_ChatFrameBase/Shared/SlashCommands.lua)). `C_ChatInfo.IsLoggingCombat()` returns both "enabled" and "advanced" (B).
- Advanced Combat Logging is the `advancedCombatLogging` CVar, a tick box under System > Network (B: [`Network.lua`](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/Interface/AddOns/Blizzard_SettingsDefinitions_Shared/Network.lua)). Runwind can read it from `_retail_/WTF/Config.wtf` (`SET advancedCombatLogging "1"`), as wow-recorder does (S). The game may write that file late.
- Each file header states it: `COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.5,PROJECT_ID,1` (L). One project saw advanced fields under a header saying `0`, so check the lines, not only the header (S: [yeetcraft-companion](https://github.com/Nikolaj-Hvitfeldt/yeetcraft-companion/blob/bf3ec58e54592d56f94bbd42c057bce4588c03c0/docs/COMBAT_LOG_CAPABILITIES.md#evidence-log)).

**Addons under Midnight.** `COMBAT_LOG_EVENT_UNFILTERED` is marked restricted, and one restriction type is "active and incomplete challenge mode" (B: `CombatLogDocumentation.lua`, `RestrictedActionsConstantsDocumentation.lua`). That is about addons reading combat. Turning logging on is not marked restricted, and maintained addons still do it:

- SimpleCombatLogger 1.6.16 (declares 12.1.7) calls `LoggingCombat(true)` on entering instances and offers to set the CVar (S).
- linux-wow-recorder's addon (declares 12.1.5) also calls both from `CHALLENGE_MODE_START` and `ENCOUNTER_START` (S: [its Lua](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/src/linux_wow_recorder/addon/LinuxWoWRecorder/LinuxWoWRecorder.lua)).

**A known trap.** Zone-based loggers can miss a key: you zone in before the dungeon has a difficulty, and inserting the keystone changes no zone. linux-wow-recorder therefore also turns logging on when the keystone slot opens (`CHALLENGE_MODE_KEYSTONE_RECEPTABLE_OPEN`) (S: [user guide](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/user-guide.md#the-wow-addon)). A key logged late has no `START` line at all.

## The key lines

Real lines (L, names of players never appear in these):

```
9/23/2026 13:00:53.143-7  CHALLENGE_MODE_END,1762,0,0,0,0.000000,0.000000
9/23/2026 13:00:53.394-7  CHALLENGE_MODE_START,"Kings' Rest",1762,249,13,[9,10,147]
...
9/23/2026 13:34:38.805-7  CHALLENGE_MODE_END,1762,1,13,2151736,316.747437,2983.405762
```

- `START`: dungeon name, instance map ID, challenge-mode map ID, key level, affix IDs.
- `END`: instance map ID, success, key level, total time in ms (death penalties included), then two decimals that behave like the run's rating and the logging player's overall rating (inference; [one project reads them as timer values](https://github.com/Nikolaj-Hvitfeldt/yeetcraft-companion/blob/bf3ec58e54592d56f94bbd42c057bce4588c03c0/docs/COMBAT_LOG_FORMAT_V22.md#challenge_mode_end), which these numbers do not fit).
- **A zeroed `END` comes just before every `START`** (all 27 starts in the fixtures). It must be ignored as an ending of the new key.
- `success` is 1 for a completed key, over time included (S: [yeetcraft-companion's evidence log](https://github.com/Nikolaj-Hvitfeldt/yeetcraft-companion/blob/bf3ec58e54592d56f94bbd42c057bce4588c03c0/docs/COMBAT_LOG_CAPABILITIES.md)). The log gives no time limit, so timed or over time needs a timer table per challenge-mode map.
- Right after `START` come five `COMBATANT_INFO` lines with the same timestamp (L: 12.1.5), and again at every `ENCOUNTER_START`.

**Against the countdown.** In 9 of those completed keys, the ones with no counted death, `END time - START time - total time` is 8.1 to 8.8 s. So the official timer starts at most about 8 s after the `START` line. Runwind assumes Key start is 9 s after Warcraft Logs' `dungeonstart`; whether the `START` line is that same instant is not established. It needs one key with video and a Warcraft Logs upload.

## Abandon, leaving, disconnect, reload, crash

| What happens | What the log shows | Evidence |
|---|---|---|
| Abandoned (walking away, or a vote) | **Nothing** when it happens. A zeroed `END` only when the next keystone goes in or the dungeon is reset. | L: [abandoned key, 11.2.5](https://github.com/aza547/wow-recorder/issues/750); [a key left and restarted, 12.x](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/tests/fixtures/logs/WoWCombatLog-100826_185919.txt) (`START` 19:00:29, no `END` until the zeroed one at 19:03:19). No `END` with success 0 and a non-zero level appeared among 33 completed and 45 zeroed `END`s there. |
| Leave the instance and come back | `ZONE_CHANGE` out and in, then `CHALLENGE_MODE_START` again with no `END` between. | L: [2023 log](https://github.com/aza547/wow-recorder/issues/408); S: wow-recorder ignores the second `START`. |
| Disconnect or crash, then return | The log stops; on return the same `START` is announced again, no zeroed `END` first. | S: [linux-wow-recorder](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/tests/test_combatlog.py), "seen in a real log". Single report. |
| `/reload` | Unknown. Buffered lines may be lost. | P |

So a repeated `START` with the same dungeon and level and no `END` between is the same key. What the others do to end an open key:

- wow-recorder: `END`, or 10 minutes with no new log data, or WoW closing.
- linux-wow-recorder: `END`, or the next key's zeroed `END`, dated back to when the player left the instance.

`success=0` in the zeroed form, or no `END` at all, both mean "not completed". Runwind's `RunResult` has no case for that today.

## Lines, timestamps, time zone

`M/D/YYYY HH:MM:SS.fff±H`, two spaces, then comma-separated fields with quoted strings (quoted names contain commas).

- The suffix is the UTC offset in hours. **A positive offset has no plus sign**: `18:39:54.4832` is .483 at UTC+2, and `.247-5` is .247 at UTC-5 (L: attached logs, where the diagnostic log's own clock agrees to about 10 ms). A parser that requires a sign, or reads four decimals, is wrong east of Greenwich.
- Fractional offsets exist for half-hour zones (S). With the offset, a daylight-saving change mid-key is unambiguous; [wow-recorder broke on this](https://github.com/aza547/wow-recorder/pull/924) when it read local time.
- The same agreement suggests the stamps come from the computer's clock, so Footage recorded on this machine can be Synced by wall clock. To confirm under Wine.

## Against Runwind's combat event model

Compared with [`CombatEvents`](../../src/Core/Replay/CombatEvents.cs) and [`WarcraftLogsLogParser`](../../src/Core/WarcraftLogs/WarcraftLogsLogParser.cs).

A unit is `GUID, "name", flags, raid flags`, source then destination. Flags say who is mine, party, hostile, player, pet. Player names are `Name-Realm-Region`; creature GUIDs hold the NPC ID and a per-spawn ID. With advanced logging, many lines carry a block for one unit: current and maximum health, power type, current and maximum power, position, map (19 fields; which unit depends on the event, [census](https://github.com/kriswill/wowdps/blob/b8f5981644916de318fc35708d3570dcdd18081c/crates/core/fixtures/FORMAT-NOTES.md#which-unit-the-advanced-block-describes---attribution-critical)).

| Model | From the local log | Gap or work |
|---|---|---|
| `End`, `LogTime` zero | `START` to `END` times | Zero must be matched to WCL's `dungeonstart` (above). With no `END`, use the last line of the key. |
| `Zone` | `START` instance map ID | None expected. |
| Boss `Pulls` | `ENCOUNTER_START`/`END`: ID, name, success | None. |
| **Trash `Pulls`** | **Nothing** | Derive from who fought whom and the quiet gaps. Warcraft Logs' `dungeonPulls` is its own server-side work. Biggest gap. |
| `Pull.Actors` | NPC ID from creature GUIDs | Local ids must be assigned. |
| `Players` | `Player-` GUIDs and names | Split `Name-Realm-Region`; the model matches the roster by bare name. |
| `MaxHitPoints` | advanced block | Needs advanced logging. |
| `Hits` | damage lines whose block describes the player: `SPELL_DAMAGE`, periodic, range, `SWING_DAMAGE_LANDED`, environmental, `DAMAGE_SPLIT` | Health is after the hit (L: 25 of 27 killing blows on players read 0). Needs advanced logging. |
| `Damage` | the same lines, amount plus absorbed; fully absorbed hits are `SPELL_MISSED ... ABSORB` | Do not count `SWING_DAMAGE` and `_LANDED` twice, nor add `SPELL_ABSORBED` or `_SUPPORT` lines. The amount seems to include overkill: compare with WCL. |
| `Deaths` | `UNIT_DIED` | **No killer or ability**: take the player's last damage line, preferring one with overkill. Skip `unconsciousOnDeath=1` (Feign Death). |
| `EnemyCasts` | `SPELL_CAST_START` and `_SUCCESS` from hostile NPCs, `SPELL_INTERRUPT` | A started cast has no target until it succeeds. Spawn IDs tell copies apart. |
| **`ByBoss`** | **No flag** | NPC list from game data (MDT), or match encounter names (unreliable). |
| `PlayerCasts` | the same from players; `SPELL_EMPOWER_*` for Evokers | Pair start and success for the cast time. |
| `InterruptsAndDispels` | `SPELL_INTERRUPT`, `SPELL_DISPEL`, `SPELL_STOLEN` | Pet owners from `SPELL_SUMMON` or the block's owner GUID; a pet out before logging began may be unknown. |
| `Buffs`, `Debuffs`, `DebuffApplications` | `SPELL_AURA_APPLIED`, `_REMOVED`, `_APPLIED_DOSE` | Auras already up are only in `COMBATANT_INFO`'s list. |
| `Resources` (mana) | power fields on `SPELL_CAST_SUCCESS` | Reports the pool before the cost is paid (S). Check against WCL. |
| **`Icons`** | **None** | Need spell-to-icon from game data; `GameSpell` has no icon today. |
| ability and actor names | on every line | None. |

Heals (`SPELL_HEAL`, with overheal and health after) are there too. Runwind reads no heal stream today.

**What Raider.IO gives now and the log must** ([`RunFacts`](../../src/Core/Runs/RunFacts.cs)):

| Fact | From the log |
|---|---|
| Dungeon, level, map ID, affixes | `START` |
| Completed at, clear time | `END` |
| Timer, upgrades | **Not in the log**: a table per challenge-mode map, or game data |
| Roster: spec, class, role | `COMBATANT_INFO`: the last number before the first `[` is the spec ID. It has no name; join by GUID with a unit line. Class and role follow from the spec. |
| Region, realm | the player name's suffix |
| Logger | the unit flagged "mine" |
| Run identity | Runwind's `RunId` and the glossary define a Run by Raider.IO. A recorded Run needs its own. |

The log also has what Runwind may want later: positions, talents and gear.

## Biggest risks

1. **No trash Pulls.** The Replay's timeline is built around them.
2. **No end line on abandon,** and leaving shows up minutes late. The recorder needs silence and process-exit fallbacks.
3. **Logging not on,** or on too late: no `START`, so nothing to start recording.
4. **The format is undocumented and moves with patches.** 12.x added fields; record `COMBAT_LOG_VERSION` and `BUILD_VERSION` and warn on an unknown one.
5. **One viewpoint.** Only what the client logs; whether far or dead-and-released players' events are missing was not established.
6. **Private data.** The log holds other players' names: never commit one.

## To check against a real log (#140)

Ask for, ideally in one session: a completed key, an abandoned key, a `/reload` mid-key, a game restart mid-key; note the wall-clock time of each, and upload the log to Warcraft Logs.

1. Flush delay under Lutris, for `START`, `END` and mid-fight lines. Run this beside the game once logging is on (it prints only key, boss and zone lines, which name no player):

   ```bash
   cd "<...>/World of Warcraft/_retail_/Logs"
   tail -n0 -F "$(ls -t WoWCombatLog*.txt | head -1)" |
     grep --line-buffered -E '  (CHALLENGE_MODE|ENCOUNTER|ZONE_CHANGE)' |
     while IFS= read -r line; do echo "$(date '+%H:%M:%S.%3N') | $line"; done
   ```
2. Timestamp offset form and agreement with the Linux clock.
3. `START` time against WCL's fight start and against the countdown on video.
4. Whether abandon writes anything; what `/reload`, disconnect and restart write, and whether they open a new file.
5. Whether `/combatlog` off and on appends or opens a new file, and whether logging survives a reload or relog.
6. Whether an addon's `LoggingCombat(true)` works at keystone insertion.
7. `COMBATANT_INFO` at key start for all five players, and with advanced logging off.
8. Against WCL: damage and overkill, absorbs, mana, deaths (including any real death flagged unconscious), casts, and the Pulls a simple rule derives.
