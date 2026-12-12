using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels.Status;

/// <summary>
/// The bar at the bottom of every screen: one overall icon, the component list behind it and the app version.
/// </summary>
public sealed partial class StatusBarViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;
    private readonly WarcraftLogsBudget _budget;
    private readonly TimeProvider _timeProvider;

    public StatusBarViewModel(WarcraftLogsSession session, WarcraftLogsBudget budget, TimeProvider timeProvider, AppInfo appInfo)
    {
        _session = session;
        _budget = budget;
        _timeProvider = timeProvider;
        AppVersion = appInfo.Version;
        WarcraftLogs = new StatusComponentViewModel("Warcraft Logs");
        Components = [WarcraftLogs];

        session.StatusChanged += (_, _) => Refresh();
        budget.Changed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised when the user asks for Settings from the popover.</summary>
    public event EventHandler? SettingsRequested;

    public string AppVersion { get; }

    public StatusComponentViewModel WarcraftLogs { get; }

    public IReadOnlyList<StatusComponentViewModel> Components { get; }

    /// <summary>The worst state of any component: error, then warning, then busy, else ok.</summary>
    [ObservableProperty]
    public partial StatusState Overall { get; private set; }

    /// <summary>Whether the component list is open. Clicking the icon opens it; hovering does not.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [RelayCommand]
    private void ToggleOpen() => IsOpen = !IsOpen;

    [RelayCommand]
    private void OpenSettings()
    {
        IsOpen = false;
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        WarcraftLogs.Show(StatusDescription.Of(_session.Status, _budget, _timeProvider));
        Overall = Worst(Components.Select(component => component.State));
    }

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
