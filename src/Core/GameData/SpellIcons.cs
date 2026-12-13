using Microsoft.Extensions.Logging;

namespace Runwind.Core.GameData;

/// <summary>How the icon downloads stand.</summary>
/// <param name="Done">How many downloads of those under way have ended.</param>
/// <param name="Wanted">How many there are in all: none while nothing is on its way.</param>
/// <param name="Failed">How many icons failed to download since the app started.</param>
/// <param name="Reason">A few words on why the last one failed, or null when none did.</param>
public sealed record SpellIconStatus(int Done, int Wanted, int Failed, string? Reason)
{
    public bool IsDownloading => Wanted > 0;
}

/// <summary>
/// The spell icons of the running app: read from the cache or downloaded into it as a Run asks for them, a few at a
/// time. An icon that fails is left out for the rest of the session and asked for again after a restart. Icons belong to
/// the cache, not to the Run that asked: leaving a Run stops the wait for them, not the download. Used from one thread,
/// the UI's, and its events are raised on it.
/// </summary>
public sealed class SpellIcons(IIconSource source, IGameDataStore store, ILogger<SpellIcons> logger)
{
    /// <summary>How many icons are on their way at once.</summary>
    public const int AtOnce = 4;

    private readonly SemaphoreSlim _slots = new(AtOnce);
    private readonly Dictionary<IconName, byte[]> _held = [];
    private readonly Dictionary<IconName, Task> _fetching = [];
    private readonly HashSet<IconName> _failed = [];
    private string? _reason;
    private int _done;
    private int _wanted;

    /// <summary>Raised for each icon that is now held.</summary>
    public event EventHandler? Arrived;

    /// <summary>Raised when <see cref="Status"/> changes.</summary>
    public event EventHandler? StatusChanged;

    public SpellIconStatus Status => new(_done, _wanted, _failed.Count, _reason);

    /// <summary>Who serves the icons.</summary>
    public string Host => source.Host;

    /// <summary>The icon's bytes, a JPEG, or null while it isn't in.</summary>
    public byte[]? Of(IconName name) => _held.GetValueOrDefault(name);

    /// <summary>
    /// Brings in those of <paramref name="names"/> that aren't held and haven't failed: from the cache, else from the
    /// host. Ends when each is in or has failed.
    /// </summary>
    /// <param name="cancellationToken">Stops the wait, not the downloads.</param>
    public Task FetchAsync(IEnumerable<IconName> names, CancellationToken cancellationToken)
    {
        var waiting = new List<Task>();
        foreach (var name in names.Distinct())
        {
            if (_held.ContainsKey(name) || _failed.Contains(name))
            {
                continue;
            }

            if (!_fetching.TryGetValue(name, out var fetch))
            {
                fetch = FetchOneAsync(name);
                if (!fetch.IsCompleted)
                {
                    _fetching[name] = fetch;
                }
            }

            waiting.Add(fetch);
        }

        return Task.WhenAll(waiting).WaitAsync(cancellationToken);
    }

    // The edge of one icon's workflow: whatever goes wrong leaves it out and says so in the status.
    private async Task FetchOneAsync(IconName name)
    {
        try
        {
            await _slots.WaitAsync();
            try
            {
                if (await CachedAsync(name) is { } cached)
                {
                    Hold(name, cached);
                }
                else
                {
                    await DownloadAsync(name);
                }
            }
            finally
            {
                _slots.Release();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fetching the icon {Icon} failed", name.Value);
            Fail(name, "something went wrong");
        }
        finally
        {
            _fetching.Remove(name);
        }
    }

    private async Task<byte[]?> CachedAsync(IconName name)
    {
        var cached = await store.LoadIconAsync(name, CancellationToken.None);
        if (cached is null || !IsJpeg(cached))
        {
            return null;
        }

        logger.LogDebug("Icon {Icon}: cache {Cache}", name.Value, "hit");
        return cached;
    }

    private async Task DownloadAsync(IconName name)
    {
        _wanted++;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            switch (await source.DownloadAsync(name, CancellationToken.None))
            {
                case IconDownload.Unavailable unavailable:
                    logger.LogWarning("The icon {Icon} was not downloaded: {Reason}", name.Value, unavailable.Reason);
                    Fail(name, unavailable.Reason);
                    break;
                case IconDownload.Downloaded downloaded when !IsJpeg(downloaded.Body):
                    logger.LogWarning("The icon {Icon} was not kept: {Host} sent something that is no JPEG", name.Value, source.Host);
                    Fail(name, "it sent no picture");
                    break;
                case IconDownload.Downloaded downloaded:
                    await SaveAsync(name, downloaded.Body);
                    Hold(name, downloaded.Body);
                    break;
                default:
                    throw new InvalidOperationException("Unhandled icon download");
            }
        }
        finally
        {
            // The count starts over once nothing is on its way.
            if (++_done == _wanted)
            {
                _done = _wanted = 0;
            }

            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task SaveAsync(IconName name, byte[] body)
    {
        try
        {
            await store.SaveIconAsync(name, body, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It shows all the same; it is only downloaded again after a restart.
            logger.LogWarning(ex, "Saving the icon {Icon} failed", name.Value);
        }
    }

    private void Hold(IconName name, byte[] body)
    {
        _held[name] = body;
        Arrived?.Invoke(this, EventArgs.Empty);
    }

    private void Fail(IconName name, string reason)
    {
        _failed.Add(name);
        _reason = reason;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsJpeg(byte[] body) => body is [0xFF, 0xD8, 0xFF, ..];
}
