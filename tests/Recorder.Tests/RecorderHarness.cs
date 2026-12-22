using System.Text;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.CombatLog;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Testing;

namespace Runwind.Recorder.Tests;

/// <summary>
/// The real Recorder and Core over a scripted log tailer, capture engine, game process watcher and trimmer, the in-memory
/// Library store and settings, and a clock the test moves to each line's stamp.
/// </summary>
internal sealed class RecorderHarness : IAsyncDisposable
{
    public const string LogsFolder = "/wow/_retail_/Logs";
    public const string LogFile = "/wow/_retail_/Logs/WoWCombatLog-121526_223602.txt";

    private RecorderHarness(RecorderSettings saved)
    {
        SettingsStore = new InMemoryRecorderSettingsStore { Saved = saved };
        Settings = new RecorderSettingsSession(SettingsStore, AppLocations(), new FakeLogger<RecorderSettingsSession>());
        Library = new RunLibrary(Store, LibraryLog);
        var workflow = new AddRecordedRunWorkflow(
            new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]),
            Library,
            new FakeLogger<AddRecordedRunWorkflow>());
        Capture = new ScriptedCaptureEngine(Time);
        var recovery = new CrashRecovery(Recordings, Tail, Trimmer, Leftovers, workflow, Library, new FakeLogger<CrashRecovery>());
        Pruner = new RecordingPruner(Settings, Library, Recordings, new FakeLogger<RecordingPruner>());
        Recorder = new RunRecorder(Settings, Library, Tail, workflow, recovery, Pruner, Capture, Watcher, WowLogs, Trimmer, Recordings, Tools, Notifier, AppLocations(), Time, Log);
    }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 15, 21, 0, 0, TimeSpan.Zero));

    public InMemoryLibraryStore Store { get; } = new();

    public InMemoryRecorderSettingsStore SettingsStore { get; }

    public ScriptedLogTail Tail { get; } = new();

    public ScriptedCaptureEngine Capture { get; }

    public ScriptedGameProcessWatcher Watcher { get; } = new();

    /// <summary>What the game's folder is found to be: the harness's folder is known; a test adds the folders it makes the game run from.</summary>
    public InMemoryWowLogsLocator WowLogs { get; } = new() { LogsFolders = { ["/wow/_retail_"] = LogsFolder } };

    public ScriptedFootageTrimmer Trimmer { get; } = new();

    public ScriptedLeftoverCaptureStopper Leftovers { get; } = new();

    public InMemoryRecordingsFolder Recordings { get; } = new();

    /// <summary>The tool paths: gpu-screen-recorder is not found until a test sets it (or starts with <see cref="StartedWithCaptureAsync"/>).</summary>
    public InMemoryToolPrograms Tools { get; } = new();

    /// <summary>The notifications shown, and where a test clicks one.</summary>
    public InMemoryNotifier Notifier { get; } = new();

    public FakeLogger<RunRecorder> Log { get; } = new();

    public RecorderSettingsSession Settings { get; }

    public FakeLogger<RunLibrary> LibraryLog { get; } = new();

    public RunLibrary Library { get; }

    public RecordingPruner Pruner { get; }

    public RunRecorder Recorder { get; }

    /// <summary>
    /// Auto-record on and the WoW folder chosen, with the log allowed 10 minutes of silence: the cut sample Runs have gaps of
    /// minutes that a real key never has, and the clock jumps across them. A test of the app's own silence passes the plain
    /// <see cref="RecorderSettings"/> of <see cref="LogsFolder"/> instead.
    /// </summary>
    public static RecorderSettings CutFixtureSettings { get; } = new(AutoRecord: true, WowLogsFolder: LogsFolder, SilenceMinutes: 10);

    /// <summary>A Recorder with Auto-record on and the WoW folder chosen, started, with the Library loaded.</summary>
    public static Task<RecorderHarness> StartedAsync() =>
        StartedAsync(CutFixtureSettings);

    /// <summary>As <see cref="StartedAsync()"/>, with gpu-screen-recorder found and the game running, so capture is on once the engine has started.</summary>
    public static async Task<RecorderHarness> StartedWithCaptureAsync(Action<RecorderHarness>? before = null, RecorderSettings? saved = null, SynchronizationContext? uiContext = null)
    {
        var harness = await StartedAsync(saved ?? CutFixtureSettings, withTools: true, before, uiContext);
        await harness.Watcher.AppearAsync();
        await UntilAsync(() => harness.Capture.IsRunning, "capture to run");
        return harness;
    }

    public static Task<RecorderHarness> StartedAsync(RecorderSettings saved) => StartedAsync(saved, withTools: false);

    /// <summary>As <see cref="StartedAsync()"/>, with <paramref name="before"/> run after the Library is loaded and just before the Recorder starts: what an earlier run of Runwind left behind.</summary>
    public static Task<RecorderHarness> StartedAsync(Action<RecorderHarness> before) =>
        StartedAsync(CutFixtureSettings, before);

    /// <summary>As <see cref="StartedAsync(Action{RecorderHarness})"/>, with these saved settings.</summary>
    public static Task<RecorderHarness> StartedAsync(RecorderSettings saved, Action<RecorderHarness> before) =>
        StartedAsync(saved, withTools: false, before);

    private static async Task<RecorderHarness> StartedAsync(RecorderSettings saved, bool withTools, Action<RecorderHarness>? before = null, SynchronizationContext? uiContext = null)
    {
        var harness = new RecorderHarness(saved);
        if (withTools)
        {
            harness.Tools.Found[Tool.GpuScreenRecorder] = "/usr/bin/gpu-screen-recorder";
        }

        var cancel = TestContext.Current.CancellationToken;
        if (uiContext is null)
        {
            await harness.Settings.LoadAsync(cancel);
            await harness.Library.LoadAsync(cancel);
        }
        else
        {
            // As the app loads them: on the UI's thread, whose context is what the sessions remember.
            await Task.Factory.StartNew(
                () =>
                {
                    SynchronizationContext.SetSynchronizationContext(uiContext);
                    harness.Settings.LoadAsync(cancel).GetAwaiter().GetResult();
                    harness.Library.LoadAsync(cancel).GetAwaiter().GetResult();
                },
                cancel,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        before?.Invoke(harness);
        await harness.Recorder.StartAsync(cancel);
        return harness;
    }

    // The data folder is a real one, since the picker's token file is a real file.
    private static Runwind.Core.Locations.AppLocations AppLocations() =>
        Runwind.Core.Locations.AppLocations.Resolve(isWindows: false, name => name == "XDG_DATA_HOME" ? DataHome : null, "/home/you");

    private static readonly string DataHome = Path.Combine(Path.GetTempPath(), "runwind-recorder-tests-" + Guid.NewGuid().ToString("N")[..8]);

    /// <summary>Runwind's own token file for the picker, where the Recorder keeps it.</summary>
    public string TokenFile => Path.Combine(AppLocations().DataDir, "capture", "portal-token");

    /// <summary>Makes the token file, as the picker's answer saved by the engine.</summary>
    public void SaveToken()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
        File.WriteAllText(TokenFile, "saved");
    }

    /// <summary>The lines of a recorded sample Run's slice, the first being the file's version header.</summary>
    public static string[] LinesOf(RecordedFixtureRun fixture) =>
        Encoding.UTF8.GetString(FixtureRuns.ReadSlice(fixture)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Opens a log that holds only its header, then writes <paramref name="lines"/> to it with the clock at each one's stamp.</summary>
    public async Task PlayAsync(IReadOnlyList<string> lines, bool openFile = true)
    {
        if (openFile)
        {
            await Tail.OpenAsync(LogFile, existing: true, lines[0]);
        }

        foreach (var line in lines.Skip(openFile ? 1 : 0))
        {
            await FeedAsync(line);
        }
    }

    /// <summary>Moves the clock to the line's stamp (never back) and writes it.</summary>
    public async Task FeedAsync(string line)
    {
        if (CombatLogLine.Parse(line) is { } parsed && parsed.Time > Time.GetUtcNow())
        {
            Time.SetUtcNow(parsed.Time);
        }

        await Tail.FeedAsync(line);
    }

    /// <summary>Waits, in real time, until <paramref name="condition"/> holds: the Recorder works on its own tasks.</summary>
    public static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Gave up waiting for {what}.");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync() => await Recorder.StopAsync(CancellationToken.None);
}
