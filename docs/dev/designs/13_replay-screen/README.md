# Replay screen design boards

Design boards for the **Replay** screen, from [Replay screen design boards](https://github.com/arteven/runwind/issues/13) on the map [Wayfinder: Replay MVP](https://github.com/arteven/runwind/issues/1). They are what an implementer builds against, and what the running app is compared with by eye (see [Letting an agent see the Avalonia app](https://github.com/arteven/runwind/issues/18)).

The boards use sample **Run** A: Den of Nalorakk +24, US, Dec 5, Log `CX2H3BzaRfc6gykG` fight 6. The timeline shows 9:30–12:30 with the playhead at 10:02.4, just before Pookiexo (the healer) dies at 10:09.8. All marks come from the real Log. Lanes and Enemy-ability rows follow [Tracked player lanes](https://github.com/arteven/runwind/issues/10) and [Enemy abilities: what shows by default](https://github.com/arteven/runwind/issues/11).

## Boards

| Image | Source | State |
|---|---|---|
| ![](Main.png) | `Main.dc.html` | **Video docked, synced.** One window: run header, Footage bar, video, one play bar, timeline. |
| ![](MainResync.png) | `MainResync.dc.html` | **Resync: video and timeline unlinked**, with the Sync menu open. |
| ![](MainDetached.png) | `MainDetached.dc.html` | **Video detached, main monitor.** The timeline takes the window. Sync status menu open. |
| ![](VideoWindow.png) | `VideoWindow.dc.html` | **Detached video window**, on a second monitor (for example above). |
| ![](Timeline.png) | `Timeline.dc.html` | **Shared timeline component**, imported by the three main-window boards. |
| ![](SyncIcons.png) | `SyncIcons.dc.html` | **Sync status icon**, its three states and tooltips. |
| ![](NoFootage.png) | `NoFootage.dc.html` | **No Footage.** Timeline only, on its own clock with speed. |
| ![](FootageUnavailable.png) | `FootageUnavailable.dc.html` | **Footage unavailable.** Same layout, the Footage bar kept; the reason in its tooltip. |
| ![](Resolving.png) | `Resolving.dc.html` | **Footage resolving.** A ring in the Footage bar, the video band empty, the rest live. |
| ![](Reconnecting.png) | `Reconnecting.dc.html` | **Reconnecting** a dead stream: the picture dimmed, a ring and "Reconnecting…". |
| ![](FirstSync.png) | `FirstSync.dc.html` | **YouTube Footage waiting for its first Sync.** Opens in the Resync split, Sync menu open. |
| ![](FootagePicker.png) | `FootagePicker.dc.html` | **Footage picker open**, with an unavailable Footage and its tooltip. |
| ![](RowChooser.png) | `RowChooser.dc.html` | **Row chooser open** on the healer's lane. |
| ![](NoGameData.png) | `NoGameData.dc.html` | **No game data yet** (first run, still downloading). |

All boards are 1280×720 at 1×, dark, except the two component boards. The eight state boards (from `NoFootage` on) include the 24 px status bar; the video band is 252 px tall there so the whole timeline still fits. `Timeline.dc.html` gained two props, `nogamedata` and `chooserOpen`; both default off, so the older boards render as before.

## What the boards settle (binding)

**Layout**
- The main window is a column: run header (44 px), Footage bar, video, play bar, timeline. There is no side panel, and event details live in the timeline's tooltips.
- The video sits centred in a full-width dark band. The Footage bar above it holds the Footage picker (POV name, platform ▾) and a **Detach** icon.
- **Detach** moves the video into its own window: the Footage picker, the clock, **Dock to main window**, and the picture. Nothing else is in that window. The main window then gives the freed height to the timeline. A chip in the run header ("Pookiexo POV in its own window · Dock") brings it back.

**Play bar and Sync.** The play bar sits between the video and the timeline. All Sync controls live there, in the main window, docked or detached.
- **Synced:** one player: frame back, play, frame forward, clock (`10:02.4 / 27:56`), a Run overview (Pulls, deaths, the view window in teal), speed, zoom.
  - At its right end is the **Sync status icon** with a ▾. Its menu shows the status, then **Resync** and **Key start is here**.
- **Resync** unlinks video and timeline, and the bar splits into two players:
  - **Video** (left): frame step, play, the stream time, its own scrubber.
  - **Timeline** (right): play, the timeline time, the overview with a dashed white playhead.
  - **Sync** (centre): a teal link-icon button with a ▾. Its menu holds **Sync here** (this frame = the timeline playhead), **Key start is here** (this frame shows countdown "1") and **Restore previous Sync** (shown only when a previous Sync exists; Esc).
  - While unlinked, the video panel has a teal outline and the timeline playhead is dashed white, labelled "unlinked".
- **Sync status icon:**
  - amber ≈ **Estimated** (Twitch, from the Raider.IO offset − 1.7 s)
  - teal ✓ **Synced by you**
  - grey broken link **Unlinked**
  - Each state has its own tooltip, shown on `SyncIcons.png`.
- Menus are one line per item, with no descriptions. Explanations belong in tooltips.

**Timeline**
- Rows from the top:
  - time axis with Spike chips
  - Pulls (boss purple, trash slate)
  - Enemy abilities (one compact row, dangerous only by default; interrupted casts dimmed and struck through)
  - one lane per party member
- A tracked lane expands in place into its role's rows. Tank rows are one per defensive with its uptime. The healer's rows are healing & raid CDs, defensives, externals, dispels & interrupts, debuffs, casts and mana.
- **Choosing rows:** a checklist icon in a tracked lane's header picks that role's rows. A ⊘ on hover hides one row for that role (shown on the healer's Casts row).
- **Deaths:** a white skull on a red circle, with a dashed red line across the lanes. A selected event gets a teal ring.
- **Near-death:** an orange triangle.
- **Lust window:** yellow hatching with a "Lust m:ss" tag.
- **Spikes:** a faint red band.
- **Playhead:** solid teal with a time tag.
- Label column ~170 px. Compact lanes 24–28 px, sub-rows 16–24 px; rows grow into spare height.

**Colour roles**

| Role | Value |
|---|---|
| Ground / surfaces | `#0f1214` / `#14181b`, `#121619` |
| Lines | `#242b30` |
| Ink / muted ink | `#e4e9ec` / `#93a0a8` |
| Accent (playhead, Sync, tracked, selection) | teal `#2dd4bf`, ink on accent `#04201c`, soft `#12302b` |
| Estimated / warning | `#f2c25b` on `#2b2410` |
| Death / near-death | `#ff4d4d` / `#ff9f43` |
| Boss Pull / trash Enemy ability | `#c77dff` / `#ff8a3d` |
| Lust | `#ffd24a` |

Cooldown categories keep the colours from the lanes prototype: healing `#6fcf75`, personal `#f2b84b`, external `#4fc3f7`, dispel `#b39ddb`, interrupt `#ef8a5a`. Raid moves off teal to `#9ad1ff`, so it doesn't read as the accent. Class colours appear only as a 3 px bar beside a name, never as text colour.

## Illustrative only

- **Spell icons** are plain squares. The app draws the real game icons at the same size, with the category-coloured border and duration bar.
- **The video** is a placeholder gradient. Headless renders can't draw the libmpv surface.
- **The font** is Inter (from Google Fonts here; the app embeds `Avalonia.Fonts.Inter`). Exact pixels, the sample Run and the 3-minute window are examples.
- **Open menus and the hover ⊘** are drawn open only to show them.

## Changes to earlier decisions

These boards replace the Sync controls listed in [Sync anchor: what is 'key start' on both sides](https://github.com/arteven/runwind/issues/9). The ±0.1 s / ±1 s nudges, "Align this event here" and one-level undo are gone. What stays:
- **Sync:** a single Anchor, set by **Sync here** (any video frame ↔ the timeline playhead) or **Key start is here**.
- **Resync:** unlink, then match the video and the timeline by hand.
- **Restore previous Sync:** cancel a Resync.

The Replay window gains the app status bar (24 px) at the bottom from [Screens around the Replay](https://github.com/arteven/runwind/issues/23). The timeline gives up that height. These boards predate it.

## States: errors, loading, no Footage (binding)

From [Errors, loading and the Replay states](https://github.com/arteven/runwind/issues/24). Boards are listed above; the rules are in [`../GUIDELINES.md`](../GUIDELINES.md) (Loading and unavailable). The missing Log is drawn in [`../23_screens-around-replay`](../23_screens-around-replay/README.md) (`MissingLog.png`, `PrivateLog.png`).

- **Footage resolving** (every open):
  - A 14 px teal ring sits after the POV and platform in the Footage bar. The video band is plain `#08090a`, with no picture.
  - The timeline and play bar are live at once: scrub, hover, zoom.
  - Play queues playback, which starts when the stream is ready.
- **Reconnecting:**
  - The picture is held at ~40%, with a ring and "Reconnecting…" in its top-left. The play button shows pause and the clock is frozen.
  - It resumes at the same position.
  - If the re-resolve fails, that Footage becomes unavailable and the Replay pauses at the current position.
- **Unavailable Footage** (removed, private, yt-dlp or Deno missing):
  - The picker shows the POV and platform struck through and muted, then a red ! icon. The reason is in its tooltip: "Footage unavailable", then "Twitch: the VOD was removed · checked on open".
  - In the picker menu the item is struck through, muted and disabled, with the red ! at its right and the same tooltip.
  - If **no** Footage of the Run can play, the Replay collapses to timeline only, exactly like a Run with no Footage, but keeps the Footage bar so the reason is one hover away.
  - A missing tool reads "yt-dlp not found" / "Set its path in Settings → Tools". No separate board.
- **No Footage:**
  - No Footage bar, no video band, no frame step and no Sync icon (nothing to sync).
  - The play bar is play, clock, Run overview, speed and zoom. The timeline runs on its own clock with speed and takes all the remaining height. Rows grow into spare height; leftover lane height stays empty ground.
- **YouTube first Sync:**
  - The Replay opens straight in the Resync split with the Sync icon Unlinked.
  - The Sync menu has only **Sync here** and **Key start is here**: no divider and no Restore previous Sync, since there is no previous Sync. No hint text.
- **Row chooser:**
  - A popover on the checklist icon in the lane header: a muted "Healer rows" header, one line per row with a checkbox (teal when on), a hairline, then a quiet "Reset". No descriptions.
  - The choice applies to every player of that role.
- **No game data yet:**
  - The category rows stay and read a muted "Needs game data": healing & raid CDs, defensives, externals, dispels & interrupts.
  - Everything derived from the Log alone still shows: debuffs, casts, mana, deaths and Near-deaths.
  - Compact lanes keep only deaths and Near-deaths. The Enemy abilities sublabel reads "Needs game data" and only the casts the Log promotes (those just before a death or Near-death) remain.
  - When the download finishes the timeline rebuilds by itself. The status bar icon is the teal ring and shows progress.
- **Build:** no indicator unless it runs over ~300 ms, then a ring where the timeline goes.
- **Rate-limited and private Logs:** an amber line on the Log's status line ("Warcraft Logs points used up · resumes hh:mm") and a red inline line under the field for a private Log. Both are in the Library-side boards; the same lines appear under the attach field in the Replay.

## Viewing and editing the sources

The `*.dc.html` files are the design canvas's source. `support.js` is a small stand-in for the canvas runtime, so they open in a plain browser. `<dc-import>` loads `Timeline.dc.html` over HTTP, so serve the folder:

```bash
python3 -m http.server 8000 --directory docs/dev/designs/13_replay-screen
```

Then open `http://localhost:8000/Main.dc.html`. To re-render a PNG, screenshot the page at the board's size (1280×720, device scale 1).
