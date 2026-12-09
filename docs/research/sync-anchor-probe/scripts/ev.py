#!/usr/bin/env python3
"""ev.py <master.json> <events.ndjson> <t0_ms> [filter-type,...] -- print events relative to t0 with names."""
import json, sys

master = json.load(open(sys.argv[1]))["data"]["reportData"]["report"]["masterData"]
ab = {a["gameID"]: a["name"] for a in master["abilities"]}
ac = {a["id"]: a["name"] for a in master["actors"]}
t0 = int(sys.argv[3])
types = set(sys.argv[4].split(",")) if len(sys.argv) > 4 and sys.argv[4] else None
srcs = set(int(x) for x in sys.argv[5].split(",")) if len(sys.argv) > 5 else None
for line in open(sys.argv[2]):
    e = json.loads(line)
    if types and e["type"] not in types:
        continue
    if srcs and e.get("sourceID") not in srcs and e.get("targetID") not in srcs:
        continue
    rel = e["timestamp"] - t0
    s = ac.get(e.get("sourceID"), e.get("sourceID"))
    t = ac.get(e.get("targetID"), e.get("targetID"))
    a = ab.get(e.get("abilityGameID"), e.get("abilityGameID"))
    extra = {k: v for k, v in e.items() if k in ("name", "encounterID", "amount", "stack", "zoneID", "zoneName", "kill", "fight", "hitPoints") }
    print(f"{rel:+9d} {e['timestamp']:>9} {e['type']:<18} {str(s):<18} -> {str(t):<18} {a} {extra if extra else ''}")
