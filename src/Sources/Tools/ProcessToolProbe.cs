using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;

namespace Runwind.Sources.Tools;

/// <summary>How a program on the machine is looked for and asked its version.</summary>
/// <param name="Tool">Which tool it is.</param>
/// <param name="Program">Its name, looked up on <c>PATH</c>.</param>
/// <param name="VersionArguments">What makes it print its version.</param>
/// <param name="VersionPattern">Finds the version in what it prints: the first group.</param>
/// <param name="Minimum">The oldest version Runwind can use; null when any that answers will do.</param>
public sealed record ProgramSpec(Tool Tool, string Program, string[] VersionArguments, Regex VersionPattern, string? Minimum)
{
    /// <summary>yt-dlp, from the first release that takes <c>--js-runtimes</c>, which YouTube needs.</summary>
    public static ProgramSpec YtDlp { get; } = new(Tool.YtDlp, "yt-dlp", ["--version"], new Regex(@"^\s*(\d+(?:\.\d+)+)", RegexOptions.CultureInvariant), "2025.11.12");

    /// <summary>Deno, from the first release yt-dlp supports as its JavaScript runtime.</summary>
    public static ProgramSpec Deno { get; } = new(Tool.Deno, "deno", ["--version"], new Regex(@"^\s*deno\s+(\d+(?:\.\d+)+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), "2.3.0");

    /// <summary>gpu-screen-recorder, from the oldest release Runwind's capture was proved against.</summary>
    public static ProgramSpec GpuScreenRecorder { get; } = new(Tool.GpuScreenRecorder, "gpu-screen-recorder", ["--version"], new Regex(@"^\s*(\d+(?:\.\d+)+)", RegexOptions.CultureInvariant), "6.1.7");

    /// <summary>ffmpeg: it has to answer, whatever its version. Builds say "7.1.1-1", "n7.1" or "N-118000-gabc123".</summary>
    public static ProgramSpec Ffmpeg { get; } = new(Tool.Ffmpeg, "ffmpeg", ["-version"], new Regex(@"^\s*ffmpeg version (\S+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), null);
}

/// <summary>
/// Looks for a program: at the path the user set, or else on <c>PATH</c>; then runs it for its version.
/// Each lookup and each run is logged.
/// </summary>
public sealed class ProcessToolProbe(
    ProgramSpec spec,
    IProcessRunner processes,
    Func<string, string?> environment,
    Func<string, bool> fileExists,
    TimeProvider timeProvider,
    ILogger<ProcessToolProbe> logger) : IToolProbe
{
    /// <summary>How long a program may take to say its version.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public Tool Tool => spec.Tool;

    public async Task<ToolState> ProbeAsync(string? userPath, CancellationToken cancellationToken)
    {
        var name = spec.Tool.Name();
        string location;
        if (userPath is not null)
        {
            if (!fileExists(userPath))
            {
                logger.LogWarning("No file for {Tool} at the path the user set", name);
                return new ToolState.Missing($"There is no file at {userPath}.");
            }

            location = userPath;
        }
        else
        {
            var found = ExecutableFinder.Find(
                spec.Program,
                environment("PATH"),
                OperatingSystem.IsWindows() ? environment("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD" : null,
                fileExists);
            if (found is null)
            {
                logger.LogWarning("{Tool} is not on PATH", name);
                return new ToolState.Missing($"{spec.Program} is not on PATH.");
            }

            location = found;
        }

        logger.LogDebug("Asking {Tool} at {Location} its version", name, location);
        using var timeout = new CancellationTokenSource(Timeout, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        ProcessRun run;
        try
        {
            run = await processes.RunAsync(location, spec.VersionArguments, either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("{Tool} at {Location} did not say its version in {Seconds} s", name, location, Timeout.TotalSeconds);
            return new ToolState.Missing($"{location} did not answer.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "{Tool} at {Location} could not be run", name, location);
            return new ToolState.Missing($"{location} can't be run.");
        }

        if (run is not ProcessRun.Exited exited)
        {
            logger.LogWarning("{Tool} at {Location} was not found when run", name, location);
            return new ToolState.Missing($"There is no file at {location}.");
        }

        logger.LogInformation("{Tool} at {Location} exited with {ExitCode} when asked its version", name, location, exited.ExitCode);
        if (exited.ExitCode != 0)
        {
            return new ToolState.Missing($"{location} failed when asked its version (exit code {exited.ExitCode}).");
        }

        if (spec.VersionPattern.Match(exited.Output) is not { Success: true } match)
        {
            logger.LogWarning("{Tool} at {Location} said no version Runwind can read", name, location);
            return new ToolState.Missing($"{location} is not {name}: it said no version.");
        }

        var version = match.Groups[1].Value;
        if (spec.Minimum is null)
        {
            return new ToolState.Found(location, version);
        }

        var parsed = ToolVersion.TryParse(version);
        return parsed is not null && ToolVersion.AtLeast(parsed, ToolVersion.TryParse(spec.Minimum)!)
            ? new ToolState.Found(location, version)
            : new ToolState.TooOld(location, version, spec.Minimum);
    }
}
