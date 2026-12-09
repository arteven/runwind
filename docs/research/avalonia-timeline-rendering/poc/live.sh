#!/usr/bin/env bash
# Throwaway: run the real window under Xvfb with EGL forced (as in #18) for N seconds and print per-second stats.
#   live.sh <label> [app args...]     e.g. live.sh layered --seconds 12 --video /tmp/clip.mp4
#   POC_X11_GL=sw live.sh ...         Avalonia software rendering instead of EGL
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
label=$1; shift
Xvfb :98 -screen 0 1280x720x24 >/dev/null 2>&1 & xpid=$!
sleep 1
DISPLAY=:98 POC_X11_GL=${POC_X11_GL:-egl} dotnet "$here/Timeline/bin/Release/net10.0/Timeline.dll" "$@" 2>&1 \
  | grep -E "fps|Mpv" | sed "s/^/[$label] /" || true
kill $xpid 2>/dev/null || true
