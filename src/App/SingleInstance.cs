using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Runwind.App;

/// <summary>
/// Keeps one Runwind window per user. The first launch holds an exclusive lock file and listens on a named pipe.
/// A later launch fails to get the lock, signals the first through the pipe and exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string ActivateMessage = "activate";

    private readonly FileStream _lock;
    private readonly string _pipeName;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _stopListening = new();
    private int _disposed;

    private SingleInstance(FileStream lockStream, string pipeName, ILogger logger)
    {
        _lock = lockStream;
        _pipeName = pipeName;
        _logger = logger;
        _ = Task.Run(() => ListenAsync(_stopListening.Token));
    }

    /// <summary>Raised on a thread-pool thread each time a later launch signals this one.</summary>
    public event EventHandler? ActivationRequested;

    /// <summary>A pipe name that is stable for one state folder, so two users on one machine do not collide.</summary>
    public static string PipeNameFor(string stateDir)
    {
        var key = $"{Environment.UserName}|{Path.GetFullPath(stateDir)}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "runwind-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    /// <summary>
    /// Takes the lock and starts listening. Returns null when another process already holds the lock.
    /// The operating system releases the lock when its holder exits or crashes.
    /// </summary>
    public static SingleInstance? TryAcquire(string lockFile, string pipeName, ILogger logger)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(lockFile));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        FileStream stream;
        try
        {
            stream = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            // The expected answer when a copy is already running: no stack trace.
            logger.LogInformation("Another instance holds {LockFile}: {Reason}", lockFile, ex.Message);
            return null;
        }

        logger.LogInformation("Acquired the single-instance lock {LockFile}", lockFile);
        return new SingleInstance(stream, pipeName, logger);
    }

    /// <summary>
    /// Tells the running instance to come to the front. Returns false, after logging a warning, when it did not
    /// answer within <paramref name="timeout"/> or the message could not be delivered.
    /// </summary>
    public static async Task<bool> SignalPrimaryAsync(string pipeName, TimeSpan timeout, ILogger logger, CancellationToken ct)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeoutSource.Token);
            await using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            await writer.WriteLineAsync(ActivateMessage.AsMemory(), timeoutSource.Token);
            logger.LogInformation("Asked the running instance to activate");
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("The running instance did not answer within {TimeoutMs} ms", (long)timeout.TotalMilliseconds);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            logger.LogWarning(ex, "Could not signal the running instance on {PipeName}", pipeName);
            return false;
        }
    }

    /// <summary>Stops listening and releases the lock.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopListening.Cancel();
        _lock.Dispose();
        _logger.LogInformation("Released the single-instance lock");
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        NamedPipeServerStream? waiting = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // We hold the lock, so any pipe left behind by a crashed process is stale and gets replaced.
                    waiting ??= CreateServer();
                    await waiting.WaitForConnectionAsync(ct);
                    var connected = waiting;
                    waiting = null;

                    // The next server instance exists before the connection is read, so a launch that arrives
                    // in between still finds a listener.
                    try
                    {
                        waiting = CreateServer();
                    }
                    finally
                    {
                        _ = Task.Run(() => ReadActivationAsync(connected, ct), CancellationToken.None);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (IOException ex)
                {
                    // The pipe could not be created or the client vanished. Back off so a persistent failure does not spin.
                    _logger.LogWarning(ex, "The single-instance listener on {PipeName} hit an I/O error", _pipeName);
                    if (waiting is not null)
                    {
                        await waiting.DisposeAsync();
                        waiting = null;
                    }

                    await DelayQuietlyAsync(ct);
                }
            }
        }
        finally
        {
            if (waiting is not null)
            {
                await waiting.DisposeAsync();
            }
        }
    }

    private NamedPipeServerStream CreateServer() => new(
        _pipeName, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private async Task ReadActivationAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        try
        {
            await using (server)
            {
                using var reader = new StreamReader(server, Encoding.UTF8);
                var line = await reader.ReadLineAsync(ct);
                if (line is not null)
                {
                    _logger.LogInformation("Activation requested by another launch");
                    RaiseActivationRequested();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Disposing the instance cancels the read.
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "A launch hung up on {PipeName} before it finished signalling", _pipeName);
        }
    }

    private void RaiseActivationRequested()
    {
        try
        {
            ActivationRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An ActivationRequested handler threw");
        }
    }

    private static async Task DelayQuietlyAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
        catch (OperationCanceledException)
        {
            // Disposing the instance cancels the wait; the listener loop ends next.
        }
    }
}
