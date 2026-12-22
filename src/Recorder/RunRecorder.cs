using Microsoft.Extensions.Logging;
using Runwind.Core.CombatLog;
using Runwind.Core.Library;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.Tools;

namespace Runwind.Recorder;

/// <summary>
/// The Recorder: follows the game's combat log while Auto-record is on and the WoW folder is known, feeds each line to the
/// start/stop rules, drives the capture engine alongside (it runs while the game does, and records from the start line to the stop),
/// and hands every finished Recording to <see cref="AddRecordedRunWorkflow"/> as a Run with its video.
/// At launch, once the Library is loaded and before the log is followed, a Recording Runwind didn't finish is recovered (<see cref="CrashRecovery"/>).
/// The <see cref="RecordingPruner"/> keeps the recordings within their limits, and only at these times: after crash recovery at launch,
/// when the cap or the floor is changed, after each finished Recording, and while a key records with the free space under the floor. With under 2 GB free the video of the open Recording stops cleanly, and its Run is partial.
/// The one module behind its interface: <see cref="StartAsync"/> and <see cref="StopAsync"/> with the host, and
/// <see cref="IRecorderStatusSource"/> for what it is doing.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Following starts once the Library is loaded, so a Run it adds lands in a Library that is already there.</item>
/// <item>Turning Auto-record off, or choosing another folder, stops following; a Recording open then is stopped cleanly and kept.</item>
/// <item>The Run is created when the Recording stops, from the slice of the log between the start line and the stop, never before.</item>
/// <item>The video is the Run's Footage, in Sync from the clocks. Where capture wasn't running, or failed, the Run has no video and says why.</item>
/// <item>Every line is handled one at a time, together with the once-a-second tick that lets the rules' timers fire.</item>
/// </list>
/// </remarks>
public sealed class RunRecorder : IRecorderStatusSource, ICaptureControl, IAsyncDisposable
{
    private static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);
    private const string NoVideoReason = "Log only";
    private const string DiskFullReason = "disk full";

    // Capture gets one automatic retry when the game appears or capture ends by itself outside a key; Try again and a start line try once.
    private const int AutomaticAttempts = 2;
    private readonly object _failureLock = new();
    private const int SingleAttempt = 1;

    // While a key records, the room left is looked at this often.
    private static readonly TimeSpan SpaceCheckEvery = TimeSpan.FromSeconds(5);

    // A video is cut only when it runs this much past where the key ended, and never to less than this.
    private static readonly TimeSpan MinimumTrim = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MinimumKept = TimeSpan.FromSeconds(1);

    // One change of what is followed at a time.
    private readonly SemaphoreSlim _control = new(1, 1);

    private readonly RecorderSettingsSession _settings;
    private readonly RunLibrary _library;
    private readonly ILogTail _tail;
    private readonly AddRecordedRunWorkflow _addRun;
    private readonly CrashRecovery _recovery;
    private readonly RecordingPruner _pruner;
    private readonly ICaptureEngine _capture;
    private readonly IGameProcessWatcher _watcher;
    private readonly IWowLogsLocator _locator;
    private readonly IFootageTrimmer _trimmer;
    private readonly IRecordingsFolder _recordings;
    private readonly IToolPrograms _tools;
    private readonly INotifier _notifier;
    private readonly AppLocations _locations;
    private readonly TimeProvider _time;
    private readonly ILogger<RunRecorder> _logger;

    private bool _started;
    private bool _recovered;

    // The cap and floor the recordings were last pruned for, since the Recorder started; null before the first pass.
    private StorageLimits? _prunedFor;
    private Follow? _following;
    private GameFolderDetector? _detector;
    private RecorderStatus _status = new RecorderStatus.Stopped();
    private CombatLogFacts? _log;
    private VideoCodec? _codecFallbackFrom;

    public RunRecorder(
        RecorderSettingsSession settings,
        RunLibrary library,
        ILogTail tail,
        AddRecordedRunWorkflow addRun,
        CrashRecovery recovery,
        RecordingPruner pruner,
        ICaptureEngine capture,
        IGameProcessWatcher watcher,
        IWowLogsLocator locator,
        IFootageTrimmer trimmer,
        IRecordingsFolder recordings,
        IToolPrograms tools,
        INotifier notifier,
        AppLocations locations,
        TimeProvider time,
        ILogger<RunRecorder> logger)
    {
        _settings = settings;
        _library = library;
        _tail = tail;
        _addRun = addRun;
        _recovery = recovery;
        _pruner = pruner;
        _capture = capture;
        _watcher = watcher;
        _locator = locator;
        _trimmer = trimmer;
        _recordings = recordings;
        _tools = tools;
        _notifier = notifier;
        _locations = locations;
        _time = time;
        _logger = logger;
        pruner.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public RecorderStatus Current => _status;

    public RecorderStorage? Storage => _pruner.Storage;

    public CombatLogFacts? Log => _log;

    public VideoCodec? CodecFallbackFrom => _codecFallbackFrom;

    public CaptureFailure? CaptureFailure { get; private set; }

    public event EventHandler? Changed;

    // Runwind's own file for what the system's window picker was answered, never shared with gpu-screen-recorder's own app.
    private string TokenFile => Path.Combine(_locations.DataDir, "capture", "portal-token");

    public bool HasChosenWindow => File.Exists(TokenFile);

    public async Task TryAgainAsync(CancellationToken cancellationToken)
    {
        if (_following is { } following)
        {
            await following.RestartCaptureAsync(onlyWhileIdle: false, cancellationToken);
        }
    }

    public async Task ChooseWindowAgainAsync(CancellationToken cancellationToken)
    {
        // The token goes first, so that a capture started now asks again.
        try
        {
            File.Delete(TokenFile);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing made the capture folder yet, so there is no token to forget.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "The saved window choice {File} could not be deleted", TokenFile);
            return;
        }

        _logger.LogInformation("The saved window choice was deleted: KDE asks again at the next capture start");
        if (_following is { } following)
        {
            await following.RestartCaptureAsync(onlyWhileIdle: true, cancellationToken);
        }
    }

    /// <summary>Begins to watch the settings and the Library, and follows the log as soon as that is allowed.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _recovered = false;
        _prunedFor = null;
        _settings.Changed += OnSomethingChanged;
        _library.Changed += OnSomethingChanged;
        _tools.Changed += OnToolsChanged;
        _logger.LogInformation("The Recorder is starting");
        await ReconcileAsync(cancellationToken);
    }

    /// <summary>Stops following the log. A Recording open is stopped cleanly and kept.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_started)
        {
            return;
        }

        _started = false;
        _settings.Changed -= OnSomethingChanged;
        _library.Changed -= OnSomethingChanged;
        _tools.Changed -= OnToolsChanged;
        _logger.LogInformation("The Recorder is stopping");
        await ReconcileAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None);

    // Raised on the UI thread, and the follow-up work is async: handled here, at the edge, so a failure is logged and never unobserved.
    private async void OnSomethingChanged(object? sender, EventArgs e)
    {
        try
        {
            await ReconcileAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The Recorder could not follow a change of settings");
        }
    }

    // A tool was found or its path set: a game already running can be captured now, without waiting for it to start again.
    private void OnToolsChanged(object? sender, EventArgs e) => _following?.ToolsChanged();

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
            // Startup order: the Library scan, then crash recovery, then following the log. Recovery is once per start.
            if (_started && _library.IsLoaded && !_recovered)
            {
                await _recovery.RecoverAsync(_settings.RecordingsFolder, cancellationToken);
                _recovered = true; // after, so a recovery cancelled partway is tried again
            }

            // Once recovered (launch), and again when the cap or the floor is not what it was pruned for. Not for any other change of
            // the settings or the Library, and never while the Library is still loading.
            if (_started && _recovered && _library.IsLoaded && _prunedFor != _settings.Storage)
            {
                var limits = _settings.Storage;
                if (await PruneSafelyAsync(cancellationToken))
                {
                    _prunedFor = limits; // after, so a pass that failed is tried again at the next change
                }
            }

            var folder = _started && _settings.AutoRecord && _library.IsLoaded ? _settings.WowLogsFolder : null;
            if (_following is { } running && running.Folder != folder)
            {
                await running.StopAsync();
                _following = null;
            }

            if (folder is not null && _following is null)
            {
                _following = new Follow(folder, this);
            }

            if (_following is null)
            {
                Publish(new RecorderStatus.Stopped());
                PublishLog(null);
            }

            // With no log followed yet the game's process is the one way to learn where it is: watched only while Auto-record is on.
            // Once it is followed, the following watches the game itself.
            var detect = _started && _settings.AutoRecord && _following is null;
            if (detect && _detector is null)
            {
                _detector = new GameFolderDetector(this);
            }
            else if (!detect && _detector is { } detector)
            {
                await detector.StopAsync();
                _detector = null;
            }
        }
        finally
        {
            _control.Release();
        }
    }

    // The game runs from a folder: its combat log is the one to follow, and the folder is remembered. If the game later runs from
    // another folder this switches to it, silently, which restarts the following in the new one. PTR and Classic never get here.
    private async Task RememberGameFolderAsync(string? gameFolder, CancellationToken cancellationToken)
    {
        if (gameFolder is null)
        {
            _logger.LogDebug("The game is running but its folder could not be read");
            return;
        }

        var logs = await _locator.FindLogsFolderAsync(gameFolder, cancellationToken);
        if (logs is null)
        {
            _logger.LogInformation("The game runs from {Folder}, which is not a retail WoW folder: it is not remembered", gameFolder);
            return;
        }

        if (logs != _settings.WowLogsFolder)
        {
            _logger.LogInformation("The game runs from {Folder}: following the combat log in {Logs}", gameFolder, logs);
            // Not cancellable: the change itself ends the watching that asked for it (the log is then followed), and must still be saved.
            await _settings.RememberWowLogsFolderAsync(logs, CancellationToken.None);
        }
    }

    // The edge of the pruner: a failure to make room is logged and never ends what the Recorder is doing. False when it failed.
    private async Task<bool> PruneSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _pruner.PruneAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The recordings could not be pruned");
            return false;
        }
    }

    private void Publish(RecorderStatus status)
    {
        if (status == _status)
        {
            return;
        }

        _status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void PublishCodecFallback(VideoCodec? from)
    {
        if (from == _codecFallbackFrom)
        {
            return;
        }

        _codecFallbackFrom = from;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void PublishLog(CombatLogFacts? facts)
    {
        if (facts == _log)
        {
            return;
        }

        _log = facts;
        if (facts is not null)
        {
            _logger.Log(facts.Advanced ? LogLevel.Information : LogLevel.Warning, "The combat log is of game build {Build}, with advanced lines: {Advanced}", facts.Build, facts.Advanced);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Screen capture of the running game didn't start or stopped mid-key (failure) or runs again, or the game went (null). One notification per failure:
    // it is shown when a failure begins, never again while it lasts, and a failure that comes after capture ran again is a new one.
    private async Task SetCaptureFailureAsync(CaptureFailure? failure, CancellationToken cancellationToken)
    {
        bool began;
        lock (_failureLock)
        {
            began = failure is not null && CaptureFailure is null;
            if (failure == CaptureFailure)
            {
                return;
            }

            CaptureFailure = failure;
        }

        if (failure is null)
        {
            _logger.LogInformation("The capture failure is over");
        }

        Changed?.Invoke(this, EventArgs.Empty);
        if (began)
        {
            try
            {
                await (failure!.Summary == CaptureFailure.Stopped
                    ? _notifier.NotifyAsync("Runwind stopped recording video", "screen capture stopped", cancellationToken)
                    : _notifier.NotifyAsync("Runwind isn't recording video", "screen capture didn't start", cancellationToken));
            }
            catch (OperationCanceledException)
            {
                // The game went or following ended: the failure is cleared with it.
            }
            catch (Exception ex)
            {
                // The edge of the notification: the failure is already shown in Status, and nothing may end the capture handling.
                _logger.LogWarning(ex, "The notification of the capture failure could not be shown");
            }
        }
    }

    // Watches for the game while no log is followed, only to learn which folder it runs from.
    private sealed class GameFolderDetector
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        public GameFolderDetector(RunRecorder owner) => _loop = Task.Run(() => RunAsync(owner, _stop.Token));

        public async Task StopAsync()
        {
            await _stop.CancelAsync();
            await _loop;
            _stop.Dispose();
        }

        private static async Task RunAsync(RunRecorder owner, CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var change in owner._watcher.WatchAsync(cancellationToken))
                {
                    if (change is GameProcessChange.Appeared appeared)
                    {
                        await owner.RememberGameFolderAsync(appeared.GameFolder, cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The folder is known, or Auto-record is off.
            }
            catch (Exception ex)
            {
                owner._logger.LogError(ex, "Watching for the game failed, so the WoW folder is not detected");
            }
        }
    }

    // One following of one folder: a task that reads the log and ticks, and the state of what it saw.
    private sealed class Follow
    {
        private readonly RunRecorder _owner;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly SemaphoreSlim _gate = new(1, 1);

        private RecordingRules _rules;
        private RecordingRulesSettings _rulesSettings;
        private OpenRecording? _open;
        private RunningKeyScanner _scanner = new();
        private bool _watchingForFirstZone;
        private (RecordingWarning Warning, int InstanceId)? _warning;

        // The key being recorded, as the rules last said: the status shows it with whether video is made too.
        private RecorderStatus.Recording? _recordingStatus;

        // The capture engine's side: it runs while the game does. Set from the game watcher's task, read under the gate.
        private volatile bool _gameGone;
        private volatile bool _captureSetUp;
        private readonly CancellationToken _followToken;
        private readonly object _captureLock = new();
        private bool _gameRunning;
        private CancellationTokenSource? _captureStop;
        private Task _captureStart = Task.CompletedTask;

        // The format the capture engine was last started with (what was chosen, not what it fell back to): a change of the choice
        // restarts it between keys.
        private volatile CaptureFormat? _launchedFormat;

        // The folder the engine was started into. It takes the folder once, at launch, so what a key records is in it whatever
        // the setting says by then; a change of the setting restarts capture between keys, like the format.
        private volatile string? _launchedFolder;

        private string CaptureFolder => _launchedFolder ?? _owner._settings.RecordingsFolder;

        // True while Runwind itself ends the engine: its going idle is then no crash. Under _captureLock.
        private bool _stoppingCapture;

        // Whether the engine was last seen running, so that its ending by itself is told from one that never ran. Under _captureLock.
        private bool _captureWasRunning;
        private readonly Queue<DateTimeOffset> _crashes = new();
        private static readonly TimeSpan CrashWindow = TimeSpan.FromMinutes(2);

        // Longer than the game watcher's poll (2 s), so that a game that is closing is seen to be before capture's end is called a failure.
        private static readonly TimeSpan GameClosingGrace = TimeSpan.FromSeconds(3);

        // What the log's header says, and whether a line has shown advanced fields since: only the reading task touches them.
        private LocalLogHeader? _header;
        private bool _advancedSeen;

        // When the room left was last looked at, while a key records. Under the gate.
        private DateTimeOffset _lastSpaceCheck;

        public Follow(string folder, RunRecorder owner)
        {
            Folder = folder;
            _owner = owner;
            _rulesSettings = owner._settings.Rules;
            _rules = new RecordingRules(owner._time, _rulesSettings);
            _owner.Publish(new RecorderStatus.Following());
            _followToken = _stop.Token;
            _owner._capture.StateChanged += OnCaptureStateChanged;
            _loop = Task.Run(() => RunAsync(_followToken));
        }

        public string Folder { get; }

        public async Task StopAsync()
        {
            await _stop.CancelAsync();
            await _loop;
            _stop.Dispose();
        }

        private async Task RunAsync(CancellationToken cancellationToken)
        {
            var logger = _owner._logger;
            logger.LogInformation("Following the combat log in {Folder}", Folder);
            var game = Task.Run(() => WatchGameAsync(cancellationToken), CancellationToken.None);
            var firstAttempt = true;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (!firstAttempt)
                {
                    await RestartAsync();
                }

                firstAttempt = false;
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                try
                {
                    var ticks = TickAsync(attempt.Token);
                    var lines = ReadAsync(attempt.Token);
                    await Task.WhenAny(ticks, lines);
                    await attempt.CancelAsync();
                    try
                    {
                        await Task.WhenAll(ticks, lines);
                    }
                    catch (Exception) when (ticks.IsFaulted || lines.IsFaulted || ticks.IsCanceled || lines.IsCanceled)
                    {
                        // Whichever failed for a reason of its own, not for being cancelled with the other.
                        var failure = new[] { ticks, lines }.Select(task => task.Exception?.InnerException).FirstOrDefault(ex => ex is not null and not OperationCanceledException);
                        if (failure is not null)
                        {
                            throw failure;
                        }
                    }

                    if (!cancellationToken.IsCancellationRequested)
                    {
                        logger.LogWarning("The combat log tailer ended on its own, trying again in {Seconds} s", RetryAfter.TotalSeconds);
                        await Task.Delay(RetryAfter, _owner._time, cancellationToken);
                    }
                }
                catch (OperationCanceledException)
                {
                    // stopping
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Following the combat log in {Folder} failed, trying again in {Seconds} s", Folder, RetryAfter.TotalSeconds);
                    try
                    {
                        await Task.Delay(RetryAfter, _owner._time, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        // stopping
                    }
                }
            }

            await game;
            await FinishOpenRecordingAsync();
            await StopCaptureAsync();
            _owner._capture.StateChanged -= OnCaptureStateChanged;
            await _owner.SetCaptureFailureAsync(null, CancellationToken.None);
            logger.LogInformation("Stopped following the combat log in {Folder}", Folder);
        }

        // The tailer is read again from a file's end, so lines were missed: what was recorded is kept as it is and the rules begin afresh.
        // A key still running is then reported as one that was running when reading began, never taken up half way.
        private async Task RestartAsync()
        {
            await _gate.WaitAsync(CancellationToken.None);
            try
            {
                if (_open is { } open)
                {
                    _open = null;
                    _owner._logger.LogWarning("The combat log was lost during {Dungeon} +{Level}: keeping the Recording as it is", open.Key.Dungeon, open.Key.Level);
                    await KeepAsync(open, null, null);
                }

                _rulesSettings = _owner._settings.Rules;
                _rules = new RecordingRules(_owner._time, _rulesSettings);
                _scanner = new RunningKeyScanner();
                _warning = null;
                _watchingForFirstZone = false;
                _owner.Publish(new RecorderStatus.Following());
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task TickAsync(CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TickEvery, _owner._time);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await HandleAsync(new RecordingInput.Tick(), null, cancellationToken);
            }
        }

        private async Task ReadAsync(CancellationToken cancellationToken)
        {
            await foreach (var item in _owner._tail.FollowAsync(Folder, cancellationToken))
            {
                switch (item)
                {
                    case LogTailItem.Opened opened:
                        await _gate.WaitAsync(cancellationToken);
                        try
                        {
                            _scanner = new RunningKeyScanner();
                            _header = null;
                            _advancedSeen = false;
                            PublishFacts();
                            _watchingForFirstZone = !opened.Existing;
                            _owner._logger.LogInformation("Reading {File} ({Where})", opened.File, opened.Existing ? "key running or not, from its end" : "a new file, from its start");
                        }
                        finally
                        {
                            _gate.Release();
                        }

                        break;
                    case LogTailItem.Header header:
                        _header = header.Value;
                        _advancedSeen = false;
                        PublishFacts();
                        break;
                    case LogTailItem.Line { Backlog: true } line:
                        _scanner.Add(RecordingLineReader.Read(line.Text));
                        break;
                    case LogTailItem.CaughtUp:
                        if (_scanner.RunningInstanceId is { } running)
                        {
                            await HandleAsync(new RecordingInput.KeyAlreadyRunning(RecordingWarning.KeyRunningWhenRunwindOpened, running), null, cancellationToken);
                        }

                        break;
                    case LogTailItem.Line line:
                        await HandleLineAsync(line, cancellationToken);
                        break;
                }
            }
        }

        private async Task HandleLineAsync(LogTailItem.Line line, CancellationToken cancellationToken)
        {
            ReadFacts(line.Text);
            var input = RecordingLineReader.Read(line.Text);
            if (input is null)
            {
                _owner._logger.LogDebug("Skipped a line that is not a combat log line at {Offset}", line.Start.Offset);
                return;
            }

            if (_watchingForFirstZone)
            {
                switch (input)
                {
                    case RecordingInput.ZoneChange { IsKeystone: true } zone:
                        _watchingForFirstZone = false;
                        await HandleAsync(new RecordingInput.KeyAlreadyRunning(RecordingWarning.KeyRunningWhenLoggingStarted, zone.InstanceId), null, cancellationToken);
                        break;
                    case RecordingInput.ZoneChange or RecordingInput.StartLine:
                        _watchingForFirstZone = false;
                        break;
                }
            }

            await HandleAsync(input, line, cancellationToken);
        }

        // A header line (a new file's first, or the one the game writes each time logging is turned on) says the build and whether advanced
        // logging is on; and while it says no, the first damage line with advanced fields shows the header was wrong.
        private void ReadFacts(string text)
        {
            if (LocalLogHeader.TryRead(text) is { } header)
            {
                _header = header;
                _advancedSeen = false;
                PublishFacts();
            }
            else if (_header is { Advanced: false } && !_advancedSeen && CombatLogLine.Parse(text) is { } parsed && AdvancedLines.Has(parsed))
            {
                _advancedSeen = true;
                PublishFacts();
            }
        }

        private void PublishFacts() =>
            _owner.PublishLog(_header is null ? null : new CombatLogFacts(_header.Build, _header.Advanced || _advancedSeen));

        // One input at a time: lines and ticks come from two tasks, and the rules and the open Recording are not for two.
        private async Task HandleAsync(RecordingInput input, LogTailItem.Line? line, CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var logger = _owner._logger;
                Describe(input);
                var actions = _rules.Handle(input);
                if (input is RecordingInput.KeyAlreadyRunning running)
                {
                    _warning = (running.Warning, running.InstanceId);
                }

                var stops = actions.Any(action => action is RecordingAction.Stop);
                if (_open is not null && line is not null && (!stops || input is RecordingInput.EndLine { IsZeroed: false }))
                {
                    _open.Add(input, line);
                }

                foreach (var action in actions)
                {
                    switch (action)
                    {
                        case RecordingAction.Start start when line is not null:
                            _open = new OpenRecording(RunId.New(_owner._time), start.Key, line.Start, start.At);
                            _open.Add(input, line);
                            _warning = null;
                            logger.LogInformation("Recording {Dungeon} +{Level} as Run {RunId}, from {File} offset {Offset}", start.Key.Dungeon, start.Key.Level, _open.Id, line.Start.File, line.Start.Offset);
                            await BeginVideoAsync(_open, atStartLine: true, cancellationToken);
                            break;
                        case RecordingAction.Stop stop:
                            await StopRecordingAsync(stop);
                            break;
                        case RecordingAction.StatusChanged changed:
                            _recordingStatus = changed.Status is RecordingStatus.Recording recording ? new RecorderStatus.Recording(recording.Key, _owner._time.GetUtcNow()) : null;
                            _owner.Publish(changed.Status switch
                            {
                                RecordingStatus.Recording => ShownRecording(),
                                RecordingStatus.Idle idle => new RecorderStatus.Following(idle.Warning),
                                _ => throw new ArgumentOutOfRangeException(nameof(action), changed.Status, "No status for this."),
                            });
                            if (changed.Status is RecordingStatus.Idle { Warning: null })
                            {
                                _warning = null;
                            }

                            if (changed.Status is RecordingStatus.Idle { Warning: not null } warned)
                            {
                                logger.LogWarning("A key is running that is not recorded: {Warning}", warned.Warning);
                            }

                            break;
                    }
                }

                ApplyNewRules();
                ApplyNewFormat();
                if (input is RecordingInput.Tick)
                {
                    await CheckSpaceAsync();
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        // The key being recorded, and "Log only" while no video is being made for it.
        private RecorderStatus.Recording ShownRecording() =>
            _recordingStatus! with { LogOnly = _open is not null && _open.Capture is null, VideoStopped = _open is { CaptureStopped: true } };

        // The video of the open key began or was given up: the status says so, when a key is being shown.
        private void RepublishRecording()
        {
            if (_recordingStatus is not null && _owner._status is RecorderStatus.Recording)
            {
                _owner.Publish(ShownRecording());
            }
        }

        // While a key records the room left is looked at: under the floor the oldest Temporary Runs go, and when that
        // is not enough and under 2 GB is left, the video stops cleanly (the key goes on being logged, and its Run is partial).
        private async Task CheckSpaceAsync()
        {
            if (_open is not { } open)
            {
                return;
            }

            var now = _owner._time.GetUtcNow();
            if (now - _lastSpaceCheck < SpaceCheckEvery)
            {
                return;
            }

            _lastSpaceCheck = now;
            try
            {
                var folder = _owner._settings.RecordingsFolder;
                if (await _owner._recordings.FreeSpaceAsync(folder, CancellationToken.None) is not { } free)
                {
                    return;
                }

                if (free < _owner._settings.Storage.FloorBytes)
                {
                    await _owner.PruneSafelyAsync(CancellationToken.None);
                    free = _owner._pruner.Storage?.FreeBytes ?? free;
                }

                if (free < StorageLimits.StopBytes && open.Capture is not null && open.VideoEnd is null)
                {
                    _owner._logger.LogWarning("Only {FreeBytes} bytes are free: stopping the video of Recording {RunId}", free, open.Id);
                    open.VideoEnd = await _owner._capture.StopRecordingAsync(open.Id, CancellationToken.None);
                    open.StoppedForSpace = true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _owner._logger.LogWarning(ex, "The room left for Recording {RunId} could not be checked", open.Id);
            }
        }

        // The times the rules wait were changed in Settings: they apply once no Recording is open, so one never changes under a key.
        private void ApplyNewRules()
        {
            var wanted = _owner._settings.Rules;
            if (_open is not null || wanted == _rulesSettings)
            {
                return;
            }

            _owner._logger.LogInformation("The recording times changed: tail {Tail} s, grace {Grace} min, silence {Silence} min", wanted.Tail.TotalSeconds, wanted.Grace.TotalMinutes, wanted.Silence.TotalMinutes);
            _rulesSettings = wanted;
            _rules = new RecordingRules(_owner._time, wanted);
            if (_warning is { } warning)
            {
                _rules.Handle(new RecordingInput.KeyAlreadyRunning(warning.Warning, warning.InstanceId));
            }
        }

        // The diagnostic log: what the Recorder saw that matters. Ordinary lines are not logged one by one.
        private void Describe(RecordingInput input)
        {
            switch (input)
            {
                case RecordingInput.StartLine start:
                    _owner._logger.LogInformation("Saw a key start: {Dungeon} +{Level} (instance {InstanceId}) at {At}", start.Key.Dungeon, start.Key.Level, start.Key.InstanceId, start.At);
                    break;
                case RecordingInput.EndLine end:
                    _owner._logger.LogInformation("Saw a key end: instance {InstanceId} +{Level}, success {Success}, {TotalMs} ms{Zeroed}", end.InstanceId, end.Level, end.Success, end.TotalMs, end.IsZeroed ? " (zeroed: a key was left)" : string.Empty);
                    break;
                case RecordingInput.ZoneChange zone when _open is not null || _warning is not null || _watchingForFirstZone:
                    _owner._logger.LogInformation("Saw a zone change into instance {InstanceId} at difficulty {Difficulty}", zone.InstanceId, zone.Difficulty);
                    break;
                case RecordingInput.KeyAlreadyRunning running:
                    _owner._logger.LogInformation("A key was running ({Warning}): instance {InstanceId}", running.Warning, running.InstanceId);
                    break;
            }
        }

        // Kept with no token: the attempt's is cancelled when following ends, and a Recording that has stopped is no longer open to be kept later.
        private async Task StopRecordingAsync(RecordingAction.Stop stop)
        {
            if (_open is not { } open)
            {
                _owner._logger.LogWarning("The rules stopped a Recording that was not open");
                return;
            }

            _open = null;
            await KeepAsync(open, stop.Outcome, stop.TrimTo);
        }

        // Runwind stopping, Auto-record turned off or another folder chosen, with a key being recorded: it is stopped cleanly and kept.
        private async Task FinishOpenRecordingAsync()
        {
            await _gate.WaitAsync(CancellationToken.None);
            try
            {
                if (_open is { } open)
                {
                    _open = null;
                    _owner._logger.LogInformation("Stopped following during {Dungeon} +{Level}: keeping the Recording as it is", open.Key.Dungeon, open.Key.Level);
                    await KeepAsync(open, null, null);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task KeepAsync(OpenRecording open, Outcome? outcome, DateTimeOffset? trimTo)
        {
            var logger = _owner._logger;
            var end = open.EndFor(trimTo);
            logger.LogInformation("Recording {RunId} stopped as {Outcome} after {LineCount} lines, trimmed to {TrimTo}", open.Id, outcome?.GetType().Name ?? "(read from the Log)", open.LineCount, trimTo);
            var video = await FinishVideoSafelyAsync(open, trimTo);
            var slice = await _owner._tail.ReadSliceAsync(open.Start, end, CancellationToken.None);
            if (slice is null)
            {
                logger.LogError("The Log slice of Recording {RunId} can't be read, so no Run is kept", open.Id);
                return;
            }

            try
            {
                var outcomeOfAdd = await _owner._addRun.AddAsync(new RecordedRun(open.Id, slice, video.File, video.State, outcome, video.StartInVideo), CancellationToken.None);
                logger.LogInformation("Recording {RunId} became {Result}", open.Id, outcomeOfAdd.GetType().Name);
                if (outcomeOfAdd is AddRecordedRunOutcome.Created && open.Capture is not null)
                {
                    await DeleteSidecarAsync(open);
                }

                if (outcomeOfAdd is AddRecordedRunOutcome.Created)
                {
                    await _owner.PruneSafelyAsync(CancellationToken.None);
                }
            }
            catch (Exception ex)
            {
                // The edge of the workflow: whatever it throws must not end the following.
                logger.LogError(ex, "Recording {RunId} could not be kept as a Run", open.Id);
            }
        }

        // The game appeared (or was there when following began): the capture engine starts, in the background, since the system's picker can wait for the user.
        private void StartCapture(CancellationToken followToken, int attempts, bool restart = false)
        {
            lock (_captureLock)
            {
                _gameRunning = true;
                _captureStop?.Dispose();
                var stop = CancellationTokenSource.CreateLinkedTokenSource(followToken);
                _captureStop = stop;
                _captureStart = Task.Run(
                    async () =>
                    {
                        if (restart)
                        {
                            await StopEngineAsync();
                        }

                        await StartCaptureAsync(attempts, stop.Token);
                    },
                    CancellationToken.None);
            }
        }

        // The video and audio settings were changed in Settings: with no Recording open, capture starts again with them, so a key
        // is never recorded with half of one set and half of another. A change made during a key waits for it to end.
        private void ApplyNewFormat()
        {
            var wanted = _owner._settings.Format;
            var wantedFolder = _owner._settings.RecordingsFolder;
            if (_open is not null || !_captureSetUp || _launchedFormat is not { } launched || (launched == wanted && _launchedFolder == wantedFolder))
            {
                return;
            }

            lock (_captureLock)
            {
                if (!_gameRunning || !_captureStart.IsCompleted || _followToken.IsCancellationRequested)
                {
                    return;
                }

                _owner._logger.LogInformation("The video and audio settings or the Recordings folder changed: starting capture again with {Format} into {Folder}", wanted, wantedFolder);
                StartCapture(_followToken, SingleAttempt, restart: true);
            }
        }

        // Under _captureLock: the game runs, no start is under way and following goes on.
        private bool CanStartCapture() => _gameRunning && _captureStart.IsCompleted && !_followToken.IsCancellationRequested;

        // The tool the capture was waiting for may have turned up: with the game running and no capture set up, it starts now.
        public void ToolsChanged()
        {
            lock (_captureLock)
            {
                if (_captureSetUp || !CanStartCapture() || _owner._tools.LocationOf(Tool.GpuScreenRecorder) is null)
                {
                    return;
                }

                _owner._logger.LogInformation("gpu-screen-recorder is there now: starting capture of the running game");
                StartCapture(_followToken, AutomaticAttempts);
            }
        }

        // Up to <paramref name="attempts"/> launches of the engine. A start that failed is tried once more, never after a cancelled picker:
        // the picker would only come back. The last failure is shown (red row, one notification) until capture runs again.
        private async Task StartCaptureAsync(int attempts, CancellationToken cancellationToken)
        {
            var logger = _owner._logger;
            var program = _owner._tools.LocationOf(Tool.GpuScreenRecorder);
            if (program is null)
            {
                _captureSetUp = false;
                logger.LogWarning("gpu-screen-recorder was not found: keys are recorded as the log only");
                return;
            }

            _captureSetUp = true;
            var wanted = _owner._settings.Format;
            _launchedFormat = wanted;
            var recordings = _owner._settings.RecordingsFolder;
            _launchedFolder = recordings;
            var token = _owner.TokenFile;
            var socket = Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime ? runtime : Path.GetTempPath(), $"runwind-{Environment.ProcessId}.sock");

            // A codec the GPU is known not to encode is not tried: H.264 is, with the warning.
            var format = wanted;
            if (wanted.Codec != VideoCodec.H264 && _owner._tools.RecorderInfo is { } info && !info.Encodes(wanted.Codec))
            {
                logger.LogWarning("{Codec} is not among the codecs gpu-screen-recorder encodes: recording in H.264", wanted.Codec);
                format = wanted with { Codec = VideoCodec.H264 };
            }

            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    var used = format;
                    var result = await StartOnceAsync(new CaptureSettings(program, recordings, token, socket, used), cancellationToken);

                    // The codec was offered and the engine would not run with it: the same key goes on in H.264, never lost over a codec.
                    if (result is CaptureStart.Failed { Rejected: true } rejected && used.Codec != VideoCodec.H264)
                    {
                        logger.LogWarning("Capture would not start with {Codec} ({Reason}): trying H.264", used.Codec, rejected.Reason);
                        used = used with { Codec = VideoCodec.H264 };
                        result = await StartOnceAsync(new CaptureSettings(program, recordings, token, socket, used), cancellationToken);
                    }

                    if (result is CaptureStart.Running)
                    {
                        _owner.PublishCodecFallback(used.Codec == wanted.Codec ? null : wanted.Codec);
                        await _owner.SetCaptureFailureAsync(null, cancellationToken);
                        await ConsiderVideoAsync(cancellationToken);
                        return;
                    }

                    _owner.PublishCodecFallback(null);
                    var reason = ((CaptureStart.Failed)result).Reason;
                    if (_owner._capture.State == CaptureState.Declined)
                    {
                        logger.LogWarning("The window picker was declined: {Reason}", reason);
                        return;
                    }

                    if (attempt >= attempts)
                    {
                        logger.LogWarning("Capture did not start: {Reason}", reason);
                        await _owner.SetCaptureFailureAsync(new CaptureFailure(reason), cancellationToken);
                        await ConsiderVideoAsync(cancellationToken);
                        return;
                    }

                    logger.LogWarning("Capture did not start: {Reason}. Trying once more", reason);
                }
            }
            catch (OperationCanceledException)
            {
                // The game went, or following ended.
            }
        }

        // The edge of the engine: a throw is a failed start, logged.
        private async Task<CaptureStart> StartOnceAsync(CaptureSettings settings, CancellationToken cancellationToken)
        {
            try
            {
                return await _owner._capture.StartAsync(settings, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _owner._logger.LogWarning(ex, "Capture could not be started");
                return new CaptureStart.Failed("Capture could not be started");
            }
        }

        // Capture started or finally failed while a key is open that has no video: it begins one now, late, or says why there is none.
        // Waits for the gate with the capture's own token, so that ending the capture (which holds the gate) never waits for this.
        private async Task ConsiderVideoAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_open is { Capture: null } open)
                {
                    if (_owner._capture.IsRunning)
                    {
                        _owner._logger.LogInformation("Capture runs now, during Recording {RunId}: its video begins late", open.Id);
                        await BeginVideoAsync(open, atStartLine: false, CancellationToken.None);
                    }
                    else if (_owner.CaptureFailure is not null)
                    {
                        open.NoVideoReason = CaptureFailure.DidNotStart;
                    }
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        // The engine's state changed, on its own thread, maybe under its own lock: only noted here, and the work is handed on.
        private void OnCaptureStateChanged(object? sender, EventArgs e)
        {
            var ended = false;
            lock (_captureLock)
            {
                var running = _owner._capture.State == CaptureState.Running;
                if (running)
                {
                    _captureWasRunning = true;
                }
                else if (_captureWasRunning)
                {
                    _captureWasRunning = false;
                    ended = !_stoppingCapture && _gameRunning && !_followToken.IsCancellationRequested;
                }
            }

            if (ended)
            {
                _ = Task.Run(() => CaptureEndedAsync(), CancellationToken.None);
            }
        }

        private async Task<bool> InKeyWithVideoAsync()
        {
            await _gate.WaitAsync(_followToken);
            try
            {
                return _open?.Capture is not null;
            }
            finally
            {
                _gate.Release();
            }
        }

        private bool GameIsRunning
        {
            get
            {
                lock (_captureLock)
                {
                    return _gameRunning;
                }
            }
        }

        // Capture ended by itself (the process exited). Outside a key it goes back through the retry; during a key that has video it
        // is not started again for the rest of that key.
        private async Task CaptureEndedAsync()
        {
            try
            {
                if (await InKeyWithVideoAsync())
                {
                    // The capture's window goes with the game, and the game watcher only polls: it is told a moment later that the game
                    // closed, which is no failure. So the failure waits for the game to be seen to be still there.
                    await Task.Delay(GameClosingGrace, _owner._time, _followToken);
                    if (!GameIsRunning)
                    {
                        return;
                    }
                }

                await _gate.WaitAsync(_followToken);
                try
                {
                    if (_open?.Capture is not null)
                    {
                        // A crash or a stall, the same to Runwind: the video is kept up to here, and the engine is not started again for this key.
                        _owner._logger.LogWarning("Capture ended during Recording {RunId}: not started again for the rest of the key", _open.Id);
                        _open.CaptureStopped = true;
                        await _owner.SetCaptureFailureAsync(new CaptureFailure("gpu-screen-recorder stopped during the key", CaptureFailure.Stopped), _followToken);
                        RepublishRecording();
                        return;
                    }

                    var loops = false;
                    lock (_captureLock)
                    {
                        if (!CanStartCapture())
                        {
                            return;
                        }

                        // One automatic restart: an engine that comes up and dies again within the window is a failure, not a loop.
                        var now = _owner._time.GetUtcNow();
                        while (_crashes.Count > 0 && now - _crashes.Peek() > CrashWindow)
                        {
                            _crashes.Dequeue();
                        }

                        loops = _crashes.Count > 0;
                        _crashes.Enqueue(now);
                        if (!loops)
                        {
                            _owner._logger.LogWarning("Capture ended by itself: starting it again");
                            StartCapture(_followToken, AutomaticAttempts);
                        }
                    }

                    if (loops)
                    {
                        _owner._logger.LogWarning("Capture ended by itself again within {Window}: not started again", CrashWindow);
                        await _owner.SetCaptureFailureAsync(new CaptureFailure("gpu-screen-recorder kept ending by itself"), _followToken);
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch (OperationCanceledException)
            {
                // Following ended.
            }
            catch (Exception ex)
            {
                _owner._logger.LogWarning(ex, "Capture could not be started again after it ended");
            }
        }

        /// <summary>
        /// Ends the engine and starts it again for the running game, so the system's picker comes again. With <paramref name="onlyWhileIdle"/>
        /// a capture that is running is left alone while a key records: it asks again at the next start.
        /// </summary>
        public async Task RestartCaptureAsync(bool onlyWhileIdle, CancellationToken cancellationToken)
        {
            if (!IsGameRunning || _followToken.IsCancellationRequested)
            {
                return;
            }

            if (!onlyWhileIdle)
            {
                await RestartCaptureNowAsync();
                return;
            }

            // The gate is held to the end, so that a key can't begin a recording between the look and the restart that would end it.
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_open?.Capture is not null)
                {
                    _owner._logger.LogInformation("A key is recording: capture starts again, and KDE asks, when the game next starts");
                    return;
                }

                await RestartCaptureNowAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        private bool IsGameRunning
        {
            get
            {
                lock (_captureLock)
                {
                    return _gameRunning;
                }
            }
        }

        private async Task RestartCaptureNowAsync()
        {
            _owner._logger.LogInformation("Capture of the running game is starting again");
            await StopCaptureAsync();
            lock (_captureLock)
            {
                // The game may have closed while the engine was stopping: capture starts for a game that is there.
                if (_gameRunning && !_followToken.IsCancellationRequested)
                {
                    StartCapture(_followToken, SingleAttempt);
                }
            }
        }

        private async Task StopCaptureAsync()
        {
            var stop = Interlocked.Exchange(ref _captureStop, null);
            if (stop is not null)
            {
                await stop.CancelAsync();
            }

            await _captureStart;
            stop?.Dispose();
            await StopEngineAsync();
            _owner.PublishCodecFallback(null);
        }

        private async Task StopEngineAsync()
        {
            lock (_captureLock)
            {
                _stoppingCapture = true;
            }

            try
            {
                await _owner._capture.StopAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _owner._logger.LogError(ex, "Capture could not be stopped");
            }
            finally
            {
                lock (_captureLock)
                {
                    _stoppingCapture = false;
                    _captureWasRunning = false;
                }
            }
        }

        // The game's process: capture starts with it and ends with it, and its going away is the "game closed" stop.
        private async Task WatchGameAsync(CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var change in _owner._watcher.WatchAsync(cancellationToken))
                {
                    switch (change)
                    {
                        case GameProcessChange.Appeared appeared:
                            _gameGone = false;
                            // The folder first: on a switch to another folder this following ends, and starting capture here would only be undone.
                            await _owner.RememberGameFolderAsync(appeared.GameFolder, cancellationToken);
                            cancellationToken.ThrowIfCancellationRequested();
                            StartCapture(cancellationToken, AutomaticAttempts);
                            break;
                        case GameProcessChange.Gone:
                            _gameGone = true;
                            lock (_captureLock)
                            {
                                _gameRunning = false;
                                _crashes.Clear();
                            }

                            await HandleAsync(new RecordingInput.GameGone(), null, cancellationToken);
                            await StopCaptureAsync();
                            await _owner.SetCaptureFailureAsync(null, CancellationToken.None);
                            break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // stopping
            }
            catch (Exception ex)
            {
                _owner._logger.LogError(ex, "Watching for the game failed, so capture follows the game no more");
            }
        }

        // On the start line capture, if it runs, begins a recording, and the sidecar says how to make a Run from it if Runwind dies first.
        // Where it doesn't run the key is Log only, and one more attempt to start it is made (its video then begins late).
        private async Task BeginVideoAsync(OpenRecording open, bool atStartLine, CancellationToken cancellationToken)
        {
            var logger = _owner._logger;
            if (!_owner._capture.IsRunning)
            {
                open.NoVideoReason = _owner.CaptureFailure is not null ? CaptureFailure.DidNotStart : _captureSetUp ? "Capture was not running" : NoVideoReason;
                logger.LogWarning("Capture is not running at the start of Recording {RunId}: no video ({Reason})", open.Id, open.NoVideoReason);
                if (atStartLine)
                {
                    StartCaptureAtStartLine();
                }

                RepublishRecording();
                return;
            }

            switch (await _owner._capture.StartRecordingAsync(open.Id, cancellationToken))
            {
                case CaptureRecordingStart.Started started:
                    open.Capture = new CaptureOpen(started.ProcessId, started.FirstFrameAt, started.VideoFile);
                    await WriteSidecarAsync(open, started.FirstFrameAt);
                    break;
                case CaptureRecordingStart.Failed failed:
                    open.NoVideoReason = failed.Reason;
                    logger.LogWarning("Capture did not begin a recording for {RunId}: {Reason}", open.Id, failed.Reason);
                    break;
            }

            RepublishRecording();
        }

        // One more attempt on a start line while capture isn't running, unless one is under way (the engine may be waiting for the picker,
        // which must not be asked again) or the picker was declined (it would come up during the key; Try again is there for that).
        private void StartCaptureAtStartLine()
        {
            lock (_captureLock)
            {
                if (!_gameRunning || !_captureStart.IsCompleted || _followToken.IsCancellationRequested
                    || _owner._capture.IsRunning || _owner._capture.State == CaptureState.Declined
                    || _owner._tools.LocationOf(Tool.GpuScreenRecorder) is null)
                {
                    return;
                }

                _owner._logger.LogInformation("A key started while capture is not running: one more attempt to start it");
                StartCapture(_followToken, SingleAttempt);
            }
        }

        // The Run is kept whatever the video step does: a failure there is a Run with no video, and a logged reason.
        private async Task<FinishedVideo> FinishVideoSafelyAsync(OpenRecording open, DateTimeOffset? trimTo)
        {
            try
            {
                return await FinishVideoAsync(open, trimTo);
            }
            catch (Exception ex)
            {
                // The edge of the workflow: whatever the capture engine or the trimmer throws must not lose the Run.
                _owner._logger.LogError(ex, "The video of Recording {RunId} could not be finished", open.Id);
                return new FinishedVideo(null, new VideoState.NoVideo("The video could not be finished"), null);
            }
        }

        // Ends the recording and makes what the Run needs of it: the file, trimmed to where the key ended, and the video time of the start line.
        private async Task<FinishedVideo> FinishVideoAsync(OpenRecording open, DateTimeOffset? trimTo)
        {
            var logger = _owner._logger;
            if (open.Capture is not { } capture)
            {
                return new FinishedVideo(null, new VideoState.NoVideo(open.NoVideoReason ?? NoVideoReason), null);
            }

            // The video may have been stopped already, for want of room.
            var end = open.VideoEnd ?? await _owner._capture.StopRecordingAsync(open.Id, CancellationToken.None);
            if (end is not CaptureRecordingEnd.Saved saved)
            {
                var reason = end is CaptureRecordingEnd.Failed failed ? failed.Reason : "The recording did not end";
                logger.LogError("Recording {RunId} has no video: {Reason}", open.Id, reason);
                return new FinishedVideo(null, new VideoState.NoVideo(reason), null);
            }

            var path = Path.Combine(CaptureFolder, saved.FileName);
            var firstFrame = saved.FirstFrameAt ?? capture.FirstFrameAt;
            if (firstFrame is not null && saved.FirstFrameAt is not null && saved.FirstFrameAt != capture.FirstFrameAt)
            {
                await WriteSidecarAsync(open, firstFrame);
            }

            // The video clock against the log's: where the start line's stamp falls in the video. Negative when capture began after it.
            FootageTime? startInVideo = firstFrame is { } first ? FootageTime.FromSeconds((open.StartedAt - first).TotalSeconds) : null;
            var length = await _owner._trimmer.DurationOfAsync(path, CancellationToken.None);
            if (trimTo is { } cut && firstFrame is { } begun && length is { } total)
            {
                var keep = FootageTime.FromSeconds((cut - begun).TotalSeconds);
                if (keep.Milliseconds >= MinimumKept.TotalMilliseconds && keep.Milliseconds < total.Milliseconds - MinimumTrim.TotalMilliseconds)
                {
                    switch (await _owner._trimmer.TrimAsync(path, keep, CancellationToken.None))
                    {
                        case TrimResult.Trimmed:
                            length = keep;
                            break;
                        case TrimResult.Failed failed:
                            logger.LogWarning("The video of Recording {RunId} could not be trimmed, so it is kept whole: {Reason}", open.Id, failed.Reason);
                            break;
                    }
                }
            }

            // A capture that ended by itself mid-key leaves a video that stops short of it. The game going away is how a key ends too.
            // A video stopped for want of room is partial whatever else: it was Runwind that stopped it, not the game going.
            VideoState state = open.StoppedForSpace
                ? new VideoState.Partial(length ?? default, DiskFullReason)
                : saved.EndedEarly is { } why && !_gameGone
                    ? PartialBecauseCaptureStopped(open, length, why)
                    : new VideoState.Recorded();
            return new FinishedVideo(saved.FileName, state, startInVideo);
        }

        private VideoState PartialBecauseCaptureStopped(OpenRecording open, FootageTime? length, string engineSaid)
        {
            _owner._logger.LogWarning("The video of Recording {RunId} stops at {StopsAt} because capture stopped: {EngineSaid}", open.Id, length, engineSaid);
            return new VideoState.Partial(length ?? default, CaptureFailure.StoppedReason);
        }

        private async Task WriteSidecarAsync(OpenRecording open, DateTimeOffset? firstFrame)
        {
            var sidecar = new RecordingSidecar(
                open.Id.Value,
                open.StartedAt,
                open.Start.File,
                open.Start.Offset,
                firstFrame is { } at ? (at - DateTimeOffset.UnixEpoch).Ticks / (TimeSpan.TicksPerMillisecond / 1000) : null,
                open.Capture?.ProcessId,
                open.Capture?.VideoFile);
            try
            {
                await _owner._recordings.WriteFileAsync(CaptureFolder, RecordingSidecar.FileNameOf(open.Id.Value), sidecar.Encode(), CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _owner._logger.LogWarning(ex, "The sidecar of Recording {RunId} could not be written", open.Id);
            }
        }

        private async Task DeleteSidecarAsync(OpenRecording open)
        {
            try
            {
                await _owner._recordings.DeleteFileAsync(CaptureFolder, RecordingSidecar.FileNameOf(open.Id.Value), CancellationToken.None);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _owner._logger.LogWarning(ex, "The sidecar of Recording {RunId} could not be deleted", open.Id);
            }
        }
    }

    private sealed record FinishedVideo(string? File, VideoState State, FootageTime? StartInVideo);

    private sealed record CaptureOpen(int ProcessId, DateTimeOffset? FirstFrameAt, string? VideoFile);

    // The Recording being made: where it started in the log, and where each line since ended, so that it can be cut at an instant.
    private sealed class OpenRecording(RunId id, RecordingKey key, LogPosition start, DateTimeOffset startedAt)
    {
        private readonly List<(DateTimeOffset At, LogPosition End)> _lines = [];

        public RunId Id { get; } = id;

        public RecordingKey Key { get; } = key;

        public LogPosition Start { get; } = start;

        /// <summary>The start line's stamp.</summary>
        public DateTimeOffset StartedAt { get; } = startedAt;

        /// <summary>Set when capture began a recording for this one.</summary>
        public CaptureOpen? Capture { get; set; }

        /// <summary>What ending the recording came to, once it was ended early for want of room; null while it runs.</summary>
        public CaptureRecordingEnd? VideoEnd { get; set; }

        /// <summary>True when the video was stopped for want of room: the Run is partial, "disk full".</summary>
        public bool StoppedForSpace { get; set; }

        /// <summary>True when capture ended by itself (crashed or stalled) while this key was recorded: the video stops short.</summary>
        public bool CaptureStopped { get; set; }

        /// <summary>Why there is no video, when capture didn't begin one.</summary>
        public string? NoVideoReason { get; set; }

        public int LineCount => _lines.Count;

        public void Add(RecordingInput input, LogTailItem.Line line) => _lines.Add((AtOf(input), line.End));

        /// <summary>The end of the last line stamped at or before <paramref name="trimTo"/>, or of the last line when it is null.</summary>
        public LogPosition EndFor(DateTimeOffset? trimTo)
        {
            if (trimTo is not { } limit)
            {
                return _lines[^1].End;
            }

            for (var i = _lines.Count - 1; i > 0; i--)
            {
                if (_lines[i].At <= limit)
                {
                    return _lines[i].End;
                }
            }

            return _lines[0].End; // the start line is always kept
        }

        private static DateTimeOffset AtOf(RecordingInput input) => input switch
        {
            RecordingInput.StartLine line => line.At,
            RecordingInput.EndLine line => line.At,
            RecordingInput.ZoneChange line => line.At,
            RecordingInput.OtherLine line => line.At,
            _ => throw new ArgumentOutOfRangeException(nameof(input), input, "Not a line."),
        };
    }
}
