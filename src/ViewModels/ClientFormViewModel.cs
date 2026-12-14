using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels;

/// <summary>
/// The Warcraft Logs client id and secret form. The first-run Library and Settings each show one.
/// A client Warcraft Logs refuses shows one red line and is not saved.
/// </summary>
public sealed partial class ClientFormViewModel : ObservableObject
{
    private readonly WarcraftLogsSession _session;
    private readonly bool _changesSavedClient;

    /// <param name="session">The connection the form connects through.</param>
    /// <param name="changesSavedClient">
    /// True for the Settings form: it starts with the saved client id, and an empty secret means
    /// "keep the saved secret" while the client id is unchanged. The first-run form starts empty and needs both.
    /// </param>
    public ClientFormViewModel(WarcraftLogsSession session, bool changesSavedClient)
    {
        _session = session;
        _changesSavedClient = changesSavedClient;
        Reset();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string ClientId { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// What the empty secret field says: in Settings, with a client saved, the saved secret stays
    /// unless a new one is typed. Empty otherwise.
    /// </summary>
    [ObservableProperty]
    public partial string SecretPlaceholder { get; private set; } = string.Empty;

    /// <summary>The one red line under the form, or null.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Reloads the client id from the saved client, for when Settings is opened again.</summary>
    public void Reset()
    {
        ClientId = _changesSavedClient ? _session.Credentials?.ClientId ?? string.Empty : string.Empty;
        ClientSecret = string.Empty;
        ErrorMessage = null;
        SecretPlaceholder = _changesSavedClient && _session.Credentials is not null ? "Unchanged" : string.Empty;
    }

    private bool CanConnect() => !IsBusy && ClientId.Trim().Length > 0 && SecretToUse().Length > 0;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var outcome = await _session.ConnectAsync(new WarcraftLogsCredentials(ClientId.Trim(), SecretToUse()), cancellationToken);
            ErrorMessage = outcome switch
            {
                ConnectOutcome.Connected => null,
                ConnectOutcome.Rejected => "Warcraft Logs rejected this client id and secret.",
                ConnectOutcome.Unavailable unavailable => unavailable.Reason,
                ConnectOutcome.Failed failed => failed.Reason,
                ConnectOutcome.SaveFailed failed => $"Couldn't save the client: {failed.Reason}",
                _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
            };
            if (outcome is ConnectOutcome.Connected)
            {
                ClientSecret = string.Empty;
                SecretPlaceholder = _changesSavedClient ? "Unchanged" : string.Empty;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string SecretToUse()
    {
        var typed = ClientSecret.Trim();
        if (typed.Length > 0 || !_changesSavedClient)
        {
            return typed;
        }

        // The saved secret belongs to the saved client id only: a different id needs its own secret.
        var saved = _session.Credentials;
        return saved is not null && saved.ClientId == ClientId.Trim() ? saved.ClientSecret : string.Empty;
    }
}
