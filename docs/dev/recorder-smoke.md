# Recorder smoke run

The Recorder can't be proved by CI: it needs the game, a desktop and a real key. This is the session that proves it in-game, and `mise run recorder-report` that reads the result. Background: the spec's "Beyond CI" ([#162](https://github.com/arteven/runwind/issues/162)) and [Testing the recorder](https://github.com/arteven/runwind/issues/159).

## When

- **The first capture slice (the gpu-screen-recorder driver, slice 4):** the session runs before its PR merges, and the report's output goes in the PR.
- **Each game patch,** on each Runwind addon `## Interface` bump and on each new major gpu-screen-recorder version. Repeat the checks in [Every patch](#every-patch).
- **A later slice that touches capture, start/stop or the log:** rerun only the checks it affects. Core-only and UI-only slices need CI alone.

## Before the session: the desktop tests

`mise run test:desktop` (owner's machine only, no game) drives the real gpu-screen-recorder against any window with its own token file: version and `--info`, a portal start with a frame-rate line within 10 s, `kill -9`, the picker returning after the token is deleted, and cancelling the picker. A KDE picker opens and the test says on the console when to choose a window and when to cancel it. `RUNWIND_REFRESH_TRANSCRIPTS=1 mise run test:desktop` also rewrites the stand-in's transcripts (`tests/fixtures/gpu-screen-recorder`) and puts the real `--version` and `--info` in `artifacts/desktop-transcripts` for you to read before they replace the probe fixtures.

## Before you start

1. A Runwind build with the Recorder, Auto-record on and every row of the Recorder group in the Status popover green. Screen capture already works: KDE has your window choice saved. A session that opens the KDE picker is a different test (the 10 s limit is lifted for it).
2. Start Runwind with the Recorder's Debug lines on, because the frame-rate lines are logged at Debug: `RUNWIND_LOG_LEVEL=Debug mise run run`. Start it **once**: the report reads the log from the last time the Recorder started.
3. Start WoW (or let it be running). Wait for the capture engine to start: the Recorder log has a `Starting gpu-screen-recorder` line and then `Capture frame rate:` lines.
4. Note the clock. Write down, as the clock shows it, each time you do something below.

## The session

**Key 1: a key played to its end, with everything that can go wrong.** Any key you can finish. During the trash before the first boss:

| # | Do | Note |
|---|---|---|
| 1 | At the pull-in countdown, watch it reach zero. | You read the countdown from the video later, in the saved frames. |
| 2 | **Minimise** WoW for 30 s, then bring it back. | Write down the clock times: `--hidden 20:31:10-20:31:40`. |
| 3 | **Alt-tab** to another window for 30 s, then back. | Same: one `--hidden` window. |
| 4 | **Switch desktop** (KDE virtual desktop) for 30 s, then back. | Same. |
| 5 | **`/reload`** once. | What the log shows after it is one of the [checked-once](#once-with-the-result-in-the-pr-of-the-slice-that-needs-it) items. |
| 6 | **Walk out and back in:** leave the dungeon through the entrance and walk back in within 2 minutes. | The same key must stay one Recording (re-entry). |
| 7 | **Pull the headset plug** (or switch the audio output off) for a few seconds, then plug it back. | Does the Recording keep going, and does the sound come back? Checked once. |

Then finish the key (timed or over time). Wait for the completion screen and a few seconds more: the Run appears in the Library.

**Key 2: an abandoned key.** Start another key (any level, any dungeon), and after the countdown and a pull or two, leave the dungeon and **don't come back**. Wait for the Run to appear in the Library (the 1-minute grace, then the video is trimmed to the exit plus 10 s).

## Reading the result

```bash
mise run recorder-report                                        # reads Runwind's own log and Library
mise run recorder-report -- --hidden 20:31:10-20:31:40 --hidden 20:33:00-20:33:30 --hidden 20:35:00-20:35:30
```

The report prints **PASS**, **FAIL** or **SKIP** per check, saves the frames around Key start of each Run, and exits non-zero when a check failed. It only reads: the log, the Library and the recordings. The one thing it writes is the PNGs, to `<state folder>/recorder-report/<time>/<run id>/` (the state folder is `~/.local/state/runwind` on Linux), and it refuses `--out` inside a git repository.

**The countdown can't be read by a program.** Open the PNGs of the first Run: `<run id>-keystart-0.25s.png` is a quarter second before Key start by the Sync, `+0.00s` is Key start. Find the first frame on which the countdown has reached zero, take its video time (Key start's time plus the offset in the name; the report prints Key start's), and run again:

```bash
mise run recorder-report -- --countdown-zero 9.4
```

The check passes when the two agree within 0.5 s. Without `--countdown-zero` it is **SKIP**, and says where the Sync puts Key start.

| Check | Passes when |
|---|---|
| Countdown against Key start | The countdown you read reach zero is within 0.5 s of the Sync's Key start (the start stamp's video time + 9 s). The first Run's Sync must come from the recording's clock. |
| Frame-rate lines while WoW is hidden | No Recording, and no `--hidden` window you noted, goes 10 s without a frame-rate line. If it does, the stall rule can't tell a hidden WoW from a dead capture, and needs another sign (the spec's open question). |
| 10 s start limit | Each launch of the engine prints its first frame-rate line within 10 s. A launch with `retrying without restore_token` (the KDE picker) is exempt. SKIP when the engine wasn't launched in the session. |
| Start/stop Outcomes | Each Recording in the log has a Run in the Library, no error line names it, and the Outcomes are the ones expected, in order: by default a completed key (Timed or Over time), then an abandoned one (`--expect completed,abandoned`). An Unknown Outcome fails. |
| Re-entry | A key whose start line was seen again (the walk out and back in) opened exactly one Recording. SKIP when no start line was seen twice. |

Options: `--log <file|folder>`, `--library <folder>`, `--recordings <folder>`, `--out <folder>`, `--since "yyyy-MM-dd HH:mm"`, `--ffmpeg <path>`. `mise run recorder-report -- --help` lists them. Frames need ffmpeg; without it the report says so and still prints the checks.

## What the report reads

The Recorder's diagnostic log is `recorder-yyyyMMdd.log` in the log folder (Serilog's `{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message}`; only `Runwind.Recorder.*` categories). The report finds its facts by the **wording** of these lines, so a change to one is a change to the report (`tools/RecorderReport/SessionFacts.cs`). A line it doesn't know is ignored.

| Line | Level | Means |
|---|---|---|
| `The Recorder is starting` | Info | A session begins. |
| `Saw a key start: {Dungeon} +{Level} (instance {InstanceId}) at {At}` | Info | A start line, repeated on re-entry. |
| `Recording {Dungeon} +{Level} as Run {RunId}, from {File} offset {Offset}` | Info | A Recording opened. |
| `Recording {RunId} stopped as {Outcome} after {LineCount} lines, trimmed to {TrimTo}` | Info | It stopped. |
| `Recording {RunId} could not be kept as a Run` and `The Log slice of Recording {RunId} …` | Error | It didn't become a Run. |
| `Starting gpu-screen-recorder …` | Info | The capture engine was launched. **The capture slice writes this line.** |
| `Capture frame rate: {Fps}` | Debug | One frame-rate line of the engine's output. **The capture slice writes this line.** |
| `… retrying without restore_token …` | Info | The engine said the KDE picker is coming back. **The capture slice writes this line.** |

The Run's Outcome and Sync come from the Run's `run.json` in the Library, not from the log.

## Every patch

Repeat on each addon `## Interface` bump and on each new major gpu-screen-recorder version. The report covers all of them:

- [ ] Countdown against Key start, within 0.5 s.
- [ ] Frame-rate lines while WoW is hidden (minimise, alt-tab, desktop switch).
- [ ] The 10 s start limit.
- [ ] Start and stop Outcomes, re-entry included: the completed key, the abandoned key, one Recording for the walk out and back in.

## Once, with the result in the PR of the slice that needs it

By eye, from the session and the log. Put each result in the PR:

- [ ] What `/reload` and a disconnect write to the combat log, and that the Recording carries on.
- [ ] The Over time flag on a depleted key (a key finished late).
- [ ] Reading `_retail_` from `Wow.exe` under Lutris on `/mnt/shared`.
- [ ] The tray on KDE Wayland.
- [ ] The notification, and what clicking it does.
- [ ] `LoggingCombat` at keystone insertion and across `/reload`.
- [ ] A headset dropout: the Recording keeps going and the sound comes back.
