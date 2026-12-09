# Drawing the timeline in Avalonia: custom control or library, and what it costs

Research for [Drawing the timeline in Avalonia: custom control or library, and what it costs](https://github.com/arteven/runwind/issues/22), done 2026-12-09 in the Linux sandbox (Debian 13, 16-core AMD EPYC, no GPU, Mesa llvmpipe 25.0.7, mpv/libmpv 0.40), against **Avalonia 12.2.1** (`f82550b`) and .NET SDK 10.0.404. Every claim below is either something I ran here, or it cites a primary source. The throwaway proof of concept is in [`avalonia-timeline-rendering/poc/`](avalonia-timeline-rendering/poc/), the images are in [`img/`](avalonia-timeline-rendering/img/) and the raw measurements are in [`results/`](avalonia-timeline-rendering/results/). Avalonia source links point at tag `12.2.1`.

## TL;DR

**Recommendation: a custom-drawn control in `App`, built from two plain `Control.Render` layers with no charting library.** The static layer draws every row's marks inside the visible time window with `DrawingContext`. The playhead is a separate small visual that moves by `RenderTransform`. The row headers are ordinary Avalonia controls in a column beside the plot. The window maths, the per-row index and the hit-testing are plain C# with no Avalonia in them, so they can be unit-tested.

1. **No library fits.** ScottPlot 5, LiveCharts2 and OxyPlot are MIT (GPL-compatible) and run on Avalonia 12, but they are Cartesian plotting engines. None of them has lanes, per-mark tooltips, row-header controls or a cheap overlay for the playhead. ScottPlot re-renders the whole plot for every refresh. LiveCharts2 2.2.0 is built against SkiaSharp **2.88.9** while Avalonia 12.2.1 ships **3.119.4**. OxyPlot draws through a `Canvas` of shape elements. I found no maintained Avalonia 12 timeline or Gantt package (§2).
2. **The scale is small.** A whole Run is **~3.4k marks** with the healer tracked and the other lanes compact (Run A: 769 Enemy-ability casts, 1,031 healer casts, 833 mana samples, …). It is ~16.3k marks if every row of every player were shown. A 3-minute window draws **~270–370 marks**, and a 10-minute window ~930–960 (§3).
3. **Recording a frame is cheap. Rasterising it is what costs** (§4, headless Skia on the CPU, 1280×312):
   - `Render()` itself records in **0.2–0.6 ms**, even with 4.8k marks in view.
   - A **playhead move with layers costs ~2–3.5 ms per frame whatever the density.** The static layer isn't re-rendered, and the compositor redraws only the strips under the old and new playhead.
   - Redrawing everything for each playhead move (one layer, the naive way) costs **4.4–15 ms** and grows with the marks in view. A pan or zoom frame costs the same, because the static layer must be redrawn then.
   - A hit test takes **0.2 µs**.
4. **60 fps holds in a real window** under Xvfb with EGL forced (llvmpipe, so no GPU):
   - The layered playhead used **38% of one core** against **90%** for the naive version (47% vs 157% at 5× density).
   - An eased zoom that re-renders the static layer **every frame** held 60 fps at Run A density (55–61 fps at 5×).
   - **With libmpv playing in the same window, everything ran at 30 fps, and so did a still timeline.** llvmpipe compositing the GL video is the ceiling in the sandbox, not the timeline. The moving timeline added ~10–20% of a core with layers and ~30–50% without. A frame-rate figure on real hardware needs a check on the host.
5. **The headless snapshot loop works unchanged.** Renders are byte-identical across runs. The `RenderTransform` playhead appears in them. **Tooltips appear in a headless capture** when `ToolTip.ShouldUseOverlayLayer` is set, so an agent can see a hover state (§6).

## 1. The options inside Avalonia

Avalonia 12 has four ways to draw custom content. All four end up in the same Skia canvas on the render thread.

| Option | How it works | Fit for the timeline |
|---|---|---|
| **`Control.Render(DrawingContext)`** | Runs on the UI thread. The calls are *recorded* into a draw list that the compositor keeps and replays. "The framework caches the results of `Render`", and it runs again only after `InvalidateVisual()` ([custom rendering docs](https://docs.avaloniaui.net/docs/graphics-animation/custom-rendering); [`RenderDataDrawingContext`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/Composition/Drawing/RenderDataDrawingContext.cs)). The recording also gives hit-testing on what was drawn ([`CompositionDrawListVisual.HitTest`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/Composition/CompositionDrawListVisual.cs#L57)). | **Chosen.** Records ~4.8k marks in < 0.6 ms (§4). Works in headless snapshots. No Skia types in our code. |
| **`ICustomDrawOperation`** with `ISkiaSharpApiLeaseFeature` | `DrawingContext.Custom(op)`. On the render thread, `op.Render` leases the raw `SKCanvas` ([docs](https://docs.avaloniaui.net/docs/graphics-animation/custom-rendering); [`ICustomDrawOperation`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/SceneGraph/CustomDrawOperation.cs); [`ISkiaSharpApiLeaseFeature`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Skia/Avalonia.Skia/ISkiaSharpApiLeaseFeature.cs)). | Not needed. It is opaque to the compositor, so we would write our own hit-test bounds. It ties the code to SkiaSharp, and the op runs again for every frame whose dirty region touches it. Keep it as an escape hatch for something `DrawingContext` can't express. This is how ScottPlot and LiveCharts draw. |
| **`CompositionCustomVisualHandler`** | Gets per-frame callbacks "directly on the render thread, without blocking the UI thread" ([docs](https://docs.avaloniaui.net/docs/graphics-animation/custom-rendering); [source](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/Composition/CompositionCustomVisualHandler.cs)). | Not needed. The playhead is cheaper as a transform (below). It also adds cross-thread messaging for data the UI thread already owns. |
| **Avalonia controls per mark** (`ItemsControl` + `Canvas`) | One control per mark, each with layout, styling and input. | Rejected. 3.4k marks, and ~16k if every row is shown, means thousands of controls to lay out on every zoom step. This is also how OxyPlot.Avalonia draws (§2). |

**How the compositor makes layers cheap.** Avalonia's server-side compositor collects a dirty region each frame and "the render walk skips a subtree when its bounds do not intersect the dirty region". A `BitmapCache` "draws its subtree into its own surface" ([`ServerCompositionVisual/README.md`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionVisual/README.md); [the skip](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionVisual/ServerCompositionVisual.Render.cs#L84-L87)). Skia supports region dirty rects ([`SupportsRegions => true`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Skia/Avalonia.Skia/PlatformRenderInterface.cs#L59)). `Visual.CacheMode = new BitmapCache()` is public API ([`BitmapCache.cs`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Media/BitmapCache.cs)). Changing a `RenderTransform` is a compositor property change, so the UI thread runs no `Render` at all. Animation frames (`TopLevel.RequestAnimationFrame`) are throttled: no new batch is committed while the previous one is still pending ([`MediaContext.CommitCompositorsWithThrottling`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Base/Media/MediaContext.Compositor.cs#L65-L82)). An overloaded renderer therefore shows up as a lower callback rate, and that is what §4 counts.

## 2. Libraries (Avalonia 12, licence, fit)

| Package | Latest | Avalonia dependency | Licence | Render path |
|---|---|---|---|---|
| [ScottPlot.Avalonia](https://www.nuget.org/packages/ScottPlot.Avalonia) | 5.1.59 (2026-06-22) | Avalonia ≥ **12.0.0** ([nuspec](https://api.nuget.org/v3-flatcontainer/scottplot.avalonia/5.1.59/scottplot.avalonia.nuspec)) | MIT | `ICustomDrawOperation`: `Multiplot.Render(lease.SkCanvas)` over the whole plot; `Refresh()` = `InvalidateVisual` ([AvaPlot.cs](https://github.com/ScottPlot/ScottPlot/blob/main/src/ScottPlot5/ScottPlot5%20Controls/ScottPlot.Avalonia/AvaPlot.cs)) |
| [LiveChartsCore.SkiaSharpView.Avalonia](https://www.nuget.org/packages/LiveChartsCore.SkiaSharpView.Avalonia) | 2.2.0 (2026-11-19) | Avalonia ≥ **11.0.0** (the release notes say it runs on 12, via [PR #2411](https://github.com/Live-Charts/LiveCharts2/pull/2411)) ([nuspec](https://api.nuget.org/v3-flatcontainer/livechartscore.skiasharpview.avalonia/2.2.0/livechartscore.skiasharpview.avalonia.nuspec)) | MIT | `ICustomDrawOperation` plus its own animation engine; depends on **SkiaSharp 2.88.9** ([nuspec](https://api.nuget.org/v3-flatcontainer/livechartscore.skiasharpview/2.2.0/livechartscore.skiasharpview.nuspec)) |
| [OxyPlot.Avalonia](https://www.nuget.org/packages/OxyPlot.Avalonia) | 2.2.0 (2026-10-25) | Avalonia ≥ **12.0.2** ([nuspec](https://api.nuget.org/v3-flatcontainer/oxyplot.avalonia/2.2.0/oxyplot.avalonia.nuspec)) | MIT | Avalonia shapes in a `Canvas` ([CanvasRenderContext.cs](https://github.com/oxyplot/oxyplot-avalonia/blob/master/Source/OxyPlot.Avalonia/CanvasRenderContext.cs)) |

Avalonia.Skia 12.2.1 depends on **SkiaSharp 3.119.4** ([nuspec](https://api.nuget.org/v3-flatcontainer/avalonia.skia/12.2.1/avalonia.skia.nuspec)). MIT is compatible with GPL-3.0-or-later. What each library would force on us:

- **ScottPlot 5** is the closest. It has image markers ([`ImageMarker`](https://github.com/ScottPlot/ScottPlot/blob/main/src/ScottPlot5/ScottPlot5/Plottables/ImageMarker.cs)), hatches, vertical lines, an X-only axis lock (`AxisRules.LockedVertical`) and custom plottables (`IPlottable.Render(RenderPack)`). Using it would still mean:
  - a custom plottable for the bordered icons, duration bars and stacking;
  - a numeric Y axis with fake rows;
  - our own hit-testing;
  - row-header controls overlaid by hand and kept in sync with the plot's layout;
  - a full re-render of every plottable whenever the playhead moves, because it has no layer to keep the plot and move only the line.

  We would end up writing the timeline anyway, inside ScottPlot's model. An open issue, ["Blank display on Avalonia 12"](https://github.com/ScottPlot/ScottPlot/issues/5228), predates the 12.0 fix ([PR #5233](https://github.com/ScottPlot/ScottPlot/pull/5233)).
- **LiveCharts2** is built on SkiaSharp 2.88.9, which NuGet would lift to Avalonia's 3.119.4 (a major-version jump). I found no statement that this combination works. It has no Gantt or timeline series ([issue #1471](https://github.com/Live-Charts/LiveCharts2/issues/1471) is still open). Its tooltips are per data point, and its model is series and points, not lanes.
- **OxyPlot.Avalonia** creates retained shape elements for every primitive, which is the "control per mark" cost from §1. The core repo has an open ["Is this open-source project still running?"](https://github.com/oxyplot/oxyplot/issues/2165).
- **Timeline and Gantt controls:** only small, unpackaged or stale repos turned up (Aldwych.TimelineEditor, last pushed in 2021; XieJiang.Gantt.Avalonia, 12 stars; GanttChartControl.Avalonia, 2 stars). [Beutl](https://github.com/b-editor/beutl) is a video-editor *application*, not a control. NuGet's search endpoint was blocked by the sandbox (see the end), so this search went through GitHub.
- **Avalonia Accelerate's** charts are a paid component ([avaloniaui.net/accelerate](https://avaloniaui.net/accelerate)), so they don't fit a GPL project.

## 3. How much there is to draw

The timeline draws **marks derived by `Build` and the timeline providers**, not raw WCL events. Raw volumes are large: Run A's healer healing alone is 17,077 events and `All` is 352,343 ([Probe the Warcraft Logs API with real credentials](https://github.com/arteven/runwind/issues/15)). Healing done has no row, though. The counts below come from the derived Run A data in the [`prototype/tracked-player-lanes`](https://github.com/arteven/runwind/tree/prototype/tracked-player-lanes/prototypes/tracked-player-lanes) branch (27:56 of key time, 12 Pulls). Run B is a similar Den of Nalorakk +24.

| Row | Marks in Run A |
|---|---|
| Enemy-ability casts (all, before the danger filter) | 769 |
| Healer: casts / mana samples / debuffs / cooldown casts / buffs / deaths / Near-deaths | 1,031 / 833 / 66 / 104 / 24 / 2 / 8 |
| Tank: cooldown casts / buffs | 250 / 193 |
| DPS: cooldown casts | 109 / 67 / 51 |
| Spikes / Pulls / Lust windows | 27 / 12 / 1–2 |
| **Default view** (healer tracked and expanded, the others compact), as the PoC's synthetic Run | **~3.4k** |
| **Everything** (every row of every player, including all casts and per-second damage) | **~16.3k** |

A 3-minute window, the boards' example, holds **~270–370 marks**. A 10-minute window holds ~930–960, and the whole Run ~1.3–1.4k once overlapping ticks and icons are thinned to one per pixel. The PoC's 5× density (16.8k marks) stands in for "everything shown" and for a long +2x key.

## 4. Measurements

**The proof of concept** ([`poc/Timeline/`](avalonia-timeline-rendering/poc/Timeline/)):
- [`TimelineCanvas`](avalonia-timeline-rendering/poc/Timeline/TimelineCanvas.cs) is the static layer: one `Render` override, a binary-search window query per row, and immutable brushes and pens. Icons are drawn from one atlas bitmap through a source rect (`DrawImage`), with a category-coloured border and a duration bar. It also draws Pull bands, debuff bars, cast ticks, the mana polyline, Spike chips and bands, hatched Lust, and deaths with dashed lines across the lanes.
- [`PlayheadLayer`](avalonia-timeline-rendering/poc/Timeline/PlayheadLayer.cs) is the playhead, moved by `TranslateTransform`. It re-renders only when its 0.1 s tag changes.
- [`TimelineView`](avalonia-timeline-rendering/poc/Timeline/TimelineView.cs) holds the header column (real controls), eased wheel zoom, drag and shift-wheel pan, click to seek, and hover tooltips.
- The data is synthetic, with Run A's counts and fake names ([`Model.cs`](avalonia-timeline-rendering/poc/Timeline/Model.cs)).

### Headless Skia (CPU raster), 1280 × 312, 240 frames each

From [`results/headless-bench.txt`](avalonia-timeline-rendering/results/headless-bench.txt). "Render" is the UI-thread recording. "Frame" adds compositing and CPU rasterisation in the headless platform (`ForceRenderTimerTick`), so it is an upper bound for a GPU-backed window.

| Scenario (density 1 = Run A, ~3.4k marks) | 3-min window | 10-min | whole Run |
|---|---|---|---|
| Marks drawn | 265–368 | 931–960 | 1,304–1,426 |
| Pan/zoom frame (static layer re-rendered): Render / frame, median ms | 0.23 / **3.9** | 0.17 / **5.8** | 0.23 / **7.7** |
| Playhead frame, **layered** | 0 / **2.2** | 0 / **2.4** | 0 / **2.5** |
| Playhead frame, layered + `BitmapCache` on the static layer | 0 / 2.0 | 0 / 1.9 | 0 / 2.0 |
| Playhead frame, **single layer** (naive) | 0.14 / **4.4** | 0.19 / **5.9** | 0.23 / **7.2** |

| Scenario (density 5, ~16.8k marks) | 3-min | 10-min | whole Run |
|---|---|---|---|
| Marks drawn | 1,238–1,457 | 3,277–3,336 | 4,375–4,776 |
| Pan/zoom frame | 0.18 / **6.6** | 0.35 / **13.3** | 0.45 / **15.9** |
| Playhead, layered | 0 / **2.7** | 0 / **3.2** | 0 / **3.5** |
| Playhead, layered + `BitmapCache` | 0 / 2.0 | 0 / 2.0 | 0 / 1.9 |
| Playhead, naive | 0.23 / **8.4** | 0.36 / **13.1** | 0.43 / **14.9** |

- A frame with nothing changed costs 0 ms: the compositor skips it.
- A **hit test** (row by binary search on y, then a ±7 px window query in that row) takes **0.17–0.22 µs**.
- The **first** render in a fresh process took 400–650 ms, which is JIT and font loading. It is a start-up cost, not a per-frame one.

### Real window: Xvfb + EGL forced (llvmpipe), 1280 × 720, timeline at the bottom

From [`results/xvfb-egl-live.txt`](avalonia-timeline-rendering/results/xvfb-egl-live.txt). The playhead advances at 1× from `TopLevel.RequestAnimationFrame`. fps is the number of animation-frame callbacks per second, which is throttled to the compositor (§1). CPU is the whole process's CPU time per second, including llvmpipe's raster threads, as % of one core.

| Scenario, no video | fps | CPU |
|---|---|---|
| Still timeline (no movement) | 58–59 | 0–1% |
| Playhead moving, **layered** | **61** | **38%** |
| Layered + `BitmapCache` | 61–62 | 38% |
| Playhead moving, **naive** | 61 | **90–97%** |
| **Eased zoom in/out every 0.7 s** (16–30 static-layer re-renders/s, 0.2–0.3 ms each) | **61–62** | 55–72% |
| Density 5: layered / naive / eased zoom | 61 / 61 / **56–61** | 47% / 153–164% / 85–116% |

| Scenario, **libmpv playing** in the same window (GL render API into `OpenGlControlBase`, `hwdec=no`, as in #7 and #18) | fps | CPU |
|---|---|---|
| 720p30 test clip, timeline still | 30 | 313–330% |
| 720p30, layered playhead | 30 | 335–360% |
| 720p30, naive | 30 | 354–380% |
| 720p30, eased zoom | 30 | 350–371% |
| 1080p60 clip: still / layered / naive / zoom | 29–33 / 30 / 29–30 / 30–37 | 656–692% / 665–726% / 661–705% / 711–877% |

**Reading it:**
- **The playhead is cheap only when it is its own visual.** That is the main design rule.
- **Smooth zoom is affordable at Run A density** even on a CPU rasteriser. The static layer records in under a millisecond, and the frame was held at 60 fps.
- **Under libmpv, llvmpipe caps the window at ~30 fps with a still timeline too.** The sandbox can't say whether the host reaches 60 fps. It can say that the timeline's share is small: about +10–20% of a core with layers, +30–50% naive, on a CPU rasteriser.
- On the user's machine (RX 9070, Mesa radeonsi, from [Choose the video playback stack](https://github.com/arteven/runwind/issues/7)), the raster work moves to the GPU. I expect the playhead frame to cost far less than the 2–3 ms measured here, but that is an expectation, not a measurement. Measure fps on the host once the real control exists, with an Avalonia `RendererDiagnostics` FPS overlay or this PoC's `--video` mode.

## 5. Interaction details (what the PoC proved)

- **Virtualisation by time window.** Each row keeps its marks sorted by start, plus its longest duration. A window query is two binary searches from `start − maxLength` to `end` (`Row.Visible`). Overlapping icons stack into a second line in the tall Enemy-ability row. A mark that would land within 1.5–2 px of the previous one is skipped. That thinning is what keeps the whole-Run view at ~1.4k drawn marks instead of 3.4k.
- **Hit-testing.** It is pure arithmetic, so it can live outside Avalonia. The row comes from y (prefix sums of row heights), then the nearest mark in that row within ±7 px of x. It never walks the visual tree. The plot `Panel` handles `PointerMoved`, `PointerPressed`/`Released` (click to seek, with drag > 4 px panning instead) and `PointerWheelChanged` (zoom anchored at the pointer; shift or horizontal wheel pans).
- **Tooltips.** There is one `ToolTip` on the plot panel. On hover change, `ToolTip.SetTip(plot, content)`, and `null` closes it. While a tooltip is open, a new value replaces its content ([`ToolTipService.TipChanged`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Controls/ToolTipService.cs#L193-L211)). The default placement is `Pointer` ([`ToolTip.cs#L41`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Controls/ToolTip.cs#L41)). The content can be any object rendered through a `DataTemplate`, so the rich tooltips from the lanes ticket (DB2 description, targets, MDT info) are ordinary XAML. Screenshot: [`img/headless-hover-tooltip.png`](avalonia-timeline-rendering/img/headless-hover-tooltip.png).
- **Playhead.** A separate `Control` with `IsHitTestVisible = false` and a `TranslateTransform`. Per frame, the view reads the playhead clock's current `LogTime` in a `RequestAnimationFrame` loop and sets `X`. The UI thread does no `Render` work except the time tag, which redraws 10 times a second.
- **Following playback.** The PoC *pages*: when the playhead nears the right edge, the window jumps so the playhead sits 10% from the left. That costs one static-layer render per page. A "playhead fixed, timeline scrolls" mode would re-render every frame. That costs the same as the eased zoom above, which is still affordable at Run A density.
- **Zoom and pan.** Zoom eases 35% of the way to the target window per frame, with the window clamped to 10 s … whole Run. Pan by drag moves the window directly. Each step is one static-layer render (0.2–0.6 ms recording).
- **Lane expand, collapse and row hiding.** These change the row layout. That means one static-layer render, plus the header `ItemsControl` re-laying out.
- **Row headers stay real controls.** They hold the checklist icon, the ⊘ on hover, the expand toggle and focus. The header column and the plot share one row-height layout, so they can't drift.

**Not done in the PoC:**
- the selected-event teal ring and keyboard focus for marks;
- accessibility peers for drawn marks;
- loading real icons (for those, pack the downloaded icons into an atlas or keep one `Bitmap` per icon; either way it's `DrawImage` with a source rect);
- the Run overview in the play bar (the same control with a fixed whole-Run window and no rows).

## 6. Fit with the headless snapshot loop (from [Letting an agent see the Avalonia app](https://github.com/arteven/runwind/issues/18))

- `--snapshot` renders the timeline headless (`UseSkia().UseHarfBuzz().UseHeadless(UseHeadlessDrawing = false)`, Inter embedded) in 0.7 s with a Release build: [`img/headless-snapshot.png`](avalonia-timeline-rendering/img/headless-snapshot.png). Two runs gave **byte-identical** PNGs. The `RenderTransform` playhead, the hatching, the dashed lines, the atlas icons and the text all render.
- **Hover states can be captured.** Simulate `window.MouseMove(point)`, let the 250 ms show delay pass, then capture. Tooltips are popups, normally separate top-levels that a window capture misses. With `ToolTip.SetShouldUseOverlayLayer(plot, true)` ([`ToolTip.cs#L85`](https://github.com/AvaloniaUI/Avalonia/blob/12.2.1/src/Avalonia.Controls/ToolTip.cs#L85)) they render into the window and appear in the PNG. Set it in the snapshot and test hosts only.
- **Golden images:** the timeline has no GL and no timing dependence once the window and the playhead are fixed, so it is a good golden-image target with the project's own exact comparer. A library on `ICustomDrawOperation` would also render headless, since it's still Skia. A library can't change the snapshot story. It would only add pixels we don't control.
- **Real-window checks** (Xvfb + EGL) work as in #18. [`img/xvfb-egl-video.png`](avalonia-timeline-rendering/img/xvfb-egl-video.png) shows libmpv (a test clip) above the timeline.

## 7. Where it sits among the seams (from [Core library modules and seams](https://github.com/arteven/runwind/issues/14))

```
Core      timeline providers → rows of generic marks/spans (LogTime start, optional end, kind, actor, tooltip data)
          playhead clock      → current LogTime, seek, play/pause
ViewModels TimelineViewModel  → immutable rows + row layout (heights, expanded lanes, hidden rows),
                                visible window (LogTime start/end), zoom/pan/follow policy, per-row index,
                                hit test (row, LogTime) → mark, tooltip view-models; Seek command → Run workflow
App       TimelineView (header ItemsControl + TimelineCanvas + PlayheadLayer), pointer/wheel → VM calls,
          RequestAnimationFrame loop reading the clock; brushes, icon atlas, drawing
```

- **No domain logic in the control.** It draws the marks it is handed, in the order and rows the ViewModel gives. Filters (hide lists, Show all casts, row hiding) re-run the providers, not `Build`, as already decided.
- **The maths that needs tests lives in `ViewModels`** and is tested with plain xUnit, no Avalonia: the window query, hit-testing, zoom/pan clamping, the follow policy and the tick-step choice. `App` keeps only drawing and input routing. Pixels are covered by golden images.
- **Time is typed.** Public signatures use `LogTime` for the window, the playhead and the marks. The canvas converts to `double` pixels internally, and key-start-relative labels are formatted only in the view.
- **The playhead clock must be cheap to read and smooth.** The view samples "current `LogTime`" once per animation frame, at 60 Hz. mpv reports `time-pos` at the video's frame rate, which is 30 fps on many streams. So the Footage-driven clock adapter should interpolate: last reported time + elapsed (via `TimeProvider`) × speed. Otherwise the playhead moves in video-frame steps. Clock *notifications* can stay coarse (play/pause/seek) on the UI thread, as the standards require.
- **No new dependency.** Everything is in the `Avalonia` package that `App` already uses. There is nothing to add to `THIRD_PARTY_NOTICES.md`.

## 8. Open points for later decisions

- **Zoomed-out look and zoom limits aren't on the boards.** The boards show only a 3-minute window. At the whole-Run zoom, 1,031 casts fall in ~1,100 px, and icons overlap in every lane. The implementer needs to know how dense rows degrade: thinned ticks (as here), icons collapsing to coloured ticks, or a minimum zoom. They also need the zoom limits. This is a design question, not a rendering one.
- **Follow mode:** paging (cheap, as here) or a fixed playhead with the timeline scrolling underneath (a re-render every frame, affordable at Run A density). The boards don't say.
- **Host fps check:** confirm 60 fps for the playhead with libmpv playing 1080p60 on the user's GPU once the control exists. The sandbox caps at ~30 fps from llvmpipe alone.

## Network

`azuresearch-usnc.nuget.org` (NuGet's search API) returned **HTTP 403 "Approval required"**. A pending approval was published for it in sandbox `paseo-2u20ll3z-claude`. I searched through GitHub instead. Everything else (nuget.org flat container, GitHub, docs.avaloniaui.net, Debian/DHI apt) was reachable.

## Reproduce

```bash
cd docs/research/avalonia-timeline-rendering/poc
dotnet build -c Release Timeline
dotnet Timeline/bin/Release/net10.0/Timeline.dll --snapshot out.png [--hover 588,201] [--density 5] [--naive]
dotnet Timeline/bin/Release/net10.0/Timeline.dll --bench [--density 5]
./live.sh layered --seconds 8 [--naive] [--cache] [--zoom-loop] [--still] [--video clip.mp4]   # Xvfb + EGL
# test clips: ffmpeg -f lavfi -i testsrc2=size=1280x720:rate=30 -t 30 -c:v libx264 -pix_fmt yuv420p clip.mp4
```
