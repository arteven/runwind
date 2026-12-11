using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// The one window: the current screen above the status bar. The Library is home; Settings is a
/// page it opens and returns from.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;

    public ShellViewModel(WarcraftLogsSession session, LibraryViewModel library, SettingsViewModel settings, StatusBarViewModel statusBar)
    {
        _session = session;
        Library = library;
        Settings = settings;
        StatusBar = statusBar;
        CurrentScreen = library;

        library.SettingsRequested += (_, _) => ShowSettings();
        statusBar.SettingsRequested += (_, _) => ShowSettings();
        settings.BackRequested += (_, _) => CurrentScreen = Library;
    }

    public LibraryViewModel Library { get; }

    public SettingsViewModel Settings { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <summary>The screen shown: <see cref="Library"/> or <see cref="Settings"/>.</summary>
    [ObservableProperty]
    public partial object CurrentScreen { get; private set; }

    /// <summary>Starts the app: reads the saved Warcraft Logs client and checks it.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => _session.LoadSavedAsync(cancellationToken);

    private void ShowSettings()
    {
        if (CurrentScreen != Settings)
        {
            Settings.Opened();
            CurrentScreen = Settings;
        }
    }
}
