using System.Collections.Immutable;
using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>
/// A Run as the Library keeps it (<c>run.json</c>): its identity and origin, the Footage it was
/// offered, the summary the Library table shows and where its Log is. Everything else is derived
/// from the raw responses kept with the Run.
/// </summary>
/// <param name="Log">The Log kept with the Run, naming its fight; null until one is attached.</param>
public sealed record RunRecord(RunId Id, RunOrigin Origin, RunSummary Summary, ImmutableArray<FootageOffer> Footage, LogLocator? Log = null)
{
    public static RunRecord From(RunId id, RunFacts facts) => new(id, facts.Origin, RunSummary.From(facts), facts.Footage);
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
