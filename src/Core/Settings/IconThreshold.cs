namespace Runwind.Core.Settings;

/// <summary>
/// The widest timeline window that still draws point marks as icons: beyond it they are ticks. One of the choices of
/// Settings → Timeline → "Icons up to".
/// </summary>
public sealed record IconThreshold
{
    private IconThreshold(int seconds) => Window = TimeSpan.FromSeconds(seconds);

    public static IReadOnlyList<IconThreshold> Choices { get; } = [new(30), new(60), new(90), new(180), new(300)];

    /// <summary>3 minutes.</summary>
    public static IconThreshold Default { get; } = Choices[3];

    public TimeSpan Window { get; }

    /// <summary>The choice with this window, or null when there is none.</summary>
    public static IconThreshold? FromSeconds(int? seconds) => Choices.FirstOrDefault(choice => choice.Window.TotalSeconds == seconds);
}
