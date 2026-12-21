# Design guidelines

Runwind is a **desktop app**, not a web page. Keep screens clean: show what the user needs to act on, and put the rest one hover away. These rules bind every screen and design board, and implementers check against them. Colours, type and spacing values are in the [Replay boards README](13_replay-screen/README.md) (Colour roles).

## Show less, hover for more

- **Detail lives in tooltips.** If something is useful to know but not needed to act, it goes in a tooltip. Examples: versions, "checked 2 days ago", why something is disabled, a full source name.
- **Show the exception, not the normal state.**
  - A Run with its Log shows nothing in the Log column. A Run without one shows amber "No Log".
  - Don't write "✓ Attached", "Available" or "Connected" next to everything.
- **Status is an icon.**
  - App status is one overall icon in the status bar at the bottom of every screen: Warcraft Logs points, game data and tools. It is muted when all is well, amber when something needs attention and red on an error. Click opens the per-component list. The app version sits at the bar's right.
  - Background work (a game data download) is a ring on that icon, not a progress banner.
- **Per-source status uses one icon set.** Each source (Warcraft Logs, each game or addon data source, each tool) gets a 14 px icon after its name or version. The tooltip holds the state in words plus the detail.

  | Icon | Colour | Means |
  |---|---|---|
  | ✓ in a circle | muted | Up to date / connected |
  | clock in a circle | amber | Outdated / not connected |
  | × in a circle | red | Missing, no copy at all |
  | ! in a circle | red | Update failed / auth error |
  | spinning ring | teal | Downloading / checking |
- **Errors and warnings sit where they belong**, as an icon on the row they concern (red for errors, amber for warnings), with the explanation in its tooltip. No banners or boxed alerts for problems the user doesn't have to fix right now.
- **Errors that block what the user just did** show inline, as one line of red text under the field. Examples: a bad Raider.IO link, a Log that doesn't match.

## Plain, not decorated

- **Plain text over pills, chips and badges.** "+1" and "Over time" are text, not coloured pills.
- **No decorative icons** before labels or in headings, so no warning icon + heading combos. An icon earns its place when it is the control or it replaces text.
- **No web-app chrome:**
  - no logo or wordmark in the window
  - no hero call-to-action buttons
  - no onboarding steppers with numbered circles
  - no centred cards floating in empty space
- **Left-align and line things up.** Use few borders, hairline separators, and an 8 px rhythm. Empty space at the bottom of a short list is fine. Don't fill it.
- **One primary action per screen** may use the accent. Everything else is a quiet secondary button or a text button.
- **Row actions appear on hover.** "Open" and ⋯ appear only on the hovered row.

## Colour

- **Teal** is only for focus, the one primary action, links, progress and selection.
- **Amber** means warning or estimated. **Red** means error or death.
- **Class colour** is only a 3 px bar beside a name, at most one per row in lists. It is never the text colour.

## Loading and unavailable

- **Loading is a 14 px teal ring where the thing will appear.** Nothing that doesn't need the result waits for it. A build gets no indicator unless it runs over ~300 ms, then a ring where the timeline goes.
- **Unavailable is struck through and muted**, with a red ! icon and the reason in its tooltip. It is disabled in menus. Nothing is hidden: the user can always see that it exists and why it doesn't work.
- **A missing piece degrades, it doesn't block.** With no Footage that can play, the Replay is timeline only. Without game data, rows say "Needs game data" and everything from the Log still shows.
- **Limits and waits are amber text on the thing waiting** ("points used up · resumes 14:32"), and they resume by themselves.
- **Blocking errors are one red line under the field.** No banners, toasts or dialogs.

## Words

- **Terse and literal**, like a tool: "Connect Warcraft Logs first", not "Let's get you set up!".
- **No helper sentences** under fields, no reassurance and no exclamation marks.
- **Menus have one line per item.** Explanations go in tooltips.
- **Use the [glossary](../../../GLOSSARY.md) terms:** Run, Library, Log, Footage, Sync, Replay.

## Tooltips

- **Tooltips are dark panels:** a line in ink, then muted detail lines if needed. Label/value pairs go in two columns.
- **Boards draw a tooltip open** only when the tooltip is what the board is showing.
