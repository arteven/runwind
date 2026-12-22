using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Tools;

namespace Runwind.ViewModels.Status;

/// <summary>
/// The bar at the bottom of every screen: one overall icon, the component list behind it and the app version.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;
    private readonly WarcraftLogsBudget _budget;
    private readonly TimeProvider _timeProvider;

    public StatusBarViewModel(WarcraftLogsSession session, WarcraftLogsBudget budget, TimeProvider timeProvider, AppInfo appInfo, GameDataViewModel gameData, ToolsViewModel tools, RecorderGroupViewModel recorder)
    {
        GameData = gameData;
        Recorder = recorder;
        Tools = tools;
        _session = session;
        _budget = budget;
        _timeProvider = timeProvider;
        AppVersion = appInfo.Version;
        WarcraftLogs = new StatusComponentViewModel("Warcraft Logs");
        Components = [WarcraftLogs];

        session.StatusChanged += (_, _) => Refresh();
        budget.Changed += (_, _) => Refresh();
        gameData.Refreshed += (_, _) => RefreshOverall();
        tools.Refreshed += (_, _) => RefreshOverall();
        recorder.Refreshed += (_, _) => RefreshOverall();
        recorder.Now.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(RecordingNowViewModel.IsLogOnly) or nameof(RecordingNowViewModel.IsVideoStopped))
            {
                RefreshOverall();
            }
        };
        recorder.SetupRequested += (_, _) => Open();
        Refresh();
    }

    /// <summary>Raised when the user asks for Settings from the popover.</summary>
    public event EventHandler? SettingsRequested;

    public string AppVersion { get; }

    public StatusComponentViewModel WarcraftLogs { get; }

    public IReadOnlyList<StatusComponentViewModel> Components { get; }

    /// <summary>The game-data sources' lines, and "Update game data".</summary>
    public GameDataViewModel GameData { get; }

    /// <summary>The Recorder group: first in the popover, and listed only while Auto-record is on.</summary>
    public RecorderGroupViewModel Recorder { get; }

    /// <summary>The tools' lines.</summary>
    public ToolsViewModel Tools { get; }

    /// <summary>
    /// Busy while game data is on its way, whatever else is up; otherwise the worst state of any component:
    /// error, then warning, then busy, else ok.
    /// </summary>
    [ObservableProperty]
    public partial StatusState Overall { get; private set; }

    /// <summary>Whether the component list is open. Clicking the icon opens it; hovering does not.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [RelayCommand]
    private void ToggleOpen()
    {
        if (IsOpen)
        {
            IsOpen = false;
        }
        else
        {
            Open();
        }
    }

    // Looks again at what the popover shows, so that it is current, and opens it.
    private void Open()
    {
        if (!IsOpen)
        {
            GameData.Refresh();
            Tools.Recheck();
        }

        IsOpen = true;
    }

    [RelayCommand]
    private void OpenSettings()
    {
        IsOpen = false;
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        WarcraftLogs.Show(StatusDescription.Of(_session.Status, _budget, _timeProvider));
        RefreshOverall();
    }

    private void RefreshOverall() => Overall = GameData.Sources.Any(source => source.State == StatusState.Busy)
        ? StatusState.Busy
        : Worst(Components.Select(component => component.State).Concat(GameData.Sources.Select(source => source.Overall)).Append(Tools.Overall).Append(Recorder.IsVisible ? Recorder.Overall : StatusState.Ok)
            .Append(Recorder.Now.ShowsErrorIcon ? StatusState.Error : StatusState.Ok)); // a key without video, or whose video stopped: the error icon replaces the red dot

    private static StatusState Worst(IEnumerable<StatusState> states)
    {
        var all = states.ToList();
        foreach (var state in new[] { StatusState.Error, StatusState.Warning, StatusState.Busy })
        {
            if (all.Contains(state))
            {
                return state;
            }
        }

        return StatusState.Ok;
    }
}
