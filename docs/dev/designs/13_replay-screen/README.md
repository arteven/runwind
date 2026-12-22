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
- **Synced:** one player: frame back, play, frame forward, clock (`10:02.4 / 27:56`), a Run overview (Pulls, deaths, the view window in teal), then the **View settings** icon. Speed and zoom moved into its menu; see [Timeline zoom and follow](#timeline-zoom-and-follow-binding).
  - The clocks have digits of one width and take the room of the widest time they can show, so nothing beside them moves as they run.
  - At its right end is the **Sync status icon** with a ▾. Its menu shows the status, then **Resync** and **Key start is here**.
- **Resync** unlinks video and timeline, and the bar splits into two players:
  - **Video** (left): frame step, play, the stream time, its own scrubber.
  - **Timeline** (right): play, the timeline time, the overview with a dashed white playhead.
  - **Sync** (centre): a teal link-icon button with a ▾. Its menu holds **Sync here** (this frame = the timeline playhead), **Key start is here** (this frame shows countdown "1") and **Restore previous Sync** (shown only when a previous Sync exists; Esc).
  - While unlinked, the video panel has a teal outline and the timeline playhead is dashed white, labelled "unlinked".
- **Sync status icon:**
  - amber ≈ **Estimated** (Twitch, from the Raider.IO offset − 1.7 s)
  - teal ✓ **Synced by you**
  - teal ✓ **Synced from the recording** (a recorded Run: the recording's clock, good to about 0.2 s; Resync turns it into Synced by you)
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
- **Spikes:** a faint red band, with a chip on the time axis. Clicking the chip seeks to just before the Spike; see [Stepping between Spikes](#stepping-between-spikes-deaths-and-near-deaths-binding).
- **Playhead:** solid teal with a time tag.
- Label column ~170 px. Compact lanes 24–28 px, sub-rows 16–24 px; rows grow into spare height. Those are sizes at the boards' 1280 px width. Where a bigger window has spare height, the rows that hold marks and the marks themselves (icons, deaths, Near-deaths, bars) are drawn larger, as large as lets every row still fit: at most twice, and no more than the window is wider than the boards'. Words keep their size, as do the axis and Pull rows. An expanded Enemy row keeps room for the Pull with the most abilities, so the size holds as the Replay plays.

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
  - The play bar is play, clock, Run overview and the View settings icon (speed and zoom are in its menu). The timeline runs on its own clock with speed and takes all the remaining height. Rows grow into spare height; leftover lane height stays empty ground.
- **YouTube first Sync:**
  - The Replay opens straight in the Resync split with the Sync icon Unlinked.
  - The Sync menu has only **Sync here** and **Key start is here**: no divider and no Restore previous Sync, since there is no previous Sync. No hint text.
- **Row chooser:**
  - A popover on the checklist icon in the lane header: a muted "Healer rows" header, one line per row with a checkbox (teal when on), a hairline, then a quiet "Reset". No descriptions.
  - The choice applies to every player of that role.
- **No game data yet:**
  - The category rows stay and read a muted "Needs game data": healing & raid CDs, defensives, externals.
  - Everything derived from the Log alone still shows: dispels & interrupts, debuffs, casts, mana, deaths and Near-deaths.
  - Compact lanes keep only deaths and Near-deaths. The Enemy abilities sublabel reads "Needs game data" and only the casts the Log promotes (those just before a death or Near-death) remain.
  - When the download finishes the timeline rebuilds by itself. The status bar icon is the teal ring and shows progress.
- **Build:** no indicator unless it runs over ~300 ms, then a ring where the timeline goes.
- **Rate-limited and private Logs:** an amber line on the Log's status line ("Warcraft Logs points used up · resumes hh:mm") and a red inline line under the field for a private Log. Both are in the Library-side boards; the same lines appear under the attach field in the Replay.

## Timeline zoom and follow (binding)

From [Timeline zoom and follow: limits, the zoomed-out look, and how the view tracks the playhead](https://github.com/arteven/runwind/issues/25). It was decided on an interactive prototype on [`prototype/timeline-zoom`](https://github.com/arteven/runwind/tree/prototype/timeline-zoom/prototypes/timeline-zoom), which runs on Run A's real Log; screenshots are in its `shots/` folder. Where the boards differ, these rules win. The boards still draw speed and zoom in the play bar and a sliders icon in the run header.

**Play bar and View settings**
- The play bar is frame back, play, frame forward, the clock, the Run overview, then the **View settings** icon (sliders) at its right end.
  - Speed and zoom `−` `+` leave the bar.
  - The run header loses its sliders icon.
- Two things appear only when needed:
  - the speed as muted text ("2×") when it isn't 1×
  - a **Jump to playhead** crosshair (teal outline, tooltip "Jump to playhead (F)") when the playhead is out of view
- The View settings menu opens above the icon if there's room, otherwise below it, over the timeline. Its lines, with each key in muted text:
  - **Speed** with `[ ]`: segments 0.5× · 1× · 2× · 4×
  - **Zoom** with `− +`: segments − · span (`3:00`) · +
  - **Whole Run** with `0`
  - a hairline
  - **Follow** with `⇧F`: Page, Scroll, Edge scroll, Stay put
  - a hairline
  - **Zoomed out** with `M`: Merge, Bin, Thin
  - a hairline
  - a quiet **Timeline settings…**, which opens Settings → Timeline
- Speed and zoom clicks leave the menu open, so it can zoom several steps. Each line has a one-line tooltip.

**Zoom**
- **Limits:**
  - Widest is the whole Run plus ~2%.
  - Narrowest is a 5 s window. There, the axis draws faint 60 fps frame ticks once they're ≥ 3 px apart.
- **Mouse:**
  - The wheel zooms around the cursor. Shift+wheel or a horizontal wheel pans.
  - Settings can swap this: the wheel pans and Ctrl+wheel zooms.
  - Dragging pans. A click (under 4 px of movement) seeks.
- **Run overview:** drag the teal window to pan, drag its edges to zoom, click elsewhere to seek.
- **Keys:** `+` / `−` zoom ×1.5, anchored on the playhead when it's visible, else on the centre.
- **Axis:** steps of 0.5 s, 1, 2, 5, 10, 15, 30 s, then 1, 2, 5 min. Labels carry tenths (`10:02.4`) for windows under 10 s.
- **Saved:** the span is one global setting, the last one used. Every Run opens at Key start with it.

**Follow** (a user setting, default **Page**)
- **Page:** the playhead crosses a still view. At ~95% of the width the view jumps one window forward, landing the playhead at ~5%.
- **Scroll:** the playhead is pinned at 30% and the content scrolls under it.
  - A pan turns follow off.
  - `F`, a seek, or the moving playhead reaching the 30% line turns it back on.
  - Wheel zoom keeps follow on, anchored on the playhead.
- **Edge scroll:** the playhead moves freely until 80% of the width, then the view scrolls to hold it there.
- **Stay put:** the view never moves on its own.
- **In every mode:**
  - In Page and Edge scroll nothing moves while the playhead is out of view.
  - A seek that lands outside the view always brings the view to it.
  - `F` (Jump to playhead) recentres the playhead: at 10% in Page and Stay put, 30% in Scroll, 50% in Edge scroll.

**Zoomed-out look** (a user setting, default **Merge**)
- **Merge:** in each row, point marks that would overlap join into one rounded bar. The bar takes the dominant category's colour and shows its count inside when it fits.
  - Merge applies at every zoom.
  - So the default 3-minute window shows count bars where the boards draw stacked squares.
- **Bin:** each row is cut into 4 px columns. Each column's height scales with its count (log), coloured by the highest-priority category in it.
- **Thin:** marks are placed by priority (deaths > Near-deaths > key Enemy abilities > cooldowns > casts), then by time.
  - A mark that would collide is dropped.
  - The row shows a muted "+n hidden" at its right end.
- **Icons or ticks:** point marks are icons while the window is at most the icon threshold, and 2 px ticks beyond it.
  - The threshold is a user setting: 30 s, 1 min, 90 s, 3 min or 5 min.
  - It is the window on the boards' plot. A wider plot keeps icons for a proportionally longer window: twice as wide, twice as long.
  - The default is 3 min, so the boards' window keeps its icons.
- **Never merged or dropped:**
  - Duration marks (buffs, debuffs, Lust, cast bars) stay bars, unioned where they overlap.
  - Deaths and Near-deaths are never merged or dropped.
- **Tooltips:**
  - a mark shows its ability name and time
  - a merged bar or a column shows "N casts · m:ss–m:ss", then up to five ability names with counts

**Keys** (fixed in the MVP, not rebindable)

| Key | Action |
|---|---|
| Space | Play / pause |
| `,` `.` | Frame back / forward |
| ← → | Seek 5 s (the video's during a Resync) |
| `+` `−` | Zoom |
| `0` | Whole Run |
| `F` | Jump to playhead |
| `⇧F` | Next follow mode |
| `M` | Next zoomed-out look |
| `[` `]` | Speed down / up |
| Backspace | Speed 1× |
| PgUp PgDn | Previous / next Spike |
| `⇧PgUp` `⇧PgDn` | Previous / next death or Near-death |

The speed keys are mpv's, and so are PgUp / PgDn (mpv's previous / next chapter). A key that changes something the screen doesn't otherwise show (follow mode, zoomed-out look) puts a muted note beside the View settings icon ("Follow: Scroll"), which fades after ~1.5 s. It isn't a toast: there's no panel and no dismiss.

The keys work the same in both windows. With the video detached, whichever Replay window has focus, main or video, takes every key in the table, Esc included during a Resync. Both windows hand keys to the one Replay, so focus never changes what a key does. A text field with focus, such as the Replace Log field, keeps its own keys. The fading note always shows beside the View settings icon in the main window.

**Settings → Timeline:** a new category after Game data. It has four one-line rows, each a dropdown with no helper text:
- Follow playhead
- Zoomed out
- Mouse wheel ("Zooms (Shift pans)" / "Pans (Ctrl zooms)")
- Icons up to

They're the same settings the menu changes, applied at once.

## Stepping between Spikes, deaths and Near-deaths (binding)

From [How to step between Spikes](https://github.com/arteven/runwind/issues/35). The boards draw the Spike chips but none of this; no board is redrawn for it.

- **Landing point:** every step and every Spike-chip click seeks to a fixed **3 s lead-in** before the moment: the Spike's start, or the time of the death or Near-death. It is never earlier than the start of the timeline. The lead-in isn't a setting.
- **Spike chip click:** seeks to the Spike's landing point, wherever on the chip the click falls. A click on the faint band across the lanes is an ordinary timeline click and seeks where it lands.
- **Keys:** PgUp / PgDn step between Spikes. ⇧PgUp / ⇧PgDn step between deaths and Near-deaths together, of all five party members, tracked or not, in time order.
- **No play-bar buttons.** The chips are the visible control. The chip's tooltip is "Spike m:ss–m:ss", then muted lines for its top abilities and "Previous / next: PgUp PgDn".
- **Next and previous** count from the playhead: next is the first landing point more than 0.5 s after it, previous the last one more than 0.5 s before it. So a step from a landing point moves on, and deaths within 0.5 s of each other are one step. There is no wrap.
- **At either end** nothing moves, and the fading muted note says "No later Spike" / "No earlier Spike" (or "… death or Near-death").
- **A step is a seek:**
  - play or pause stays as it was;
  - the zoom doesn't change, and a landing outside the view brings the view to it, as for any seek;
  - with no Footage it moves the internal clock.
- **In the Resync split** a step moves the timeline playhead only, like a timeline click, so Sync here can pair a death with the video frame.
- **The sets follow the RunModel:** a new Near-death threshold rebuilds the Run, and the steps use the new Near-deaths.

## Viewing and editing the sources

The `*.dc.html` files are the design canvas's source. `support.js` is a small stand-in for the canvas runtime, so they open in a plain browser. `<dc-import>` loads `Timeline.dc.html` over HTTP, so serve the folder:

```bash
python3 -m http.server 8000 --directory docs/dev/designs/13_replay-screen
```

Then open `http://localhost:8000/Main.dc.html`. To re-render a PNG, screenshot the page at the board's size (1280×720, device scale 1).
