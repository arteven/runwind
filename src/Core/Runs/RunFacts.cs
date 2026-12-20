using System.Collections.Immutable;
using Runwind.Core.Footage;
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
    ImmutableArray<FootageOffer> Footage,
    ImmutableArray<RunCharacter> Characters)
{
    /// <summary>The game's map id of the dungeon (its challenge-mode map), or 0 when the origin doesn't say.</summary>
    public int MapId { get; init; }

    /// <summary>
    /// The characters whose pages may list this Run's Log: those who logged the Run, else everyone in it.
    /// A logger the roster doesn't hold has no realm to be found on, so it is left out.
    /// </summary>
    public ImmutableArray<RunCharacter> CharactersToSearch()
    {
        var loggers = Loggers
            .Select(name => Characters.FirstOrDefault(character => string.Equals(character.Name, name, StringComparison.OrdinalIgnoreCase)))
            .OfType<RunCharacter>()
            .Distinct()
            .ToImmutableArray();
        return loggers.IsEmpty ? Characters : loggers;
    }
}

/// <summary>A character by where it plays: its region and realm, as lower-case slugs ("eu", "burning-legion").</summary>
public sealed record RunCharacter(string Name, string Region, string Realm);

public enum PartyRole
{
    Tank,
    Healer,
    Dps,
}

/// <summary>One player of the party. <paramref name="ClassSlug"/> is the lower-case, hyphenated class name ("death-knight").</summary>
public sealed record RosterMember(string Name, PartyRole Role, string Spec, string ClassName, string ClassSlug)
{
    /// <summary>The slug of their realm, which tells two players of one name apart; empty when the origin doesn't say.</summary>
    public string Realm { get; init; } = string.Empty;
}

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
public sealed record FootageOffer(FootageLocator Locator, FootageTime? TwitchStart, string Pov);
