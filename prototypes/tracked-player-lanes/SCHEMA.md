# PROTOTYPE — Tracked player lanes: data contract

Throwaway. Answers ticket [Tracked player lanes: what a healer needs to see](https://github.com/arteven/runwind/issues/10). Never merged to master.

`data/run-a.js` is a plain script that sets `window.RUN_DATA = {...}`. It's a script, not JSON, so `index.html` works from `file://` with no server and no fetch.

`data/run-a.js` is built from Warcraft Logs API responses, which need an API key, so it is not committed. Build it in the sandbox: `WCL_TOKEN=… python3 data/build/wcl.py` (fills `data/raw/`), then `python3 data/build/build.py`.

## Time

Every time `t` is **integer ms from Key start**. Key start = `fight.startTime` (= `dungeonstart`) + 9000 ms (see [Sync anchor](https://github.com/arteven/runwind/issues/9)). Events before Key start have negative `t`. Durations (`dur`) are in ms.

## Shape

```js
window.RUN_DATA = {
  run: {
    title: "Den of Nalorakk +24",   // dungeon + level
    region: "US", date: "2026-12-05",
    reportCode: "CX2H3BzaRfc6gykG", fightId: 6,
    keyStartLogMs: 0,               // absolute report ms of Key start (fight.startTime + 9000)
    durationMs: 0,                  // Key start → end of fight
    timed: true
  },

  // Each Pull from fight.dungeonPulls, in order.
  pulls: [{ id: 1, kind: "trash" | "boss", name: "...", startMs: 0, endMs: 0 }],

  // The five party members. Order: tank, healer, then dps.
  players: [{
    id: 3,                    // WCL actor id
    name: "Pookiexo", class: "Shaman", spec: "Restoration",
    role: "tank" | "healer" | "dps",
    usesMana: true,
    maxHp: 0                  // typical max HP during the Run
  }],

  // One lookup for every ability id referenced below.
  abilities: {
    "<id>": {
      name: "Ironbark",
      icon: "spell_druid_ironbark.jpg",   // WCL icon file; URL = https://assets.rpglogs.com/img/warcraft/abilities/<icon>
      // Player abilities (OmniCD type, mapped):
      //   "personal" (defensive, tankDefensive), "external" (externalDefensive),
      //   "healing" (heal), "raid" (raidDefensive), "dispel", "interrupt",
      //   "offensive", "utility" (everything else in OmniCD), null when OmniCD doesn't list it
      category: "external",
      cooldownMs: 90000,        // OmniCD duration (or DB2), null if unknown
      // Debuffs:
      dispelType: "Magic" | "Curse" | "Disease" | "Poison" | "Bleed" | "Enrage" | null,
      // Enemy abilities:
      key: true,                // dangerous/key per LittleWigs, DBM, Encounter Journal or MDT
      keySources: ["LittleWigs", "MDT"]
    }
  },

  // Every enemy cast (begincast and cast, melee excluded).
  enemyCasts: [{ t: 0, abilityId: 1309919, sourceName: "Frigid ...", pullId: 1,
                 dur: 2000 /* cast time when a begincast pairs with its cast, else 0 */,
                 interrupted: false }],

  // Per player, keyed by player id.
  lanes: {
    "<playerId>": {
      deaths: [{ t, abilityId /* killing blow */, sourceName, hpBeforePct: [/* last ~5 hits: {t, abilityId, amount, hpPct} */] }],

      // Every dip to ≤ 20% health that did NOT end in a death within 5 s.
      // The UI filters by threshold (default 5%), so the user can feel 5 vs 10 vs 20.
      lowHealth: [{ t /* moment of minimum */, minHpPct: 3.2, abilityId /* hit that caused the minimum */, sourceName,
                    recoveredMs: 2300 /* time back above 50%, null if not */ }],

      // Damage taken, bucketed per second, as % of the player's max HP (for Spike detection and optional rendering).
      damagePerSec: [[t, pctOfMaxHp], ...],   // only non-zero buckets

      // Casts the player made of categorised abilities (personal/external/healing/raid/dispel/interrupt).
      // An external appears on the CASTER's lane here, with targetId.
      cooldowns: [{ t, abilityId, targetId: 4 /* or null if self/none */ }],

      // Buffs on this player from categorised abilities, with uptime. An external lands on the TARGET's lane here, with sourceId.
      buffs: [{ t, dur, abilityId, sourceId }],

      // All other casts (the "everything they pressed" row). Begincast-paired, `dur` = cast time.
      casts: [{ t, abilityId, dur, targetId }],

      // Debuffs from enemies, with uptime. Includes every debuff; the UI filters to dispellable / key-ability ones.
      debuffs: [{ t, dur, abilityId, sourceName, stacks, dispelledBy /* player id or null */ }],

      // Mana %, sampled (only for usesMana players). [[t, pct], ...], at most one point per second.
      mana: [[t, pct], ...]
    }
  },

  // Party-wide damage taken, per second, sum of every player's % of max HP.
  partyDamagePerSec: [[t, pctSum], ...],

  // Pre-computed Spikes with the default rule (see `spikeRule`). The UI may recompute with a slider.
  spikeRule: { windowMs: 5000, thresholdPctSum: 150 },
  spikes: [{ startMs, endMs, peakPctSum, topAbilityIds: [...] }]
};
```

## v2 additions (tooltips: what an ability does, who it hit, what it interrupted)

```js
abilities["<id>"] += {
  description: "Heals a friendly target for 12,345 ...",   // DB2 Spell.Description_lang, $tokens resolved where possible, plain text; null if none
  auraDescription: "Damage taken reduced by 40%.",       // DB2 Spell.AuraDescription_lang, same treatment; null if none
  castTimeMs: 1500 | null,                                // when known
  mdt: {                                                  // enemy abilities only, from MythicDungeonTools data; null otherwise
    interruptible: true,
    flags: ["magic", "enrage", "bleed", ...],             // MDT's spell flags
    npcs: ["Keen-Eyed Striker", ...]                      // NPCs that cast it per MDT
  }
}

lanes[pid].cooldowns[] += { extraAbilityId, targetName }  // interrupts: the spell interrupted; dispels: the aura removed. targetName = enemy/party name hit
lanes[pid].casts[]     += { targetName }                  // when the target is not a party member (enemy NPC name); else omit
enemyCasts[]           += { targetId }                    // party member the cast targeted, if any; else omit
```

Notes:
- Healing done / overheal is deliberately **absent** (interim notes on the ticket: no healing-done row in the MVP).
- Keep the file under ~3 MB. Drop fields rather than ship raw events.
