using Microsoft.Extensions.Logging;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;

namespace Runwind.Sources.Tools;

/// <summary>
/// Looks for gpu-screen-recorder like any program (<see cref="ProcessToolProbe"/>), and when it is there and new
/// enough asks it <c>--info</c> for its video codecs and capture options. Every check of the tool asks again, so the
/// answer is as current as the path and the version.
/// </summary>
public sealed class GpuScreenRecorderProbe(
    ProcessToolProbe program,
    IProcessRunner processes,
    TimeProvider timeProvider,
    ILogger<GpuScreenRecorderProbe> logger) : IToolProbe
{
    public Tool Tool => Tool.GpuScreenRecorder;

    public async Task<ToolState> ProbeAsync(string? userPath, CancellationToken cancellationToken)
    {
        var state = await program.ProbeAsync(userPath, cancellationToken);
        if (state is not ToolState.Found found)
        {
            return state;
        }

        using var timeout = new CancellationTokenSource(ProcessToolProbe.Timeout, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var run = await processes.RunAsync(found.Location, ["--info"], either.Token);
            if (run is ProcessRun.Exited { ExitCode: 0 } exited)
            {
                var info = GpuScreenRecorderInfo.Parse(exited.Output);
                logger.LogInformation("gpu-screen-recorder at {Location} offers codecs {Codecs} and capture {CaptureOptions}", found.Location, info.Codecs, info.CaptureOptions);
                return found with { RecorderInfo = info };
            }

            logger.LogWarning("gpu-screen-recorder at {Location} gave no --info: {Run}", found.Location, run);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("gpu-screen-recorder at {Location} did not answer --info in {Seconds} s", found.Location, ProcessToolProbe.Timeout.TotalSeconds);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "gpu-screen-recorder at {Location} could not be run for --info", found.Location);
        }

        // It answered its version, so it is there; what it can do is unknown, and later users treat that as nothing.
        return found;
    }
}
