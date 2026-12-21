# Screens around the Replay: design boards

Design boards for [Screens around the Replay: opening a Run, Library, Settings and first run](https://github.com/arteven/runwind/issues/23), on the map [Wayfinder: Replay MVP](https://github.com/arteven/runwind/issues/1). They are what an implementer builds against, and what the running app is compared with by eye. The guidelines in [`../GUIDELINES.md`](../GUIDELINES.md) apply: detail goes in tooltips, only exceptions are shown, status is one icon in the status bar, plain text, no decoration.

All boards come from one file, `screens.html`. The Replay screen itself is unchanged apart from the status bar (see [`../13_replay-screen`](../13_replay-screen/README.md)), so it has no board here.

## Boards

| Image | State |
|---|---|
| ![](FirstRun.png) | **First run.** Empty Library, Connect Warcraft Logs form, paste field disabled, status bar icon showing the downloading ring, component list open. |
| ![](Library.png) | **Library** with 6 Runs. The hover state is drawn on the Blinding Vale row. |
| ![](StatusPopover.png) | **Status popover** open on the Library (amber case: BigWigs failed, OmniCD outdated). |
| ![](LibraryRowMenu.png) | **Row menu** open: Remove from Library. |
| ![](LibraryRemove.png) | **Remove confirmation** for a Run. |
| ![](OpenRun.png) | **Opening a Run:** a Raider.IO link typed, the optional Warcraft Logs strip shown. |
| ![](OpenError.png) | **Raider.IO link fails.** One red line, no Run created. |
| ![](Opening.png) | **Opening in progress.** The Run is the top row; the Log and each Footage show a status line. Finished lines vanish (see Opening below); the board predates that. |
| ![](MissingLog.png) | **Missing Log.** The Replay with the attach block in place of the play bar and timeline. |
| ![](LogMismatch.png) | **Log mismatch**, refused inline with the reason. |
| ![](Settings.png) | **Settings**, with the "Update failed" tooltip open. |
| ![](RateLimited.png) | **Warcraft Logs rate-limited** while opening. The Log line is paused and amber. |
| ![](PrivateLog.png) | **Private Log**, refused inline under the attach field. |
| ![](ToolMissing.png) | **Tool missing** (yt-dlp) while opening, with the status popover open. |
| ![](StatusIcons.png) | **Status icons** component board. |

All boards are 1280×720 at 1×, dark, except `StatusIcons.png` (1000×430). Every screen board includes the status bar.

## What the boards settle (binding)

**Navigation**
- One window, and the Library is home. Opening a Run goes to its Replay. The Replay's back arrow returns to the Library.
- The Settings gear sits only on the Library bar.
- Settings is a full page with a back arrow. The Replay's sliders icon stays View settings.

**The Library bar.** Title and count, the Raider.IO paste field and Open, the filter, the Auto-record dot (muted when off, teal when on; see [`../148_recorder-screens`](../148_recorder-screens/README.md)), the gear. The optional Warcraft Logs strip appears once a link is typed.

**Status bar.** On every screen, a 24 px bar at the very bottom of the window. At the left, the muted label "Status" and one overall icon: muted when all is well, amber when something needs attention, red on an error, a teal ring while something downloads. Clicking it (not hover) opens a popover above it, with one line per component: Warcraft Logs, each game-data source, and the tools (yt-dlp, Deno, libmpv). Only problems get a state in words. Its footer has "Update game data" and "Open Settings". At the right, the app version. The content above shrinks by the bar's height.

**Table columns**
- A narrow person column first, with no title: a small muted person icon on your Runs, tooltip "You played · <character>" ("You played" alone when a recorded Run's Log flagged no character). Every recorded Run has it, and so does a Raider.IO Run whose party holds one of Your characters (Settings → Recording). `screens.html` draws it on the Den of Nalorakk +24 row, where Pookiexo is the healer. Built by [#189](https://github.com/arteven/runwind/issues/189), golden `library-your-runs`.
- Dungeon +level, Date (sorted descending), Clear / timer, Outcome (+n or Over time, as text; Abandoned and Unknown muted, Unknown as a grey ? with its reason in a tooltip), Healer (with the only class bar), Party (muted), Footage (platform names; an unavailable one is struck through; "—" for none), Log (empty when attached, amber "No Log").
- There is no Sync status in the Library.
- Row hover shows Open and ⋯. The ⋯ menu holds Remove from Library, which asks for confirmation, then deletes the Run's folder. There is no undo.

**Opening.** Progressive. The Run is the top row at once, with a status line for the Log and for each Footage under it. Open is enabled when the Log is in.
- **A finished line vanishes.** When the Log is in or a Footage checks out, its line goes, with no "Attached", "Available" or ✓. Open turning teal is the sign the Log is in. The rest of the lines keep their order.
- **A line stays only while it's in progress or has a problem:** the ring while downloading or checking, the amber rate limit, unavailable Footage (POV · platform struck through and muted, red ! with the reason in its tooltip, as in the picker), or "yt-dlp not found" with Set path.
- **The block goes when its last line goes.** The new Run is then an ordinary row.
- **Problem lines last until the Run is opened or the Library is left.** They aren't saved. After that, the row's Footage column shows the unavailable Footage struck through, as for any Run, and Footage still being checked shows in the Replay's Footage bar.
- `Opening.png` and `RateLimited.png` still draw the superseded "Available" and "Attached" lines. The boards weren't redrawn; this note wins. Decided in [What a finished status line shows while a Run opens](https://github.com/arteven/runwind/issues/36).

**Errors on opening.** Inline, as one red line under the bar. No Run is created.

**First run.** The empty Library with the Connect Warcraft Logs form. The paste field is disabled until connected. Game data downloads in the background, shown as the ring on the status bar icon.

**Missing Log**
- The Run opens to its Replay screen with "No Log" in the header.
- The play bar and timeline are replaced by the attach block: the Warcraft Logs link field and Attach, and "Find it on Warcraft Logs" links for the roster that open the browser.
- The video band is shortened to the height it has on the Replay board. The attach block is left-aligned at the top of the freed area.
- A mismatch is refused inline, in red text, with the reason.

**Errors and limits** (from [Errors, loading and the Replay states not drawn yet](https://github.com/arteven/runwind/issues/24))
- **Rate-limited:** the Log's status line turns amber with a clock icon: "Warcraft Logs points used up · resumes hh:mm". The progress bar stays, dimmed. It resumes by itself. The Footage lines are unaffected. The status bar icon is amber and the popover shows the points. The same amber line sits under the attach field in the Replay. Built as written here, not as `screens.html` draws the popover: one line "Points used up · resumes hh:mm" with "x of y points spent this hour" in the detail, and the overall icon is the amber clock (the Warning icon), not the "!" circle.
- **Private Log:** one red line under the field where the link was pasted (the open strip or the attach block): "This Log is private. Make it unlisted or public on Warcraft Logs." The field border is red. No sign-in.
- **Credentials rejected:** one red line under the paste field, "Warcraft Logs rejected the API client. Check it in Settings." The Warcraft Logs status icon is the red ! (auth error).
- **Tool missing** (yt-dlp, Deno, libmpv): the tool gets a red × in the status popover and in Settings, and the status bar icon is red. Each Footage line that needs it shows a red × with "yt-dlp not found" and a teal "Set path" link to Settings → Tools.
- Everything else (Raider.IO not found, Log mismatch) is unchanged: one red inline line.

**Settings**
- Categories on the left (Warcraft Logs, Tools, Game data, Timeline, Hidden spells, Storage). The sections are stacked in one scroll. Timeline is specified in the [Replay boards README](../13_replay-screen/README.md#timeline-zoom-and-follow-binding).
- Warcraft Logs and each game-data source get a status icon, with the detail in its tooltip.
- Tools show path, version and Change….
- Hidden spells is a list with Show.
- Storage shows the paths with Open folder, then Reset view settings….

**Status icons**

| Icon | Meaning | Colour |
|---|---|---|
| Check in a circle | Up to date, connected | muted grey |
| Clock | Outdated, not connected | amber `#f2c25b` |
| Cross in a circle | Missing | red `#ff4d4d` |
| ! in a circle | Update failed, auth error | red `#ff4d4d` |
| Ring | Downloading | teal ring `#2dd4bf` on grey |

The status bar has one overall icon for everything (see Status bar above). The icons in the table are used per component in the popover and in Settings.

## Illustrative only

- Sample names (pseudonymised), versions, paths and dates.
- The video placeholder, the font (Inter, from Google Fonts) and exact pixels.
- Tooltips and menus are drawn open only to show them. The hover on the Blinding Vale row is forced.

## Viewing and re-rendering

Open `screens.html?state=<s>` from file://. States: `first-run`, `library`, `library-menu`, `library-remove`, `open`, `open-error`, `opening`, `missing-log`, `log-mismatch`, `settings`, `rate-limited`, `private-log`, `tool-missing` (the `opening` state with a rate-limited Log, the `missing-log` state with a private Log, and the `opening` state with yt-dlp missing and the popover open), `status-open` (the Library with the status popover open; `first-run` also has it open), `status-icons` (and `replay`, which shows the existing Replay board with a hot spot on the back arrow).

To re-render a PNG, from this folder (use `--window-size=1000,430` for `status-icons`). Re-render every board when the bar changes, since it sits on all of them:

```bash
chromium --headless=new --no-sandbox --disable-gpu --hide-scrollbars --window-size=1280,720 \
  --virtual-time-budget=4000 --screenshot=$PWD/Library.png "file://$PWD/screens.html?state=library"
```
