using Runwind.Core.GameData;

namespace Runwind.Testing;

/// <summary>An icon host that has every icon asked for, unless told otherwise.</summary>
public sealed class InMemoryIconSource : IIconSource
{
    private int _atOnce;

    public string Name => "Wowhead";

    public string Host => "wow.zamimg.com";

    /// <summary>The body of an icon. A stand-in that starts as a JPEG does, unless replaced.</summary>
    public Func<IconName, byte[]> Body { get; set; } = name => [0xFF, 0xD8, 0xFF, .. System.Text.Encoding.UTF8.GetBytes(name.Value)];

    /// <summary>While set, nothing is reached and this is why.</summary>
    public string? Offline { get; set; }

    /// <summary>The icons the host answers 404 for.</summary>
    public HashSet<IconName> Missing { get; } = [];

    /// <summary>While set, every download waits for it.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>The icons asked for, oldest first.</summary>
    public List<IconName> Requests { get; } = [];

    /// <summary>The most downloads that were under way at once.</summary>
    public int MostAtOnce { get; private set; }

    public async Task<IconDownload> DownloadAsync(IconName name, CancellationToken cancellationToken)
    {
        Requests.Add(name);
        MostAtOnce = Math.Max(MostAtOnce, Interlocked.Increment(ref _atOnce));
        try
        {
            if (Gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            return Offline is { } reason ? new IconDownload.Unavailable(reason)
                : Missing.Contains(name) ? new IconDownload.Unavailable("HTTP 404")
                : new IconDownload.Downloaded(Body(name));
        }
        finally
        {
            // Downloads held at the gate end side by side.
            Interlocked.Decrement(ref _atOnce);
        }
    }
}
