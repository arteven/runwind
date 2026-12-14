using Runwind.Core.Settings;

namespace Runwind.Testing;

/// <summary>A view settings store that lives in memory.</summary>
public sealed class InMemoryViewSettingsStore : IViewSettingsStore
{
    public ViewSettings Saved { get; set; } = new();

    /// <summary>While set, <see cref="SaveAsync"/> fails with this.</summary>
    public Exception? SaveFailure { get; set; }

    /// <summary>Every settings written, oldest first.</summary>
    public List<ViewSettings> Writes { get; } = [];

    /// <summary>
    /// While set, each <see cref="SaveAsync"/> stays open until the gate lets it through, one save a
    /// release. What it then does is decided as it goes through: see <see cref="SaveFailure"/>.
    /// </summary>
    public SemaphoreSlim? SaveGate { get; set; }

    public Task<ViewSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public async Task SaveAsync(ViewSettings settings, CancellationToken cancellationToken)
    {
        if (SaveGate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        Saved = settings;
        Writes.Add(settings);
    }
}
