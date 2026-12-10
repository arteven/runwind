# Screens around the Replay: design boards

Design boards for [Screens around the Replay: opening a Run, Library, Settings and first run](https://github.com/arteven/runwind/issues/23), on the map [Wayfinder: Replay MVP](https://github.com/arteven/runwind/issues/1). They are what an implementer builds against, and what the running app is compared with by eye. The guidelines in [`../GUIDELINES.md`](../GUIDELINES.md) apply: detail goes in tooltips, only exceptions are shown, status is an icon, plain text, no decoration.

All boards come from one file, `screens.html`. The Replay screen itself is unchanged (see [`../13_replay-screen`](../13_replay-screen/README.md)), so it has no board here.

## Boards

| Image | State |
|---|---|
| ![](FirstRun.png) | **First run.** Empty Library, Connect Warcraft Logs form, paste field disabled, status icon downloading with an amber dot, tooltip open. |
| ![](Library.png) | **Library** with 6 Runs. The hover state is drawn on the Blinding Vale row. |
| ![](LibraryRowMenu.png) | **Row menu** open: Remove from Library. |
| ![](LibraryRemove.png) | **Remove confirmation** for a Run. |
| ![](OpenRun.png) | **Opening a Run:** a Raider.IO link typed, the optional Warcraft Logs strip shown. |
| ![](OpenError.png) | **Raider.IO link fails.** One red line, no Run created. |
| ![](Opening.png) | **Opening in progress.** The Run is the top row; the Log and each Footage show a status line. |
| ![](MissingLog.png) | **Missing Log.** The Replay with the attach block in place of the play bar and timeline. |
| ![](LogMismatch.png) | **Log mismatch**, refused inline with the reason. |
| ![](Settings.png) | **Settings**, with the "Update failed" tooltip open. |
| ![](StatusIcons.png) | **Status icons** component board. |

All boards are 1280×720 at 1×, dark, except `StatusIcons.png` (1000×430).

## What the boards settle (binding)

**Navigation**
- One window, and the Library is home. Opening a Run goes to its Replay. The Replay's back arrow returns to the Library.
- The Settings gear and the status icon sit only on the Library bar.
- Settings is a full page with a back arrow. The Replay's sliders icon stays View settings.

**The Library bar.** Title and count, the Raider.IO paste field and Open, the filter, the status icon, the gear. The optional Warcraft Logs strip appears once a link is typed.

**Table columns**
- Dungeon +level, Region, Date (sorted descending), Clear / timer, Result (+n or Depleted, as text), Healer (with the only class bar), Party (muted), Footage (platform names; an unavailable one is struck through; "—" for none), Log (empty when attached, amber "No Log").
- There is no Sync status in the Library.
- Row hover shows Open and ⋯. The ⋯ menu holds Remove from Library, which asks for confirmation, then deletes the Run's folder. There is no undo.

**Opening.** Progressive. The Run is the top row at once, with a status line for the Log and for each Footage under it. Open is enabled when the Log is in.

**Errors on opening.** Inline, as one red line under the bar. No Run is created.

**First run.** The empty Library with the Connect Warcraft Logs form. The paste field is disabled until connected. Game data downloads in the background, shown on the status icon.

**Missing Log**
- The Run opens to its Replay screen with "No Log" in the header.
- The play bar and timeline are replaced by the attach block: the Warcraft Logs link field and Attach, and "Find it on Warcraft Logs" links for the roster that open the browser.
- The video band is shortened to the height it has on the Replay board. The attach block is left-aligned at the top of the freed area.
- A mismatch is refused inline, in red text, with the reason.

**Settings**
- Categories on the left (Warcraft Logs, Tools, Game data, Hidden spells, Storage). The sections are stacked in one scroll.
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

The Library has one status icon for everything: muted when all is well, an amber dot when something needs attention, a ring while downloading. Its tooltip lists the details.

## Illustrative only

- Sample names (pseudonymised), versions, paths and dates.
- The video placeholder, the font (Inter, from Google Fonts) and exact pixels.
- Tooltips and menus are drawn open only to show them. The hover on the Blinding Vale row is forced.

## Viewing and re-rendering

Open `screens.html?state=<s>` from file://. States: `first-run`, `library`, `library-menu`, `library-remove`, `open`, `open-error`, `opening`, `missing-log`, `log-mismatch`, `settings`, `status-icons` (and `replay`, which shows the existing Replay board with a hot spot on the back arrow).

To re-render a PNG, from this folder (use `--window-size=1000,430` for `status-icons`):

```bash
chromium --headless=new --no-sandbox --disable-gpu --hide-scrollbars --window-size=1280,720 \
  --virtual-time-budget=4000 --screenshot=$PWD/Library.png "file://$PWD/screens.html?state=library"
```
