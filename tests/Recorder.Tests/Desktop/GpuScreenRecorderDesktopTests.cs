using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Recorder.Capture;
using Runwind.Sources.Processes;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests.Desktop;

/// <summary>
/// The real gpu-screen-recorder on the owner's desktop, against any window, with its own token file (never WoW's, never
/// gpu-screen-recorder's own app). `mise run test:desktop`. Needs a person: KDE's picker opens and the test says what to do with it.
/// Never runs in CI or the sandbox, and needs no game.
/// </summary>
/// <remarks>
/// With <c>RUNWIND_REFRESH_TRANSCRIPTS=1</c> the stand-in's transcripts in <c>tests/fixtures/gpu-screen-recorder</c> are rewritten from what
/// the real tool printed, and its <c>--version</c> and <c>--info</c> go to <c>artifacts/desktop-transcripts</c> for you to read before
/// they replace the probe fixtures (they hold your GPU's name).
/// </remarks>
[Desktop]
public sealed class GpuScreenRecorderDesktopTests : IDisposable
{
    private const string Program = "gpu-screen-recorder";

    private readonly string _work = Path.Combine(Path.GetTempPath(), "runwind-desktop-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly FakeLogger<GpuScreenRecorderEngine> _log = new();

    public GpuScreenRecorderDesktopTests() => Directory.CreateDirectory(_work);

    private string TokenFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "runwind-desktop-test", "portal-token");

    private CaptureSettings Settings => new(Program, Path.Combine(_work, "recordings"), TokenFile, Path.Combine(_work, "gsr.sock"), new CaptureFormat());

    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temp cleaning.
        }
    }

    [Fact]
    public async Task The_version_is_at_least_the_minimum_and_info_lists_the_portal_and_the_plain_codecs()
    {
        var version = await RunAsync("--version");
        var info = await RunAsync("--info");
        Refresh("version.txt", version);
        Refresh("info.txt", info);

        Version.TryParse(version.Trim(), out var parsed).ShouldBeTrue($"'{version.Trim()}' is a version");
        parsed.ShouldBeGreaterThanOrEqualTo(new Version(6, 1, 7));
        var parsedInfo = GpuScreenRecorderInfo.Parse(info);
        parsedInfo.CaptureOptions.HasFlag(RecorderCaptureOptions.Portal).ShouldBeTrue("--info lists the portal");
        parsedInfo.Codecs.HasFlag(RecorderCodecs.H264).ShouldBeTrue();
    }

    [Fact]
    public async Task A_portal_start_shows_a_frame_rate_line_within_10_seconds_and_a_recording_is_a_file_with_a_first_frame_time()
    {
        await EnsureTokenAsync();
        await using var engine = new Engine(_log);

        var began = Stopwatch.StartNew();
        var start = await engine.Value.StartAsync(Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Running>();
        began.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10), "capture with a saved permission shows frames at once");
        var run = RunId.New(TimeProvider.System);
        var asked = DateTimeOffset.UtcNow;
        (await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingStart.Started>();
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();

        var file = Path.Combine(Settings.RecordingsFolder, ended.FileName);
        new FileInfo(file).Length.ShouldBeGreaterThan(0);
        ended.FirstFrameAt.ShouldNotBeNull().ShouldBeInRange(asked.AddSeconds(-1), asked.AddSeconds(2));
        if (await DurationAsync(file) is { } length)
        {
            length.Milliseconds.ShouldBeInRange(2000, 5000);
        }

        RefreshFrames();
    }

    [Fact]
    public async Task Killing_the_engine_with_kill_9_ends_it_and_the_recording_so_far_is_kept()
    {
        await EnsureTokenAsync();
        await using var engine = new Engine(_log);
        var start = (await engine.Value.StartAsync(Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Running>();
        var run = RunId.New(TimeProvider.System);
        await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

        using (var kill = Process.Start("kill", ["-9", start.ProcessId.ToString()]))
        {
            await kill!.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (engine.Value.IsRunning && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        engine.Value.IsRunning.ShouldBeFalse();
        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();
        ended.EndedEarly.ShouldNotBeNull();
        if (await DurationAsync(Path.Combine(Settings.RecordingsFolder, ended.FileName)) is { } length)
        {
            length.Milliseconds.ShouldBeGreaterThan(0, "a hybrid MP4 opens with a duration after a crash");
        }
    }

    [Fact]
    public async Task The_picker_returns_after_the_token_is_deleted_and_the_token_is_saved_again()
    {
        File.Delete(TokenFile);
        Say("A window picker opens: choose any window and keep 'allow without asking' ticked.");
        await using var engine = new Engine(_log);

        var start = await engine.Value.StartAsync(Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Running>();
        File.Exists(TokenFile).ShouldBeTrue("the permission is saved in Runwind's own file");
        _log.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("the picker is expected", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelling_the_picker_is_an_engine_that_ended_before_a_frame()
    {
        File.Delete(TokenFile);
        Say("A window picker opens: CANCEL it.");
        await using var engine = new Engine(_log);

        var start = await engine.Value.StartAsync(Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>().Reason.ShouldContain($"exit code {GpuScreenRecorderEngine.PickerCancelledExitCode}");
        engine.Value.IsRunning.ShouldBeFalse();
        engine.Value.State.ShouldBe(CaptureState.Declined);
    }

    // The saved permission a later start can reuse: made once, by the picker.
    private async Task EnsureTokenAsync()
    {
        if (File.Exists(TokenFile))
        {
            return;
        }

        Say("No saved permission yet: a window picker opens. Choose any window and keep 'allow without asking' ticked.");
        await using var engine = new Engine(_log);
        (await engine.Value.StartAsync(Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Running>();
        File.Exists(TokenFile).ShouldBeTrue();
    }

    private static async Task<string> RunAsync(string argument)
    {
        var run = await new SystemProcessRunner().RunAsync(Program, [argument], TestContext.Current.CancellationToken);
        var exited = run.ShouldBeOfType<ProcessRun.Exited>("gpu-screen-recorder is installed and on the PATH");
        exited.ExitCode.ShouldBe(0);
        return exited.Output;
    }

    private static async Task<FootageTime?> DurationAsync(string file)
    {
        var tools = new InMemoryToolPrograms();
        tools.Found[Tool.Ffmpeg] = "ffmpeg";
        return await new FfmpegFootageTrimmer(new SystemProcessRunner(), tools, new FakeLogger<FfmpegFootageTrimmer>()).DurationOfAsync(file, TestContext.Current.CancellationToken);
    }

    private static void Say(string text)
    {
        Console.Error.WriteLine("[desktop] " + text);
        TestContext.Current.SendDiagnosticMessage(text);
    }

    private static bool Refreshing => Environment.GetEnvironmentVariable("RUNWIND_REFRESH_TRANSCRIPTS") == "1";

    // What the real tool printed, for the owner to read before it replaces anything that is committed.
    private static void Refresh(string name, string text)
    {
        if (!Refreshing || RepositoryRoot() is not { } root)
        {
            return;
        }

        var folder = Path.Combine(root, "artifacts", "desktop-transcripts");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), text);
    }

    // The stand-in's own transcript: the engine's output lines from this run, in the form the stand-in prints.
    private void RefreshFrames()
    {
        if (!Refreshing || RepositoryRoot() is not { } root)
        {
            return;
        }

        const string Prefix = "gpu-screen-recorder: ";
        var lines = _log.Collector.GetSnapshot().Select(record => record.Message).Where(message => message.StartsWith(Prefix, StringComparison.Ordinal)).Select(message => message[Prefix.Length..]).ToList();
        File.WriteAllLines(Path.Combine(root, "tests", "fixtures", "gpu-screen-recorder", "frames.txt"), lines);
        var retry = lines.Where(line => line.Contains("retrying without restore_token", StringComparison.Ordinal)).ToList();
        if (retry.Count > 0)
        {
            File.WriteAllLines(Path.Combine(root, "tests", "fixtures", "gpu-screen-recorder", "picker-retry.txt"), retry);
        }
    }

    private static string? RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Runwind.slnx")))
            {
                return folder.FullName;
            }
        }

        return null;
    }

    private sealed class Engine(FakeLogger<GpuScreenRecorderEngine> log) : IAsyncDisposable
    {
        public GpuScreenRecorderEngine Value { get; } = new(new SystemChildProcessHost(NullLogger<SystemChildProcessHost>.Instance), TimeProvider.System, log);

        public async ValueTask DisposeAsync() => await Value.StopAsync(CancellationToken.None);
    }
}
