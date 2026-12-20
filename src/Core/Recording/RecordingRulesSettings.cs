namespace Runwind.Core.Recording;

/// <summary>The times the start/stop rules wait. The defaults are the app's.</summary>
public sealed record RecordingRulesSettings
{
    /// <summary>How long the Recording runs on past a key's end line, 0 to <see cref="MaxTail"/>.</summary>
    public TimeSpan Tail { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a player may be out of the dungeon before the key counts as abandoned. Shorter than <see cref="Silence"/>.</summary>
    public TimeSpan Grace { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>How long the log may stay silent before the Recording stops with an unknown Outcome.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>The longest <see cref="Tail"/> allowed.</summary>
    internal static TimeSpan MaxTail { get; } = TimeSpan.FromSeconds(60);

    /// <summary>How long past an abandoned key's exit the footage and Log are kept.</summary>
    internal static TimeSpan AbandonedTail { get; } = TimeSpan.FromSeconds(10);
}
