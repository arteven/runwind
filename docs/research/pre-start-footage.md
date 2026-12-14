# Keeping footage from before the key start

Research for [#151](https://github.com/arteven/runwind/issues/151), part of the recorder map [#137](https://github.com/arteven/runwind/issues/137). Builds on [#138](https://github.com/arteven/runwind/issues/138) (`research/wayland-capture`) and [#139](https://github.com/arteven/runwind/issues/139) (`research/local-combat-log`). Researched on 2026-12-14 from source code, package metadata and project docs. Nothing was run: there is no display, GPU or game here. Claims marked **unverified** have no primary source. What the real machine has to settle is in [Checks for #141](#checks-for-141).

## Short answer

- **The hunch is plausible and nothing contradicts it, but it is unproven.** In 9 completed keys the official timer began 8.1 to 8.8 s after the `CHALLENGE_MODE_START` line ([#139](https://github.com/arteven/runwind/issues/139)). On Windows, that line reached disk within 0.6 s in all 23 samples. On Linux under Lutris nobody has measured it. If both hold, a recording that begins on the line misses about the first second of a nine-second countdown and keeps the "1" frame Runwind anchors on.
- **The bigger cost is not the missing second. It is that the capture has to be running already.** Starting GPU Screen Recorder (GSR) when the line arrives means a new process and a screen-share handshake first. Another project allows up to 6 s for that (`PORTAL_WAIT`), which would eat most of the 8 s margin. So the encoder must already be running before the key, and then a rolling buffer costs only RAM.
- **Recommendation:** drive a GSR that is already running in replay mode (`-r` with `-ro`), and start the recording with `start-replay-recording` when the line arrives. GSR forces a keyframe on that request, so the file starts within a frame or two. No patch and no second file. If [#141](https://github.com/arteven/runwind/issues/141) shows the start is too late or the line too slow, add a pre-roll as a second file with `save-replay` (also no patch). Patching GSR to turn its buffer into the recording is the last resort.
- **Wanting to see the keystone going in** is a different, larger need. No log line marks the keystone slotting, so it can only be covered by a long buffer or by recording the whole session. The Replay as specified starts its timeline at the countdown start, so it does not need this footage.

## Evidence and its limits

| Mark | Source |
|---|---|
| **S** | Source code read at the commit or tag named in the link. |
| **D** | Documentation shipped with the source (man pages, READMEs). |
| **L** | Real log lines or timings published by other projects, taken from [#139](https://github.com/arteven/runwind/issues/139). |

The author's own host for GSR (`git.dec05eba.com`, `repo.dec05eba.com`) was blocked in the research sandbox, as were Arch's GitLab and the AUR. So the GSR source could not be read from upstream directly.

**How the GSR 6.2.3 source was obtained.** [nixpkgs](https://github.com/NixOS/nixpkgs/blob/2e77658a281b0201555c73a93a285643bae70ede/pkgs/by-name/gp/gpu-screen-recorder/package.nix) fetches the upstream git tag `6.2.3` and pins its hash. Nix's binary cache holds that exact tree. Its NAR hash decoded to `sha256-zp/WGP9PbngPg+qRMnfBMbbCoiRvM/SIM6NPUgC/5Kk=`, the same string as nixpkgs' `fetchgit` hash. It was unpacked with a script that only writes files into an empty directory, and nothing in it was built or run. This is the official tag, not a mirror. File citations below are written `src/...` (GSR 6.2.3, `?h=6.2.3` on the upstream cgit).

**Is 6.2.3 current?** Four independent packagings agree: [Arch `extra`](https://archlinux.org/packages/extra/x86_64/gpu-screen-recorder/) 6.2.3 (built 2026-12-12, GPL-3.0-only), the nixpkgs update above (2026-12-11), a [COPR spec](https://github.com/lezetho/gpu-screen-recorder-git-copr/blob/8391c1905e51d73fc5ed3a99deaa5574ce568a28/gpu-screen-recorder.spec) with snapshot `r1572` as 6.2.3 (2026-12-13), and the [Flathub manifest](https://github.com/flathub/com.dec05eba.gpu_screen_recorder/blob/0a220d11/com.dec05eba.gpu_screen_recorder.yml), which bundles snapshot `r1570`, one revision older. Flathub's "7.0.x" numbers belong to the Flatpak and its GUI, not the recorder. A tag newer than 6.2.3 cannot be ruled out, because the upstream tag list was unreachable. The behaviour that [#138](https://github.com/arteven/runwind/issues/138) read in 6.2.1 is unchanged in 6.2.3.

## The timing question

### What the chain looks like

1. The keystone goes into the slot: the addon event `CHALLENGE_MODE_KEYSTONE_SLOTTED` ([API documentation](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/Interface/AddOns/Blizzard_APIDocumentationGenerated/ChallengeModeInfoDocumentation.lua), Blizzard UI 12.1.7). It is not a combat-log line.
2. The player presses Start: the UI calls `C_ChallengeMode.StartChallengeMode()` ([Blizzard_ChallengesUI.lua](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/Interface/AddOns/Blizzard_ChallengesUI/Mainline/Blizzard_ChallengesUI.lua), `StartChallengeMode`). Nothing in the UI source says how long the player waits between slotting and pressing it.
3. The log gets a zeroed `CHALLENGE_MODE_END`, then `CHALLENGE_MODE_START`, 0.25 s apart in the real lines in [#139](https://github.com/arteven/runwind/issues/139) (L). linux-wow-recorder's notes read the zeroed `END` as "the keystone going in" ([development.md](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/development.md), "all-zeros `CHALLENGE_MODE_END`"), but it comes with the Start press, not the slotting.
4. The countdown runs: a `START_TIMER` of type `ChallengeModeCountdown` ([Timer.lua](https://github.com/Gethe/wow-ui-source/blob/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32/Interface/AddOns/Blizzard_FrameXML/Timer.lua)). Its length is sent by the server and is not in the UI source.

### What is known about the gap

| Quantity | Value | Source |
|---|---|---|
| `START` line to official timer start | 8.1 to 8.8 s, 9 keys with no counted death | [#139](https://github.com/arteven/runwind/issues/139) (L, inference from `END - START - total time`) |
| Runwind's convention | countdown reaches zero 9 s after Warcraft Logs' `dungeonstart`; the "1" frame is at 8 s | [`LogTime.cs`](../../src/Core/Time/LogTime.cs) |
| `START` line to disk, Windows | median 0.01 s, 90th percentile 0.4 s, worst 0.6 s, 23 samples | [#139](https://github.com/arteven/runwind/issues/139) (L, from wow-recorder's own timestamps; its watcher is event-driven, [CombatLogWatcher.ts](https://github.com/aza547/wow-recorder/blob/20aa7efd8d724e340faa922db7d3c86006d880cc/src/parsing/CombatLogWatcher.ts)) |
| Other lines on Linux, mid-fight | up to 75 s old, writes up to 33 s apart | [linux-wow-recorder development notes](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/development.md) (measured 2026-10-26) |
| `START` line to disk, Linux/Lutris | **not measured** | |
| `START` stamp against `dungeonstart` and the video | **not established** | [#139](https://github.com/arteven/runwind/issues/139) check 3 |

### The budget for starting on the line

Time from the `START` stamp to the first recorded frame is the sum of: the game's write delay (0.6 s worst on Windows), our watcher (inotify, milliseconds), the IPC request, and GSR's reaction (see the next section: the next frame, with a forced keyframe). Under one second on the Windows numbers. The countdown has 8 s or more left, so the "1" frame is safe and only the first second of the count is missing, **if** the capture is already running and **if** the Linux delay behaves like the Windows one. The second "if" matters because mid-fight lines on Linux were up to 75 s late; the key lines were not seen to behave that way, but nobody has looked.

Logging being off, or switched on too late, is a separate failure: there is no `START` at all, so nothing triggers the recording ([#139](https://github.com/arteven/runwind/issues/139), "A known trap"). Only recording the whole session survives that. It is a setup problem first (the addon or `/combatlog`), and is not decided here.

### What wow-recorder's buffer is for

wow-recorder turns its buffer into the recording, but not to show earlier footage. When a `START` line arrives it computes `offset = Date.now() - activity.startDate` and cuts that many seconds back into the buffer, so that the recording begins at the line's own timestamp ([LogHandler.ts `startActivity`](https://github.com/aza547/wow-recorder/blob/20aa7efd8d724e340faa922db7d3c86006d880cc/src/parsing/LogHandler.ts), comment: "That way the buffer length is irrelevant"). The buffer exists to absorb the log's lateness, whatever it is. That is the real answer to "do we need earlier footage": it is insurance against a slow line, not a feature.

## How wow-recorder does it

wow-recorder calls `noobs.StartRecording(offset)` ([Recorder.ts](https://github.com/aza547/wow-recorder/blob/20aa7efd8d724e340faa922db7d3c86006d880cc/src/main/Recorder.ts), `convertObsBuffer`), which calls the output's `convert` procedure ([noobs `obs_interface.cpp`](https://github.com/aza547/noobs/blob/b11ac8c5ba/src/obs_interface.cpp), `startRecording`). The procedure lives in the OBS fork's `plugins/obs-ffmpeg/obs-ffmpeg-mux.c`. The licence of the fork's code is GPL-2.0 as GitHub reports it; wow-recorder itself has no machine-readable licence. Nothing here is copied; only the behaviour is described.

**Behaviour, read from the fork** (branch `replay-buffer-to-disk`, [`obs-ffmpeg-mux.c`](https://github.com/aza547/warcraft-recorder-obs-studio/blob/a09efc14ca560cbdf2bc50550bb2e262103dd1b1/plugins/obs-ffmpeg/obs-ffmpeg-mux.c)):

1. `void convert(int offset_seconds)` is registered on the replay buffer output. It only works in the `BUFFERING` state.
2. `replay_to_recording_save_with_offset` takes the time of the last packet in the buffer, subtracts the offset, and picks the video keyframe **nearest** that time. (Nearest, not "at or before", so it can start a little after the target.)
3. The packets from that keyframe on are copied out, with their timestamps rebased so each stream starts at zero.
4. A thread opens the output pipe, writes the headers, then the copied packets. While it does, new packets from the encoder are queued.
5. The state flips to `WRITING` and the queue is drained under one mutex, so the thread and the encoder callback never interleave writes on the pipe. From then on the encoder callback appends live packets to the same file, and a `converted` signal reports the path.

**Size of the change:** in `noobs-v1`, `obs-ffmpeg-mux.c` +319/−17 and `.h` +14/−1 against the fork's `master`; the rest of that branch's diff is small Windows encoder tweaks. `replay-buffer-to-disk` adds 7 commits (about +410 in the `.c` file in total).

**Which branch the noobs bindings build.** The noobs repository does not name one: it commits prebuilt Windows binaries (`bin/64bit/obs-ffmpeg-mux.exe`, DLLs) and its `dist.js` copies them. By API, current noobs `main` (`b11ac8c5ba`, 2026-11-06) calls the `convert` procedure, the `converted` signal, `get_buffer_duration_sec` and `get_buffer_size_mb` ([`obs_interface.cpp`](https://github.com/aza547/noobs/blob/b11ac8c5ba/src/obs_interface.cpp)). The last two and the signal exist only on **`replay-buffer-to-disk`** (tip `a09efc14ca`, same message and date as noobs' tip: "also expose size in mb"). They are absent from `noobs-v1` (tip `6a41f9a571`, 2025-08-25) and from the fork's `master`. So `replay-buffer-to-disk` is the branch in use; `noobs-v1` is the older one the ticket named. This is an inference from the API, not a statement in the repository. Both are based on OBS of 2025-07-18 (libobs API 31.1.1) and are 476 commits behind the fork's `master`; stock OBS is at 33.0.3. The README says Windows is the only supported platform, so the fork's Linux build is **unverified**.

## What stock software has

- **GSR 6.2.3, normal recording:** `src/recorder/recorder.c` registers its recording destinations with `GSR_RECORDING_FIRST_PTS_CAPTURE_START`; there is no replay buffer in that mode (`is_replaying` is false). It begins when the process begins capturing.
- **GSR 6.2.3, replay mode (`-r N`) with `-ro <dir>`:** `start-replay-recording` ([man page, IPC section](https://git.dec05eba.com/gpu-screen-recorder/tree/gpu-screen-recorder.1?h=6.2.3); also signals) calls `recorder_apply_replay_recording_toggle`. It opens a new file, registers its destinations with `GSR_RECORDING_FIRST_PTS_NEXT_KEYFRAME`, and sets `force_iframe_frame`. The next encoded frame is then an I-frame, and `gsr_encoder_receive_packets` (`src/encoder/encoder.c`) starts the file there; audio before that keyframe is dropped. The recording does **not** include the buffer: the packets of the replay buffer and the packets written to recording destinations take separate paths in that function. The earlier finding in [#138](https://github.com/arteven/runwind/issues/138) stands for 6.2.3. The request is answered when it is accepted, not when the first frame is written. `-write-first-frame-ts yes` writes a `.ts` file with the monotonic and wall-clock time of the first frame of the **recording**, and it is wired for this path too.
- **GSR 6.2.3, `save-replay`:** `gsr_replay_save_start` (`src/recorder/replay_save.c`) clones the buffer, finds the first video keyframe at or after the requested time (the recorder adds the keyframe interval, 2 s by default, so a save of N s holds N to N+2 s), and writes that snapshot to its own file in a thread. Nothing after the snapshot is appended. It writes no `.ts` file. When both requests are pending, they are handled in the same loop iteration, in that order (`recorder_apply_replay_recording_toggle`, then `recorder_poll_replay_save`).
- **Stock OBS 33.0.3:** the replay buffer output registers only `save`, `get_last_replay` and `split_file` ([obs-ffmpeg-mux.c](https://github.com/obsproject/obs-studio/blob/d4ec27c7db571599ba8057c918a327d4350b4da4/plugins/obs-ffmpeg/obs-ffmpeg-mux.c)). There is no `convert`. A saved replay is a separate file, as in GSR.
- **GStreamer:** `splitmuxsink` has `max-size-time`, `max-files`, `send-keyframe-requests`, `use-robust-muxing`, and the signals `split-now`, `split-after`, `split-at-running-time` ([source](https://github.com/GStreamer/gstreamer/blob/777719d03a300d57dae75f458230eeac362492db/subprojects/gst-plugins-good/gst/multifile/gstsplitmuxsink.c)).

## Options

Every option except "record the whole session" needs the encoder running before the key. Costs that are the same for all of them: the encoder and the portal capture run for as long as WoW is open (GPU and frame-rate cost **unmeasured**, [#138](https://github.com/arteven/runwind/issues/138) check 4), and the capture must start only after the WoW window exists, to avoid a prompt as the game launches.

| # | Option | Footage starts | Files | Patch | Main cost |
|---|---|---|---|---|---|
| 0 | Start GSR on the line | after the portal handshake, probably seconds | one | none | Likely loses the "1" frame. **Rejected** (see below) |
| 1 | Idle GSR in replay mode, `start-replay-recording` on the line | within a frame or two of the request, so at about line time plus the line's lateness | one | none | Misses the first moment or second of the countdown if the line is late |
| 2 | Option 1 plus `save-replay {seconds:N}` issued with it | N seconds before the request (N to N+2) | two, to join | none | A seam, and a join step in Runwind |
| 3 | Patch GSR: `start-replay-recording` takes `seconds` and copies the buffer first | N seconds before, to the keyframe | one | yes | Our change to an upstream that may not take it, or a fork to ship |
| 4 | Record the whole WoW session, cut later | the whole session | one long file, cut into Runs | none | Disk churn, a second step, a rolling-storage layer |
| 5 | Stock OBS (replay buffer plus recording) | as options 1 and 2, through obs-websocket | one or two | none | A running OBS GUI; no `convert` |
| 6 | Own GStreamer pipeline, `splitmuxsink` segments | any time covered by kept segments | segments, to join | none | We write and maintain the recorder |

### Option 0: why not

A normal GSR started on the line has to start the process, restore the portal session and wait for the first frame. [linux-wow-recorder](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/src/linux_wow_recorder/recorder.py) waits up to `PORTAL_WAIT = 6` s for a remembered pick to start streaming. That is a timeout, not a measurement, and the real figure on this machine is **unmeasured**. It is still the same order as the 8 s margin, so this option is the one that makes the hunch fail. It is only worth keeping if the idle cost of option 1 turns out to be unacceptable and the handshake turns out to be fast.

### Option 1: the baseline

- **What Runwind does:** start GSR with `-r <small> -ro <folder> -ipc <socket> -write-first-frame-ts yes` once the WoW window exists; on `CHALLENGE_MODE_START` send `start-replay-recording`; on the end, `stop-replay-recording` (the reply carries the path).
- **Buffer size:** GSR requires `-r` of 2 to 86400 s. Here it is only a requirement of the mode, so a small value is enough. RAM for a buffer is bitrate times length: at an assumed 25 Mbit/s, 30 s is about 94 MB and 120 s about 375 MB (arithmetic on an assumed rate, not measured).
- **Crash safety:** the recording file is written through the same muxer settings as a normal recording: `.mkv`, or `.mp4` with hybrid fragmentation on FFmpeg 8.1 or later (`src/recorder/muxer.c`). [#138](https://github.com/arteven/runwind/issues/138) lists the check.
- **Exact start:** the `.ts` file gives the wall-clock time of the first frame, so Runwind can tell, per Run, how much of the countdown the file holds. This feeds Sync and also records how late the line was.
- **Limit:** the earliest the file can start is the request. Anything the line was late by is lost.

### Option 2: the cheap pre-roll

Send `save-replay` with `seconds = lateness + margin` and `start-replay-recording` together. When both are pending they are handled in the same loop iteration (above), so the replay clone ends where the recording's forced keyframe begins, with no overlap or gap of more than a frame **in theory**. Two IPC requests are not atomic: if one lands a tick later, there is a gap or overlap of some frames. [#141](https://github.com/arteven/runwind/issues/141) check 8 already measures it.

- **Joining without re-encoding.** mpv can play several files as one timeline with an EDL ([EDL docs](https://github.com/mpv-player/mpv/blob/056da1d68f65c7487ce3c2dc3362efd0c55413eb/DOCS/edl-mpv.rst): "concatenate ranges of video/audio from multiple source files into a single continuous virtual file"). The format is marked not frozen, and paths may be restricted for security reasons, so a generated EDL should be loaded as an in-memory `edl://` string with absolute paths. FFmpeg's concat demuxer also joins without re-encoding ([docs](https://github.com/FFmpeg/FFmpeg/blob/n9.1/doc/demuxers.texi), "concat"), which linux-wow-recorder's stream-copy cutting suggests is cheap ([development.md](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/development.md), "Clips are never re-encoded"). Whether the audio is clean across the seam is **unverified**.
- **Cost to the model:** a Run's Footage becomes one or two files. The Replay MVP treats Footage as one file; keeping the seam inside Runwind's player (an EDL) leaves that unchanged for everything above it.
- **Sync:** the replay save has no `.ts` file, so the start of the first file is known only as the recording's first-frame time minus the first file's duration, with an error of about one frame. Fine for Sync, which already carries an estimated or user-set Anchor.
- **The pre-roll is also how to cover a late line:** with N set from the line's age, Runwind gets what wow-recorder gets.

### Option 3: a patch to GSR

The change that would make `start-replay-recording` take `seconds` is to walk the replay buffer from the chosen keyframe under both of the encoder's mutexes, write those packets into the new output, register the destinations with the first timestamp of that keyframe, and release the mutexes so that no packet is lost or written twice. It reuses most of `replay_save.c` (212 lines) and the shape of `recorder_apply_replay_recording_toggle` (about 80 lines), plus an IPC option parser like the existing one for `save-replay` (42 lines), a handler in `main.c`, and the man page. **An estimate: 150 to 300 added lines in five files.** For comparison, wow-recorder's equivalent change is about 320 lines in one OBS file.

- **Licence:** GSR is GPL-3.0-only (Arch metadata, `LICENSE`). A patch to it is GPL-3.0-only. Runwind stays a separate program talking over a socket, so the patch does not touch Runwind's licence.
- **Would upstream take it?** Unknown. The README has no contribution section, no mention of patches or pull requests, and the project is hosted on the author's own cgit. The author's own `TODO` file does not mention starting a recording from the buffer. This needs a direct question to the maintainer.
- **If not accepted:** Runwind would have to ship its own build. That drops the Arch package and the Flatpak, which [#138](https://github.com/arteven/runwind/issues/138) counts as GSR's availability advantage.

### Option 4: record everything, cut later

[linux-wow-recorder](https://github.com/Visner-org/linux-wow-recorder/blob/824143afa7aff69a63acaf413a2fe4521552856b/docs/user-guide.md) does this on Linux with GSR: it records the whole WoW session to `.mkv`, cuts each key with stream copy afterwards, and keeps full recordings 3 days. It estimates "a few GB per hour". It is the only option that still has video when the `START` line is missing (Runwind would have to place the key from the `END` line instead) and the only one that can show the keystone going in. Against it: the disk churn, which rolling storage must absorb; a long file that is "not cut yet" until the session ends; and Runwind would own the cut. mpv's EDL can address a range of a file (`file,start,length`), so playback of an uncut session is possible without cutting first.

### Options 5 and 6

- **OBS:** stock 33.0.3 saves the replay buffer as a separate file, so it is option 2 with the same join and a running GUI app ([#138](https://github.com/arteven/runwind/issues/138)). Using the fork's `convert` would mean building that fork (based on OBS 31.1.x) and hosting libobs, which [#138](https://github.com/arteven/runwind/issues/138) already ruled out.
- **GStreamer:** rolling `splitmuxsink` segments give the pre-roll and crash safety in one design, and `max-files` bounds the disk. A Run is then the segments from a boundary at or before the wanted time, joined by an EDL. It is the only option where "before the key" falls out of the design, and the most work: the portal, audio mixing and the encoder are ours. Keep it as the fallback engine, not as a way to solve this.

## Recommendation

1. **Decide the engine first ([#141](https://github.com/arteven/runwind/issues/141)); this ticket does not change that choice.** With GSR, use option 1.
2. **Run the capture before the key, not after it.** The spec should say the recorder is started when the WoW window appears, with the portal pick remembered. If that is too costly in frame rate when idle, say so in #141 and fall back to option 0 with a measured handshake time, or to option 4.
3. **Treat pre-key footage as insurance against a late line, not as a feature.** Write the trigger as "start on the line, and if the line is older than the capture knows, cut back that far", which is option 2 with N computed like wow-recorder's offset. The default N should be small (the line's age plus a few seconds).
4. **Do not promise the keystone going in.** If the owner wants it, that is option 4 or a long buffer, and the Replay timeline would have to extend before −0:09, which it does not today ([`FirstPositionText`](../../src/ViewModels/Replay/ReplayViewModel.cs) is the start of the countdown).
5. **Do not patch GSR yet.** Revisit only if the two-file seam from option 2 turns out ugly in #141; then ask the maintainer first.

## Checks for #141

1. **START against the video.** With a GSR running in replay mode and `-write-first-frame-ts`, record one real key (a low one will do). Note in the video the first frame that shows the countdown, the "1" frame and the zero. Compare with the `START` stamp, with Warcraft Logs' `dungeonstart` (upload the log) and with the official timer. This answers the hunch directly.
2. **Line lateness on Linux.** Run the `tail` script from [#139](https://github.com/arteven/runwind/blob/research/local-combat-log/docs/research/local-combat-log.md) beside the game for at least 10 key starts, so `START` is measured under Lutris and not only on Windows.
3. **Request to first frame.** Send `start-replay-recording` and read the `.ts` file: how long from the request to the first frame, at 60 fps, with H.264 or AV1.
4. **Spawn on the line, for comparison.** Time from process start to first frame with a restored portal session, to see whether option 0 is dead.
5. **Idle cost.** GSR in replay mode (`-r 10`) while WoW runs, against no recorder and against a normal recording: frame rate, frame times, RAM at 10 s and at 120 s.
6. **The seam.** `save-replay` plus `start-replay-recording` sent back to back: gap or overlap in frames, audio click, and playback and seeking across the seam through libmpv with an EDL.
7. **Crash.** `kill -9` the recorder during a `-ro` recording and open the file in Runwind (also in [#138](https://github.com/arteven/runwind/issues/138)).
8. **Missing line.** What happens with logging off: confirm that nothing triggers, and decide whether the setup check ([#139](https://github.com/arteven/runwind/issues/139)) is enough.
9. **Ask the owner** how much of the key's lead-up they want to see (the countdown only, or the group readying).

## Sources not reachable from the sandbox

- GSR upstream (`git.dec05eba.com`, `repo.dec05eba.com`, `dec05eba.com/snapshot`): the code was read from the hash-verified tree described above, and the cgit links are the canonical form for the tag.
- Warcraft Wiki and Blizzard's sites: not needed here. The Blizzard UI behaviour comes from the [UI source mirror](https://github.com/Gethe/wow-ui-source/tree/ff5f9e75ada8a1114ee161bf83b6ae7dcf80dd32) at 12.1.7 build 71423.
