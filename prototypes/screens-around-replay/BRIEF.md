# PROTOTYPE brief: screens around the Replay

Throwaway UI prototype for issue [#23](https://github.com/arteven/runwind/issues/23), "Screens around the Replay: opening a Run, Library, Settings and first run", on the map [#1](https://github.com/arteven/runwind/issues/1). Read #23 with `gh issue view 23`. Branch `prototype/screens-around-replay`. Do not commit; the coordinator commits.

Runwind is a personal desktop app (C# + Avalonia, Linux first) for reviewing WoW Mythic+ runs. It is healer-focused, and plays a run's video in sync with its Warcraft Logs timeline. The **Replay** screen is already designed: see `docs/dev/designs/13_replay-screen/README.md` and `Main.png` there (look at the PNG). Use the vocabulary in `GLOSSARY.md`: Run, Library, Log, Footage, Sync, Replay, Pull, Tracked player. Never say "VOD", "report", "history" or "saved runs".

## What to build

One self-contained HTML file per variant, `prototypes/screens-around-replay/variant-<x>.html`. It is shown inside `index.html` (already written, don't edit it) in an iframe at exactly **1280×720**. It must open from `file://`, so no fetch/XHR and no modules. Load `./data.js` with a plain `<script src>` (already written, read it: `window.RW` holds the sample Runs, settings and error texts). Add sample data inline in your file if you need more.

Read `?state=` from `location.search` and render that state:

| state | what it shows |
|---|---|
| `first-run` | Brand-new user: no WCL API client set, no Runs in the Library, game data downloading for the first time (progress), tools found on PATH (yt-dlp found, Deno missing, which only matters for YouTube). What do they see, and how are they led to set up the WCL client (client id + secret from warcraftlogs.com/api/clients) and paste a first Run? |
| `library` | The Library with the 6 sample Runs. Browse, reopen, remove ("Remove from Library" deletes after a confirmation, no undo). Show per Run: dungeon +level, region, date, clear time vs timer, Timed/Depleted, roster (healer emphasised), whether the Log is attached, and the Footage count, availability and Sync status. A Run missing its Log must stand out. |
| `open` | The open-a-Run entry: one field for a **Raider.IO run link** (the only way to open a Run), plus an optional second field for the Warcraft Logs link. Empty or just pasted. |
| `open-error` | The Rio link failed (use `RW.openErrors.rio404`). The error shows **inline by the paste box** and no Run is created. |
| `opening` | Progressive opening, using `RW.opening`. The Run appears straight away from Raider.IO data. The **Log** and the **Footage** each get their own status line: Log downloading 3 of 7 requests; each Footage "checking availability with yt-dlp". |
| `missing-log` | A Run in the Library without a Log (the Blinding Vale one). Its Replay is disabled. A message names what's missing, with a field to paste the WCL link. Also offer browser links to find the Log: the Warcraft Logs character pages of the roster (they open in a browser, no API calls). |
| `log-mismatch` | The user pasted a WCL link that doesn't match. It is refused **inline** with `RW.logMismatch.reason`. The match rule is M+, dungeon, key level and clear time all equal. |
| `settings` | Settings: the WCL API client (client id, secret masked, connection status / points left, a test button, link to create a client); tool paths for yt-dlp, Deno and libmpv (found where, version, override path); game and addon data status per source (version, last check, "Update game data", one source whose new copy **failed its sanity check** so the old copy is kept, said plainly); the global **spell hide list** (player and Enemy spells, removable); "Reset view settings" (doesn't touch credentials); where the data lives (paths). |
| `replay` | How you get to and from the Replay. Show the Replay screen in this variant's shell. You may embed `../../docs/dev/designs/13_replay-screen/Main.png` as an `<img>` for the Replay body, but show the variant's own navigation chrome around or over it, and say what changes in the Replay header, if anything. The existing header has a back arrow ("Back to Library") at the left and a sliders icon ("View settings") at the right. |

Internal navigation works: clicking nav items, a Run, Settings and so on switches state. To switch, render the new state and call `parent.postMessage({state:'<name>'}, '*')` so the outer tabs follow. Nothing persists, and no real network calls.

## Style (binding, match the Replay boards)

Dark, compact, desktop app, not a web page. Inter, font-size 12px base, line-height 1.3, tabular numbers. Use the Google Fonts link as `Main.dc.html` does, falling back to system-ui. Colours are in `RW.colours`, and the colour-roles table in the boards' README says what each is for:
- teal `#2dd4bf` is the accent, for primary actions, focus and selection only
- amber means estimated or warning
- red means error or death
Class colours appear only as a 3px bar beside a name, never as text colour. Use small 16px stroke SVG icons like the boards. Menus have one line per item; explanations go in tooltips or quiet helper text. Copy is short, plain English, in sentence case. No emoji.

All names are pseudonymised, from `data.js`. Invent no real character names.

## Quality bar

This is a prototype, so skip abstractions. The JS can be crude. But every state must look like a believable, finished screen at 1280×720: nothing overflowing, nothing clipped, no empty half-screen by accident. Prototype annotations ("PROTOTYPE note: …") may sit in a small, clearly separate corner callout. Use them sparingly, where the variant makes a choice worth pointing out.

## Check your work by looking at it

Render every state headless and look at each PNG with the Read tool, then fix what looks wrong:

```bash
cd prototypes/screens-around-replay && mkdir -p /tmp/shots
for s in first-run library open open-error opening missing-log log-mismatch settings replay; do
  chromium --headless=new --no-sandbox --disable-gpu --hide-scrollbars --window-size=1280,720 \
    --virtual-time-budget=4000 --screenshot=/tmp/shots/<x>-$s.png "file://$PWD/variant-<x>.html?state=$s" 2>/dev/null
done
```

Google Fonts may be blocked in the sandbox; system-ui is fine for checking.

## Report back

Report in under 250 words: the structure of your variant, which states you're least sure of, and any decision you had to make that the brief didn't cover. List any open question for the user.
