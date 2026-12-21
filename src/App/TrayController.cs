using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Platform;
using Runwind.ViewModels;
using Runwind.ViewModels.Recording;

namespace Runwind.App;

/// <summary>
/// The tray icon, shown for as long as Runwind runs: monochrome, with a red dot while a key records, and a menu with Show and Quit.
/// Clicking the icon restores the window. It shows no readiness: the one status icon in the window does that.
/// </summary>
public sealed class TrayController : IDisposable
{
    private readonly MainWindow _window;
    private readonly RecordingNowViewModel _recording;
    private readonly TrayIcon _icon;
    private readonly WindowIcon _idle = Load("tray.png");
    private readonly WindowIcon _recordingIcon = Load("tray-recording.png");

    public TrayController(MainWindow window, RecordingNowViewModel recording)
    {
        _window = window;
        _recording = recording;

        var show = new NativeMenuItem("Show");
        show.Click += (_, _) => _window.BringToFront();
        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => _window.RequestQuit();
        _icon = new TrayIcon
        {
            Icon = _idle,
            ToolTipText = "Runwind",
            Menu = [show, quit],
            IsVisible = true,
        };
        _icon.Clicked += (_, _) => _window.BringToFront();

        recording.PropertyChanged += OnRecordingChanged;
        Update();
        // Minimise goes to the tray, which is only a way back while the tray icon is there.
        window.MinimisesToTray = true;
    }

    /// <summary>The icon, for the application's <see cref="TrayIcons"/>.</summary>
    public TrayIcon Icon => _icon;

    public void Dispose()
    {
        _window.MinimisesToTray = false;
        _recording.PropertyChanged -= OnRecordingChanged;
        _icon.IsVisible = false;
        _icon.Dispose();
    }

    private void OnRecordingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RecordingNowViewModel.IsRecording) or nameof(RecordingNowViewModel.IsLogOnly) or nameof(RecordingNowViewModel.IsVideoStopped))
        {
            Update();
        }
    }

    private void Update()
    {
        // The red dot means video: a key with no video leaves the tray as it is, and the window shows the error.
        _icon.Icon = _recording.ShowsDot ? _recordingIcon : _idle;
        _icon.ToolTipText = _recording.IsRecording ? _recording.TooltipTitle : "Runwind";
    }

    private static WindowIcon Load(string name) => new(AssetLoader.Open(new Uri($"avares://runwind/Assets/{name}")));
}
