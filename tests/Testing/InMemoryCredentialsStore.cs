using Runwind.Core.WarcraftLogs;

namespace Runwind.Testing;

/// <summary>A credentials store that lives in memory. Set <see cref="SaveFailure"/> to make saving fail.</summary>
public sealed class InMemoryCredentialsStore : ICredentialsStore
{
    public WarcraftLogsCredentials? Saved { get; set; }

    /// <summary>Thrown by <see cref="SaveAsync"/> while set.</summary>
    public Exception? SaveFailure { get; set; }

    public Task<WarcraftLogsCredentials?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public Task SaveAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        Saved = credentials;
        return Task.CompletedTask;
    }
}
