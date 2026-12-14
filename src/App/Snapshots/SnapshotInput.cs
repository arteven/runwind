using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Runwind.App.Snapshots;

/// <summary>Simulated input and settling for a headless window.</summary>
public static class SnapshotInput
{
    private static readonly TimeSpan TooltipTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Lets layout, bindings and a render tick run.</summary>
    public static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Moves the simulated mouse over the middle of <paramref name="target"/> and lets the hover take effect. For a hover with no tooltip.</summary>
    public static void MoveMouseOver(Window window, Func<Window, Control> target)
    {
        var control = target(window);
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The hover target is not in the window.");
        window.MouseMove(middle);
        Settle();
    }

    /// <summary>
    /// Moves the simulated mouse over the middle of <paramref name="target"/> and waits until its
    /// tooltip is open in the overlay layer. A target with no tooltip throws, rather than rendering a state that isn't there.
    /// </summary>
    /// <param name="at">Where in the target to put the mouse; its middle when none, for a control with one thing to say.</param>
    public static async Task HoverAsync(Window window, Func<Window, Control> target, Func<Control, Point>? at = null)
    {
        var control = target(window);
        var point = control.TranslatePoint(at?.Invoke(control) ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("The hover target is not in the window.");
        window.MouseMove(point);

        // The tooltip opens after its show delay, then fades in: capture only once it is fully opaque.
        var deadline = DateTime.UtcNow + TooltipTimeout;
        while (!ToolTip.GetIsOpen(control) || window.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault() is not { Opacity: >= 1 })
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The tooltip did not open under the simulated mouse.");
            }

            await Task.Delay(20);
            Settle();
        }

        Settle();
    }
}
