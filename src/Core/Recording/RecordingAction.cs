using Runwind.Core.Runs;

namespace Runwind.Core.Recording;

/// <summary>What <see cref="RecordingRules"/> asks the host to do. A closed type.</summary>
public abstract record RecordingAction
{
    private RecordingAction() { }

    /// <summary>Begin a Recording of <paramref name="Key"/>; its start line was written at <paramref name="At"/>.</summary>
    public sealed record Start(RecordingKey Key, DateTimeOffset At) : RecordingAction;

    /// <summary>
    /// End the Recording as <paramref name="Outcome"/>. The Run ends at <paramref name="EndedAt"/>. When
    /// <paramref name="TrimTo"/> is set, the footage and the Log slice are cut to that instant; null means they are
    /// kept as recorded.
    /// </summary>
    public sealed record Stop(Outcome Outcome, DateTimeOffset EndedAt, DateTimeOffset? TrimTo) : RecordingAction;

    /// <summary>The status the rules are in now. Sent only when it changed.</summary>
    public sealed record StatusChanged(RecordingStatus Status) : RecordingAction;
}

/// <summary>What the rules are doing. A closed type.</summary>
public abstract record RecordingStatus
{
    private RecordingStatus() { }

    /// <summary>Waiting for a start line. <paramref name="Warning"/> is set while a key is running that isn't recorded.</summary>
    public sealed record Idle(RecordingWarning? Warning = null) : RecordingStatus;

    /// <summary>A key is being recorded, up to and including the tail after its end line.</summary>
    public sealed record Recording(RecordingKey Key) : RecordingStatus;
}

/// <summary>Why a key that is running isn't being recorded.</summary>
public enum RecordingWarning
{
    /// <summary>A key was already running when Runwind opened; it isn't being recorded.</summary>
    KeyRunningWhenRunwindOpened,

    /// <summary>A key was already running when combat logging started; it isn't being recorded.</summary>
    KeyRunningWhenLoggingStarted,
}
