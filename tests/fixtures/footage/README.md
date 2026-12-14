# Footage test clips

`clip-30fps-2s.mp4`: 2 s of ffmpeg's `testsrc` pattern, 160×90, 30 fps (60 frames), H.264 with a single
keyframe at the start and no audio, so an exact seek has to decode forward from frame 0. It holds no
real footage. The `[Native]` player tests open it with libmpv.

Made with:

```bash
ffmpeg -f lavfi -i "testsrc=duration=2:size=160x90:rate=30" -c:v libx264 -preset veryslow -crf 30 \
  -g 60 -keyint_min 60 -sc_threshold 0 -pix_fmt yuv420p -an -movflags +faststart clip-30fps-2s.mp4
```

`clip-30fps-2s-sound.mp4`: the same picture with a 440 Hz tone, for what differs when Footage has
sound: mpv keeps playing it even when it can't draw the picture.

```bash
ffmpeg -f lavfi -i "testsrc=duration=2:size=160x90:rate=30" -f lavfi -i "sine=duration=2:frequency=440" -c:v libx264 \
  -preset veryslow -crf 30 -g 60 -keyint_min 60 -sc_threshold 0 -pix_fmt yuv420p -c:a aac -b:a 32k -movflags +faststart clip-30fps-2s-sound.mp4
```

`stream-8s/`: 8 s of the same pattern as an HLS stream, four segments of two seconds each. A test server
serves it to libmpv and refuses the later segments, as a stream does whose signed address has expired.

```bash
ffmpeg -f lavfi -i "testsrc=duration=8:size=160x90:rate=30" -c:v libx264 -preset veryslow -crf 35 \
  -g 60 -keyint_min 60 -sc_threshold 0 -pix_fmt yuv420p -an -f hls -hls_time 2 -hls_playlist_type vod \
  -hls_segment_filename "segment%d.ts" index.m3u8
```
