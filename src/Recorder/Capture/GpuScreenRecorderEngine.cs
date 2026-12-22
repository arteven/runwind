using System.ComponentModel;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;
using Runwind.Core.Runs;

namespace Runwind.Recorder.Capture;

/// <summary>
/// The capture engine on Linux: gpu-screen-recorder, run as a child process in replay mode with portal window capture, and
/// driven over its control socket. A recording is <c>start-replay-recording</c> to <c>stop-replay-recording</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Fixed: hybrid MP4, one mixed Opus track, constant-quality bitrate, the engine's own colour range and frame-rate mode, and the cursor always recorded. The rest, the <see cref="CaptureFormat"/>, is the user's, and is set for as long as the engine runs.</item>
/// <item>It counts as running only after its first frame-rate line; 10 s without one is a failure, except while the system's picker is expected (no saved permission, or it said <c>retrying without restore_token</c>).</item>
/// <item>Once running, 10 s without a frame-rate line while the program is alive is a stall: the engine is stopped, which finalises the MP4 it was writing.</item>
/// <item>The permission token is Runwind's own file, never gpu-screen-recorder's.</item>
/// <item>The engine writes a file named after the time; it is renamed to the Run's id once the recording ends, and the engine's first-frame time file is read and removed.</item>
/// </list>
/// </remarks>
public sealed partial class GpuScreenRecorderEngine(IChildProcessHost host, TimeProvider time, ILogger<GpuScreenRecorderEngine> logger) : ICaptureEngine
{
    /// <summary>How long the engine has to show a frame-rate line.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);

    /// <summary>The exit code gpu-screen-recorder ends with when the system's window picker was cancelled. Any other exit before a frame is a failure, not a decline.</summary>
    public const int PickerCancelledExitCode = 60;

    /// <summary>How long a running engine may go without a frame-rate line before it counts as stalled.</summary>
    public static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan SocketTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);
    private const string VideoExtension = ".mp4";

    // One change of the engine at a time.
    private readonly SemaphoreSlim _control = new(1, 1);

    private Session? _session;
    private OpenRecording? _recording;

    public bool IsRunning => _session is { Frames.IsCompletedSuccessfully: true, HasEnded: false };

    public CaptureState State { get; private set; }

    private readonly object _stateLock = new();

    // Counts every launch and every stop, under _stateLock: an end of the program only reports itself when nothing happened since its launch.
    private int _generation;

    public event EventHandler? StateChanged;

    public async Task<CaptureStart> StartAsync(CaptureSettings settings, CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
            if (_session is { HasEnded: false } running)
            {
                return running.Frames.IsCompletedSuccessfully
                    ? new CaptureStart.Running(running.Process.Id)
                    : new CaptureStart.Failed("The capture engine is already starting");
            }

            _session?.Dispose();
            _session = null;
            return await LaunchAsync(settings, cancellationToken);
        }
        finally
        {
            _control.Release();
        }
    }

    public async Task<CaptureRecordingStart> StartRecordingAsync(RunId run, CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
            if (_session is not { HasEnded: false } session || !IsRunning)
            {
                return new CaptureRecordingStart.Failed("Capture is not running");
            }

            var before = ListVideos(session.Settings.RecordingsFolder);
            var reply = await CallAsync(session, "start-replay-recording", cancellationToken);
            if (reply is not { Ok: true })
            {
                logger.LogWarning("gpu-screen-recorder did not start a recording for {RunId}: {Reply}", run, reply?.Describe() ?? "no answer");
                return new CaptureRecordingStart.Failed(reply is null ? "gpu-screen-recorder did not answer" : $"gpu-screen-recorder refused: {reply.Describe()}");
            }

            _recording = new OpenRecording(run, reply.Path, before);
            var firstFrame = _recording.Path is { } path ? await TryReadFirstFrameAsync(path, cancellationToken) : null;
            logger.LogInformation("Capture is recording for Run {RunId}, first frame at {FirstFrameAt}", run, firstFrame);
            return new CaptureRecordingStart.Started(session.Process.Id, firstFrame, _recording.Path is { } written ? Path.GetFileName(written) : null);
        }
        finally
        {
            _control.Release();
        }
    }

    public async Task<CaptureRecordingEnd> StopRecordingAsync(RunId run, CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
            if (_recording is not { } recording || recording.Run != run || _session is not { } session)
            {
                return new CaptureRecordingEnd.Failed("No recording was begun");
            }

            _recording = null;
            string? endedEarly = null;
            string? path = recording.Path;
            if (session.HasEnded)
            {
                if (session.Stalled)
                {
                    endedEarly = $"gpu-screen-recorder showed no frame-rate line for {StallLimit.TotalSeconds:0} s and was stopped";
                    logger.LogWarning("gpu-screen-recorder had ended before Recording {RunId} was stopped, having stalled for {StallSeconds} s", run, StallLimit.TotalSeconds);
                }
                else
                {
                    endedEarly = $"gpu-screen-recorder ended during the key (exit code {session.ExitCode})";
                    logger.LogWarning("gpu-screen-recorder had ended before Recording {RunId} was stopped, with exit code {ExitCode}", run, session.ExitCode);
                }
            }
            else
            {
                var reply = await CallAsync(session, "stop-replay-recording", cancellationToken);
                if (reply is { Ok: true })
                {
                    path = reply.Path ?? path;
                }
                else
                {
                    logger.LogWarning("gpu-screen-recorder did not stop Recording {RunId}: {Reply}", run, reply?.Describe() ?? "no answer");
                    endedEarly = "gpu-screen-recorder did not answer the stop";
                }
            }

            path ??= FindNewVideo(session.Settings.RecordingsFolder, recording.Before);
            if (path is null || !File.Exists(path))
            {
                logger.LogError("The file of Recording {RunId} can't be found in {Folder}", run, session.Settings.RecordingsFolder);
                return new CaptureRecordingEnd.Failed("The recording's file can't be found");
            }

            var firstFrame = await TryReadFirstFrameAsync(path, cancellationToken, remove: true);
            var name = run.Value + VideoExtension;
            File.Move(path, Path.Combine(session.Settings.RecordingsFolder, name), overwrite: true);
            logger.LogInformation("Recording {RunId} saved as {File}, first frame at {FirstFrameAt}", run, name, firstFrame);
            return new CaptureRecordingEnd.Saved(name, firstFrame, endedEarly);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The file of Recording {RunId} could not be kept", run);
            return new CaptureRecordingEnd.Failed("The recording's file could not be kept");
        }
        finally
        {
            _control.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
            // From here no earlier end of the program may report itself: the stop is the last word.
            lock (_stateLock)
            {
                _generation++;
            }

            if (_session is not { } session)
            {
                // Stopping is what clears a decline: the game closed or the engine is started afresh.
                SetState(CaptureState.Idle);
                return;
            }

            _session = null;
            session.StopRequested = true;
            try
            {
                if (!session.HasEnded)
                {
                    // Asked politely first: a recording being made is finished by the engine itself.
                    await CallAsync(session, "stop", cancellationToken);
                    await Task.WhenAny(session.Process.Exited, Task.Delay(StopTimeout, time, CancellationToken.None));
                    if (!session.HasEnded)
                    {
                        logger.LogWarning("gpu-screen-recorder did not stop when asked: ending it");
                        session.Process.Kill();
                        await session.Process.Exited;
                    }
                }

                logger.LogInformation("The capture engine stopped");
            }
            finally
            {
                // Even when the stop was cancelled: nothing tracks the program any more.
                if (!session.HasEnded)
                {
                    logger.LogWarning("The stop of gpu-screen-recorder did not finish: ending it");
                    session.Process.Kill();
                }

                session.Dispose();
                SetState(CaptureState.Idle);
            }
        }
        finally
        {
            _control.Release();
        }
    }

    // Called from the caller's thread and from the engine's output thread. Raised under the lock, so that listeners hear every change, in order.
    private void SetState(CaptureState state)
    {
        lock (_stateLock)
        {
            if (State == state)
            {
                return;
            }

            State = state;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task<CaptureStart> LaunchAsync(CaptureSettings settings, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(settings.RecordingsFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(settings.TokenFile) ?? ".");
        File.Delete(settings.SocketFile);
        var pickerExpected = !File.Exists(settings.TokenFile);
        var arguments = ArgumentsOf(settings);
        logger.LogInformation("Starting gpu-screen-recorder {Program} for {Folder} as {Format}, {Picker}", settings.Program, settings.RecordingsFolder, settings.Format, pickerExpected ? "the picker is expected (no saved permission)" : "with its saved permission");
        IChildProcess process;
        try
        {
            process = host.Start(settings.Program, arguments);
        }
        catch (Win32Exception ex)
        {
            logger.LogError(ex, "gpu-screen-recorder could not be started from {Program}", settings.Program);
            return new CaptureStart.Failed("gpu-screen-recorder could not be started");
        }

        var session = new Session(process, settings, pickerExpected, logger, time);
        lock (_stateLock)
        {
            session.Generation = ++_generation;
        }

        _session = session;
        session.PickerExpectedRaised += () => SetState(CaptureState.PickerWaiting);
        session.FramesShown += () =>
        {
            SetState(CaptureState.Running);
            _ = WatchForStallAsync(session);
        };
        SetState(pickerExpected ? CaptureState.PickerWaiting : CaptureState.Idle);
        session.Pump = Task.Run(() => session.PumpAsync(CancellationToken.None), CancellationToken.None);
        _ = ObserveEndAsync(session);
        try
        {
            return await WaitForFramesAsync(session, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            session.StopRequested = true;
            session.Process.Kill();
            _session = null;
            session.Dispose();
            SetState(CaptureState.Idle);
            throw;
        }
    }

    // The settings that are not the user's are fixed: hybrid MP4, one Opus track, constant-quality bitrate, the engine's own colour range and
    // frame-rate mode, and the cursor always recorded. The user's are the format: size, frame rate, codec, quality and sound.
    private static List<string> ArgumentsOf(CaptureSettings settings)
    {
        var format = settings.Format;
        List<string> arguments =
        [
            "-w", "portal",
            "-restore-portal-session", "yes",
            "-portal-session-token-filepath", settings.TokenFile,
            "-f", format.FrameRate.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-k", CodecName(format.Codec),
            "-c", "mp4",
            "-bm", "qp",
            "-q", QualityName(format.Quality),
            "-a", AudioOf(format),
            "-cursor", "yes",
            "-r", "5",
            "-o", settings.RecordingsFolder,
            "-ro", settings.RecordingsFolder,
            "-ipc", settings.SocketFile,
            "-write-first-frame-ts", "yes",
        ];

        // Native has no limit; the others are limits on a 16:9 box, which the engine fits the window's aspect into and never scales up to.
        if (LimitOf(format.Resolution) is { } limit)
        {
            arguments.AddRange(["-s", limit]);
        }

        return arguments;
    }

    private static string CodecName(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => "h264",
        VideoCodec.Hevc => "hevc",
        VideoCodec.Av1 => "av1",
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, "No such codec."),
    };

    private static string QualityName(CaptureQuality quality) => quality switch
    {
        CaptureQuality.Medium => "medium",
        CaptureQuality.High => "high",
        CaptureQuality.VeryHigh => "very_high",
        CaptureQuality.Ultra => "ultra",
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, "No such quality."),
    };

    private static string? LimitOf(CaptureResolution resolution) => resolution switch
    {
        CaptureResolution.Native => null,
        CaptureResolution.P1440 => "2560x1440",
        CaptureResolution.P1080 => "1920x1080",
        CaptureResolution.P720 => "1280x720",
        _ => throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "No such resolution."),
    };

    // One mixed track: the sources are joined with a bar.
    private static string AudioOf(CaptureFormat format)
    {
        var sound = format.Sound switch
        {
            SoundSource.Everything => "default_output",
            SoundSource.WorldOfWarcraft => "app:World of Warcraft",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format.Sound, "No such sound source."),
        };
        return format.Microphone ? sound + "|default_input" : sound;
    }

    // Nothing awaits the end of the program, so a fault in reading its end is logged here.
    private async Task ObserveEndAsync(Session session)
    {
        try
        {
            await EndOfAsync(session);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The end of gpu-screen-recorder could not be followed");
        }
    }

    // When the program ends by itself: with the picker expected, no frame ever and the picker's cancel exit code, the picker was cancelled;
    // otherwise it is idle again (a crash is the failure handling's to show, not a decline).
    private async Task EndOfAsync(Session session)
    {
        var code = await session.Process.Exited;
        await session.Pump!;
        // Checked and set together with a stop: one that came after the launch has the last word.
        lock (_stateLock)
        {
            if (session.StopRequested || session.Generation != _generation)
            {
                return;
            }

            var declined = session.PickerExpected && !session.Frames.IsCompletedSuccessfully && code == PickerCancelledExitCode;
            SetState(declined ? CaptureState.Declined : CaptureState.Idle);
        }
    }

    // From the first frame-rate line on, a program that is alive but prints none for the stall limit is stopped, which finalises its MP4.
    // Its end is then seen like a crash: the state goes idle and a recording stopped later says it ended early.
    private async Task WatchForStallAsync(Session session)
    {
        try
        {
            var lifetime = session.Lifetime.Token;
            while (!session.HasEnded && !session.StopRequested && !lifetime.IsCancellationRequested)
            {
                var left = StallLimit - time.GetElapsedTime(session.LastFrame);
                if (left <= TimeSpan.Zero)
                {
                    await EndStalledAsync(session);
                    return;
                }

                await Task.WhenAny(Task.Delay(left, time, lifetime), session.Process.Exited);
            }
        }
        catch (Exception ex)
        {
            // The edge of a background task: nothing awaits it.
            logger.LogError(ex, "Watching gpu-screen-recorder for a stall failed");
        }
    }

    private async Task EndStalledAsync(Session session)
    {
        logger.LogWarning("gpu-screen-recorder printed no frame-rate line for {Seconds} s: stopping it to finish its video", StallLimit.TotalSeconds);
        session.Stalled = true;
        await CallAsync(session, "stop", CancellationToken.None);
        await Task.WhenAny(session.Process.Exited, Task.Delay(StopTimeout, time, CancellationToken.None));
        if (!session.HasEnded && !session.StopRequested)
        {
            logger.LogWarning("The stalled gpu-screen-recorder did not stop when asked: ending it");
            session.Process.Kill();
            await session.Process.Exited;
        }
    }

    // Running means frames: an open socket means nothing.
    private async Task<CaptureStart> WaitForFramesAsync(Session session, CancellationToken cancellationToken)
    {
        var began = time.GetTimestamp();
        while (true)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var remaining = StartLimit - time.GetElapsedTime(began);
            var limit = session.PickerExpected ? Task.Delay(Timeout.Infinite, wait.Token) : Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, time, wait.Token);
            var finished = await Task.WhenAny(session.Frames, session.Process.Exited, session.PickerExpectedChanged.Task, limit);
            await wait.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (finished == session.Frames && !session.HasEnded)
            {
                logger.LogInformation("Capture is running: the first frame-rate line came {Seconds:0.0} s after launch", time.GetElapsedTime(began).TotalSeconds);
                return new CaptureStart.Running(session.Process.Id);
            }

            if (session.HasEnded)
            {
                // Frames or not, a program that has ended is not running.
                var code = await session.Process.Exited;
                await session.Pump!;
                logger.LogWarning("gpu-screen-recorder ended with exit code {ExitCode} {When}", code, session.Frames.IsCompletedSuccessfully ? "right after its first frame" : "before it captured a frame");
                _session = null;
                session.Dispose();
                // Ended on its own before any frame, with the picker never in it: what it was asked to record with is the likely cause.
                var rejected = !session.Frames.IsCompletedSuccessfully && !session.PickerExpected && !session.StopRequested;
                return new CaptureStart.Failed($"gpu-screen-recorder ended {(session.Frames.IsCompletedSuccessfully ? "right after its first frame" : "before it captured a frame")} (exit code {code})", rejected);
            }

            if (finished == session.PickerExpectedChanged.Task)
            {
                session.PickerExpectedChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                continue;
            }

            logger.LogWarning("gpu-screen-recorder showed no frame-rate line within {Seconds} s: ending it", StartLimit.TotalSeconds);
            session.StopRequested = true;
            session.Process.Kill();
            _session = null;
            session.Dispose();
            return new CaptureStart.Failed($"gpu-screen-recorder showed no frame within {StartLimit.TotalSeconds:0} s");
        }
    }

    private async Task<Reply?> CallAsync(Session session, string name, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(SocketTimeout, time);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(session.Settings.SocketFile), limit.Token);
            var id = session.NextRequest();
            await socket.SendAsync(Encoding.UTF8.GetBytes($"{{\"id\":{id},\"name\":\"{name}\"}}\n"), limit.Token);
            var buffer = new byte[4096];
            var text = new StringBuilder();
            while (!text.ToString().Contains('\n', StringComparison.Ordinal))
            {
                var read = await socket.ReceiveAsync(buffer, limit.Token);
                if (read == 0)
                {
                    break;
                }

                text.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }

            var reply = Reply.Parse(text.ToString(), logger);
            logger.LogDebug("gpu-screen-recorder answered {Name}: {Reply}", name, reply?.Describe() ?? "(nothing readable)");
            return reply;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Asking gpu-screen-recorder {Name} over its socket failed", name);
            return null;
        }
    }

    // The engine writes its first-frame time a moment after the request, so a recording just begun is asked again a few times.
    private async Task<DateTimeOffset?> TryReadFirstFrameAsync(string video, CancellationToken cancellationToken, bool remove = false)
    {
        var candidates = new[] { video + ".ts", Path.ChangeExtension(video, ".ts") };
        for (var attempt = 0; attempt < 5; attempt++)
        {
            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate))
                {
                    continue;
                }

                var clock = FirstFrameClock.Parse(await File.ReadAllTextAsync(candidate, cancellationToken));
                if (clock is not null)
                {
                    if (remove)
                    {
                        File.Delete(candidate);
                    }

                    return clock;
                }
            }

            if (remove)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), time, cancellationToken);
        }

        logger.LogWarning("No first-frame time was found beside {Video}", Path.GetFileName(video));
        return null;
    }

    private static HashSet<string> ListVideos(string folder) =>
        Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*" + VideoExtension)] : [];

    private static string? FindNewVideo(string folder, HashSet<string> before) =>
        ListVideos(folder).Where(file => !before.Contains(file)).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    [GeneratedRegex(@"\bfps\b\D*(?<rate>\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex FrameRateLine();

    private sealed record OpenRecording(RunId Run, string? Path, HashSet<string> Before);

    // One launch of gpu-screen-recorder and what its output has shown.
    private sealed class Session(IChildProcess process, CaptureSettings settings, bool pickerExpected, ILogger logger, TimeProvider time) : IDisposable
    {
        private readonly TaskCompletionSource _frames = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long _lastFrame = time.GetTimestamp();

        public IChildProcess Process { get; } = process;

        public CaptureSettings Settings { get; } = settings;

        public bool PickerExpected { get; private set; } = pickerExpected;

        public TaskCompletionSource PickerExpectedChanged { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Frames => _frames.Task;

        public event Action? PickerExpectedRaised;

        public event Action? FramesShown;

        public Task? Pump { get; set; }

        public int Generation { get; set; }

        public bool StopRequested { get; set; }

        private int _lastRequest;

        /// <summary>The next request's id. The stall watcher and the key's end both call, from their own threads.</summary>
        public int NextRequest() => Interlocked.Increment(ref _lastRequest);

        /// <summary>True when the program was stopped because it showed no frame for the stall limit.</summary>
        public bool Stalled { get; set; }

        /// <summary>The time provider's timestamp of the latest frame-rate line (of the launch, before one).</summary>
        public long LastFrame => Volatile.Read(ref _lastFrame);

        /// <summary>Cancelled when the session is let go, so that what watches it ends.</summary>
        public CancellationTokenSource Lifetime { get; } = new();

        public bool HasEnded => Process.Exited.IsCompleted;

        public int ExitCode => Process.Exited.IsCompletedSuccessfully ? Process.Exited.Result : -1;

        public async Task PumpAsync(CancellationToken cancellationToken)
        {
            await foreach (var line in Process.Output.ReadAllAsync(cancellationToken))
            {
                logger.LogDebug("gpu-screen-recorder: {Line}", line);
                if (line.Contains("retrying without restore_token", StringComparison.OrdinalIgnoreCase) && !PickerExpected)
                {
                    PickerExpected = true;
                    logger.LogInformation("gpu-screen-recorder said it is retrying without restore_token: the picker is expected");
                    PickerExpectedRaised?.Invoke();
                    PickerExpectedChanged.TrySetResult();
                }

                if (FrameRateLine().Match(line) is { Success: true } frame)
                {
                    // Every one is logged: the smoke run reads their gaps to tell whether capture kept going while the game was hidden.
                    logger.LogDebug("Capture frame rate: {FrameRate}", frame.Groups["rate"].Value);
                    Volatile.Write(ref _lastFrame, time.GetTimestamp());
                    // The first one only (this is the one output thread), and told before the start is answered, so the answer never outruns the state.
                    if (!_frames.Task.IsCompleted)
                    {
                        FramesShown?.Invoke();
                        _frames.TrySetResult();
                    }
                }
            }
        }

        public void Dispose()
        {
            Lifetime.Cancel();
            Lifetime.Dispose();
            Process.Dispose();
        }
    }

    private sealed record Reply(bool Ok, string? Path, string? Result)
    {
        public string Describe() => Result ?? "(no result)";

        public static Reply? Parse(string text, ILogger logger)
        {
            try
            {
                using var document = JsonDocument.Parse(text.Trim());
                var root = document.RootElement;
                var result = root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
                var data = root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                return new Reply(result == "ok", data, result);
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "gpu-screen-recorder's answer could not be read: {Text}", text.Trim());
                return null;
            }
        }
    }
}
