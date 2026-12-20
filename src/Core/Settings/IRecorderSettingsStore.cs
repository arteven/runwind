namespace Runwind.Core.Settings;

/// <summary>Keeps the recorder settings between launches. They are kept apart from <see cref="IViewSettingsStore"/>.</summary>
public interface IRecorderSettingsStore
{
    /// <summary>The saved settings, or the defaults when there is no file or it can't be read.</summary>
    Task<RecorderSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(RecorderSettings settings, CancellationToken cancellationToken);
}
