# Snapshots and golden images

How to see the app without a display, and how a UI change is guarded against visual regressions. Linux only (Windows skips the golden tests).

## See a state

```bash
mise run snapshot first-run                    # writes artifacts/snapshots/first-run.png
mise run snapshot first-run --out /tmp/x.png   # or anywhere
mise run snapshot nope                         # fails and lists every known state
```

`runwind --snapshot <state>` is the same thing without mise. It renders the real window, headless, with Avalonia.Headless and Skia, at a fixed 1280×720 and scale 1.0, with the embedded Inter font, so the same state is the same pixels on every machine. It opens no window and touches no network, settings or credentials. Open the PNG and compare it with the board in `docs/dev/designs/` by eye.

The states are listed in `SnapshotState.All` (`src/App/Snapshots/SnapshotState.cs`), each with a one-line description.

## How a state is built

A state is a `SnapshotState`: a name, a description and up to two steps.

- `Arrange` runs before the window is shown. It drives the real ViewModels over the in-memory adapters of a `SnapshotScene` (the same registrations as `Program`, with `tests/Testing` adapters standing in for the real ones): seed an adapter, `await scene.Shell.StartAsync(...)`, type into a form, run a command.
- `Interact` (optional) runs once the window is on screen and laid out, for what needs that: opening a popover, or a hover.

A tooltip is captured through the overlay layer: `SnapshotInput.HoverAsync` moves the simulated mouse over a control, waits for its tooltip to open and finish fading in, and the capture then includes it. No timing is left to chance: it waits for the tooltip's own opacity, not for a fixed delay.

## Add a state

1. Add a `new SnapshotState(...)` to `SnapshotState.All`. Use the board's name in kebab-case.
2. Look at it: `mise run snapshot <name>`. Compare with the board. Fix the app, not the state, when they differ.
3. Generate its golden: `mise run goldens` (see below) and check that only the new PNG was added.
4. Commit the golden with the change. The golden test picks the state up by itself: `GoldenImageTests` has one case per entry in `SnapshotState.All`.

Every state a board draws and a ticket builds gets a state and a golden.

## Golden images

`tests/App.Tests/Goldens/<state>.png` are committed. `GoldenImageTests` (`[GoldenImage]`, so the Windows job skips it) renders every state and compares it with its golden using the project's own `ImageComparer`: exact, except that a channel off by 2 or less (out of 255) is not a difference. It is not Verify and not a perceptual metric: SSIM let a recoloured marker through in the research (`research/avalonia-visual-check`).

On a mismatch the test fails and writes `<state>.expected.png`, `<state>.actual.png` and `<state>.diff.png` (differing pixels in red) to `artifacts/golden-failures/`. CI uploads that folder.

**Regenerate goldens, locally, with one command:**

```bash
mise run goldens
```

It re-renders every state into `tests/App.Tests/Goldens/`. Then look at the PNG diff in the PR: a golden changes only when the screen was meant to change. **CI never writes goldens**: the tests only read them, and nothing but `mise run goldens` writes them. An Avalonia or SkiaSharp upgrade changes pixels, so expect to regenerate everything in that PR.

## Pitfalls

- Text rendering needs `libfontconfig1` on the host, even with the embedded font (CI installs it).
- Video: the placeholder under the video surface is what is rendered. Keep video pixels out of states.
- A state that waits on something time-based (an animation, a delay) must wait for the thing itself, as `HoverAsync` does.
- The busy ring (`StatusIcon`) doesn't spin in snapshots: `SnapshotRenderer` turns `StatusIcon.AnimateByDefault` off, so a state with a ring is the same pixels every time.
