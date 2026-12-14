using System.Globalization;

namespace Runwind.Core.Replay;

/// <summary>
/// How long an ability must take to come back for its presses to be cooldown marks. Only the choices Settings offers exist:
/// 15 s, 30 s (the default), 1, 1.5, 2 and 3 minutes. It compares a spell's base cooldown, or for a spell with charges the
/// time one charge takes, since talents aren't modelled.
/// </summary>
public sealed record CooldownThreshold
{
    private CooldownThreshold(int seconds) => Length = TimeSpan.FromSeconds(seconds);

    /// <summary>The lengths Settings → Timeline offers, shortest first.</summary>
    public static IReadOnlyList<CooldownThreshold> Choices { get; } = [new(15), new(30), new(60), new(90), new(120), new(180)];

    public static CooldownThreshold Default { get; } = Choices[1];

    public TimeSpan Length { get; }

    /// <summary>The choice that is <paramref name="seconds"/> long, or null when Settings offers no such choice.</summary>
    public static CooldownThreshold? FromSeconds(int? seconds) => Choices.FirstOrDefault(choice => choice.Length.TotalSeconds == seconds);

    /// <summary>True when an ability that takes <paramref name="cooldown"/> to come back is at or over this threshold.</summary>
    public bool Reaches(TimeSpan cooldown) => cooldown >= Length;

    /// <summary>The length in words, as the row headers say it: "30 s", "1 min", "1.5 min".</summary>
    public override string ToString() => Length < TimeSpan.FromMinutes(1)
        ? string.Create(CultureInfo.InvariantCulture, $"{Length.TotalSeconds:0} s")
        : string.Create(CultureInfo.InvariantCulture, $"{Length.TotalMinutes:0.#} min");
}
