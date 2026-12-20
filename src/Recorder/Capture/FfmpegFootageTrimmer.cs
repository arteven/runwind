using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;

namespace Runwind.Recorder.Capture;

/// <summary>Trims a recording and tells its length with ffmpeg, run through the process runner. Nothing is re-encoded.</summary>
public sealed partial class FfmpegFootageTrimmer(IProcessRunner processes, IToolPrograms tools, ILogger<FfmpegFootageTrimmer> logger) : IFootageTrimmer
{
    public async Task<FootageTime?> DurationOfAsync(string file, CancellationToken cancellationToken)
    {
        if (tools.LocationOf(Tool.Ffmpeg) is not { } ffmpeg)
        {
            logger.LogWarning("The length of {File} is not known: ffmpeg was not found", Path.GetFileName(file));
            return null;
        }

        // `ffmpeg -i file` with no output exits with an error after printing what the file holds, its duration among it.
        var run = await processes.RunAsync(ffmpeg, ["-hide_banner", "-i", file], cancellationToken);
        if (run is not ProcessRun.Exited exited)
        {
            logger.LogWarning("The length of {File} is not known: ffmpeg could not be run", Path.GetFileName(file));
            return null;
        }

        if (DurationLine().Match(exited.Error) is not { Success: true } match)
        {
            logger.LogWarning("The length of {File} is not known: ffmpeg gave none (exit code {ExitCode})", Path.GetFileName(file), exited.ExitCode);
            return null;
        }

        var duration = new TimeSpan(
            int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["s"].Value, CultureInfo.InvariantCulture))
            + TimeSpan.FromSeconds(double.Parse("0." + match.Groups["f"].Value, CultureInfo.InvariantCulture));
        logger.LogDebug("{File} is {Seconds:0.00} s long", Path.GetFileName(file), duration.TotalSeconds);
        return FootageTime.FromSeconds(duration.TotalSeconds);
    }

    public async Task<TrimResult> TrimAsync(string file, FootageTime keep, CancellationToken cancellationToken)
    {
        if (tools.LocationOf(Tool.Ffmpeg) is not { } ffmpeg)
        {
            logger.LogWarning("{File} is not trimmed: ffmpeg was not found", Path.GetFileName(file));
            return new TrimResult.Failed("ffmpeg was not found");
        }

        // Cut into a file beside it, which replaces the original only when ffmpeg is done: the video is never half-trimmed.
        var trimmed = Path.Combine(Path.GetDirectoryName(file) ?? ".", Path.GetFileNameWithoutExtension(file) + ".trimming" + Path.GetExtension(file));
        var seconds = (keep.Milliseconds / 1000d).ToString("0.###", CultureInfo.InvariantCulture);
        var run = await processes.RunAsync(ffmpeg, ["-hide_banner", "-y", "-i", file, "-map", "0", "-c", "copy", "-t", seconds, trimmed], cancellationToken);
        if (run is ProcessRun.Exited { ExitCode: 0 })
        {
            File.Move(trimmed, file, overwrite: true);
            logger.LogInformation("Trimmed {File} to {Seconds} s", Path.GetFileName(file), seconds);
            return new TrimResult.Trimmed();
        }

        File.Delete(trimmed);
        var why = run is ProcessRun.Exited exited ? $"ffmpeg exited with code {exited.ExitCode}" : "ffmpeg could not be run";
        logger.LogWarning("Trimming {File} to {Seconds} s failed: {Why}", Path.GetFileName(file), seconds, why);
        return new TrimResult.Failed(why);
    }

    [GeneratedRegex(@"Duration:\s*(?<h>\d+):(?<m>\d+):(?<s>\d+)\.(?<f>\d+)")]
    private static partial Regex DurationLine();
}
