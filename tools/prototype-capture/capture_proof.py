#!/usr/bin/env python3
"""PROTOTYPE, throwaway (#141): try gpu-screen-recorder on the real desktop. Not production code.

  python3 capture_proof.py env                      what this machine can encode, versions, audio sources
  python3 capture_proof.py record [options]         run GSR in replay mode and drive it (see --help)
  python3 capture_proof.py inspect FILE [options]   size, codec, frame gaps, keyframes, start time, frames
  python3 capture_proof.py fps FILE...              compare MangoHud logs (average, 1% low, worst frame)

Reports and extracted frames go to <repo>/artifacts/capture-proof (git-ignored). Video goes to
~/runwind-capture-proof (outside the repo). Nothing here prints player names.
"""

import argparse
import csv
import datetime as dt
import json
import os
import pathlib
import re
import select
import shutil
import signal
import socket
import statistics
import subprocess
import sys
import threading
import time

REPO = pathlib.Path(__file__).resolve().parents[2]
REPORTS = REPO / "artifacts" / "capture-proof"
VIDEOS = pathlib.Path.home() / "runwind-capture-proof"
STAMP = dt.datetime.now().strftime("%m%d_%H%M%S")


# ---------------------------------------------------------------- small helpers

def run(cmd, timeout=60):
    try:
        p = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout)
        return (p.stdout + p.stderr).strip()
    except FileNotFoundError:
        return f"(not installed: {cmd[0]})"
    except subprocess.TimeoutExpired:
        return f"(timed out: {' '.join(cmd)})"


class Report:
    """Print and keep every line, with the wall clock and a monotonic microsecond count."""

    def __init__(self, name):
        REPORTS.mkdir(parents=True, exist_ok=True)
        self.path = REPORTS / f"{name}-{STAMP}.log"
        self.file = open(self.path, "a", encoding="utf-8")
        self.lock = threading.Lock()

    def say(self, text, stamp=True):
        with self.lock:
            row = f"{dt.datetime.now().strftime('%H:%M:%S.%f')[:-3]} m{time.monotonic_ns() // 1000} | {text}" if stamp else text
            print(row, flush=True)
            print(row, file=self.file, flush=True)


def log_stamp(line):
    """A combat log line's own stamp as a naive local datetime (the computer's clock), or None."""
    try:
        date, clock = line.split("  ", 1)[0].split(" ")
        return dt.datetime.strptime(f"{date} {clock[:12]}", "%m/%d/%Y %H:%M:%S.%f")
    except ValueError:
        return None


def log_event(line):
    return line.partition("  ")[2].partition(",")[0]


def find_logs(given):
    if given:
        return pathlib.Path(given).expanduser()
    found = list(pathlib.Path.home().glob("Games/**/_retail_/Logs"))
    if len(found) != 1:
        sys.exit(f"Found {len(found)} Logs folders under ~/Games; pass --logs PATH.")
    return found[0]


# ---------------------------------------------------------------- env

def cmd_env(args):
    r = Report("env")
    gsr = args.gsr
    r.say("== versions", stamp=False)
    for label, cmd in [
        ("gpu-screen-recorder", [gsr, "--version"]),
        ("ffmpeg", ["ffmpeg", "-version"]),
        ("mpv", ["mpv", "--version"]),
        ("kwin", ["kwin_wayland", "--version"]),
    ]:
        out = run(cmd)
        r.say(f"{label}: {out.splitlines()[0] if out else ''}", stamp=False)
    r.say("packages:\n" + run(["pacman", "-Q", "gpu-screen-recorder", "ffmpeg", "mesa", "libva-mesa-driver", "obs-studio", "gstreamer", "xdg-desktop-portal-kde", "pipewire"]), stamp=False)
    r.say(f"session: XDG_SESSION_TYPE={os.environ.get('XDG_SESSION_TYPE')} desktop={os.environ.get('XDG_CURRENT_DESKTOP')}", stamp=False)
    r.say("gsr-cli on PATH: " + str(shutil.which("gsr-cli")), stamp=False)

    r.say("\n== what this gpu-screen-recorder supports (look for ipc, first-frame, portal)", stamp=False)
    helptext = run([gsr, "--help"])
    for needle in ("-ipc", "-write-first-frame-ts", "-restore-portal-session", "-portal-session-token-filepath", "-ro ", "-r ", "portal"):
        r.say(f"  {needle!r}: {'yes' if needle in helptext else 'MISSING'}", stamp=False)

    r.say("\n== --info (codecs, capture options)", stamp=False)
    r.say(run([gsr, "--info"], timeout=120), stamp=False)
    r.say("\n== --list-capture-options", stamp=False)
    r.say(run([gsr, "--list-capture-options"]), stamp=False)
    r.say("\n== VA-API encoders (vainfo; look for VAEntrypointEncSlice)", stamp=False)
    va = run(["vainfo"])
    r.say("\n".join(l for l in va.splitlines() if "Enc" in l or "Driver" in l or "vainfo:" in l) or va, stamp=False)
    r.say("\n== audio: default output and applications GSR can capture (start WoW first)", stamp=False)
    r.say(run(["pactl", "get-default-sink"]), stamp=False)
    r.say(run([gsr, "--list-application-audio"]), stamp=False)
    r.say(run([gsr, "--list-audio-devices"]), stamp=False)
    r.say(f"\nsaved to {r.path}", stamp=False)


# ---------------------------------------------------------------- record

class Ipc:
    """gpu-screen-recorder's unix socket: one JSON object per line, each replied to."""

    def __init__(self, path):
        self.path = path
        self.next_id = 1
        self.lock = threading.Lock()

    def call(self, name, data=None, timeout=60):
        with self.lock:
            request_id = self.next_id
            self.next_id += 1
        request = {"id": request_id, "name": name}
        if data is not None:
            request["data"] = data
        started = time.monotonic()
        wall = dt.datetime.now()
        with socket.socket(socket.AF_UNIX) as s:
            s.settimeout(timeout)
            s.connect(self.path)
            s.sendall((json.dumps(request) + "\n").encode())
            buf = b""
            while not buf.endswith(b"\n"):
                chunk = s.recv(4096)
                if not chunk:
                    break
                buf += chunk
        reply = json.loads(buf.decode() or "{}")
        return reply, time.monotonic() - started, wall


def find_ts(video):
    """The first-frame timestamp file GSR writes next to a recording."""
    video = pathlib.Path(video)
    for candidate in (pathlib.Path(str(video) + ".ts"), video.with_suffix(".ts")):
        if candidate.exists():
            return candidate
    return None


def read_ts(path):
    """-> (monotonic_us, realtime_us) from the second line of the .ts file."""
    rows = path.read_text().split("\n")
    a, b = rows[1].split()
    return int(a), int(b)


def wall_of(realtime_us):
    return dt.datetime.fromtimestamp(realtime_us / 1e6)


def sampler(pid, report, stop):
    """Every 5 s: GSR's CPU share and memory, and the GPU's busy percent if the driver shows it."""
    tick = os.sysconf("SC_CLK_TCK")
    gpu_files = list(pathlib.Path("/sys/class/drm").glob("card*/device/gpu_busy_percent"))
    out = open(REPORTS / f"load-{STAMP}.csv", "w", newline="")
    w = csv.writer(out)
    w.writerow(["wall", "gsr_cpu_percent_of_one_core", "gsr_rss_mb"] + [f.parent.parent.name + "_gpu_busy" for f in gpu_files])
    last = None
    while not stop.is_set():
        try:
            fields = pathlib.Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()
            cpu = (int(fields[11]) + int(fields[12])) / tick
            rss = int(re.search(r"VmRSS:\s+(\d+)", pathlib.Path(f"/proc/{pid}/status").read_text()).group(1)) / 1024
        except (FileNotFoundError, ProcessLookupError):
            return
        now = time.monotonic()
        if last:
            pct = (cpu - last[1]) / (now - last[0]) * 100
            gpu = [f.read_text().strip() for f in gpu_files]
            w.writerow([dt.datetime.now().strftime("%H:%M:%S"), f"{pct:.0f}", f"{rss:.0f}"] + gpu)
            out.flush()
        last = (now, cpu)
        stop.wait(5)


def cmd_record(args):
    r = Report("record")
    VIDEOS.mkdir(parents=True, exist_ok=True)
    replays = VIDEOS / f"{STAMP}-replays"
    recordings = VIDEOS / f"{STAMP}-recordings"
    replays.mkdir()
    recordings.mkdir()
    sock_path = pathlib.Path(os.environ.get("XDG_RUNTIME_DIR", "/tmp")) / f"runwind-proof-{STAMP}.sock"
    token = pathlib.Path(args.token_file).expanduser()
    token.parent.mkdir(parents=True, exist_ok=True)

    cmd = [args.gsr, "-w", args.target, "-f", str(args.fps), "-k", args.codec, "-c", args.container,
           "-q", args.quality, "-a", args.audio, "-r", str(args.replay), "-o", str(replays), "-ro", str(recordings),
           "-ipc", str(sock_path), "-write-first-frame-ts", "yes"]
    if args.target == "portal":
        cmd += ["-restore-portal-session", "yes", "-portal-session-token-filepath", str(token)]
    cmd += args.extra.split() if args.extra else []
    r.say("engine command: " + " ".join(cmd))
    r.say(f"report: {r.path}")
    r.say("If KDE shows a window picker now, choose the WoW window and keep 'allow without asking' ticked.")

    gsr_log = open(REPORTS / f"gsr-output-{STAMP}.log", "w")
    started_wall = dt.datetime.now()
    proc = subprocess.Popen(cmd, stdout=gsr_log, stderr=subprocess.STDOUT)
    ipc = Ipc(str(sock_path))
    stop = threading.Event()

    # Wait for the socket, then for the first reply.
    for _ in range(600):
        if proc.poll() is not None:
            r.say(f"gpu-screen-recorder exited with {proc.returncode}; see {gsr_log.name}")
            return
        if sock_path.exists():
            break
        time.sleep(0.1)
    r.say(f"socket up {(dt.datetime.now() - started_wall).total_seconds():.1f}s after launch (this does NOT mean capture works yet)")
    threading.Thread(target=sampler, args=(proc.pid, r, stop), daemon=True).start()

    # The socket opens before the screen-share handshake finishes, so wait for GSR's first frame-rate line.
    gsr_log_path = REPORTS / f"gsr-output-{STAMP}.log"
    capture = {"running": False}

    def watch_capture():
        began = time.monotonic()
        warned = False
        while not stop.is_set() and proc.poll() is None:
            if "update fps" in gsr_log_path.read_text(errors="replace"):
                capture["running"] = True
                r.say(f"CAPTURE RUNNING ({time.monotonic() - began:.1f}s after the socket came up). Safe to play.")
                return
            if not warned and time.monotonic() - began > 10:
                warned = True
                r.say("!!!! CAPTURE NOT RUNNING after 10 s. Nothing is being recorded. Look for a KDE screen-share dialog "
                      "(pick the WoW window), and make sure WoW is already open. This line repeats every 30 s.")
            elif warned and int(time.monotonic() - began) % 30 == 0:
                r.say("!!!! CAPTURE STILL NOT RUNNING. Nothing is being recorded.")
                time.sleep(1)
            time.sleep(0.5)

    threading.Thread(target=watch_capture, daemon=True).start()

    active = {"recording": False, "key_start": None}

    def request(name, data=None, label=None):
        try:
            sent = dt.datetime.now()
            reply, rtt, _ = ipc.call(name, data, timeout=15)
            r.say(f"IPC {label or name}: sent {sent:%H:%M:%S.%f} reply after {rtt * 1000:.0f} ms -> {json.dumps(reply)}")
            path = reply.get("data") if reply.get("result") == "ok" and isinstance(reply.get("data"), str) else None
            if path:
                ts = find_ts(path)
                r.say(f"  file {path}" + (f" first frame at {wall_of(read_ts(ts)[1]):%H:%M:%S.%f}" if ts else " (no .ts file next to it)"))
            return reply
        except (OSError, ValueError) as e:
            r.say(f"!!!! IPC {name} failed: {e}" + ("" if capture["running"] else " (capture has not started, so GSR cannot answer)"))
            if name == "start-replay-recording":
                active["recording"] = False  # let --auto or `s` try again

    def start_recording(why):
        if not active["recording"]:
            active["recording"] = True
            request("start-replay-recording", label=f"start-replay-recording ({why})")

    def stop_recording(why):
        if active["recording"]:
            active["recording"] = False
            threading.Thread(target=request, args=("stop-replay-recording",), kwargs={"label": f"stop-replay-recording ({why})"}).start()

    def watch_log():
        try:
            watch_log_inner()
        except SystemExit as e:  # sys.exit inside a thread is otherwise silent
            r.say(f"LOG WATCHER NOT RUNNING: {e}")

    def watch_log_inner():
        logs = find_logs(args.logs)
        offsets = {p: p.stat().st_size for p in logs.glob("WoWCombatLog*.txt")}
        r.say(f"watching {logs}; --auto is {'ON: START line starts the recording' if args.auto else 'off'}")
        while not stop.is_set():
            time.sleep(0.1)
            for path in logs.glob("WoWCombatLog*.txt"):
                size = path.stat().st_size
                offsets.setdefault(path, 0)
                if size <= offsets[path]:
                    continue
                with open(path, "rb") as f:
                    f.seek(offsets[path])
                    data = f.read(size - offsets[path])
                end = data.rfind(b"\n") + 1
                if not end:
                    continue
                offsets[path] += end
                seen = dt.datetime.now()
                for line in data[:end].decode("utf-8", "replace").splitlines():
                    event = log_event(line)
                    stamp = log_stamp(line)
                    if event == "CHALLENGE_MODE_START":
                        late = (seen - stamp).total_seconds() if stamp else float("nan")
                        active["key_start"] = seen
                        r.say(f"LOG START line stamped {stamp:%H:%M:%S.%f}, seen {late:.2f}s later")
                        if args.auto:
                            start_recording("log START")
                    elif event == "CHALLENGE_MODE_END" and line.split(",")[3] != "0":
                        r.say(f"LOG END line ({line.split(',')[2]=='1' and 'completed' or 'not completed'}) stamped {stamp:%H:%M:%S.%f}")
                        if args.auto:
                            stop_recording("log END")
                    elif event == "ZONE_CHANGE" and active["key_start"] and (seen - active["key_start"]).total_seconds() > 20:
                        r.say(f"LOG ZONE_CHANGE after a key start, stamped {stamp:%H:%M:%S.%f} (abandon or leaving)")
                        active["key_start"] = None
                        if args.auto:
                            stop_recording("zone change")

    threading.Thread(target=watch_log, daemon=True).start()

    r.say("""
commands (type, then Enter):
  s            start-replay-recording            x            stop-replay-recording
  v [secs]     save-replay (whole buffer, or secs)   b [secs]  save-replay secs AND start-replay-recording back to back (the seam)
  n text       stamp a note ("countdown visible", "alt-tabbed", ...)
  k            kill -9 the recorder (crash test)    q         stop cleanly and quit
""")
    try:
        while proc.poll() is None:
            if not select.select([sys.stdin], [], [], 0.3)[0]:
                continue
            line = sys.stdin.readline()
            if not line:
                break
            word, _, rest = line.strip().partition(" ")
            word = word.lower()
            if word == "s":
                start_recording("manual")
            elif word == "x":
                stop_recording("manual")
            elif word == "v":
                threading.Thread(target=request, args=("save-replay", {"seconds": float(rest)} if rest else None)).start()
            elif word == "b":
                secs = int(float(rest)) if rest else 10
                threading.Thread(target=request, args=("save-replay", {"seconds": secs}), kwargs={"label": "save-replay (seam)"}).start()
                start_recording("seam")
            elif word == "n":
                r.say(f"NOTE {rest}")
            elif word == "k":
                r.say("kill -9 gpu-screen-recorder")
                proc.kill()
            elif word == "q":
                break
            elif word:
                r.say(f"unknown command {word!r}")
    except KeyboardInterrupt:
        pass
    finally:
        stop.set()
        if proc.poll() is None:
            if active["recording"]:
                request("stop-replay-recording", label="stop-replay-recording (quit)")
            proc.send_signal(signal.SIGINT)
            try:
                proc.wait(15)
            except subprocess.TimeoutExpired:
                proc.kill()
        r.say(f"exited with {proc.returncode}. Video is in {VIDEOS}. Now: capture_proof.py inspect <file>")


# ---------------------------------------------------------------- inspect

def ffprobe(path, *extra):
    # stdout only: a damaged file makes ffprobe warn on stderr, which is not JSON
    p = subprocess.run(["ffprobe", "-v", "quiet", "-of", "json", *extra, str(path)], capture_output=True, text=True, timeout=300)
    return json.loads(p.stdout or "{}")


def cmd_inspect(args):
    r = Report("inspect")
    path = pathlib.Path(args.file).expanduser()
    info = ffprobe(path, "-show_format", "-show_streams")
    if not info:
        r.say(f"ffprobe could not read {path} (a damaged or unfinished file looks like this)")
        return
    fmt = info["format"]
    size_mb = int(fmt.get("size", 0)) / 1e6
    secs = float(fmt.get("duration", 0) or 0)
    r.say(f"{path.name}: {fmt.get('format_name')} duration {secs:.1f}s size {size_mb:.1f} MB"
          + (f" => {size_mb / secs * 1800 / 1000:.2f} GB per 30 min" if secs else ""), stamp=False)
    for s in info["streams"]:
        if s["codec_type"] == "video":
            r.say(f"video {s['codec_name']} {s.get('width')}x{s.get('height')} avg {s.get('avg_frame_rate')} "
                  f"nominal {s.get('r_frame_rate')} profile {s.get('profile')} pix_fmt {s.get('pix_fmt')}", stamp=False)
        elif s["codec_type"] == "audio":
            r.say(f"audio {s['codec_name']} {s.get('channels')}ch {s.get('sample_rate')}Hz title={s.get('tags', {}).get('title')}", stamp=False)

    # Frame times over the first --scan seconds: gaps and keyframe spacing.
    pk = ffprobe(path, "-select_streams", "v:0", "-read_intervals", f"%{args.scan}", "-show_entries", "packet=pts_time,flags")
    packets = [(float(p["pts_time"]), "K" in p["flags"]) for p in pk.get("packets", []) if "pts_time" in p]
    packets.sort()
    if len(packets) > 2:
        times = [t for t, _ in packets]
        diffs = [b - a for a, b in zip(times, times[1:])]
        med = statistics.median(diffs)
        gaps = [(a, b - a) for a, b in zip(times, diffs) if b - a > max(0.1, med * 3)]
        keys = [t for t, k in packets if k]
        kd = [b - a for a, b in zip(keys, keys[1:])]
        r.say(f"first {args.scan}s: {len(packets)} frames, median spacing {med * 1000:.1f} ms ({1 / med:.1f} fps), "
              f"first frame at {times[0]:.3f}s, {len(gaps)} gaps over {max(0.1, med * 3) * 1000:.0f} ms"
              + (f" (longest {max(g for _, g in gaps):.2f}s at {max(gaps, key=lambda g: g[1])[0]:.1f}s)" if gaps else "")
              + (f", keyframe every {statistics.median(kd):.2f}s" if kd else ""), stamp=False)

    ts = find_ts(path)
    start_wall = None
    if ts:
        mono, real = read_ts(ts)
        start_wall = wall_of(real)
        r.say(f"first frame was captured at {start_wall:%H:%M:%S.%f} (from {ts.name})", stamp=False)
    else:
        r.say("no .ts file: the start time of this file is unknown (expected for replay saves)", stamp=False)

    frames = REPORTS / "frames"
    frames.mkdir(exist_ok=True)

    def grab(at, name):
        out = frames / f"{path.stem}-{name}.png"
        run(["ffmpeg", "-v", "error", "-y", "-ss", f"{at:.3f}", "-i", str(path), "-frames:v", "1", "-vf", "scale=960:-1", str(out)])
        r.say(f"frame at {at:.2f}s -> {out}", stamp=False)

    for at in [float(x) for x in args.frames.split(",") if x]:
        grab(at, f"t{at:g}")
    for clock in [x for x in args.stamps.split(",") if x]:
        if not start_wall:
            r.say("--stamps needs a .ts file", stamp=False)
            break
        t = dt.datetime.combine(start_wall.date(), dt.datetime.strptime(clock, "%H:%M:%S.%f" if "." in clock else "%H:%M:%S").time())
        grab((t - start_wall).total_seconds(), f"at{clock.replace(':', '')}")
    if args.sheet:
        begin, length = (float(x) for x in args.sheet.split(","))
        out = frames / f"{path.stem}-sheet-{begin:g}-{length:g}.png"
        run(["ffmpeg", "-v", "error", "-y", "-ss", f"{begin}", "-t", f"{length}", "-i", str(path), "-vf", "fps=1,scale=480:-1,tile=5x0", "-frames:v", "1", str(out)], timeout=300)
        r.say(f"one frame per second from {begin:g}s for {length:g}s -> {out} (frame n is begin+n seconds)", stamp=False)
    r.say(f"saved to {r.path}", stamp=False)


# ---------------------------------------------------------------- fps

def cmd_fps(args):
    for name in args.files:
        path = pathlib.Path(name).expanduser()
        lines = path.read_text(errors="replace").splitlines()
        head = next((i for i, l in enumerate(lines) if l.startswith("fps,")), None)
        if head is None:
            print(f"{path.name}: no MangoHud 'fps,' header found")
            continue
        rows = list(csv.DictReader(lines[head:]))
        ft = sorted(float(x["frametime"]) for x in rows if x.get("frametime"))
        if not ft:
            print(f"{path.name}: no frames")
            continue
        avg = 1000 / statistics.mean(ft)
        low1 = 1000 / ft[int(len(ft) * 0.99) - 1]
        low01 = 1000 / ft[max(0, int(len(ft) * 0.999) - 1)]
        print(f"{path.name}: {len(ft)} frames  avg {avg:.1f} fps  1% low {low1:.1f}  0.1% low {low01:.1f}  worst frame {ft[-1]:.1f} ms")


# ---------------------------------------------------------------- main

def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    e = sub.add_parser("env")
    e.add_argument("--gsr", default="gpu-screen-recorder")
    rc = sub.add_parser("record")
    rc.add_argument("--gsr", default="gpu-screen-recorder")
    rc.add_argument("--target", default="portal", help="portal (pick the WoW window) or a monitor name such as DP-1 (default portal)")
    rc.add_argument("--codec", default="h264", help="h264, hevc or av1 (default h264)")
    rc.add_argument("--container", default="mkv", help="mkv or mp4 (default mkv)")
    rc.add_argument("--fps", type=int, default=60)
    rc.add_argument("--quality", default="high", help="medium, high, very_high, ultra (default high)")
    rc.add_argument("--audio", default="default_output", help="GSR -a value; join sources with | to mix into one track, e.g. 'default_output|default_input'")
    rc.add_argument("--replay", type=int, default=30, help="replay buffer seconds (default 30)")
    rc.add_argument("--logs", help="WoW Logs folder (found under ~/Games if omitted)")
    rc.add_argument("--auto", action="store_true", help="start/stop the recording from the combat log")
    rc.add_argument("--token-file", default="~/.config/runwind-proof/portal-token")
    rc.add_argument("--extra", default="", help="extra GSR arguments, space separated")
    i = sub.add_parser("inspect")
    i.add_argument("file")
    i.add_argument("--scan", type=int, default=120, help="seconds of frame times to scan (default 120)")
    i.add_argument("--frames", default="", help="comma separated offsets in seconds to extract as PNG")
    i.add_argument("--stamps", default="", help="comma separated wall clock times HH:MM:SS.mmm to extract (needs .ts)")
    i.add_argument("--sheet", default="", help="START,SECONDS: one frame per second as a contact sheet")
    f = sub.add_parser("fps")
    f.add_argument("files", nargs="+")
    args = ap.parse_args()
    {"env": cmd_env, "record": cmd_record, "inspect": cmd_inspect, "fps": cmd_fps}[args.cmd](args)


if __name__ == "__main__":
    main()
