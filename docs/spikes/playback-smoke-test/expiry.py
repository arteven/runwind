#!/usr/bin/env python3
"""Print stream type and URL lifetime facts for Footage URLs (via `yt-dlp -J`).

  python3 -I expiry.py https://www.twitch.tv/videos/2942510403 https://www.youtube.com/watch?v=UnuoDxBXbF8
"""
import json, subprocess, sys, time, urllib.parse as up

for page in sys.argv[1:]:
    now = int(time.time())
    d = json.loads(subprocess.run(["yt-dlp", "-J", page], capture_output=True, text=True, check=True).stdout)
    fmts = d.get("requested_formats") or [d]
    print(f"{page}: duration={d.get('duration')} {d.get('width')}x{d.get('height')} fps={d.get('fps')}")
    for f in fmts:
        u = f["url"]
        q = up.parse_qs(up.urlparse(u).query)
        line = f"  {f['format_id']} protocol={f.get('protocol')} vcodec={f.get('vcodec')} acodec={f.get('acodec')}"
        if "expire" in q:
            exp = int(q["expire"][0])
            line += f" youtube expire in {exp - now} s ({(exp - now) / 3600:.1f} h), ip-bound={'ip' in q}"
        else:
            line += " playback URL has no expiry/token parameter"
        print(line)
        mu = f.get("manifest_url") or ""
        mq = up.parse_qs(up.urlparse(mu).query)
        if "token" in mq:
            tok = json.loads(mq["token"][0])
            print(f"    usher token expires in {tok['expires'] - now} s ({(tok['expires'] - now) / 3600:.1f} h),"
                  f" max_res={tok.get('maximum_resolution')}")
