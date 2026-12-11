using System.Collections.Immutable;
using Runwind.Core.Time;

namespace Runwind.Core.Runs;

/// <summary>What a Run is, as its origin says: parsed from the raw response, never stored.</summary>
public sealed record RunFacts(
    RunOrigin Origin,
    string Dungeon,
    int Level,
    DateTimeOffset CompletedAt,
    string Region,
    ImmutableArray<RosterMember> Roster,
    TimeSpan ClearTime,
    TimeSpan Timer,
    RunResult Result,
    ImmutableArray<string> Loggers,
    ImmutableArray<FootageOffer> Footage);

public enum PartyRole
{
    Tank,
    Healer,
    Dps,
}

/// <summary>One player of the party. <paramref name="ClassSlug"/> is the lower-case, hyphenated class name ("death-knight").</summary>
public sealed record RosterMember(string Name, PartyRole Role, string Spec, string ClassName, string ClassSlug);

/// <summary>How a Run ended. A closed type.</summary>
public abstract record RunResult
{
    private RunResult() { }

    /// <summary>Finished in time, upgrading the key by <paramref name="Upgrades"/> levels (+1 to +3).</summary>
    public sealed record Timed(int Upgrades) : RunResult;

    /// <summary>Finished, but over the timer.</summary>
    public sealed record Depleted : RunResult;
}

public enum FootagePlatform
{
    Twitch,
    YouTube,
}

/// <summary>
/// A video of the Run that its origin lists. <paramref name="Pov"/> is the character it is the
/// point of view of. <paramref name="TwitchStart"/> is where in a Twitch video the Run begins; null
/// when the origin doesn't say, and always null for YouTube.
/// </summary>
public sealed record FootageOffer(FootagePlatform Platform, string VideoId, FootageTime? TwitchStart, string Pov);
