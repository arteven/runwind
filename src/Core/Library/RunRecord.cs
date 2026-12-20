using System.Collections.Immutable;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// A Run as the Library keeps it (<c>run.json</c>): its identity and origin, the Footage it was
/// offered, each one's Sync and last availability check, the summary the Library table shows and where its Log is. Everything else is derived
/// from the raw responses kept with the Run.
/// </summary>
/// <param name="Log">The Log kept with the Run, naming its fight; null until one is attached.</param>
public sealed record RunRecord(RunId Id, RunOrigin Origin, RunSummary Summary, ImmutableArray<RunFootage> Footage, LogLocator? Log = null)
{
    /// <summary>
    /// The players the user tracked or untracked in this Run against their role's default, one entry each: see
    /// <see cref="TrackedPlayers"/>.
    /// </summary>
    public ImmutableArray<TrackedChange> TrackedChanges { get; init; } = [];

    public static RunRecord From(RunId id, RunFacts facts) => new(id, facts.Origin, RunSummary.From(facts), [.. facts.Footage.Select(RunFootage.From)]);

    /// <summary>
    /// The Run with what its origin says now. The summary is the new one, and what the user and Runwind added stays:
    /// the Log, the Tracked players, and each Footage's Sync and last check. Footage is matched by platform and video id;
    /// new Footage is added at the end as <see cref="RunFootage.From"/> first keeps it, and Footage the origin no longer
    /// lists is kept. Doing it twice with the same facts changes nothing the second time.
    /// </summary>
    public RunRecord Refreshed(RunFacts facts)
    {
        var listed = facts.Footage.Select(RunFootage.From).DistinctBy(footage => (footage.Platform, footage.VideoId)).ToList();
        var known = Footage.Select(footage => listed.FirstOrDefault(footage.IsSameVideo) is { } now
            ? footage with { Pov = now.Pov, TwitchStart = now.TwitchStart, Sync = footage.Sync ?? now.Sync }
            : footage);
        return this with
        {
            Summary = RunSummary.From(facts) with { HasLog = Log is not null },
            Footage = [.. known, .. listed.Where(footage => !Footage.Any(footage.IsSameVideo))],
        };
    }
}

/// <summary>
/// One piece of a Run's Footage as the Library keeps it: what its origin listed, and its Sync.
/// </summary>
/// <param name="Sync">How its time maps onto the Run's; null while nothing says, so it can't be played in step.</param>
/// <param name="Check">The last answer about whether the video can still be played; null before the first.</param>
public sealed record RunFootage(FootagePlatform Platform, string VideoId, FootageTime? TwitchStart, string Pov, Sync? Sync, FootageCheck? Check = null)
{
    /// <summary>Where the video lives.</summary>
    public FootageLocator Locator => FootageLocator.For(Platform, VideoId);

    /// <summary>True when both are the same video on the same platform.</summary>
    public bool IsSameVideo(RunFootage other) => Platform == other.Platform && VideoId == other.VideoId;

    /// <summary>Footage as first kept: Twitch Footage with a start time has its estimated Sync at once.</summary>
    public static RunFootage From(FootageOffer offer) => new(
        offer.Platform,
        offer.VideoId,
        offer.TwitchStart,
        offer.Pov,
        offer is { Platform: FootagePlatform.Twitch, TwitchStart: { } start } ? Sync.EstimateTwitch(start) : null);
}

/// <summary>What the last availability check of a Footage found about its video.</summary>
/// <param name="At">When it was checked.</param>
/// <param name="Problem">Why it can't be played, one line for the screen; null when it can.</param>
public sealed record FootageCheck(DateTimeOffset At, string? Problem);

/// <summary>What a row of the Library table shows. <paramref name="HasLog"/> is false until a Log is attached.</summary>
public sealed record RunSummary(
    string Dungeon,
    int Level,
    string Region,
    DateTimeOffset CompletedAt,
    TimeSpan ClearTime,
    TimeSpan Timer,
    Outcome Outcome,
    ImmutableArray<RosterMember> Roster,
    bool HasLog)
{
    public static RunSummary From(RunFacts facts) =>
        new(facts.Dungeon, facts.Level, facts.Region, facts.CompletedAt, facts.ClearTime, facts.Timer, facts.Outcome, facts.Roster, HasLog: false);
}
