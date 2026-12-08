#!/usr/bin/env python3
"""Headless libmpv playback smoke test for Runwind (issue #7).

Drives `mpv --vo=null --ao=null` over JSON IPC (same commands/properties as
libmpv) and measures open, absolute seek, nudge and frame-step latency/accuracy.

Usage (one run per source; results are appended as JSON lines):

  python3 -I smoke.py --name twB-hook --mode hook \
      --url https://www.twitch.tv/videos/2942510403 --offset 794 \
      --ytdl-format 1080p60 --out /tmp/smoke/results.jsonl

  python3 -I smoke.py --name twB-direct --mode direct \
      --url <cloudfront index-dvr.m3u8 from `yt-dlp -J`> --offset 794 ...

  python3 -I smoke.py --name yt-direct --mode direct --url <video url> \
      --audio-url <audio url> --offset 20 ...

  python3 -I smoke.py --name twB-local --mode direct --url /path/file.mp4 --offset 60 ...

Then `python3 -I report.py /tmp/smoke/results.jsonl` prints the tables.
"""
import argparse, json, os, socket, statistics, subprocess, sys, tempfile, time, threading, queue

NUDGES = [0.1, 1, 5, 30]
REPEATS = 3
STEP_REPEATS = 6


class Mpv:
    def __init__(self, extra_args, log_path):
        self.sock_path = os.path.join(tempfile.mkdtemp(prefix="mpvsmoke"), "sock")
        args = [
            "mpv", "--idle=yes", "--vo=null", "--ao=null", "--pause",
            "--keep-open=yes", "--hr-seek=yes", "--hr-seek-framedrop=no",
            "--input-ipc-server=" + self.sock_path, "--msg-level=all=v",
            "--log-file=" + log_path,
        ] + extra_args
        self.proc = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(200):
            if os.path.exists(self.sock_path):
                break
            time.sleep(0.02)
        self.s = socket.socket(socket.AF_UNIX)
        self.s.connect(self.sock_path)
        self.events = queue.Queue()
        self.replies = {}
        self.cv = threading.Condition()
        self.req = 0
        self.props = {}
        threading.Thread(target=self._reader, daemon=True).start()

    def _reader(self):
        buf = b""
        while True:
            try:
                data = self.s.recv(65536)
            except OSError:
                return
            if not data:
                return
            buf += data
            while b"\n" in buf:
                line, buf = buf.split(b"\n", 1)
                msg = json.loads(line)
                now = time.perf_counter()
                if "request_id" in msg and "event" not in msg:
                    with self.cv:
                        self.replies[msg["request_id"]] = msg
                        self.cv.notify_all()
                else:
                    if msg.get("event") == "property-change":
                        self.props[msg["name"]] = msg.get("data")
                    self.events.put((now, msg))

    def cmd(self, *args, wait=True, timeout=60):
        with self.cv:
            self.req += 1
            rid = self.req
        self.s.sendall((json.dumps({"command": list(args), "request_id": rid}) + "\n").encode())
        if not wait:
            return rid
        deadline = time.time() + timeout
        with self.cv:
            while rid not in self.replies:
                left = deadline - time.time()
                if left <= 0:
                    raise TimeoutError(args)
                self.cv.wait(left)
            return self.replies.pop(rid)

    def get(self, prop):
        r = self.cmd("get_property", prop)
        return r.get("data")

    def drain(self):
        out = []
        while True:
            try:
                out.append(self.events.get_nowait())
            except queue.Empty:
                return out

    def wait_event(self, names, timeout=120):
        """Wait for the first event whose name is in names; return (t, msg, seen)."""
        seen = []
        deadline = time.perf_counter() + timeout
        while True:
            left = deadline - time.perf_counter()
            if left <= 0:
                raise TimeoutError(names)
            t, msg = self.events.get(timeout=left)
            seen.append((t, msg))
            if msg.get("event") in names:
                return t, msg, seen

    def close(self):
        try:
            self.cmd("quit", wait=False)
        except OSError:
            pass
        try:
            self.proc.wait(10)
        except subprocess.TimeoutExpired:
            self.proc.kill()


def seek_and_wait(m, target, flags):
    """Issue a seek, return (latency_s, landed_time_pos, events)."""
    m.drain()
    t0 = time.perf_counter()
    m.cmd("seek", target, flags, wait=False)
    t, _, seen = m.wait_event({"playback-restart"})
    lat = t - t0
    pos = m.get("time-pos")
    return lat, pos, [e.get("event") for _, e in seen]


def frame_step(m, mode, back=False, timeout=30):
    """Run frame-step/frame-back-step from paused state; return (latency, new_pos, pause_flicker)."""
    before = m.get("time-pos")
    m.drain()
    pause_changes = []
    t0 = time.perf_counter()
    if back:
        m.cmd("frame-back-step", wait=False)
    elif mode == "default":
        m.cmd("frame-step", wait=False)
    else:
        m.cmd("frame-step", 1, mode, wait=False)
    # Completion = the last time-pos change (or playback-restart) seen within a settle window;
    # the player must be paused again at the end. Events from before the command are drained.
    deadline = t0 + timeout
    last_change = None
    restart_t = None
    settle = 0.4
    while time.perf_counter() < deadline:
        try:
            t, msg = m.events.get(timeout=0.05)
        except queue.Empty:
            if (last_change or restart_t) and time.perf_counter() - max(last_change or 0, restart_t or 0) > settle:
                break
            continue
        ev = msg.get("event")
        if ev == "playback-restart":
            restart_t = t
        if ev == "property-change":
            if msg["name"] == "pause":
                pause_changes.append((round(t - t0, 4), msg.get("data")))
            if msg["name"] == "time-pos" and msg.get("data") is not None:
                last_change = t
    done = max(last_change or 0, restart_t or 0)
    lat = (done - t0) if done else None
    pos = m.get("time-pos")
    return lat, before, pos, pause_changes


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--name", required=True)
    ap.add_argument("--mode", choices=["hook", "direct"], required=True)
    ap.add_argument("--url", required=True)
    ap.add_argument("--audio-url")
    ap.add_argument("--offset", type=float, required=True)
    ap.add_argument("--deep", type=float, help="extra absolute deep-seek target (s)")
    ap.add_argument("--ytdl-format")
    ap.add_argument("--open-only", action="store_true")
    ap.add_argument("--mpv-arg", action="append", default=[], help="extra mpv option, repeatable")
    ap.add_argument("--out", default="/tmp/smoke/results.jsonl")
    ap.add_argument("--logdir", default="/tmp/smoke/logs")
    a = ap.parse_args()
    os.makedirs(a.logdir, exist_ok=True)

    extra = ["--ytdl=" + ("yes" if a.mode == "hook" else "no")] + a.mpv_arg
    if a.ytdl_format:
        extra.append("--ytdl-format=" + a.ytdl_format)
    m = Mpv(extra, os.path.join(a.logdir, a.name + ".log"))
    res = {"name": a.name, "mode": a.mode, "url": a.url[:120], "offset": a.offset,
           "mpv_version": m.get("mpv-version")}
    out = open(a.out, "a")

    def emit(kind, **kw):
        rec = dict(run=a.name, kind=kind, **kw)
        out.write(json.dumps(rec) + "\n")
        out.flush()
        print(json.dumps(rec))

    try:
        for p in ("pause", "time-pos"):
            m.cmd("observe_property", 1, p)
        if a.audio_url:
            m.cmd("change-list", "audio-files", "append", a.audio_url)
        # 1/2. open
        m.drain()
        t0 = time.perf_counter()
        m.cmd("loadfile", a.url, wait=False)
        t_loaded, ev, _ = m.wait_event({"file-loaded", "end-file"}, timeout=180)
        if ev.get("event") == "end-file":
            emit("open_failed", after_s=round(t_loaded - t0, 3), reason=ev.get("reason"),
                 file_error=ev.get("file_error"), hint="see mpv log in --logdir")
            return
        t_restart, _, _ = m.wait_event({"playback-restart"}, timeout=180)
        info = {}
        for p in ("time-pos", "duration", "container-fps", "estimated-vf-fps", "width", "height",
                  "video-codec", "audio-codec-name", "file-format", "demuxer-cache-state",
                  "track-list/count", "ytdl-format", "path", "stream-open-filename"):
            try:
                v = m.get(p)
            except TimeoutError:
                v = None
            if p == "demuxer-cache-state" and isinstance(v, dict):
                v = {k: v.get(k) for k in ("cache-end", "fw-bytes", "total-bytes", "seekable-ranges")}
            if isinstance(v, str) and len(v) > 160:
                v = v[:160] + "..."
            info[p] = v
        emit("open", file_loaded_s=round(t_loaded - t0, 3), first_restart_s=round(t_restart - t0, 3),
             mpv_version=res["mpv_version"], **info)
        if a.open_only:
            return
        fps = info.get("container-fps") or 60.0
        # Twitch via the ytdl hook (EDL wrapper) is NOT rebased to 0: time-pos starts at the
        # first segment's PTS (~62 s). Offsets are given in VOD time, so shift by that base.
        p0 = info.get("time-pos") or 0.0
        base = p0 if p0 > 1.0 else 0.0
        emit("base", base=base)
        a.offset += base
        if a.deep:
            a.deep += base

        # 3. absolute exact seek to key start (+ deep seek)
        targets = [a.offset] + ([a.deep] if a.deep else []) + [a.offset]
        for tgt in targets:
            lat, pos, _ = seek_and_wait(m, tgt, "absolute+exact")
            emit("abs_seek", target=tgt, latency_s=round(lat, 3), landed=pos,
                 err_ms=None if pos is None else round((pos - tgt) * 1000, 2))

        # 4. nudges (relative exact) from paused, around the offset
        for d in NUDGES:
            for r in range(REPEATS):
                for sign in (+1, -1):
                    before = m.get("time-pos")
                    lat, pos, _ = seek_and_wait(m, sign * d, "relative+exact")
                    exp = before + sign * d
                    emit("nudge", delta=sign * d, latency_s=round(lat, 3), before=before, landed=pos,
                         err_ms=None if pos is None else round((pos - exp) * 1000, 2))
            # re-centre on the offset so +/- runs stay comparable
            seek_and_wait(m, a.offset, "absolute+exact")

        # 5. frame stepping
        seek_and_wait(m, a.offset + 2.0, "absolute+exact")
        for mode, back in (("default", False), ("seek", False), ("back", True)):
            for r in range(STEP_REPEATS):
                lat, before, pos, pchanges = frame_step(m, mode, back=back)
                delta = None if (pos is None or before is None) else pos - before
                emit("step", step_mode=mode, latency_s=None if lat is None else round(lat, 3),
                     before=before, landed=pos,
                     delta_ms=None if delta is None else round(delta * 1000, 3),
                     frames=None if delta is None else round(delta * fps, 3),
                     pause_changes=pchanges, paused_after=m.get("pause"))
    finally:
        m.close()
        out.close()


if __name__ == "__main__":
    main()
