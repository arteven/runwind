using System.Collections.Immutable;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// A Run as the Library keeps it (<c>run.json</c>): its identity and origin, the Footage it was
/// offered and each one's Sync, the summary the Library table shows and where its Log is. Everything else is derived
/// from the raw responses kept with the Run.
/// </summary>
/// <param name="Log">The Log kept with the Run, naming its fight; null until one is attached.</param>
public sealed record RunRecord(RunId Id, RunOrigin Origin, RunSummary Summary, ImmutableArray<RunFootage> Footage, LogLocator? Log = null)
{
    public static RunRecord From(RunId id, RunFacts facts) => new(id, facts.Origin, RunSummary.From(facts), [.. facts.Footage.Select(RunFootage.From)]);
}

/// <summary>
/// One piece of a Run's Footage as the Library keeps it: what its origin listed, and its Sync.
/// </summary>
/// <param name="Sync">How its time maps onto the Run's; null while nothing says, so it can't be played in step.</param>
public sealed record RunFootage(FootagePlatform Platform, string VideoId, FootageTime? TwitchStart, string Pov, Sync? Sync)
{
    /// <summary>Where the video lives.</summary>
    public FootageLocator Locator => FootageLocator.For(Platform, VideoId);

    /// <summary>Footage as first kept: Twitch Footage with a start time has its estimated Sync at once.</summary>
    public static RunFootage From(FootageOffer offer) => new(
        offer.Platform,
        offer.VideoId,
        offer.TwitchStart,
        offer.Pov,
        offer is { Platform: FootagePlatform.Twitch, TwitchStart: { } start } ? Sync.EstimateTwitch(start) : null);
}

/// <summary>What a row of the Library table shows. <paramref name="HasLog"/> is false until a Log is attached.</summary>
public sealed record RunSummary(
    string Dungeon,
    int Level,
    string Region,
    DateTimeOffset CompletedAt,
    TimeSpan ClearTime,
    TimeSpan Timer,
    RunResult Result,
    ImmutableArray<RosterMember> Roster,
    bool HasLog)
{
    public static RunSummary From(RunFacts facts) =>
        new(facts.Dungeon, facts.Level, facts.Region, facts.CompletedAt, facts.ClearTime, facts.Timer, facts.Result, facts.Roster, HasLog: false);
}
