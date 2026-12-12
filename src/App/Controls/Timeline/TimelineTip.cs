using Avalonia.Controls;
using Avalonia.Media;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>What the timeline's tooltips look like: a line in ink, then muted detail.</summary>
internal static class TimelineTip
{
    public static Control Panel(MarkTooltip tip) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            new TextBlock { Text = tip.Title, FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = tip.Detail, Foreground = TimelinePalette.Muted },
        },
    };
}
