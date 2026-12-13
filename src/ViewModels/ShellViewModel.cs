using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Settings;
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
    private readonly ViewSettingsSession _viewSettings;
    private readonly GameDataSession _gameData;
    private ReplayViewModel? _replay;
    private object _behindSettings;

    public ShellViewModel(WarcraftLogsSession session, LibraryViewModel library, SettingsViewModel settings, StatusBarViewModel statusBar, ReplayViewModelFactory replays, ViewSettingsSession viewSettings, GameDataSession gameData)
    {
        _gameData = gameData;
        _session = session;
        _replays = replays;
        _viewSettings = viewSettings;
        _behindSettings = library;
        Library = library;
        Settings = settings;
        StatusBar = statusBar;
        CurrentScreen = library;

        library.SettingsRequested += (_, _) => ShowSettings();
        statusBar.SettingsRequested += (_, _) => ShowSettings();
        settings.BackRequested += (_, _) => CurrentScreen = _behindSettings;
        library.ReplayRequested += (_, run) => ShowReplay(run);
    }

    public LibraryViewModel Library { get; }

    public SettingsViewModel Settings { get; }

    public StatusBarViewModel StatusBar { get; }

    /// <summary>The screen shown: <see cref="Library"/>, <see cref="Settings"/> or a <see cref="ReplayViewModel"/>.</summary>
    [ObservableProperty]
    public partial object CurrentScreen { get; private set; }

    /// <summary>
    /// The Replay whose video is in its own window, or null. The window follows this, not the screen shown: the video
    /// stays up while Settings is open over its Replay, and goes with the Replay when it is left.
    /// </summary>
    [ObservableProperty]
    public partial ReplayViewModel? DetachedReplay { get; private set; }

    /// <summary>
    /// Starts the app: reads the view settings, the Library and the game data from disk, then the saved Warcraft Logs
    /// client, and checks it. Game data that is missing or old downloads in the background meanwhile
    /// (<see cref="GameDataSession.UpdateTask"/>); nothing waits for it.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _viewSettings.LoadAsync(cancellationToken);
        await Library.LoadAsync(cancellationToken);
        await _gameData.LoadAsync(cancellationToken);
        _ = _gameData.UpdateIfDueAsync(cancellationToken);
        await _session.LoadSavedAsync(cancellationToken);
    }

    /// <summary>Opens a Run's Replay and starts building it. Back returns to the Library.</summary>
    public void ShowReplay(RunRecord run)
    {
        // One Replay at a time: the open one goes before the next opens.
        _replay?.Dispose();
        DetachedReplay = null;
        Library.DismissOpeningLines();

        var replay = _replay = _replays.Create(run);
        replay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ReplayViewModel.IsDetached) && ReferenceEquals(replay, _replay))
            {
                DetachedReplay = replay.IsDetached ? replay : null;
            }
        };
        replay.BackRequested += (_, _) =>
        {
            DetachedReplay = null;
            replay.Dispose();
            CurrentScreen = Library;
        };
        replay.SettingsRequested += (_, _) => ShowSettings();
        CurrentScreen = replay;
        replay.StartLoading();
    }

    private void ShowSettings()
    {
        if (CurrentScreen != Settings)
        {
            // Back returns here. A Replay stays open behind Settings, so a timeline setting can be seen
            // to apply; it is paused, as nobody is watching it.
            _behindSettings = CurrentScreen;
            if (CurrentScreen == Library)
            {
                Library.DismissOpeningLines();
            }

            (CurrentScreen as ReplayViewModel)?.Pause();
            Settings.Opened();
            CurrentScreen = Settings;
        }
    }
}
