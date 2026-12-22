using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Recorder.Capture;

/// <summary>
/// Stops a leftover gpu-screen-recorder on Linux. The process id a sidecar kept may be another program's by now, so
/// <c>/proc/&lt;id&gt;/cmdline</c> is read first and only a process whose program is gpu-screen-recorder itself is stopped (not a wrapper or gpu-screen-recorder-gtk, nor flatpak running it). It is killed, not asked to
/// end: its hybrid MP4 opens with a duration with the end cut off, which is what recovery relies on.
/// </summary>
public sealed class ProcLeftoverCaptureStopper(ILogger<ProcLeftoverCaptureStopper> logger) : ILeftoverCaptureStopper
{
    private const string Program = "gpu-screen-recorder";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);

    public async Task<LeftoverStop> StopAsync(int processId, CancellationToken cancellationToken)
    {
        string commandLine;
        try
        {
            commandLine = await File.ReadAllTextAsync($"/proc/{processId}/cmdline", cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "No process {ProcessId} to read: no leftover capture", processId);
            return new LeftoverStop.NotRunning();
        }

        // An empty command line is a process that has already ended and is waiting to be reaped.
        if (commandLine.Length == 0)
        {
            return new LeftoverStop.NotRunning();
        }

        var program = Path.GetFileName(commandLine.Split('\0')[0]);
        if (!string.Equals(program, Program, StringComparison.Ordinal))
        {
            logger.LogInformation("Process {ProcessId} is {Program}, not {Capture}: it is left alone", processId, program, Program);
            return new LeftoverStop.NotCapture();
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            process.Kill();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(ExitTimeout);
            await process.WaitForExitAsync(limit.Token);
            logger.LogInformation("Stopped the leftover {Capture} (process {ProcessId})", Program, processId);
            return new LeftoverStop.Stopped();
        }
        catch (ArgumentException ex)
        {
            logger.LogDebug(ex, "Process {ProcessId} ended before it could be stopped: no leftover capture", processId);
            return new LeftoverStop.NotRunning(); // it ended between the two looks
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The leftover {Capture} (process {ProcessId}) did not end in {Seconds} s", Program, processId, ExitTimeout.TotalSeconds);
            return new LeftoverStop.Failed("It did not end");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            logger.LogWarning(ex, "The leftover {Capture} (process {ProcessId}) could not be stopped", Program, processId);
            return new LeftoverStop.Failed(ex.Message);
        }
    }
}
