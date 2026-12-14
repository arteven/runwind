# Recording the WoW window on KDE Plasma Wayland

Research for [#138](https://github.com/arteven/runwind/issues/138). Done 2026-12-14 from source code, man pages, project docs and the Arch package index. Nothing was run: there is no display or GPU here. Claims marked **unverified** have no primary source, and the [checks for the desktop](#checks-for-141) are what [#141](https://github.com/arteven/runwind/issues/141) has to prove.

## Short answer

Use **gpu-screen-recorder** (GSR) as a child process, capturing the WoW window through the desktop portal and controlled over its unix socket. It covers every requirement in one program, with two things to prove: the frame-rate cost, and which hardware codecs Manjaro's Mesa leaves enabled (ask for AV1 if H.264 is missing).

| Rank | Candidate for #141 | Why it is here |
|---|---|---|
| 1 | GSR, portal window capture (`-w portal`) | Purpose-built, headless, socket control, crash-safe files, replay buffer, per-app audio |
| 1b | GSR, direct monitor capture (`-w <monitor>`) | Same engine, no prompt at all; try beside 1 to compare frame cost. Records whatever is on the screen |
| 2 | A running OBS over obs-websocket | Mature and fully featured, but the user must keep a GUI app set up and running |
| 3 | Our own GStreamer pipeline on the portal | Full control, but we write and maintain the recorder ourselves |

Not worth trying: embedding libobs, ffmpeg alone, Plasma's own recorder (KPipeWire/Spectacle), wf-recorder, wl-screenrec ([why](#ruled-out)).

## Versions

From the [Arch package index](https://archlinux.org/packages/) on 2026-12-14. Manjaro follows Arch with a delay, and its own repositories could not be reached from here, so the installed versions are **unverified**.

| Package | Arch `extra` |
|---|---|
| gpu-screen-recorder | 6.2.3 (GPL-3.0-only) |
| obs-studio | 33.0.3 |
| gstreamer, gst-plugin-va | 1.28.9 |
| gst-plugin-pipewire, pipewire | 1.6.12 |
| ffmpeg | 9.1 |
| mesa | 26.3.1 |
| kwin, xdg-desktop-portal-kde, kpipewire | 6.8.4 |
| xdg-desktop-portal | 1.22.1 |

obs-vkcapture and obs-pipewire-audio-capture are not in Arch's official repositories.

The GSR author's host was unreachable from here. GSR behaviour below was read from a third-party mirror of **6.2.1** ([zydezu fork at `9472fc1`](https://github.com/zydezu/gpu-screen-recorder-hvc1-tag-patch/tree/9472fc1), an unofficial copy), cited as "GSR [file]". The Arch 6.2.3 [file list](https://archlinux.org/packages/extra/x86_64/gpu-screen-recorder/files/) confirms it ships `gsr-cli`.

## The portal, shared by candidates 1, 2 and 3

On Wayland an ordinary program gets another window's pixels through `org.freedesktop.portal.ScreenCast`: the desktop shows a picker, then hands back a PipeWire stream.

**Picking the window.** KDE's portal offers monitors, windows and a virtual output ([screencast.h](https://github.com/KDE/xdg-desktop-portal-kde/blob/v6.8.4/src/screencast.h)). The user picks in KDE's dialog; the program cannot choose a window itself. A Wine/Proton game is an ordinary window to KWin, under XWayland or Wine's Wayland driver.

**Remembering the permission.** Yes.

- The program asks with `persist_mode=2` ("until explicitly revoked") and gets a `restore_token`. The token works **once**; each start returns a new one that must be saved ([ScreenCast spec](https://github.com/flatpak/xdg-desktop-portal/blob/1.22.1/data/org.freedesktop.portal.ScreenCast.xml)). GSR and OBS both do this.
- KDE's dialog has "Allow the application to do this without asking next time", ticked by default ([ScreenChooserDialog.qml](https://github.com/KDE/xdg-desktop-portal-kde/blob/v6.8.4/src/ScreenChooserDialog.qml)).
- KDE finds a remembered window again by **exact app id and a similar title**, and shows the dialog again if it cannot ([screencast.cpp](https://github.com/KDE/xdg-desktop-portal-kde/blob/v6.8.4/src/screencast.cpp), `tryMatchWindows`). So capture must start only **after the WoW window exists**, or the user gets a prompt as the game launches.

**What window capture records.** KWin renders that window (and its popups) offscreen whenever it is damaged, at the window's own size, 8-bit ([windowscreencastsource.cpp](https://github.com/KDE/kwin/blob/v6.8.4/src/plugins/screencast/windowscreencastsource.cpp)). Other windows and notifications are not in it, and frame rate follows the game's damage. When the window closes, the stream closes. A size change renegotiates the stream; GSR scales it into the fixed video size (GSR `src/capture/portal.c`). No HDR through the portal (GSR man page).

**KDE side effects.** Screen sharing turns on Do Not Disturb unless "During screen sharing" is unticked, and can show a "Screen casting" tray item ([screencast.cpp](https://github.com/KDE/xdg-desktop-portal-kde/blob/v6.8.4/src/screencast.cpp)). GSR's README notes a KDE bug with rotated monitors and fullscreen windows under portal capture.

## 1. gpu-screen-recorder

Sources: GSR `README.md`, `gpu-screen-recorder.1`, `gsr-cli.1` and `src/`.

- **Window.** `-w portal -restore-portal-session yes`, with `-portal-session-token-filepath` so Runwind owns its own token. `-w window` is X11 only.
- **Monitor alternative.** `-w DP-1` or `-w screen` reads the display's framebuffer (KMS): no portal dialog, no Do Not Disturb, HDR possible. It needs `gsr-kms-server` with `cap_sys_admin` (otherwise a `pkexec` password prompt). README lists an AMD cursor-flicker issue with it on some GPUs.
- **Hardware encoding.** VAAPI or Vulkan; H.264 (default), HEVC, AV1. `--info` reports what the machine supports.
- **Audio.** `-a default_output` (what you hear), `default_input` (mic), `app:<name>` (one program, needs PipeWire), `app-inverse:<name>`. Sources joined with `|` are mixed into **one track**; repeated `-a` makes separate tracks. Use one mixed track, since mpv plays one track by default. It follows a change of default device (`src/sound.c`).
- **Rolling buffer.** `-r <seconds>` (2 to 86400), in RAM by default or `-replay-storage disk`. `gsr-cli save-replay <seconds>` saves any length. `-ro <dir>` adds a normal recording alongside, sharing the one encode.
- **Pre-roll catch.** The normal recording starts at the next keyframe and does **not** include the buffer (`src/recorder/recorder.c`). Options for [#143](https://github.com/arteven/runwind/issues/143):

  | Approach | Result | Cost |
  |---|---|---|
  | Short replay buffer, plus `-ro` recording at key start, plus `save-replay` just after | Crash-safe key file and a separate pre-roll file that overlaps it | Join them, or keep two |
  | Buffer longer than any key, one `save-replay` at the end | One file with pre-roll | A crash loses everything, even on disk: the disk buffer is raw packet chunks, not a video (`src/replay_buffer/`) |
  | Normal recording the whole time WoW runs, cut later | One file, no gap | Disk churn; a second step |

- **Crash.** `.mkv`, and `.mp4`/`.mov` with FFmpeg 8.1 or later (hybrid fragmented), stay playable if GSR is killed. The file is finalised into a plain MP4 on a clean stop.
- **mpv.** H.264/HEVC/AV1 with Opus in MP4 or MKV. Variable frame rate by default; the README recommends mpv for it. Keyframes every 2 s (`-keyint`).
- **Frame cost.** The README claims much less than OBS, on older hardware and by the author's own videos. **No independent measurement for this machine.**
- **From C#.** Start the process with `-ipc <socket>`; send newline-terminated JSON (`save-replay`, `start-replay-recording`, `stop-replay-recording`, `stop`, `set-paused`). Replies to the saving commands arrive when the file is on disk and carry its path. `UnixDomainSocketEndPoint` is enough; no signals or P/Invoke.
- **Sync bonus.** `-write-first-frame-ts yes` writes the wall-clock and monotonic time of the first frame beside a normal recording (not beside a replay save). Useful to [#145](https://github.com/arteven/runwind/issues/145).
- **Licence.** GPL-3.0-only. Run as a separate program over a socket, it should count as mere aggregation and not combine with Runwind ([GPLv3 section 5](https://www.gnu.org/licenses/gpl-3.0.html#section5); not legal advice). Linking or copying its code would tie the combined work to version 3 only.
- **Availability.** Arch `extra` (6.2.3); also Flathub, which bundles the video drivers.
- **GPU.** It captures and encodes on the GPU driving the monitor; you cannot choose one (README).

## 2. OBS, already running, over obs-websocket

- **Window.** The "Window Capture (PipeWire)" source, portal with a restore token ([screencast-portal.c](https://github.com/obsproject/obs-studio/blob/33.0.3/plugins/linux-pipewire/screencast-portal.c)). Alternative: [obs-vkcapture](https://github.com/nowrep/obs-vkcapture) 1.5.6 (GPL-2.0-or-later) hooks the game's Vulkan frames with no dialog, but needs `OBS_VKCAPTURE=1` in Lutris and a layer loaded into the game process.
- **Hardware encoding.** VAAPI H.264, HEVC and AV1, including texture (no copy through system memory) variants ([obs-ffmpeg-vaapi.c](https://github.com/obsproject/obs-studio/blob/33.0.3/plugins/obs-ffmpeg/obs-ffmpeg-vaapi.c)).
- **Audio.** Built in: whole output device and microphone ([linux-pulseaudio](https://github.com/obsproject/obs-studio/tree/33.0.3/plugins/linux-pulseaudio)). Per-app capture needs the [PipeWire audio capture plugin](https://github.com/dimtpap/obs-pipewire-audio-capture) 1.2.2 (GPL-2.0-or-later).
- **Rolling buffer.** Replay buffer in RAM, default 20 s and 512 MB ([OBSBasic.cpp](https://github.com/obsproject/obs-studio/blob/33.0.3/frontend/widgets/OBSBasic.cpp)), saved as its own file. Recordings can be split on request (`SplitRecordFile`).
- **Crash.** Default container is Hybrid MP4 (same file), which "combines fault-tolerance of fragmented MP4" with ordinary MP4 compatibility ([30.2.0 notes](https://github.com/obsproject/obs-studio/releases/tag/30.2.0)).
- **mpv.** Yes (MP4/MKV).
- **Frame cost.** OBS composites a scene before encoding, more work than GSR in principle. **Unmeasured.**
- **From C#.** [obs-websocket](https://github.com/obsproject/obs-websocket/blob/master/docs/generated/protocol.md) is built into OBS: `StartRecord`, `StopRecord`, `SaveReplayBuffer`, `GetLastReplayBufferReplay`, `RecordStateChanged` with `outputPath`, `CreateRecordChapter`. A .NET client exists ([obs-websocket-dotnet](https://github.com/BarRaider/obs-websocket-dotnet), MIT).
- **Catches.** OBS must be running with a display (`--minimize-to-tray`, `--startreplaybuffer`; there is no headless mode among its [options](https://github.com/obsproject/obs-studio/blob/33.0.3/frontend/obs-main.cpp)). The user, or Runwind over the socket, has to own a scene, profile and server password in their OBS.
- **Licence.** GPL-2.0-or-later ([README](https://github.com/obsproject/obs-studio/blob/33.0.3/README.rst)): compatible. Over the socket it is a separate program anyway.
- **Availability.** Arch `extra`; plugins from AUR or Flathub.

## 3. Our own GStreamer pipeline on the portal

- **Window.** Runwind calls the portal itself over D-Bus, keeps the token, and passes the PipeWire `fd` and node to `pipewiresrc` ([gstpipewiresrc.c](https://github.com/PipeWire/pipewire/blob/1.6.12/src/gst/gstpipewiresrc.c)). The pipeline has no portal support of its own. The `fd` makes a `gst-launch` child process awkward, so plan on in-process [gstreamer-sharp](https://github.com/GStreamer/gstreamer/tree/main/subprojects/gstreamer-sharp).
- **Hardware encoding.** `vah264enc`, `vah265enc`, `vaav1enc` ([va plugin](https://github.com/GStreamer/gstreamer/tree/main/subprojects/gst-plugins-bad/sys/va)).
- **Audio.** Ours to build: source, mixer, encoder; per-app capture means managing PipeWire links.
- **Rolling buffer and crash safety.** `splitmuxsink` writes segments and can cap their number with `max-files` ([source](https://github.com/GStreamer/gstreamer/blob/main/subprojects/gst-plugins-good/gst/multifile/gstsplitmuxsink.c)); `mp4mux` has fragmented modes ([source](https://github.com/GStreamer/gstreamer/blob/main/subprojects/gst-plugins-good/gst/isomp4/gstqtmux.c)). Segments give pre-roll and crash safety in one design, the one real advantage over GSR.
- **mpv.** Yes, with standard codecs and containers.
- **Frame cost.** **Unmeasured**, and depends on us keeping frames in GPU memory.
- **Licence.** GStreamer is LGPL: compatible.
- **Availability.** Arch `extra`.

## Ruled out

| Option | Reason |
|---|---|
| libobs inside Runwind | GPL-2.0-or-later, so allowed, but it means hosting OBS's graphics and plugin runtime from C#. No maintained .NET binding for Linux found (**unverified**). OBS over a socket gets the same engine for far less work |
| ffmpeg 9.1 | No PipeWire or portal input ([device list](https://github.com/FFmpeg/FFmpeg/blob/n9.1/libavdevice/alldevices.c)). `kmsgrab` needs `CAP_SYS_ADMIN` on ffmpeg itself and grabs a whole display ([docs](https://github.com/FFmpeg/FFmpeg/blob/n9.1/doc/indevs.texi)). `x11grab` only reaches the XWayland side |
| KPipeWire / Spectacle | Records system audio and mic, but has no HEVC or AV1 and no replay buffer ([kpipewire](https://github.com/KDE/kpipewire/tree/v6.8.4/src)). Using it from C# needs a C++ shim |
| wf-recorder, wl-screenrec | Need `wlr-screencopy` (wl-screenrec also takes `ext-image-copy-capture`) ([wf-recorder](https://github.com/ammen99/wf-recorder), [wl-screenrec](https://github.com/russelltg/wl-screenrec)); KWin 6.8.4 has [neither](https://github.com/KDE/kwin/tree/v6.8.4/src/wayland) |
| wow-recorder | Windows only ([README](https://github.com/aza547/wow-recorder)) |

## The Manjaro codec risk

This affects every candidate that uses the system's Mesa.

- Mesa builds only royalty-free codecs unless the distribution asks for more: `video-codecs` defaults to `all_free`, for VA-API and Vulkan alike ([meson.options](https://github.com/chaotic-cx/mesa-mirror/blob/main/meson.options), a Mesa mirror). AV1 is in that set; H.264 and HEVC are not.
- GSR's README says Manjaro disables hardware H.264/HEVC on AMD and Intel. A Manjaro packaging mirror (archived 2026-08, Mesa 25.2.4) sets no `video-codecs` option ([PKGBUILD](https://github.com/manjaro-contrib/packages-extra-mesa/blob/HEAD/PKGBUILD)).
- Whether today's Manjaro Mesa still does this is **unverified**.

If it does: record **AV1** (`-k av1`; an RX 9070 should encode and mpv should decode it in hardware, both **unverified**), or use GSR's Flatpak, which bundles drivers.

## Checks for #141

1. `vainfo` and `gpu-screen-recorder --info`: which of H.264, HEVC and AV1 encode on the RX 9070, and that nothing runs on the Raphael iGPU.
2. Installed versions of gpu-screen-recorder (need `gsr-cli`, so 6.x) and FFmpeg (8.1 or later for crash-safe MP4; otherwise record MKV).
3. WoW appears in KDE's window list; the choice survives restarting WoW, Battle.net and the PC. What happens if recording starts before the window exists.
4. Frame rate and frame times in a real key, GPU busy, with: no recorder, GSR portal window, GSR monitor, OBS. Include vsync and VRR as normally played.
5. Kill the recorder with `kill -9` mid-recording; open the file in Runwind and seek.
6. Audio: `default_output` against `app:` names for WoW and the voice chat app (`--list-application-audio` shows Wine's name); one mixed track; switching headset mid-recording; mic on.
7. Alt-tab, minimise, another virtual desktop, resolution or window-mode change: does the video freeze, stretch or stop?
8. Replay save plus `-ro` recording: do the two files overlap with no gap?
9. Video plays and seeks in Runwind's libmpv, including a 45-minute variable-frame-rate AV1 file.
10. Monitor capture with the Arch package asks for no password.
11. Do Not Disturb and the tray item: acceptable, or worth a setup hint.
12. Only if the hook is tried: obs-vkcapture loads inside Lutris's Proton runtime. Whether Blizzard's anti-cheat tolerates such a layer is **unverified**, so prefer the portal.
