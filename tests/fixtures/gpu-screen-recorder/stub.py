#!/usr/bin/env python3
"""A stand-in for gpu-screen-recorder, for the Recorder's contract tests (Linux).

It is launched in place of the real binary with the real arguments. What it does comes from `scenario.json` beside it:

  lines        [{"delay": seconds, "text": "...", "stream": "stdout" | "stderr"}]  what it prints, in order. The texts are copied
               from the transcripts in this folder (see README.md).
  exit_code    an int to exit with after the lines, or null to keep running and serve the socket until `stop` or a signal.
  serve        whether to make the -ipc socket and answer its commands (default true).
  clip         the video a recording is a copy of.
  start_reply_path  whether the answer to start-replay-recording names the file (default true).
  die_after_start_recording  an exit code to die with right after a recording begins (the file stays, as a crash leaves it).
  first_frame_delay  seconds between the request and the first frame's time in the .ts file (default 0.06).

It writes `argv.txt` (the arguments, one a line) and `commands.txt` (each socket command it was sent) beside itself.
"""
import json
import os
import shutil
import socket
import sys
import threading
import time

here = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(here, "scenario.json")) as f:
    scenario = json.load(f)

argv = sys.argv[1:]
with open(os.path.join(here, "argv.txt"), "w") as f:
    f.write("\n".join(argv) + "\n")


def option(name):
    return argv[argv.index(name) + 1] if name in argv else None


def say(text, stream):
    out = sys.stdout if stream == "stdout" else sys.stderr
    out.write(text + "\n")
    out.flush()


recordings = option("-ro")
sock_path = option("-ipc")
state = {"path": None, "stop": False}


def serve():
    if not scenario.get("serve", True) or not sock_path:
        return
    server = socket.socket(socket.AF_UNIX)
    if os.path.exists(sock_path):
        os.unlink(sock_path)
    server.bind(sock_path)
    server.listen(4)
    while not state["stop"]:
        conn, _ = server.accept()
        with conn:
            data = b""
            while not data.endswith(b"\n"):
                chunk = conn.recv(4096)
                if not chunk:
                    break
                data += chunk
            request = json.loads(data.decode())
            name = request["name"]
            with open(os.path.join(here, "commands.txt"), "a") as log:
                log.write(name + "\n")
            reply = {"id": request["id"], "result": "ok"}
            if name == "start-replay-recording":
                stamp = time.strftime("%Y-%m-%d_%H-%M-%S")
                path = os.path.join(recordings, "Replay_" + stamp + ".mp4")
                shutil.copy(scenario["clip"], path)
                now = time.time() + scenario.get("first_frame_delay", 0.06)
                with open(path + ".ts", "w") as ts:
                    ts.write("%d %d\n" % (int(time.monotonic() * 1e6), int(now * 1e6)))
                state["path"] = path
                if scenario.get("start_reply_path", True):
                    reply["data"] = path
                conn.sendall((json.dumps(reply) + "\n").encode())
                if "die_after_start_recording" in scenario:
                    os._exit(scenario["die_after_start_recording"])
                continue
            if name == "stop-replay-recording":
                reply["data"] = state["path"]
            conn.sendall((json.dumps(reply) + "\n").encode())
            if name == "stop":
                state["stop"] = True
                os._exit(0)


threading.Thread(target=serve, daemon=True).start()

for line in scenario.get("lines", []):
    time.sleep(line.get("delay", 0))
    say(line["text"], line.get("stream", "stderr"))

if scenario.get("exit_code") is not None:
    sys.exit(scenario["exit_code"])

while True:
    time.sleep(0.1)
