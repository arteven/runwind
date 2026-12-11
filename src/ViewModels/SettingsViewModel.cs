using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// Settings, a full page. Its sections are stacked; later tickets add theirs as their settings arrive.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;

    public SettingsViewModel(WarcraftLogsSession session)
    {
        _session = session;
        WarcraftLogsForm = new ClientFormViewModel(session, changesSavedClient: true);
        WarcraftLogsStatus = new StatusComponentViewModel("Warcraft Logs");
        session.StatusChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised when the user asks to go back (the arrow).</summary>
    public event EventHandler? BackRequested;

    /// <summary>The Warcraft Logs section: the client form.</summary>
    public ClientFormViewModel WarcraftLogsForm { get; }

    /// <summary>The Warcraft Logs section's status icon, with the reason behind it for the tooltip.</summary>
    public StatusComponentViewModel WarcraftLogsStatus { get; }

    /// <summary>Called as the page opens, so it shows the client as saved rather than what was half-typed last time.</summary>
    public void Opened() => WarcraftLogsForm.Reset();

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    private void Refresh() => WarcraftLogsStatus.Show(StatusDescription.Of(_session.Status));
}
