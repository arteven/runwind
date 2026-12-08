#!/bin/bash
# usage: wcl.sh <query-file> [variables-json]  -> prints response JSON; retries 502
q=$(cat "$1"); v=${2:-'{}'}
body=$(jq -n --arg q "$q" --argjson v "$v" '{query:$q, variables:$v}')
for i in 1 2 3 4 5 6; do
  code=$(curl -sS -o /tmp/wclprobe/.resp -w '%{http_code}' -H "Authorization: $WCL_TOKEN" -H 'Content-Type: application/json' --data "$body" https://www.warcraftlogs.com/api/v2/client)
  if [ "$code" = 200 ]; then cat /tmp/wclprobe/.resp; exit 0; fi
  echo "HTTP $code (try $i)" >&2; head -c 300 /tmp/wclprobe/.resp >&2; echo >&2; sleep $((i*2))
done; exit 1
