using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Runwind.App.Controls.Video;
using Runwind.App.Views;
using Runwind.Core.Settings;
using Runwind.Playback.Mpv;
using Runwind.ViewModels.Replay;

namespace Runwind.App;

/// <summary>
/// The video in a window of its own, for a second monitor. It shows only the picture, the Footage picker, the clock and Dock:
/// the Replay stays whole in the main window, and every Replay key pressed here runs on it.
/// </summary>
public partial class VideoWindow : Window
{
    public VideoWindow()
    {
        InitializeComponent();
        ReplayKeys.Attach(this, () => IsAsking() ? null : DataContext as ReplayViewModel);
        Stage.SizeChanged += (_, e) => FitPicture(e.NewSize);
    }

    /// <param name="player">The player whose video this draws; null draws only the placeholder.</param>
    /// <param name="mode">How the video is drawn.</param>
    public VideoWindow(MpvFootagePlayer? player, VideoRenderMode mode)
        : this()
    {
        SetValue(VideoSurface.PlayerProperty, player);
        UseVideoRender(mode);
    }

    /// <summary>True while the main window asks a question: no key runs on the Replay behind it.</summary>
    public Func<bool> IsAsking { get; init; } = () => false;

    /// <summary>How the video surface draws, as the view settings say.</summary>
    public void UseVideoRender(VideoRenderMode mode) => SetValue(VideoSurface.RenderModeProperty, mode);

    // The keys work as soon as the window is up, without a click to focus it first.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
    }

    // Choosing Footage closes the picker, and the keys go on working. Posted: a button raises Click
    // before it runs its command, and a picker closed here would take the command away with it.
    private void OnFootageChosen(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        FootagePicker.Flyout?.Hide();
        Focus();
    });

    // The largest 16:9 picture the stage holds, centred.
    private void FitPicture(Size stage)
    {
        var width = Math.Min(stage.Width, stage.Height * 16 / 9);
        VideoHost.Width = Math.Round(width);
        VideoHost.Height = Math.Round(width * 9 / 16);
    }
}
