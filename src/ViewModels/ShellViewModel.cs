using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Library;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// The one window: the current screen above the status bar. The Library is home; Settings and a
/// Run's Replay are pages it opens and returns from.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;
    private readonly ReplayViewModelFactory _replays;

    public ShellViewModel(WarcraftLogsSession session, LibraryViewModel library, SettingsViewModel settings, StatusBarViewModel statusBar, ReplayViewModelFactory replays)
    {
        _session = session;
        _replays = replays;
        Library = library;
        Settings = settings;
        StatusBar = statusBar;
        CurrentScreen = library;

        library.SettingsRequested += (_, _) => ShowSettings();
        statusBar.SettingsRequested += (_, _) => ShowSettings();
        settings.BackRequested += (_, _) => CurrentScreen = Library;
        library.ReplayRequested += (_, run) => ShowReplay(run);
    }

    public LibraryViewModel Library { get; }

    public SettingsViewModel Settings { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <summary>The screen shown: <see cref="Library"/>, <see cref="Settings"/> or a <see cref="ReplayViewModel"/>.</summary>
    [ObservableProperty]
    public partial object CurrentScreen { get; private set; }

    /// <summary>Starts the app: reads the Library from disk, then the saved Warcraft Logs client, and checks it.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await Library.LoadAsync(cancellationToken);
        await _session.LoadSavedAsync(cancellationToken);
    }

    /// <summary>Opens a Run's Replay and starts building it. Back returns to the Library.</summary>
    public void ShowReplay(RunRecord run)
    {
        if (CurrentScreen is ReplayViewModel open)
        {
            // One Replay at a time: the one on screen goes before the next opens.
            CloseReplay(open);
        }

        var replay = _replays.Create(run);
        replay.BackRequested += (_, _) =>
        {
            CloseReplay(replay);
            CurrentScreen = Library;
        };
        CurrentScreen = replay;
        replay.StartLoading();
    }

    private static void CloseReplay(ReplayViewModel replay) => replay.Dispose();

    private void ShowSettings()
    {
        if (CurrentScreen != Settings)
        {
            Settings.Opened();
            CurrentScreen = Settings;
        }
    }
}
