# Video playback options for Avalonia on Linux/Wayland

Research for [#2](https://github.com/arteven/runwind/issues/2). Done 2026-12-08 against primary sources (repos, headers, official docs, NuGet). Things I could not confirm from a primary source are marked **unverified**.

The question: how do we play Twitch and YouTube **Footage** inside an Avalonia app, Linux/Wayland first but still cross-platform, with position, seek and frame-step precise enough for manual **Sync** (pick an anchor, then nudge)?

## TL;DR

1. **Primary: libmpv, rendered through Avalonia's OpenGL (the mpv render API).** It is the only option that does all of these: precise seeking in both directions with `frame-step` / `frame-back-step`, a `double` position you can observe, built-in Twitch/YouTube resolution through its yt-dlp hook, and rendering that works on X11, under XWayland, and on Avalonia's new native Wayland backend. Several Avalonia apps already ship it, including Subtitle Edit (15k stars), which uses it as its default player on Linux and macOS.
   Wrapper: start with `HanumanInstitute.LibMpv` (+ `.Avalonia`, MIT, 0.10.1, Avalonia 12) or write a thin P/Invoke layer of our own, which is what most shipping apps do. Either way, keep it behind our own seam.
2. **Fallbacks inside the same mpv choice:** mpv's software render path (frames into a bitmap), and `wid` window embedding (X11 or XWayland only). We keep the same API and the same Sync behaviour, and only the presentation changes.
3. **Second choice: LibVLCSharp.** It is mature and LGPL. Its Avalonia `VideoView` is X11-only (it calls `XWindow`), and the overlay sits in a separate window. LibVLC 3 has only a millisecond, non-exact `set_time` and only forward frame-step. The precise APIs exist only in the unreleased LibVLC 4. There is no built-in yt-dlp integration.
4. **Not recommended now:** Avalonia's own `MediaPlayer` (paid Pro tier, LibVLC on Linux, no frame-step or position events documented). `wieslawsoltes/MediaPlayer` is promising (MIT, no airspace gap) but young, and on Linux it only has FFmpeg/LibVLC fallbacks. A DIY FFmpeg player is too much work for v1. GStreamer's .NET bindings have no official NuGet. Flyleaf is Windows-only.
5. **WebView:** `Avalonia.Controls.WebView` is now MIT and works on Linux (WPE offscreen or WebKitGTK). Keep it as the last resort only: it has no frame-step, and position comes from a JS bridge.
6. **Stream acquisition is the biggest risk, not rendering.** A resolved YouTube URL expires after 6 hours and is tied to the IP address. YouTube extraction needs yt-dlp plus a JS runtime (Deno), and it breaks periodically. Store the *page URL* in the Footage and re-resolve it on every Replay. Allow downloading Footage locally for the best seek precision and offline use.

## 1. What Avalonia itself gives us (the rendering ground truth)

| Fact | Source |
|---|---|
| On Wayland desktops, Avalonia apps run **through XWayland by default**. | [Avalonia Linux guide](https://docs.avaloniaui.net/docs/platform-specific-guides/linux) |
| A **native Wayland backend** exists since **12.1.0** (released 2026-07-09). It is opt-in through the `Avalonia.Wayland` package and `UseWayland()` / `UseWaylandWithFallback()`. `UsePlatformDetect()` does not pick it. The docs call it "at an early stage of development". | same guide; [PR #21448](https://github.com/AvaloniaUI/Avalonia/pull/21448); [PR #21734](https://github.com/AvaloniaUI/Avalonia/pull/21734) (`UseWaylandWithFallback`) |
| The Wayland backend renders with "OpenGL or OpenGL ES through EGL, with an optional dma-buf swapchain". | Linux guide |
| **`NativeControlHost` (native child windows) is not implemented on the Wayland backend.** The PR author says "Native embedding (will be a separate package …), backend-level embedding deemed impossible to implement properly". | PR #21448 body; [issue #21645](https://github.com/AvaloniaUI/Avalonia/issues/21645) |
| The Wayland backend is still settling: around 30 open `Wayland:` issues in Nov–Dec 2026 (crash races, frame pacing in [#22897](https://github.com/AvaloniaUI/Avalonia/issues/22897), and others). | `gh search issues --repo AvaloniaUI/Avalonia wayland` |
| 12.2.0 (2026-11-23) adds `OpenGlCompositionInterop.TryCreateCompatibleGlContextAsync`: long-lived GL contexts not tied to a control, whose textures are shown through `CompositionDrawingSurface`. `OpenGlControlBase` was refactored onto it. | [PR #21853](https://github.com/AvaloniaUI/Avalonia/pull/21853) |

**Consequence:** anything that embeds a native window (`NativeControlHost`: mpv `--wid`, LibVLCSharp `VideoView`, Hanuman's `NativeView`) works only while we stay on X11/XWayland. Anything that renders *into* Avalonia's GL surface (`OpenGlControlBase` or composition GL interop) or into a bitmap works on X11, on XWayland, **and** on the native Wayland backend. The second kind also has no airspace problem: Avalonia controls (the timeline, nudge buttons) can draw over the video.

## 2. Comparison

| Option | Linux render path | Works on native Wayland backend | Seek / position / frame-step | Twitch/YouTube | Licence | Maturity / evidence |
|---|---|---|---|---|---|---|
| **libmpv + render API (OpenGL)** | mpv draws into Avalonia's FBO in `OpenGlControlBase.OnOpenGlRender` (EGL or GLX) | Yes (EGL) | `seek absolute+exact`, `frame-step`, `frame-back-step`, `time-pos` as `double`, observable | Built-in `ytdl_hook` (yt-dlp) | mpv GPLv2+ by default, LGPLv2.1+ if built `-Dgpl=false`; wrappers MIT | Subtitle Edit default on Linux/macOS, FrameForge, LunaTV, HanumanInstitute.LibMpv.Avalonia |
| libmpv + software render | mpv SW render API into a bitmap | Yes | same | same | same | Subtitle Edit `mpv-sw`, Hanuman `SoftwareView` |
| libmpv + `--wid` | Native child window via `NativeControlHost` | **No** (X11/XWayland only; mpv `--wid` documents X11, win32, Android) | same | same | same | YALC (Win+Linux), Subtitle Edit `mpv-wid` |
| LibVLCSharp `VideoView` | `NativeControlHost` + `XWindow` | **No** | LibVLC 3: `set_time` in ms, no exact flag; `next_frame` forward only | None built in; pass yt-dlp URLs | LGPL-2.1+ | Official, active (3.10.2); Hyprland overlay bug |
| Avalonia Accelerate `MediaPlayer` | LibVLC on Linux, composition visual | Not stated | `Position` (TimeSpan) settable; **no frame-step, no position event documented** | Not documented | **Paid: Avalonia Pro, €899/seat/yr** | 156k downloads; recent Linux crash fixes in 12.0.2–12.0.8 |
| wieslawsoltes `MediaPlayer.Controls` | GPU composition, no `NativeControlHost`; Linux uses FFmpeg/LibVLC fallback | Not stated | `Seek(TimeSpan)` | No | MIT | 38 stars, 929 downloads, since 2026-03 |
| DIY FFmpeg (FFmpeg.AutoGen) | Our own decode → GL texture or bitmap | Yes | Exact (we own every PTS), but we build A/V sync and audio | FFmpeg reads HLS; we pass yt-dlp URLs | Bindings MIT; FFmpeg LGPL/GPL | Subtitle Edit has an `FfmpegPlayer` with its own PulseAudio sink |
| GStreamer (gstreamer-sharp) | appsink → bitmap, or GL | Possible | Exact seeks available in GStreamer | No | LGPL | No official NuGet; the community `GStreamerSharp.Core` is unlisted |
| Flyleaf | DirectX | No (Windows only) | n/a | n/a | n/a | Excluded |
| `Avalonia.Controls.WebView` + YouTube/Twitch embed | WPE offscreen SHM, or WebKitGTK | WPE yes | JS bridge only, no frame-step | Native embeds | MIT (12.1.2) | Last resort |

### 2.1 libmpv (recommended)

**Rendering.** The mpv render API (`include/mpv/render_gl.h`) renders into the host's GL framebuffer. For hardware decoding on Linux it says: "Intel/Linux: EGL is required, and also the native display resource needs to be provided (e.g. `MPV_RENDER_PARAM_X11_DISPLAY` for X11 and `MPV_RENDER_PARAM_WL_DISPLAY` for Wayland)". So the GL path is the one that survives a move to Avalonia's native Wayland backend. `--wid` is documented only for X11 ("the ID is interpreted as a `Window` on X11"), win32 and Android ([options.rst](https://github.com/mpv-player/mpv/blob/master/DOCS/man/options.rst)).

**Wrappers on NuGet:**
- `HanumanInstitute.LibMpv` / `HanumanInstitute.LibMpv.Avalonia` **0.10.1** (2026-05-29, MIT, 8.0k downloads, net10.0, Avalonia ≥ 12.0.3, depends on ReactiveUI.Avalonia). Repo: [mysteryx93/LibMpv-OpenGL](https://github.com/mysteryx93/LibMpv-OpenGL) (63 stars, now maintained by warden-vt, last push 2026-07).
  - It has `OpenGlView` (an `OpenGlControlBase`, `vo=libmpv`, `hwdec=auto` on Linux), `NativeView` (wid), and `SoftwareView`. Its README recommends EGL first on Linux "for Wayland compatibility". It requires libmpv ≥ 0.40.
  - **Naming trap:** the README tells you to `dotnet add package LibMpv` / `LibMpv.Avalonia`. On nuget.org, `LibMpv.Avalonia` is a *different*, stale package (1.0.0, 2024-01-07). The real IDs are `HanumanInstitute.*`.
  - Source observation, untested: `OpenGlView.OnOpenGlInit` chooses between a Wayland and an X11 display by checking the `WAYLAND_DISPLAY` env var, not the Avalonia backend actually in use. Under XWayland that variable is set even though Avalonia renders through X11, so the VA-API interop display may not match the GL context. Watch for this in a spike.
  - Past issue: [#6](https://github.com/mysteryx93/LibMpv-OpenGL/issues/6) "compiled for linux displays the MPV video in a separate window" (closed).
- **Rolling our own** P/Invoke for roughly 20 `mpv_*` functions plus an `OpenGlControlBase` is what most shipping Avalonia apps do: Subtitle Edit (`LibMpvDynamic*`), Yet-Another-Lossless-Cutter (`Yalc/Mpv/LibMpv.cs`), FrameForge (`LibMpvBindings.cs`), Torsher-Player (`MpvNative.cs`), matinee (`Matinee.Mpv/Native`). The surface we need is small (`mpv_create`, `set_option`, `command`, `observe_property`, `wait_event`, `render_context_*`).

**Evidence of real use (Avalonia + libmpv):**
- [SubtitleEdit/subtitleedit](https://github.com/SubtitleEdit/subtitleedit) (15.2k stars, active). Its Avalonia UI picks the video backend in `src/ui/Features/Main/Layout/InitVideoPlayer.cs`: `mpv-opengl`, `mpv-wid`, `mpv-sw`, `mpv-metal` (macOS), `vlc`, `ffmpeg`. The default is `MpvWid` on Windows and `MpvOpenGl` everywhere else (`src/ui/Logic/Config/SeVideo.cs`). This is the closest real-world analogue to Runwind (a timeline synced to video, frame stepping).
  - [#11657](https://github.com/SubtitleEdit/subtitleedit/issues/11657) (open): **black/frozen video with `mpv-opengl` on Arch Wayland + AMD Vega**, with audio and timer still working. libvlc failed on the same machine with hwdec errors.
  - [#14847](https://github.com/SubtitleEdit/subtitleedit/issues/14847): silent fallback to llvmpipe. Log `GL_RENDERER` at startup.
  - [#15971](https://github.com/SubtitleEdit/subtitleedit/issues/15971): leaked mpv instance after a fullscreen round trip.
- [0x90d/Yet-Another-Lossless-Cutter](https://github.com/0x90d/Yet-Another-Lossless-Cutter): "Frame-accurate lossless video cutter … Avalonia + libmpv + ffmpeg". Uses `hr-seek=yes`, `hr-seek-framedrop=no`, `absolute+exact` seeks, and `frame-step`/`frame-back-step` (`Yalc/Mpv/MpvPlayer.cs`). On Linux it uses `wid`, so XWayland only.
- [VblankLabs/frameforge](https://github.com/VblankLabs/frameforge) (video analysis and A/B, `MpvOpenGlView`), plus about 15 other small Avalonia+libmpv players found by `gh search repos libmpv avalonia` (Jellyfin and IPTV clients, among others).

**Licence.** "mpv as a whole is licensed under the GNU General Public License GPL version 2 or later … by default", and LGPLv2.1+ "if built without using any GPL only files" (`-Dgpl=false`) ([Copyright](https://github.com/mpv-player/mpv/blob/master/Copyright)). This doesn't matter for a personal tool. If Runwind is ever distributed, use the distro libmpv on Linux and an LGPL build on Windows (zhongfly publishes `mpv-dev-lgpl-*`, per matinee's survey below).

**Shipping libmpv.** mpv publishes no official prebuilt libmpv. Latest release: v0.42.0 (2026-11-05).
- Linux: distro package (needs ≥ 0.40 for Hanuman).
- Windows: shinchiro/zhongfly builds.
- matinee's [libmpv packaging survey](https://github.com/mtfarkas/matinee/blob/main/docs/superpowers/notes/2026-11-21-libmpv-packaging-survey.md) compares how jellyfin-desktop, mpv.net, Celluloid, Haruna, media-kit and others do it. This is useful later for the Windows recorder build.

### 2.2 LibVLCSharp

- `LibVLCSharp.Avalonia` 3.10.2. Official ([videolan/libvlcsharp](https://github.com/videolan/libvlcsharp), canonical tracker on code.videolan.org), active (commits Oct–Nov 2026). LibVLC stable is still 3.0.x (VLC 3.0.24). LibVLC 4 exists only as preview builds on feedz.io (`docs/libvlc_preview.md`).
- `VideoView.cs` on Linux sets `_mediaPlayer.XWindow = (uint)_platformHandle.Handle`, which is X11 only. Its README says the overlay "is really a detached window over your video control", and you have to put overlay content *inside* `VideoView`.
- On tiling Wayland compositors this falls apart: VideoLAN [#644](https://code.videolan.org/videolan/LibVLCSharp/-/work_items/644) "Two separate windows in Avalonia demo on Hyprland WM" (the controls render in their own window).
- `docs/linux-setup.md` requires `XInitThreads` via libX11.
- Software path: `libvlc_video_set_callbacks` (per `docs/how_do_I_do_X.md`) gives frames we can blit into a `WriteableBitmap`. That works anywhere, but costs CPU.
- **Timing in LibVLC 3** (`include/vlc/libvlc_media_player.h`, 3.0.x branch):
  - `libvlc_media_player_get_time` returns `libvlc_time_t` in **ms**.
  - `libvlc_media_player_set_time(p_mi, i_time)` takes ms and has **no precise/fast flag**.
  - Only `libvlc_media_player_next_frame` exists (forward). There is no back-step.
- **LibVLC 4** (master) adds `set_time(…, bool b_fast)`, `libvlc_media_player_previous_frame` ("LibVLC 4.0.0 or later"), `libvlc_media_player_watch_time` for exact display time, and `libvlc_video_set_output_callbacks` with an OpenGL engine (GPU interop without a native window). That would make LibVLC competitive, but it is unreleased.

### 2.3 Avalonia's own MediaPlayer (Avalonia Accelerate)

- Package `Avalonia.Controls.MediaPlayer` 12.0.8. "This package requires Avalonia Accelerate license". The [quickstart](https://docs.avaloniaui.net/accelerate/components/media-player/quickstart) says it is part of **Avalonia Pro**, which [pricing](https://avaloniaui.net/pricing) lists at **€899/year per seat**.
- Linux backend: "System-installed LibVLC … Requires LibVLC 3.0.21 or higher". It renders into a composition visual (`MediaPlayerPresenter`).
- API ([MediaPlayer reference](https://docs.avaloniaui.net/accelerate/components/media-player/mediaplayer)): settable `Position`, `Duration`, `IsSeekable`, and lifecycle events. **No frame-step, no position-changed event, and no precision notes.** Because it sits on LibVLC 3 on Linux, it inherits LibVLC 3's ms, non-exact seeking.
- Release notes 12.0.2–12.0.8 are mostly Linux/VLC crash fixes.
- Verdict: paid, less precise than libmpv, and no ytdl integration. Not worth it for Runwind.

### 2.4 Other native candidates

- **wieslawsoltes/MediaPlayer** (`MediaPlayer.Controls` 12.2.0, MIT, created 2026-03, 38 stars): "GPU-accelerated media playback for Avalonia with no airspace gap". It has native AVFoundation/Media Foundation backends. On Linux it only has "FFmpeg and LibVLC fallback modes … for compatibility and diagnostics". Worth watching; too young and Linux isn't a first-class target.
- **DIY FFmpeg**: `FFmpeg.AutoGen` 9.0.1.1 (2026-08, bindings now MIT; [repo](https://github.com/Ruslan-B/FFmpeg.AutoGen)). `Sdcb.FFmpeg` is stale (7.0.0, 2024-04; last push 2025-03).
  - This gives perfect frame identity, because we own every PTS. But we would also have to write A/V sync, audio output, buffering and HLS networking error handling.
  - Subtitle Edit did exactly this as an *alternative* backend (`Logic/VideoPlayers/Ffmpeg/*` with `PulseAudioSink`, `WaveOutAudioSink`, `FfmpegFrameIndexer`). It is not its default.
  - Not for v1. Possibly useful later for frame-indexed analysis (AI) as a separate decode path, not a player.
- **GStreamer**: `gstreamer-sharp` lives in the GStreamer monorepo (`subprojects/gstreamer-sharp`, updated 2026-08). Its README says it "wraps the API exposed by Gstreamer 1.12" and "is not installed as part of the system. It should either be built into a Nuget or used as a subproject". There is no official NuGet; the community `GStreamerSharp.Core` (1.28.4) is **unlisted** by its owner. Only one Avalonia+GStreamer repo turned up (0 stars). Not recommended.
- **Flyleaf** ([SuRGeoNix/Flyleaf](https://github.com/SuRGeoNix/Flyleaf)): "Powered by FFmpeg and DirectX … for WPF, WinUI and WinForms". Windows only, excluded.
- **Mpv.NET**: the NuGet `Mpv.NET` 1.2.0 is WinForms-era. [mpv.net](https://github.com/mpvnet-player/mpv.net) is a Windows player app, not a library.

### 2.5 WebView (last resort)

- `Avalonia.Controls.WebView` 12.1.2 is now **MIT** (962k downloads). [NativeWebView](https://docs.avaloniaui.net/controls/web/nativewebview) on Linux "prefers WPE WebKit, which renders offscreen using SHM, and uses WebKitGTK whenever WPE is not installed".
  - The WPE offscreen path avoids native-window embedding.
  - The docs contradict each other on WebKitGTK under Wayland. The [Accelerate quickstart](https://docs.avaloniaui.net/accelerate/components/webview/quickstart) says WebKitGTK needs the x11 GDK backend (XWayland).
- For Sync it is the weakest option. Position and seek go through the YouTube IFrame / Twitch embed JS APIs over a JS bridge, with no frame-step and ads/UI chrome in the way. I did not research those embed APIs in depth, because the issue ranks this option last.

## 3. Getting a playable stream for Footage

**yt-dlp is the de-facto resolver.** It is Python, so from .NET "as a library" in practice means running it as a **separate process**: `yt-dlp -J` / `-g`, or letting mpv run it.
- Very active (213k stars; releases 2026-11-23 and 2026-12-06).
- Ship or locate an updatable binary. YouTube changes break older versions.

**mpv's ytdl hook** (`player/lua/ytdl_hook.lua`, enabled by `--ytdl=yes`, the default):
- Its default `include` pattern already matches `youtube.com`, `youtu.be` **and `twitch.tv`**. It searches `yt-dlp`, `yt-dlp_x86`, `youtube-dl` on PATH, or uses `ytdl_hook-ytdl_path`.
- `--ytdl-format` default: `bestvideo*+bestaudio/bestvideo+bestaudio/best`. It merges separate video and audio streams itself.
- `--ytdl-raw-options` passes arbitrary options (cookies, `--js-runtimes`, …).
- It works under libmpv: `mpv_create` disables config files and terminal, but not built-in scripts (`client.h`). It needs a Lua-enabled libmpv. Distro builds have Lua; media-kit's slim LGPL build disables it (`-Dlua=disabled`, per matinee's survey).
- Using the hook is less code. Resolving ourselves (`yt-dlp -J`, then `loadfile` with the URLs) gives us control over re-resolution, caching and error messages. Start with the hook and keep that seam open.

**YouTube (current state, primary sources):**
- yt-dlp "needs to solve JavaScript challenges presented by YouTube using an external JavaScript runtime". Deno is the default and recommended runtime; Node ≥ 22, QuickJS and Bun are opt-in ([EJS wiki](https://github.com/yt-dlp/yt-dlp/wiki/EJS)).
- I ran yt-dlp 2026.12.06 without a runtime here. It warned "YouTube extraction without a JS runtime has been deprecated, and some formats may be missing", but still resolved via the `visionos` client.
- PO tokens: some clients need them for streaming URLs, and "requests for the affected clients' format URLs may return HTTP Error 403". The `web` client has "Only SABR formats available" ([PO Token Guide](https://github.com/yt-dlp/yt-dlp/wiki/PO-Token-Guide); issues [#12482](https://github.com/yt-dlp/yt-dlp/issues/12482), [#17666](https://github.com/yt-dlp/yt-dlp/issues/17666), both open).
- **Measured here:** the resolved googlevideo URLs carried `expire=1796782894` and `met=1796761294`, a **21,600 s = 6 h** lifetime. They also carried `ip=<our IP>`, so they are IP-bound. The output was separate video (itag 401) and audio (itag 251) URLs.
- Consequence: **never store resolved URLs in Footage. Store the page URL and re-resolve on each Replay.** A paused Replay longer than about 6 h needs a re-resolve plus a seek back to the position.

**Twitch VODs** (yt-dlp `extractor/twitch.py`):
- yt-dlp gets a `VideoPlaybackAccessToken` through GQL and then requests an HLS playlist from `usher.ttvnw.net/vod/<id>.m3u8` with `sig` and `token`. Subscriber-only content needs `auth-token` cookies ("You must be logged into an account that has …").
- The token has a lifetime, so the same rule applies: re-resolve per Replay. I could not measure the Twitch lifetime because usher and gql are blocked from this sandbox (**unverified**).
- Twitch VODs expire on Twitch's side too (a platform policy; **unverified** here). That is a strong argument for an optional "download Footage locally" action.

**Seeking in HLS/DASH:**
- An exact seek decodes from the previous keyframe ("Such seeks require decoding video from the previous keyframe up to the target position", `--hr-seek`). Over the network, mpv first has to fetch the segment that contains that keyframe, so expect noticeable latency per nudge on remote Footage.
- mpv's demuxer cache (`--cache`, `--demuxer-max-back-bytes`) keeps recently played data seekable. Raising the back-buffer makes small backward nudges local.
- **Local files make Sync nudging much faster, and they don't expire.** The future recorder will produce local Footage anyway.

## 4. Timing precision (what Sync can rely on)

**mpv** (`DOCS/man/input.rst`, `include/mpv/client.h`):
- `time-pos` is the "position in current file in seconds", a `double`. Since mpv 0.39 `playback-time` is just an alias of it.
- `estimated-frame-number` is "only an estimate". Don't use frame numbers as Sync keys; use seconds.
- `seek <t> absolute` defaults to **exact**. Force it with `absolute+exact`, and set `hr-seek=yes` so relative nudges are exact too.
- `frame-step` (forward) defaults to *play mode*: "Play the video forward by the desired amount of frames and then pause". `frame-step -1 seek` and `frame-back-step` do an exact seek. Caveats from the manual:
  - Frame stepping can be slow and "sometimes fails to behave as expected".
  - Use `--hr-seek-framedrop=no`.
  - "if the video is VFR, framestepping using seeks will probably not work correctly except for the `-1` case".
- Property observation is **coalesced**: "the change events are returned only once the event queue becomes empty … only one event per changed property". It is fine for a UI cursor. For Sync anchors, read `time-pos` once the seek has settled, i.e. after `MPV_EVENT_PLAYBACK_RESTART`.
- Real-world pitfall from Subtitle Edit ([#14245](https://github.com/SubtitleEdit/subtitleedit/issues/14245), fixed in [PR #14256](https://github.com/SubtitleEdit/subtitleedit/pull/14256)): "mpv's `frame-step` is a **real un-pause**: it sets `pause=no`, plays until the next video frame, then sets `pause=yes`". A UI that watches `pause` saw spurious play/pause edges and dropped frames from its cursor. The effect depended on the audio period (PipeWire quantum). Runwind's nudge logic must treat a step as one atomic operation and take the landed `time-pos` after it, not follow pause flicker.
- Recommended setup for Sync:
  - `hr-seek=yes`, `hr-seek-framedrop=no`.
  - Nudges = `seek ±Δ relative+exact` (sub-frame values are fine), or `frame-step` / `frame-back-step` for ±1 frame.
  - Anchor = `time-pos` read after playback-restart.
  - Optionally use `frame-step 1 seek` (exact seek mode) instead of play mode so that forward and backward steps behave the same.

**LibVLC 3:** ms resolution, no exact seek flag, forward-only `next_frame`. Exact back-step and `watch_time` exist only in LibVLC 4 (unreleased).

**Avalonia MediaPlayer:** a `TimeSpan` `Position` only. No events or frame-step are documented.

## 5. Risks

1. **Wayland GL video rendering on specific drivers.** Subtitle Edit #11657 (black video, AMD, Wayland, mpv-opengl) is open. Mitigation: ship the software-render fallback and a backend switch from day one, the way Subtitle Edit does. Log `GL_RENDERER`.
2. **Avalonia native Wayland backend is young.** The default today is XWayland, and that's fine: GL rendering works there too. The mpv-GL route doesn't block a later switch to `UseWaylandWithFallback()`. The `wid`/`VideoView` routes do block it.
3. **YouTube extraction churn** (JS runtime, PO tokens, SABR). It's outside our control. Mitigation: user-updatable yt-dlp, Deno present, clear error surfacing, and a local-download option.
4. **Stream URL expiry** (YouTube 6 h, IP-bound; Twitch token lifetime unverified). Mitigation: store page URLs and re-resolve per Replay.
5. **Network seek latency** for exact nudges on HLS/DASH. Mitigation: a larger back-buffer, and downloading Footage when precision matters.
6. **libmpv binary sourcing on Windows**, for later. Mitigation: pinned shinchiro/zhongfly LGPL build (see the matinee survey).
7. **Wrapper bus factor.** HanumanInstitute.LibMpv has one maintainer and pulls in ReactiveUI. Mitigation: keep it behind our own `IFootagePlayer`-style seam, or own the ~20 P/Invokes.

## 6. Suggested next step

A throwaway spike on Avalonia 12.2 with libmpv `OpenGlControlBase` (Hanuman `OpenGlView` or our own):
- Run it under default XWayland *and* under `UseWaylandWithFallback()`.
- Load one YouTube URL and one Twitch VOD URL through the ytdl hook.
- Measure exact-seek latency and `frame-step`/`frame-back-step` correctness against `time-pos`.
- Check hardware decoding (`hwdec-current`) and the `GL_RENDERER` in use.

## Sources not reachable from the research sandbox

- `usher.ttvnw.net`, `gql.twitch.tv`: HTTP 403 from the sandbox firewall, so Twitch resolution was not tested live.
- `gitlab.freedesktop.org`, `gstreamer.freedesktop.org`: 403. GStreamer was read through the GitHub mirror instead.
- `azuresearch-usnc.nuget.org` (NuGet search API): 403. Package data came from `api.nuget.org` and nuget.org pages.
- YouTube HLS manifest fetch failed TLS verification behind the proxy (the yt-dlp warning above). DASH URLs resolved fine.
