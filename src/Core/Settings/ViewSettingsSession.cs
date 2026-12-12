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
    // No Run is anywhere near a day long: a saved span beyond it is a damaged file.
    private static readonly long LongestSpanMs = (long)TimeSpan.FromDays(1).TotalMilliseconds;

    // One save at a time: each writes the whole file.
    private readonly SemaphoreSlim _saving = new(1, 1);

    // How many times the zoom span has changed, so a save waiting its turn knows a later one will say more.
    private int _zoomChanges;

    /// <summary>How low health must fall to be a Near-death.</summary>
    public NearDeathThreshold NearDeathAt { get; private set; } = NearDeathThreshold.Default;

    /// <summary>How video is drawn. Only the settings file sets it, so it takes effect at start.</summary>
    public VideoRenderMode VideoRender { get; private set; } = VideoRenderModes.Default;

    /// <summary>Whether the Enemy row shows every cast, not only the ones that show by default.</summary>
    public bool ShowAllCasts { get; private set; }

    /// <summary>What the mouse wheel does on the timeline. It is read at each turn of the wheel.</summary>
    public MouseWheelMode MouseWheel { get; private set; } = MouseWheelMode.Zooms;

    /// <summary>How much of a Run the timeline shows, as last zoomed; null before the first zoom.</summary>
    public TimeSpan? ZoomSpan { get; private set; }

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
        MouseWheel = MouseWheelOf(settings.MouseWheel);
        ZoomSpan = ZoomSpanOf(settings.ZoomSpanMs);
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
        return await SaveAsync(settings => settings with { NearDeathAt = NearDeathAt.Percent }, overtaken: null, cancellationToken);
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
        return await SaveAsync(settings => settings with { ShowAllCasts = ShowAllCasts }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes what the mouse wheel does and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetMouseWheelAsync(MouseWheelMode mode, CancellationToken cancellationToken)
    {
        if (mode == MouseWheel)
        {
            return true;
        }

        logger.LogInformation("Mouse wheel set to {MouseWheel}", mode);
        MouseWheel = mode;
        return await SaveAsync(settings => settings with { MouseWheel = NameOf(MouseWheel) }, overtaken: null, cancellationToken);
    }

    /// <summary>
    /// Keeps the timeline's zoom span and saves it. A turn of the wheel changes it many times over, so a
    /// save that a later change has overtaken writes nothing. False when it could not be saved: it then
    /// lasts until the app closes.
    /// </summary>
    public async Task<bool> SetZoomSpanAsync(TimeSpan span, CancellationToken cancellationToken)
    {
        if (span == ZoomSpan)
        {
            return true;
        }

        logger.LogDebug("Zoom span set to {ZoomSpanMs} ms", (long)span.TotalMilliseconds);
        ZoomSpan = span;
        var change = ++_zoomChanges;
        return await SaveAsync(
            settings => settings with { ZoomSpanMs = (long)span.TotalMilliseconds },
            overtaken: () => change != _zoomChanges,
            cancellationToken);
    }

    private async Task<bool> SaveAsync(Func<ViewSettings, ViewSettings> change, Func<bool>? overtaken, CancellationToken cancellationToken)
    {
        await _saving.WaitAsync(cancellationToken);
        try
        {
            if (overtaken?.Invoke() == true)
            {
                return true;
            }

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

    private MouseWheelMode MouseWheelOf(string? saved)
    {
        if (Enum.GetValues<MouseWheelMode>().Where(mode => NameOf(mode).Equals(saved, StringComparison.OrdinalIgnoreCase)).ToArray() is [var known])
        {
            return known;
        }

        if (saved is not null)
        {
            logger.LogWarning("The saved mouse wheel choice {MouseWheel} is not one, using the default", saved);
        }

        return MouseWheelMode.Zooms;
    }

    private TimeSpan? ZoomSpanOf(long? milliseconds)
    {
        if (milliseconds is null)
        {
            return null;
        }

        if (milliseconds > 0 && milliseconds <= LongestSpanMs)
        {
            return TimeSpan.FromMilliseconds(milliseconds.Value);
        }

        logger.LogWarning("The saved zoom span of {ZoomSpanMs} ms makes no sense, using the default", milliseconds);
        return null;
    }

    // As the settings file writes it.
    private static string NameOf(MouseWheelMode mode) => mode.ToString().ToLowerInvariant();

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
