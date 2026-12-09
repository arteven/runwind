# Letting an agent see the Avalonia app

Research for [#18](https://github.com/arteven/runwind/issues/18). Done 2026-12-09 in the Linux sandbox (Debian 13, no GPU, no display), against Avalonia **12.2.1**, .NET SDK 10.0.404, mpv/libmpv 0.40. Every claim below is either something I ran here (the proof of concept is in [`avalonia-visual-check/poc/`](avalonia-visual-check/poc/), the images are in [`avalonia-visual-check/img/`](avalonia-visual-check/img/)) or cited to a primary source. Avalonia source links point at tag `12.2.1` (`f82550b`).

The question: an agent implementing the Replay screen must be able to **see** what the app looks like and compare it with design boards. What works?

## TL;DR

1. **Avalonia.Headless + Skia works well, and it is the main tool.** A 40-line `--snapshot out.png` mode in the app renders `MainWindow` with sample data to a PNG in about 2 s, with no display and no GPU. Custom `Render` overrides (gradients, geometry, text), Fluent controls, data templates and `SetRenderScaling(2)` all render correctly. The output is **byte-identical across reruns**, **pixel-identical between Debian 13 and an Ubuntu 24.04 container**, and pixel-identical to the XAML previewer. The same setup works inside xUnit v3 tests through `Avalonia.Headless.XUnit`.
2. **The XAML previewer does work without an IDE.** Avalonia ships a standalone mode (`Avalonia.Designer.HostApp --transport file://X.axaml --method html`). It applies `d:DataContext` / `Design.PreviewWith`, live-reloads on XAML saves with no rebuild, and serves frames over a WebSocket. A 30-line script ([`previewer-grab.py`](avalonia-visual-check/poc/previewer-grab.py)) turns a frame into a PNG. It's handy for fast XAML iteration, but the headless snapshot gives the same pixels with fewer moving parts.
3. **Screenshots of the real app work under Xvfb and under a headless sway + XWayland** (`import -window root` / `grim`). One trap: the only GL in the sandbox is Mesa llvmpipe, and **Avalonia blacklists llvmpipe for GLX**. The app silently falls back to software rendering, and `OpenGlControlBase` never initializes. Forcing `X11RenderingMode.Egl` fixes it.
4. **libmpv video, by mode:**

   | Mode | OpenGL render path (the #7 default) | Software render path (#7 fallback) |
   |---|---|---|
   | Headless | **Never initializes**, so you get whatever is drawn underneath (a placeholder) | **Real frames** |
   | Xvfb, default options | Never initializes (llvmpipe is blacklisted) | Real frames |
   | Xvfb, EGL forced | **Real frames** | Real frames |
   | Xvfb, GLX forced (blacklist cleared) | Initializes, but **black** | Real frames |
   | sway headless + XWayland, EGL | **Real frames** | Real frames |

   The screenshots also caught two real bugs in my first video views (black after a resize, and the placeholder showing through). That is the point of this ticket.
5. **Golden images are practical, but only for the app's own renders,** under these conditions: headless Skia, fonts embedded (`Avalonia.Fonts.Inter`), fixed size and scale, and an **exact or near-exact** comparison. Verify's documented SSIM default (0.98) **passed a real regression** (a marker recolored from OrangeRed to Gold, SSIM 0.99994). **Verify v33+ fails the build** unless you declare a sponsorship status (Open Source Maintenance Fee). Pinning Verify 32.0.0 avoids that, and so does a ~30-line comparer of our own.
6. **Design boards: PNGs at a fixed size (1280×720 @1×, dark theme), each paired with a named sample-data state, compared by eye (agent vision) side by side with the headless render.** Don't pixel-diff the boards. Once the user approves a screen, its headless render becomes the golden image for regression tests. Details are in section 7.

## 1. Avalonia.Headless + Skia (tried, works)

| Fact | Source |
|---|---|
| The headless platform "runs Avalonia without a visible window … full control tree, layout, styling, and data binding". By default it uses a fake drawing backend that produces no pixels. `UseHeadlessDrawing = false` together with `.UseSkia()` gives real pixels, and `window.CaptureRenderedFrame()` returns a `WriteableBitmap`. | [Headless Testing Platform](https://docs.avaloniaui.net/docs/testing/setting-up-the-headless-platform) |
| The docs explicitly suggest it outside tests too ("server-side image generation"), and recommend it over Xvfb for "running automated tests or generating images" in containers. | same; [Docker guide](https://docs.avaloniaui.net/docs/deployment/docker#using-the-headless-platform-instead) |
| Avalonia 12 needs `.UseHarfBuzz()` when you call `.UseSkia()` explicitly ("No text shaping system configured"). | [Avalonia 12 breaking changes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes) |
| `Avalonia.Headless.XUnit` 12.x targets **xUnit v3** (`xunit.v3.extensibility.core` ≥ 3.2.2). Attributes: `[AvaloniaFact]`, `[AvaloniaTheory]`, plus `[assembly: AvaloniaTestApplication(typeof(...))]`. | breaking changes ("xUnit.net support now targets version 3"); [nuspec](https://api.nuget.org/v3-flatcontainer/avalonia.headless.xunit/12.2.1/avalonia.headless.xunit.nuspec); [Headless xUnit](https://docs.avaloniaui.net/docs/testing/headless-xunit) |
| `TopLevel.SetRenderScaling(double)` simulates a DPI change. | [`HeadlessWindowExtensions.cs#L168`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Headless/Avalonia.Headless/HeadlessWindowExtensions.cs#L168) |
| Simulated input (`MouseDown`, `KeyPressQwerty`, `KeyTextInput`, drag-drop) is available, so the agent can drive a state and then capture it. | Headless Testing Platform doc |
| `RenderTargetBitmap` uses software rendering, and "controls that rely on GPU-specific rendering paths (such as `OpenGlControlBase`) may not render correctly when captured this way". | [Custom rendering](https://docs.avaloniaui.net/docs/graphics-animation/custom-rendering#rendertargetbitmap) |
| `Avalonia.Headless.Vnc` (`StartWithHeadlessVncPlatform(host, port, …)`) runs the *real app* on the headless platform behind a VNC server. Not tried here; it's an option if a human wants to poke at a headless run. | [`HeadlessVncPlatformExtensions.cs`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Headless/Avalonia.Headless.Vnc/HeadlessVncPlatformExtensions.cs) |

**What I ran** ([`App/Program.cs`](avalonia-visual-check/poc/App/Program.cs)): `BuildHeadless()` = `Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }).WithInterFont()`, then `SetupWithoutStarting()`, `new MainWindow { DataContext = DesignData.Create() }.Show()`, `Dispatcher.UIThread.RunJobs()`, then `CaptureRenderedFrame().Save(path)`.

- [`img/headless-snapshot.png`](avalonia-visual-check/img/headless-snapshot.png): the whole window. The header, the `ListBox` with a `DataTemplate`, and the custom-drawn `TimelineControl` (gradient, ticks, text, event markers, playhead geometry) all match the code. About 2.0 s wall time, of which roughly 1 s is runtime start.
- [`img/headless-scale2.png`](avalonia-visual-check/img/headless-scale2.png): `--scale 2 --width 900 --height 500` gives 1800×1000, crisp at 2×. It also made a small layout bug of mine plain to see: tick labels collide with the playhead and "30:00" is clipped at the right edge.
- [`img/headless-timeline-only.png`](avalonia-visual-check/img/headless-timeline-only.png): one custom control on its own in an 800×80 window, from an xUnit test.
- **Determinism:** two runs gave byte-identical PNGs. Running the same build in `mcr.microsoft.com/dotnet/runtime:10.0-noble` (Ubuntu 24.04, no font packages) gave **0 differing pixels** against the Debian render. Skia and HarfBuzz come from NuGet (`libSkiaSharp.so`, `libHarfBuzzSharp.so`) and Inter is embedded, so the host contributes almost nothing. The one host dependency: **`libSkiaSharp` needs `libfontconfig1`** even with an embedded font (`DllNotFoundException … libfontconfig.so.1` without it).
- **xUnit v3** ([`Tests/ReplayScreenTests.cs`](avalonia-visual-check/poc/Tests/ReplayScreenTests.cs)): 3 tests (a capture to `artifacts/*.png`, one control alone, and a Verify snapshot) run in about 0.8 s inside `dotnet test`. `TestApp.BuildAvaloniaApp()` just returns the production `Program.BuildHeadless()`, so tests and the CLI share the theme, styles and fonts.

## 2. Design-time previewer (tried, works without an IDE)

| Fact | Source |
|---|---|
| The docs only describe IDE previewers: Visual Studio (needs **Avalonia Plus**, paid), VS Code (the Avalonia for VSCode extension), Rider (the third-party AvaloniaRider plugin). | [XAML live previewer](https://docs.avaloniaui.net/docs/app-development/xaml-preview-and-design-settings) |
| `d:DesignWidth/Height`, `d:DataContext` (recommended with `{x:Static}`), `Design.DataContext`, and `Design.SetDataContext` in code behind `Design.IsDesignMode`. | same |
| The previewer host ships **inside the `Avalonia` NuGet package**, at `tools/net10.0/designer/Avalonia.Designer.HostApp.dll`. | the package contents |
| The host's usage text documents a **`file://` transport, "useful as a standalone previewer tool, always uses http preview method"**, and an **`html` method** that "starts an HTML server and displays XAML previewer as a web page" (`--html-url`). | [`RemoteDesignerEntryPoint.cs#L56-L71`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.DesignerSupport/Remote/RemoteDesignerEntryPoint.cs#L56-L71) |
| The web page gets frames over `ws://host/ws`. The client must send a security cookie embedded into `index.html` (and a matching `Origin`), then receives `frame:seq:w:h:stride:dpiX:dpiY` followed by raw RGBA. | [`HtmlTransport.cs`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.DesignerSupport/Remote/HtmlTransport/HtmlTransport.cs#L67) (cookie), [`#L133`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.DesignerSupport/Remote/HtmlTransport/HtmlTransport.cs#L133) (origin); [`PreviewerServerConnection.ts`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.DesignerSupport/Remote/HtmlTransport/webapp/src/PreviewerServerConnection.ts) |
| The loader wraps a non-`Window` root in a `Window` and uses `Design.PreviewWith` for styles and resource dictionaries ("Styles can't be previewed without Design.PreviewWith"). XAML is loaded with the **runtime** XAML loader in design mode, not the compiled one. | [`DesignWindowLoader.cs#L43-L52`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.DesignerSupport/DesignWindowLoader.cs#L43-L52); [`Design.cs#L350-L372`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Controls/Design.cs#L350-L372) |

**What I ran** (see `look.sh previewer`):

```bash
dotnet exec --runtimeconfig App.runtimeconfig.json --depsfile App.deps.json \
  ~/.nuget/packages/avalonia/12.2.1/tools/net10.0/designer/Avalonia.Designer.HostApp.dll \
  --transport file://$PWD/MainWindow.axaml --method html --html-url http://127.0.0.1:8090 App.dll
python3 previewer-grab.py http://127.0.0.1:8090 out.png
```

- It needed no display and no IDE. It picked up `d:DataContext="{x:Static vm:DesignData.Replay}"` and produced [`img/previewer-html.png`](avalonia-visual-check/img/previewer-html.png), which has **0 differing pixels** from the headless snapshot.
- **Live reload works:** with a WebSocket connection held open, saving an edited `MainWindow.axaml` pushed a new frame showing the edit, with no rebuild. Code-behind or view-model changes still need `dotnet build`.
- Caveats: headless Chromium (`--screenshot`) produced a **blank** page because it captures before the WebSocket frame arrives, so use the script instead. A second, fresh connection to the same host got no frame within 30 s; either keep one connection open or restart the host per grab. This is an undocumented, IDE-oriented surface, so expect it to change between Avalonia versions.
- **Verdict:** usable, but optional. The headless `--snapshot` command gives the same pixels and also covers states that `d:DataContext` can't express (several states, input-driven states, scaling). Keep `d:DataContext` pointing at the same `DesignData` so that humans in Rider or VS Code see the same thing.

## 3. Screenshots of the real app (tried, works)

| Fact | Source |
|---|---|
| X11 default `RenderingMode` is `[Glx, Software]`. | [`X11Platform.cs#L422-L425`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.X11/X11Platform.cs#L422-L425) |
| `GlxRendererBlacklist` defaults to `"llvmpipe"` and `"SVGA3D"`. "llvmpipe is a software GL rasterizer … attempts to use GLX might cause a segfault". | [`X11Platform.cs#L496-L506`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.X11/X11Platform.cs#L496-L506) |
| Without a GL-capable compositor, `OpenGlControlBase` only logs "Unable to initialize OpenGL: current platform doesn't support OpenGL interop with the compositor". | [`OpenGlControlBase.cs#L182`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.OpenGL/Controls/OpenGlControlBase.cs#L182) |
| The Docker guide uses `Xvfb :99 -screen 0 1920x1080x24`. | [Docker guide](https://docs.avaloniaui.net/docs/deployment/docker) |

**What I ran:**

- **Xvfb** (`apt install xvfb imagemagick`): `Xvfb :99 &`, start the app, wait about 6–8 s, then `import -window root out.png`. Every Avalonia control renders: [`img/xvfb-gl-egl.png`](avalonia-visual-check/img/xvfb-gl-egl.png). The window is undecorated because there is no window manager.
- **Headless Wayland + XWayland** (`apt install sway grim xwayland`): `WLR_BACKENDS=headless WLR_RENDERER=pixman sway -c cfg` with `xwayland enable`, launch through `swaymsg exec …` (so the app inherits sway's lazily started `DISPLAY`), then `grim out.png`. `swaymsg -t get_tree` reported `"shell": "xwayland"`, which is the same path the user's KDE Plasma machine uses. Sway tiles the window to fill the output, so expect a resize right after startup. That resize is what exposed the GL bug below. Weston is also installable but I didn't need it.
- glxinfo under Xvfb: `llvmpipe (LLVM 19.1.7)`, OpenGL 4.5.

## 4. The libmpv OpenGL video surface in each mode (tried)

The proof of concept has both render paths from #7, as minimal P/Invoke against `libmpv.so.2` ([`Controls/Mpv.cs`](avalonia-visual-check/poc/App/Controls/Mpv.cs)), playing a generated `ffmpeg testsrc2` clip, paused at 5 s:

- [`MpvGlView`](avalonia-visual-check/poc/App/Controls/MpvGlView.cs): `OpenGlControlBase`, `mpv_render_context_create` with `MPV_RENDER_API_TYPE_OPENGL`, rendering into Avalonia's FBO with `FLIP_Y`.
- [`MpvSwView`](avalonia-visual-check/poc/App/Controls/MpvSwView.cs): `MPV_RENDER_API_TYPE_SW` into a `WriteableBitmap` (`SW_SIZE`, `SW_FORMAT=bgr0`, `SW_STRIDE`, `SW_POINTER`). This is mpv's documented "extremely simple (but slow)" renderer ([`render.h`, v0.40.0](https://github.com/mpv-player/mpv/blob/v0.40.0/include/mpv/render.h)).

Results (the table in the TL;DR, with images):

- **Headless:** the GL view never gets `OnOpenGlInit`, and the capture is **byte-identical to the placeholder-only render**. The SW view gives real frames, composited under the Avalonia overlay: [`img/headless-mpv-sw.png`](avalonia-visual-check/img/headless-mpv-sw.png).
- **Xvfb, default options:** the same as headless for GL (blank: [`img/xvfb-gl-default-blank.png`](avalonia-visual-check/img/xvfb-gl-default-blank.png)), because llvmpipe is blacklisted and Avalonia falls back to software composition.
- **Xvfb with `X11PlatformOptions { RenderingMode = [Egl] }`:** real frames from the GL path ([`img/xvfb-gl-egl.png`](avalonia-visual-check/img/xvfb-gl-egl.png)). With `[Glx]` and an empty blacklist, GL initializes and mpv creates its context, but the surface stays **black** ([`img/xvfb-gl-glx-black.png`](avalonia-visual-check/img/xvfb-gl-glx-black.png)). That fits Avalonia's reason for the blacklist.
- **sway + XWayland, EGL:** real frames from both paths ([`img/sway-xwayland-gl-egl.png`](avalonia-visual-check/img/sway-xwayland-gl-egl.png), [`img/sway-xwayland-sw.png`](avalonia-visual-check/img/sway-xwayland-sw.png)).
- **Bugs the screenshots caught** (both fixed in the proof of concept, and worth carrying into the real control):
  1. A paused player sends no mpv update after a resize, so the new FBO or bitmap is never redrawn and the GL view goes **black**. Fix: `OnSizeChanged` → `RequestNextFrameRendering()` (GL) or re-render (SW).
  2. `bgr0`'s fourth byte is "uninitialized garbage" (render.h), so the SW frame was partly transparent and the placeholder text **showed through the video**. Fix: force alpha to 0xFF (or use a pixel format Avalonia treats as opaque end to end).
- `OpenGlControlBase` runs `OnOpenGlInit` even while `IsVisible=false`, so guard any expensive setup.

**Consequences for the Replay screen:**

- Put a **placeholder underneath the video surface** (a poster, or the Footage title and position). In headless renders and on GL failure, that's what shows, so snapshots of the Replay screen stay meaningful and deterministic without video.
- An **agent can see real video frames** whenever it needs to, through the SW path (headless or Xvfb), or the GL path under Xvfb or sway with EGL forced. Video pixels don't belong in golden images: decoder output and scaling aren't ours to pin.
- These results say nothing about the user's GPU. The on-host check in #7 already covered that.

## 5. Snapshot / golden-image comparison

| Fact | Source |
|---|---|
| Avalonia's docs sketch a baseline comparison with a "configurable error tolerance" and point to Avalonia's own render tests, which work that way. | Headless Testing Platform doc; [`tests/Avalonia.RenderTests`](https://github.com/AvaloniaUI/Avalonia/tree/12.2.1/tests/Avalonia.RenderTests) |
| **Verify.Avalonia** 1.4.1 (2026-07-11; Avalonia.Headless ≥ 12.1.0, Verify ≥ 31.24.0) needs `UseHeadlessDrawing = false` and `.UseSkia()`. `Verify(window)` writes a `.png` **and** a `.txt` serialization of the control tree. The README sample uses `VerifierSettings.UseSsimForPng()` "to ignore small rendering differences … between different operating systems". | [Verify.Avalonia README](https://github.com/VerifyTests/Verify.Avalonia/blob/main/readme.md); [nuspec](https://api.nuget.org/v3-flatcontainer/verify.avalonia/1.4.1/verify.avalonia.nuspec) |
| Verify's SSIM comparer has a **default threshold of 0.98**. Without it, PNGs are compared byte for byte. | [Verify comparer docs](https://github.com/VerifyTests/Verify/blob/main/docs/comparer.md#png-ssim-comparer) |
| **Verify participates in the Open Source Maintenance Fee: "every version released after 1 September 2026 is covered".** From v33 the build **fails with SC021** unless one MSBuild property declares sponsor, license, or exemption status. Individuals and non-revenue open-source projects are exempt, but you still have to declare it. Only the explicit `Verify_SponsorshipLicenseIgnored` lets the build through without a declaration, and it means accepting "that the build is in breach of the package license". | [maintenance-fee.md](https://github.com/VerifyTests/Verify/blob/main/docs/maintenance-fee.md); the build error text from Verify 33.9.0 |
| Verify.XunitV3 **32.0.0** (2026-08-26) is the last release before the cutoff (33.0.0 shipped 2026-09-12). It needs xunit.v3 ≥ 3.2.2, the same as Avalonia.Headless.XUnit. | NuGet registration API |

**What I ran** (xunit.v3 3.2.2, Verify.XunitV3 32.0.0, Verify.Avalonia 1.4.1, Verify.ImageMagick 3.10.0):

- With Verify 33.9.0 and xunit.v3 4.0.4, the build failed with SC021. I didn't pick a declaration, since that's the user's call. Pinning to 32.0.0 / 3.2.2 built cleanly.
- First run: the test fails and writes `*.received.png/.txt`. Accept by renaming to `*.verified.*`, then it's green.
- **Playhead moved (642 s → 700 s):** caught. The `.txt` diff was the most legible part: `Text: 11:40 → 10:42`, `Position: 700.0 → 642.0`. ImageMagick: 3,609 differing pixels, SSIM 0.997. The diff image is easy for an agent to read: [`img/verify-diff.png`](avalonia-visual-check/img/verify-diff.png) (`compare -metric AE -fuzz 2% received verified diff.png`).
- **Death marker recolored OrangeRed → Gold** (paint only, invisible in the `.txt`): with `VerifierSettings.UseSsimForPng()` at the default 0.98, the **test passed**, a false negative. With `VerifyImageMagick.RegisterComparers(threshold: 0.02)` it failed, correctly. ImageMagick SSIM for that pair: 0.99994.

**Fonts, DPI, tolerance:**

- **Fonts:** embed the font (`Avalonia.Fonts.Inter` + `.WithInterFont()`, or our own font as an `avares://` resource) in both the app and the headless builder. Then renders don't depend on host fonts; that's what made Debian and Ubuntu render pixel-identically. Do keep `libfontconfig1` installed.
- **DPI:** pin it in the test (`SetRenderScaling(1)` by default; add a `2.0` variant for the screens where it matters). Headless doesn't read the host's DPI.
- **Tolerance:** headless renders are deterministic for the same Avalonia and SkiaSharp versions, so start **exact** (Verify's default byte comparison) or nearly exact (an ImageMagick fuzz threshold around 0.02). Don't use SSIM 0.98. Expect to re-accept every baseline when Avalonia or SkiaSharp is upgraded; that's a reviewable diff, not noise.
- **Licensing choice for the implementer:** either pin Verify ≤ 32.0.0 (frozen and unmaintained for us), or declare a status in `Directory.Build.props` (the user decides which one applies), or skip Verify and write ~30 lines: `CaptureRenderedFrame()` → compare against `*.verified.png` → on mismatch write `*.received.png` + a diff PNG. Verify's `.txt` control-tree snapshot is nice, but it's 180 lines per window and changes for unrelated reasons.

## 6. The verification loop for implementing agents (recommended)

1. **The app has a headless render entry point:** `dotnet run --project src/Runwind.App -- --snapshot out.png [--state <name>] [--scale 2]`. It shares `App`, styles and fonts with the real app, and builds its view model from a named `DesignData` state. The proof of concept's `Program.Snapshot` shows the shape.
2. **One `DesignData` state per board** (e.g. `Replay.Paused`, `Replay.NoFootage`, `Replay.MediaFailed`). `d:DataContext` points at the default state, so Rider and VS Code users see the same thing.
3. **The video surface has a placeholder underneath it**, and snapshots run with no Footage. Real frames are only for a manual "look", through the SW path or Xvfb + EGL.
4. **The agent looks:** it runs `--snapshot`, opens the PNG, builds a side-by-side with the board (`convert board.png render.png +append side.png`) and compares by eye. Iterate.
5. **When the user approves a screen state,** a headless xUnit test captures it as a golden image (exact or near-exact comparison). From then on, any visual change fails the test, gives a diff PNG, and has to be re-accepted on purpose.
6. **For behaviour in the real window** (resizing, the real GL path, popups), use `look.sh xvfb` (Xvfb + `VISUALCHECK_X11_GL=egl`). Sway + `grim` is the closer match to the user's KDE/XWayland machine, if that ever matters.

Sandbox setup an implementer needs (all reachable through the proxy; no blocked domains hit): `sudo apt-get install -y dotnet-sdk-10 libmpv2 ffmpeg xvfb imagemagick` (+ `sway grim xwayland` for the Wayland path). NuGet (`api.nuget.org`) works. `dotnet new install Avalonia.Templates` failed with "no NuGet feeds are configured" even though `nuget.org` is listed; hand-written csproj files are fine.

## 7. Design boards (recommendation)

**Format:** one **PNG per screen state**, exported at **1280×720, 1× scale, dark theme**, named `docs/design/<screen>.<state>.png` (e.g. `replay.paused.png`), each with a short Markdown sidecar (`replay.paused.md`) that lists:

- the **state**: which `DesignData` state it corresponds to, with the exact sample values (Run name, position, events), so the agent renders the same data;
- what is **normative**: layout and regions, hierarchy, which elements exist, colour roles, rough sizes and spacing;
- what is **illustrative**: exact pixels, the mock font, the placeholder video frame.

Why:

- **PNG is what an agent can actually see.** It reads PNGs natively and can put one next to a render. SVG or Figma would need rasterizing first, and live design files aren't reachable from the sandbox.
- **The same size and scale as the snapshot** makes the side-by-side comparison direct, with no rescaling guesswork. 1280×720 matches the proof of concept and the video's 16:9.
- **Boards are compared by eye, never pixel-diffed.** A mock from any tool won't match Skia's text and antialiasing, so pixel tolerances would be meaningless. Pixel-exact comparison is for **app renders against app renders** (section 5).
- **Board → golden handoff:** after approval, the app's own render replaces the board as the reference for regression testing. The board stays as the record of intent.

**Alternatives considered:**

- **XAML boards rendered headless:** pixel-faithful and "free" to diff. But designing in XAML *is* implementing, and it blurs intent with implementation. Use it only when the agent itself proposes a layout (a throwaway prototype rendered with `--snapshot`) for the user to approve.
- **Hand sketches or low-fidelity wireframes:** fine for early structure, but they still need the sidecar with normative vs illustrative.
- **Avalonia's previewer as the board viewer:** not needed, since `--snapshot` gives the same pixels.

## 8. Not verified / limits

- The user's real GPU, multi-monitor setup and mixed DPI: the sandbox has no GPU. #7's on-host check covers playback; snapshot determinism on the host (Manjaro) is expected but **unverified**. It should hold, given identical NuGet Skia and the embedded font, and the Debian/Ubuntu result.
- I didn't test native Wayland (`Avalonia.Wayland`, `UseWaylandWithFallback`); the MVP runs on XWayland.
- `Avalonia.Headless.Vnc` and NUnit were not tried.
- The previewer's HTML mode is undocumented outside its usage text and could change.
