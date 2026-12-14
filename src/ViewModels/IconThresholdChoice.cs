using System.Globalization;
using Runwind.Core.Settings;

namespace Runwind.ViewModels;

/// <summary>One line of the "Icons up to" dropdown in Settings → Timeline.</summary>
public sealed record IconThresholdChoice(IconThreshold Threshold, string Label)
{
    public static IReadOnlyList<IconThresholdChoice> All { get; } = [.. IconThreshold.Choices.Select(threshold => new IconThresholdChoice(threshold, Text(threshold.Window)))];

    public override string ToString() => Label;

    // "30 s", "1 min", "90 s": minutes where they come out whole.
    private static string Text(TimeSpan window) => window.TotalSeconds % 60 == 0
        ? string.Create(CultureInfo.InvariantCulture, $"{window.TotalMinutes:0} min")
        : string.Create(CultureInfo.InvariantCulture, $"{window.TotalSeconds:0} s");
}
