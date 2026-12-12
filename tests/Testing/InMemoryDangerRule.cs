using Runwind.Core.Replay;

namespace Runwind.Testing;

/// <summary>A danger rule that flags the abilities it was given, the way a rule reading game data would.</summary>
public sealed class InMemoryDangerRule : IDangerRule
{
    /// <summary>The ability ids it flags, each with why. An id may be a cast's or a damage's.</summary>
    public List<DangerFlag> Flags { get; } = [];

    public IEnumerable<DangerFlag> Flag(DangerContext context) => Flags;
}
