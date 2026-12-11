using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels;

/// <summary>
/// Home: the Runs the user has opened. It holds none yet. Until a Warcraft Logs client is saved it
/// shows the Connect Warcraft Logs form.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;

    public LibraryViewModel(WarcraftLogsSession session)
    {
        _session = session;
        ConnectForm = new ClientFormViewModel(session, changesSavedClient: false);
        session.StatusChanged += (_, _) => RefreshConnectForm();
        RefreshConnectForm();
    }

    /// <summary>Raised when the user asks for Settings (the gear).</summary>
    public event EventHandler? SettingsRequested;

    public ClientFormViewModel ConnectForm { get; }

    public int RunCount => 0;

    /// <summary>
    /// True once the saved client has been read and there is none. While it is still being read
    /// nothing shows, so a returning user never sees the form flash.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsConnectForm { get; private set; }

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshConnectForm() => ShowsConnectForm = _session.HasLoadedCredentials && _session.Credentials is null;
}
