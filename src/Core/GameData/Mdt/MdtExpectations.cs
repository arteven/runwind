using System.Collections.Immutable;

namespace Runwind.Core.GameData.Mdt;

/// <summary>What MDT must at least hold for a download to be believed.</summary>
/// <param name="CurrentDungeons">The map ids of the season's dungeons: each must have enemies with spells.</param>
/// <param name="MinimumSpells">Distinct spells across all dungeons.</param>
public sealed record MdtExpectations(ImmutableArray<int> CurrentDungeons, int MinimumSpells)
{
    /// <summary>No dungeon and no count: for hand-made files.</summary>
    public static MdtExpectations None { get; } = new([], 0);

    /// <summary>
    /// The dungeons of Midnight Season 2 (from August 2026), and about a quarter of the spells MDT 6.3.35 listed across
    /// this season's and last season's dungeons. A new season's map ids go here.
    /// </summary>
    public static MdtExpectations Live { get; } = new([249, 250, 399, 584, 585, 586, 587, 588], 300);
}
