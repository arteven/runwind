using Microsoft.Extensions.Logging;
using Runwind.Core.Replay;

namespace Runwind.Core.Settings;

/// <summary>
/// The view settings the running app goes by: read once at start, changed from Settings and saved as
/// they change. A change applies at once, whether or not it can be saved. Used from one thread, the
/// UI's, and <see cref="Changed"/> and <see cref="FiltersChanged"/> are raised on it.
/// </summary>
public sealed class ViewSettingsSession(IViewSettingsStore store, ILogger<ViewSettingsSession> logger)
{
    // One save at a time: each writes the whole file.
    private readonly SemaphoreSlim _saving = new(1, 1);

    /// <summary>How low health must fall to be a Near-death.</summary>
    public NearDeathThreshold NearDeathAt { get; private set; } = NearDeathThreshold.Default;

    /// <summary>How video is drawn. Only the settings file sets it, so it takes effect at start.</summary>
    public VideoRenderMode VideoRender { get; private set; } = VideoRenderModes.Default;

    /// <summary>Whether the Enemy row shows every cast, not only the ones that show by default.</summary>
    public bool ShowAllCasts { get; private set; }

    /// <summary>Raised when a setting that goes into the model takes a new value: an open Run needs building again.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when a view filter takes a new value: the model stands, what is shown of it changes.</summary>
    public event EventHandler? FiltersChanged;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = await store.LoadAsync(cancellationToken);
        var threshold = NearDeathThreshold.FromPercent(settings.NearDeathAt);
        if (threshold is null && settings.NearDeathAt is { } unknown)
        {
            logger.LogWarning("The saved Near-death threshold of {Percent}% is not a choice, using the default", unknown);
        }

        VideoRender = VideoRenderModes.Resolve(settings.VideoRender);
        Apply(threshold ?? NearDeathThreshold.Default);
        ApplyShowAllCasts(settings.ShowAllCasts ?? false);
    }

    /// <summary>Changes the Near-death threshold and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetNearDeathAtAsync(NearDeathThreshold threshold, CancellationToken cancellationToken)
    {
        if (threshold == NearDeathAt)
        {
            return true;
        }

        logger.LogInformation("Near-death threshold set to {Percent}%", threshold.Percent);
        Apply(threshold);
        return await SaveAsync(settings => settings with { NearDeathAt = NearDeathAt.Percent }, cancellationToken);
    }

    /// <summary>Turns "Show all casts" on or off and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetShowAllCastsAsync(bool showAllCasts, CancellationToken cancellationToken)
    {
        if (showAllCasts == ShowAllCasts)
        {
            return true;
        }

        logger.LogInformation("Show all casts set to {ShowAllCasts}", showAllCasts);
        ApplyShowAllCasts(showAllCasts);
        return await SaveAsync(settings => settings with { ShowAllCasts = ShowAllCasts }, cancellationToken);
    }

    private async Task<bool> SaveAsync(Func<ViewSettings, ViewSettings> change, CancellationToken cancellationToken)
    {
        await _saving.WaitAsync(cancellationToken);
        try
        {
            // Read again, so a setting edited in the file since the start is kept.
            var settings = await store.LoadAsync(cancellationToken);
            await store.SaveAsync(change(settings), cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The view settings can't be saved");
            return false;
        }
        finally
        {
            _saving.Release();
        }
    }

    private void Apply(NearDeathThreshold threshold)
    {
        if (threshold != NearDeathAt)
        {
            NearDeathAt = threshold;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyShowAllCasts(bool showAllCasts)
    {
        if (showAllCasts != ShowAllCasts)
        {
            ShowAllCasts = showAllCasts;
            FiltersChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
