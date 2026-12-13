using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Views;

/// <summary>
/// The Replay's keys, for any window that shows part of it: the main window's screen and the video window take them the
/// same way and hand them to the one Replay, whose commands they run. They run before the focused control sees the key,
/// so a text field would lose its arrows, its space and more to the Replay: a key typed into one is left to it.
/// </summary>
internal static class ReplayKeys
{
    // The keys, fixed in the MVP: the gesture and the Replay command it runs. The buttons are not focusable, so a key is never taken by one.
    private static readonly (KeyGesture Gesture, Func<ReplayViewModel, ICommand> Command)[] Table =
    [
        (new(Key.Space), replay => replay.TogglePlayCommand),
        (new(Key.Left), replay => replay.SeekBackCommand),
        (new(Key.Right), replay => replay.SeekForwardCommand),
        (new(Key.OemComma), replay => replay.StepFrameBackCommand),
        (new(Key.OemPeriod), replay => replay.StepFrameForwardCommand),
        (new(Key.PageUp), replay => replay.PreviousSpikeCommand),
        (new(Key.PageDown), replay => replay.NextSpikeCommand),
        (new(Key.PageUp, KeyModifiers.Shift), replay => replay.PreviousEventCommand),
        (new(Key.PageDown, KeyModifiers.Shift), replay => replay.NextEventCommand),
        // Cancels a Resync, from either window.
        (new(Key.Escape), replay => replay.RestorePreviousSyncCommand),
        // + with and without Shift, as one key has both on many layouts. The number pad's + and − count as these.
        (new(Key.OemPlus), replay => replay.ZoomInCommand),
        (new(Key.OemPlus, KeyModifiers.Shift), replay => replay.ZoomInCommand),
        (new(Key.OemMinus), replay => replay.ZoomOutCommand),
        (new(Key.D0), replay => replay.WholeRunCommand),
        (new(Key.NumPad0), replay => replay.WholeRunCommand),
        (new(Key.F), replay => replay.JumpToPlayheadCommand),
        (new(Key.F, KeyModifiers.Shift), replay => replay.NextFollowModeCommand),
        (new(Key.M), replay => replay.NextZoomedOutLookCommand),
        // mpv's speed keys.
        (new(Key.OemOpenBrackets), replay => replay.SlowDownCommand),
        (new(Key.OemCloseBrackets), replay => replay.SpeedUpCommand),
        (new(Key.Back), replay => replay.ResetSpeedCommand),
    ];

    /// <summary>
    /// Has <paramref name="window"/> take the keys and run them on the Replay it shows, which <paramref name="replay"/> gives
    /// (null when the window shows none just now). A window takes a key wherever its focus is, so a click that moved the
    /// focus off the screen never costs the keys.
    /// </summary>
    public static void Attach(Window window, Func<ReplayViewModel?> replay) =>
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => OnKeyDown(replay(), e), RoutingStrategies.Tunnel);

    private static void OnKeyDown(ReplayViewModel? replay, KeyEventArgs e)
    {
        if (e.Handled || e.Source is TextBox || replay is null)
        {
            return;
        }

        foreach (var (gesture, command) in Table)
        {
            if (gesture.Matches(e) && command(replay) is { } run && run.CanExecute(null))
            {
                run.Execute(null);
                e.Handled = true;
                return;
            }
        }
    }
}
