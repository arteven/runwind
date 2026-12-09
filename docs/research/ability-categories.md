# Ability categories from game data and addons

Task ticket [#17](https://github.com/arteven/runwind/issues/17), part of the map [#1](https://github.com/arteven/runwind/issues/1). Researched on 2026-12-09.

Warcraft Logs gives an ability only an id, name and icon. This file looks for **automatic** sources for three kinds of category:

1. **Player abilities, per spec:** personal defensive, external, healing cooldown, plus the cooldown length.
2. **Debuffs:** dispel type.
3. **Enemy abilities:** which trash and boss casts are dangerous or key, for the current Mythic+ season.

It also answers a side check: do `DamageTaken` events carry the victim's `hitPoints`?

**Method.** I downloaded each addon's source from GitHub at the commits below and read the data files. I then joined their spell ids against the real events of sample Run A (Den of Nalorakk +24, report `CX2H3BzaRfc6gykG`, fight 6). That gave coverage numbers measured on a real Run, not guessed. The scripts and their output are in [`fixtures/ability-categories/`](fixtures/ability-categories/). The scripts use the `/tmp` paths of this session, so they're a record, not a tool.

| Repo | Commit | Licence |
|---|---|---|
| [BigWigsMods/LittleWigs](https://github.com/BigWigsMods/LittleWigs) | `082a212a44` | No licence file, so all rights reserved by default |
| [BigWigsMods/BigWigs](https://github.com/BigWigsMods/BigWigs) | `fef990da61` | `BigWigs.toc`: "All Rights Reserved: You are free to fork and modify on GitHub, please ask us about anything else." |
| [DeadlyBossMods/DBM-Dungeons](https://github.com/DeadlyBossMods/DBM-Dungeons) | `7924e5b795` | `LICENSE`: "All Rights Reserved, Copyright (c) 2021 Deadly Boss Mods" |
| [Nnoggie/MythicDungeonTools](https://github.com/Nnoggie/MythicDungeonTools) (MDT) | `b558e037b6` | GPL-2.0 |
| [Tercioo/Open-Raid-Library](https://github.com/Tercioo/Open-Raid-Library) (LibOpenRaid, used by Details!) | `48151b8806` | LGPL-2.1 |
| OmniCD 2.8.35.1, from the [curseforge-mirror/omnicd](https://github.com/curseforge-mirror/omnicd/releases) release zip of 2026-12-08 | n/a | `LICENSE`: "Copyright 2018-2025 Treebonker, All rights reserved." |
| [jordonwow/bigdebuffs](https://github.com/jordonwow/bigdebuffs) | `38690ed9d7` | No licence file, so all rights reserved by default |
| [Gethe/wow-ui-source](https://github.com/Gethe/wow-ui-source) (Blizzard's UI code, branch `live`) | `440c243e01` | Blizzard's |
| [wowdev/WoWDBDefs](https://github.com/wowdev/WoWDBDefs) (DB2 column definitions) | `f0cd4d4e72` | Community definitions; the data they describe is Blizzard's |

**Blocked:** `wago.tools` (and `db2.wago.tools`) answered **HTTP 403 "Approval required for wago.tools:443"**, as did `wow.tools` and `nether.wowhead.com`. So I couldn't read DB2 rows. The DB2 section below rests on the table definitions in WoWDBDefs and on Blizzard's UI code, not on rows. Everything marked **[Unverified]** needs a look at real rows once `wago.tools` is allowed.

## The season and the sample dungeons

BigWigs' loader names the live season ([`Loader.lua`](https://github.com/BigWigsMods/BigWigs/blob/master/Loader.lua), the `currentSeason` table of the retail branch, when not `isNext`). It lists eight dungeons: **Murder Row, Den of Nalorakk, The Blinding Vale, Voidscar Arena, Altar of Fangs, Ruby Life Pools, Temple of Sethraliss, Kings' Rest.** Both sample dungeons are in it.

LibOpenRaid's `LIB_OPEN_RAID_MYTHIC_PLUS_CURRENT_SEASON` still lists last season (Windrunner Spire, Magisters' Terrace and others). That's an early sign that LibOpenRaid's data lags behind (see below).

## The Midnight restriction changes everything for boss mods

Since Midnight (12.0), addons can't read the combat log in instances. BigWigs' `boss:Log()` now returns at once on retail (`Core/BossPrototype.lua`, line 1519):

```lua
function boss:Log(event, func, ...)
    if isModern then return end   -- isModern = retail or "Forever"
```

As a result, **boss mods no longer list trash casts for the new Midnight dungeons**. Their modules hold far less than before:
- **Boss modules** react to Blizzard's encounter timeline (`ENCOUNTER_TIMELINE_EVENT_ADDED`) and list only the boss's headline abilities in `GetOptions`.
- **Trash modules** keep a curated list of **dangerous debuffs** (`SetAuraData`), and little else.
- **Older dungeons** back in rotation (Kings' Rest, Temple of Sethraliss, Ruby Life Pools) keep their full pre-Midnight trash modules. Those list every notable trash ability per NPC, even though the handlers no longer fire on retail.

Runwind reads the **Log**, not the live game, so the restriction doesn't matter to it. What matters is that the curated lists are thinner for new dungeons.

---

## 1. Player abilities: defensive, external, healing cooldown, cooldown length

### OmniCD (best coverage, all rights reserved)

- **Where:** `OmniCD/Modules/Spells/Spells_Mainline.lua` in the release zip. There is no first-party public repo. [curseforge-mirror/omnicd](https://github.com/curseforge-mirror/omnicd) republishes each CurseForge release as a GitHub release asset, so it can be fetched from GitHub.
- **Shape:** `E.spell_db[CLASS]` is a list of records. Each record has `type`, `spec` (`true` = talent-gated, or a spec id, or a list of spec ids), `duration` (**the cooldown in seconds**, sometimes per spec), `charges`, `talent`, `buff` (the aura it applies) and `spellID`. Excerpt (lines 116 and 431):

  ```lua
  { ["class"]="DRUID",["type"]="externalDefensive",["buff"]=102342,["spec"]=true,["name"]="Ironbark",["duration"]=90,["icon"]=572025,["spellID"]=102342, },
  { ["class"]="PRIEST",["type"]="externalDefensive",["buff"]=33206,["spec"]=true,["name"]="Pain Suppression",["duration"]=180,["icon"]=135936,["spellID"]=33206, },
  ```
- **Categories (644 records):**

  | `type` | Count |
  |---|---|
  | `offensive` | 197 |
  | `defensive` (personal) | 48 |
  | `other` | 47 |
  | `heal` (healing cooldowns, plus some self-heals) | 46 |
  | `aoeCC` | 36 |
  | `movement` | 35 |
  | `cc` | 34 |
  | `tankDefensive` | 30 |
  | `racial`, `disarm` | 26 each |
  | `dispel` | 25 |
  | `trinket` | 24 |
  | `raidDefensive` | 20 |
  | `interrupt` | 19 |
  | `externalDefensive` | 18 |
  | `counterCC`, `taunt`, `immunity`, `freedom`, `consumable`, `raidMovement`, `pvptrinket` | 2–16 each |

  That maps straight onto Runwind's lanes: **defensive + tankDefensive** = personal, **externalDefensive** = external, **heal + raidDefensive** = healing cooldown.
- **Cooldown modifiers:** `Modules/Spells/Modifiers_Mainline.lua` holds talent cooldown reductions (`E.spell_cdmod_talents`), charge talents, haste-scaled cooldowns and resets. The talents themselves aren't in WCL `Casts` events. They are in `playerDetails` / `combatantInfo`, so the modifiers could be applied later.
- **Coverage, measured on Run A:** OmniCD categorises 12–17 distinct cast ids per party member, out of 33–42 cast ids each. That covers every defensive, external and healing cooldown actually cast. Examples: Astral Shift, Spirit Link and Healing Tide for Resto Shaman; Barkskin, Survival Instincts and Frenzied Regeneration for Guardian; Feint, Cloak and Evasion for Subtlety; Die by the Sword and Rallying Cry for Arms; Blur and Darkness for Havoc. Uncategorised casts are rotational. Full table: [`run-A-player-cooldown-coverage.txt`](fixtures/ability-categories/run-A-player-cooldown-coverage.txt).
- **Pull:** fetch the latest release zip from GitHub (the API's `releases/latest` endpoint, asset `omnicd-v*.zip` with no flavour suffix), unzip, and parse the Lua table literal. The table is a flat literal of `{ ["k"]=v, … }`, so a 50-line tokenizer or MoonSharp is enough.
- **Change rate:** OmniCD is maintained actively for each patch (version 2.8.35.1 is from Dec 2026). The mirror publishes a release whenever CurseForge does.
- **Licence:** **All rights reserved.**
  - Reading a copy the user downloads, at runtime, for personal use is fine in practice.
  - **Shipping the table inside Runwind, or committing a converted copy, needs Treebonker's permission.** The author has asked a fork to come down before (see the description of [muleyo/OmniCD](https://github.com/muleyo/OmniCD)).

### LibOpenRaid (Details!) (open licence, but stale)

- **Where:** [`ThingsToMantain_Midnight.lua`](https://github.com/Tercioo/Open-Raid-Library/blob/main/ThingsToMantain_Midnight.lua), `LIB_OPEN_RAID_COOLDOWNS_INFO`.
- **Shape:** keyed by spell id, with `cooldown`, `duration` (the buff's length), `specs`, `talent`, `charges`, `class`, `type` and an optional `cdtype`. The types are documented in the file:

  ```lua
  -- 1 attack cooldown  2 personal defensive cooldown  3 targetted defensive cooldown  4 raid defensive cooldown
  -- 5 personal utility cooldown  6 interrupt  7 dispel  8 crowd control  9 racials  10 item heal ...
  [102342] = {cooldown = 60,	duration = 12,	specs = {105},	talent = false,	charges = 1,	class = "DRUID",	type = 3, cdtype = "TARGET"}, --Ironbark
  [108280] = {cooldown = 180,	duration = 10,	specs = {264},	talent = false,	charges = 1,	class = "SHAMAN",	type = 4, cdtype = "HEAL"}, --Healing Tide Totem
  ```
- **Coverage:** 387 entries: 76 personal, 15 external, 37 raid, 103 attack and so on. `cdtype` separates `HEAL` from `DR` (damage reduction), but only on 19 entries. On Run A it categorises 5–10 cast ids per player, against OmniCD's 12–17.
- **Staleness:**
  - The file was last touched with real Midnight data in Oct 2025, plus small updates on 2026-03-27 and 2026-12-06.
  - It still carries `-- TODO: Update for war within` and **last season's dungeon list**.
  - Its cooldowns disagree with OmniCD's: Ironbark is 60 s here and 90 s in OmniCD, Astral Shift 90 vs 120, Die by the Sword 180 vs 120, Darkness 180 vs 300.
  - There's no ground truth without DB2 (see below), but where they differ, OmniCD is the actively maintained one.
- **Pull:** raw GitHub file, then a Lua-literal parse.
- **Licence:** **LGPL-2.1.** Shipping the data or a derived table is allowed if the LGPL notice and source are kept. That makes it the only shippable curated player-cooldown list.

### Game data (DB2): cooldown lengths are authoritative, categories are not

- **`SpellCooldowns`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/SpellCooldowns.dbd)): `SpellID`, `DifficultyID`, `RecoveryTime`, `CategoryRecoveryTime`, `StartRecoveryTime` (the GCD), all in ms. These are the **base** cooldowns, before talents.
- **`SpellCategories`** gives `ChargeCategory`, and **`SpellCategory`** gives `MaxCharges` and `ChargeRecoveryTime`. Together they cover charge spells.
- **No DB2 table says "external" or "personal defensive."** Two tables come close, both **[Unverified]** because their rows weren't readable:
  - **`CommentatorTrackedCooldown`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/CommentatorTrackedCooldown.dbd)): `ChrSpecID`, `SpellID`, `Flags`, `Priority`. Blizzard's spectator mode uses it. The matching UI enum `TrackedSpellCategory` (`CommentatorSharedDocumentation.lua` in wow-ui-source) has only `Offensive`, `Defensive`, `Debuff` and `RacialAbility`, so it can't tell personal from external.
  - **`CooldownSetSpell`**, the Midnight Cooldown Manager. Its categories are Essential, Utility, TrackedBuff and TrackedBar: UI groupings, not roles.
- **SimulationCraft** ([simc](https://github.com/simulationcraft/simc), GPL-3.0, `engine/dbc/generated/`) ships DB2-derived class spell data with `_cooldown`, `_charges` and `_charge_cooldown`. Its `spell_data.hpp` has no dispel or role fields. It's a GitHub-reachable way to get base cooldowns if `wago.tools` stays blocked.
- **Pull:** `https://wago.tools/db2/{table}/csv?build={build}`. That URL pattern comes from third-party tools ([VoxCore84/wago-db2](https://github.com/VoxCore84/wago-db2)) and is **[Unverified]** because the host is blocked. The fully local alternative reads the client's DB2 files from Blizzard's CDN with [wowdev/TACTSharp](https://github.com/wowdev/TACTSharp) plus [wowdev/DBCD](https://github.com/wowdev/DBCD). Both are C# and MIT, and DBCD uses WoWDBDefs.
- **Change rate:** every client build. Columns are versioned per build in WoWDBDefs.
- **Licence:** the rows are Blizzard's game data. Reading them for a personal tool is what every WoW site does. Shipping a bulk dump is a gray area under Blizzard's terms. `wago.tools`' own terms couldn't be read (blocked).

---

## 2. Debuff dispel type

### Game data: `SpellCategories.DispelType` (authoritative, complete)

- [`SpellCategories.dbd`](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/SpellCategories.dbd):

  ```
  int<Spell::ID> SpellID
  int<Difficulty::ID> DifficultyID
  int DispelType // 0: none, 1: magic, 2: curse, 3: disease, 4: poison, 5: stealth, 6: invisibility, 7: all, 8: spe npc only, 9: enrage, 10: zg ticket, 11: unused
  int<SpellMechanic::ID> Mechanic
  ```
- **Coverage:** every spell in the client, including every enemy debuff in every dungeon. That makes it the only complete source. Rows are per difficulty, so an M+ debuff may need `DifficultyID` 8 (Mythic Keystone), falling back to 0.
- **Bleed is a problem.** Blizzard's UI now treats Bleed as a dispel type alongside the others (`AuraUtil.DispellableDebuffTypes = { Magic, Curse, Disease, Poison, Bleed }` and a Bleed border atlas, in wow-ui-source `Blizzard_FrameXMLUtil/Mainline/AuraUtil.lua`). The DispelType comment in WoWDBDefs has no Bleed value, though. Bleed is probably the bleed **`Mechanic`** (`SpellMechanic`), or a new `SpellDispelType` row (that table exists and is versioned through 12.2). **[Unverified]**: check `SpellDispelType` rows and a known bleed, such as 1238076 *Thornblade*, once `wago.tools` is allowed.
- **Pull, change rate and licence:** as in section 1. A spell's dispel type rarely changes, but every new dungeon adds spells, so refresh per season or per patch.

### LittleWigs and BigWigs `SetAuraData` (curated, exact for the season's dungeons)

- **Shape:** each boss or trash module declares the dangerous auras with `dispel` and `mechanic`. The `header` is the **NPC id** that applies the aura. [`Midnight/TheBlindingVale/Trash.lua`](https://github.com/BigWigsMods/LittleWigs/blob/master/Midnight/TheBlindingVale/Trash.lua), line 13:

  ```lua
  mod:SetAuraData({
      {1238084, header = 245410, dispel = "magic", soundOnAppliedDose = "none", tip = ...}, -- Spore Spines (Lasher)
      {1238076, header = 245339, dispel = "bleed", mechanic = "bleeding", tip = ...}, -- Thornblade (Underbrush Stalker)
      {1250937, header = 249756, dispel = "poison", tip = ...}, -- Toxic Spew (Potatoad Matriarch)
      {1238294, header = 245484, mechanic = "disoriented", tip = ...}, -- Disorienting Screech (Lightfeather Petalwing)
  ```
  BigWigs reads the field back through `boss:GetAuraDispelType(spellID)` (`Core/BossPrototype.lua`, line 1207).
- **Coverage:**
  - **Den of Nalorakk:** 32 auras, 5 with a dispel type (2 magic, 1 curse, 1 poison, 1 bleed).
  - **Blinding Vale:** 27 auras, 9 with a dispel type (6 bleed, 2 magic, 1 poison).
  - **Run A:** of the 25 distinct enemy debuffs on the party, 19 appear in LittleWigs.
  - 95 LittleWigs files carry `SetAuraData`, including the three returning older dungeons.
  - Only the auras the authors found worth warning about have a `dispel` field, so it's a curated subset, not a complete dispel table.
- **Pull:** raw GitHub files. `SetAuraData({...})` is a plain literal, but `tip = CL.x:format(...)` and `mod:SpellName()` calls sit inside it. Regex-extract the id, `header`, `dispel` and `mechanic` keys, or run the file in MoonSharp with stubs for `BigWigs:NewBoss` and `CL`.
- **Change rate:** 7 commits to `Midnight/DenOfNalorakk` and 2 to `Midnight/TheBlindingVale` in the last 3 months. They follow hotfixes.
- **Licence:** **all rights reserved** (no licence file). Reading it at runtime is fine for personal use. Shipping it needs permission.

### MDT enemy spell flags (curated, every enemy in the dungeon)

- **Shape:** `MDT.dungeonEnemies[dungeonIndex]` holds one record per NPC: `name`, `id`, `count` (enemy forces), `health`, `creatureType` and `spells`. Each spell carries flags from a fixed schema (`Developer/Schema.lua`): `interruptible`, `magic`, `poison`, `disease`, `curse`, `bleed`, `enrage`. [`Midnight/DenOfNalorakk.lua`](https://github.com/Nnoggie/MythicDungeonTools/blob/master/Midnight/DenOfNalorakk.lua), line 277:

  ```lua
  [2] = {
    ["name"] = "Earthwhisper Tender",
    ["id"] = 241814,
    ["count"] = 7,
    ["spells"] = {
      [1241214] = { ["interruptible"] = true, },
      [1297696] = { ["interruptible"] = true, ["magic"] = true, },
  ```
- **The flags describe the spell's aura, whoever it lands on.** *Healing Breeze* is a purgeable magic buff on the enemy. *Insatiable Hunger* is a curse on the party.
- **Coverage:**
  - **Den of Nalorakk:** 40 NPC records and 79 spells. Flagged: 9 interruptible, 3 magic, 2 enrage, 1 each of curse, disease, poison and bleed.
  - **Blinding Vale:** 26 NPC records and 73 spells. Flagged: 9 interruptible, 5 bleed, 3 magic, 1 poison.
  - Of Run A's 25 distinct enemy debuffs, 16 appear as MDT spell ids. The dispel flag is sometimes on the cast id rather than the debuff id.
- **Pull:** raw GitHub file. Unlike the boss mods, the file is **pure data assignment**: load it in MoonSharp with a stub `MDT` table, or parse the literal.
- **Change rate:** 9 commits to `DenOfNalorakk.lua` and 5 to `TheBlindingVale.lua` in the last 3 months.
- **Licence:** **GPL-2.0.** Shipping the data is allowed, but GPL obligations attach. A personal, unpublished tool has none in practice.

### BigDebuffs (not useful for PvE)

- The retail spell list `Spells/Standard.lua` was **emptied** in commit `c22b4b37` ("Fix for Midnight", 2026-02-27). The other files cover Classic flavours, and they're PvP crowd-control lists anyway.
- One small useful table remains: `BigDebuffs.specDispelTypes` in `BigDebuffs.lua`, line 262. It records **which spec can dispel which type**, for example `[264] = { Magic = true, Curse = true }` for Resto Shaman. That's needed to decide whether a missed dispel was *the healer's* to do. It's trivially re-derivable from class knowledge.
- **Licence:** none (all rights reserved).

---

## 3. Dangerous and key enemy abilities, current season

No source carries a single "dangerous" flag for every enemy ability. There are four useful signals.

| Source | What it marks | Den of Nalorakk | Blinding Vale | Run A enemy casts covered (56 distinct, melee excluded) |
|---|---|---|---|---|
| **LittleWigs** boss `GetOptions` + `SetAuraData` | Headline boss abilities; dangerous trash debuffs per NPC | 3 boss modules + trash | 4 boss modules + trash | 20 |
| **DBM-Dungeons** boss + trash mods | Boss warnings and timers; trash aura sounds | 3 bosses + trash | 4 bosses + trash | 13 |
| **MDT** `spells` | Every spell of every NPC, plus `interruptible` and dispel flags | 40 NPC records, 79 spells | 26 NPC records, 73 spells | 47 |
| Any of the three | | | | **50 / 56** |

Per-ability detail: [`den-run-A-enemy-coverage.txt`](fixtures/ability-categories/den-run-A-enemy-coverage.txt).

### LittleWigs / BigWigs

- **Boss modules list the headline abilities.** [`Midnight/DenOfNalorakk/Nalorakk.lua`](https://github.com/BigWigsMods/LittleWigs/blob/master/Midnight/DenOfNalorakk/Nalorakk.lua):

  ```lua
  local mod, CL = BigWigs:NewBoss("Nalorakk Den", 2825, 2778)   -- zone 2825, journal encounter 2778
  mod:SetEncounterID(3209)                                       -- = WCL encounterID of the boss Pull
  function mod:GetOptions()
      return {
          1242860, -- Echoing Maul
          1243569, -- Overwhelming Onslaught
          1243011, -- Fury of the War God
      }
  end
  ```
- **Trash** in the new dungeons is now mostly `SetAuraData` (see section 2).
- **The returning older dungeons** keep their full lists of dangerous trash abilities, grouped by NPC (`BfA/KingsRest/Trash.lua`, `GetOptions`):

  ```lua
  -- Animated Guardian
  270003, -- Suppression Slam
  -- Shadow-Borne Witchdoctor
  269972, -- Shadow Bolt Volley
  ```
- **Keys:** `SetEncounterID` equals WCL's boss-Pull `encounterID`. Checked on Run A: `dungeonPulls` gives Hoardmonger 3207, Sentinel of Winter 3208 and Nalorakk 3209, the same as the three modules.
- **The zone id** (2825) is the instance map id. WCL's M+ fight `encounterID` is 12825, which is 10000 + the map id **[Inferred from one Run]**. So Runwind can pick the dungeon's modules from the Log alone.
- **Licence:** all rights reserved. Read at runtime only.

### DBM-Dungeons

- **Shape:** spell ids appear as arguments to `NewSpecialWarning…`, `NewCDTimer` and `AddAuraSoundOption`. The Midnight boss mods also carry `RegisterAltSpellName` role hints such as `DBM_COMMON_L.GROUPSOAKS` or `TANKCOMBO` (`DBM-Party-Midnight/DenofNalorakk/Nalorakk.lua`):

  ```lua
  DBM:RegisterAltSpellName(1243011, DBM_COMMON_L.GROUPSOAKS)--Fury of the War God --> Soaks
  local specWarnOverwhelmingOnslaught = mod:NewSpecialWarningCount(1243569, nil, nil, nil, 2, 2, nil, nil, "findshield")
  mod:AddAuraSoundOption(1242869, true, 1242869, 1, 1, "scatter", 2)--Echoing Maul
  ```
- **Parsing** means pattern-matching function calls. It adds little over LittleWigs: 13 of Run A's casts against LittleWigs' 20.
- **Licence:** explicitly **All Rights Reserved**.

### MDT

The most complete *enemy → spell* map. It covers 47 of 56 casts on Run A, missing only a few boss and odd spells. It has no "dangerous" flag; `interruptible` is the one importance signal. Pull it, track its changes and read its licence as in section 2.

### Blizzard's Encounter Journal (game data, bosses only)

- **`JournalEncounterSection`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/JournalEncounterSection.dbd)) holds `JournalEncounterID`, `SpellID`, `IconFlags` and `DifficultyMask`.
- `IconFlags` is Blizzard's **own** categorisation (`Enum.JournalEncounterIconFlags` in wow-ui-source `EncounterJournalConstantsDocumentation.lua`):

  ```
  Tank 1, Dps 2, Healer 4, Heroic 8, Deadly 16, Important 32, Interruptible 64,
  Magic 128, Curse 256, Poison 512, Disease 1024, Enrage 2048, Mythic 4096, Bleed 8192
  ```
- That gives **Deadly, Important, Healer, Interruptible** and the dispel types for every boss ability in every dungeon, by Blizzard, refreshed each patch. Coverage for the two sample dungeons is **[Unverified]** (rows not readable). Trash isn't in the Journal.
- **Midnight's `EncounterEvent`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/EncounterEvent.dbd), new in 12.0) adds `SpellID`, `Severity` and `DungeonEncounterID`. It drives the built-in boss timeline and warnings, documented as "Severity level of this event" in `EncounterEventsSharedDocumentation.lua`. That's a Blizzard-graded importance per boss spell. **[Unverified]**: whether it also covers trash. LittleWigs reacts to `ENCOUNTER_WARNING` outside encounters for *Harsh Winds*, which hints yes.

### The Log itself

Runwind already has every enemy cast and every hit, so importance can be computed per Run. Damage taken by the party per ability, deaths' killing blows and near-death hits (see the side check) all qualify. This needs no external data and covers 100% of what happened. Pair it with the per-ability hide-list already settled on the map.

---

## Side check: `hitPoints` on `DamageTaken`

**Yes.** With `includeResources: true`, every `DamageTaken` event carries the **victim's** `hitPoints` and `maxHitPoints`, **after** the hit.

- **Query:** report `CX2H3BzaRfc6gykG`, fight 6, `dataType: DamageTaken`, `sourceID: 3` (selects the victim, the healer), window 3867801–3900000. It cost 1.17 points and returned 7 events. Fixture: [`A-damagetaken-sourceID3-includeResources.json`](fixtures/ability-categories/A-damagetaken-sourceID3-includeResources.json).
- **Each event gains:** `resourceActor: 2`, `hitPoints`, `maxHitPoints`, `absorb`, `classResources` (mana), position, `itemLevel`, `armor`, `versatility` and so on.
- **`resourceActor: 2`** means the resource fields describe the **target** (the victim), not the source. Every one of the 7 events had `targetID: 3` and `resourceActor: 2`.
- **The value is after the hit.** Two consecutive hits:

  | timestamp | amount | hitPoints | maxHitPoints |
  |---|---|---|---|
  | 3896302 | 176 708 | 907 529 | 1 106 688 |
  | 3896336 | 186 462 | **721 067** | 1 106 688 |

  907 529 − 186 462 = 721 067, exactly.
- **Near-death detection** (health ≤ ~5% without dying) can read `hitPoints / maxHitPoints` straight off each damage event. `maxHitPoints` changes mid-fight with buffs (1 006 080 → 1 106 688 → 940 685 here), so use the per-event value.
- **Cost:** `includeResources` roughly triples the bytes of a stream. The earlier probe measured 174 → 504 KB on healer casts. The point cost stays at about 1 per page.

---

## Recommendation per category

1. **Personal / external / healing cooldown, plus cooldown length:**
   - **Use OmniCD's `spell_db`**, read at runtime from the latest GitHub-mirrored release zip and cached locally. It has the best coverage and is current. Its types map 1:1 onto the lanes, and its `duration` is the base cooldown.
   - It's all rights reserved, so Runwind **must not ship or commit the table**. It downloads the table on the user's machine.
   - If shipping ever matters, fall back to **LibOpenRaid** (LGPL-2.1, shippable, but stale and thinner) and correct its cooldowns from DB2 `SpellCooldowns`.
   - Talent modifiers can come later. OmniCD's `Modifiers_Mainline.lua` plus WCL `combatantInfo` talents cover them.
2. **Dispel type:**
   - **Use DB2 `SpellCategories.DispelType`**, keyed by debuff spell id. It's the only complete source, it covers every dungeon automatically, and the facts are Blizzard's. Fetch it via `wago.tools` CSV, or locally with TACTSharp + DBCD (C#, MIT).
   - **Bleed** needs a check against `SpellDispelType` and `Mechanic` rows first.
   - Until `wago.tools` is allowed, **MDT's** flags (GPL-2.0) and **LittleWigs' `dispel`** keys cover the season's dangerous debuffs. Both are per dungeon and curated.
3. **Dangerous / key enemy abilities:**
   - **Use a union.** An ability is key if any of these holds:
     - it's in the zone's LittleWigs/BigWigs module (boss `GetOptions` or trash `SetAuraData`);
     - its boss journal entry has the Deadly, Important or Healer flag (Encounter Journal `IconFlags`);
     - MDT marks it `interruptible`.
   - **Rank and filter with the Log's own damage and death data**, plus the per-ability hide-list.
   - **Use MDT as the enemy → spell catalogue.** The two sample dungeons are covered by all three addons. LittleWigs and MDT both have full Den of Nalorakk and Blinding Vale files, and DBM has modules for both.
   - Read LittleWigs and DBM at runtime only (all rights reserved). MDT is GPL-2.0.

## Open questions

- **DB2 rows:** needs `wago.tools` allowed, or a TACTSharp read from Blizzard's CDN.
  - Bleed's representation (`SpellDispelType` rows or `Mechanic`).
  - `DifficultyID` handling for M+ rows.
  - The Encounter Journal `IconFlags` for the two sample dungeons.
  - Whether `EncounterEvent` covers trash.
  - `CommentatorTrackedCooldown` contents.
- **Ground truth for cooldowns:** OmniCD and LibOpenRaid disagree on several spells (above). DB2 `SpellCooldowns` settles the base values.
- **Blinding Vale on a real Log:** there's no sample Log of it. Its coverage above is static (files exist and list spells), not measured against events.
