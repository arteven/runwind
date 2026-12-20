using Runwind.Core.Settings;

namespace Runwind.Testing;

/// <summary>A recorder settings store that lives in memory.</summary>
public sealed class InMemoryRecorderSettingsStore : IRecorderSettingsStore
{
    public RecorderSettings Saved { get; set; } = new();

    /// <summary>While set, <see cref="SaveAsync"/> fails with this.</summary>
    public Exception? SaveFailure { get; set; }

    /// <summary>Every settings written, oldest first.</summary>
    public List<RecorderSettings> Writes { get; } = [];

    public Task<RecorderSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public Task SaveAsync(RecorderSettings settings, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        Saved = settings;
        Writes.Add(settings);
        return Task.CompletedTask;
    }
}
