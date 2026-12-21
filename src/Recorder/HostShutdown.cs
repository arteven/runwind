using Microsoft.Extensions.Hosting;

namespace Runwind.Recorder;

/// <summary>
/// How the app stops its host once the UI loop has ended. Avalonia leaves its <see cref="SynchronizationContext"/> installed on the
/// main thread after the loop returns, and nothing pumps it any more: an <c>await</c> that has to come back to it
/// (the Recorder's stop is one) would never continue, and the process would hang holding the single-instance lock.
/// So the context is dropped first, and the stop and the dispose run on the thread pool's.
/// </summary>
public static class HostShutdown
{
    /// <summary>Stops the host, which stops a Recording open and keeps it, and disposes it. Blocks until both are done.</summary>
    public static void Run(IHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        SynchronizationContext.SetSynchronizationContext(null);
        host.StopAsync().GetAwaiter().GetResult();
        // The Footage player only disposes asynchronously.
        ((IAsyncDisposable)host).DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
