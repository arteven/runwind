# Linking an enemy damage spell to the cast that caused it

Task ticket [#56](https://github.com/arteven/runwind/issues/56), follow-up to [#31](https://github.com/arteven/runwind/issues/31) and the danger rules in [#30](https://github.com/arteven/runwind/issues/30). Researched on 2026-12-11. The decision belongs to the owner.

**Question.** A Log promotes the spell id in a damage event (killing blow, or Near-death: health at or below 10% after the hit, no death within 5 s). The Enemy ability the user sees is the cast. Which link turns a promoted damage id into the cast id(s) to flag as dangerous at every cast?

## Answer in brief

- **Promoted damage ids on the sample Runs: three.** Razor Dive 1238439 (Run A), Echoing Maul 1242887 (A and B), Feast of Misery 1238725 (B). Each has exactly one cast id in the Log from the same NPC: 1238440, 1242860, 1238687.
- **DB2 `SpellEffect` trigger-spell chains find only one of the three** (Razor Dive). Echoing Maul and Feast of Misery are not trigger links in DB2.
- **DB2 spell text finds all three.** The cast's tooltip is `$@spelldesc<damage id>` (Blizzard's own "show this spell's description" token in `Spell.Description_lang`). That is a first-party, build-specific, one-hop link: `1242860 -> 1242887`, `1238687 -> 1238725`, `1238440 -> 1238439`.
- **Same name from the same source actor within a Pull also finds all three**, with no game data at all.
- **MDT and the boss mods do not link.** They list the NPC's spells (sometimes the cast id, sometimes the damage id), but never both ends of one ability.
- **Over all 22 "split" damage ids on both Runs** (damage id the NPC never casts itself): name 14, DB2 text 14, DB2 trigger 5. 8 have no cast at all, so no method can link them.

## Method

- **Runs.** Run A: Den of Nalorakk +24, report `CX2H3BzaRfc6gykG` fight 6. Run B: report `Rq8vjW6TXLaMwYPA` fight 1 (see [#6](https://github.com/arteven/runwind/issues/6)). Run A's second upload was not used.
- **Log data.** Warcraft Logs v2 API, `Casts` (enemies), `DamageTaken` (friendlies, with `includeResources` for `hitPoints`), `Deaths`, plus `masterData` actors/abilities and `dungeonPulls`. Cost 17.6 points for both Runs. Raw responses stay outside the repo (they need an API key).
- **Promotion** as in the prototype's builder (`prototypes/tracked-player-lanes/data/build/build.py` on `prototype/tracked-player-lanes`): killing blow is `killingAbilityGameID` of a death event. Near-death is an NPC hit on a player with `hitPoints / maxHitPoints <= 0.10`, damage plus absorbed above 0, no death of that player within 5 s.
- **DB2** from `https://wago.tools/db2/{table}/csv?build=12.1.7.71401` (live retail on 2026-12-10, no key): `SpellEffect`, `Spell`, `SpellName`. Column definitions: [WoWDBDefs `SpellEffect.dbd`](https://github.com/wowdev/WoWDBDefs/blob/master/definitions/SpellEffect.dbd).
- **Addon data**: LittleWigs, DBM-Dungeons and MDT at the commits pinned in [`ability-categories.md`](ability-categories.md).
- **Reference answer.** There is no independent ground truth, so the reference for "the cast" is the cast event (`cast` or `begincast`) of the same NPC type in the same Log whose name equals the damage ability's name, cross-checked against the DB2 spell text. For the three promoted ids both agree, so I treat them as correct.

## Promoted damage ids

Counts are hits that promoted the id. Run A: Razor Dive 1 kill and 1 near-death (Keen-Eyed Striker, NPC 241816); Echoing Maul 1 kill and 4 near-deaths (Nalorakk, 246404). Run B: Feast of Misery 1 near-death (Spirit of Hunger, 245855); Echoing Maul 1 near-death.

| Damage id | Runs | Cast id in the Log | DB2 trigger (`EffectTriggerSpell`) | DB2 spell text (`$@spelldesc`) | Same name, same source, same Pull | MDT NPC list | LittleWigs / BigWigs / DBM | WCL ability metadata |
|---|---|---|---|---|---|---|---|---|
| 1238439 Razor Dive | A | 1238440 | **hit**, 1 hop (effect 64 on 1238440) | **hit**, 1 hop | **hit** | lists 1238439 only; cast 1238440 absent: miss | LW trash and DBM key on 1238439 (damage/debuff id), no mention of 1238440: miss | same name, icon and school; no link field |
| 1242887 Echoing Maul | A, B | 1242860 | **miss** (1242860 is effect 3, dummy; 1242887 is a plain damage effect) | **hit**, 1 hop | **hit** | lists 1242860 among 7 ids, not 1242887: cast is listed, link is not | LW and DBM key on 1242860 (cast) and aura 1242869; 1242887 never appears: miss | same name and icon, school differs (1 vs 8) |
| 1238725 Feast of Misery | B | 1238687 | **miss** | **hit**, 1 hop | **hit** | lists 1238687 and 1238760; not 1238725: cast listed, link not | LW trash line is `{1238687, header = 245855, tip = ...SpellName(1238725)}`, so both ids sit on one line, but only as a name lookup | same name, icon, school |

False links. None among the three, under any method, when the target is restricted to casts that NPC makes in the Log. Unrestricted, the DB2 text method also returns spells the NPC never casts in these Runs: 1242868 and 1242869 for Echoing Maul (1242869 is the mark debuff, whose text says "Upon expiration, inflicting $1242887s1"), and 1249737 for Feast of Misery. Filter by "this NPC cast it in the Pull" or by NPC id and they vanish.

Multi-hop. None of the three needs more than one hop.

## Coverage over every NPC damage id on both Runs

35 distinct (NPC, damage id) pairs hit the party, excluding melee (1, 1311572) and fall damage. 13 are also cast under the same id by that NPC, so the id already is the cast. The other 22 are "split".

| Method (22 split ids) | Links found | Agrees with the name reference | Ambiguous (more than one cast) | Notes |
|---|---|---|---|---|
| Same name, same source, same Pull | 14 | n/a (reference) | 2 | Frozen Tempest 1235658 gives 1235656 and 1297749; Overwhelming Onslaught 1297793 gives 1297792 and 1243569 |
| DB2 spell text, 1 hop | 14 | 13 of 13 | 2 (the same two) | Also links Echoing Fury 1243408 to Fury of the War God 1243002 (different name, plausible, unverified). Misses Earthquake 1247367 at 1 hop (found at 2 hops via 1247366) |
| DB2 trigger spell | 5 | 5 of 5 | 0 | Razor Dive, Rumbling Ward, Frozen Tempest, Searing Magma, Overwhelming Onslaught. Never wrong, but misses 9 links that the text and name methods find |
| MDT NPC list | 0 as a link | n/a | n/a | Damage id listed for the NPC in 9 of 22; the Log cast id listed in 12 of 22 (only 2 ids need both) |

- **8 of 22 have no cast event at all**: Toxic Spores, Rotten Supplies, Frostbite, Raging Squall, Rimeshatter, Harsh Winter, Volatile Flames, and the Winter Squall's ground effect. They are ground effects, auras or passive hits. No method can link them; the damage id has to stand as its own Enemy ability.
- **DB2 trigger false link in the other direction.** For Shoot 1246847, which the Bonded Beasttamer casts itself, DB2 says 1266207 triggers it. A trigger-first lookup returns a second cast id for an ability that already had one.
- **Multi-hop, not promoted**: Forceful Slam 1297797 reaches 1243569 and 1297792 by text at 2 hops; Echoing Fury reaches 1243011 and 1243273 at 2 hops. Both are shared-description families, so multi-hop adds ambiguity more than coverage.

## The two earlier id splits (from [#31](https://github.com/arteven/runwind/issues/31))

- **Scavenge**: 1239352 has the text `$@spelldesc1239394`, so the text method links it in one hop. No trigger link.
- **Volatile Totem 1247376 vs 1309925**: neither text nor trigger links them. Both are summon spells (different texts, "creates multiple totems"); the damage is Volatile Flames 1309931, which has no cast in the Log. Only a name match from the summoned NPC would help, and the NPC (272074) casts nothing.

## Other primary sources checked

- **WCL ability metadata** (`masterData.abilities`): `gameID`, `name`, `icon`, `type` (school). Cast and damage ids of one ability share name and icon in all three cases, but no parent or link field exists. Damage events carry `abilityGameID` only (no cast id, no parent).
- **MDT**: `["spells"]` per NPC id is a flat set of ids, authored by hand. It mixes cast ids (Nalorakk 1242860, Spirit of Hunger 1238687) and damage ids (Keen-Eyed Striker 1238439, Magma Totem 1246825). It can narrow a Log cast to its NPC, not to its damage.
- **LittleWigs, BigWigs, DBM**: option ids are whatever the author found on Wowhead (cast for Nalorakk and Feast of Misery, damage id for Razor Dive). The Midnight boss timeline API passes `eventInfo.id`, not a spell link.

## Recommendation

For the owner to decide.

1. **Primary link: same name, same source actor, same Pull**, on the Log alone. It needs no game-data download, and it covered every promoted id plus 14 of 22 split ids. Resolve a promoted damage id to the **set** of cast ids that match, never to one: Overwhelming Onslaught and Frozen Tempest have two cast ids each, and a promotion should flag both.
2. **Secondary link: DB2 `Spell.Description_lang` references `$@spelldesc<id>`** (1 hop), used when the name method finds nothing, for example Echoing Fury (cast name differs). Restrict candidates to spells that NPC cast in the Log. Add `SpellEffect` trigger spells (effect 64, `EffectTriggerSpell`) as a third, cheap source; it never produced a false link but covers only 5 of 22.
3. **Damage ids with no cast** (8 of 22) stay their own Enemy ability. A promoted one is dangerous at every hit.
4. **Do not use MDT or boss-mod lists for the link.** Keep them as danger flags and NPC grouping only.
5. **Store the link** per Log (the cast set per damage id), so a promoted ability resolves to the cast at timeline build time. Promotion across Runs, if the owner wants it, would need the DB2 method, because the name method needs a Log with the cast in it.

## Open unknowns

- **Two Runs, one dungeon.** Both are Den of Nalorakk +24. Dungeons with more trigger-heavy abilities are unseen.
- **Only three promoted ids.** The sample is small. 22 split ids give a wider, but unpromoted, coverage view.
- **No independent ground truth.** The cast reference is name plus text agreement. A real failure case would be two different abilities of one NPC sharing a name.
- **The name method depends on both ids being logged with the same name.** It breaks if Blizzard renames either spell, and fails for Echoing Fury (cast is Fury of the War God).
- **The `$@spelldesc` link is a tooltip convention, not a documented game-data contract.** It also exists on build 12.1.7.71401 only; other builds not checked.
- **Pull window.** Cast and damage were matched within `dungeonPulls` with a 2 s tail. Cross-Pull casts are not covered.
- **Pet and summon casters** (Volatile Totem) cast nothing under the summoned NPC, so neither source resolves.
