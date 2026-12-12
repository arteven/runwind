using Runwind.Core.Settings;

namespace Runwind.Testing;

/// <summary>A view settings store that lives in memory.</summary>
public sealed class InMemoryViewSettingsStore : IViewSettingsStore
{
    public ViewSettings Saved { get; set; } = new();

    /// <summary>While set, <see cref="SaveAsync"/> fails with this.</summary>
    public Exception? SaveFailure { get; set; }

    public Task<ViewSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public Task SaveAsync(ViewSettings settings, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        Saved = settings;
        return Task.CompletedTask;
    }
}
