using Runwind.Core.Settings;

namespace Runwind.Testing;

/// <summary>A view settings store that lives in memory.</summary>
public sealed class InMemoryViewSettingsStore : IViewSettingsStore
{
    public ViewSettings Saved { get; set; } = new();

    public Task<ViewSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

    public Task SaveAsync(ViewSettings settings, CancellationToken cancellationToken)
    {
        Saved = settings;
        return Task.CompletedTask;
    }
}
