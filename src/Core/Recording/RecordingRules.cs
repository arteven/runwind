using System.Collections.Immutable;
using Runwind.Core.Runs;

namespace Runwind.Core.Recording;

/// <summary>
/// The start/stop state machine. One <c>CHALLENGE_MODE_START</c> to one stop is one Recording, and a Recording becomes
/// exactly one Run. A line, a tick or a process event goes in; the actions for the host come out. It does no I/O and
/// reads time only from the <see cref="TimeProvider"/>.
/// <list type="bullet">
/// <item>Starts on a start line only. A start line for the key being recorded is a re-entry and is ignored.</item>
/// <item>A start line for another key, or a zeroed end line, closes the Recording as Abandoned.</item>
/// <item>A completion runs on for <see cref="RecordingRulesSettings.Tail"/>, then stops as Timed or Over time.</item>
/// <item>Leaving the dungeon starts <see cref="RecordingRulesSettings.Grace"/>; coming back continues, otherwise Abandoned.</item>
/// <item>A silent log or a gone game stops it with an unknown Outcome.</item>
/// </list>
/// After a game crash the rules go idle, so a start line they are then told of is recorded: keeping a key that was
/// re-entered after the crash out is the log tailer's job, by following the log from its end.
/// Not thread-safe: the host feeds it from one place.
/// </summary>
public sealed class RecordingRules
{
    private readonly TimeProvider _time;
    private readonly RecordingRulesSettings _settings;

    private RecordingStatus _status = new RecordingStatus.Idle();
    private RecordingStatus _reported = new RecordingStatus.Idle();
    private int _warningInstanceId;

    // Set while a Recording is open.
    private RecordingKey? _key;
    private DateTimeOffset _lastLineWall;
    private DateTimeOffset _lastLineAt;
    private (DateTimeOffset At, DateTimeOffset Deadline)? _left;
    private (Outcome Outcome, DateTimeOffset At, DateTimeOffset Deadline)? _completed;

    /// <summary>Creates the rules. <paramref name="settings"/> defaults to <see cref="RecordingRulesSettings"/>' defaults.</summary>
    public RecordingRules(TimeProvider time, RecordingRulesSettings? settings = null)
    {
        _time = time;
        _settings = settings ?? new RecordingRulesSettings();
        ArgumentOutOfRangeException.ThrowIfLessThan(_settings.Tail, TimeSpan.Zero, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(_settings.Tail, RecordingRulesSettings.MaxTail, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_settings.Grace, TimeSpan.Zero, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_settings.Silence, TimeSpan.Zero, nameof(settings));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(_settings.Grace, _settings.Silence, nameof(settings)); // else silence would always win
    }

    /// <summary>What the rules are doing now.</summary>
    public RecordingStatus Status => _status;

    /// <summary>Takes one input and returns what the host should do about it, in order.</summary>
    public IReadOnlyList<RecordingAction> Handle(RecordingInput input)
    {
        var actions = ImmutableArray.CreateBuilder<RecordingAction>();

        // Timers first: a deadline that passed before this input arrived (a suspend, a late tick) counts.
        StopIfDue(actions);
        switch (input)
        {
            case RecordingInput.StartLine start:
                OnStart(start, actions);
                break;
            case RecordingInput.EndLine end:
                OnEnd(end, actions);
                break;
            case RecordingInput.ZoneChange zone:
                OnZoneChange(zone);
                break;
            case RecordingInput.OtherLine line:
                Touch(line.At);
                break;
            case RecordingInput.Tick:
                break;
            case RecordingInput.GameGone:
                OnGameGone(actions);
                break;
            case RecordingInput.KeyAlreadyRunning running:
                OnKeyAlreadyRunning(running);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(input), input, "No rule for this input.");
        }

        StopIfDue(actions); // a tail of zero ends on its end line
        ReportStatus(actions);
        return actions.ToImmutable();
    }

    private bool IsRecording => _key is not null;

    private void OnStart(RecordingInput.StartLine start, ImmutableArray<RecordingAction>.Builder actions)
    {
        if (_key is { } key && _completed is null)
        {
            Touch(start.At);
            if (key.IsSameKey(start.Key))
            {
                return; // a re-entry
            }

            StopAbandoned(start.At, actions);
        }
        else if (_completed is { } completed)
        {
            StopCompleted(completed, actions);
        }

        Begin(start, actions);
    }

    private void OnEnd(RecordingInput.EndLine end, ImmutableArray<RecordingAction>.Builder actions)
    {
        if (_key is not { } key || _completed is not null)
        {
            return; // nothing to end, or already completed
        }

        Touch(end.At);
        if (end.IsZeroed)
        {
            StopAbandoned(end.At, actions);
            return;
        }

        if (end.InstanceId != key.InstanceId || end.Level != key.Level)
        {
            return; // another key's end
        }

        Outcome outcome = end.Success ? new Outcome.Timed() : new Outcome.OverTime();
        _left = null;
        _completed = (outcome, end.At, _time.GetUtcNow() + _settings.Tail);
    }

    private void OnZoneChange(RecordingInput.ZoneChange zone)
    {
        if (_key is { } key)
        {
            if (_completed is not null)
            {
                return;
            }

            Touch(zone.At);
            if (zone.InstanceId == key.InstanceId)
            {
                _left = null; // came back
            }
            else if (_left is null)
            {
                _left = (zone.At, zone.At + _settings.Grace); // from the line's own time: a batched write may reach the host late
            }
        }
        else if (_status is RecordingStatus.Idle { Warning: not null } && zone.InstanceId != _warningInstanceId)
        {
            _status = new RecordingStatus.Idle(); // the running key was left
        }
    }

    private void OnGameGone(ImmutableArray<RecordingAction>.Builder actions)
    {
        if (_completed is { } completed)
        {
            StopCompleted(completed, actions);
        }
        else if (IsRecording)
        {
            Stop(new Outcome.Unknown(UnknownReason.GameClosed), _lastLineAt, null, actions);
        }
        else if (_status is RecordingStatus.Idle { Warning: not null })
        {
            _status = new RecordingStatus.Idle(); // the key went with the game
        }
    }

    private void OnKeyAlreadyRunning(RecordingInput.KeyAlreadyRunning running)
    {
        if (!IsRecording)
        {
            _status = new RecordingStatus.Idle(running.Warning);
            _warningInstanceId = running.InstanceId;
        }
    }

    private void StopCompleted((Outcome Outcome, DateTimeOffset At, DateTimeOffset Deadline) completed, ImmutableArray<RecordingAction>.Builder actions) =>
        Stop(completed.Outcome, completed.At, null, actions);

    private void StopIfDue(ImmutableArray<RecordingAction>.Builder actions)
    {
        var now = _time.GetUtcNow();
        if (_completed is { } completed)
        {
            if (now >= completed.Deadline)
            {
                StopCompleted(completed, actions);
            }
        }
        else if (_left is { } left && now >= left.Deadline)
        {
            StopAbandoned(null, actions);
        }
        else if (IsRecording && now - _lastLineWall >= _settings.Silence)
        {
            Stop(new Outcome.Unknown(UnknownReason.LogWentSilent), _lastLineAt, _lastLineAt, actions);
        }
    }

    /// <summary>
    /// Stops as Abandoned. After an exit the Run ends there and the footage keeps a short tail past it, or up to
    /// <paramref name="closedAt"/> when a line closed the Recording sooner. With no exit seen the Run ends at
    /// <paramref name="closedAt"/>, the line that closed it. A null <paramref name="closedAt"/> means the grace ran out.
    /// </summary>
    private void StopAbandoned(DateTimeOffset? closedAt, ImmutableArray<RecordingAction>.Builder actions)
    {
        if (_left is { } left)
        {
            var trim = left.At + RecordingRulesSettings.AbandonedTail;
            if (closedAt is { } closed && closed < trim)
            {
                trim = closed;
            }

            Stop(new Outcome.Abandoned(), left.At, trim, actions);
        }
        else
        {
            Stop(new Outcome.Abandoned(), closedAt!.Value, closedAt, actions);
        }
    }

    private void Begin(RecordingInput.StartLine start, ImmutableArray<RecordingAction>.Builder actions)
    {
        _key = start.Key;
        _left = null;
        _completed = null;
        Touch(start.At);
        actions.Add(new RecordingAction.Start(start.Key, start.At));
        _status = new RecordingStatus.Recording(start.Key);
    }

    private void Stop(Outcome outcome, DateTimeOffset endedAt, DateTimeOffset? trimTo, ImmutableArray<RecordingAction>.Builder actions)
    {
        actions.Add(new RecordingAction.Stop(outcome, endedAt, trimTo));
        _key = null;
        _left = null;
        _completed = null;
        _status = new RecordingStatus.Idle();
    }

    private void Touch(DateTimeOffset at)
    {
        _lastLineWall = _time.GetUtcNow();
        _lastLineAt = at;
    }

    private void ReportStatus(ImmutableArray<RecordingAction>.Builder actions)
    {
        if (_status != _reported)
        {
            _reported = _status;
            actions.Add(new RecordingAction.StatusChanged(_status));
        }
    }
}
