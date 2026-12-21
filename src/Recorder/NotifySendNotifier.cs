using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;
using Runwind.Recorder.Capture;

namespace Runwind.Recorder;

/// <summary>
/// The KDE notification, shown with <c>notify-send</c> (libnotify): the desktop's own notification service, with no library of ours
/// talking to it. The notification carries a default action, so a click on it prints its name and <see cref="Clicked"/> is raised.
/// </summary>
/// <remarks>
/// A desktop with no <c>notify-send</c> gets a warning in the diagnostic log and no notification, and never an exception. An older
/// <c>notify-send</c> that doesn't know actions fails at once; the notification is then shown again without one, so it is never lost.
/// </remarks>
public sealed class NotifySendNotifier(IChildProcessHost host, ILogger<NotifySendNotifier> logger) : INotifier, IDisposable
{
    private const string Program = "notify-send";
    private const string AppName = "Runwind";
    private const string ClickAction = "default";

    private readonly object _lock = new();
    private readonly List<IChildProcess> _running = [];
    private bool _disposed;

    public event EventHandler? Clicked;

    public Task NotifyAsync(string summary, string body, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The program waits for the notification to be closed so that it can tell a click: nothing waits for it here.
        if (!TryStart([$"--app-name={AppName}", $"--action={ClickAction}=Show {AppName}", "--wait", summary, body], watchClick: true, out var process))
        {
            return Task.CompletedTask;
        }

        _ = WatchAsync(process, summary, body);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        IChildProcess[] left;
        lock (_lock)
        {
            _disposed = true;
            left = [.. _running];
            _running.Clear();
        }

        foreach (var process in left)
        {
            process.Dispose();
        }
    }

    private bool TryStart(string[] arguments, bool watchClick, out IChildProcess process)
    {
        try
        {
            process = host.Start(Program, arguments);
        }
        catch (Win32Exception ex)
        {
            logger.LogWarning(ex, "{Program} could not be started, so the notification {Summary} is not shown", Program, arguments[^2]);
            process = null!;
            return false;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                process.Dispose();
                return false;
            }

            _running.Add(process);
        }

        logger.LogInformation("Showed the notification {Summary} ({Clickable})", arguments[^2], watchClick ? "clickable" : "plain");
        return true;
    }

    // Nothing awaits the notification, so whatever goes wrong here is logged here.
    private async Task WatchAsync(IChildProcess process, string summary, string body)
    {
        try
        {
            var clicked = false;
            await foreach (var line in process.Output.ReadAllAsync())
            {
                if (line.Trim() == ClickAction)
                {
                    clicked = true;
                }
            }

            var code = await process.Exited;
            Forget(process);
            if (clicked)
            {
                logger.LogInformation("The notification {Summary} was clicked", summary);
                Clicked?.Invoke(this, EventArgs.Empty);
            }
            else if (code != 0)
            {
                // A notify-send that doesn't know actions: shown again, plain.
                logger.LogWarning("{Program} ended with exit code {ExitCode}: showing {Summary} without a click action", Program, code, summary);
                if (TryStart([$"--app-name={AppName}", summary, body], watchClick: false, out var plain))
                {
                    await plain.Exited;
                    Forget(plain);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The notification {Summary} could not be followed", summary);
        }
    }

    private void Forget(IChildProcess process)
    {
        lock (_lock)
        {
            _running.Remove(process);
        }

        process.Dispose();
    }
}
