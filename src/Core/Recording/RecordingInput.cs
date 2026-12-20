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
    /// A <c>CHALLENGE_MODE_END</c> line. The game also writes one with every field zero when a key was left, at the
    /// next keystone or reset (<see cref="IsZeroed"/>). <paramref name="Success"/> is the line's success flag.
    /// </summary>
    public sealed record EndLine(int MapId, int Level, bool Success, DateTimeOffset At) : RecordingInput
    {
        /// <summary>Whether this is the zeroed line of a key that was left, not a completion.</summary>
        public bool IsZeroed => MapId == 0 && Level == 0;
    }

    /// <summary>A <c>ZONE_CHANGE</c> line: the player entered the zone of instance <paramref name="MapId"/>.</summary>
    public sealed record ZoneChange(int MapId, DateTimeOffset At) : RecordingInput;

    /// <summary>Any other line of the log. It only shows that the log is alive.</summary>
    public sealed record OtherLine(DateTimeOffset At) : RecordingInput;

    /// <summary>Time has passed. The host sends one regularly so the timers can fire.</summary>
    public sealed record Tick : RecordingInput;

    /// <summary>The WoW process or window disappeared.</summary>
    public sealed record GameGone : RecordingInput;

    /// <summary>
    /// The tailer found that the key of <paramref name="MapId"/> was already running when it began following the log,
    /// and says why that key has no start line to record from.
    /// </summary>
    public sealed record KeyAlreadyRunning(RecordingWarning Warning, int MapId) : RecordingInput;
}
