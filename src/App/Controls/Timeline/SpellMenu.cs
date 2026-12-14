using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Threading;
using Runwind.Core.Settings;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>The menu a right-click on a spell opens: a line for each spell under the pointer that hides it everywhere.</summary>
internal static class SpellMenu
{
    public static void Show(Control over, ReplayViewModel replay, ImmutableArray<SpellKey> spells)
    {
        var lines = new StackPanel { Name = "SpellMenu", MinWidth = 160 };
        var flyout = new Flyout { Content = lines, Placement = PlacementMode.Pointer };
        flyout.FlyoutPresenterClasses.Add("menu");
        foreach (var spell in spells)
        {
            var line = new Button
            {
                Name = "HideSpell",
                Classes = { "plain", "menu-item" },
                Content = $"Hide {spell.Label}",
                FontSize = 12,
                Focusable = false,
                Command = replay.HideSpellCommand,
                CommandParameter = spell,
            };

            // Closing now would take the button away before its command has run.
            line.Click += (_, _) => Dispatcher.UIThread.Post(flyout.Hide);
            lines.Children.Add(line);
        }

        flyout.ShowAt(over, showAtPointer: true);
    }
}
