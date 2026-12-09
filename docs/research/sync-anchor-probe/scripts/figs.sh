#!/bin/bash
# Render the small key-frame JPEGs committed with the write-up. Usage: figs.sh <outdir>
set -e
D=$1; mkdir -p "$D"; cd /tmp/sap; S=./scripts/sheet.sh
$S vod/segA 64.066 11792.683 11792.700 0.0166 $D/A-loading-start.jpg 2 320
$S vod/segA 64.066 11794.383 11794.400 0.0166 $D/A-loading-end.jpg 2 320
$S vod/segA 64.066 11794.533 11794.550 0.0166 $D/A-countdown-first-9.jpg 2 240 240:120:840:260
$S vod/segA 64.066 11795.500 11795.516 0.0166 $D/A-countdown-flip-9-8.jpg 2 240 240:120:840:260
$S vod/segA 64.066 11803.500 11803.533 0.0166 $D/A-countdown-zero.jpg 3 320 400:150:760:250
$S vod/segA 64.066 11804.083 11804.116 0.0166 $D/A-barrier-gone.jpg 3 320 900:500:500:200
$S vod/segA 64.066 11803.116 11803.133 0.0166 $D/A-tracker-0-01.jpg 2 280 280:24:1630:312
$S vod/segA 64.066 11834.833 11834.850 0.0166 $D/A-anchor-chainheal-castbar.jpg 2 330 220:40:850:688
$S vod/segA 64.066 11833.200 11833.216 0.0166 $D/A-anchor-bloodlust-buff.jpg 2 420 420:150:1260:0
$S vod/segAend 64.066 13480.000 13480.033 0.0166 $D/A-completion.jpg 3 280 280:110:1630:298
$S vod/segB 62.033 801.583 801.600 0.0166 $D/B-countdown-zero.jpg 2 320 400:120:760:220
$S vod/segB 62.033 792.466 792.483 0.0166 $D/B-loading-end.jpg 2 320
$S vod/segB 62.033 2438.966 2438.983 0.0166 $D/B-completion.jpg 2 400 300:110:1520:240
$S vod/segC 62.033 11933.933 11933.950 0.0166 $D/C-countdown-flip-6-5.jpg 2 240 160:80:880:233
