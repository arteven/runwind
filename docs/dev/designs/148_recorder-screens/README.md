# Recorder screens: design boards

Design boards for [Recorder screens](https://github.com/arteven/runwind/issues/148), the Variant F chosen from the [recorder-screens prototype](https://github.com/arteven/runwind/tree/prototype/recorder-screens/prototypes/recorder-screens) (branch `prototype/recorder-screens`), for the [Recorder spec](https://github.com/arteven/runwind/issues/162). They are what an implementer builds against, and what the running app is compared with by eye. The guidelines in [`../GUIDELINES.md`](../GUIDELINES.md) apply: a clean desktop tool, detail and status behind icons and tooltips.

Boards are 1280×720 at 1×, dark. They are the prototype's Variant F frames, kept as they were chosen; the names, paths and versions in them are illustrative.

## Boards

| Image | State | Built by |
|---|---|---|
| ![](Off.png) | **Off.** The Library with Auto-record off: the record dot left of the gear is muted, and the status popover shows no recorder group. Nothing else of the recorder shows anywhere. | [#173](https://github.com/arteven/runwind/issues/173) (golden `recorder-off`) |
| ![](Settings.png) | **Settings → Recording**, the first category. Auto-record, Recordings folder (Open folder, Change…), then the sizes and times. | [#173](https://github.com/arteven/runwind/issues/173) for Auto-record, Recordings folder, Tail after the end, Grace after leaving and Stop after silence (goldens `recorder-settings`, `recorder-settings-folder-error`); [#188](https://github.com/arteven/runwind/issues/188) adds Resolution, Frame rate, Codec, Quality, Record sound from and Microphone with "Applies from the next key" (goldens `recorder-settings-video-audio`, `recorder-settings-video-audio-end`, `recorder-settings-codec-needs-tool`, and `status-popover-recorder-codec-fallback` for the amber codec warning); later tickets add the rest in the board's order |
| ![](Ready.png) | **Ready.** Auto-record on, every check passes: the teal dot, the calm status icon. | Status and Recorder group tickets |
| ![](NotReady.png) | **Not ready.** The status popover open on its Recorder group, each failing check with its fix on its row. | Status and Recorder group tickets |
| ![](Recording.png) | **Recording.** The blinking red dot replaces the status icon; the recording row tops the Library. The board draws the party; the app leaves its cells empty until the key ends (golden `recorder-recording`), and [#210](https://github.com/arteven/runwind/issues/210) fills them while it records. | [#179](https://github.com/arteven/runwind/issues/179) |
| ![](RecordingTooltip.png) | **Recording, tooltip** on the red dot. | Recording tickets |
| ![](Library.png) | **Library** with recorded Runs: person column first, Footage "Recorded" with the hourglass while Temporary, Save on hover. | Recorded Run and storage tickets; the person column by [#189](https://github.com/arteven/runwind/issues/189) (goldens `library-your-runs`, `library-your-runs-hover`) |
| ![](CloseConfirm.png) | **Close confirm** while a key records: × asks first. | Tray and window ticket |

## What the boards settle (binding)

These come from the spec's Screens section and apply to every recorder state.

**The Auto-record switch** (#173)
- A record-dot icon on the Library bar, left of the gear. Teal when on, muted when off. Tooltip "Auto-record on" or "Auto-record off".
- Clicking it flips the setting. It is the same setting as the first line of Settings → Recording, and both persist across restarts.
- With Auto-record off, nothing about the recorder shows anywhere: not in the Library, the status popover or Settings (the Settings line itself stays, so the setting can be turned on).

**Settings → Recording** (#173)
- Auto-record is a switch. The rest of the section shows only while it is on.
- Recordings folder: the path (`~/Videos/Runwind` by default, the home folder written `~`), Open folder, Change…. The folder is created when Auto-record is first turned on. If it can't be written, a red "Can't write to <folder>" sits under the line, with Change… on it. Auto-record stays on meanwhile.
- Tail after the end (s), Grace after leaving (min) and Stop after silence (min) are plain number fields (defaults 5 s, 1 min and 2 min: a key in progress writes a line every few seconds, and only an abandon vote leaves the log quiet for longer). A value the start/stop rules can't work with (a tail over 60 s, a grace that isn't shorter than the silence) is refused with one red line, and the setting keeps its old value.
- Recorder settings are kept apart from the view settings: Reset view settings leaves them alone.

**Your characters and the person column** (#189)
- The person column is the narrow first column of the Library, with no title. A small muted person icon, tooltip "You played · <character>", marks a Run you played: every recorded Run, and a Raider.IO Run whose party holds one of Your characters. A recorded Run whose Log flagged none of its players as yours says "You played" alone.
- Your characters, the last line of Settings → Recording, is one comma-separated line: first the characters of recorded Runs (the unit your game flagged as yours, oldest Run first), then those added with Add…. "None yet" while there are none. The recorded ones come from the Library, so they follow the Runs; the added ones are kept with the recorder settings.
- Add… puts a name field beside the line, with Add and Cancel; Enter adds and Esc cancels. A blank name, or one already in the line, is refused with one red line under it and the field stays.
- Characters are told apart by name alone, ignoring case. A recorded Run's roster carries a realm only where two names repeat, so a realm can't be compared reliably.
- Goldens: `recorder-settings-your-characters`, `recorder-settings-add-character`.

**Where the board and the app differ.** The board lays Settings out with right-aligned labels and shows the Warcraft Logs and Tools sections beside Recording, with the sizes and video settings drawn in. The app keeps Settings' existing left-aligned label column, so Recording reads like the other sections, and shows only the lines that exist so far. The board wins on content and order; the app's Settings page wins on layout.

## Library board of the screens around the Replay

The Library bar on the boards in [`../23_screens-around-replay`](../23_screens-around-replay/README.md) now carries the muted record dot (Auto-record off, the default), and those boards were re-rendered from `screens.html`.
