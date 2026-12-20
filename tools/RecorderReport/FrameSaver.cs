using System.Diagnostics;
using System.Globalization;

namespace Runwind.RecorderReport;

/// <summary>Saves the frames around Key start of a Recording as PNGs, with ffmpeg.</summary>
public sealed class FrameSaver(string ffmpeg)
{
    /// <summary>Where the frames are, in seconds from Key start: dense around zero, where the countdown ends.</summary>
    public static readonly IReadOnlyList<double> Offsets = [-1.0, -0.75, -0.5, -0.25, 0.0, 0.25, 0.5, 0.75, 1.0];

    /// <summary>
    /// Writes <c>&lt;runId&gt;-keystart[+-]0.25s.png</c> for each offset that is inside the video, and returns the files.
    /// An ffmpeg that can't be run is an exception for the caller to report; a frame past the video's end is just not written.
    /// </summary>
    public async Task<IReadOnlyList<string>> SaveAsync(string video, string runId, double keyStartSeconds, string folder, CancellationToken cancellationToken)
    {
        await EnsureRunsAsync(cancellationToken);
        Directory.CreateDirectory(folder);
        var saved = new List<string>();
        foreach (var offset in Offsets)
        {
            var at = keyStartSeconds + offset;
            if (at < 0)
            {
                continue;
            }

            var file = Path.Combine(folder, $"{runId}-keystart{offset.ToString("+0.00;-0.00", CultureInfo.InvariantCulture)}s.png");
            var info = new ProcessStartInfo(ffmpeg) { RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var argument in new[] { "-v", "error", "-y", "-ss", at.ToString("0.###", CultureInfo.InvariantCulture), "-i", video, "-frames:v", "1", file })
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info) ?? throw new InvalidOperationException($"{ffmpeg} did not start.");
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            await Task.WhenAll(output, error);
            if (process.ExitCode == 0 && File.Exists(file))
            {
                saved.Add(file);
            }
        }

        return saved;
    }

    // Before any folder is made: an ffmpeg that can't be run leaves nothing behind.
    private async Task EnsureRunsAsync(CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(ffmpeg, "-version") { RedirectStandardError = true, RedirectStandardOutput = true };
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{ffmpeg} did not start.");
        await Task.WhenAll(process.StandardOutput.ReadToEndAsync(cancellationToken), process.StandardError.ReadToEndAsync(cancellationToken));
        await process.WaitForExitAsync(cancellationToken);
    }
}
