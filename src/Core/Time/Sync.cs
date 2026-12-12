namespace Runwind.Core.Time;

/// <summary>One moment matched between Footage and Log: the point in the video and the point in the Run that are the same.</summary>
public readonly record struct Anchor(FootageTime Footage, LogTime Log);

/// <summary>Where a <see cref="Sync"/> came from.</summary>
public enum SyncOrigin
{
    /// <summary>Worked out from what the Run's origin says. Good to about a second.</summary>
    Estimated,

    /// <summary>Set by the user.</summary>
    Set,
}

/// <summary>
/// The mapping between one piece of Footage's time and the Run's, fixed by one <see cref="Anchor"/>:
/// the two run at the same rate from there. It is the only way between a <see cref="FootageTime"/>
/// and a <see cref="LogTime"/>.
/// </summary>
public sealed record Sync(Anchor Anchor, SyncOrigin Origin)
{
    // How long after dungeonstart Raider.IO's start time in a Twitch video falls (good to about ±0.7 s).
    private static readonly TimeSpan TwitchStartLag = TimeSpan.FromMilliseconds(1700);

    /// <summary>The estimate for Twitch Footage: <c>dungeonstart</c> sits 1.7 s before the start time Raider.IO gives.</summary>
    public static Sync EstimateTwitch(FootageTime raiderIoStart) =>
        new(new Anchor(new FootageTime(raiderIoStart.Milliseconds - (long)TwitchStartLag.TotalMilliseconds), LogTime.Zero), SyncOrigin.Estimated);

    /// <summary>Where in the Run <paramref name="footage"/> is. Before <c>dungeonstart</c> it is negative.</summary>
    public LogTime ToLog(FootageTime footage) => new(Anchor.Log.Milliseconds + footage.Milliseconds - Anchor.Footage.Milliseconds);

    /// <summary>Where in the video <paramref name="log"/> is. Before the video starts it is negative.</summary>
    public FootageTime ToFootage(LogTime log) => new(Anchor.Footage.Milliseconds + log.Milliseconds - Anchor.Log.Milliseconds);
}
