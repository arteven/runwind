#!/usr/bin/env python3
"""Summarise results.jsonl written by smoke.py into Markdown tables."""
import json, statistics, sys
from collections import defaultdict, OrderedDict

recs = [json.loads(l) for l in open(sys.argv[1]) if l.strip()]
runs = OrderedDict()
for r in recs:
    runs.setdefault(r["run"], []).append(r)


def ms(x):
    return "-" if x is None else f"{x * 1000:.0f}"


def med_max(vals):
    vals = [v for v in vals if v is not None]
    if not vals:
        return "-"
    return f"{statistics.median(vals) * 1000:.0f} / {max(vals) * 1000:.0f}"


def err_range(vals):
    vals = [v for v in vals if v is not None]
    if not vals:
        return "-"
    return f"{min(vals):+.1f}..{max(vals):+.1f}"


print("## Open\n")
print("| run | file-loaded ms | first playback-restart ms | format | WxH | fps | codec | time-pos@open |")
print("|---|---|---|---|---|---|---|---|")
for name, rs in runs.items():
    for r in rs:
        if r["kind"] == "open":
            print(f"| {name} | {r['file_loaded_s']*1000:.0f} | {r['first_restart_s']*1000:.0f} | {r.get('file-format')} "
                  f"| {r.get('width')}x{r.get('height')} | {r.get('container-fps')} | {(r.get('video-codec') or '')[:12]} | {r.get('time-pos')} |")

print("\n## Absolute exact seeks (target in VOD time + base)\n")
print("| run | target s | latency ms | landed | error ms |")
print("|---|---|---|---|---|")
for name, rs in runs.items():
    for r in rs:
        if r["kind"] == "abs_seek":
            print(f"| {name} | {r['target']:.3f} | {ms(r['latency_s'])} | {r['landed']} | {r['err_ms']} |")

print("\n## Nudges (relative+exact, paused) - latency median / max ms; landed error range ms\n")
deltas = [0.1, -0.1, 1, -1, 5, -5, 30, -30]
print("| run | " + " | ".join(f"{d:+g}s" for d in deltas) + " | err ms |")
print("|---|" + "---|" * (len(deltas) + 1))
for name, rs in runs.items():
    n = [r for r in rs if r["kind"] == "nudge"]
    if not n:
        continue
    cells = [med_max([r["latency_s"] for r in n if r["delta"] == d]) for d in deltas]
    print(f"| {name} | " + " | ".join(cells) + f" | {err_range([r['err_ms'] for r in n])} |")

print("\n## Frame steps - latency median / max ms; delta in frames; pause flicker count\n")
print("| run | mode | latency | frames (min..max) | steps w/ pause flicker | paused after all |")
print("|---|---|---|---|---|---|")
for name, rs in runs.items():
    by = defaultdict(list)
    for r in rs:
        if r["kind"] == "step":
            by[r["step_mode"]].append(r)
    for mode, s in by.items():
        fr = [r["frames"] for r in s if r["frames"] is not None]
        flick = sum(1 for r in s if r["pause_changes"])
        print(f"| {name} | {mode} | {med_max([r['latency_s'] for r in s])} | "
              f"{min(fr):+.2f}..{max(fr):+.2f} | {flick}/{len(s)} | {all(r['paused_after'] for r in s)} |")
