#!/usr/bin/env python3
"""Grab one frame from Avalonia's standalone XAML previewer (Avalonia.Designer.HostApp --method html).

Protocol (Avalonia src/Avalonia.DesignerSupport/Remote/HtmlTransport): GET / embeds a security cookie;
open ws://host/ws with a matching Origin, send the cookie, receive "frame:seq:w:h:stride:dpiX:dpiY"
then the raw RGBA bytes. Writes <out>.rgba and converts it to PNG with ImageMagick.
Usage: previewer-grab.py http://127.0.0.1:8099 out.png
"""
import asyncio, re, subprocess, sys, urllib.request
import websockets

async def main(base, out):
    html = urllib.request.urlopen(base + "/").read().decode()
    cookie = re.search(r'avaloniaPreviewerSecurityCookie"\]\s*=\s*"([^"]+)"', html).group(1)
    async with websockets.connect(base.replace("http", "ws", 1) + "/ws", origin=base, max_size=None) as ws:
        await ws.send(cookie)
        while True:
            msg = await asyncio.wait_for(ws.recv(), 30)
            if isinstance(msg, str) and msg.startswith("frame:"):
                _, seq, w, h, stride, *_ = msg.split(":")
                data = await ws.recv()
                await ws.send("frame-received:" + seq)
                break
    w, h, stride = int(w), int(h), int(stride)
    rows = b"".join(data[y * stride: y * stride + w * 4] for y in range(h))
    subprocess.run(["convert", "-size", f"{w}x{h}", "-depth", "8", "rgba:-", out], input=rows, check=True)
    print(f"wrote {out} ({w}x{h})")

asyncio.run(main(sys.argv[1].rstrip("/"), sys.argv[2]))
