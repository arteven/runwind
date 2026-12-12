using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.Playback.Mpv;

/// <summary>
/// The Footage player on libmpv. libmpv is loaded the first time something needs it, so the app starts
/// and works without it: until then, and if it is missing, every command returns
/// <see cref="FootagePlayerResult.PlayerUnavailable"/>.
/// </summary>
/// <remarks>
/// <para>
/// Seeks are exact (<c>hr-seek</c>, no frame drop, and a demuxer offset so that a stream lands on the
/// frame and not on the next keyframe). A command finishes when mpv reports that playback restarted, and the
/// position it returns is read then: mpv's property updates are coalesced and lag behind.
/// </para>
/// <para>
/// mpv warnings and errors are forwarded to the log, with web addresses cut down to their host.
/// </para>
/// </remarks>
public sealed class MpvFootagePlayer : IFootagePlayer
{
    private const ulong TimePosId = 1;
    private const ulong DurationId = 2;
    private const ulong PauseId = 3;

    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SeekTimeout = TimeSpan.FromSeconds(15);

    private readonly MpvPlayerOptions _options;
    private readonly ILogger<MpvFootagePlayer> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly object _initGate = new();
    private readonly SemaphoreSlim _commandGate = new(1, 1);

    private nint _handle;
    private Thread? _eventThread;
    private volatile bool _stopping;
    private bool _disposed;

    private long _positionMs;
    private long _durationMs = -1;
    private volatile bool _paused = true;
    private volatile bool _hasMedia;
    private volatile PendingCommand? _pending;
    private int _renderContexts;

    public MpvFootagePlayer(MpvPlayerOptions options, ILogger<MpvFootagePlayer> logger, TimeProvider timeProvider)
    {
        _options = options;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    public FootageTime Position => new(Interlocked.Read(ref _positionMs));

    public FootageTime? Duration => Interlocked.Read(ref _durationMs) is var ms and >= 0 ? new FootageTime(ms) : null;

    public bool IsPlaying => _hasMedia && !_paused;

    public event EventHandler? StateChanged;

    public event EventHandler<MediaFailedEventArgs>? MediaFailed;

    public async Task<FootagePlayerResult> OpenAsync(FootageSource source, CancellationToken cancellationToken)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        var (target, description) = source switch
        {
            FootageSource.LocalFile file => (file.Path, $"file {Path.GetFileName(file.Path)}"),
            FootageSource.Stream stream => (stream.Address.AbsoluteUri, $"stream from {stream.Address.Host}"),
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown Footage source."),
        };

        var result = await RunAsync(
            PendingKind.Open,
            () =>
            {
                _hasMedia = false;
                Interlocked.Exchange(ref _positionMs, 0);
                Interlocked.Exchange(ref _durationMs, -1);
                MpvNative.mpv_set_property_string(_handle, "pause", "yes");
                return MpvNative.Command(_handle, "loadfile", target, "replace");
            },
            OpenTimeout,
            "open",
            needsMedia: false,
            cancellationToken);

        if (result is FootagePlayerResult.Done)
        {
            _hasMedia = true;
            _logger.LogInformation("Opened Footage {Source}", description);
        }
        else
        {
            _logger.LogWarning("Could not open Footage {Source}: {Outcome}", description, result);
        }

        return result;
    }

    public Task<FootagePlayerResult> PlayAsync(CancellationToken cancellationToken) => SetPausedAsync(false, cancellationToken);

    public Task<FootagePlayerResult> PauseAsync(CancellationToken cancellationToken) => SetPausedAsync(true, cancellationToken);

    public Task<FootagePlayerResult> SeekAsync(FootageTime target, CancellationToken cancellationToken)
    {
        var milliseconds = Math.Max(0, target.Milliseconds);
        if (Duration is { } duration)
        {
            milliseconds = Math.Min(milliseconds, duration.Milliseconds);
        }

        var seconds = (milliseconds / 1000.0).ToString("F3", CultureInfo.InvariantCulture);
        return RunAsync(PendingKind.Seek, () => MpvNative.Command(_handle, "seek", seconds, "absolute+exact"), SeekTimeout, "seek", needsMedia: true, cancellationToken);
    }

    // `seek` mode: the step is one exact seek, so it finishes with a playback restart and never
    // flickers the pause state the way the default (play) mode does.
    public Task<FootagePlayerResult> StepForwardAsync(CancellationToken cancellationToken) =>
        RunAsync(PendingKind.Seek, () => MpvNative.Command(_handle, "frame-step", "1", "seek"), SeekTimeout, "step forward", needsMedia: true, cancellationToken);

    public Task<FootagePlayerResult> StepBackAsync(CancellationToken cancellationToken) =>
        RunAsync(PendingKind.Seek, () => MpvNative.Command(_handle, "frame-back-step"), SeekTimeout, "step back", needsMedia: true, cancellationToken);

    /// <summary>
    /// Makes the render context for a video surface that draws with OpenGL. Call it on the surface's
    /// render thread with its GL context current.
    /// </summary>
    /// <param name="getProcAddress">Looks up an OpenGL function by name in the surface's context.</param>
    /// <param name="x11Display">The X11 display, so that mpv can use VA-API with EGL; 0 when there is none.</param>
    /// <param name="glRenderer">What the GL driver calls itself, for the log.</param>
    public RenderContextResult CreateOpenGlRenderContext(Func<string, nint> getProcAddress, nint x11Display, string? glRenderer)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return new RenderContextResult.Unavailable(unavailable.Reason);
        }

        _logger.LogInformation("Video surface renders with OpenGL on {GlRenderer}", glRenderer ?? "an unknown renderer");
        var opengl = MpvRenderContext.CreateOpenGl(_handle, getProcAddress, x11Display, _logger, () => Interlocked.Decrement(ref _renderContexts));
        CountContext(opengl);
        return opengl;
    }

    /// <summary>Makes the render context for a video surface that draws into a bitmap.</summary>
    public RenderContextResult CreateSoftwareRenderContext()
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return new RenderContextResult.Unavailable(unavailable.Reason);
        }

        // Frames are read back to the CPU, which hardware decoding can't do without copying.
        MpvNative.mpv_set_property_string(_handle, "hwdec", "no");
        _logger.LogInformation("Video surface renders in software");
        var software = MpvRenderContext.CreateSoftware(_handle, _logger, () => Interlocked.Decrement(ref _renderContexts));
        CountContext(software);
        return software;
    }

    /// <summary>
    /// One of mpv's own properties as text, for diagnostics (<c>hwdec-current</c>, <c>video-codec</c>, …).
    /// Null when libmpv is not running or the property has no value.
    /// </summary>
    public unsafe string? ReadProperty(string name)
    {
        if (_handle == 0)
        {
            return null;
        }

        var value = MpvNative.mpv_get_property_string(_handle, name);
        if (value is null)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8((nint)value);
        }
        finally
        {
            MpvNative.mpv_free(value);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_initGate)
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
        }

        if (_handle != 0)
        {
            _stopping = true;
            MpvNative.mpv_wakeup(_handle);
            _eventThread?.Join();
            // Any render context must be disposed first, by the surface that owns it. Destroying mpv under
            // a live one is undefined behaviour in libmpv (a crash), so leaving mpv running is the lesser harm.
            if (Volatile.Read(ref _renderContexts) > 0)
            {
                _logger.LogError("The player was disposed while a video surface still draws with it, so mpv was left running");
            }
            else
            {
                MpvNative.mpv_terminate_destroy(_handle);
            }

            _handle = 0;
        }

        _commandGate.Dispose();
        return ValueTask.CompletedTask;
    }

    private void CountContext(RenderContextResult result)
    {
        if (result is RenderContextResult.Created)
        {
            Interlocked.Increment(ref _renderContexts);
        }
    }

    // Loads libmpv and starts mpv, the first time it is needed. Null means ready.
    private FootagePlayerResult.PlayerUnavailable? EnsureInitialized()
    {
        lock (_initGate)
        {
            if (_disposed)
            {
                return new FootagePlayerResult.PlayerUnavailable("The player was shut down.");
            }

            if (_handle != 0)
            {
                return null;
            }

            if (MpvLibrary.Load(_options.LibraryPath, _options.SearchUsualNames) is MpvLoadResult.Unavailable missing)
            {
                _logger.LogWarning("libmpv is unavailable, so Footage cannot play: {Reason}", missing.Reason);
                return new FootagePlayerResult.PlayerUnavailable(missing.Reason);
            }

            var handle = MpvNative.mpv_create();
            if (handle == 0)
            {
                _logger.LogError("mpv_create failed");
                return new FootagePlayerResult.PlayerUnavailable("libmpv could not create a player.");
            }

            ConfigureOptions(handle);
            var error = MpvNative.mpv_initialize(handle);
            if (error < 0)
            {
                var reason = $"libmpv could not start: {MpvNative.ErrorText(error)}";
                _logger.LogError("mpv_initialize failed: {Reason}", reason);
                MpvNative.mpv_terminate_destroy(handle);
                return new FootagePlayerResult.PlayerUnavailable(reason);
            }

            MpvNative.mpv_request_log_messages(handle, "warn");
            MpvNative.mpv_observe_property(handle, TimePosId, "time-pos", MpvNative.FormatDouble);
            MpvNative.mpv_observe_property(handle, DurationId, "duration", MpvNative.FormatDouble);
            MpvNative.mpv_observe_property(handle, PauseId, "pause", MpvNative.FormatFlag);

            _handle = handle;
            _eventThread = new Thread(EventLoop) { Name = "mpv events", IsBackground = true };
            _eventThread.Start();
            _logger.LogInformation("libmpv started (client API {Version})", FormatVersion(MpvNative.mpv_client_api_version()));
            return null;
        }
    }

    private void ConfigureOptions(nint handle)
    {
        Set(handle, "vo", _options.Output == MpvVideoOutput.Surface ? "libmpv" : "null");
        if (_options.Output == MpvVideoOutput.None)
        {
            Set(handle, "ao", "null");
        }

        // Exact seeks without dropping frames. The demuxer offset makes an exact seek in a stream
        // (HLS) land on the frame instead of the next keyframe: it must reach back over a whole GOP.
        Set(handle, "hr-seek", "yes");
        Set(handle, "hr-seek-framedrop", "no");
        Set(handle, "hr-seek-demuxer-offset", "2.5");

        // Stay on the last frame at the end of the video, and stay alive with nothing loaded.
        Set(handle, "keep-open", "yes");
        Set(handle, "idle", "yes");
        Set(handle, "pause", "yes");
        Set(handle, "hwdec", "auto-safe");

        // The window is Runwind's: mpv draws no controls and reads no keys.
        Set(handle, "osc", "no");
        Set(handle, "input-default-bindings", "no");
        Set(handle, "input-vo-keyboard", "no");
    }

    private void Set(nint handle, string name, string value)
    {
        var error = MpvNative.mpv_set_option_string(handle, name, value);
        if (error < 0)
        {
            _logger.LogWarning("mpv rejected option {Option}={Value}: {Reason}", name, value, MpvNative.ErrorText(error));
        }
    }

    private static string FormatVersion(ulong version) => $"{version >> 16}.{version & 0xFFFF}";

    private async Task<FootagePlayerResult> SetPausedAsync(bool paused, CancellationToken cancellationToken)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_hasMedia)
            {
                return new FootagePlayerResult.NoMedia();
            }

            var error = MpvNative.mpv_set_property_string(_handle, "pause", paused ? "yes" : "no");
            if (error < 0)
            {
                return new FootagePlayerResult.Failed(MpvNative.ErrorText(error));
            }

            // Don't wait for mpv's property event to say so: the caller asked, and expects to see it.
            if (_paused != paused)
            {
                _paused = paused;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            return new FootagePlayerResult.Done(ReadPosition());
        }
        finally
        {
            _commandGate.Release();
        }
    }

    // One command at a time: the next waits until this one has settled.
    private async Task<FootagePlayerResult> RunAsync(
        PendingKind kind, Func<int> issue, TimeSpan timeout, string what, bool needsMedia, CancellationToken cancellationToken)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (needsMedia && !_hasMedia)
            {
                return new FootagePlayerResult.NoMedia();
            }

            var pending = new PendingCommand(kind);
            _pending = pending;
            try
            {
                var error = issue();
                if (error < 0)
                {
                    return new FootagePlayerResult.Failed($"mpv could not {what}: {MpvNative.ErrorText(error)}");
                }

                return await pending.Completion.Task.WaitAsync(timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("mpv did not finish {Command} within {TimeoutSeconds} s", what, timeout.TotalSeconds);
                return new FootagePlayerResult.Failed($"The video did not respond to {what}.");
            }
            finally
            {
                _pending = null;
            }
        }
        finally
        {
            _commandGate.Release();
        }
    }

    private unsafe void EventLoop()
    {
        while (!_stopping)
        {
            var mpvEvent = MpvNative.mpv_wait_event(_handle, 0.25);
            switch (mpvEvent->EventId)
            {
                case MpvNative.EventShutdown:
                    return;
                case MpvNative.EventIdLogMessage:
                    ForwardLog((MpvNative.EventLogMessage*)mpvEvent->Data);
                    break;
                case MpvNative.EventPropertyChange:
                    OnPropertyChange((MpvNative.EventProperty*)mpvEvent->Data);
                    break;
                case MpvNative.EventFileLoaded:
                    if (_pending is { Kind: PendingKind.Open } opening)
                    {
                        opening.SawFileLoaded = true;
                    }

                    break;
                case MpvNative.EventSeek:
                    if (_pending is { } seeking)
                    {
                        seeking.SawSeek = true;
                    }

                    break;
                case MpvNative.EventPlaybackRestart:
                    OnPlaybackRestart();
                    break;
                case MpvNative.EventIdEndFile:
                    OnEndFile((MpvNative.EventEndFile*)mpvEvent->Data);
                    break;
            }
        }
    }

    private void OnPlaybackRestart()
    {
        if (_pending is not { } pending)
        {
            return;
        }

        var settled = pending.Kind == PendingKind.Open ? pending.SawFileLoaded : pending.SawSeek;
        if (settled)
        {
            // Read now, once playback has restarted: the observed property would still show the old position.
            pending.Completion.TrySetResult(new FootagePlayerResult.Done(ReadPosition()));
        }
    }

    private unsafe void OnEndFile(MpvNative.EventEndFile* endFile)
    {
        if (endFile->Reason != MpvNative.EndFileReasonError)
        {
            return;
        }

        var reason = $"The video could not be played: {MpvNative.ErrorText(endFile->Error)}.";
        _hasMedia = false;
        if (_pending is { } pending)
        {
            pending.Completion.TrySetResult(new FootagePlayerResult.Failed(reason));
            return;
        }

        // mpv disables the video when its surface goes away (the window closed), and ends the file with
        // this error. That is the surface leaving, not the Footage failing.
        if (endFile->Error == MpvNative.ErrorVoInitFailed && Volatile.Read(ref _renderContexts) == 0)
        {
            _logger.LogDebug("Footage closed with its video surface");
            return;
        }

        _logger.LogWarning("Footage failed while open: {Reason}", reason);
        MediaFailed?.Invoke(this, new MediaFailedEventArgs(reason));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private unsafe void OnPropertyChange(MpvNative.EventProperty* property)
    {
        var name = Marshal.PtrToStringUTF8((nint)property->Name);
        var changed = false;
        switch (name)
        {
            case "time-pos" when property->Format == MpvNative.FormatDouble:
                var position = FootageTime.FromSeconds(*(double*)property->Data).Milliseconds;
                changed = Interlocked.Exchange(ref _positionMs, position) != position;
                break;
            case "duration":
                var duration = property->Format == MpvNative.FormatDouble ? FootageTime.FromSeconds(*(double*)property->Data).Milliseconds : -1;
                changed = Interlocked.Exchange(ref _durationMs, duration) != duration;
                break;
            case "pause" when property->Format == MpvNative.FormatFlag:
                var paused = *(int*)property->Data != 0;
                changed = _paused != paused;
                _paused = paused;
                break;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The exact position, read from mpv itself. Falls back to the last one observed.
    private unsafe FootageTime ReadPosition()
    {
        double seconds;
        if (MpvNative.mpv_get_property(_handle, "time-pos", MpvNative.FormatDouble, &seconds) < 0)
        {
            return Position;
        }

        var position = FootageTime.FromSeconds(seconds);
        Interlocked.Exchange(ref _positionMs, position.Milliseconds);
        return position;
    }

    private unsafe void ForwardLog(MpvNative.EventLogMessage* message)
    {
        var level = message->LogLevel <= MpvNative.LogLevelError ? LogLevel.Error : LogLevel.Warning;
        var prefix = Marshal.PtrToStringUTF8((nint)message->Prefix);
        var text = Marshal.PtrToStringUTF8((nint)message->Text)?.TrimEnd() ?? string.Empty;
        _logger.Log(level, "mpv {Prefix}: {Message}", prefix, MpvLogText.RedactAddresses(text));
    }

    private enum PendingKind
    {
        Open,
        Seek,
    }

    private sealed class PendingCommand(PendingKind kind)
    {
        public PendingKind Kind { get; } = kind;

        public volatile bool SawFileLoaded;

        public volatile bool SawSeek;

        public TaskCompletionSource<FootagePlayerResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
