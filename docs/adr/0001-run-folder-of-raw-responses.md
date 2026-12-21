# A Run is a self-contained folder of raw responses

Each **Run** in the **Library** is one folder, named by a ULID. It holds `run.json` (locators, Footage, Syncs, Tracked player changes, a list summary (including, for a recorded Run, the character you played it as: the Library lists Your characters from every Run at startup, without opening any), a schema version), the Raider.IO snapshot (`rio.json.gz`) and the Log's raw Warcraft Logs responses (`log/<report>-<fight>/*.json.gz`). Pulls, lanes, Spikes, categories and everything else derived is rebuilt from the raw responses each time the Run opens and is never stored, so a parser or rule change needs no refetch and no data migration. The Log is kept with the Run rather than in a disposable cache, because Warcraft Logs archives old reports and a refetch may fail. There is no database: the Library is scanned into memory at startup, and later additions (notes, AI analysis) arrive as new files in the folder.

## Considered Options

- **SQLite library (Run, Footage, Sync tables) with blobs or side files**: better for queries across Runs, but every shape change needs a migration, and the useful cross-Run queries need derived data, which isn't stored.
- **Storing the parsed domain model**: faster opens, but every change to parsing or categorisation would need a migration or a refetch. Parsing ~7 MB of JSON per open is cheap; add a derived cache only if measurements demand it.
