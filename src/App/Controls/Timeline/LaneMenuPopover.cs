using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The popover of a lane's row chooser or Casts filter: a muted header, a ticked line for each choice (with a square in its
/// mark's colour where it has one), a hairline and a quiet Reset. A line leaves the popover open, so that several can be
/// ticked in one go.
/// </summary>
internal static class LaneMenuPopover
{
    private static readonly IBrush Unticked = SolidColorBrush.Parse("#4a565d");

    public static FlyoutBase Show(Control over, LaneMenu menu, string name)
    {
        var lines = new StackPanel { Name = name, MinWidth = 208 };
        lines.Children.Add(new TextBlock
        {
            Text = menu.Title,
            FontSize = 11,
            Foreground = TimelinePalette.Muted,
            Margin = new Thickness(10, 4, 10, 6),
        });
        foreach (var choice in menu.Choices)
        {
            lines.Children.Add(LineOf(choice));
        }

        lines.Children.Add(new Border { Classes = { "menu-separator" }, Margin = new Thickness(6, 4) });
        lines.Children.Add(new Button
        {
            Name = "LaneMenuReset",
            Classes = { "plain", "menu-item" },
            Content = "Reset",
            FontSize = 11,
            Foreground = TimelinePalette.Muted,
            Focusable = false,
            Command = menu.ResetCommand,
        });

        var flyout = new Flyout { Content = lines, Placement = PlacementMode.BottomEdgeAlignedLeft };
        flyout.FlyoutPresenterClasses.Add("menu");
        flyout.ShowAt(over);
        return flyout;
    }

    private static Button LineOf(LaneMenuChoice choice)
    {
        var tick = new PathIcon { Width = 10, Height = 10, Foreground = TimelinePalette.OnAccent };
        tick[!PathIcon.DataProperty] = new DynamicResourceExtension("Icon.Checkmark");
        var box = new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = tick,
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(box);
        if (choice.Swatch is { } kind)
        {
            content.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(2),
                VerticalAlignment = VerticalAlignment.Center,
                Background = TimelinePalette.Of(kind),
            });
        }

        content.Children.Add(new TextBlock { Text = choice.Label, VerticalAlignment = VerticalAlignment.Center });
        var line = new Button
        {
            Name = "LaneMenuChoice",
            Classes = { "plain", "menu-item" },
            Content = content,
            FontSize = 12,
            Focusable = false,
            Command = choice.ToggleCommand,
        };
        AutomationProperties(line, choice.Label);

        void Update()
        {
            box.Background = choice.IsOn ? TimelinePalette.Accent : null;
            box.BorderBrush = choice.IsOn ? null : Unticked;
            box.BorderThickness = new Thickness(choice.IsOn ? 0 : 1.5);
            tick.IsVisible = choice.IsOn;
            content.Opacity = choice.IsEnabled ? 1 : 0.45;
            ToolTip.SetTip(line, choice.DisabledTip);
            ToolTip.SetShowOnDisabled(line, true);
        }

        choice.PropertyChanged += (_, _) => Update();
        Update();
        return line;
    }

    private static void AutomationProperties(Control control, string name) => Avalonia.Automation.AutomationProperties.SetName(control, name);
}
