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
