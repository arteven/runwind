# Spike: headless libmpv playback smoke test (feeds #7)

Date: 2026-12-08. Measured against real Footage to check the recommendations in
`docs/research/video-playback-avalonia.md` (sections 3-4, branch `research/video-playback-avalonia`).

## Setup

- Debian trixie sandbox, 16 cores, no GPU, no display. `mpv 0.40.0` (FFmpeg 7.1, Lua 5.2), `libmpv2 0.40.0`
  installed alongside (also linked to `liblua5.2`, so `ytdl_hook.lua` is available to libmpv too).
- `yt-dlp 2026.12.06` (`yt-dlp[default]` via `uv tool`), Deno for YouTube.
- `mpv --vo=null --ao=null --pause --keep-open --hr-seek=yes --hr-seek-framedrop=no`, driven over JSON IPC
  (same commands and properties as libmpv). Latency = command sent until `playback-restart`. Position =
  `time-pos` read right after `playback-restart`.
- The network here was fast for Twitch (CloudFront, about 29 MiB/s). Latencies on a home connection will be higher
  for anything outside the demuxer cache.
- `--vo=null` does not wait for vsync, so frame-step latencies are lower bounds. A real VO adds at least one
  display refresh.

## Footage

| Sample | Stream type | Video | Duration | Timebase in mpv |
|---|---|---|---|---|
| A Twitch Pookiexo `2949567253` | HLS (`index-dvr.m3u8`, 10 s TS segments, `PLAYLIST-TYPE:EVENT` + `ENDLIST`) | H.264 1080p 59.959 fps (Source), AAC | 13773 s | via ytdl hook: starts at **64.066 s**; direct m3u8: 0.03 s |
| B Twitch Xhanon `2942510403` | same | H.264 1080p 60 fps, AAC | 11520 s | via ytdl hook: starts at **62.033 s**; direct m3u8: 0.016 s |
| YouTube Shadarek `UnuoDxBXbF8` | separate video and audio progressive `https` (DASH-style itags). HLS itags also offered | yt-dlp default: AV1 1440p60 (itag 400) + Opus `251-20`. Tested: H.264 1080p60 (299) + AAC (140-x) | 1715 s | 0 |

The YouTube video has 21 audio-language variants (`140-0..140-20`, `251-0..251-20`, plus `-drc`).
The original track is tagged `xtags=acont=original:lang=en-US`. Footage selection must choose the audio language
explicitly.

## Results

### Open (time to `file-loaded` / first `playback-restart`)

| Run | file-loaded | first playback-restart |
|---|---|---|
| B Twitch, ytdl hook | 1662 ms | 1748 ms |
| B Twitch, pre-resolved m3u8 | 212-228 ms | 262-274 ms |
| A Twitch, ytdl hook | 3069 ms | 3157 ms |
| A Twitch, pre-resolved m3u8 | 858 ms | 923 ms |
| YouTube, ytdl hook (default format and 1080p H.264) | **failed**: HTTP 403 on the audio URL, 3/3 attempts | - |
| YouTube, pre-resolved video + `audio-files` | 367-853 ms | 420-922 ms (it worked twice, then 403 about 15 min later) |
| B local mp4 / YT local mp4 | 14 ms | 54-66 ms |

The `yt-dlp -J` resolve itself took about 1.5 s for Twitch and about 3.9 s for YouTube. That cost is part of the
hook latency and has to be paid once by the app if it pre-resolves.

### Absolute exact seek to key start (paused)

| Run | Target | Latency (1st / repeat) | Landed error |
|---|---|---|---|
| B Twitch remote, defaults | 794 s | 127 / 155 ms | **+499 ms** (next keyframe) |
| B Twitch remote, ytdl hook | 794 s (+62.033 base) | 156 / 114 ms | **+483 ms** |
| B Twitch remote, `hr-seek-demuxer-offset=2.5` | 794 s | 564 / 123 ms | -1 ms |
| A Twitch remote **deep (3h16m)**, ytdl hook | 11797 s (+64.066) | 783 / 45 ms | 0 ms (target happened to be on a keyframe) |
| A Twitch remote deep, direct + offset 2.5 | 11797 s | 297 / 142 ms | -1.7 ms |
| YouTube remote, pre-resolved | 20 s | 781 / 617 ms | 0 |
| YouTube remote, pre-resolved + offset 2.5 | 20 s | 5580 / 179 ms | 0 |
| B local | 60 s | 59 / 56 ms | -1 ms |
| YT local | 20 s | 38 / 42 ms | 0 |

Probe on B remote (defaults vs `--hr-seek-demuxer-offset`). Each row is an exact seek target outside the cache:

| Target | Default lands at | offset 2.5 | offset 10 |
|---|---|---|---|
| 794 | 794.499 | 793.999 | 793.999 |
| 3000.5 | **3001.832** (+1.33 s) | 3000.499 | 3000.499 |
| 794.4 | 794.499 | 794.399 | 794.399 |

The same error showed with `--aid=no`, so audio is not the cause. libavformat's HLS demuxer discards packets up to
the first keyframe at or after the requested time, which defeats mpv's hr-seek. Seeks that hit the demuxer cache
are exact. Latency is about 0.1-0.8 s with offset 2.5 and about 0.4-0.8 s with offset 10.

### Nudges: relative+exact from paused (median / max over 3 runs; ms)

| Run | ±0.1 s | ±1 s | ±5 s | ±30 s | Landed error vs `before + delta` |
|---|---|---|---|---|---|
| B Twitch remote, defaults | 20-26 / 27 | 20-47 / 49 | 21-51 / 57 | 20 / 150 | 0 ms |
| B Twitch remote, offset 2.5 | 118-122 / 134 | 111-123 / 138 | 96-99 / 106 | 110-118 / 126 | 0 ms |
| A Twitch remote (3h16m), hook | 45-47 / 64 | 21-42 / 47 | 28-49 / 52 | 41-48 / **1449** | 0 ms |
| A Twitch remote, offset 2.5 | 141-151 / 172 | 115-162 / 192 | 111-149 / 165 | 116-121 / 129 | 0 ms |
| YouTube remote, pre-resolved | 622-762 / 763 | 624-1366 / 1369 | 34-369 / **3404** | 37-814 / 1311 | 0 ms |
| YouTube remote, offset 2.5 | 173-176 / 179 | 175-205 / 206 | 173-175 / 195 | 180-194 / **5407** | 0 ms |
| B local | 65-68 / 76 | 42-70 / 73 | 34-60 / 61 | 57-61 / 62 | 0 ms |
| YT local | 42 / 44 | 34-68 / 71 | 22-33 / 35 | 34-44 / 49 | 0 ms |

Nudges near the anchor mostly hit mpv's demuxer cache (default 150 MiB forward / 50 MiB back, which is several
minutes at Twitch's 5.7-7.9 Mb/s). That is why Twitch remote can be as fast as local. Outliers (1.4-5.4 s) are
cache misses that go to the network. YouTube progressive HTTP shows them more often.

### Frame stepping (6 forward default, 6 forward `frame-step 1 seek`, 6 `frame-back-step`)

| Run | `frame-step` (default/play) | `frame-step 1 seek` | `frame-back-step` |
|---|---|---|---|
| Twitch remote / hook | 2-8 / 19 ms, +1 frame | 62-106 / 160 ms, +1 frame | 94-104 / 110 ms, -1 frame |
| Twitch remote, offset 2.5 | 8 / 17 ms | 141-151 / 159 ms | 152-158 / 171 ms |
| YouTube remote | 8-10 / 17 ms | 96-101 / 113 ms | 110 / 140 ms |
| Local (both) | 8-10 / 17 ms | 100-108 / 151 ms | 104-109 / 113 ms |

- Every step moved exactly one frame. Twitch deltas show as 16/17 ms because TS timestamps are rounded to ms. YouTube
  shows exactly 16.667 ms. Six steps forward then six back returned to the same `time-pos` every time.
- Default `frame-step` briefly unpauses. `pause` flickered `false -> true` within about 17 ms on 3 of 6 steps (the
  first steps after a seek did not flicker). The `seek` mode and `frame-back-step` never touched `pause`.
- `frame-step <n> seek` is supported in 0.40 and behaves like `frame-back-step`. It is an exact seek, so it fires
  `playback-restart`.

### URL lifetime

| Source | Playback URL | Lifetime |
|---|---|---|
| Twitch (A, B) | `https://<id>.cloudfront.net/<hash>_<channel>_<ids>/chunked/index-dvr.m3u8` (what `yt-dlp -g` returns) | **No token or expiry.** Segments fetch with plain GET (HTTP 206). The usher master playlist token has `expires` = **72000 s (20 h)** after resolve, but nothing after resolve depends on it. |
| YouTube | `*.googlevideo.com/videoplayback?expire=...&ip=...` | `expire` = **21600 s (6 h)** after resolve, bound to the resolving IP (`ip=`). In practice the URLs failed much sooner (see below). |

### Local download (`yt-dlp --download-sections`)

- Twitch B, 3 min at 1080p60 (`*734-914`): 118 MiB in **4 s**. The cut is keyframe-aligned, so the file starts at
  0.122 s and key start sits about 60 s in.
- YouTube, first 3 min at 1080p H.264 + AAC: 103 MiB in **93 s** (about 2x realtime). ffmpeg pulls the section at
  the throttled rate.

## Findings vs prior research

1. **Contradiction: on Twitch HLS, `hr-seek=yes` + exact seek is not frame-exact for seeks outside the cache.** It
   lands on the next keyframe, +0.48 to +1.33 s late. It is not slow (0.1-0.8 s, even 3h16m deep). The fix is
   `hr-seek-demuxer-offset` ≥ the GOP length (Twitch GOP is 2 s; 2.5 worked). That gives ≤1.7 ms error at about
   +80-100 ms per seek, nudge and back-step. Without it, an anchor set by absolute seek would be off by up to a GOP.
2. **New: `time-pos` depends on how the URL is opened.** Through the ytdl hook (EDL wrapper), Twitch `time-pos`
   starts at the first segment PTS (+62.0 s on B, +64.1 s on A), not 0. Loading the resolved m3u8 directly gives
   VOD time. Sync anchors must be stored in one timebase. Recommendation: pre-resolve with yt-dlp and load the
   playlist URL directly. Otherwise subtract the start PTS.
3. **Partially confirms the "remote may be slow / download for precision" warning, but for YouTube, not Twitch.**
   Twitch remote nudges were as fast as local (cache hits). YouTube remote nudges were 0.2-1.4 s median with
   3.4-5.6 s outliers. Local files gave 20-70 ms with exact landing everywhere.
4. **YouTube is the fragile part.** The mpv ytdl hook failed 3/3 times with HTTP 403 on the audio stream. Pre-resolved
   URLs played in two runs, then returned 403 to mpv, curl and ffprobe about 15 min later, even with yt-dlp's
   User-Agent. `yt-dlp` itself could still download (by then it was using the `tv`/`visionos` clients, `c=TVHTML5`).
   So "pre-resolve once and hand URLs to libmpv" is not reliable for YouTube. Plan for re-resolve on 403, or for
   playing a local download produced by yt-dlp.
5. Confirmed: `frame-step` / `frame-back-step` are exact and consistent, and reading `time-pos` after
   `playback-restart` is reliable. For a Nudge UI prefer `frame-step 1 seek` / `frame-back-step`. They don't flicker
   `pause` and they signal completion with `playback-restart`.

## Not measured / caveats

- YouTube via the mpv ytdl hook: open and seek numbers are missing (403). No numbers for YouTube HLS itags
  (`312`/`617`) either.
- Twitch B local was tested on a 3-min section only. A full-VOD local file was not tested.
- No real VO/GPU, so frame-step timing with display sync and hwdec behaviour were not measured.
- Single run per configuration over one network. Medians come from 3 repeats per nudge sign.
- The Twitch "key start" offsets are Raider.IO guesses. Nobody checked the frames against the in-game timer.

## How to rerun

```bash
sudo apt-get install -y mpv libmpv2 ffmpeg
uv tool install 'yt-dlp[default]'      # plus deno on PATH for YouTube
WORK=/tmp/smoke bash docs/spikes/playback-smoke-test/run.sh     # all runs + Markdown tables
python3 -I docs/spikes/playback-smoke-test/expiry.py <footage urls...>
```

`smoke.py` takes one source per run (`--mode hook|direct`, `--offset`, `--audio-url`, `--mpv-arg=...`) and appends
JSON lines. `report.py` turns them into the tables above. Media and logs go to `$WORK`, never into the repo.
