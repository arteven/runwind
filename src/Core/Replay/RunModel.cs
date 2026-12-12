using System.Collections.Immutable;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>What kind of Pull: the fight with a boss, or trash.</summary>
public enum PullKind
{
    Trash,
    Boss,
}

/// <summary>One Pull of the Run, numbered from 1 in the order they began, with the enemy actors the Log lists for it.</summary>
public sealed record Pull(int Number, PullKind Kind, string Name, LogTime Start, LogTime End, ImmutableArray<EnemyActor> Actors)
{
    public TimeSpan Length => End - Start;
}

/// <summary>Something <see cref="RunModel.Build"/> found wrong with its input and worked around, so the caller can log it.</summary>
/// <param name="Count">How many items it affected.</param>
public sealed record BuildWarning(string Message, int Count);

/// <summary>
/// Everything the Replay knows about a Run, derived from its facts and its Log. Immutable: a new one
/// replaces the old whole, and it is never stored (ADR 0001).
/// </summary>
public sealed record RunModel(string Dungeon, int Level, RunResult Result, LogTime End, ImmutableArray<Pull> Pulls, ImmutableArray<BuildWarning> Warnings)
{
    /// <summary>
    /// The model of a Run. Pure: the same input always gives an equal model, and it reads no file,
    /// clock or setting, so it can run on any thread. Pulls come out in the order they began, with
    /// the ones that make no sense (they end before they start, or lie outside the Log) left out
    /// and reported in <see cref="Warnings"/>.
    /// </summary>
    /// <param name="catalog">Game data, when it has been downloaded. Nothing in the model uses it yet.</param>
    public static RunModel Build(RunFacts facts, CombatEvents events, GameDataCatalog? catalog)
    {
        var warnings = new List<BuildWarning>();
        var kept = new List<CombatPull>();
        var unusable = 0;
        foreach (var pull in events.Pulls)
        {
            if (pull.End <= pull.Start || pull.Start < LogTime.Zero || pull.Start >= events.End)
            {
                unusable++;
                continue;
            }

            kept.Add(pull with { End = LogTime.Min(pull.End, events.End) });
        }

        if (unusable > 0)
        {
            warnings.Add(new BuildWarning("Pulls with no usable time were left out", unusable));
        }

        var pulls = kept
            .OrderBy(pull => pull.Start)
            .ThenBy(pull => pull.End)
            .Select((pull, index) => new Pull(index + 1, pull.IsBoss ? PullKind.Boss : PullKind.Trash, pull.Name, pull.Start, pull.End, pull.Actors))
            .ToImmutableArray();

        return new RunModel(facts.Dungeon, facts.Level, facts.Result, events.End, pulls, [.. warnings]);
    }

    /// <summary>How long the Run lasts on the Replay's clock, counted from Key start.</summary>
    public TimeSpan Duration => End - LogTime.KeyStart;
}

/// <summary>
/// The game data Runwind downloads (ability categories, cooldown lengths, danger flags). There is none
/// yet: it arrives with the game data tickets, and <see cref="RunModel.Build"/> already takes it.
/// </summary>
public sealed record GameDataCatalog;
