namespace Runwind.Core.WarcraftLogs;

/// <summary>Keeps the Warcraft Logs client between launches, apart from every other setting.</summary>
public interface ICredentialsStore
{
    /// <summary>The saved client, or null when none is saved or the file can't be read.</summary>
    Task<WarcraftLogsCredentials?> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Saves the client. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when it can't.</summary>
    Task SaveAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken);
}
