#!/usr/bin/env python3
"""frames.py <segdir> <pts0> <from> <to> <crop w:h:x:y> [--rgb]
Per frame in VOD window: VOD time (pts - pts0), mean luma of crop, mean abs diff vs previous frame.
Frames are decoded from the concatenated TS segments with -copyts, so times are VOD-absolute."""
import glob, os, re, subprocess, sys, tempfile

segdir, pts0, t0, t1, crop = sys.argv[1], float(sys.argv[2]), float(sys.argv[3]), float(sys.argv[4]), sys.argv[5]
w, h = (int(v) for v in crop.split(":")[:2])
segs = sorted(glob.glob(os.path.join(segdir, "*.ts")), key=lambda p: int(re.sub(r"\D", "", os.path.basename(p))))
tmp = tempfile.NamedTemporaryFile(suffix=".ts", delete=False)
for s in segs:
    tmp.write(open(s, "rb").read())
tmp.close()
vf = f"select='gte(t-{pts0}\\,{t0})*lte(t-{pts0}\\,{t1})',crop={crop},format=gray,showinfo"
p = subprocess.run(["ffmpeg", "-v", "info", "-copyts", "-i", tmp.name, "-an", "-vf", vf, "-fps_mode", "passthrough",
                    "-f", "rawvideo", "-"], capture_output=True)
os.unlink(tmp.name)
times = [float(m) for m in re.findall(r"pts_time:([0-9.]+)", p.stderr.decode())]
raw = p.stdout
n = len(raw) // (w * h)
prev = None
for i in range(n):
    fr = raw[i * w * h:(i + 1) * w * h]
    mean = sum(fr) / len(fr)
    diff = sum(abs(a - b) for a, b in zip(fr, prev)) / len(fr) if prev else 0.0
    prev = fr
    t = times[i] - pts0 if i < len(times) else float("nan")
    print(f"{t:10.3f} {mean:7.1f} {diff:6.1f}")
