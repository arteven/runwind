using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Recorder.Capture;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The gpu-screen-recorder driver against a stand-in launched in place of the binary (tests/fixtures/gpu-screen-recorder/stub.py):
// real process host, real socket, real files. What the stub prints comes from the transcripts kept beside it.
public sealed class GpuScreenRecorderEngineTests : IDisposable
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
    private readonly string _work = Path.Combine(Path.GetTempPath(), "runwind-gsr-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<GpuScreenRecorderEngine> _log = new();

    public GpuScreenRecorderEngineTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The stand-in is a Unix program");
        Directory.CreateDirectory(_work);
    }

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
    public async Task It_runs_with_the_fixed_settings_and_Runwinds_own_token_file_and_counts_as_running_only_after_a_frame_rate_line()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        var start = await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Running>();
        engine.Value.IsRunning.ShouldBeTrue();
        var arguments = File.ReadAllLines(Path.Combine(stub.Folder, "argv.txt"));
        Pair(arguments, "-w").ShouldBe("portal");
        Pair(arguments, "-restore-portal-session").ShouldBe("yes");
        Pair(arguments, "-portal-session-token-filepath").ShouldBe(stub.Token);
        Pair(arguments, "-c").ShouldBe("mp4");
        Pair(arguments, "-bm").ShouldBe("qp");
        Pair(arguments, "-a").ShouldBe("default_output");
        Pair(arguments, "-cursor").ShouldBe("yes");
        Pair(arguments, "-ro").ShouldBe(stub.Recordings);
        Pair(arguments, "-ipc").ShouldBe(stub.Socket);
        Pair(arguments, "-write-first-frame-ts").ShouldBe("yes");
        arguments.ShouldNotContain("-fm", "the engine's own frame-rate mode");
        arguments.ShouldNotContain("-cr", "the engine's own colour range");
    }

    [Fact]
    public async Task The_defaults_record_the_windows_own_size_at_60_fps_in_H264_at_high_from_the_default_output()
    {
        var arguments = await ArgumentsOfAsync(new CaptureFormat());

        (Pair(arguments, "-f"), Pair(arguments, "-k"), Pair(arguments, "-q"), Pair(arguments, "-a")).ShouldBe(("60", "h264", "high", "default_output"));
        arguments.ShouldNotContain("-s", "native has no size limit");
    }

    [Theory]
    [InlineData(CaptureResolution.P1440, "2560x1440")]
    [InlineData(CaptureResolution.P1080, "1920x1080")]
    [InlineData(CaptureResolution.P720, "1280x720")]
    public async Task A_resolution_is_a_size_limit_on_the_output(CaptureResolution resolution, string limit)
    {
        var arguments = await ArgumentsOfAsync(new CaptureFormat(Resolution: resolution));

        Pair(arguments, "-s").ShouldBe(limit);
    }

    [Fact]
    public async Task A_frame_rate_of_30_reaches_the_engine()
    {
        Pair(await ArgumentsOfAsync(new CaptureFormat(FrameRate: 30)), "-f").ShouldBe("30");
    }

    [Theory]
    [InlineData(VideoCodec.H264, "h264")]
    [InlineData(VideoCodec.Hevc, "hevc")]
    [InlineData(VideoCodec.Av1, "av1")]
    public async Task A_codec_is_asked_for_by_its_plain_name_never_a_vulkan_or_hdr_variant(VideoCodec codec, string name)
    {
        Pair(await ArgumentsOfAsync(new CaptureFormat(Codec: codec)), "-k").ShouldBe(name);
    }

    [Theory]
    [InlineData(CaptureQuality.Medium, "medium")]
    [InlineData(CaptureQuality.High, "high")]
    [InlineData(CaptureQuality.VeryHigh, "very_high")]
    [InlineData(CaptureQuality.Ultra, "ultra")]
    public async Task A_quality_is_one_of_the_engines_steps(CaptureQuality quality, string step)
    {
        Pair(await ArgumentsOfAsync(new CaptureFormat(Quality: quality)), "-q").ShouldBe(step);
    }

    [Theory]
    [InlineData(SoundSource.Everything, false, "default_output")]
    [InlineData(SoundSource.WorldOfWarcraft, false, "app:World of Warcraft")]
    [InlineData(SoundSource.Everything, true, "default_output|default_input")]
    [InlineData(SoundSource.WorldOfWarcraft, true, "app:World of Warcraft|default_input")]
    public async Task Sound_is_one_mixed_track_of_the_chosen_source_and_the_microphone_when_it_is_on(SoundSource sound, bool microphone, string track)
    {
        var arguments = await ArgumentsOfAsync(new CaptureFormat(Sound: sound, Microphone: microphone));

        Pair(arguments, "-a").ShouldBe(track);
        arguments.Count(argument => argument == "-a").ShouldBe(1, "one track");
    }

    [Fact]
    public async Task An_engine_that_ends_on_its_own_before_a_frame_with_a_saved_permission_is_rejected_by_what_it_was_given()
    {
        var stub = Stub(new CaptureFormat(Codec: VideoCodec.Av1), Lines(0.05, "gsr error: av1 is not supported"), ("exit_code", 1));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        var start = await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>().Rejected.ShouldBeTrue();
    }

    [Fact]
    public async Task An_engine_that_ends_while_the_picker_is_expected_was_not_rejected_by_what_it_was_given()
    {
        var stub = Stub(Lines(0.05, "gsr error: the user cancelled"), ("exit_code", 1));
        await using var engine = new Engine(this);

        var start = await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>().Rejected.ShouldBeFalse();
    }

    [Fact]
    public async Task An_engine_that_shows_no_frame_in_time_was_not_rejected_by_what_it_was_given()
    {
        var stub = Stub(Lines());
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        var start = await StartWhileAdvancingAsync(engine.Value, stub.Settings, TimeSpan.FromSeconds(1));

        start.ShouldBeOfType<CaptureStart.Failed>().Rejected.ShouldBeFalse();
    }

    // The arguments the stand-in was launched with for a format.
    private async Task<string[]> ArgumentsOfAsync(CaptureFormat format)
    {
        var stub = Stub(format, Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        (await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Running>();
        return File.ReadAllLines(Path.Combine(stub.Folder, "argv.txt"));
    }

    [Fact]
    public async Task A_recording_is_started_and_stopped_over_the_socket_and_its_file_is_named_by_the_Run()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        var run = RunId.New(TimeProvider.System);
        var before = DateTimeOffset.UtcNow;

        var started = (await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingStart.Started>();
        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();

        started.FirstFrameAt.ShouldNotBeNull().ShouldBeInRange(before, DateTimeOffset.UtcNow.AddSeconds(1));
        ended.FileName.ShouldBe(run.Value + ".mp4");
        ended.FirstFrameAt.ShouldBe(started.FirstFrameAt);
        ended.EndedEarly.ShouldBeNull();
        File.Exists(Path.Combine(stub.Recordings, ended.FileName)).ShouldBeTrue();
        Directory.GetFiles(stub.Recordings).ShouldBe([Path.Combine(stub.Recordings, ended.FileName)], "no engine-named file and no first-frame file is left");
        File.ReadAllLines(Path.Combine(stub.Folder, "commands.txt")).ShouldBe(["start-replay-recording", "stop-replay-recording"]);
    }

    [Fact]
    public async Task A_start_answer_without_the_file_is_found_by_what_the_engine_wrote()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")), ("start_reply_path", false));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        var run = RunId.New(TimeProvider.System);

        (await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingStart.Started>();
        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();

        ended.FileName.ShouldBe(run.Value + ".mp4");
        ended.FirstFrameAt.ShouldNotBeNull("the first-frame file is read at the end when it wasn't at the start");
    }

    [Fact]
    public async Task Stopping_the_engine_asks_it_over_the_socket_and_it_ends()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        await engine.Value.StopAsync(TestContext.Current.CancellationToken);

        engine.Value.IsRunning.ShouldBeFalse();
        File.ReadAllLines(Path.Combine(stub.Folder, "commands.txt")).ShouldBe(["stop"]);
    }

    [Fact]
    public async Task An_engine_that_never_shows_a_frame_fails_after_10_seconds_and_is_ended()
    {
        var stub = Stub(Lines());
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        var start = await StartWhileAdvancingAsync(engine.Value, stub.Settings, TimeSpan.FromSeconds(1));

        start.ShouldBeOfType<CaptureStart.Failed>().Reason.ShouldContain("no frame within 10 s");
        engine.Value.IsRunning.ShouldBeFalse();
        _log.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("showed no frame-rate line within 10 s", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_engine_that_ends_before_a_frame_fails_with_its_exit_code()
    {
        var stub = Stub(Lines(0.05, "gsr error: something went wrong"), ("exit_code", 1));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        var start = await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>().Reason.ShouldContain("exit code 1");
        engine.Value.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task A_cancelled_picker_is_an_engine_that_ended_before_a_frame_and_waits_for_no_limit_until_it_does()
    {
        var stub = Stub(Lines(1.0, "gsr warning: the portal request was cancelled"), ("exit_code", 60));
        await using var engine = new Engine(this); // no token file: the picker is expected, so there is no 10 s limit

        var starting = engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(5));
        var start = await starting;

        start.ShouldBeOfType<CaptureStart.Failed>().Reason.ShouldContain("exit code 60");
    }

    [Fact]
    public async Task A_cancelled_picker_leaves_the_engine_declined_and_stopping_it_clears_that()
    {
        var stub = Stub(Lines(0.3, "gsr warning: the portal request was cancelled"), ("exit_code", 60));
        await using var engine = new Engine(this); // no token file: the picker is expected
        var states = new List<CaptureState>();
        engine.Value.StateChanged += (_, _) => states.Add(engine.Value.State);

        (await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Failed>();

        engine.Value.State.ShouldBe(CaptureState.Declined);
        states.ShouldBe([CaptureState.PickerWaiting, CaptureState.Declined]);

        await engine.Value.StopAsync(TestContext.Current.CancellationToken);

        engine.Value.State.ShouldBe(CaptureState.Idle);
    }

    [Fact]
    public async Task An_engine_that_crashes_while_the_picker_is_expected_is_not_declined()
    {
        var stub = Stub(Lines(0.3, "gsr error: something went wrong"), ("exit_code", 1));
        await using var engine = new Engine(this); // no token file: the picker is expected

        (await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Failed>();

        engine.Value.State.ShouldBe(CaptureState.Idle, "only the picker's own cancel exit code (60) is a decline: a crash is not something the user declined");
    }

    [Fact]
    public async Task A_stop_straight_after_a_cancelled_picker_is_not_undone_by_the_decline()
    {
        var host = new ScriptedChildProcessHost { OnStart = process => process.Exit(GpuScreenRecorderEngine.PickerCancelledExitCode) };
        var engine = new GpuScreenRecorderEngine(host, _time, _log);
        var stub = Stub(Lines()); // no token file: the picker is expected

        (await engine.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Failed>();
        await engine.StopAsync(TestContext.Current.CancellationToken); // the game closed
        await Task.Delay(200, TestContext.Current.CancellationToken);

        engine.State.ShouldBe(CaptureState.Idle, "the game is closed: a decline reported after the stop would leave a red row with nothing to try again");
    }

    [Fact]
    public async Task A_refused_saved_permission_waits_for_the_picker_and_then_the_engine_runs()
    {
        var stub = Stub(Lines(0.05, Transcript("picker-retry.txt")).Concat(Lines(1.5, Transcript("frames.txt"))).ToArray());
        await using var engine = new Engine(this);
        SaveToken(stub, "stale");
        var states = new List<CaptureState>();
        engine.Value.StateChanged += (_, _) => states.Add(engine.Value.State);

        var starting = engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        await HarnessUntilAsync(() => engine.Value.State == CaptureState.PickerWaiting);
        (await starting).ShouldBeOfType<CaptureStart.Running>();

        engine.Value.State.ShouldBe(CaptureState.Running);
        states.ShouldBe([CaptureState.PickerWaiting, CaptureState.Running]);
    }

    [Fact]
    public async Task A_saved_permission_goes_straight_to_running_with_no_waiting_for_the_picker()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        var states = new List<CaptureState>();
        engine.Value.StateChanged += (_, _) => states.Add(engine.Value.State);

        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        states.ShouldBe([CaptureState.Running]);
    }

    [Fact]
    public async Task An_engine_that_ends_after_running_is_idle_and_not_declined()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")), ("exit_code", 1));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");

        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        await HarnessUntilAsync(() => engine.Value.State == CaptureState.Idle);

        engine.Value.State.ShouldBe(CaptureState.Idle);
    }

    [Fact]
    public async Task While_the_picker_is_expected_there_is_no_10_second_limit()
    {
        var stub = Stub(Lines(1.0, Transcript("frames.txt")));
        await using var engine = new Engine(this); // no token file

        var starting = engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMinutes(5));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        starting.IsCompleted.ShouldBeFalse("the picker can wait for the user as long as it takes");

        (await starting).ShouldBeOfType<CaptureStart.Running>();
    }

    [Fact]
    public async Task A_refused_saved_permission_lifts_the_limit_when_the_engine_says_it_is_retrying_without_it()
    {
        var stub = Stub(Lines(0.05, Transcript("picker-retry.txt")).Concat(Lines(1.5, Transcript("frames.txt"))).ToArray());
        await using var engine = new Engine(this);
        SaveToken(stub, "stale");

        var starting = engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        await HarnessUntilAsync(() => _log.Collector.GetSnapshot().Any(record => record.Message.Contains("picker is expected", StringComparison.Ordinal)));
        _time.Advance(TimeSpan.FromMinutes(5));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        starting.IsCompleted.ShouldBeFalse();

        (await starting).ShouldBeOfType<CaptureStart.Running>();
    }

    [Fact]
    public async Task An_engine_that_dies_during_a_recording_leaves_the_file_marked_as_ended_early()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")), ("die_after_start_recording", 139));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        var run = RunId.New(TimeProvider.System);
        await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken);
        await HarnessUntilAsync(() => !engine.Value.IsRunning);

        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();

        ended.EndedEarly.ShouldNotBeNull().ShouldContain("exit code 139");
        File.Exists(Path.Combine(stub.Recordings, run.Value + ".mp4")).ShouldBeTrue();
    }

    [Fact]
    public async Task An_engine_that_goes_quiet_during_a_recording_is_stopped_after_10_seconds_and_its_file_is_kept_as_ended_early()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt"))); // alive, serving its socket, and silent after its frames
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);
        var run = RunId.New(TimeProvider.System);
        await engine.Value.StartRecordingAsync(run, TestContext.Current.CancellationToken);

        await AdvanceUntilAsync(() => !engine.Value.IsRunning);

        engine.Value.State.ShouldBe(CaptureState.Idle);
        File.ReadAllLines(Path.Combine(stub.Folder, "commands.txt")).ShouldContain("stop", "stopping it is what finalises the video");
        var ended = (await engine.Value.StopRecordingAsync(run, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureRecordingEnd.Saved>();
        ended.EndedEarly.ShouldNotBeNull().ShouldContain("no frame-rate line for 10 s");
        File.Exists(Path.Combine(stub.Recordings, run.Value + ".mp4")).ShouldBeTrue();
    }

    [Fact]
    public async Task Every_frame_rate_line_starts_the_10_seconds_again()
    {
        var stub = Stub(Lines());
        var frame = Transcript("frames.txt")[2];
        var host = new ScriptedChildProcessHost { OnStart = process => process.Print(frame) };
        var engine = new GpuScreenRecorderEngine(host, _time, _log);
        SaveToken(stub, "saved");
        (await engine.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Running>();
        var process = host.Processes.ShouldHaveSingleItem();

        _time.Advance(TimeSpan.FromSeconds(9));
        process.Print(frame);
        await HarnessUntilAsync(() => FrameRateLines() == 2);
        _time.Advance(TimeSpan.FromSeconds(9));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        engine.IsRunning.ShouldBeTrue("nine seconds since the last line is not a stall");
        process.Killed.ShouldBeFalse();

        await AdvanceUntilAsync(() => !engine.IsRunning);

        process.Killed.ShouldBeTrue("a stalled program that does not answer the stop is ended");
        engine.State.ShouldBe(CaptureState.Idle);
    }

    [Fact]
    public async Task Stopping_the_engine_is_not_a_stall()
    {
        var stub = Stub(Lines(0.05, Transcript("frames.txt")));
        await using var engine = new Engine(this);
        SaveToken(stub, "saved");
        await engine.Value.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        await engine.Value.StopAsync(TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(30));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        File.ReadAllLines(Path.Combine(stub.Folder, "commands.txt")).ShouldBe(["stop"]);
        _log.Collector.GetSnapshot().ShouldNotContain(record => record.Message.Contains("printed no frame-rate line", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_engine_that_ends_just_after_its_first_frame_is_not_reported_as_running()
    {
        var stub = Stub(Lines());
        var host = new ScriptedChildProcessHost
        {
            OnStart = process =>
            {
                process.Print(Transcript("frames.txt")[2]);
                process.Exit(5);
            },
        };
        var engine = new GpuScreenRecorderEngine(host, _time, _log);
        SaveToken(stub, "saved");

        var start = await engine.StartAsync(stub.Settings, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>().Reason.ShouldContain("exit code 5");
        engine.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stop_that_is_cancelled_still_ends_the_engine()
    {
        var stub = Stub(Lines());
        var host = new ScriptedChildProcessHost { OnStart = process => process.Print(Transcript("frames.txt")[2]) };
        var engine = new GpuScreenRecorderEngine(host, _time, _log);
        SaveToken(stub, "saved");
        (await engine.StartAsync(stub.Settings, TestContext.Current.CancellationToken)).ShouldBeOfType<CaptureStart.Running>();

        // The socket accepts and never answers, so the stop is waiting for an answer when it is cancelled.
        using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(stub.Socket));
        listener.Listen(1);
        using var cancel = new CancellationTokenSource();
        var stopping = engine.StopAsync(cancel.Token);
        using var accepted = await listener.AcceptAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        var process = host.Processes.ShouldHaveSingleItem();
        process.Killed.ShouldBeTrue("a stop that was cancelled must not leave the program running with nothing tracking it");
        process.Disposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_recording_cannot_begin_while_the_engine_is_not_running()
    {
        var stub = Stub(Lines());
        await using var engine = new Engine(this);

        var started = await engine.Value.StartRecordingAsync(RunId.New(TimeProvider.System), TestContext.Current.CancellationToken);

        started.ShouldBeOfType<CaptureRecordingStart.Failed>();
        _ = stub;
    }

    [Fact]
    public async Task A_program_that_is_not_there_is_a_failed_start()
    {
        var stub = Stub(Lines());
        await using var engine = new Engine(this);

        var start = await engine.Value.StartAsync(stub.Settings with { Program = Path.Combine(_work, "missing") }, TestContext.Current.CancellationToken);

        start.ShouldBeOfType<CaptureStart.Failed>();
    }

    private async Task<CaptureStart> StartWhileAdvancingAsync(GpuScreenRecorderEngine engine, CaptureSettings settings, TimeSpan step)
    {
        var starting = engine.StartAsync(settings, TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!starting.IsCompleted && DateTime.UtcNow < deadline)
        {
            _time.Advance(step);
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        return await starting;
    }

    private int FrameRateLines() => _log.Collector.GetSnapshot().Count(record => record.Message.StartsWith("Capture frame rate", StringComparison.Ordinal));

    // Moves the fake clock a second at a time, with real time for the engine's own threads in between, until the condition holds.
    private async Task AdvanceUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Gave up waiting.");
            }

            _time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static async Task HarnessUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Gave up waiting.");
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static void SaveToken(StubRun stub, string token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stub.Token)!);
        File.WriteAllText(stub.Token, token);
    }

    private static string Pair(string[] arguments, string name) => arguments[Array.IndexOf(arguments, name) + 1];

    private static string[] Transcript(string name) => File.ReadAllLines(Path.Combine(Fixtures, "gpu-screen-recorder", name));

    private static object[] Lines(double delay, params string[] texts) => [.. texts.Select(text => new { delay, text, stream = "stderr" })];

    private static object[] Lines() => [];

    // A copy of the stand-in in its own folder, with the scenario beside it, and the settings that run it.
    private StubRun Stub(object[] lines, params (string Key, object Value)[] more) => Stub(new CaptureFormat(), lines, more);

    private StubRun Stub(CaptureFormat format, object[] lines, params (string Key, object Value)[] more)
    {
        var folder = Path.Combine(_work, "stub");
        Directory.CreateDirectory(folder);
        var program = Path.Combine(folder, "stub.py");
        File.Copy(Path.Combine(Fixtures, "gpu-screen-recorder", "stub.py"), program, overwrite: true);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var scenario = new Dictionary<string, object> { ["lines"] = lines, ["clip"] = Path.Combine(Fixtures, "footage", "clip-30fps-2s-sound.mp4") };
        foreach (var (key, value) in more)
        {
            scenario[key] = value;
        }

        File.WriteAllText(Path.Combine(folder, "scenario.json"), JsonSerializer.Serialize(scenario));
        var recordings = Path.Combine(_work, "recordings");
        var token = Path.Combine(_work, "data", "capture", "portal-token");
        var socket = Path.Combine(_work, "gsr.sock");
        return new StubRun(folder, recordings, token, socket, new CaptureSettings(program, recordings, token, socket, format));
    }

    private sealed record StubRun(string Folder, string Recordings, string Token, string Socket, CaptureSettings Settings);

    private sealed class Engine : IAsyncDisposable
    {
        public Engine(GpuScreenRecorderEngineTests owner) =>
            Value = new GpuScreenRecorderEngine(new SystemChildProcessHost(NullLogger<SystemChildProcessHost>.Instance), owner._time, owner._log);

        public GpuScreenRecorderEngine Value { get; }

        public async ValueTask DisposeAsync() => await Value.StopAsync(CancellationToken.None);
    }
}
