namespace Runwind.Core.Replay;

/// <summary>
/// How low a player's health must fall, as a percentage of their maximum, to count as a Near-death.
/// Only the choices Settings offers exist: 5%, 10% (the default) and 20%.
/// </summary>
public sealed record NearDeathThreshold
{
    private NearDeathThreshold(int percent) => Percent = percent;

    /// <summary>The percentages Settings → Timeline offers, lowest first.</summary>
    public static IReadOnlyList<NearDeathThreshold> Choices { get; } = [new(5), new(10), new(20)];

    public static NearDeathThreshold Default { get; } = Choices[1];

    public int Percent { get; }

    /// <summary>The choice that is <paramref name="percent"/>, or null when Settings offers no such choice.</summary>
    public static NearDeathThreshold? FromPercent(int? percent) => Choices.FirstOrDefault(choice => choice.Percent == percent);

    /// <summary>True when <paramref name="hitPoints"/> of <paramref name="maxHitPoints"/> is at or under this threshold.</summary>
    public bool Reaches(long hitPoints, long maxHitPoints) => maxHitPoints > 0 && hitPoints * 100 <= Percent * maxHitPoints;

    public override string ToString() => $"{Percent}%";
}
