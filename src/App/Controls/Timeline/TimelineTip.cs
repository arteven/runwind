using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>What the timeline's tooltips look like: a line in ink, then muted detail.</summary>
internal static class TimelineTip
{
    // Wide enough for a sentence, narrow enough that a description stays beside the mark it is about.
    private const double DescriptionWidth = 320;

    public static Control Panel(MarkTooltip tip)
    {
        var panel = new StackPanel
        {
            Spacing = 2,
            Children = { new TextBlock { Text = tip.Title, FontWeight = FontWeight.SemiBold } },
        };
        if (tip.Detail.Length > 0)
        {
            panel.Children.Add(new TextBlock { Text = tip.Detail, Foreground = TimelinePalette.Muted });
        }

        if (tip.Description is { } description)
        {
            panel.Children.Add(new TextBlock
            {
                Text = description,
                Foreground = TimelinePalette.Muted,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = DescriptionWidth,
                Margin = new Thickness(0, 4, 0, 0),
            });
        }

        return panel;
    }
}
