using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Runwind.ViewModels;
using Runwind.ViewModels.Replay;

namespace Runwind.App;

// The video's own window follows the Shell: it is up while a Replay says its video is detached, and goes with it.
public partial class MainWindow
{
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_shell is not null)
        {
            _shell.PropertyChanged -= OnShellChanged;
            _shell.QuitApproved -= OnQuitApproved;
        }

        _shell = DataContext as ShellViewModel;
        if (_shell is not null)
        {
            _shell.PropertyChanged += OnShellChanged;
            _shell.QuitApproved += OnQuitApproved;
        }

        ShowVideoWindowFor(_shell?.DetachedReplay);
    }

    protected override void OnClosed(EventArgs e)
    {
        CloseVideoWindow();
        base.OnClosed(e);
    }

    // Stop and quit was chosen: the Recorder stops the Recording cleanly as the app goes down, so the window just closes.
    private void OnQuitApproved(object? sender, EventArgs e)
    {
        _quitApproved = true;
        Close();
    }

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.DetachedReplay))
        {
            ShowVideoWindowFor(_shell?.DetachedReplay);
        }
    }

    private void ShowVideoWindowFor(ReplayViewModel? replay)
    {
        if (VideoWindow is null ? replay is null : ReferenceEquals(VideoWindow.DataContext, replay))
        {
            return;
        }

        CloseVideoWindow();
        if (replay is null)
        {
            return;
        }

        var window = new VideoWindow(_player, _render) { DataContext = replay, IsAsking = () => _shell?.RemoveConfirmation is not null || _shell?.QuitConfirmation is not null };
        // Closing it by its own close button docks the video, as Dock does.
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(VideoWindow, window))
            {
                VideoWindow = null;
                replay.DockCommand.Execute(null);
            }
        };
        VideoWindow = window;
        PlaceOnAnotherScreen(window);
        window.Show();
    }

    // Closes the video window without docking: the Replay already has, or is gone.
    private void CloseVideoWindow()
    {
        if (VideoWindow is { } window)
        {
            VideoWindow = null;
            window.Close();
        }
    }

    // A second monitor is what the window is for: it opens on one if there is, else beside the main window's centre.
    private void PlaceOnAnotherScreen(VideoWindow window)
    {
        var current = Screens.ScreenFromWindow(this);
        var other = Screens.All.FirstOrDefault(screen => screen != current);
        if (other is null)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        var scaling = other.Scaling;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = Math.Min(window.Width, other.WorkingArea.Width / scaling);
        window.Height = Math.Min(window.Height, other.WorkingArea.Height / scaling);
        window.Position = other.WorkingArea.Position;
    }
}
