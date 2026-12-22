# Game-data excerpts

Real rows of real tables, cut down to the few spells the tests ask about. Each file keeps the header row
wago.tools serves, so the parsers read it as they read the whole table.

## `db2/`

- **Source:** `https://wago.tools/db2/<table>/csv?build=12.1.7.71423` (retail).
- **Downloaded:** 2026-12-12. The rows of Sated (57724) and Bloodlust (2825), and `SpellLabel`, on 2026-12-13
  from the same build. `JournalEncounter`, `JournalEncounterSection` and `EncounterEvent`, on 2026-12-13 from the same
  build.
- **Rows:** the spells the tests name, the spells their descriptions refer to, and the lookup rows those
  point at (`SpellCategory`, `SpellCastTimes`, `SpellDuration`, `SpellRadius`). `SpellDispelType` is whole.
  `SpellLabel` holds the labels of Bloodlust and Sated, and every row of label 933, which the debuffs a Lust
  leaves share.
- **`ManifestInterfaceData`**, from `https://wago.tools/db2/ManifestInterfaceData/csv?build=12.1.7.71586` on 2026-12-22: only the
  rows of the icon files that `SpellMisc.SpellIconFileDataID` names for the spells above. In the whole table (about 143,000
  rows) it maps a file id to the icon's name (`Spell_Holy_FlashHeal.blp`).

The spell data is Blizzard's. Runwind never ships it: the app downloads it to the user's own machine.

## `omnicd/`

- **Source:** `Spells_Mainline.lua` (`OmniCD/Modules/Spells/`) of OmniCD v2.8.35, from the zip of the
  [curseforge-mirror/omnicd](https://github.com/curseforge-mirror/omnicd/releases) release `v2026.12.13.07.19`
  (asset `omnicd-v2.8.35.1.zip`).
- **Downloaded:** 2026-12-13.
- **Lines:** a dozen real records the tests ask about (a class's defensives, externals, healing and raid cooldowns,
  and an interrupt, an offensive, dispels, a crowd control and a PvP trinket that are none of them), cut from their
  classes' tables. Their lines are
  as the addon has them: a cooldown per spec, a record broken over two lines, a comment, and a name where a number is
  expected (`E.HEALER_SPEC`).

OmniCD is all rights reserved (`X-License` in its `.toc`). Runwind never ships it: the app downloads the list to the
user's own machine. This excerpt is committed only as a test fixture.
