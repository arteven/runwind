#!/usr/bin/env bash
# Rerun the whole playback smoke test. Needs: mpv (0.40), yt-dlp (+deno for YouTube), ffmpeg.
# Media/results go to $WORK (default /tmp/smoke); nothing is written next to this script.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
WORK="${WORK:-/tmp/smoke}"
OUT="$WORK/results.jsonl"
MEDIA="$WORK/media"
mkdir -p "$WORK/logs" "$MEDIA"
: > "$OUT"
S() { python3 -I "$HERE/smoke.py" --out "$OUT" --logdir "$WORK/logs" "$@" || echo "run failed: $*" >&2; }

TW_A=https://www.twitch.tv/videos/2949567253   # key start ~11797 s (deep)
TW_B=https://www.twitch.tv/videos/2942510403   # key start ~794 s
YT=https://www.youtube.com/watch?v=UnuoDxBXbF8 # key timer ~20 s
YT_FMT='bv*[height<=1080][vcodec^=avc1]+ba[ext=m4a]'
DMX=--mpv-arg=--hr-seek-demuxer-offset=2.5      # fix for lavf-HLS seeks landing on next keyframe

# Pre-resolve URLs (the path the app would use if it runs yt-dlp itself).
TW_A_URL=$(yt-dlp -f 1080p60 -g "$TW_A")
TW_B_URL=$(yt-dlp -f 1080p60 -g "$TW_B")
mapfile -t YT_URLS < <(yt-dlp -f "$YT_FMT" -g "$YT")

# Local sections (keyframe-cut; key start = 60 s into the Twitch clip, ~20 s into the YT clip).
[ -f "$MEDIA/twitchB.mp4" ] || yt-dlp -f 1080p60 --download-sections "*734-914" -o "$MEDIA/twitchB.%(ext)s" "$TW_B"
[ -f "$MEDIA/yt.mp4" ] || yt-dlp -f "$YT_FMT" --download-sections "*0-180" -o "$MEDIA/yt.%(ext)s" "$YT"

S --name twB-hook        --mode hook   --url "$TW_B" --ytdl-format 1080p60 --offset 794
S --name twB-direct      --mode direct --url "$TW_B_URL" --offset 794
S --name twB-direct-dmx  --mode direct --url "$TW_B_URL" --offset 794 "$DMX"
S --name twA-hook        --mode hook   --url "$TW_A" --ytdl-format 1080p60 --offset 11797
S --name twA-direct-dmx  --mode direct --url "$TW_A_URL" --offset 11797 "$DMX"
S --name yt-hook-default --mode hook   --url "$YT" --offset 20 --open-only
S --name yt-hook         --mode hook   --url "$YT" --ytdl-format "$YT_FMT" --offset 20
S --name yt-direct       --mode direct --url "${YT_URLS[0]}" --audio-url "${YT_URLS[1]}" --offset 20
S --name twB-local       --mode direct --url "$MEDIA/twitchB.mp4" --offset 60
S --name yt-local        --mode direct --url "$MEDIA/yt.mp4" --offset 20

python3 -I "$HERE/report.py" "$OUT"
