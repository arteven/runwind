using System.Collections.Immutable;
using Runwind.Core.Time;

namespace Runwind.Core.Replay;

/// <summary>
/// What a Log says happened, normalized: the same shape whichever host the Log came from, in
/// <see cref="LogTime"/>. A Log parser makes it; <see cref="RunModel.Build"/> turns it into what
/// the Replay shows. It holds the Pulls so far, and grows as the timeline does.
/// </summary>
/// <param name="End">The end of the Log: how long the Run's clock ran, from <c>dungeonstart</c>.</param>
/// <param name="Pulls">The combat segments the Log marks, in any order.</param>
public sealed record CombatEvents(LogTime End, ImmutableArray<CombatPull> Pulls);

/// <summary>One combat segment as the Log marks it. <paramref name="Name"/> is the host's name for it, which may be empty.</summary>
public sealed record CombatPull(string Name, bool IsBoss, LogTime Start, LogTime End);
