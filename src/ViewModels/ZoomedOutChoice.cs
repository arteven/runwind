using Runwind.Core.Settings;

namespace Runwind.ViewModels;

/// <summary>
/// One zoomed-out look as the View settings menu and Settings → Timeline ("Zoomed out") write it.
/// </summary>
/// <param name="Tip">What the look does, in one line.</param>
public sealed record ZoomedOutChoice(ZoomedOutLook Look, string Label, string Tip)
{
    public static IReadOnlyList<ZoomedOutChoice> All { get; } =
    [
        new(ZoomedOutLook.Merge, "Merge", "Marks that would overlap become one bar with a count"),
        new(ZoomedOutLook.Bin, "Bin", "Marks that would overlap are counted in narrow columns"),
        new(ZoomedOutLook.Thin, "Thin", "The marks that matter most are drawn, the rest counted as hidden"),
    ];

    public static ZoomedOutChoice Of(ZoomedOutLook look) => All.Single(choice => choice.Look == look);

    public override string ToString() => Label;
}
