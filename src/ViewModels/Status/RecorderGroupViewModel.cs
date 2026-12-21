using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Tools;

namespace Runwind.ViewModels.Status;

/// <summary>
/// The Recorder group of the Status popover: shown only while Auto-record is on. Setup is not a wizard: the group lists every
/// check in the order it is fixed (WoW folder, Combat logging, gpu-screen-recorder, ffmpeg, Screen capture, Disk space), each
/// with its fix on its row, and drives the one status icon like any other component: errors red, degraded states amber.
/// Below the rows it says what the Recorder is doing and the warnings of a key that is running but isn't recorded.
/// Turning Auto-record on for the first time asks for the popover to open (<see cref="SetupRequested"/>).
/// </summary>
public sealed partial class RecorderGroupViewModel : ObservableObject
{
    /// <summary>The line shown while the WoW folder isn't known.</summary>
    public const string NotFound = "Not found · start WoW, or choose it";

    /// <summary>The Screen capture row until the game has run: KDE's picker comes up when the game does. Neutral, and it drives nothing.</summary>
    public const string PickerComing = "KDE asks which window to record when WoW starts";

    /// <summary>While the picker waits (amber): there is no time limit.</summary>
    public const string PickerWaiting = "Choose the World of Warcraft window in the KDE dialog";

    /// <summary>The picker was cancelled (red).</summary>
    public const string PickerDeclined = "Screen capture was declined";

    /// <summary>Capture didn't start, after its one automatic retry (red): Try again.</summary>
    public const string CaptureDidNotStart = CaptureFailure.DidNotStart;

    /// <summary>The portal isn't among gpu-screen-recorder's capture options (red).</summary>
    public const string NoPortal = "This desktop doesn't offer screen capture";

    private readonly RecorderSettingsSession _settings;
    private readonly IRecorderStatusSource _status;
    private readonly ICaptureEngine _capture;
    private readonly ICaptureControl _captureControl;
    private readonly ToolsSession _toolsSession;
    private readonly IFolderPicker _picker;
    private readonly IWowLogsLocator _locator;
    private readonly RecordingSettingsViewModel _recording;
    private readonly ToolViewModel _gpuScreenRecorder;
    private readonly ToolViewModel _ffmpeg;
    private readonly ILogger<RecorderGroupViewModel> _logger;
    private SynchronizationContext? _context;

    public RecorderGroupViewModel(
        RecorderSettingsSession settings,
        IRecorderStatusSource status,
        ICaptureEngine capture,
        ICaptureControl captureControl,
        ToolsSession toolsSession,
        IFolderPicker picker,
        IWowLogsLocator locator,
        CombatLoggingViewModel combatLogging,
        ToolsViewModel tools,
        RecordingSettingsViewModel recording,
        RecordingNowViewModel now,
        ILogger<RecorderGroupViewModel> logger)
    {
        Now = now;
        _settings = settings;
        _status = status;
        _capture = capture;
        _captureControl = captureControl;
        _toolsSession = toolsSession;
        _picker = picker;
        _locator = locator;
        _recording = recording;
        _gpuScreenRecorder = tools.Items.Single(tool => tool.Tool == Tool.GpuScreenRecorder);
        _ffmpeg = tools.Items.Single(tool => tool.Tool == Tool.Ffmpeg);
        CombatLogging = combatLogging;
        _logger = logger;
        _context = SynchronizationContext.Current;

        WowFolder = new RecorderRowViewModel("WoW folder");
        CombatLoggingRow = new RecorderRowViewModel("Combat logging");
        GpuScreenRecorder = new RecorderRowViewModel(_gpuScreenRecorder.Name);
        Ffmpeg = new RecorderRowViewModel(_ffmpeg.Name);
        ScreenCapture = new RecorderRowViewModel("Screen capture");
        DiskSpace = new RecorderRowViewModel("Disk space");
        Rows = [WowFolder, CombatLoggingRow, GpuScreenRecorder, Ffmpeg, ScreenCapture, DiskSpace];

        settings.Changed += (_, _) => Refresh();
        settings.AutoRecordFirstTurnedOn += (_, _) => SetupRequested?.Invoke(this, EventArgs.Empty);
        status.Changed += (_, _) => RefreshOnItsContext();
        capture.StateChanged += (_, _) => RefreshOnItsContext();
        combatLogging.Refreshed += (_, _) => Refresh();
        tools.Refreshed += (_, _) => Refresh();
        recording.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised when the group's state changed, so the status icon can follow.</summary>
    public event EventHandler? Refreshed;

    /// <summary>Raised when Auto-record is turned on for the first time: the popover opens by itself to show what still needs fixing.</summary>
    public event EventHandler? SetupRequested;

    /// <summary>The red dot the status icon becomes while a key records, and its tooltip.</summary>
    public RecordingNowViewModel Now { get; }

    /// <summary>Whether the group is listed at all: Auto-record is on.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    /// <summary>The Combat logging check, whose row is <see cref="CombatLoggingRow"/>: the Runwind addon and the warnings about the log.</summary>
    public CombatLoggingViewModel CombatLogging { get; }

    /// <summary>The checks in the order they are fixed: each row's fix unblocks the next.</summary>
    public IReadOnlyList<RecorderRowViewModel> Rows { get; }

    public RecorderRowViewModel WowFolder { get; }

    public RecorderRowViewModel CombatLoggingRow { get; }

    public RecorderRowViewModel GpuScreenRecorder { get; }

    public RecorderRowViewModel Ffmpeg { get; }

    /// <summary>Where capture stands with KDE's window picker: neutral until the game has run, amber while the picker waits, red when it was declined or the desktop has no portal, and a quiet Choose window again once it works.</summary>
    public RecorderRowViewModel ScreenCapture { get; }

    /// <summary>The recordings folder can be written to. The space left is added here by rolling storage.</summary>
    public RecorderRowViewModel DiskSpace { get; }

    /// <summary>The worst of the rows and of what the Recorder is doing: what the status icon follows.</summary>
    [ObservableProperty]
    public partial StatusState Overall { get; private set; } = StatusState.Ok;

    /// <summary>What the Recorder is doing, its icon: only while the game's folder is known.</summary>
    [ObservableProperty]
    public partial StatusState State { get; private set; } = StatusState.Ok;

    /// <summary>What the Recorder is doing, one line; empty while the game's folder isn't known.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>"Temporary recordings 63 of 100 GB · 412 GB free", or null before the pruner has looked at the disk.</summary>
    [ObservableProperty]
    public partial string? SpaceLine { get; private set; }

    /// <summary>"Under 10 GB free, no temporary recordings left to delete" while that holds, or null: an amber row.</summary>
    [ObservableProperty]
    public partial string? SpaceWarning { get; private set; }

    /// <summary>"HEVC isn't available, recording in H.264" while capture records in H.264 for want of the codec chosen, or null: an amber row.</summary>
    [ObservableProperty]
    public partial string? CodecWarning { get; private set; }

    /// <summary>More on what it is doing (what a warning means), or null.</summary>
    [ObservableProperty]
    public partial string? Detail { get; private set; }

    /// <summary>Whether the line of what the Recorder is doing is listed: the game's folder is known.</summary>
    [ObservableProperty]
    public partial bool HasActivity { get; private set; }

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
        HasActivity = IsVisible && LogsFolder is not null;
        (State, Summary, Detail) = Describe();
        (SpaceLine, SpaceWarning) = DescribeSpace();
        CodecWarning = IsVisible && _status.CodecFallbackFrom is { } codec ? $"{CaptureFormat.Label(codec)} isn't available, recording in {CaptureFormat.Label(VideoCodec.H264)}" : null;
        ShowWowFolder();
        ShowCombatLogging();
        ShowTool(GpuScreenRecorder, _gpuScreenRecorder);
        ShowTool(Ffmpeg, _ffmpeg);
        ShowScreenCapture();
        ShowDiskSpace();
        Overall = IsVisible ? Worst() : StatusState.Ok;
        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    // Errors first, then warnings; a check still being made drives nothing.
    private StatusState Worst()
    {
        var states = Rows.Select(row => row.State).Append(HasActivity ? State : StatusState.Ok).Append(SpaceWarning is null ? StatusState.Ok : StatusState.Warning).Append(CodecWarning is null ? StatusState.Ok : StatusState.Warning).ToList();
        if (states.Any(state => state is StatusState.Error or StatusState.Missing))
        {
            return StatusState.Error;
        }

        return states.Contains(StatusState.Warning) ? StatusState.Warning : StatusState.Ok;
    }

    private void ShowWowFolder()
    {
        if (LogsFolder is null)
        {
            WowFolder.Show(StatusState.Warning, message: NotFound, hint: FolderError, fixLabel: "Choose folder…", fix: ChooseFolderCommand);
            return;
        }

        WowFolder.Show(StatusState.Ok, "Found", tooltip: $"Following the combat log in {LogsFolder}");
    }

    private void ShowCombatLogging()
    {
        if (CombatLogging is not { IsVisible: true } check)
        {
            CombatLoggingRow.Show(StatusState.Ok, "Needs the WoW folder");
            return;
        }

        CombatLoggingRow.Show(
            check.State,
            value: check.IsWarning ? string.Empty : check.Summary,
            message: check.IsWarning ? check.Summary : null,
            hint: check.Detail,
            fixLabel: "Install addon",
            fix: check.CanInstall ? check.InstallCommand : null);
    }

    // A tool that can't be used is red: "Not found" with a generic install hint, or "Too old". Change… points Runwind at a real copy.
    private static void ShowTool(RecorderRowViewModel row, ToolViewModel tool)
    {
        switch (tool.State)
        {
            case StatusState.Missing:
                row.Show(StatusState.Missing, tool.Version, message: tool.Line, hint: tool.InstallHint, tooltip: tool.Path, fixLabel: "Change…", fix: tool.ChangeCommand);
                break;
            case StatusState.Ok:
                row.Show(StatusState.Ok, tool.Version, tooltip: tool.Path);
                break;
            default:
                row.Show(StatusState.Busy);
                break;
        }
    }

    [RelayCommand]
    private async Task TryAgainAsync()
    {
        await RunAsync(() => _captureControl.TryAgainAsync(CancellationToken.None), "Capture could not be started again");
    }

    [RelayCommand]
    private async Task ChooseWindowAgainAsync()
    {
        await RunAsync(() => _captureControl.ChooseWindowAgainAsync(CancellationToken.None), "The window choice could not be asked again");
        Refresh();
    }

    // The edge of a command: whatever the Recorder throws is logged, never unobserved.
    private async Task RunAsync(Func<Task> ask, string failure)
    {
        try
        {
            await ask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{Failure}", failure);
        }
    }

    // No portal beats everything: nothing can be asked of a desktop without one. Capture's own states come from the engine; a picker
    // that waits or a capture that runs is newer than a failure still on show, which a start that works clears at once.
    private void ShowScreenCapture()
    {
        if (_toolsSession.RecorderInfo is { } info && !info.CaptureOptions.HasFlag(RecorderCaptureOptions.Portal))
        {
            ScreenCapture.Show(StatusState.Error, message: NoPortal);
            return;
        }

        switch (_capture.State)
        {
            case CaptureState.Declined:
                ScreenCapture.Show(StatusState.Error, message: PickerDeclined, fixLabel: "Try again", fix: TryAgainCommand);
                break;
            case not (CaptureState.PickerWaiting or CaptureState.Running) when _status.CaptureFailure is { } failure:
                ScreenCapture.Show(StatusState.Error, message: CaptureDidNotStart, tooltip: failure.Reason, fixLabel: "Try again", fix: TryAgainCommand);
                break;
            case CaptureState.PickerWaiting:
                ScreenCapture.Show(StatusState.Warning, message: PickerWaiting);
                break;
            case CaptureState.Running:
                ScreenCapture.Show(StatusState.Ok, fixLabel: "Choose window again", fix: ChooseWindowAgainCommand);
                break;
            default:
                // Idle: with a window chosen already the picker doesn't come again, and the user can still fix a wrong pick.
                if (_captureControl.HasChosenWindow)
                {
                    ScreenCapture.Show(StatusState.Ok, fixLabel: "Choose window again", fix: ChooseWindowAgainCommand);
                }
                else
                {
                    ScreenCapture.Show(StatusState.Ok, hint: PickerComing);
                }

                break;
        }
    }

    private void ShowDiskSpace()
    {
        if (_recording.ShowsFolderError)
        {
            DiskSpace.Show(StatusState.Error, message: _recording.FolderError, fixLabel: "Change…", fix: _recording.ChangeFolderCommand);
            return;
        }

        DiskSpace.Show(StatusState.Ok, _recording.FolderShown, tooltip: _recording.FolderPath);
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
        if (!HasActivity)
        {
            return (StatusState.Ok, string.Empty, null);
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
