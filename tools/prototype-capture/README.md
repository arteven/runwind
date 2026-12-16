# PROTOTYPE: capture engine on the real desktop (#141)

Throwaway. Answers "which engine does the recorder drive, and does it work on this machine". Never merged.
One script, `capture_proof.py` (Python 3, standard library only; needs `ffmpeg`/`ffprobe`, and `mpv` to watch).
Reports land in `artifacts/capture-proof/` (git-ignored; the sandbox can read it). Video lands in `~/runwind-capture-proof/`.

Run it from this folder: `python3 capture_proof.py <env|record|inspect|fps>`; `--help` on each lists its options.

| Step | What | Command |
|---|---|---|
| 1 | Versions, codecs, audio sources, does this GSR have `-ipc` | `env` |
| 2 | Portal window capture, WoW at character select: start, 30 s, stop (`s`, `x`); close and run again to see whether the picker comes back | `record` |
| 3 | Same with H.264 (default), then `--codec av1` and `--container mp4`; size per 30 min is printed by `inspect` | `record --codec av1` |
| 4 | Crash: `s`, wait 20 s, `k`; then open the file in mpv and Runwind | `inspect FILE` |
| 5 | Seam: `b 10` (replay save plus recording back to back); look for a gap or click | `inspect` both files |
| 6 | Window behaviour: during a recording alt-tab, minimise, move to another desktop, change window mode; note each with `n ...` | `record` |
| 7 | Audio: `--audio 'default_output'`, then `--audio 'app:<name from env>'`, then with voice chat, then `'default_output|default_input'` | `record --audio ...` |
| 8 | A real key (a low one will do) with `--auto`: START line starts the recording, END or the zone change stops it | `record --auto` |
| 9 | Where the countdown is in the video: `inspect FILE --sheet 0,25`, then `--frames` or `--stamps` for the exact frames | `inspect` |
| 10 | Frame cost: MangoHud log of the same 3 minutes (same spot, same camera) with no recorder, GSR portal, GSR `--target DP-1`; compare | `fps A.csv B.csv C.csv` |

OBS and a GStreamer pipeline are only tried if GSR fails a step that matters.
