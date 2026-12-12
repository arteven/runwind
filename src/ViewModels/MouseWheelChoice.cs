using Runwind.Core.Settings;

namespace Runwind.ViewModels;

/// <summary>One line of the "Mouse wheel" dropdown in Settings → Timeline.</summary>
public sealed record MouseWheelChoice(MouseWheelMode Mode, string Label)
{
    public static IReadOnlyList<MouseWheelChoice> All { get; } =
    [
        new(MouseWheelMode.Zooms, "Zooms (Shift pans)"),
        new(MouseWheelMode.Pans, "Pans (Ctrl zooms)"),
    ];

    public override string ToString() => Label;
}
