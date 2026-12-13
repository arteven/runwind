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
/// <remarks>
/// One loop does the work, and only it changes what is held: the downloads it runs side by side hand back what they got
/// and touch nothing.
/// </remarks>
public sealed class SpellIcons(IIconSource source, IGameDataStore store, ILogger<SpellIcons> logger)
{
    /// <summary>How many icons are on their way at once.</summary>
    public const int AtOnce = 4;

    private readonly Dictionary<IconName, byte[]> _held = [];
    private readonly HashSet<IconName> _failed = [];

    // What has been asked for and isn't settled, each with the wait for it.
    private readonly Dictionary<IconName, TaskCompletionSource> _asked = [];
    private readonly Queue<IconName> _unread = [];
    private readonly Queue<IconName> _missing = [];

    // Ends when names are queued, so that the loop doesn't sit out a slow download before it reads them.
    private TaskCompletionSource _queued = NewSignal();
    private bool _working;
    private string? _reason;
    private int _done;
    private int _wanted;

    /// <summary>Raised for each icon that is now held.</summary>
    public event EventHandler? Arrived;

    /// <summary>Raised when <see cref="Status"/> changes.</summary>
    public event EventHandler? StatusChanged;

    public SpellIconStatus Status => new(_done, _wanted, _failed.Count, _reason);

    /// <summary>Whose icons these are.</summary>
    public string SourceName => source.Name;

    /// <summary>The address they come from.</summary>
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

            if (!_asked.TryGetValue(name, out var asked))
            {
                asked = _asked[name] = NewSignal();
                _unread.Enqueue(name);
                _queued.TrySetResult();
            }

            waiting.Add(asked.Task);
        }

        if (!_working && _unread.Count > 0)
        {
            _ = WorkAsync();
        }

        return Task.WhenAll(waiting).WaitAsync(cancellationToken);
    }

    // Reads from the cache all that was asked for, then downloads what it lacked. The edge of the workflow: whatever
    // goes wrong is logged, and what was asked for is left out.
    private async Task WorkAsync()
    {
        _working = true;
        var downloads = new List<Task<(IconName Name, IconDownload Download)>>(AtOnce);
        try
        {
            while (_unread.Count > 0 || _missing.Count > 0 || downloads.Count > 0)
            {
                // Renewed before the queue is read, so that nothing queued from here on goes unnoticed.
                _queued = NewSignal();
                while (_unread.TryDequeue(out var name))
                {
                    await ReadAsync(name);
                }

                while (downloads.Count < AtOnce && _missing.TryDequeue(out var name))
                {
                    downloads.Add(DownloadAsync(name));
                }

                if (downloads.Count == 0)
                {
                    continue;
                }

                await Task.WhenAny(downloads.Append<Task>(_queued.Task));
                if (downloads.Find(download => download.IsCompleted) is { } ended)
                {
                    downloads.Remove(ended);
                    var (name, download) = await ended;
                    await TakeAsync(name, download);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fetching icons failed");
            _unread.Clear();
            _missing.Clear();
            _done = _wanted = 0;
            foreach (var name in _asked.Keys.ToList())
            {
                Fail(name, "something went wrong");
            }
        }
        finally
        {
            _working = false;
        }
    }

    private async Task ReadAsync(IconName name)
    {
        var cached = await store.LoadIconAsync(name, CancellationToken.None);
        if (cached is not null && IsJpeg(cached))
        {
            logger.LogDebug("Icon {Icon}: cache {Cache}", name.Value, "hit");
            Hold(name, cached);
            return;
        }

        _missing.Enqueue(name);
        _wanted++;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<(IconName Name, IconDownload Download)> DownloadAsync(IconName name)
    {
        try
        {
            return (name, await source.DownloadAsync(name, CancellationToken.None));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Downloading the icon {Icon} failed", name.Value);
            return (name, new IconDownload.Unavailable("something went wrong"));
        }
    }

    private async Task TakeAsync(IconName name, IconDownload download)
    {
        // The count starts over once nothing is on its way.
        if (++_done == _wanted)
        {
            _done = _wanted = 0;
        }

        switch (download)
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
                throw new InvalidOperationException($"Unhandled icon download {download.GetType().Name}");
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
        Settle(name);
    }

    private void Fail(IconName name, string reason)
    {
        _failed.Add(name);
        _reason = reason;
        Settle(name);
    }

    // The status is told before the wait for the icon ends, so that whoever waited finds it up to date.
    private void Settle(IconName name)
    {
        StatusChanged?.Invoke(this, EventArgs.Empty);
        if (_asked.Remove(name, out var asked))
        {
            asked.TrySetResult();
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static bool IsJpeg(byte[] body) => body is [0xFF, 0xD8, 0xFF, ..];
}
