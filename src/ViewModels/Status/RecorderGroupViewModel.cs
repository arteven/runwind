using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.ViewModels.Recording;

namespace Runwind.ViewModels.Status;

/// <summary>
/// The Recorder group of the Status popover: shown only while Auto-record is on. It says whether the Recorder can follow
/// the combat log (the game's folder is known), what it is doing, and the warnings of a key that is running but isn't recorded.
/// </summary>
public sealed partial class RecorderGroupViewModel : ObservableObject
{
    /// <summary>The line shown while the WoW folder isn't known.</summary>
    public const string NotFound = "Not found · start WoW, or choose it";

    private readonly RecorderSettingsSession _settings;
    private readonly IRecorderStatusSource _status;
    private readonly IFolderPicker _picker;
    private readonly IWowLogsLocator _locator;
    private readonly ILogger<RecorderGroupViewModel> _logger;
    private SynchronizationContext? _context;

    public RecorderGroupViewModel(
        RecorderSettingsSession settings,
        IRecorderStatusSource status,
        IFolderPicker picker,
        IWowLogsLocator locator,
        CombatLoggingViewModel combatLogging,
        RecordingNowViewModel now,
        ILogger<RecorderGroupViewModel> logger)
    {
        Now = now;
        _settings = settings;
        _status = status;
        _picker = picker;
        _locator = locator;
        CombatLogging = combatLogging;
        _logger = logger;
        _context = SynchronizationContext.Current;

        settings.Changed += (_, _) => Refresh();
        status.Changed += (_, _) => RefreshOnItsContext();
        combatLogging.Refreshed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised when the group's state changed, so the status icon can follow.</summary>
    public event EventHandler? Refreshed;

    /// <summary>The red dot the status icon becomes while a key records, and its tooltip.</summary>
    public RecordingNowViewModel Now { get; }

    /// <summary>Whether the group is listed at all: Auto-record is on.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    /// <summary>The Combat logging row: the Runwind addon and the warnings about the log.</summary>
    public CombatLoggingViewModel CombatLogging { get; }

    /// <summary>The worst of the group's own state and its Combat logging row: what the status icon follows.</summary>
    [ObservableProperty]
    public partial StatusState Overall { get; private set; } = StatusState.Ok;

    [ObservableProperty]
    public partial StatusState State { get; private set; } = StatusState.Ok;

    /// <summary>The state in words, one line.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>"Temporary recordings 63 of 100 GB · 412 GB free", or null before the pruner has looked at the disk.</summary>
    [ObservableProperty]
    public partial string? SpaceLine { get; private set; }

    /// <summary>"Under 10 GB free, no temporary recordings left to delete" while that holds, or null: an amber row.</summary>
    [ObservableProperty]
    public partial string? SpaceWarning { get; private set; }

    /// <summary>More on the state (what a warning means), or null.</summary>
    [ObservableProperty]
    public partial string? Detail { get; private set; }

    /// <summary>Whether "Choose folder…" is offered: the game's folder isn't known.</summary>
    [ObservableProperty]
    public partial bool CanChooseFolder { get; private set; }

    /// <summary>The folder the combat log is followed in, for its tooltip; null while none is known.</summary>
    [ObservableProperty]
    public partial string? LogsFolder { get; private set; }

    /// <summary>Why the folder just chosen was refused, or null.</summary>
    [ObservableProperty]
    public partial string? FolderError { get; private set; }

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        switch (await _picker.PickFolderAsync("Choose the WoW folder", _settings.WowLogsFolder, CancellationToken.None))
        {
            case FolderPick.Chosen chosen:
                if (await _locator.FindLogsFolderAsync(chosen.Path, CancellationToken.None) is { } logs)
                {
                    FolderError = null;
                    await _settings.SetWowLogsFolderAsync(logs, CancellationToken.None);
                }
                else
                {
                    _logger.LogInformation("{Folder} was chosen as the WoW folder but is none", chosen.Path);
                    FolderError = "That isn't a WoW folder. Choose the WoW folder, its _retail_ folder or its Logs folder.";
                    Refresh();
                }

                break;
            case FolderPick.Unavailable unavailable:
                FolderError = unavailable.Reason;
                Refresh();
                break;
        }
    }

    // The Recorder works on its own thread; what it reports is shown on the one the screen was made on.
    private void RefreshOnItsContext()
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }

    private void Refresh()
    {
        _context ??= SynchronizationContext.Current;
        IsVisible = _settings.AutoRecord;
        LogsFolder = _settings.WowLogsFolder;
        CanChooseFolder = IsVisible && LogsFolder is null;
        (State, Summary, Detail) = Describe();
        (SpaceLine, SpaceWarning) = DescribeSpace();
        Overall = IsVisible && (SpaceWarning is not null || CombatLogging is { IsVisible: true, State: StatusState.Warning }) ? StatusState.Warning : State;
        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    private (string? Line, string? Warning) DescribeSpace()
    {
        if (!IsVisible || _status.Storage is not { } storage)
        {
            return (null, null);
        }

        var line = $"Temporary recordings {StorageText.Gb(storage.TemporaryBytes)} of {StorageText.Gb(storage.Limits.CapBytes)} GB · {StorageText.Gb(storage.FreeBytes)} GB free";
        var warning = storage.FloorUnmet
            ? $"Under {StorageText.Gb(storage.Limits.FloorBytes)} GB free, no temporary recordings left to delete"
            : null;
        return (line, warning);
    }

    private (StatusState State, string Summary, string? Detail) Describe()
    {
        if (!IsVisible)
        {
            return (StatusState.Ok, string.Empty, null);
        }

        if (LogsFolder is null)
        {
            return (StatusState.Warning, NotFound, FolderError);
        }

        return _status.Current switch
        {
            RecorderStatus.Recording recording => (StatusState.Ok, $"Recording {recording.Key.Dungeon} +{recording.Key.Level}", null),
            RecorderStatus.Following { Warning: RecordingWarning.KeyRunningWhenRunwindOpened } =>
                (StatusState.Warning, "A key was already running when Runwind opened", "It isn't recorded. The next key will be."),
            RecorderStatus.Following { Warning: RecordingWarning.KeyRunningWhenLoggingStarted } =>
                (StatusState.Warning, "Logging started mid-key", "It isn't recorded. The next key will be."),
            RecorderStatus.Following => (StatusState.Ok, "Following the combat log", null),
            _ => (StatusState.Ok, "Starting", null),
        };
    }
}
