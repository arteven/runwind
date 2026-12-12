using Avalonia.Controls;
using Runwind.App.Controls.Video;
using Runwind.Core.Footage;
using Runwind.Core.Settings;
using Runwind.Playback.Mpv;

namespace Runwind.App;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    /// <summary>The window whose video surfaces draw <paramref name="player"/>'s video.</summary>
    public MainWindow(IFootagePlayer player)
        : this() =>
        // Only mpv draws: any other player (the scripted one of a design scene) leaves the placeholder.
        SetValue(VideoSurface.PlayerProperty, player as MpvFootagePlayer);

    /// <summary>How the video surfaces draw, as the view settings say.</summary>
    public void UseVideoRender(VideoRenderMode mode) => SetValue(VideoSurface.RenderModeProperty, mode);

    /// <summary>Shows the window and takes focus: what a second launch of the app asks for.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();
    }
}
