namespace Runwind.Core.Settings;

/// <summary>Keeps the view settings between launches.</summary>
public interface IViewSettingsStore
{
    /// <summary>The saved settings, or the defaults when there is no file or it can't be read.</summary>
    Task<ViewSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(ViewSettings settings, CancellationToken cancellationToken);
}
