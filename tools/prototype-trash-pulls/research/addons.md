# How WoW damage-meter addons segment trash, name it, and count damage taken

Prior art for Runwind's trash Pull rules (issue #157). Read from addon Lua source, not write-ups. Dec 2026, patch 12.1.7.

Sources read (shallow clones, exact commits):

| Short | Repo | Commit |
|---|---|---|
| **D** | `Tercioo/Details-Damage-Meter` (TOC Interface 120107) | `fd6b62d9c7e14e09bfbbb9c595ec0ce363196c7a` (2026-12-10) |
| **SK12** | `zarnivoop/skada` (retail 12.x Skada) | `1da7ee7d4144e25384f01bf80b8436e7afc6951c` |
| **SKold** | `nebularg/Skada` (last CLEU-era Skada, 2022) | `46d18d14535295ddb1ad0ae701d2ff675527d330` |
| **R** | `dkpminus/Recount` (a 2017 mirror, CLEU era only; no current Recount source was found on GitHub) | `97d631ad231277a8381342050ac2943e24459618` |
| **WD** | `happenslol/WarpDeplete` | `7ccb693f4ece0023c9bba6dcd401ffb56f1d03e6` |
| **BUI** | `Gethe/wow-ui-source` (Blizzard's own UI and API docs) | `1b7e7107d1f403ecbffa334516e711861f8eb15e` |

Permalink form: `https://github.com/<repo>/blob/<commit>/<path>#L<a>-L<b>`. Paths and lines below are relative to each repo root.

## 0. Network note

`warcraft.wiki.gg` returned "Approval required for warcraft.wiki.gg:443" (policy gate). I did not bypass it. The C_DamageMeter API facts come from Blizzard's own generated API docs in BUI instead (`Interface/AddOns/Blizzard_APIDocumentationGenerated/DamageMeterDocumentation.lua` and `DamageMeterConstantsDocumentation.lua`).

## 1. How a segment starts and ends

### Details!, CLEU era (code still present, no longer registered on 12.x, see section 4)

**Start**
- Details registers `PLAYER_REGEN_DISABLED` and `PLAYER_REGEN_ENABLED` (D `startup.lua:373-374`).
- Combat is not started from `PLAYER_REGEN_DISABLED`. It is started from the first damage event while `not Details.in_combat` (D `core/parser.lua:936-981`, "~startcombat"). The event must not be `SPELL_PERIODIC_DAMAGE`. It must also meet one of:
  - the source is group-affiliated and `UnitAffectingCombat(sourceName)`;
  - the target is group-affiliated and `UnitAffectingCombat(targetName)`;
  - the player is not in a group and the source is group-affiliated.
- Then `Details222.StartCombat(source/target...)` runs (D `core/control.lua:353`).
- A periodic (DoT) event can start a combat only if the source is the player and `Details.last_combat_time + 10 < _tempo`, i.e. the last combat ended more than 10 s ago (`parser.lua:972-978`).
- A blacklist, `spells_cant_start_combat` (`parser.lua:645-657`), stops out-of-combat self damage from opening a segment: Fel Armor 387846, Burning Rush 111400, Undulating Maneuvers 352561, Ignite 12654, and trinket effects 368637, 371070, 401394, 419800, 448744, plus Corruption 146739. The check applies only when `sourceName == Details.playername`. The same spell IDs are not excluded from damage totals.
- `ENCOUNTER_START`: if a non-boss combat is open and either (a) the run is not an M+ run or (b) `mythic_plus.boss_dedicated_segment` is on (default true, `functions/profiles.lua:1687`), the trash segment is closed (`parser.lua:5639-5643`).

**End**
- A 1 s ticker starts with the combat (`functions/util.lua:1945-1951`). Its callback `combatTicker` (`util.lua:1842-1898`) keeps the segment open while any of these is true:
  - zone type is `arena`;
  - `InCombatLockdown()`;
  - `UnitAffectingCombat("player")`;
  - any raid or party member has `UnitAffectingCombat` (`IsInRaid` loops `raidN`, `IsInGroup` loops `partyN` from the Details unit-id cache).
- The first tick where none holds calls `StopCombatTicker()` and `SairDoCombate()` (`util.lua:1894-1898`). There is no extra grace period beyond tick granularity (up to 1 s). One member still in combat holds the segment open.
- A rogue with Vanish up (aura 11327) also holds it open (`util.lua:1884-1893`).
- `PLAYER_REGEN_ENABLED` (`parser.lua:6396-6455`) only stamps `CombatEndedAt`. Solo, it closes at once. In a group it waits 1 s, then runs scheduled after-combat tasks only if nobody is in combat. The ticker owns the actual close.
- Minimum length (`control.lua:783-784`, `functions/profiles.lua:992`): in an instance (zone type is not "none"), a combat shorter than `Details.minimum_combat_time` (default **5 s**) is discarded. Exceptions are when there is no previous segment, or when the zone type is "none". Segment time is `GetCombatTime()` (activity time), not the wall-clock span.

**M+ trash merge**
- Each trash combat in an M+ run is tagged `is_mythic_dungeon` with `SegmentType = TRASH` and `SegmentName = "Trash #" .. MythicPlus.SegmentID` (D `core/control.lua:619-640`).
- `SegmentID` starts at 1 (`functions/mythicdungeon/mythicdungeon.lua:176`) and is incremented once per boss kill (`mythicdungeon.lua:56`). So every trash pull before boss 1 is "Trash #1".
- There is no time-based merge. The merge is **boss-kill driven** (`functions/mythicdungeon/segments.lua:25-105`, `MergeTrashCleanup` at `:108-200`), when `mythic_plus.merge_boss_trash` is on (default true, `profiles.lua:1686`):
  - On `OnBossDefeated`, scan the newest 25 segments (`for i = 1, 25`).
  - Take those that belong to this run (`SegmentID == mythic_dungeon_id`), are type TRASH or BOSSWIPE, and have no `_trashoverallalreadyadded` flag.
  - The first becomes the host, and the others are added with `newCombat = newCombat + pastCombat`. Combat times are summed, deaths are copied, and the merged parts are removed from history.
  - The result is renamed `"<Boss> (trash)"` with `SegmentType = BOSSTRASH`.
  - Start time is `PreviousBossKilledAt` and end is `time() - bossCombatTime`. The boss fight time is deliberately excluded from the trash span (`segments.lua:60-90`).
- A second merge, `MergeSegmentsOnEnd` (`segments.lua:~205+`, not read in detail), builds the whole-run overall segment.

### Skada

**SK12** (12.x): there is no segmentation logic.
- `Skada.lua:1825` has the comment `-- NewSegment removed - with Native API, sessions are managed by WoW`.
- `PLAYER_REGEN_DISABLED` only hides the combat summary (`Skada.lua:1827`).
- Sessions are tracked from `DAMAGE_METER_COMBAT_SESSION_UPDATED(damageType, sessionID)` (`Skada.lua:2230`). They are named `"Combat " .. sessionID` (`NativeAPI.lua:187`).
- `AGENTS.md` states: "Skada now relies on `Skada.NativeAPI` which polls Blizzard's internal session data rather than parsing the `COMBAT_LOG_EVENT_UNFILTERED`", and "the combat log is restricted, so there is no legacy fallback".

**SKold** (rules, CLEU era):
- Start: `PLAYER_REGEN_DISABLED` calls `StartCombat` if no set is open (`Skada.lua:1493-1499`).
- Optional "tentative start" (`:1750-1782`, `:1856-1863`): a dmg event with a raid-flag source or target (periodic damage ignored for the target) opens a provisional set. It must collect **5** module-relevant events within **1 s** (a comment says 3 s, but the code passes `1`), or the set is dropped.
- End: `ScheduleRepeatingTimer("Tick", 1)` (`:1588`). `Tick` ends the segment when `not InCombatLockdown() and not IsRaidInCombat()`, where `IsRaidInCombat` is `UnitAffectingCombat` over `party/raidN` (`:1334-1363`).
- The comment says: "We can not simply rely on PLAYER_REGEN_ENABLED since it is fired if we die and the fight continues."
- `EndSegment` saves a set only if it has a `mobname` and `time() - starttime > 5` (`:1385-1395`), so there is a 5 s floor like Details.

### Recount (R, CLEU era)

- Start: `PutInCombat()` on a damage or heal event where `not FriendlyFire and (source.inGroup or victim.inGroup)` (`Tracker.lua:1405-1411`, `Recount.lua:1806`).
- End: `TimeTick` runs every 1 s (`Recount.lua:2107`) and calls `CheckCombat` (`:1835`). Combat continues while `CheckPartyCombatWithPets()` is true, which is `UnitAffectingCombat` over raid, party, their pets, and the player (`roster.lua:13-40`). Otherwise `LeaveCombat` runs (`:1858`).
- Segments of 3 s or less are not moved to history: `abs(Time - InCombatT) > 3` (`:1876`).

### WarpDeplete (WD, M+ timer; "pull" means forces count only)

- Not a segmenter. Its "current pull" is a set of enemy GUIDs seen via `UNIT_THREAT_LIST_UPDATE` while `InCombatLockdown()`, weighted by MDT enemy-forces counts (`Events.lua:182-208`).
- It is cleared on `PLAYER_REGEN_ENABLED` and `ENCOUNTER_END` (`Events.lua:151-156`, `State.lua:230-236`), i.e. the moment the **player** leaves combat, with no group check.
- The CLEU and threat-list hooks are not registered when `self.Midnight` (`Events.lua:60-63`).

### Blizzard built-in meter (BUI, 12.x)

- The engine is native C++, so segmentation rules are **not readable**.
- Observable surface:
  - `C_DamageMeter.GetAvailableCombatSessions()` returns `{sessionID, name, durationSeconds}`.
  - `Enum.DamageMeterSessionType` is Overall / Current / Expired.
  - `DamageMeterCombineSessionType` has `None / ChallengeMode / Arena / ArenaMultiRound`.
  - The `DAMAGE_METER_COMBAT_SESSION_UPDATED`, `DAMAGE_METER_CURRENT_SESSION_UPDATED` and `DAMAGE_METER_RESET` events exist.
  - The UI menu shows `session.name`, or `DAMAGE_METER_COMBAT_NUMBER:format(sessionID)` if the name is empty, plus ` [duration]` (`Blizzard_DamageMeter/DamageMeterSessionWindow.lua:417-429`).
- The existence of the `ChallengeMode` combine type suggests Blizzard has an M+ whole-run session. This is inferred from the enum name only.

## 2. How a trash segment is named

- **Details, M+**: `"Trash #<SegmentID>"` (see section 1), then `"<BossName> (trash)"` after the merge (`segments.lua:~150`). Display goes through `classCombat:GetCombatName` (`classes/class_combat.lua:576-690`).
- **Details, non-M+ dungeons**:
  - `combat.enemy = combat:FindEnemyName()` (`core/control.lua:677-679`, `classes/class_combat.lua:707-790`).
  - In a party/raid instance, party only when the zone has known boss names, it returns the localized "Trash" string.
  - Otherwise it uses the enemy name by this priority:
    1. the player's most-damaged target (sorted `targets`);
    2. the enemy that did the most damage to the player (`damage_from`);
    3. the same lookups for other group members.
  - If none is found it returns `Details222.Unknown`.
  - Final fallback: `"Fight #N"`.
- **Skada (old)**: `mobname` is the first unfriendly `dstName` hit by an "interesting" source, replaced once by a boss-list NPC (`BossIDs`) if one appears (`Skada.lua:1869-1881`). An encounter name overrides it (`:1918`, `:1934`). It adds a ` (n)` suffix when `setnumber` is on (`:1397-1418`).
- **Recount**: `FightingWho` is the highest-level non-friendly participant, and a level `-1` (boss `??`) wins outright (`Tracker.lua:1566-1585`). The history label is `FightingWho .. " " .. start-end` times (`Fights.lua:21`).
- **Skada 12.x / Blizzard**: `"Combat N"`, or the native name (opaque).

## 3. What counts as damage taken

### Details (D `core/parser.lua`)
- **Source-less damage** is counted. A nil `sourceName` is replaced by `"[*] " .. spellName`, with an empty serial and flags `0xa48` (`:775-787`). Only `not targetName` aborts. So environmental and mechanic damage appears in `damage_from` and `damage_taken`.
- **Environmental damage** is mapped to pseudo-sources ("Falling", "Drowning", "Fatigue", "Fire", "Lava", "Slime") with spell IDs 3-8 and passed to `spell_dmg` (`:5003-5033`).
- **Fully absorbed hits**: `amount = absorbed + amount` happens before accounting (`:1101-1104`). A fully absorbed hit therefore counts at its full pre-absorb size in the non-friendly branch (`:1369`).
- **Overkill** is subtracted from the amount only inside instances (`:1106-1112`).
- **Friendly fire** (`:1281-1320`). Inside an instance it is true when both source (or its owner) and target (or its owner) are group members. It is also true when a "bitfield swap" (mind control) source hits a group member. Exception: target NPC 207341.
  - The FF branch (`:1317-1360`) adds to `friendlyfire_total` and `friendlyfire[target]` and writes a death-log entry flagged `[9] = true`.
  - It adds `damage_taken += amount - absorbed` (`:1357`), so it still counts as damage taken but **not** into group damage-done totals (`_current_total` is not incremented).
  - The non-FF branch adds `damage_taken += amount` and `_current_total[1]` (`:1365-1369`).
  - Self-damage (Burning Rush and similar, group source and group target) therefore lands in the friendly-fire bucket, and the source actor is the one getting `friendlyfire_total`.
- **Spirit Link Totem** (98021) and **Tempered in Battle** (469704) go to `parser:SLT_damage` (`:~1958-2061`). It only writes a death-log row and **adds nothing to damage totals or damage taken**.
- **Light of the Martyr** (196917) goes to `LOTM_damage` (`:1892-1957`). It adds `damage_taken` and friendlyfire to the caster and subtracts the amount from the healer's healing total.
- **`damage_spells_to_ignore`** (`:567-575`) drops entirely: the warlock Soul Link redirect, Grim Batol drake 74040 and 457658, and some raid-only IDs.
- **Blessing of Sacrifice** (6940, and 199448 for the redirect): no match anywhere in D core, so no special handling. It would flow through the generic path (not verified at runtime).
- **Burning Rush** (111400) appears only in the "cannot start combat" list (`:645-657`). It is not excluded from damage.
- Summary: Details **keeps** friendly and self damage in damage taken (labelled friendly fire), **excludes** SLT, and **includes** source-less and environmental damage.

### Skada (old) (SKold `modules/DamageTaken.lua`)
- Registers `SPELL_DAMAGE`, `SPELL_PERIODIC_DAMAGE`, `SPELL_BUILDING_DAMAGE`, `RANGE_DAMAGE` and `SWING_DAMAGE` with `{dst_is_interesting_nopets = true}` (`:305-310`).
- There is **no source filter**, so friendly fire and self damage count.
- Uses `amount` directly, with `absorbed` recorded per spell (`:42-43`). A fully absorbed hit (amount 0) adds 0.
- `ENVIRONMENTAL_DAMAGE` is not registered in this module, so it is not counted.

### Recount (R `Tracker.lua:1447-1452`, `:366-407`)
- The victim always gets `DamageTaken += damage` for any source, friendly fire included.
- `FriendlyFire` (player vs player, same side) only changes where the source's damage-done goes (`FDamage`, `Tracker.lua:1478-1495`).
- Environmental damage is recorded with the source `"Environment"`.
- Absorbs are tracked separately per element (`ElementTakenAbsorb`).

### Blizzard built-in meter (BUI, docs only; engine opaque)
- `Enum.DamageMeterType` has `DamageTaken (7)`, `AvoidableDamageTaken (8)`, `Deaths (9)` and `EnemyDamageTaken (10)`. Each spell entry has `isAvoidable`, `isDeadly`, `overkillAmount` and `creatureName` (`DamageMeterDocumentation.lua:215-227`).
- `Enum.DamageMeterOverrideType` is `Ignore, AllowFriendlyFire, RedirectSourceToOwner, RedirectSourceToAuraCaster, IgnoreForAbsorbSpell` (`DamageMeterConstantsDocumentation.lua`, the `DamageMeterOverrideType` table). Inference: Blizzard excludes friendly fire by default and keeps per-spell override tables for the cases above. The tables' contents were not found in the UI source.
- An `isAvoidable` flag per spell is the closest thing to Runwind's "real mechanic" filter.

## 4. 12.x: do addons still parse the combat log?

- **Details**: no, on 12.x clients.
  - `startup.lua:415-417` registers `COMBAT_LOG_EVENT_UNFILTERED` only `if not detailsFramework.IsAddonApocalypseWow()`.
  - `Libs/DF/fw.lua:260-262` defines `IsAddonApocalypseWow() = buildInfo >= 120000 or IsForeverWow()`.
  - On 12.x it uses `core/parser_nocleu1.lua`. It registers `DAMAGE_METER_COMBAT_SESSION_UPDATED`, `DAMAGE_METER_RESET`, `PLAYER_IN_COMBAT_CHANGED`, `ENCOUNTER_START/END`, `CHALLENGE_MODE_START`, `ADDON_RESTRICTION_STATE_CHANGED` and others (`parser_nocleu1.lua:3249-3264`).
  - It builds a Details combat per Blizzard `sessionID` (`:2703-2730`, `createAndAddSession` at `:272`) and closes the previous session when a newer one appears.
  - The combat ticker is not started on 12.x (`util.lua:1945-1951`).
  - Its M+ info on this path is only start/end timestamps, level and map (`:3615-3628`). I found no trash merge on the 12.x path (not exhaustively verified).
  - Displays map to the native types (`parser_nocleu.lua:13-60`): friendly fire, frags, and spells-taken views are marked "not supported". `AvoidableDamageTaken` is mapped.
- **Skada 12.x**: pure native polling, no CLEU (`AGENTS.md` §2, `NativeAPI.lua`).
- **WarpDeplete**: still uses CLEU `UNIT_DIED`, but is gated off under `self.Midnight` (`Events.lua:60-63`).

## 5. What Runwind could borrow

Every addon ends a segment on "nobody in the group is in combat", checked each second, with a 3-5 s minimum length. That matches Runwind's "lull" rule, but from the file the `UnitAffectingCombat` signal is not available. The nearest file-readable proxy is "no hostile unit being fought" (your prototype rule), and 1 s granularity is the addon norm, so a small N such as 1-2 s of silence is defensible but still an inferred choice. Details' and Skada's start rule also gives a proxy you can read: the first damage event whose source or target is a group member, ignoring periodic damage and a list of out-of-combat self-damage spells (Burning Rush, Fel Armor and trinket bleeds). Runwind should drop those spells before it looks for a Pull start. Details also discards combats shorter than 5 s in dungeons and sums boss-to-boss trash into one "Boss (trash)" group, with the boss fight excluded from the trash span. For names, the closest prior art is Details' "most-damaged enemy by the player, else the enemy that damaged the player the most" (`FindEnemyName`) and Recount's "highest-level non-friendly participant". Both are cheap to compute from the file. For damage taken, Details keeps friendly and self damage but labels it friendly fire. It also excludes Spirit Link Totem and Tempered in Battle, and it keeps source-less and environmental damage under a synthetic `"[*] <spell>"` source. For Spikes that is a ready recipe: drop events where source and target are both party members (the friendly-fire test), drop the SLT and Tempered in Battle spell IDs, keep source-less events, and use pre-absorb amounts (damage plus absorbed). Blessing of Sacrifice has no special handling in Details, so it needs its own rule. The Blizzard meter's per-spell `isAvoidable` flag and its `AllowFriendlyFire` override type hint at a possible later split between "avoidable" and "unavoidable" damage, but the file carries neither.

## 6. Not verified / inferred

- Blizzard's native session start/end rules, session names, and the contents of its override tables (engine is not in the UI source).
- That the `ChallengeMode` combine type produces a single whole-run session (inferred from the enum name).
- Whether Details' 12.x path ever runs the old trash merge (not exhaustively checked).
- `MergeSegmentsOnEnd` internals (`segments.lua` after line ~205) were not read.
- Blessing of Sacrifice handling at runtime (only an absence of code was checked).
- The Skada tentative-start comment says 3 s, but the code passes 1.
- Recount: only a 2017 mirror was read, so current Recount (if any 12.x version exists) may differ.
- MythicDungeonTools was not read. Its "pulls" are user-planned route pulls, not detected combat segments (this is background knowledge, not checked against the source).
- No Blizzard death-recap addon source was read for damage-taken rules.
- `warcraft.wiki.gg` was blocked, so no wiki pages were cited.
