using Microsoft.Extensions.Logging;
using Runwind.Core.CombatLog;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;

namespace Runwind.Recorder;

/// <summary>
/// The Recorder: follows the game's combat log while Auto-record is on and the WoW folder is known, feeds each line to the
/// start/stop rules, and hands every finished Recording to <see cref="AddRecordedRunWorkflow"/> as a Run with no video.
/// The one module behind its interface: <see cref="StartAsync"/> and <see cref="StopAsync"/> with the host, and
/// <see cref="IRecorderStatusSource"/> for what it is doing.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Following starts once the Library is loaded, so a Run it adds lands in a Library that is already there.</item>
/// <item>Turning Auto-record off, or choosing another folder, stops following; a Recording open then is stopped cleanly and kept.</item>
/// <item>The Run is created when the Recording stops, from the slice of the log between the start line and the stop, never before.</item>
/// <item>Every line is handled one at a time, together with the once-a-second tick that lets the rules' timers fire.</item>
/// </list>
/// </remarks>
public sealed class RunRecorder : IRecorderStatusSource, IAsyncDisposable
{
    private static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);
    private const string NoVideoReason = "Log only";

    // One change of what is followed at a time.
    private readonly SemaphoreSlim _control = new(1, 1);

    private readonly RecorderSettingsSession _settings;
    private readonly RunLibrary _library;
    private readonly ILogTail _tail;
    private readonly AddRecordedRunWorkflow _addRun;
    private readonly TimeProvider _time;
    private readonly ILogger<RunRecorder> _logger;

    private bool _started;
    private Follow? _following;
    private RecorderStatus _status = new RecorderStatus.Stopped();
    private CombatLogFacts? _log;

    public RunRecorder(
        RecorderSettingsSession settings,
        RunLibrary library,
        ILogTail tail,
        AddRecordedRunWorkflow addRun,
        TimeProvider time,
        ILogger<RunRecorder> logger)
    {
        _settings = settings;
        _library = library;
        _tail = tail;
        _addRun = addRun;
        _time = time;
        _logger = logger;
    }

    public RecorderStatus Current => _status;

    public CombatLogFacts? Log => _log;

    public event EventHandler? Changed;

    /// <summary>Begins to watch the settings and the Library, and follows the log as soon as that is allowed.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _settings.Changed += OnSomethingChanged;
        _library.Changed += OnSomethingChanged;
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

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        await _control.WaitAsync(cancellationToken);
        try
        {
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
        }
        finally
        {
            _control.Release();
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

        // What the log's header says, and whether a line has shown advanced fields since: only the reading task touches them.
        private LocalLogHeader? _header;
        private bool _advancedSeen;

        public Follow(string folder, RunRecorder owner)
        {
            Folder = folder;
            _owner = owner;
            _rulesSettings = owner._settings.Rules;
            _rules = new RecordingRules(owner._time, _rulesSettings);
            _owner.Publish(new RecorderStatus.Following());
            _loop = Task.Run(() => RunAsync(_stop.Token));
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

            await FinishOpenRecordingAsync();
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
                            _open = new OpenRecording(RunId.New(_owner._time), start.Key, line.Start);
                            _open.Add(input, line);
                            _warning = null;
                            logger.LogInformation("Recording {Dungeon} +{Level} as Run {RunId}, from {File} offset {Offset}", start.Key.Dungeon, start.Key.Level, _open.Id, line.Start.File, line.Start.Offset);
                            break;
                        case RecordingAction.Stop stop:
                            await StopRecordingAsync(stop);
                            break;
                        case RecordingAction.StatusChanged changed:
                            _owner.Publish(changed.Status switch
                            {
                                RecordingStatus.Recording recording => new RecorderStatus.Recording(recording.Key),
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
            }
            finally
            {
                _gate.Release();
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
            var slice = await _owner._tail.ReadSliceAsync(open.Start, end, CancellationToken.None);
            if (slice is null)
            {
                logger.LogError("The Log slice of Recording {RunId} can't be read, so no Run is kept", open.Id);
                return;
            }

            try
            {
                var outcomeOfAdd = await _owner._addRun.AddAsync(new RecordedRun(open.Id, slice, null, new VideoState.NoVideo(NoVideoReason), outcome), CancellationToken.None);
                logger.LogInformation("Recording {RunId} became {Result}", open.Id, outcomeOfAdd.GetType().Name);
            }
            catch (Exception ex)
            {
                // The edge of the workflow: whatever it throws must not end the following.
                logger.LogError(ex, "Recording {RunId} could not be kept as a Run", open.Id);
            }
        }
    }

    // The Recording being made: where it started in the log, and where each line since ended, so that it can be cut at an instant.
    private sealed class OpenRecording(RunId id, RecordingKey key, LogPosition start)
    {
        private readonly List<(DateTimeOffset At, LogPosition End)> _lines = [];

        public RunId Id { get; } = id;

        public RecordingKey Key { get; } = key;

        public LogPosition Start { get; } = start;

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
