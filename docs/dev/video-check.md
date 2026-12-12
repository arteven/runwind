# Video check

`runwind --video-check <clip>` plays a clip through the real video surface, in a real window, and reports what was drawn. It is how Runwind's render modes are tried on a given machine, and it is the check behind the default render mode. It touches no settings, credentials or network.

```bash
mise run video-check path/to/clip.mp4                      # OpenGL, GLX first
mise run video-check path/to/clip.mp4 --render software    # the CPU fallback
mise run video-check path/to/clip.mp4 --egl                # EGL before GLX on X11
```

It prints the render mode, the GL renderer, how many frames were drawn in the time and at what rate, the decoder and `hwdec-current`, dropped and late frames, the centre pixel of the last frame (a black one fails the check), and whether a paused video is redrawn after a resize. Exit code 0 means frames were drawn as a picture and the resize redrew it.

Use a clip that is long enough and 60 fps to see the rate. Any local file works, for example one cut from Footage with yt-dlp.

## Headless

```bash
Xvfb :99 -screen 0 1280x800x24 +extension GLX &
DISPLAY=:99 WAYLAND_DISPLAY= mise run video-check clip.mp4 --render opengl
DISPLAY=:99 import -window root frame.png     # while it plays; ImageMagick
```

## Render modes

| Mode | What draws | When |
|---|---|---|
| `OpenGl` (default) | mpv draws on the GPU into Avalonia's own OpenGL surface (`MpvOpenGlSurface`) | Normal |
| `Software` | mpv draws on the CPU into a bitmap (`MpvSoftwareSurface`) | OpenGL is broken on this machine |

`VideoSurface` also takes the software path by itself when the window can't share an OpenGL surface (Avalonia drawing in software, as it does on llvmpipe with its default X11 options): the OpenGL surface would stay black there. It logs a warning when it does.

The setting is `videoRender` in the view settings file (`settings.json`): `"OpenGl"` or `"Software"`. Nothing in the UI sets it yet.

## Result so far

Under Xvfb with Mesa's llvmpipe (no GPU), a 10 s 1280×720 60 fps H.264 clip: both modes draw the picture upright at about 61 frames per second with no dropped frames, and a paused video is redrawn after a resize. That makes OpenGL the default: it works wherever there is any OpenGL, and the software mode stays one setting away. The real GPU is what is left to check (see the pull request): 60 fps with hardware decoding, mixed DPI, and EGL on X11.

## Pitfalls found

- **Set `glViewport` before rendering.** mpv does not set it, Avalonia leaves it at something else, and without it the OpenGL surface draws black.
- **Render on every frame, new or not.** mpv sends no update for a paused video after a resize, so the surface redraws the current frame whenever Avalonia asks.
- **`bgr0` frames carry no alpha.** `MpvRenderContext.RenderSoftware` sets the unused byte to 255.
- **Free the render context before the player.** `MpvFootagePlayer` is disposed after its surface lets go, or mpv is left running (and an error is logged).
- mpv's hardware-decoder probing (CUDA, VA-API, Vulkan, VDPAU) logs errors on a machine without those. They are expected, and are forwarded to the log like any other mpv warning or error.
