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

    /// <summary>Read from the recording's own clock, with no marking. Good to about 0.2 s.</summary>
    Recorded,
}

/// <summary>Which mark the user made to set a <see cref="Sync"/>.</summary>
public enum SyncMark
{
    /// <summary>A frame of the video paired with the timeline playhead.</summary>
    SyncHere,

    /// <summary>A frame marked as the first one on which the start countdown shows "1".</summary>
    KeyStartIsHere,
}

/// <summary>How and when the user set a <see cref="Sync"/>.</summary>
public sealed record SyncSetting(SyncMark Mark, DateTimeOffset At);

/// <summary>
/// The mapping between one piece of Footage's time and the Run's, fixed by one <see cref="Anchor"/>:
/// the two run at the same rate from there. It is the only way between a <see cref="FootageTime"/>
/// and a <see cref="LogTime"/>.
/// </summary>
/// <param name="Setting">How the user set it; null for one that was estimated.</param>
public sealed record Sync(Anchor Anchor, SyncOrigin Origin, SyncSetting? Setting = null)
{
    // How long after dungeonstart Raider.IO's start time in a Twitch video falls (good to about ±0.7 s).
    private static readonly TimeSpan TwitchStartLag = TimeSpan.FromMilliseconds(1700);

    /// <summary>
    /// A video's time read as the playhead's own: what a clock that moves the video by itself goes by, while
    /// the video and the timeline are unlinked. It is not any Footage's Sync and is never saved.
    /// </summary>
    public static Sync Unlinked { get; } = new(new Anchor(new FootageTime(0), LogTime.Zero), SyncOrigin.Estimated);

    /// <summary>"Sync here": the user says the video at <paramref name="frame"/> is the Run at <paramref name="playhead"/>.</summary>
    public static Sync Here(FootageTime frame, LogTime playhead, DateTimeOffset at) =>
        new(new Anchor(frame, playhead), SyncOrigin.Set, new SyncSetting(SyncMark.SyncHere, at));

    /// <summary>"Key start is here": <paramref name="frame"/> is the first one on which the start countdown shows "1".</summary>
    public static Sync AtKeyStart(FootageTime frame, DateTimeOffset at) =>
        new(new Anchor(frame, LogTime.CountdownOne), SyncOrigin.Set, new SyncSetting(SyncMark.KeyStartIsHere, at));

    /// <summary>The estimate for Twitch Footage: <c>dungeonstart</c> sits 1.7 s before the start time Raider.IO gives.</summary>
    public static Sync EstimateTwitch(FootageTime raiderIoStart) =>
        new(new Anchor(new FootageTime(raiderIoStart.Milliseconds - (long)TwitchStartLag.TotalMilliseconds), LogTime.Zero), SyncOrigin.Estimated);

    /// <summary>
    /// The Sync of a Recording, from the clocks: <paramref name="startInVideo"/>, the video time of the key's start stamp, is
    /// <c>dungeonstart</c>. It is negative when the Recording started after the key did.
    /// </summary>
    public static Sync FromRecording(FootageTime startInVideo) =>
        new(new Anchor(startInVideo, LogTime.Zero), SyncOrigin.Recorded);

    /// <summary>Where in the Run <paramref name="footage"/> is. Before <c>dungeonstart</c> it is negative.</summary>
    public LogTime ToLog(FootageTime footage) => new(Anchor.Log.Milliseconds + footage.Milliseconds - Anchor.Footage.Milliseconds);

    /// <summary>Where in the video <paramref name="log"/> is. Before the video starts it is negative.</summary>
    public FootageTime ToFootage(LogTime log) => new(Anchor.Footage.Milliseconds + log.Milliseconds - Anchor.Log.Milliseconds);
}
