# Open-source WoW combat-log parsers: trash splitting, naming, damage taken

Question: how do open-source projects split M+ trash into Pulls, name them, and classify damage taken? All claims below were read in the project source, cloned on 2026-12-19 (commit SHAs given). Paths are repo-relative. "Inferred" marks anything not read directly.

## Projects checked

| Project | Language | Licence | Splits trash? | Link |
|---|---|---|---|---|
| Shaydera/OpenLogs (`bd46625`) | Rust | AGPL-3.0 (`LICENSE`) | Yes, real combat Pulls from the raw log | https://github.com/Shaydera/OpenLogs |
| chirain1206/keystone-review (`862140f`) | TypeScript | MIT | Yes, "tactical pulls" from the raw log | https://github.com/chirain1206/keystone-review |
| Tercioo/Details-Damage-Meter (`fd6b62d`) | Lua (in-game addon) | `LICENSE` says "All rights reserved" (GitHub: NOASSERTION) | Yes, but from in-game combat flags, not the log file | https://github.com/Tercioo/Details-Damage-Meter |
| Huijting/MidnightHelper (`1bbd338`), `tools/combatlog_guide.py` | Python | MIT | Yes, 60 s quiet gap; reads 12.x logs | https://github.com/Huijting/MidnightHelper |
| frostdev-ops/loothing-parser (`f6c89f7`) | Python | MIT in `pyproject.toml:13`, no LICENSE file | Yes, 5 s gap (young project, low trust) | https://github.com/frostdev-ops/loothing-parser |
| Seriousnes/WowCombatLogParser (`c0959a5`) | C# | Apache-2.0 | Only "all trash between bosses" | https://github.com/Seriousnes/WowCombatLogParser |
| aza547/wow-recorder (`989b926`) | TypeScript | Mixed: `LICENSE` is GPL-2.0 text, `package.json:19` says CC BY-NC | Only "trash between bosses" | https://github.com/aza547/wow-recorder |
| RPGLogs/Uploaders-warcraftlogs | n/a | n/a | Not open source: repo holds only a README | https://github.com/RPGLogs/Uploaders-warcraftlogs |
| math280h/go-wcl (`5b07433`), `schema/schema.graphql` | Go | MIT | Mirror of WCL's GraphQL schema with field descriptions | https://github.com/math280h/go-wcl |

Checked, no trash split (not detailed below): wowarenalogs/wowarenalogs (arena only, licence CC BY-NC-ND 4.0), Ridepad/uwu-logs (Wrath boss splitter, 30 s boss idle timer plus per-boss overrides, `logs_fight_separator.py:55-64`), afotescu/PullWatch (GPL-3.0, boss/keystone recorder), Flarexi/WoWOBSAutoClip (keystone start/end only), ivkoneli/CrowLogs (boss encounters only), Vladinator/WoWCombatLogSplit (splits the file at gaps of hours), WoWAnalyzer (works from the WCL API, no own splitter).

## 1. How trash is split into Pulls

**OpenLogs** (most complete; the only one that ends a Pull on death of everything engaged). `crates/openlogs-index/src/builder.rs:886-910` (`observe_combat`), `combat.rs`.
- Activity = a damage or miss event ("exchange") between a group combatant and an enemy NPC, either direction. `exchange()` at `combat.rs:234`. Group combatant = in-group affiliation flag and (player or pet or guardian), `openlogs-parser/src/event.rs:285`. Enemy NPC = not a player, not in group, NPC-controlled flag, hostile or neutral reaction, `event.rs:292`. So source-less (all-zero GUID) hits do not count as activity.
- Start: the first exchange where the group side is a **player** (a pet alone does not open one), and the enemy is not "spent" (`builder.rs:886-910`, `open_combat` at `:912`). "Spent" = an enemy that already died (remembered 60 s, `DEAD_ENEMY_MEMORY_MICROS`, `model.rs:31`) or a hostile unit of the boss Pull that ended at most 1 s ago (`BOSS_TAIL_MICROS`, `model.rs:25`, `is_spent_enemy` at `builder.rs:945`).
- End, three ways: (a) every engaged enemy has a `UNIT_DIED` (non-unconscious): outcome Kill (`on_death`, `combat.rs:140`); (b) every group player seen is dead: Wipe; (c) more than **10 s** after the last exchange: Ended, cut back to the last exchange (`COMBAT_QUIET_MICROS`, `model.rs:22`; `quiet_since` `combat.rs:162`; `end_quiet_combat` `builder.rs:953`; `finish` `combat.rs:167`).
- New enemies joining mid-Pull are added to the same Pull (`enemies` map, `combat.rs:~60-135`), so a chain-pull stays one Pull until all dead or 10 s quiet. Dead-enemy exchanges in the tail are ignored, which stops a straggler corpse hit keeping the Pull open.
- Bosses: `ENCOUNTER_START` ends the open combat Pull; a combat Pull that began at most 1 s earlier is merged into the boss Pull as a "lead" (`LEAD_MAX_MICROS`, `model.rs:28`; `take_lead`, `builder.rs:~1001`).
- Keys: `CHALLENGE_MODE_START` repeated within 600 s of the last line resumes the same key (`RESUME_MAX_GAP_MICROS`, `model.rs:20`).

**keystone-review** `src/lib/parser/tactical-pulls.ts`. Start rule is "new pack", the same family as your rule (b).
- Per creature GUID, record the first time it appears as source or target of any line (any event type, `touch()`), and its `UNIT_DIED` time. Creatures only. (`buildRun`, lines ~120-165.)
- Sort creatures by first-seen. A new creature starts a new Pull if **either** (i) gap since the previous new creature >= 15 s (`DROP_GAP_MS`, line 59), or (ii) at that moment >= 50 % of the current Pull's creatures are already dead (`NEAR_DEATH_RATIO`, line 61; test at lines 221-227, only deaths up to that instant count). Otherwise it joins the current Pull. Bosses (names from `ENCOUNTER_START`) are always their own Pull (lines ~206-212).
- Pull end = last death if all its creatures died, else end of run (`push`, lines ~182-195).
- The author notes in `docs/TECH-DESIGN.md:87` that WCL's own pulls merge chain-pulls ("combat not interrupted = one pull"). That is the author's claim, not verified against WCL.

**MidnightHelper `combatlog_guide.py`** (a 12.x-aware reader). Trash block = lines outside `ENCOUNTER_*`; a new block starts when more than **60 s** (`QUIET_GAP`, line 34) passed since the last line containing a hostile unit (`last_hostile`, set at line 199; `seg()` at lines 145-157) or the zone changed. Activity = any line with a hostile Creature/Vehicle source or target, `is_enemy` at line 47 (GUID prefix plus hostile flag 0x40). Built for Labyrinth rooms, not for fine Pulls; its comment says one block for four rooms was wrong.

**Details!** (addon, not the log file). Segment = the game's own combat state: `PLAYER_REGEN_ENABLED` ends it at once when solo, otherwise after 1 s if no group member is `UnitAffectingCombat` (`core/parser.lua:6396-6450`). So its Pulls are exactly Blizzard's "in combat" spans. `ENCOUNTER_END` flags bosses (`core/control.lua:~590`). Each segment is later optionally merged into one "Trash" overall per boss (`functions/mythicdungeon/segments.lua:99`, `MergeTrashCleanup`). I did not read where combat starts (`Details222.StartCombat`, `control.lua:353`).

**loothing-parser** `src/segmentation/enhanced.py`. Segment starts at the first "combat event" (types listed at `:424-435`: SWING_DAMAGE, SPELL_DAMAGE, SPELL_HEAL, SPELL_CAST_START/SUCCESS, SPELL_AURA_APPLIED/REMOVED) and ends when the next line arrives more than **5 s** after the last combat event (`combat_timeout`, `:57`; check at `:108-112`). A second detector, `src/models/combat_periods.py:60-100`, uses a 5 s gap (default) over many more suffixes, optionally adaptive (2x median gap, min 1 s). Because heals, casts and aura changes count, party buffs can keep a segment alive (my inference; not tested).

**Seriousnes/WowCombatLogParser** `Models/Encounter/ChallengeModeEncounter.cs:37-77`: everything that is not inside `ENCOUNTER_START..END` goes into one `TrashEncounter`, closed at the next `ENCOUNTER_START` or `CHALLENGE_MODE_END`. No Pull split.

**wow-recorder** `src/parsing/RetailLogHandler.ts`: `CHALLENGE_MODE_START` opens a Trash timeline segment (`:222-228`); `ENCOUNTER_START` closes it and opens a boss segment (`:350-357`); `ENCOUNTER_END` opens a Trash segment (`:401-408`); a final segment shorter than 10 s is dropped (`ChallengeModeDungeon.ts:187`). No gap timer, no per-Pull split; it never infers trash Pulls. The "activity" it records is the whole key.

**Warcraft Logs.** Server-side rule not documented anywhere I could read. What the schema says (go-wcl `schema/schema.graphql:3199-3247` and `:3321-3330`): `ReportDungeonPull` is "a single pull that occurs in a containing dungeon"; `encounterID` 0 means trash; `x`/`y` = "position of the first mob damaged in the pull at the time this damage happens"; `enemyNPCs` lists NPC report id, game id and min/max instance ids. `ReportFight.originalEncounterID`: "some boss fights may be converted to trash fights (encounterID = 0)". Nothing states a timer.

## 2. How a trash segment is named

- **OpenLogs**: the engaged enemy that **took the most damage** from the group; tie goes to the first one engaged (`combat.rs:181-186`, `max_by_key((damage_taken, Reverse(engaged)))`). Damage is `counted_damage` (`combat.rs:285`), which drops support shares and the victim-side melee copy so hits are not double counted. Name is the enemy's name only (no count); `CombatPull.enemy_count` is stored separately.
- **Details!**: in a dungeon or raid instance, trash is labelled with the localized word "Trash" (`classes/class_combat.lua:707-718`, `FindEnemyName`); open world uses the player's **most-damaged target**, falling back to enemies that hit the player most (`:720-760`). M+ segments are `"Trash #" .. SegmentID` (`core/control.lua:638`); the merged per-boss overall is `"<boss> (trash)"` (`segments.lua`, `SegmentName`).
- **loothing-parser**: constant `"Trash Pack"` (`enhanced.py:256`); the other segmenter numbers them `"<dungeon> - Trash (N)"` (`unified_segmenter.py:419-427`).
- **keystone-review**: no name, an index plus the NPC list per Pull (`TacticalPull`, lines 28-40).
- **MidnightHelper**: `"Outside boss fights - <zone> (from HH:MM)"` (`combatlog_guide.py:154`).
- **WCL**: `ReportDungeonPull.name` / `ReportFight.name` are described only as "The name of the fight" (`schema.graphql:3232`, `:3426`). How it is chosen is **not verified**. The only WCL naming claim I found is in a test fixture written by another author using "P1", which is not evidence.

## 3. How damage taken is classified

- **OpenLogs** (the best-documented). Damage Taken counts any hit on the unit, whoever the source: it books `amount + absorbed` per hit (`views/amounts.rs:208`). Overkill is always included for damage taken (`filter.rs:13-14`). A hit a shield swallowed completely is logged as `*_MISSED` with `ABSORB`; OpenLogs treats it as a full hit with `absorbed = amount_missed` (`timeline.rs:30-47`, `dealt_damage`; `views/parts.rs:~228`). Not counted as a distinct hit: Augmentation support shares, the `SWING_DAMAGE_LANDED` copy (unless it is the only one), and `DAMAGE_SPLIT` (`timeline.rs:15-21`, `is_distinct_hit`). Environmental damage is parsed as `DamageVia::Environmental` and kept (`openlogs-parser/src/combat.rs:136-139`). I found **no** friendly-fire, self-damage, Spirit Link or Blessing of Sacrifice rule. Whether `DAMAGE_SPLIT` is the event Spirit Link uses is my inference, not read.
- **Details!** Friendly fire is detected in instances when both source and target are group members (or a pet/guardian of one); mind-controlled units are handled via `bitfield_swap_cache`; one NPC id (207341) is exempt (`core/parser.lua:1281-1315`). Friendly hits go to a separate `friendlyfire_total`, but are **still** added to the target's `damage_taken`, minus absorbed (`:1356-1357`). Non-friendly damage adds `amount` to `damage_taken` (`:~1366`). Environmental damage (Falling, Lava, ...) is routed through the normal spell path with a localized pseudo-source name and spell ids 3-8 (`parser.lua:5003-5026`). No special handling of Spirit Link or Blessing of Sacrifice found in the parts I read.
- **MidnightHelper**: only counts damage with an **enemy source** (Creature/Vehicle GUID with the hostile flag, not a summon of a friendly unit): `if not enemy_src: continue` (`combatlog_guide.py:257`), then `SPELL_DAMAGE`, `SPELL_PERIODIC_DAMAGE`, `RANGE_DAMAGE` and swings on a player (`:270`). That excludes self-damage, party-sourced damage and source-less damage by construction. `SPELL_ABSORBED` is used only for enemy-side shields (`:227`), so fully absorbed hits on players are not counted.
- **loothing-parser**: counts every `*_DAMAGE` with a Player destination as damage taken, no filter (`unified_segmenter.py:~160-175`, `aggregator.py:81-83`).
- **WCL**: `DamageTaken` is just "Damage taken." in the schema (`schema.graphql:1101`); `hostilityType` Friendlies/Enemies picks the side of the unit. Its real filtering (self, Spirit Link, Sacrifice, source-less) is **not verified**: the help pages are behind a Cloudflare challenge from this sandbox.

## Could not verify

- warcraftlogs.com and archon.gg (help articles, API docs, uploader docs): HTTP 403 from a Cloudflare challenge (not a sandbox policy block). `forums.combatlogforums.com`: blocked pending sandbox approval. The WCL GraphQL endpoint returned 401 with `$WCL_TOKEN`, so schema introspection from the source was not possible; the go-wcl mirror is a third-party copy of it (date of dump unknown).
- WCL's actual trash splitting timer, trash naming and damage-taken filtering.
- Details! combat start path and whether its merged M+ segments follow the same rule as plain ones.
- Behaviour of any of these on 12.1.7 logs: only MidnightHelper claims to read 12.x logs (`combatlog_guide.py:6-13`, its own measurements).
- Nobody ran these parsers; everything is from reading the code.

## What Runwind could borrow

OpenLogs' rule is the closest to what you need and removes the unnatural N: a Pull opens on the first group-player/enemy-NPC damage or miss exchange, absorbs every enemy touched afterward, and ends when every engaged enemy has a `UNIT_DIED`; the 10 s quiet timer is only a fallback for pulls that end by leaving, resetting or dying. Add its "spent enemy" memory (60 s) so corpse hits do not open a new Pull, and its boss merge (1 s lead, 1 s tail). Combine it with keystone-review's 50 %-dead trigger if you want to split chain pulls where the first pack is nearly dead (the author says this separates what WCL merges, unverified). For names, take the enemy with the most damage taken (OpenLogs) and fall back to a count or "Trash #N" (Details!) when none is found. For Spikes, the cleanest reference is MidnightHelper's enemy-source filter (hostile Creature/Vehicle GUID with the hostile flag), which already drops Burning Rush, Fel Armor, trinkets, Sacrifice and Spirit Link; it also drops source-less mechanics, so add a second class for hits with a zero-GUID source and an environmental or known-mechanic spell, and decide separately whether fully absorbed hits count (OpenLogs does count them as full hits via `ABSORB` misses). Treat Details!' split of friendly-fire into its own bucket as a model for reporting, not exclusion. Licences: OpenLogs is AGPL-3.0 and Details! is all rights reserved, so learn from them only; MidnightHelper and keystone-review are MIT.

## Follow-up: Warcraft Logs forums and warcraft.wiki.gg (2026-12-19)

Read through WebFetch/WebSearch after `forums.combatlogforums.com` and `warcraft.wiki.gg` were allowed. `articles.warcraftlogs.com` (help articles) still returns 403 (Cloudflare); not bypassed. Forum pages show staff by name only; I treat Kihra as WCL staff (inference: replies as the official support voice, no role badge shown in the extract).

### Warcraft Logs: trash splitting is not published

I found no post, FAQ or help text giving a gap timer, a death rule, a combat-state rule, a distance rule or a merge rule for trash fights. Searches over the forum for timers returned nothing. Everything below is indirect.

- Kihra, 2020-01-10 03:00, "Logs not showing all trash kills": "Note the title of trash fights is just a mob involved in the fight." (the fetch summary adds that it does not mean that mob is the only one in the fight). https://forums.combatlogforums.com/t/logs-not-showing-all-trash-kills/8962 . This is the only naming statement. It says the title is one mob in the fight, not which one or why (so "most damage taken" is neither confirmed nor contradicted).
- Kihra, 2020-07-24, "Boss Encounters not separating from trash": "You need to be logging before you put in the keystone." https://forums.combatlogforums.com/t/boss-encounters-not-separating-from-trash/10223 . Implies WCL needs the `CHALLENGE_MODE_START` line to treat a dungeon as one M+ run (inference).
- Kihra, 2021-01-19 05:58, "Trash Only Log View?": "Click the "Trash Fights" bar in the overview." https://forums.combatlogforums.com/t/trash-only-log-view/11106 . Trash fights are a first-class category in the UI.
- Azrael, 2024-11-14, "Logs not parsing correctly?": a user's M+ log marked everything as trash except the last pull; the reply blamed an addon interfering with logging ("Some AddOn is interfering with the logging process"); the fix was replacing an auto-logger. https://forums.combatlogforums.com/t/logs-not-parsing-correctly/15917 . Shows per-pull fights exist for M+ and depend on a clean log start, nothing on the rule.
- WCL scripting help, via a search snippet only (page itself 403): trash fights have encounter id 0. Matches go-wcl's `encounterID` 0 = trash (see section 1).
- Not WCL-staff, so weak: threads report a kill split into two attempts when a block of time is missing from the log, and a wipe merged with the next pull when `ENCOUNTER_END` is missing ("Wipe combined with regular pull", https://forums.combatlogforums.com/t/wipe-combined-with-regular-pull/12535 , not opened, from snippet). Boss fights come from `ENCOUNTER_START`/`ENCOUNTER_END` (inference from those reports).

Conclusion: WCL's trash Pull rule stays **unverified**. The keystone-review author's "combat not interrupted = one pull" claim is still unconfirmed. Our decided rule (15 s first-touch gap, half dead, under 5 s joins previous, name by most damage) is neither confirmed nor contradicted. Only the naming claim is partly consistent: WCL names a trash fight after one involved mob.

### warcraft.wiki.gg `COMBAT_LOG_EVENT`

Source: https://warcraft.wiki.gg/wiki/COMBAT_LOG_EVENT (fetched 2026-12-19; the fetch tool summarises pages, so the quotes are the tool's extracts, not byte-exact).

- Layout statement: "There can be up to 39 parameters, in order: 9 base params (subevent, source and dest unit); 0 to 3 prefix params (spell/environmental); 17 advanced params; 0 to 10 suffix params." So the wiki puts **prefix, then advanced block, then suffix**. The `ENVIRONMENTAL` prefix is one param, `environmentalType` (values Drowning, Falling, Fatigue, Fire, Lava, Slime; proper-case strings since 5.0.4), with no special note.
- `_MISSED` suffix order: `missType`, `isOffHand`, `amountMissed`, `critical`. Example: `SWING_MISSED` ends `"ABSORB", false, 13, false`. Miss types: ABSORB, BLOCK, DEFLECT, DODGE, EVADE, IMMUNE, MISS, PARRY, REFLECT, RESIST.
- `SPELL_ABSORBED` fires alongside the ABSORB miss and carries the same amount (inference from the page: the extract says it "fires alongside"; I did not verify it in a log).
- Midnight: patch history 12.0.0 (2026-01-20): "No longer accessible to AddOns." Registering `COMBAT_LOG_EVENT` raises `ADDON_ACTION_FORBIDDEN`. The page says nothing about payload changes. The patch page https://warcraft.wiki.gg/wiki/Patch_12.0.0/API_changes (first 100k of 186k characters read) says: "COMBAT_LOG_EVENT and COMBAT_LOG_EVENT_UNFILTERED will error when trying to register them"; adds `C_CombatLog` (`IsCombatLogRestricted`, `SetMessageLimit`, `SetEntryRetentionTime`, ...), `C_DamageMeter` and secret values. This concerns addons only, not the `WoWCombatLog.txt` file.

### Comparison with our field positions

- **Advanced block size: the wiki says 17, our note says 19.** The extract lists indexes 1 to 17 (`infoGUID` to `level`). Our reading of 12.1.7 lines counts 19. Possibly the wiki is stale or 12.x added two fields (inference); the wiki cannot settle it. Check against the real 12.1.7 line before using the number.
- **Environmental type position: contradicts or is silent.** The wiki's documented order puts `environmentalType` in the prefix, i.e. BEFORE the advanced block, with no 12.x exception noted. Our reading of real 12.1.7 lines has it AFTER the 19-field block. Wiki is a generic schema; the raw file is what we parse. Keep our observed position, but treat it as a deviation worth a test fixture line, and do not cite the wiki for it.
- **`_MISSED` positions: consistent in order.** The wiki's suffix order `missType, isOffHand, amountMissed, critical` gives amountMissed = missType + 2, as in our readings (SWING 8 and 10, SPELL 11 and 13, SPELL = SWING + 3 prefix params). The wiki cannot confirm the absolute positions: its extract does not say whether `_MISSED` lines carry the advanced block (they do not in the game's own docs, inference), and I could not see the full example lines (truncated by the fetch tool).
