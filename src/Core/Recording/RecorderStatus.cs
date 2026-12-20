namespace Runwind.Core.Recording;

/// <summary>What the Recorder is doing. A closed type.</summary>
public abstract record RecorderStatus
{
    private RecorderStatus() { }

    /// <summary>Not following the combat log: Auto-record is off, there is no WoW folder, or the app is still starting.</summary>
    public sealed record Stopped : RecorderStatus;

    /// <summary>Following the combat log and waiting for a key to start. <paramref name="Warning"/> is set while a key runs that isn't recorded.</summary>
    public sealed record Following(RecordingWarning? Warning = null) : RecorderStatus;

    /// <summary>A key is being recorded.</summary>
    public sealed record Recording(RecordingKey Key) : RecorderStatus;
}

/// <summary>The Recorder's status, observable. The one place a screen learns what the Recorder is doing.</summary>
public interface IRecorderStatusSource
{
    /// <summary>What the Recorder is doing now.</summary>
    RecorderStatus Current { get; }

    /// <summary>Raised, on whatever thread the Recorder works on, when <see cref="Current"/> changed.</summary>
    event EventHandler? Changed;
}
