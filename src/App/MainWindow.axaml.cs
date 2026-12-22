using Avalonia;
using Avalonia.Controls;
using Runwind.App.Controls.Video;
using Runwind.App.Views;
using Runwind.Core.Footage;
using Runwind.Core.Settings;
using Runwind.Playback.Mpv;
using Runwind.ViewModels;
using Runwind.ViewModels.Replay;

namespace Runwind.App;

public partial class MainWindow : Window
{
    private readonly MpvFootagePlayer? _player;
    private VideoRenderMode _render = VideoRenderModes.Default;
    private ShellViewModel? _shell;
    private bool _quitApproved;

    public MainWindow()
    {
        InitializeComponent();
        // Wherever the focus is in this window, while it shows a Replay. Not while a question is asked: the keys are its own.
        ReplayKeys.Attach(this, () => DataContext is ShellViewModel { RemoveConfirmation: null, QuitConfirmation: null, CurrentScreen: ReplayViewModel replay } ? replay : null);
    }

    /// <summary>The window whose video surfaces draw <paramref name="player"/>'s video.</summary>
    public MainWindow(IFootagePlayer player)
        : this()
    {
        // Only mpv draws: any other player (the scripted one of a design scene) leaves the placeholder.
        _player = player as MpvFootagePlayer;
        SetValue(VideoSurface.PlayerProperty, _player);
    }

    /// <summary>The window the Replay's video is in while it is detached, or null while it is docked.</summary>
    public VideoWindow? VideoWindow { get; private set; }

    /// <summary>How the video surfaces draw, as the view settings say.</summary>
    public void UseVideoRender(VideoRenderMode mode)
    {
        _render = mode;
        SetValue(VideoSurface.RenderModeProperty, mode);
        VideoWindow?.UseVideoRender(mode);
    }

    /// <summary>True while a tray icon is there to come back by: minimising then hides the window instead of leaving it in the task bar.</summary>
    public bool MinimisesToTray { get; set; }

    /// <summary>
    /// Quits as × does: at once, or after the question while a key records. The window comes forward first, so the question is seen.
    /// </summary>
    public void RequestQuit()
    {
        BringToFront();
        Close();
    }

    /// <summary>Quits without the question, for a quit nobody is at the window to answer: the host is stopping (Ctrl+C, SIGTERM).</summary>
    public void QuitWithoutAsking()
    {
        _quitApproved = true;
        Close();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && MinimisesToTray && WindowState == WindowState.Minimized)
        {
            Hide();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        // The session ending can't be argued with; the app's own quit has been answered already.
        if (e.CloseReason == WindowCloseReason.OSShutdown || _quitApproved || _shell is not { } shell)
        {
            return;
        }

        if (!shell.RequestQuit())
        {
            e.Cancel = true;
        }
    }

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
