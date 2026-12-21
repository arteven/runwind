namespace Runwind.Core.Recording;

/// <summary>What the Recorder is doing. A closed type.</summary>
public abstract record RecorderStatus
{
    private RecorderStatus() { }

    /// <summary>Not following the combat log: Auto-record is off, there is no WoW folder, or the app is still starting.</summary>
    public sealed record Stopped : RecorderStatus;

    /// <summary>Following the combat log and waiting for a key to start. <paramref name="Warning"/> is set while a key runs that isn't recorded.</summary>
    public sealed record Following(RecordingWarning? Warning = null) : RecorderStatus;

    /// <summary>
    /// A key is being recorded, since <paramref name="Since"/> (the Recorder's clock). With <paramref name="LogOnly"/> its Log is
    /// followed but no video is being made: the status icon is the error icon and the recording row reads "Log only". With
    /// <paramref name="VideoStopped"/> capture stopped during the key: the video was kept up to there, the Log goes on, and the
    /// status icon is the error icon too.
    /// </summary>
    public sealed record Recording(RecordingKey Key, DateTimeOffset Since, bool LogOnly = false, bool VideoStopped = false) : RecorderStatus;
}

/// <summary>
/// What the Temporary recordings and the recordings disk come to, as the pruner last found them.
/// </summary>
/// <param name="TemporaryBytes">What the Temporary recordings take.</param>
/// <param name="Limits">The cap and the floor they were judged against.</param>
/// <param name="FreeBytes">The free space on the recordings disk.</param>
/// <param name="FloorUnmet">True when the free space is under the floor and there is no Temporary Run left to delete.</param>
public sealed record RecorderStorage(long TemporaryBytes, StorageLimits Limits, long FreeBytes, bool FloorUnmet);

/// <summary>The Recorder's status, observable. The one place a screen learns what the Recorder is doing.</summary>
public interface IRecorderStatusSource
{
    /// <summary>What the Recorder is doing now.</summary>
    RecorderStatus Current { get; }

    /// <summary>
    /// What the Recorder read from the newest combat log's header and lines (the game build, and whether the log has advanced lines);
    /// null while it follows no log, or hasn't seen a header. A key is recorded whatever this says.
    /// </summary>
    CombatLogFacts? Log { get; }

    /// <summary>What the Temporary recordings take and how much room the disk has, as the pruner last found it; null before it first has, or when the room can't be told.</summary>
    RecorderStorage? Storage { get; }

    /// <summary>
    /// The codec the user chose when capture couldn't use it and records in H.264 instead, until the game closes or capture starts
    /// again; null when capture records in the codec chosen, or isn't running.
    /// </summary>
    VideoCodec? CodecFallbackFrom { get; }

    /// <summary>Why screen capture of the running game isn't working: it didn't start (once the automatic retry failed too) or it stopped during a key; null while it runs, is starting, or isn't wanted.</summary>
    CaptureFailure? CaptureFailure { get; }

    /// <summary>Raised, on whatever thread the Recorder works on, when <see cref="Current"/>, <see cref="Log"/>, <see cref="Storage"/>, <see cref="CaptureFailure"/> or <see cref="CodecFallbackFrom"/> changed.</summary>
    event EventHandler? Changed;
}
