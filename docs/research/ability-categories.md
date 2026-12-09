# Ability categories from game data and addons

> **Raw response removed.** `fixtures/ability-categories/A-damagetaken-sourceID3-includeResources.json` (a Warcraft Logs API response) was taken out of the branch history: it needs an API key to fetch, so it is not published. Re-fetch it in the sandbox with `$WCL_TOKEN`.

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
| OmniCD v2.8.35 (CurseForge file 8757010, 2026-08-28), read from the [curseforge-mirror/omnicd](https://github.com/curseforge-mirror/omnicd/releases) release zip. The mirror's tag says "2.8.35.1"; the `.toc` says `v2.8.35`. | n/a | `LICENSE`: "Copyright 2018-2025 Treebonker, All rights reserved." |
| [jordonwow/bigdebuffs](https://github.com/jordonwow/bigdebuffs) | `38690ed9d7` | No licence file, so all rights reserved by default |
| [Gethe/wow-ui-source](https://github.com/Gethe/wow-ui-source) (Blizzard's UI code, branch `live`) | `440c243e01` | Blizzard's |
| [wowdev/WoWDBDefs](https://github.com/wowdev/WoWDBDefs) (DB2 column definitions) | `f0cd4d4e72` | Community definitions; the data they describe is Blizzard's |

**DB2 rows (update after firewall approval).** The first pass couldn't reach `wago.tools`. Once the user allowed it, I read real rows for the **live retail build `12.1.7.71368`** (product `wow`, from `https://wago.tools/api/builds`) with `https://wago.tools/db2/{table}/csv?build=12.1.7.71368`. That works without a key.

Tables read: `SpellCategories`, `SpellDispelType`, `SpellMechanic`, `SpellCooldowns`, `SpellCategory`, `JournalInstance`, `JournalEncounter`, `JournalEncounterSection`, `EncounterEvent`, `CommentatorTrackedCooldown`, `SpellName`.

The checks that used to be marked **[Unverified]** now carry a **[Verified in DB2]** note, or a correction. Their scripts and output are in the fixtures folder:
- `dispel.py` → `run-A-debuff-dispel-types.txt`
- `ej.py` → `journal-sample-bosses.txt`
- `cddrift.py` → `cooldowns-vs-db2.txt`

**Still blocked:**
- `api.curseforge.com`, `edge.forgecdn.net` and `mediafilez.forgecdn.net` ("Approval required"). See OmniCD below.
- `www.curseforge.com` pages sit behind a Cloudflare challenge (HTTP 403 "Just a moment...").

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

### OmniCD (best coverage, all rights reserved, retail data frozen at 11.2.7)

- **Where:** `OmniCD/Modules/Spells/Spells_Mainline.lua` in the release zip. There is no first-party public repo.
  - [curseforge-mirror/omnicd](https://github.com/curseforge-mirror/omnicd) republishes each CurseForge release as a GitHub release asset, so it can be fetched from GitHub.
  - **Directly from CurseForge (checked after the firewall approval):** the site's own JSON endpoint works without a key. `https://www.curseforge.com/api/v1/mods/306489/files?pageIndex=0&pageSize=20&sort=dateCreated&sortDescending=true` lists the files. The newest is id 8757010, `v2.8.35`, 2026-08-28.
  - The download URL `…/api/v1/mods/306489/files/8757010/download` answers **307 → `https://edge.forgecdn.net/files/8757/10/omnicd-v2.8.35%20(1).zip`**, and `edge.forgecdn.net` is **still blocked** by the sandbox firewall.
  - The official API `api.curseforge.com` needs a key and is blocked too. The HTML pages sit behind a Cloudflare challenge.
  - So **a direct CurseForge download needs `edge.forgecdn.net` allowed.** From a normal home connection the two-step listing + redirect should just work **[Inferred]**. The GitHub mirror stays the simplest path.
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
- **Change rate (corrected after the firewall approval):** **OmniCD's retail data is not maintained for Midnight.**
  - The newest CurseForge file (v2.8.35, 2026-08-28) lists game versions up to **11.2.7** only, and `OmniCD_Mainline.toc` says `## Interface: 110207`. Its changelog covers only MoP and Classic.
  - The mirror's daily "2.8.35.1" releases re-publish that same file; they aren't new versions.
  - My first pass said OmniCD was "maintained actively for each patch". That was wrong for retail.
  - Even so, on Run A (a Midnight Run) it still covered every defensive, external and healing cooldown cast, and **124 of 140** of its defensive/external/heal/raid cooldowns equal the live DB2 base cooldown (`cooldowns-vs-db2.txt`). The category list is still sound; take cooldown **lengths** from DB2.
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
  - **[Verified in DB2]** Live `SpellCooldowns` settles all four in **OmniCD's favour**: Ironbark 90 000 ms, Astral Shift 120 000, Die by the Sword 120 000, Darkness 300 000.
  - Overall, only **90 of 118** of LibOpenRaid's personal/external/raid cooldowns match DB2, against OmniCD's 124 of 140. For example, Shield Wall is listed at 8 s here and is 180 s in DB2.
- **Pull:** raw GitHub file, then a Lua-literal parse.
- **Licence:** **LGPL-2.1.** Shipping the data or a derived table is allowed if the LGPL notice and source are kept. That makes it the only shippable curated player-cooldown list.

### Game data (DB2): cooldown lengths are authoritative, categories are not

- **`SpellCooldowns`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/SpellCooldowns.dbd)): `SpellID`, `DifficultyID`, `RecoveryTime`, `CategoryRecoveryTime`, `StartRecoveryTime` (the GCD), all in ms. These are the **base** cooldowns, before talents.
- **`SpellCategories`** gives `ChargeCategory`, and **`SpellCategory`** gives `MaxCharges` and `ChargeRecoveryTime`. Together they cover charge spells.
- **[Verified in DB2]** Charge spells keep their real cooldown on the **charge category**, not in `SpellCooldowns`. Pain Suppression's `RecoveryTime` is 1 500 ms, but its `ChargeCategory` gives 1 charge / 180 000 ms. Survival Instincts: 6 000 ms vs 1 charge / 180 000 ms. So the lookup is: the charge category's `ChargeRecoveryTime` if there is one, else `max(RecoveryTime, CategoryRecoveryTime)` for `DifficultyID` 0.
- **No DB2 table says "external" or "personal defensive."** Two tables come close:
  - **`CommentatorTrackedCooldown`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/CommentatorTrackedCooldown.dbd)): `ChrSpecID`, `SpellID`, `Flags`, `Priority`. Blizzard's spectator mode uses it. The matching UI enum `TrackedSpellCategory` (`CommentatorSharedDocumentation.lua` in wow-ui-source) has only `Offensive`, `Defensive`, `Debuff` and `RacialAbility`.
  - **[Verified in DB2]** It has 474 rows, and **it can't tell personal from external.** Astral Shift (personal), Barkskin (personal) and Ironbark (external) all carry `Flags` 11. Healing Tide and Spirit Link carry 7, the same as Ascendance.
  - **`CooldownSetSpell`**, the Midnight Cooldown Manager. Its categories are Essential, Utility, TrackedBuff and TrackedBar: UI groupings, not roles.
- **SimulationCraft** ([simc](https://github.com/simulationcraft/simc), GPL-3.0, `engine/dbc/generated/`) ships DB2-derived class spell data with `_cooldown`, `_charges` and `_charge_cooldown`. Its `spell_data.hpp` has no dispel or role fields.
- **Pull:**
  - **[Verified]** `https://wago.tools/api/builds` lists the builds per product; live retail is `wow`, `12.1.7.71368` today.
  - `https://wago.tools/db2/{table}/csv?build={build}` returns a plain CSV with a header row and no key. `SpellCategories` is 94 322 rows; `SpellCooldowns` is 36 808. The fully local alternative reads the client's DB2 files from Blizzard's CDN with [wowdev/TACTSharp](https://github.com/wowdev/TACTSharp) plus [wowdev/DBCD](https://github.com/wowdev/DBCD). Both are C# and MIT, and DBCD uses WoWDBDefs.
- **Change rate:** every client build. Columns are versioned per build in WoWDBDefs.
- **Licence:** the rows are Blizzard's game data. Reading them for a personal tool is what every WoW site does. Shipping a bulk dump is a gray area under Blizzard's terms. I didn't review `wago.tools`' own terms of use; check them before scripting bulk downloads.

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
- **[Verified in DB2]** The enum is the `SpellDispelType` table. The WoWDBDefs comment "11: unused" is **out of date**. Live build 12.1.7.71368:

  ```
  ID,Name_lang,InternalName,ImmunityPossible,Mask
  1,Magic,Magic,1,2
  2,Curse,Curse,1,4
  3,Disease,Disease,1,8
  4,Poison,Poison,1,16
  9,Enrage,Enrage,1,512
  11,Bleed,Bleed,1,2048
  ```
  (also 0 none, 5 Stealth, 6 Invisibility, 7 All, 8 "Special - npc only", 10 "ZG Trinkets")
- **Bleed is `DispelType` 11, a real dispel type.**
  - 887 spells carry it, usually alongside `Mechanic` 15 "bleeding". For example, Thornblade 1238076: `DispelType` 11, `Mechanic` 15.
  - The two don't always go together: 35 bleeds have `DispelType` 11 without the mechanic, and 19 spells have the mechanic without the dispel type. **Use `DispelType`.**
  - That matches Blizzard's UI, which lists Bleed among `AuraUtil.DispellableDebuffTypes` (wow-ui-source `Blizzard_FrameXMLUtil/Mainline/AuraUtil.lua`).
- **Enrage is `DispelType` 9** (724 spells). It sits on enemy **buffs** that Soothe or Tranquilizing Shot remove, not on party debuffs.
- **Coverage:**
  - Every spell that *has* a dispel type has a row: 94 322 rows in all, 14 573 with a non-zero type.
  - A spell with no row, or `DispelType` 0, isn't dispellable.
  - **Difficulty barely matters:** 94 214 rows are `DifficultyID` 0, and only 6 are 8 (Mythic Keystone). Look up difficulty 8 first, then fall back to 0.
- **[Verified in DB2] Run A** (all 25 distinct enemy debuffs applied to the party; `run-A-debuff-dispel-types.txt`). Five are dispellable:

  | Debuff | DB2 | LittleWigs | MDT |
  |---|---|---|---|
  | Toxic Spores 1234846 | Poison | poison | poison |
  | Razor Dive 1238439 | Bleed (mechanic bleeding) | bleed | bleed |
  | Glacial Torment 1235549 | Magic | magic | flag on the cast id 1235548 instead |
  | Cryo Surge 1239860 | Magic | magic | magic |
  | Insatiable Hunger 1238801 | Curse | curse | curse |

  The other 20 have no dispel type: DB2 has no row, or `DispelType` 0 with mechanics like rooted or snared. The probe branch's pull-1 fixture (`A-pull1-stream-party-debuffs.ndjson`) holds a 5-debuff subset; none of those is dispellable.
- **[Verified in DB2] LittleWigs agrees 100%.** For all 59 `SetAuraData` entries of Den of Nalorakk (32) and Blinding Vale (27), the `dispel` key, or its absence, equals the DB2 `DispelType`.
- **MDT is near-exact, with one quirk.** Its flags agree with DB2 on 160 of 167 spell entries across both dungeons. MDT sometimes puts the flag on the **cast** id rather than the aura id (Glacial Torment, Thornblade 1235640, Thornspike 1247685), and it misses one bleed (Grievous Gash 1242135).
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
- That gives **Deadly, Important, Healer, Interruptible** and the dispel types for boss abilities, by Blizzard, refreshed each patch. Trash isn't in the Journal.
- **[Verified in DB2] How it's exposed.**
  - **Lookup chain:** `JournalInstance.MapID` (2825 Den of Nalorakk → instance 1311; 2859 Blinding Vale → 1309) → `JournalEncounter` (by `JournalInstanceID`) → `JournalEncounterSection` (by `JournalEncounterID`).
  - **`IconFlags` is a plain bitmask** with exactly the enum values above. The role-header sections ("Tanks", "Healers", "Damage Dealers", `Type` 3, no spell) carry 1, 4 and 2. A section with `IconFlags` 4100 is Healer + Mythic.
  - **`JournalEncounter.DungeonEncounterID` equals WCL's boss `encounterID`** (Hoardmonger 3207, Sentinel 3208, Nalorakk 3209), so a boss Pull maps straight onto its Journal entry.
  - **Some sections appear twice**, split by `DifficultyMask`: one row for `-1` (all difficulties), and per-difficulty variants marked 0 or 3. Most Mythic-only variants also carry the Mythic flag.
  - Many section titles in the CSV read "Section N". The **`SpellID`** is the reliable key.
- **[Verified in DB2] Coverage of the sample dungeons.** Every boss has a Journal entry: 3 bosses in Den of Nalorakk, 4 in Blinding Vale, 126 sections in all. Flagged boss spells (role headers left out):

  | Boss | Important | Healer | Interruptible | Deadly | Dispel / other |
  |---|---|---|---|---|---|
  | The Hoardmonger | 1235072 | Ravenous Bellow 1234681, Hearty Bellow 1235125 | | | Toxic Spores 1234846 Poison |
  | Sentinel of Winter | Frozen Tempest 1235656, Shattering Frostspike 1235783 (Mythic) | Glacial Torment 1235548 | Winter's Shroud 1235829 | | 1235548 Magic |
  | Nalorakk | Fury of the War God 1243002 | Overwhelming Onslaught 1297792 (Mythic), 1243408 | | | Tank: Forceful Slam 1297797 |
  | Lightblossom Trinity | Lightblossom Beam 1235564 | 1276586 (Mythic) | Light Bolt 1235616 | 1235751 | Thornblade 1235640 Bleed; Tank: Bedrock Slam |
  | Ikuzz the Light Hunter | 1236658 | | | | 1237166 Bleed |
  | Lightwarden Ruia | 1241067 | 1239824 | 1239821 | | 1241058 Bleed; Tank: 1272265 |
  | Ziekket | Awaken the Lightbloom 1246372 | Oozing Xylem 1247377 | | | Tank: Thornspike 1247685 |

  Across the 7 bosses: **10 Important, 4 Interruptible, 1 Deadly**. Healer appears 17 times including the role headers, 9 times on spells. Deadly is rare; **Important + Healer is the useful signal.** Full dump: `journal-sample-bosses.txt` and `JournalEncounterSection-sample-bosses.csv`.
- **Gaps:** about half the spell sections carry no flag at all, for example Nalorakk's Echoing Maul 1242860, which LittleWigs lists as a headline ability. So the Journal adds to the boss-mod lists; it doesn't replace them.
- **Midnight's `EncounterEvent`** ([dbd](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/EncounterEvent.dbd), new in 12.0) has `SpellID`, `Severity` and `DungeonEncounterID`. It drives the built-in boss timeline and warnings.
  - **[Verified]** `Enum.EncounterEventSeverity` is **Low 0, Medium 1, High 2** (wow-ui-source `DungeonEncounterConstantsDocumentation.lua`).
  - **[Verified in DB2]** It has 893 rows: 164 Low, 491 Medium, 238 High.
  - **The 7 sample bosses have 37 rows.** High-severity examples: Lightblossom Beam, Hoardmonger's Spoiled Supplies 1234233, Sentinel's Frozen Tempest, Ruia's 1241067, Ziekket's Concentrated Lightbeam 1246607. Echoing Maul is Medium.
  - **It also covers some trash.** 62 rows have `DungeonEncounterID` 0, and several are Den of Nalorakk trash: **Harsh Winds 1283107 (High)**, **Volatile Totem 1247376 (High)**, **Scavenge 1239352 (High)**, Blizzard's Wrath 1236289 (Medium), "Max Offerings Acquired" (Medium).
  - **But** those rows carry no zone or dungeon id, so attributing one to a dungeon needs the spell to be seen in that dungeon's Log or in MDT. Only a handful of trash spells per dungeon are covered.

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

(Revised after the firewall approval: DB2 rows checked, OmniCD's retail status corrected.)

1. **Personal / external / healing cooldown, plus cooldown length:**
   - **Categories from OmniCD's `spell_db`**, read at runtime from the GitHub-mirrored release zip and cached locally. It still has the best coverage and its types map 1:1 onto the lanes.
   - Its **retail data is frozen at 11.2.7** (Aug 2026), so expect drift as Midnight patches add or rework spells. Watch for a Midnight-era update; there's no sign of one on CurseForge.
   - It's all rights reserved, so Runwind **must not ship or commit the table**. It downloads the table on the user's machine.
   - **Take cooldown lengths from DB2**, not from any addon:
     - the charge category's `SpellCategory.ChargeRecoveryTime` if there is one;
     - else `max(SpellCooldowns.RecoveryTime, CategoryRecoveryTime)` for `DifficultyID` 0.
     - DB2 confirmed OmniCD on 124/140 and LibOpenRaid on only 90/118.
   - If shipping ever matters, the categories can fall back to **LibOpenRaid** (LGPL-2.1, shippable, thinner) plus DB2 cooldowns.
   - Talent modifiers can come later. OmniCD's `Modifiers_Mainline.lua` plus WCL `combatantInfo` talents cover them.
2. **Dispel type:**
   - **Use DB2 `SpellCategories.DispelType`**, keyed by debuff spell id. It's the only complete source, it covers every dungeon automatically, and the facts are Blizzard's.
   - Map the type through `SpellDispelType`: 1 Magic, 2 Curse, 3 Disease, 4 Poison, **9 Enrage**, **11 Bleed**.
   - Fetch it via `https://wago.tools/db2/SpellCategories/csv?build=<live>` (no key), or locally with TACTSharp + DBCD (C#, MIT).
   - It matched LittleWigs on all 59 sample-dungeon auras and on every dispellable debuff in Run A.
   - MDT and LittleWigs are now only cross-checks.
3. **Dangerous / key enemy abilities:**
   - **Use a union.** An ability is key if any of these holds:
     - it's in the zone's LittleWigs/BigWigs module (boss `GetOptions` or trash `SetAuraData`);
     - its Journal section has the **Important**, **Healer** or Deadly flag (`JournalEncounterSection.IconFlags`, joined by WCL `encounterID` = `JournalEncounter.DungeonEncounterID`);
     - it has a **High**-severity `EncounterEvent` row (bosses, and a few trash spells);
     - MDT marks it `interruptible`.
   - **Rank and filter with the Log's own damage and death data**, plus the per-ability hide-list.
   - **Use MDT as the enemy → spell catalogue.** Both sample dungeons are covered by LittleWigs, DBM, MDT and the Journal.
   - Read LittleWigs and DBM at runtime only (all rights reserved). MDT is GPL-2.0. DB2 is Blizzard's data, read at runtime.

## Open questions

- **Blinding Vale on a real Log:** there's no sample Log of it. Its coverage above is static (files and DB2 rows exist and list spells), not measured against events.
- **OmniCD for Midnight:** whether Treebonker will publish Midnight retail data at all. If not, the category list slowly goes stale, and LibOpenRaid plus a small hand-kept override list may become the better base.
- **Direct CurseForge download:** needs `edge.forgecdn.net` allowed in the sandbox. The GitHub mirror works today.
- **`EncounterEvent` trash rows** have no zone link. They need the Log or MDT to attribute them to a dungeon.
