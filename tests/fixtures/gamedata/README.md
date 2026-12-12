# Game-data excerpts

Real rows of real tables, cut down to the few spells the tests ask about. Each file keeps the header row
wago.tools serves, so the parsers read it as they read the whole table.

## `db2/`

- **Source:** `https://wago.tools/db2/<table>/csv?build=12.1.7.71423` (retail).
- **Downloaded:** 2026-12-12.
- **Rows:** the spells the tests name, the spells their descriptions refer to, and the lookup rows those
  point at (`SpellCategory`, `SpellCastTimes`, `SpellDuration`, `SpellRadius`). `SpellDispelType` is whole.

The spell data is Blizzard's. Runwind never ships it: the app downloads it to the user's own machine.
