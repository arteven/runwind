using System.Collections.Immutable;
using Runwind.Core.CombatLog;
using Runwind.Core.Logs;

namespace Runwind.Core.Runs;

/// <summary>
/// Reads the facts of a recorded Run from the slice of the game's combat log that is its Log, and returns the combat events with
/// them: both come from the same read, on every open (ADR 0001: nothing derived is stored). The Run has no raw files of its own.
/// </summary>
/// <remarks>
/// The dungeon, map id and level come from the start line, the roster from <c>COMBATANT_INFO</c> and the names from the first
/// events that mention each player. A realm is shown only when two names repeat. There is no region and no timer. The date is when
/// the key ended in the Log. Clear time is the end line's total time when the key was completed, else the time spent in the key.
/// A key with no end line reads as Abandoned here: what the Recorder knew when it stopped (the log went silent, the game closed) is
/// the Run's own summary.
/// </remarks>
public sealed class RecordedRunFactsReader : IRunFactsReader
{
    public bool Handles(RunOrigin origin) => origin is RunOrigin.Recorded;

    public IReadOnlyList<string> RawFileNames(RunOrigin origin) => [];

    public IReadOnlyList<RawFile> RawFilesFrom(RunOrigin origin, byte[] response) => [];

    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files) =>
        new RunFactsResult.Unreadable("A recorded Run's facts are in its Log");

    public RunFactsResult Read(RunOrigin origin, IReadOnlyList<RawFile> files, IReadOnlyList<LogFile> log) =>
        RecordedLog.Read(log) is { } key ? Facts(origin, key) : new RunFactsResult.Unreadable("The Log slice holds no key");

    private static RunFactsResult.Parsed Facts(RunOrigin origin, LocalKey key)
    {
        var facts = new RunFacts(
            origin,
            key.Dungeon,
            key.Level,
            key.End?.At ?? key.LastLine,
            Region: string.Empty,
            Roster(key),
            ClearTime: key.End?.TotalTime ?? key.LastLine - key.Start,
            Timer: null,
            Outcome: key.End switch
            {
                { Success: true } => new Outcome.Timed(),
                not null => new Outcome.OverTime(),
                null => new Outcome.Abandoned(),
            },
            Loggers: [],
            Footage: [],
            Characters: [])
        {
            MapId = key.ChallengeMapId,
            PointOfView = key.Me?.Name is { Length: > 0 } me ? me : null,
        };
        return new RunFactsResult.Parsed(facts, key.Events);
    }

    private static ImmutableArray<RosterMember> Roster(LocalKey key)
    {
        var repeated = key.Combatants
            .GroupBy(combatant => combatant.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. key.Combatants.Select(combatant =>
        {
            var spec = Specializations.Find(combatant.SpecId);
            return new RosterMember(
                combatant.Name.Length > 0 ? combatant.Name : "Unknown",
                spec?.Role ?? PartyRole.Dps,
                spec?.Name ?? string.Empty,
                spec?.ClassName ?? string.Empty,
                spec?.ClassSlug ?? string.Empty)
            {
                Realm = repeated.Contains(combatant.Name) ? $"realm-{combatant.RealmId}" : string.Empty,
            };
        })];
    }
}
