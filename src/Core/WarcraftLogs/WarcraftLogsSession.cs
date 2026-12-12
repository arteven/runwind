using Microsoft.Extensions.Logging;

namespace Runwind.Core.WarcraftLogs;

/// <summary>
/// The app's connection to Warcraft Logs: the saved client, how it stands, and the access token.
/// </summary>
/// <remarks>
/// The token lives only in this object and is fetched again when it expires or Warcraft Logs
/// answers 401/403 (<see cref="AccessTokenRejected"/>). Only the client id and secret are ever
/// saved. Raises <see cref="StatusChanged"/> on whatever thread ran the awaiting caller, which is
/// the UI thread for a user action.
/// </remarks>
public sealed class WarcraftLogsSession(
    IWarcraftLogsAuthSource authSource,
    ICredentialsStore credentialsStore,
    TimeProvider timeProvider,
    ILogger<WarcraftLogsSession> logger)
{
    // A token this close to its end is treated as expired, so a request never starts with one that dies mid-flight.
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);

    private const string UnexpectedFailure = "Something went wrong. Details are in the log.";

    private AccessToken? _token;
    private DateTimeOffset _tokenExpiresAt;

    public event EventHandler? StatusChanged;

    public WarcraftLogsStatus Status { get; private set; } = new WarcraftLogsStatus.NotConnected();

    /// <summary>The saved client, or null when none is saved.</summary>
    public WarcraftLogsCredentials? Credentials { get; private set; }

    /// <summary>True once the saved client has been read, so "no client" can be told from "not read yet".</summary>
    public bool HasLoadedCredentials { get; private set; }

    /// <summary>Reads the saved client and checks it with Warcraft Logs.</summary>
    public async Task LoadSavedAsync(CancellationToken cancellationToken)
    {
        Credentials = await credentialsStore.LoadAsync(cancellationToken);
        HasLoadedCredentials = true;

        if (Credentials is null)
        {
            logger.LogInformation("No saved Warcraft Logs client");
            SetStatus(new WarcraftLogsStatus.NotConnected());
            return;
        }

        logger.LogInformation("Checking the saved Warcraft Logs client");
        var previous = Status;
        SetStatus(new WarcraftLogsStatus.Checking());
        try
        {
            await FetchTokenAsync(Credentials, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            SetStatus(previous);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The edge of the start-up workflow: whatever went wrong ends as an icon, not a crash.
            logger.LogError(ex, "Checking the saved Warcraft Logs client failed");
            SetStatus(new WarcraftLogsStatus.Unavailable(UnexpectedFailure));
        }
    }

    /// <summary>
    /// Checks the client with Warcraft Logs and, only if it is valid, saves it. A client that is
    /// refused or can't be checked changes nothing.
    /// </summary>
    public async Task<ConnectOutcome> ConnectAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        var previous = Status;
        SetStatus(new WarcraftLogsStatus.Checking());
        try
        {
            return await ConnectCoreAsync(credentials, previous, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            SetStatus(previous);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The edge of the connect workflow: whatever went wrong ends as a message, not a crash.
            logger.LogError(ex, "Connecting to Warcraft Logs failed");
            SetStatus(previous);
            return new ConnectOutcome.Failed(UnexpectedFailure);
        }
    }

    private async Task<ConnectOutcome> ConnectCoreAsync(WarcraftLogsCredentials credentials, WarcraftLogsStatus previous, CancellationToken cancellationToken)
    {
        var result = await authSource.RequestAccessTokenAsync(credentials, cancellationToken);
        switch (result)
        {
            case WarcraftLogsAuthResult.Granted granted:
                try
                {
                    await credentialsStore.SaveAsync(credentials, cancellationToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogError(ex, "Could not save the Warcraft Logs client");
                    SetStatus(previous);
                    return new ConnectOutcome.SaveFailed(ex.Message);
                }

                Credentials = credentials;
                HasLoadedCredentials = true;
                Keep(granted);
                SetStatus(new WarcraftLogsStatus.Connected());
                logger.LogInformation("Connected to Warcraft Logs and saved the client");
                return new ConnectOutcome.Connected();

            case WarcraftLogsAuthResult.Rejected rejected:
                logger.LogWarning("Warcraft Logs rejected the client: {Reason}", rejected.Reason);
                SetStatus(previous);
                return new ConnectOutcome.Rejected(rejected.Reason);

            case WarcraftLogsAuthResult.Unavailable unavailable:
                logger.LogWarning("Could not check the client with Warcraft Logs: {Reason}", unavailable.Reason);
                SetStatus(previous);
                return new ConnectOutcome.Unavailable(unavailable.Reason);

            default:
                throw new InvalidOperationException($"Unhandled auth result {result.GetType().Name}");
        }
    }

    /// <summary>
    /// A valid access token, fetched when there is none or it has expired. Null when there is no
    /// saved client or Warcraft Logs won't grant one; <see cref="Status"/> says why.
    /// </summary>
    public async Task<AccessToken?> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null && timeProvider.GetUtcNow() < _tokenExpiresAt - ExpiryMargin)
        {
            return _token;
        }

        if (Credentials is null)
        {
            return null;
        }

        return await FetchTokenAsync(Credentials, cancellationToken);
    }

    /// <summary>Warcraft Logs answered 401 or 403 to the current token: forget it so the next request fetches a new one.</summary>
    public void AccessTokenRejected()
    {
        logger.LogInformation("Warcraft Logs rejected the access token, fetching a new one next time");
        _token = null;
    }

    /// <summary>
    /// Asks for a token for the saved client and records how it went. If the saved client was
    /// replaced while the request was out, the answer is for the old client: it is dropped and null returned.
    /// </summary>
    private async Task<AccessToken?> FetchTokenAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        var result = await authSource.RequestAccessTokenAsync(credentials, cancellationToken);
        if (credentials != Credentials)
        {
            logger.LogInformation("Dropped the answer for a Warcraft Logs client that has since been replaced");
            return null;
        }

        _token = null;
        switch (result)
        {
            case WarcraftLogsAuthResult.Granted granted:
                Keep(granted);
                SetStatus(new WarcraftLogsStatus.Connected());
                logger.LogInformation("Warcraft Logs access token ready");
                return granted.Token;

            case WarcraftLogsAuthResult.Rejected rejected:
                logger.LogWarning("Warcraft Logs rejected the saved client: {Reason}", rejected.Reason);
                SetStatus(new WarcraftLogsStatus.Rejected(rejected.Reason));
                return null;

            case WarcraftLogsAuthResult.Unavailable unavailable:
                logger.LogWarning("Could not reach Warcraft Logs: {Reason}", unavailable.Reason);
                SetStatus(new WarcraftLogsStatus.Unavailable(unavailable.Reason));
                return null;

            default:
                throw new InvalidOperationException($"Unhandled auth result {result.GetType().Name}");
        }
    }

    private void Keep(WarcraftLogsAuthResult.Granted granted)
    {
        _token = granted.Token;
        _tokenExpiresAt = granted.ExpiresAt;
    }

    private void SetStatus(WarcraftLogsStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
