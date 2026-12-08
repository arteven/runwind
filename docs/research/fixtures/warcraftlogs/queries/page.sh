#!/bin/bash
# page.sh <name> <vars-json-without-st> <st> <et>  -> writes fx/full/<name>.ndjson, prints stats
name=$1; vars=$2; st=$3; et=$4; mkdir -p fx/full; out=fx/full/$name.ndjson; : > $out
pages=0; cost=0; bytes=0
while [ "$st" != "null" ]; do
  v=$(jq -c --argjson st "$st" --argjson et "$et" '. + {st:$st, et:$et}' <<<"$vars")
  ./wcl.sh q_events.graphql "$v" > .page || exit 1
  b=$(wc -c < .page); bytes=$((bytes+b)); pages=$((pages+1))
  c=$(jq '.data.rateLimitData.currentRequest.total' .page); cost=$(echo "$cost + $c" | bc)
  e=$(jq -c '.errors' .page); [ "$e" != null ] && echo "ERR $e" >&2
  jq -c '.data.reportData.report.events.data[]' .page >> $out
  st=$(jq '.data.reportData.report.events.nextPageTimestamp' .page)
done
echo "$name pages=$pages cost=$cost bytes=$bytes events=$(wc -l < $out) types=$(jq -s -c '[.[].type]|group_by(.)|map({(.[0]):length})|add' $out)"
