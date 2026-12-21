using System.Text;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Tools;
using Runwind.Recorder.Capture;
using Runwind.Sources.Files;
using Runwind.Sources.Processes;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// Crash recovery over the real ffmpeg and files on disk: a hybrid (fragmented) MP4 made from the committed 2 s clip, with its bytes cut off
// as a crash leaves it, must still open with a duration and become a Run.
[Native]
public sealed class CrashRecoveryFfmpegTests : IDisposable
{
    private static readonly RunId Id = RunId.Parse("01J0KEYDDDDDDDDDDDDDDDDDDD");
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 21, 34, 56, TimeSpan.Zero);

    private readonly string _work = Path.Combine(Path.GetTempPath(), "runwind-recover-" + Guid.NewGuid().ToString("N")[..8]);

    public CrashRecoveryFfmpegTests() => Directory.CreateDirectory(_work);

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
    public async Task A_hybrid_MP4_with_its_bytes_cut_off_opens_with_a_duration_and_becomes_a_recovered_Run()
    {
        var cancel = TestContext.Current.CancellationToken;
        var recordings = Path.Combine(_work, "recordings");
        Directory.CreateDirectory(recordings);
        var video = Path.Combine(recordings, "Replay_2026-12-15_21-34-56.mp4");
        await MakeHybridMp4Async(video, cancel);
        var whole = new FileInfo(video).Length;
        await using (var stream = new FileStream(video, FileMode.Open, FileAccess.Write))
        {
            stream.SetLength(whole * 2 / 3);
        }

        var slice = FixtureRuns.ReadSlice(FixtureRuns.MurderRow);
        var logFile = Path.Combine(_work, "WoWCombatLog-121526_193000.txt");
        await File.WriteAllBytesAsync(logFile, slice, cancel);
        var headerLength = Encoding.UTF8.GetByteCount(RecorderHarness.LinesOf(FixtureRuns.MurderRow)[0] + "\n");
        var sidecar = new RecordingSidecar(Id.Value, StartedAt, logFile, headerLength, (StartedAt.AddSeconds(-5) - DateTimeOffset.UnixEpoch).Ticks / 10, null, Path.GetFileName(video));
        await File.WriteAllBytesAsync(Path.Combine(recordings, RecordingSidecar.FileNameOf(Id.Value)), sidecar.Encode(), cancel);

        var tools = new InMemoryToolPrograms();
        tools.Found[Tool.Ffmpeg] = "ffmpeg";
        var trimmer = new FfmpegFootageTrimmer(new SystemProcessRunner(), tools, new FakeLogger<FfmpegFootageTrimmer>());
        var library = new RunLibrary(new InMemoryLibraryStore(), new FakeLogger<RunLibrary>());
        await library.LoadAsync(cancel);
        var recovery = new CrashRecovery(
            new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>()),
            new FileLogTail(TimeProvider.System, new FakeLogger<FileLogTail>()),
            trimmer,
            new ScriptedLeftoverCaptureStopper(),
            new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RaiderIoRunFactsReader(), new RecordedRunFactsReader()]), library, new FakeLogger<AddRecordedRunWorkflow>()),
            library,
            new FakeLogger<CrashRecovery>());

        await recovery.RecoverAsync(recordings, cancel);

        var run = library.Runs.ShouldHaveSingleItem();
        run.Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.RecoveredAfterCrash));
        run.Video.ShouldBeOfType<VideoState.Recorded>();
        var recovered = Path.Combine(recordings, Id.Value + ".mp4");
        File.Exists(recovered).ShouldBeTrue();
        new FileInfo(recovered).Length.ShouldBe(whole * 2 / 3, "the video is kept as the crash left it");
        var duration = await trimmer.DurationOfAsync(recovered, cancel);
        duration.ShouldNotBeNull().Milliseconds.ShouldBeInRange(500, 2300);
        Directory.GetFiles(recordings).Select(Path.GetFileName).ShouldBe([Id.Value + ".mp4"], "the sidecar is gone");
    }

    private async Task MakeHybridMp4Async(string path, CancellationToken cancel)
    {
        var clip = Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "clip-30fps-2s-sound.mp4");
        var run = await new SystemProcessRunner().RunAsync(
            "ffmpeg",
            ["-hide_banner", "-loglevel", "error", "-y", "-i", clip, "-c", "copy", "-movflags", "+frag_keyframe+empty_moov+default_base_moof+frag_custom", "-frag_duration", "500000", path],
            cancel);
        run.ShouldBeOfType<ProcessRun.Exited>().ExitCode.ShouldBe(0);
    }
}
