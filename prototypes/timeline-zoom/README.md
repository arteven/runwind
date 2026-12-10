# PROTOTYPE: Timeline zoom and follow (throwaway)

Answers [Timeline zoom and follow: limits, the zoomed-out look, and how the view tracks the playhead](https://github.com/arteven/runwind/issues/25). Never merged. HTML on purpose: the question is behaviour and look.

Needs `data/run-a.js` (gitignored, built from a keyed API; do not commit it).

## Open
Open `index.html` in a browser (from `file://`, no server). Best at 1280x720 or larger.

## Controls
- Wheel on the timeline: zoom at the cursor. Shift+wheel or horizontal wheel: pan. Drag: pan. Click: seek.
- Overview: drag the teal window to pan, drag its edges to zoom, click elsewhere to seek.
- Space play/pause, `,` `.` frame step, Left/Right seek 5 s, `+`/`-` zoom x1.5 (anchored on the playhead), `0` whole Run, `F` jump to playhead, `Shift+F` cycle follow mode, `M` cycle overlap mode, `[` `]` speed down/up, Backspace speed 1x (mpv's keys). A key that changes something not otherwise visible (follow mode, look) shows a muted note by the View settings icon for 1.5 s.
- Alt+Left / Alt+Right (or the yellow pill): switch follow variant.
- Yellow dev panel (top right): overlap mode, minimum window, icons-to-ticks threshold, live readout.
- Hash params: `#variant=A&mode=merge&view=570000-750000&t=602400&min=5&thr=90&play=1&follow=0`.

## Variants (follow)
- A Page: view jumps when the playhead reaches 95%, landing it at 5%.
- B Scroll: playhead pinned at 30%, content scrolls. Pan turns follow off; F, seek, or the playhead reaching the 30% line turns it on.
- C Edge: playhead free until 80%, then the view scrolls with it.
- D Stay put: the view never moves by itself.
All: a "Jump to playhead" button appears only when the playhead is out of view (B: also when follow is off). A seek outside the view brings the view along.

## Overlap modes (zoomed-out look)
Merge (cluster bars with counts), Bin (4 px bins, log height), Thin (priority greedy, "+n hidden"). Deaths and near-deaths are never merged or dropped.
Bin in icon mode: a bin with one mark keeps its icon, two or more become a bar.

## In-app settings (round 2)
- Choosable, persisted in localStorage (stand-in for the settings file): follow mode, zoomed-out look, mouse wheel (`wheel=pan`: wheel pans, Ctrl+wheel zooms), icon threshold (30 s / 1 / 90 s / 3 / 5 min). Defaults: Page, Merge, wheel zooms, 3 min.
- Quick menu (View settings): the sliders icon at the right end of the play bar, holding speed, zoom (− span +, Whole Run), follow and zoomed-out look, each with its key shown. Speed and zoom left the play bar; it shows speed as text only when it isn't 1x. `menu=header` shows the rejected header placement. Open it for screenshots with `menuOpen=1`. "Timeline settings..." opens Settings; `screen=settings` opens it directly.
- Zoom span is one global value, last used; every Run opens at Key start with it (not built; no UI).
- The yellow pill and dev panel (collapsed, bottom right) mirror the same settings. Hash params override saved ones.
