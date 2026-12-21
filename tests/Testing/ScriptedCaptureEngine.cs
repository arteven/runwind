using Runwind.Core.Recording;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// A capture engine a test scripts: it starts when told, shows frames or doesn't, can wait on the picker or crash, and "records" by
/// noting when it was asked. The clock is the one the test moves, so a recording's first frame lands a set time after the request.
/// </summary>
public sealed class ScriptedCaptureEngine(TimeProvider time) : ICaptureEngine
{
    public const int ProcessId = 4242;

    /// <summary>What <see cref="StartAsync"/> answers. A running one makes <see cref="IsRunning"/> true.</summary>
    public CaptureStart StartResult { get; set; } = new CaptureStart.Running(ProcessId);

    /// <summary>
    /// When set, <see cref="StartAsync"/> fails, as an engine does that ended on its own before a frame, when asked to record in this
    /// codec; started in another it runs.
    /// </summary>
    public VideoCodec? RejectedCodec { get; set; }

    /// <summary>What the next starts answer, one each, before <see cref="StartResult"/> is used again: a start that fails once and then works.</summary>
    public Queue<CaptureStart> StartResults { get; } = new();

    /// <summary>When set, <see cref="StartAsync"/> waits for it, as an engine does while the picker waits for the user.</summary>
    public TaskCompletionSource? PickerGate { get; set; }

    /// <summary>How long after the request a recording's first frame is.</summary>
    public TimeSpan FirstFrameDelay { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>When false the first frame's time isn't known when the recording begins, only when it ends.</summary>
    public bool FirstFrameKnownAtStart { get; set; } = true;

    /// <summary>When false the engine never tells the first frame's time.</summary>
    public bool FirstFrameKnown { get; set; } = true;

    /// <summary>Makes beginning a recording fail with this reason.</summary>
    public string? RefuseRecording { get; set; }

    /// <summary>Makes ending a recording fail with this reason: there is no file.</summary>
    public string? LoseRecording { get; set; }

    /// <summary>Makes a saved recording say the engine ended by itself, with this reason.</summary>
    public string? EndedEarly { get; set; }

    public bool IsRunning { get; private set; }

    /// <summary>Where the engine stands with the picker: set by a test, and by the engine as it starts, runs and stops.</summary>
    public CaptureState State { get; private set; }

    public event EventHandler? StateChanged;

    /// <summary>The picker comes up and waits (as <see cref="PickerGate"/> holds the start): what a test shows the Screen capture row.</summary>
    public void ShowPicker() => Become(CaptureState.PickerWaiting);

    /// <summary>The picker was cancelled: the engine ended before any frame.</summary>
    public void DeclinePicker() => Become(CaptureState.Declined);

    /// <summary>Every settings object <see cref="StartAsync"/> was given.</summary>
    public List<CaptureSettings> Started { get; } = [];

    /// <summary>The Runs a recording was begun for, with the time it was asked.</summary>
    public List<(RunId Run, DateTimeOffset At)> Begun { get; } = [];

    /// <summary>The Runs whose recording was ended.</summary>
    public List<RunId> Ended { get; } = [];

    public int StopCalls { get; private set; }

    public async Task<CaptureStart> StartAsync(CaptureSettings settings, CancellationToken cancellationToken)
    {
        Started.Add(settings);
        if (RejectedCodec is { } rejected && settings.Format.Codec == rejected)
        {
            IsRunning = false;
            return new CaptureStart.Failed($"gpu-screen-recorder ended before it captured a frame (exit code 1)", Rejected: true);
        }

        if (PickerGate is { } gate)
        {
            Become(CaptureState.PickerWaiting);
            await gate.Task.WaitAsync(cancellationToken);
        }

        var result = StartResults.Count > 0 ? StartResults.Dequeue() : StartResult;
        IsRunning = result is CaptureStart.Running;
        Become(IsRunning ? CaptureState.Running : result is CaptureStart.Failed && PickerGate is not null ? CaptureState.Declined : CaptureState.Idle);
        return result;
    }

    public Task<CaptureRecordingStart> StartRecordingAsync(RunId run, CancellationToken cancellationToken)
    {
        if (RefuseRecording is { } reason)
        {
            return Task.FromResult<CaptureRecordingStart>(new CaptureRecordingStart.Failed(reason));
        }

        Begun.Add((run, time.GetUtcNow()));
        return Task.FromResult<CaptureRecordingStart>(new CaptureRecordingStart.Started(ProcessId, FirstFrameKnownAtStart ? FirstFrameOf(run) : null, WrittenAs(run)));
    }

    public Task<CaptureRecordingEnd> StopRecordingAsync(RunId run, CancellationToken cancellationToken)
    {
        Ended.Add(run);
        return Task.FromResult<CaptureRecordingEnd>(LoseRecording is { } reason
            ? new CaptureRecordingEnd.Failed(reason)
            : new CaptureRecordingEnd.Saved(run.Value + ".mp4", FirstFrameOf(run), EndedEarly));
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        StopCalls++;
        IsRunning = false;
        Become(CaptureState.Idle);
        return Task.CompletedTask;
    }

    /// <summary>The name the engine gives the video while it is written: its own, not the Run's.</summary>
    public static string WrittenAs(RunId run) => $"Replay_{run.Value}.mp4";

    /// <summary>The engine ends by itself, as a process that exits does: it no longer runs, and a recording stopped later says it ended early.</summary>
    public void Crash()
    {
        EndedEarly ??= "gpu-screen-recorder ended during the key (exit code 139)";
        IsRunning = false;
        Become(CaptureState.Idle);
    }

    /// <summary>
    /// The engine shows no frame-rate line for 10 s while it lives, and stops itself (the driver's rule): from outside it ends like a crash,
    /// with another reason for the log.
    /// </summary>
    public void Stall()
    {
        EndedEarly ??= "gpu-screen-recorder showed no frame-rate line for 10 s and was stopped";
        Crash();
    }

    private void Become(CaptureState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private DateTimeOffset? FirstFrameOf(RunId run) =>
        FirstFrameKnown && Begun.FirstOrDefault(begun => begun.Run == run) is { Run: { } } begun ? begun.At + FirstFrameDelay : null;
}
