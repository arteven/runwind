namespace Runwind.Core.Recording;

/// <summary>
/// What <see cref="RecordingRules"/> is told. A closed type: the log tailer sorts each line into one of the line
/// cases, and the host adds the ticks and the process event. Lines carry the instant the game wrote them
/// (<c>At</c>); the rules' own timers run on the <see cref="TimeProvider"/>.
/// </summary>
public abstract record RecordingInput
{
    private RecordingInput() { }

    /// <summary>A <c>CHALLENGE_MODE_START</c> line.</summary>
    public sealed record StartLine(RecordingKey Key, DateTimeOffset At) : RecordingInput;

    /// <summary>
    /// A <c>CHALLENGE_MODE_END</c> line, e.g. <c>CHALLENGE_MODE_END,1762,1,13,2151736,...</c>. When a key was left the
    /// game writes one at the next keystone or reset that keeps the instance id and zeroes the rest
    /// (<c>1762,0,0,0</c>; see <see cref="IsZeroed"/>).
    /// </summary>
    /// <param name="InstanceId">The line's first field: the instance of the key it ends.</param>
    /// <param name="Level">The keystone level, 0 on a zeroed line.</param>
    /// <param name="Success">The line's success flag.</param>
    /// <param name="TotalMs">The key's time in milliseconds, 0 on a zeroed line.</param>
    public sealed record EndLine(int InstanceId, int Level, bool Success, long TotalMs, DateTimeOffset At) : RecordingInput
    {
        /// <summary>Whether this is the zeroed line of a key that was left: no level, no time, not a success.</summary>
        public bool IsZeroed => Level == 0 && TotalMs == 0 && !Success;
    }

    /// <summary>
    /// A <c>ZONE_CHANGE</c> line: the player entered the zone of instance <paramref name="InstanceId"/> at <paramref name="Difficulty"/>
    /// (0 when the line doesn't say).
    /// </summary>
    public sealed record ZoneChange(int InstanceId, DateTimeOffset At, int Difficulty = 0) : RecordingInput
    {
        /// <summary>Whether the zone is a dungeon at the Mythic+ difficulty.</summary>
        public bool IsKeystone => Difficulty == RecordingLineReader.KeystoneDifficulty;
    }

    /// <summary>Any other line of the log. It only shows that the log is alive.</summary>
    public sealed record OtherLine(DateTimeOffset At) : RecordingInput;

    /// <summary>Time has passed. The host sends one regularly so the timers can fire.</summary>
    public sealed record Tick : RecordingInput;

    /// <summary>The WoW process or window disappeared.</summary>
    public sealed record GameGone : RecordingInput;

    /// <summary>
    /// The tailer found that the key of instance <paramref name="InstanceId"/> was already running when it began following the log,
    /// and says why that key has no start line to record from.
    /// </summary>
    public sealed record KeyAlreadyRunning(RecordingWarning Warning, int InstanceId) : RecordingInput;
}
