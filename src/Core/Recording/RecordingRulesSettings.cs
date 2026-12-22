namespace Runwind.Core.Recording;

/// <summary>The times the start/stop rules wait. The defaults are the app's.</summary>
public sealed record RecordingRulesSettings
{
    /// <summary>How long the Recording runs on past a key's end line, 0 to <see cref="MaxTail"/>.</summary>
    public TimeSpan Tail { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a player may be out of the dungeon before the key counts as abandoned. Shorter than <see cref="Silence"/>.</summary>
    public TimeSpan Grace { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long the log may stay silent before the Recording stops with an unknown Outcome. A key in progress writes a line every few seconds; only an abandon vote leaves the log silent for longer.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Why these times can't be used, in a line for the screen; null when they can.</summary>
    public string? Problem() => this switch
    {
        { Tail: var tail } when tail < TimeSpan.Zero || tail > MaxTail => $"Tail after the end is 0 to {MaxTail.TotalSeconds:0} s.",
        { Grace: var grace } when grace <= TimeSpan.Zero => "Grace after leaving is at least 1 min.",
        { Grace: var grace, Silence: var silence } when grace >= silence => "Grace after leaving must be shorter than Stop after silence.",
        _ => null,
    };

    /// <summary>The longest <see cref="Tail"/> allowed.</summary>
    internal static TimeSpan MaxTail { get; } = TimeSpan.FromSeconds(60);

    /// <summary>How long past an abandoned key's exit the footage and Log are kept.</summary>
    internal static TimeSpan AbandonedTail { get; } = TimeSpan.FromSeconds(10);
}
