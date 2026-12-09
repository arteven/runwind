#!/bin/bash
# sheet.sh <segdir> <pts0> <vod_from> <vod_to> <step_s> <out.jpg> [cols] [scale_w] [crop]
# Contact sheet of frames every step_s seconds of VOD time, labelled with VOD time (= PTS - pts0).
set -e
segdir=$1; pts0=$2; from=$3; to=$4; step=$5; out=$6; cols=${7:-6}; w=${8:-480}; crop=${9:-}
tmp=$(mktemp -d)
ls "$segdir"/*.ts | sort -V | xargs cat > "$tmp/all.ts"
n=$(python3 -c "import math;print(int(math.floor(($to-$from)/$step))+1)")
rows=$(( (n + cols - 1) / cols ))
cf=""; [ -n "$crop" ] && cf="crop=$crop,"
# select the first frame at/after each grid point
ffmpeg -y -v error -copyts -i "$tmp/all.ts" -an -vf "\
select='gte(t-$pts0\,$from)*lte(t-$pts0\,$to+0.02)*(isnan(prev_selected_t)+gte(t-prev_selected_t\,$step-0.01))',\
${cf}scale=$w:-2,pad=iw:ih+26:0:26,drawtext=text='%{pts\:hms\:-$pts0}':x=4:y=3:fontsize=20:fontcolor=yellow:box=1:boxcolor=black@0.7,\
tile=${cols}x${rows}" -frames:v 1 -q:v 4 "$out"
rm -rf "$tmp"
