#!/usr/bin/env bash
# PROTOTYPE helper: screenshot one variant headlessly. Usage: ./shot.sh A [out.png] [WxH]
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
v="${1:-A}"; out="${2:-/tmp/lanes-$v.png}"; size="${3:-1600,900}"
chromium --headless=new --no-sandbox --disable-gpu --hide-scrollbars \
  --window-size="$size" --virtual-time-budget=4000 \
  --screenshot="$out" "file://$here/index.html#variant=$v" >/dev/null 2>&1
echo "$out"
