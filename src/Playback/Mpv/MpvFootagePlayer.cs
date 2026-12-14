using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Runwind.Core.Diagnostics;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Core.Tools;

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
    private const ulong EofId = 4;

    private const string HardwareDecoding = "auto-safe";

    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SeekTimeout = TimeSpan.FromSeconds(15);

    // How short of its duration a stream may come to an end, or a seek in it land, and still be taken at its word.
    private static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(2);

    private const string StoppedShort = "The video could not be played: the stream stopped before its end.";

    private readonly MpvPlayerOptions _options;
    private readonly IToolPrograms _tools;
    private readonly ILogger<MpvFootagePlayer> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly object _initGate = new();
    private readonly Lock _positionGate = new();
    private readonly SemaphoreSlim _commandGate = new(1, 1);

    private nint _handle;
    private Thread? _eventThread;
    private volatile bool _stopping;
    private volatile bool _disposed;

    private long _positionMs;
    private long _durationMs = -1;
    // Where paused video was when the last surface left; -1 when nothing was noted or a command has moved it since.
    private long _leftAtMs = -1;
    private volatile bool _paused = true;
    private volatile bool _hasMedia;
    private volatile bool _stepWithoutFlags;
    private volatile PendingCommand? _pending;
    // Whether the Footage is a stream, which can stop being served part way, and whether this one has.
    private volatile bool _remote;
    private volatile bool _stoppedShort;
    private int _renderContexts;
    private int _contextsLeaving;

    public MpvFootagePlayer(MpvPlayerOptions options, IToolPrograms tools, ILogger<MpvFootagePlayer> logger, TimeProvider timeProvider)
    {
        _options = options;
        _tools = tools;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    public FootageTime Position => new(Interlocked.Read(ref _positionMs));

    public FootageTime? Duration => Interlocked.Read(ref _durationMs) is var ms and >= 0 ? new FootageTime(ms) : null;

    public bool IsPlaying => _hasMedia && !_paused;

    public event EventHandler? StateChanged;

    public event EventHandler<FootageFailedEventArgs>? FootageFailed;

    public async Task<FootagePlayerResult> OpenAsync(FootageSource source, CancellationToken cancellationToken)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        var (target, sound, description) = source switch
        {
            FootageSource.LocalFile file => (file.Path, null, $"file {Path.GetFileName(file.Path)}"),
            // A stream is logged as its host and the Footage id, never the signed address.
            FootageSource.Remote remote => (remote.Address.AbsoluteUri, remote.Audio?.AbsoluteUri, $"{remote.FootageId} from {remote.Address.Host}"),
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown Footage source."),
        };

        var result = await RunAsync(
            PendingKind.Open,
            () =>
            {
                LetGoOfMedia();
                _remote = source is FootageSource.Remote;
                MpvNative.mpv_set_property_string(_handle, "pause", "yes");

                // mpv says nothing of a pause it is already in, as when keep-open paused a stream that stopped short.
                _paused = true;
                var error = SetSound(sound);
                return error < 0 ? error : MpvNative.Command(_handle, "loadfile", target, "replace");
            },
            OpenTimeout,
            "open",
            needsMedia: false,
            cancellationToken,
            conclude: sound is null ? null : FailWithoutSound);

        if (result is FootagePlayerResult.Done)
        {
            _hasMedia = true;
            _logger.LogInformation("Opened Footage {Source}", description);
        }
        else
        {
            _logger.LogError("Could not open Footage {Source}: {Outcome}", description, result);
        }

        return result;
    }

    // The sound served apart from the picture, loaded with the next file. The list outlives the file it was
    // set for, so it is emptied for each. "append" takes the address whole, where setting the list splits it at ':'.
    private int SetSound(string? address)
    {
        var error = MpvNative.Command(_handle, "change-list", "audio-files", "clr", "");
        return error < 0 || address is null ? error : MpvNative.Command(_handle, "change-list", "audio-files", "append", address);
    }

    // mpv plays on without a sound it could not load. That would be Footage gone quiet with nothing to say why,
    // so it fails as Footage that can't be played.
    private FootagePlayerResult FailWithoutSound(FootagePlayerResult opened)
    {
        if (opened is not FootagePlayerResult.Done || HasSoundTrack())
        {
            return opened;
        }

        MpvNative.Command(_handle, "stop");
        return new FootagePlayerResult.Failed("The sound could not be loaded.");
    }

    private bool HasSoundTrack()
    {
        _ = int.TryParse(ReadProperty("track-list/count"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tracks);
        return Enumerable.Range(0, tracks).Any(track => ReadProperty($"track-list/{track}/type") == "audio");
    }

    public async Task<FootagePlayerResult> CloseAsync(CancellationToken cancellationToken)
    {
        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (ShutDown() is { } shutDown)
            {
                return shutDown;
            }

            lock (_initGate)
            {
                // A player that never started has nothing to close, and is not started just for this.
                if (_handle == 0)
                {
                    return new FootagePlayerResult.Done(new FootageTime(0));
                }
            }

            LetGoOfMedia();
            var error = MpvNative.Command(_handle, "stop");
            if (error < 0)
            {
                _logger.LogWarning("mpv could not close the Footage: {Reason}", MpvNative.ErrorText(error));
                return new FootagePlayerResult.Failed(MpvNative.ErrorText(error));
            }

            _paused = true;
            RaiseStateChanged();
            return new FootagePlayerResult.Done(new FootageTime(0));
        }
        finally
        {
            _commandGate.Release();
        }
    }

    // Back to "nothing open". Under the gate the event thread takes to move the position, so that a
    // position reported just before this can't be written after it.
    private void LetGoOfMedia()
    {
        lock (_positionGate)
        {
            _hasMedia = false;
            _stoppedShort = false;
            Interlocked.Exchange(ref _leftAtMs, -1);
            Interlocked.Exchange(ref _positionMs, 0);
            Interlocked.Exchange(ref _durationMs, -1);
        }
    }

    public Task<FootagePlayerResult> PlayAsync(CancellationToken cancellationToken) => SetPausedAsync(false, cancellationToken);

    public Task<FootagePlayerResult> PauseAsync(CancellationToken cancellationToken) => SetPausedAsync(true, cancellationToken);

    // mpv keeps the speed from one video to the next, and corrects the sound's pitch by itself.
    public async Task<FootagePlayerResult> SetSpeedAsync(PlaybackSpeed speed, CancellationToken cancellationToken)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (ShutDown() is { } shutDown)
            {
                return shutDown;
            }

            if (!_hasMedia)
            {
                return new FootagePlayerResult.NoFootage();
            }

            var error = MpvNative.mpv_set_property_string(_handle, "speed", speed.Rate.ToString(CultureInfo.InvariantCulture));
            return error < 0
                ? new FootagePlayerResult.Failed($"mpv could not set the speed: {MpvNative.ErrorText(error)}")
                : new FootagePlayerResult.Done(ReadPosition());
        }
        finally
        {
            _commandGate.Release();
        }
    }

    public Task<FootagePlayerResult> SeekAsync(FootageTime target, CancellationToken cancellationToken)
    {
        var milliseconds = Math.Max(0, target.Milliseconds);
        if (Duration is { } duration)
        {
            milliseconds = Math.Min(milliseconds, duration.Milliseconds);
        }

        var seconds = (milliseconds / 1000.0).ToString("F3", CultureInfo.InvariantCulture);
        return RunAsync(
            PendingKind.Seek,
            () => MpvNative.Command(_handle, "seek", seconds, "absolute+exact"),
            SeekTimeout,
            "seek",
            needsMedia: true,
            cancellationToken,
            target: new FootageTime(milliseconds));
    }

    // mpv 0.38 and later: `seek` mode, so the step is one exact seek that finishes with a playback restart
    // and never flickers the pause state the way the default (play) mode does. Older mpv (Ubuntu 24.04
    // ships 0.37) takes no arguments and only has the play mode, so there the step is finished by what that
    // mode does instead: the position moving, or the pause state coming back at the last frame.
    public Task<FootagePlayerResult> StepForwardAsync(CancellationToken cancellationToken) =>
        RunAsync(PendingKind.Seek, IssueStepForward, SeekTimeout, "step forward", needsMedia: true, cancellationToken);

    private int IssueStepForward()
    {
        if (!_stepWithoutFlags)
        {
            var error = MpvNative.Command(_handle, "frame-step", "1", "seek");
            if (error != MpvNative.ErrorInvalidParameter)
            {
                return error;
            }

            _stepWithoutFlags = true;
            _logger.LogInformation("This libmpv's frame-step takes no arguments: stepping with its play mode");
        }

        if (_pending is { } pending)
        {
            pending.AwaitsPlayModeStep = true;
        }

        return MpvNative.Command(_handle, "frame-step");
    }

    public Task<FootagePlayerResult> StepBackAsync(CancellationToken cancellationToken) =>
        RunAsync(PendingKind.Seek, () => MpvNative.Command(_handle, "frame-back-step"), SeekTimeout, "step back", needsMedia: true, cancellationToken);

    /// <summary>
    /// Makes the render context for a video surface that draws with OpenGL. Call it on the surface's
    /// render thread with its GL context current.
    /// </summary>
    /// <param name="getProcAddress">Looks up an OpenGL function by name in the surface's context.</param>
    /// <param name="x11Display">The X11 display, so that mpv can use VA-API with EGL; 0 when there is none.</param>
    /// <param name="glRenderer">What the GL driver calls itself, for the log.</param>
    /// <param name="x11Problem">Why there is no X11 display when that is unexpected, for the log.</param>
    public RenderContextResult CreateOpenGlRenderContext(Func<string, nint> getProcAddress, nint x11Display, string? glRenderer, string? x11Problem = null)
    {
        // Under the gate that teardown also takes, so that the context is counted before a dispose can look.
        lock (_initGate)
        {
            if (EnsureInitialized() is { } unavailable)
            {
                return new RenderContextResult.Unavailable(unavailable.Reason);
            }

            _logger.LogInformation("Video surface renders with OpenGL on {GlRenderer}", glRenderer ?? "an unknown renderer");
            if (x11Problem is not null)
            {
                _logger.LogWarning("Hardware decoding without a copy is off: {Reason}", x11Problem);
            }

            // Back to the default, in case a software context set it off earlier.
            MpvNative.mpv_set_property_string(_handle, "hwdec", HardwareDecoding);
            var opengl = MpvRenderContext.CreateOpenGl(_handle, getProcAddress, x11Display, _logger, ContextLeaving, ContextFreed);
            CountContext(opengl);
            return opengl;
        }
    }

    /// <summary>Logs, with its stack, that asking the window for OpenGL threw. The surface then draws in software.</summary>
    public void LogOpenGlFailure(Exception failure) => _logger.LogWarning(failure, "Asking the window for OpenGL failed");

    /// <summary>Makes the render context for a video surface that draws into a bitmap.</summary>
    /// <param name="fallbackReason">Why software is drawing when OpenGL was asked for, for the log; null when it was asked for.</param>
    public RenderContextResult CreateSoftwareRenderContext(string? fallbackReason = null)
    {
        // Said first: why OpenGL was given up on matters all the more if this can't draw either.
        if (fallbackReason is not null)
        {
            _logger.LogWarning("Video falls back to software rendering: {Reason}", fallbackReason);
        }

        lock (_initGate)
        {
            if (EnsureInitialized() is { } unavailable)
            {
                return new RenderContextResult.Unavailable(unavailable.Reason);
            }

            // Frames are read back to the CPU, which hardware decoding can't do without copying.
            MpvNative.mpv_set_property_string(_handle, "hwdec", "no");
            _logger.LogInformation("Video surface renders in software");
            var software = MpvRenderContext.CreateSoftware(_handle, _logger, ContextLeaving, ContextFreed);
            CountContext(software);
            return software;
        }
    }

    /// <summary>
    /// One of mpv's own properties as text, for diagnostics (<c>hwdec-current</c>, <c>video-codec</c>, …).
    /// Null when libmpv is not running or the property has no value.
    /// </summary>
    public unsafe string? ReadProperty(string name)
    {
        // Under the gate teardown also takes, so mpv is not destroyed in the middle of the call.
        lock (_initGate)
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
    }

    public async ValueTask DisposeAsync()
    {
        lock (_initGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        // A command in flight ends now, and the teardown waits for it to leave mpv before touching the handle.
        // Commands that queue up behind it find the player disposed and return PlayerUnavailable.
        _pending?.Completion.TrySetResult(new FootagePlayerResult.PlayerUnavailable("The player was shut down."));
        await _commandGate.WaitAsync().ConfigureAwait(false);
        try
        {
            Teardown();
        }
        finally
        {
            _commandGate.Release();
        }
    }

    private void Teardown()
    {
        nint handle;
        lock (_initGate)
        {
            handle = _handle;
        }

        if (handle == 0)
        {
            return;
        }

        _stopping = true;
        MpvNative.mpv_wakeup(handle);
        _eventThread?.Join();
        lock (_initGate)
        {
            // Any render context must be disposed first, by the surface that owns it. Destroying mpv under
            // a live one is undefined behaviour in libmpv (a crash), so leaving mpv running is the lesser harm.
            if (Volatile.Read(ref _renderContexts) > 0)
            {
                _logger.LogError("The player was disposed while a video surface still draws with it, so mpv was left running");
            }
            else
            {
                MpvNative.mpv_terminate_destroy(handle);
            }

            _handle = 0;
        }
    }

    // Before the context is freed: from here on, mpv ending the video is the surface leaving. Paused
    // video is noted where it is, because losing the track moves mpv's position.
    private void ContextLeaving()
    {
        lock (_initGate)
        {
            if (_handle != 0 && _hasMedia && _paused)
            {
                Interlocked.Exchange(ref _leftAtMs, ReadPosition().Milliseconds);
            }
        }

        Interlocked.Increment(ref _contextsLeaving);
    }

    // After it is freed, so that a dispose that sees no contexts can't destroy mpv under one.
    private void ContextFreed()
    {
        Interlocked.Decrement(ref _renderContexts);
        Interlocked.Decrement(ref _contextsLeaving);
    }

    private void CountContext(RenderContextResult result)
    {
        if (result is RenderContextResult.Created)
        {
            Interlocked.Increment(ref _renderContexts);
            ShowVideoAgain();
        }
    }

    // mpv drops the video track when it has nowhere to draw: when the Footage was opened before this
    // surface was up, or the one before it went away. Choosing the track again brings the picture back.
    // mpv finds its place again only roughly (some 200 ms out in a stream), so it is sent back exactly.
    private void ShowVideoAgain()
    {
        var loaded = _hasMedia;
        if (!loaded && _pending is not { Kind: PendingKind.Open })
        {
            return;
        }

        var leftAt = Interlocked.Exchange(ref _leftAtMs, -1);
        var position = leftAt >= 0 ? new FootageTime(leftAt) : loaded ? ReadPosition() : default;
        MpvNative.mpv_set_property_string(_handle, "vid", "no");
        MpvNative.mpv_set_property_string(_handle, "vid", "auto");
        if (loaded)
        {
            var seconds = (position.Milliseconds / 1000.0).ToString("F3", CultureInfo.InvariantCulture);
            var error = MpvNative.Command(_handle, "seek", seconds, "absolute+exact");
            if (error < 0)
            {
                _logger.LogWarning("mpv could not go back to its place on the new surface: {Reason}", MpvNative.ErrorText(error));
            }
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

            // The path the user set is the only one tried: another copy would hide that theirs is wrong.
            var path = _tools.UserPathOf(Tool.Libmpv) ?? _options.LibraryPath;
            if (MpvLibrary.Load(path, _options.SearchUsualNames && path is null) is MpvLoadResult.Unavailable missing)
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
            MpvNative.mpv_observe_property(handle, EofId, "eof-reached", MpvNative.FormatFlag);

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

        // With no sound device the picture still plays, rather than the Footage failing.
        Set(handle, "audio-fallback-to-null", "yes");

        // Stay on the last frame at the end of the video, and stay alive with nothing loaded.
        Set(handle, "keep-open", "yes");
        Set(handle, "idle", "yes");
        Set(handle, "pause", "yes");
        Set(handle, "hwdec", HardwareDecoding);

        // Runwind resolves stream addresses itself: mpv's ytdl hook shifts Twitch timing by about 63 s.
        Set(handle, "ytdl", "no");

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
            if (ShutDown() is { } shutDown)
            {
                return shutDown;
            }

            if (!_hasMedia)
            {
                return new FootagePlayerResult.NoFootage();
            }

            Interlocked.Exchange(ref _leftAtMs, -1);
            var error = MpvNative.mpv_set_property_string(_handle, "pause", paused ? "yes" : "no");
            if (error < 0)
            {
                return new FootagePlayerResult.Failed(MpvNative.ErrorText(error));
            }

            // Don't wait for mpv's property event to say so: the caller asked, and expects to see it.
            if (_paused != paused)
            {
                _paused = paused;
                RaiseStateChanged();
            }

            return new FootagePlayerResult.Done(ReadPosition());
        }
        finally
        {
            _commandGate.Release();
        }
    }

    // Commands that waited on the gate while the player was disposed.
    private FootagePlayerResult.PlayerUnavailable? ShutDown() =>
        _disposed ? new FootagePlayerResult.PlayerUnavailable("The player was shut down.") : null;

    // One command at a time: the next waits until this one has settled.
    private async Task<FootagePlayerResult> RunAsync(
        PendingKind kind,
        Func<int> issue,
        TimeSpan timeout,
        string what,
        bool needsMedia,
        CancellationToken cancellationToken,
        Func<FootagePlayerResult, FootagePlayerResult>? conclude = null,
        FootageTime? target = null)
    {
        if (EnsureInitialized() is { } unavailable)
        {
            return unavailable;
        }

        await _commandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (ShutDown() is { } shutDown)
            {
                return shutDown;
            }

            if (needsMedia && !_hasMedia)
            {
                return new FootagePlayerResult.NoFootage();
            }

            Interlocked.Exchange(ref _leftAtMs, -1);
            var pending = new PendingCommand(kind, target);
            _pending = pending;
            try
            {
                // Disposed between the check above and the line before: dispose may have missed this command.
                if (ShutDown() is { } disposedMeanwhile)
                {
                    return disposedMeanwhile;
                }

                var error = issue();
                if (error < 0)
                {
                    return new FootagePlayerResult.Failed($"mpv could not {what}: {MpvNative.ErrorText(error)}");
                }

                var result = await pending.Completion.Task.WaitAsync(timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
                // Still under the gate: nothing else is asked of mpv between its answer and what is made of it.
                return conclude?.Invoke(result) ?? result;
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
        if (FailIfStoppedShort() || _pending is not { } pending)
        {
            return;
        }

        var settled = pending.Kind == PendingKind.Open ? pending.SawFileLoaded : pending.SawSeek;
        if (settled)
        {
            // Read now, once playback has restarted: the observed property would still show the old position.
            var position = ReadPosition();

            // A stream that is no longer served holds only what was fetched before: a seek past that lands on
            // the last of it, and says nothing of being short.
            if (_remote && pending.Target is { } target && target.Milliseconds - position.Milliseconds > EndTolerance.TotalMilliseconds)
            {
                FailStream();
                return;
            }

            pending.Completion.TrySetResult(new FootagePlayerResult.Done(position));
        }
    }

    // A stream whose server stops serving it (a signed address that expired) looks to mpv like a video that has
    // ended: it pauses there and reports the end as where it is. So before any of that is believed, how far the
    // stream got is held against how long it says it is. Where it got to is the seek that was on its way there,
    // or else the last position it reported.
    private bool FailIfStoppedShort()
    {
        // Already failed: what mpv goes on to say about it is not listened to.
        if (_stoppedShort)
        {
            return true;
        }

        // Until the file being opened is in, mpv still speaks of the one before it.
        if (!_remote || _pending is { Kind: PendingKind.Open, SawFileLoaded: false } || !ReadFlag("eof-reached") || Duration is not { } duration)
        {
            return false;
        }

        var reached = _pending?.Target ?? Position;
        if (duration.Milliseconds - reached.Milliseconds <= EndTolerance.TotalMilliseconds)
        {
            return false;
        }

        FailStream();
        return true;
    }

    // The file stays loaded in mpv, on its last frame, until something else is opened or it is closed.
    private void FailStream()
    {
        lock (_positionGate)
        {
            _stoppedShort = true;
            _hasMedia = false;
        }

        var pending = _pending;
        var response = RespondToEndFileError(pending?.Kind, videoOutputFailed: false, surfaceGone: false);

        // Told before the command answers, so that whoever asked for it knows why by then.
        if (response.HasFlag(EndFileResponse.SignalFootageFailed))
        {
            _logger.LogWarning("Footage failed while open: {Reason}", StoppedShort);
            RaiseFootageFailed(StoppedShort);
            RaiseStateChanged();
        }

        if (response.HasFlag(EndFileResponse.FailCommand))
        {
            pending!.Completion.TrySetResult(new FootagePlayerResult.Failed(StoppedShort));
        }
    }

    private unsafe bool ReadFlag(string name)
    {
        var flag = 0;
        return MpvNative.mpv_get_property(_handle, name, MpvNative.FormatFlag, &flag) >= 0 && flag != 0;
    }

    private unsafe void OnEndFile(MpvNative.EventEndFile* endFile)
    {
        if (endFile->Reason != MpvNative.EndFileReasonError)
        {
            return;
        }

        var reason = $"The video could not be played: {MpvNative.ErrorText(endFile->Error)}.";
        _hasMedia = false;
        var pending = _pending;
        var surfaceGone = Volatile.Read(ref _renderContexts) == 0 || Volatile.Read(ref _contextsLeaving) > 0;
        var response = RespondToEndFileError(pending?.Kind, endFile->Error == MpvNative.ErrorVoInitFailed, surfaceGone);

        if (response.HasFlag(EndFileResponse.FailCommand))
        {
            pending!.Completion.TrySetResult(new FootagePlayerResult.Failed(reason));
        }

        if (response.HasFlag(EndFileResponse.SignalFootageFailed))
        {
            _logger.LogWarning("Footage failed while open: {Reason}", reason);
            RaiseFootageFailed(reason);
            RaiseStateChanged();
        }
        else if (response == EndFileResponse.None)
        {
            _logger.LogDebug("Footage closed with its video surface");
        }
    }

    /// <summary>
    /// What to do when mpv ends the file with an error. A command in flight fails with it, and a stream
    /// that drops mid-seek is also Footage that failed. With no command in flight, mpv disabling the video
    /// because its surface is going away is the surface leaving, not the Footage failing.
    /// </summary>
    internal static EndFileResponse RespondToEndFileError(PendingKind? pending, bool videoOutputFailed, bool surfaceGone) =>
        pending switch
        {
            PendingKind.Open => EndFileResponse.FailCommand,
            PendingKind.Seek => EndFileResponse.FailCommand | EndFileResponse.SignalFootageFailed,
            _ => videoOutputFailed && surfaceGone ? EndFileResponse.None : EndFileResponse.SignalFootageFailed,
        };

    // Events are raised on mpv's own thread: a subscriber that throws must not take the process down with it.
    private void RaiseStateChanged()
    {
        try
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "A StateChanged subscriber threw");
        }
    }

    private void RaiseFootageFailed(string reason)
    {
        try
        {
            FootageFailed?.Invoke(this, new FootageFailedEventArgs(reason));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "A FootageFailed subscriber threw");
        }
    }

    private unsafe void OnPropertyChange(MpvNative.EventProperty* property)
    {
        var name = Marshal.PtrToStringUTF8((nint)property->Name);
        var changed = false;
        if (name is "time-pos" or "pause" or "eof-reached" && FailIfStoppedShort())
        {
            return;
        }

        switch (name)
        {
            case "time-pos" when property->Format == MpvNative.FormatDouble:
                var position = FootageTime.FromSeconds(*(double*)property->Data).Milliseconds;
                lock (_positionGate)
                {
                    // With nothing open there is no position: an open reads it itself once it settles.
                    changed = _hasMedia && Interlocked.Exchange(ref _positionMs, position) != position;
                }

                if (_pending is { AwaitsPlayModeStep: true } stepping)
                {
                    stepping.Completion.TrySetResult(new FootagePlayerResult.Done(new FootageTime(position)));
                }

                break;
            case "duration":
                var duration = property->Format == MpvNative.FormatDouble ? FootageTime.FromSeconds(*(double*)property->Data).Milliseconds : -1;
                changed = Interlocked.Exchange(ref _durationMs, duration) != duration;
                break;
            case "pause" when property->Format == MpvNative.FormatFlag:
                var paused = *(int*)property->Data != 0;
                changed = _paused != paused;
                _paused = paused;
                CompletePlayModeStepOnPause(paused);
                break;
        }

        if (changed)
        {
            RaiseStateChanged();
        }
    }

    // A play-mode step at the last frame has no new position to report: mpv plays, finds the end, and pauses again.
    private void CompletePlayModeStepOnPause(bool paused)
    {
        if (_pending is not { AwaitsPlayModeStep: true } stepping)
        {
            return;
        }

        if (!paused)
        {
            stepping.SawPlayModeStepPlaying = true;
        }
        else if (stepping.SawPlayModeStepPlaying)
        {
            stepping.Completion.TrySetResult(new FootagePlayerResult.Done(ReadPosition()));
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
        _logger.Log(level, "mpv {Prefix}: {Message}", prefix, StreamAddresses.Redact(text));
    }

    internal enum PendingKind
    {
        Open,
        Seek,
    }

    private sealed class PendingCommand(PendingKind kind, FootageTime? target)
    {
        public PendingKind Kind { get; } = kind;

        /// <summary>Where a seek was asked to go.</summary>
        public FootageTime? Target { get; } = target;

        public volatile bool SawFileLoaded;

        public volatile bool SawSeek;

        // A step in mpv's play mode (see StepForwardAsync): it has no seek or playback restart to wait for.
        public volatile bool AwaitsPlayModeStep;

        public volatile bool SawPlayModeStepPlaying;

        public TaskCompletionSource<FootagePlayerResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

/// <summary>What the mpv player does when mpv ends the file with an error. See <c>MpvFootagePlayer.RespondToEndFileError</c>.</summary>
[Flags]
internal enum EndFileResponse
{
    None = 0,
    FailCommand = 1,
    SignalFootageFailed = 2,
}
