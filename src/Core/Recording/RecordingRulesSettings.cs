namespace Runwind.Core.Recording;

/// <summary>The three times the start/stop rules wait. The defaults are the app's.</summary>
public sealed record RecordingRulesSettings
{
    /// <summary>How long the Recording runs on past a key's end line, 0 to 60 s.</summary>
    public TimeSpan Tail { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a player may be out of the dungeon before the key counts as abandoned.</summary>
    public TimeSpan Grace { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>How long the log may stay silent before the Recording stops with an unknown Outcome.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long past an abandoned key's exit the footage and Log are kept.</summary>
    internal static TimeSpan AbandonedTail { get; } = TimeSpan.FromSeconds(10);
}
