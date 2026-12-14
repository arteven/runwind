using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The rules of a step from one moment of interest to the next: it lands a little before the moment,
/// and next and previous count from the playhead, with no wrap. Pure, in <see cref="LogTime"/>.
/// </summary>
public static class Stepping
{
    /// <summary>How long before the moment a step lands.</summary>
    public static readonly TimeSpan LeadIn = TimeSpan.FromSeconds(3);

    /// <summary>A landing point this close to the playhead is where it already is.</summary>
    public static readonly TimeSpan Slack = TimeSpan.FromSeconds(0.5);

    /// <summary>Where a step to <paramref name="moment"/> puts the playhead, never before the timeline's start.</summary>
    public static LogTime LandingOf(LogTime moment) => LogTime.Max(LogTime.Zero, moment - LeadIn);

    /// <summary>The first of <paramref name="inTimeOrder"/> whose landing point is after the playhead, or null at the end.</summary>
    public static T? Next<T>(IEnumerable<T> inTimeOrder, Func<T, LogTime> momentOf, LogTime playhead)
        where T : class =>
        inTimeOrder.FirstOrDefault(item => LandingOf(momentOf(item)) - playhead > Slack);

    /// <summary>The last of <paramref name="inTimeOrder"/> whose landing point is before the playhead, or null at the start.</summary>
    public static T? Previous<T>(IEnumerable<T> inTimeOrder, Func<T, LogTime> momentOf, LogTime playhead)
        where T : class =>
        inTimeOrder.LastOrDefault(item => playhead - LandingOf(momentOf(item)) > Slack);
}
