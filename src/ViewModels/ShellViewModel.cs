using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Recording;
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
    private readonly RunLibrary _runLibrary;
    private readonly ToolsSession _tools;
    private ReplayViewModel? _replay;

    // The Run the Replay is of.
    private RunId? _replayOf;
    private object _behindSettings;

    public ShellViewModel(WarcraftLogsSession session, LibraryViewModel library, SettingsViewModel settings, StatusBarViewModel statusBar, ReplayViewModelFactory replays, ViewSettingsSession viewSettings, GameDataSession gameData, RunLibrary runLibrary, ToolsSession tools, FootageStatuses footageStatuses)
    {
        _tools = tools;
        _gameData = gameData;
        _runLibrary = runLibrary;
        _session = session;
        _replays = replays;
        _viewSettings = viewSettings;
        _behindSettings = library;
        Library = library;
        Settings = settings;
        StatusBar = statusBar;
        CurrentScreen = library;

        // The question is about a key that records: once it has ended there is nothing to stop, so the question goes.
        library.ActiveRecording.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RecordingNowViewModel.IsRecording) && !library.ActiveRecording.IsRecording)
            {
                QuitConfirmation = null;
            }
        };
        library.SettingsRequested += (_, _) => ShowSettings();
        footageStatuses.SetPathRequested += (_, _) => ShowSettings(SettingsSection.Tools);
        statusBar.SettingsRequested += (_, _) => ShowSettings();
        settings.BackRequested += (_, _) => CurrentScreen = _behindSettings;
        library.ReplayRequested += (_, run) => ShowReplay(run);
        library.RemoveRequested += (_, run) => AskToRemove(run);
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

    /// <summary>The question asked before a Run is removed, over whatever screen is shown; null when nothing is asked. The one dialog in the app.</summary>
    [ObservableProperty]
    public partial RemoveRunViewModel? RemoveConfirmation { get; private set; }

    /// <summary>The question asked before the app quits while a key records, over whatever screen is shown; null when nothing is asked.</summary>
    [ObservableProperty]
    public partial QuitWhileRecordingViewModel? QuitConfirmation { get; private set; }

    /// <summary>Raised when the app may quit now: nothing was recording, or the user chose Stop and quit.</summary>
    public event EventHandler? QuitApproved;

    /// <summary>
    /// Asks to quit, from × on the window or Quit in the tray. Returns true when nothing records, so the caller closes the window at once.
    /// While a key records it returns false and puts <see cref="QuitConfirmation"/> up instead: Stop and quit then raises
    /// <see cref="QuitApproved"/>, Cancel takes the question down and leaves the key recording.
    /// </summary>
    public bool RequestQuit()
    {
        if (!Library.ActiveRecording.IsRecording)
        {
            return true;
        }

        if (QuitConfirmation is null)
        {
            var confirmation = new QuitWhileRecordingViewModel();
            confirmation.Cancelled += (_, _) => QuitConfirmation = null;
            confirmation.Confirmed += (_, _) =>
            {
                QuitConfirmation = null;
                QuitApproved?.Invoke(this, EventArgs.Empty);
            };
            QuitConfirmation = confirmation;
        }

        return false;
    }

    /// <summary>
    /// Starts the app: reads the view settings, the Library and the game data from disk, then the saved Warcraft Logs
    /// client, and checks it. Game data that is missing or old downloads in the background meanwhile
    /// (<see cref="GameDataSession.UpdateTask"/>); nothing waits for it.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _viewSettings.LoadAsync(cancellationToken);
        await Settings.Recording.LoadAsync(cancellationToken);
        // The tools are looked for in the background: what needs one waits for its own.
        _ = _tools.CheckAllAsync(cancellationToken);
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
        _replayOf = run.Id;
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
        replay.RemoveRequested += (_, removing) => AskToRemove(removing);
        CurrentScreen = replay;
        replay.StartLoading();
    }

    private void AskToRemove(RunRecord run)
    {
        var confirmation = new RemoveRunViewModel(run, _runLibrary);
        confirmation.Cancelled += (_, _) => RemoveConfirmation = null;
        confirmation.Removed += (_, _) =>
        {
            RemoveConfirmation = null;
            LeaveReplayOf(run.Id);
        };
        RemoveConfirmation = confirmation;
    }

    // A removed Run has no Replay: the Library takes its place.
    private void LeaveReplayOf(RunId run)
    {
        if (_replay is not { } replay || _replayOf != run)
        {
            return;
        }

        DetachedReplay = null;
        replay.Dispose();
        _replay = null;
        if (CurrentScreen == replay)
        {
            CurrentScreen = Library;
        }

        if (_behindSettings == replay)
        {
            _behindSettings = Library;
        }
    }

    private void ShowSettings(SettingsSection? section = null)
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
            Settings.Opened(section);
            CurrentScreen = Settings;
        }
    }
}
