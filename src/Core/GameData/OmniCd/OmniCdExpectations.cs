namespace Runwind.Core.GameData.OmniCd;

/// <summary>How much the OmniCD spell list must at least hold for a download to be believed.</summary>
/// <param name="MinimumRecords">How many spells it lists in all.</param>
/// <param name="MinimumOfEachType">How many spells each of the types Runwind tells apart (personal, tank and external defensives, heals, raid defensives, dispels, interrupts, offensive ones) it lists.</param>
public sealed record OmniCdExpectations(int MinimumRecords, int MinimumOfEachType)
{
    /// <summary>No counts: for excerpts of the list.</summary>
    public static OmniCdExpectations None { get; } = new(0, 0);

    /// <summary>About half of what the list had in December 2026: 677 spells, the rarest type 18.</summary>
    public static OmniCdExpectations Live { get; } = new(350, 9);
}
