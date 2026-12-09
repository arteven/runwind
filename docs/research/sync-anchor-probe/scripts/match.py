#!/usr/bin/env python3
"""match.py <casts.ndjson> <t0_log_ms> <t0_guess_vod> <thresh> < frames.txt
Match action-bar diff spikes (frames.py output) to the nearest own cast start in the Log.
Cast start = begincast, or cast with no begincast at the same ms (instant)."""
import json, sys

casts, t0, guess, thr = sys.argv[1], int(sys.argv[2]), float(sys.argv[3]), float(sys.argv[4])
starts, seen = [], set()
evs = [json.loads(l) for l in open(casts)]
bc = {(e["timestamp"], e["abilityGameID"]) for e in evs if e["type"] == "begincast"}
prev_bc_end = {}
for e in evs:
    if e["type"] == "begincast":
        starts.append((e["timestamp"] - t0) / 1000)
    elif e["type"] == "cast" and (e["timestamp"], e["abilityGameID"]) not in bc:
        starts.append((e["timestamp"] - t0) / 1000)
starts = sorted(set(starts))
for line in sys.stdin:
    t, mean, diff = (float(x) for x in line.split())
    if diff < thr:
        continue
    rel = t - guess
    best = min(starts, key=lambda s: abs(s - rel))
    print(f"spike {t:10.3f} diff {diff:5.1f}  log {best:9.3f}  T0 {t - best:10.3f}  resid {rel - best:+.3f}")
