#!/usr/bin/env python3
"""seg.py <m3u8> <base_url> <outdir> <t0> <t1> -- download the TS segments covering VOD time [t0, t1].
Prints idx, cumulative-EXTINF start, file."""
import os, subprocess, sys

m3u8, base, outdir, t0, t1 = sys.argv[1], sys.argv[2], sys.argv[3], float(sys.argv[4]), float(sys.argv[5])
os.makedirs(outdir, exist_ok=True)
segs, cum, dur = [], 0.0, None
for line in open(m3u8):
    line = line.strip()
    if line.startswith("#EXTINF:"):
        dur = float(line[8:].split(",")[0])
    elif line and not line.startswith("#"):
        segs.append((line, cum, dur))
        cum += dur
for name, start, d in segs:
    if start + d < t0 or start > t1:
        continue
    out = os.path.join(outdir, name)
    if not os.path.exists(out):
        subprocess.run(["curl", "-sS", "-o", out, base + name], check=True)
    print(f"{name}\t{start:.3f}\t{d:.3f}\t{out}")
