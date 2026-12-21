# Coding standards

How Runwind code is written. Code review checks changes against this file. Domain vocabulary is in [`GLOSSARY.md`](GLOSSARY.md) and storage decisions are in [`docs/adr/`](docs/adr/). The reasoning behind these rules is in the [Core library modules and seams](https://github.com/arteven/runwind/issues/14) decision.

## Ground rules

- **Build for extension from the start.** Each extension point listed below is an interface from day one, even while it has only one production adapter. This overrides the usual "Speculative Generality" smell for those points only. Generality anywhere else still needs a real need.
- **Logging and unit tests ship with the code.** A change that adds behaviour without logging at the I/O points, or without tests, is incomplete.

## Projects and dependencies

| Project | May reference | Must not contain |
|---|---|---|
| `src/Core` | BCL, System.Text.Json, `Microsoft.Extensions.Logging.Abstractions` | HTTP, filesystem, processes, native code, Avalonia, a DI container |
| `src/Sources` | Core, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | Raider.IO/WCL JSON deserialization (Core owns those shapes) |
| `src/Playback` | Core, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | domain logic |
| `src/Recorder` | Core, Sources, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Hosting.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | Avalonia, ViewModels, a DI container. Only `App` references it |
| `src/ViewModels` | Core, CommunityToolkit.Mvvm, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` | Avalonia, I/O |
| `src/App` | everything | domain logic, orchestration |
| `tests/Testing` | Core | production code paths |

- Project folders and `.csproj` files use short names (`Core`, `App`). `AssemblyName` and `RootNamespace` come only from the root `Directory.Build.props` (`Runwind.$(MSBuildProjectName)`). Don't set them in a `.csproj`. The one exception is `App`, whose assembly is `runwind` so the apphost is called `runwind`; the override lives in the root `Directory.Build.props` too.
- New capabilities like the recorder or AI analysis arrive as new projects that reference Core, never as edits that make Core impure.
- Each project registers its services through one `AddRunwind<Project>()` extension method. `AddRunwind<Project>()` extends `IServiceCollection`, so every project that has one may reference `Microsoft.Extensions.DependencyInjection.Abstractions`. Core has none: it registers nothing and may not reference the DI abstractions. Only `App` builds the container (the Generic Host). Other code takes dependencies through constructors and never resolves from a container.

## Extension points

Every extension point follows one pattern:
- an interface in Core;
- a closed type for what it handles (a Footage locator, a Log locator, a Run origin);
- adapters registered in DI as `IEnumerable<T>`;
- a registry that picks the adapter by type and fails with a clear "no adapter for X" error.

The current extension points:
- Run origin (`IRunOriginSource`, fetching a Run) and `IRunFactsReader` (a Run's raw files into Run facts, picked by `RunFactsReaderRegistry` on `Handles(RunOrigin)`). The cases are `RunOrigin.RaiderIo` and `RunOrigin.Recorded` (a key the Recorder recorded: it carries its own id, so it is never deduplicated against a Raider.IO Run). The recorded reader reads the facts and the combat events together from the Run's Log slice on every open;
- Log parser into the normalized combat event model. The cases are `LogLocator.WarcraftLogs` (downloaded) and `LogLocator.Local` (the slice of your own combat log kept in `log/local/slice.txt.gz`, read by `LocalLogSliceParser` and never downloaded);
- `ILogFinder` (a search, such as a pasted link, to a Log locator);
- `IWarcraftLogsLogSource` (a Warcraft Logs report's raw responses; `LogRegistry` knows how each downloaded kind of Log is fetched, and which kinds are not);
- `IFootageResolver`, which names the tools it needs (`ToolsFor`). The cases are `FootageLocator.Twitch`, `YouTube` and `Local` (a file in the recordings folder, by file name; `LocalFootageResolver` finds it, and the player plays it);
- `IToolProbe` (looking for one tool and asking its version: yt-dlp and Deno through a process, libmpv by loading it, gpu-screen-recorder through a process and then its `--info` for codecs and capture options, ffmpeg through a process), with `ToolsSession` holding what was found and the paths the user set;
- playhead clock;
- danger rules;
- `IGameDataSource` (a source's raw files) with `IGameDataReader` (their check, and the copy the cache keeps);
- Library store (it keeps a Run's raw files by name and doesn't know what they are);
- Log tailer (`ILogTail`: follows the newest `WoWCombatLog*` file and gives a slice of it by offset; the Recorder's file adapter and `ScriptedLogTail`) and the finder of the game's `Logs` folder (`IWowLogsLocator`), with the Recorder's status for the screens (`IRecorderStatusSource`): one production adapter each for now, injected directly;
- Capture engine (`ICaptureEngine`: the program that records the game window to a file, running while the game does and recording from the start line to the stop; the Recorder's gpu-screen-recorder driver, with its own small process host `IChildProcessHost` because `IProcessRunner` waits for the end, and `ScriptedCaptureEngine`; OBS or GStreamer would be further adapters; it reports where it stands with the system's window picker as `CaptureState` through `State` and `StateChanged`), capture control (`ICaptureControl`: what the Screen capture row asks of the running capture, Try again and Choose window again, and whether a window was chosen; the Recorder's `RunRecorder`, and `InMemoryCaptureControl` in tests), game process watcher (`IGameProcessWatcher`: when the retail game starts and stops; the Recorder's Linux `/proc` watcher) and footage trimmer (`IFootageTrimmer`: cuts the end off a recording and tells its length; ffmpeg through `IProcessRunner`), leftover capture stopper (`ILeftoverCaptureStopper`: stops the capture child a crashed Runwind left, found by the process id in a sidecar, only if it still is the capture program; the Recorder's Linux `/proc` adapter) and notifier (`INotifier`: the KDE notification, with `Clicked` when the user clicks it so the app can bring its window forward; the Recorder's `notify-send` adapter and `InMemoryNotifier` in tests; only the Recorder notifies, once per capture failure): one production adapter each for now, injected directly;
- The Runwind addon in the game's folder (`IRunwindAddon`: looking at `Interface/AddOns` and copying the addon in, with `RunwindAddonSession` holding what it found) and whether the game is running (`IWowProcess`): one production adapter each for now, injected directly;
- Footage player (`IFootagePlayer`), Warcraft Logs auth source (`IWarcraftLogsAuthSource`), credentials store (`ICredentialsStore`), view-settings store (`IViewSettingsStore`), recorder-settings store (`IRecorderSettingsStore`, kept apart from the view settings so Reset view settings leaves it alone), recordings folder (`IRecordingsFolder`, making the folder, checking it can be written to, listing the files with their sizes and the free space of its disk for rolling storage, and reading, writing, renaming and deleting the small files kept beside the videos; adapters: `FileRecordingsFolder` and the in-memory `InMemoryRecordingsFolder`, which also holds size-only videos and a settable free space), spell-icon host (`IIconSource`), game-data cache (`IGameDataStore`), folder opener (`IFolderOpener`), file dialog (`IFilePicker`), folder dialog (`IFolderPicker`) and which copy of a tool to use (`IToolPrograms`): one production adapter each for now (mpv for the Footage player), injected directly, with no registry until a second one exists. The Library store deletes a Run's Recording (by file name) when the Run is removed, so that the video never outlives its Run; the pruner only checks that the files are gone.

Timeline providers and Run attachments are planned extension points with no interface yet: the timelines are concrete classes and a Run has no attachments. Each gets its interface in the change that first needs a second one, and joins the list then.

Rules:
- Adding a source or consumer means adding a new case to the closed type plus a new adapter. Callers don't change.
- Only the registry switches on a locator, origin or source type. Switching on one anywhere else is a violation.
- A new extension point gets added to the list above in the same change.

## Core

- **Raw bytes in.** Sources return raw response bytes. Only Core parses Raider.IO and WCL JSON, and those DTOs stay inside the parser that reads them. (The Warcraft Logs token request is the one Source that returns a typed result: `HttpWarcraftLogsAuthSource` hands the raw body to Core's `WarcraftLogsTokenResponseParser`.)
- **`Build` is pure.** It takes Run facts, the normalized combat events, the optional game data catalog and the model parameters, and returns an immutable `RunModel` (records with `ImmutableArray`/`IReadOnlyList` members). It has no I/O, no logging side effects other than warnings, and no view filters as inputs. Hide lists, "Show all casts", Tracked players and row hiding are filters applied afterwards.
  - **Model parameters** are the settings that change which events are derived (Near-death at, the cooldown length). The user saves them like view settings, but a new value builds a new `RunModel`, swapped in whole.
- **Derived data is never stored** (ADR 0001). Only raw responses and user decisions are persisted, and only through the Library store.
- **Time is typed.** A position in a Run is a `LogTime` (ms from `dungeonstart`). A position in Footage is a `FootageTime`. Public signatures never use a raw `long`, `double` or `TimeSpan` for either. They convert only through a Sync. Key-start-relative time is display formatting, done only in the presentation layer.
- **The wall clock comes through `TimeProvider`.** Never call `DateTime.Now`, `DateTime.UtcNow`, `DateTimeOffset.Now` or `Stopwatch` directly.
- **Async I/O.** Every I/O method is `async`, takes a `CancellationToken` as its last parameter and passes it on. Never call `.Result`, `.Wait()` or `async void` (except in event handlers).
- **Errors:**
  - Expected outcomes return typed results: Log mismatch with reasons, Footage gone, Rio run not found, WCL rate-limited or private, game-data source unavailable, yt-dlp missing.
  - Exceptions are only for bugs and unexpected failures.
  - Catch broadly only at the edge of a Run workflow and in the global handler, and always log what you catch. Never swallow an exception silently.
- **Threading:** `Build` runs off the UI thread, and its result is swapped in whole on the UI thread. Clock notifications arrive on the UI thread.

## Domain language

- Domain types and members use the `GLOSSARY.md` terms (Run, Pull, Enemy ability, Footage, Log, Sync, Anchor, Key start, Replay, …) and never its _Avoid_ words (`Vod`, `Offset`, `Fight`, `Report`, …).
- Third-party vocabulary (WCL's `fight`/`report`, Raider.IO's field names) appears only inside that source's parser or adapter. The one exception is a Log's address: [ADR 0002](docs/adr/0002-log-locator-names-the-warcraft-logs-fight.md).

## ViewModels

- Use the CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`). Don't hand-write `INotifyPropertyChanged` boilerplate.
- One user action calls one Run workflow. ViewModels don't orchestrate I/O.
- ViewModels bind to the playhead clock, never to the Footage player.

## Logging

- Inject `ILogger<T>` through the constructor. Serilog is configured only in `App`.
- Use message templates with named properties (`"Fetched {Endpoint} in {ElapsedMs} ms"`), never string interpolation.
- **Must be logged:**
  - every outbound request: source, endpoint, status, duration, cache hit or miss, and WCL points where known;
  - each yt-dlp run and its exit code;
  - mpv's warnings and errors;
  - game-data updates and failed sanity checks;
  - `Build` warnings, with counts;
  - every caught exception.
- **Never logged:** credentials, tokens, `Authorization` headers or full stream URLs (they're signed). Log a stream as its host plus the Footage id.
- **Levels:**
  - `Information`: actions and outcomes;
  - `Debug`: per-request and per-step detail;
  - `Warning`: degraded but working (a source unavailable, a fallback taken);
  - `Error`: a failed user action.

## Tests

- A behaviour change ships with its tests in the same change.
- Test through the module's interface, not its internals. A test that has to change when the implementation is refactored is testing too deep.
- **Tooling:**
  - xUnit v3, one `tests/<Project>.Tests` per production project;
  - **Shouldly** for assertions (FluentAssertions isn't allowed: v8+ needs a paid licence);
  - no mocking library: use the hand-written in-memory adapters in `tests/Testing`. A new seam brings its in-memory adapter in the same change;
  - `FakeTimeProvider` for time and `FakeLogger` (`Microsoft.Extensions.Diagnostics.Testing`) for log assertions.
- **Fixtures:** parsers, `Build` and the folder Library store are tested against the committed sample Runs in `tests/fixtures/runs/`, which use the real Library folder format.
  - The repo is public, so fixtures are **pseudonymised** by `mise run fixtures`. Character names become stable fake names (`Healer1`, `Tank1`, …), and Battle.net tags, guild names and Twitch channel and video ids are replaced. Structure, timings and spell ids stay untouched. Never commit a raw response by hand.
  - A recorded sample Run is a key cut out of your own combat log: `mise run fixtures -- --log <WoWCombatLog….txt> --key "Murder Row +18" --key "Voidscar Arena +16"` writes it, with no network. Players become `Healer1`, `Tank1`, …, realms become `Realm1`, …, and player and pet-owner GUIDs become stable fakes. Time stamps and spell ids stay.
  - Roster `recentReports` responses are never committed.
  - A test fails if any fixture contains a name from the deny-list, the Log slices of the recorded Runs included.
  - Small game-data excerpts (DB2 rows, MDT or OmniCD snippets) may be committed, each with its source and download date noted beside it.
- **No network in unit tests.** Tests that hit Raider.IO, WCL or yt-dlp are in the `Live` category, skipped by default and run only locally (`mise run test:live`), never in CI.
- **Desktop tests.** Tests that drive the real gpu-screen-recorder on the owner's desktop (a window picker, a person at the keyboard) are in the `Desktop` category (`[Desktop]`), run only by `mise run test:desktop`, never in CI or the sandbox. A new native-tool contract test that has a stand-in program (the stub gpu-screen-recorder in `tests/fixtures/gpu-screen-recorder`) keeps the stand-in's transcripts fresh from these.
- **UI checks:** golden-image tests use the project's own image comparer, not Verify. Every screen state is a named design-data state built from the real ViewModels over the in-memory adapters, rendered by `runwind --snapshot <state>`, and committed as a golden image in `tests/App.Tests/Goldens/`. How to add a state and regenerate its golden: [`docs/dev/snapshots.md`](docs/dev/snapshots.md). `App` references `tests/Testing` for this reason, and for nothing else.

## Build and environment

- .NET 10, `Nullable` enabled, `TreatWarningsAsErrors`, and the root `.editorconfig`.
- Package versions live only in `Directory.Packages.props` (Central Package Management). A `.csproj` never sets a `Version` on a `PackageReference`.
- Dev tools are pinned in `mise.toml`. A new dev tool or recurring command gets added there in the same change. libmpv is the one system dependency.
- NuGet lock files are committed, and CI restores in locked mode.
- NuGetAudit covers transitive packages. High and critical advisories (NU1903/NU1904) fail the build. Low and moderate ones (NU1901/NU1902) stay warnings.
- `mise run ci` is the single CI entry point: locked restore, `dotnet format --verify-no-changes`, build, then tests without the `Live` category. CI runs exactly this task.
- Tests that need a native library or tool (libmpv, ffmpeg) carry the `Native` trait. Golden-image tests run on Linux only. CI never writes goldens: they're regenerated locally and reviewed in the PR diff.

## Licence

- Runwind is **GPL-3.0-or-later** (`LICENSE`, plus `PackageLicenseExpression` in `Directory.Build.props`). No per-file headers.
- A new dependency, or any vendored third-party file, gets an entry in `THIRD_PARTY_NOTICES.md` in the same change. A dependency's licence must be compatible with GPL-3.0.

## Assets and third-party data

- Don't commit final artwork. Use a placeholder and add the need to the "Assets the user will supply later" list in the Wayfinder map's Notes.
- UI icons come from Fluent System Icons. No Twitch or YouTube logos.
- Blizzard icons, DB2 data and addon data (OmniCD, LittleWigs/BigWigs, MDT) are downloaded at runtime into the game-data cache. They're never shipped in the app, though small excerpts may be committed as test fixtures. The one addon Runwind does ship is its own: the Runwind addon, kept in `addon/Runwind/` and embedded in `Sources`.
