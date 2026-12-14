namespace Runwind.Core.GameData.BossMods;

/// <summary>How much the addons must at least hold for a download to be believed.</summary>
/// <param name="MinimumModules">Modules declared.</param>
/// <param name="MinimumOptionModules">Modules that list options: what <c>GetOptions</c> returns.</param>
/// <param name="MinimumAuraModules">Modules that list debuffs: what <c>SetAuraData</c> is given.</param>
public sealed record BossModExpectations(int MinimumModules, int MinimumOptionModules, int MinimumAuraModules)
{
    /// <summary>No counts: for hand-made modules.</summary>
    public static BossModExpectations None { get; } = new(0, 0, 0);

    /// <summary>About half of what the addons had in December 2026.</summary>
    public static BossModExpectations Live { get; } = new(400, 400, 60);
}
