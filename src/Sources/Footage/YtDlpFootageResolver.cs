using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Runwind.Core.Diagnostics;
using Runwind.Core.Footage;
using Runwind.Sources.Processes;

namespace Runwind.Sources.Footage;

/// <summary>How yt-dlp is run.</summary>
/// <param name="Program">Its name, looked up on <c>PATH</c>, or a full path to it.</param>
public sealed record YtDlpOptions(string Program = "yt-dlp");

/// <summary>
/// Resolves Footage with yt-dlp: <c>yt-dlp -J</c> says where the video streams from, and the player
/// is handed that address. mpv's own yt-dlp hook is not used, because it shifts Twitch timing by
/// about 63 s. Twitch only for now.
/// </summary>
/// <remarks>
/// Every run is logged with its exit code. The stream address is signed, so only its host is logged,
/// with the Footage id.
/// </remarks>
public sealed partial class YtDlpFootageResolver(
    YtDlpOptions options,
    IProcessRunner processes,
    TimeProvider timeProvider,
    ILogger<YtDlpFootageResolver> logger) : IFootageResolver
{
    /// <summary>How long a run may take before it is stopped.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private const string Tool = "yt-dlp";

    public bool Handles(FootageLocator locator) => locator is FootageLocator.Twitch;

    public async Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        (await RunAsync(locator, cancellationToken)).Resolution;

    // yt-dlp has no lighter question than the one playing asks, so a check is a resolve whose stream is dropped.
    public async Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        var (resolution, aboutTheVideo) = await RunAsync(locator, cancellationToken);
        return resolution switch
        {
            FootageResolution.Resolved => new FootageAvailability.Available(),
            FootageResolution.ToolMissing missing => new FootageAvailability.ToolMissing(missing.Tool),
            FootageResolution.Unavailable unavailable when aboutTheVideo => new FootageAvailability.Gone(unavailable.Reason),
            FootageResolution.Unavailable unavailable => new FootageAvailability.Unknown(unavailable.Reason),
            _ => throw new InvalidOperationException($"Unhandled resolution {resolution.GetType().Name}"),
        };
    }

    // What the run came to, and whether a failure is about the video itself rather than about getting to it.
    private async Task<(FootageResolution Resolution, bool AboutTheVideo)> RunAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        var id = ((FootageLocator.Twitch)locator).VideoId;
        // Twitch writes a video's id with or without a "v" before the number.
        var number = id.StartsWith('v') ? id[1..] : id;
        if (number.Length == 0 || !number.All(char.IsAsciiDigit))
        {
            logger.LogWarning("Twitch Footage {VideoId} is not a video id", id);
            return (new FootageResolution.Unavailable("this is not a Twitch video id"), true);
        }

        // The user's own yt-dlp configuration could change what comes out. "b" is the best single stream with picture and sound.
        string[] arguments = ["--ignore-config", "--no-playlist", "--no-warnings", "-f", "b", "-J", "--", $"https://www.twitch.tv/videos/{number}"];

        using var timeout = new CancellationTokenSource(Timeout, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var started = timeProvider.GetTimestamp();
        ProcessRun run;
        try
        {
            run = await processes.RunAsync(options.Program, arguments, either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("yt-dlp for Twitch Footage {VideoId} was stopped after {ElapsedMs} ms", id, ElapsedMs(started));
            return (new FootageResolution.Unavailable("yt-dlp took too long"), false);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "yt-dlp for Twitch Footage {VideoId} could not be run", id);
            return (new FootageResolution.Unavailable("yt-dlp could not be run"), false);
        }

        if (run is not ProcessRun.Exited exited)
        {
            logger.LogWarning("yt-dlp was not found, so Twitch Footage {VideoId} can't be resolved", id);
            return (new FootageResolution.ToolMissing(Tool), false);
        }

        logger.LogInformation("yt-dlp for Twitch Footage {VideoId} exited with {ExitCode} in {ElapsedMs} ms", id, exited.ExitCode, ElapsedMs(started));
        return exited.ExitCode == 0 ? (ReadStream(id, exited.Output), false) : Failure(id, exited.Error);
    }

    private FootageResolution ReadStream(string id, string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("url", out var url)
                && url.ValueKind == JsonValueKind.String
                && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var stream)
                && (stream.Scheme == Uri.UriSchemeHttps || stream.Scheme == Uri.UriSchemeHttp))
            {
                logger.LogInformation("Resolved Twitch Footage {VideoId} to a stream on {Host}", id, stream.Host);
                return new FootageResolution.Resolved(stream);
            }

            logger.LogWarning("yt-dlp gave no stream address for Twitch Footage {VideoId}", id);
        }
        catch (JsonException ex)
        {
            // The exception names a position in the output, never its text.
            logger.LogWarning(ex, "yt-dlp's answer for Twitch Footage {VideoId} is not JSON", id);
        }

        return new FootageResolution.Unavailable("yt-dlp gave no stream to play");
    }

    private (FootageResolution Resolution, bool AboutTheVideo) Failure(string id, string error)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(text => text.StartsWith("ERROR:", StringComparison.Ordinal)) ?? "ERROR: no reason given";
        var message = StreamAddresses.Redact(ErrorPrefix().Replace(line, string.Empty));
        logger.LogWarning("yt-dlp could not resolve Twitch Footage {VideoId}: {Message}", id, message);

        if (message.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return (new FootageResolution.Unavailable("the video was removed"), true);
        }

        if (message.Contains("subscriber", StringComparison.OrdinalIgnoreCase))
        {
            return (new FootageResolution.Unavailable("the video is for subscribers only"), true);
        }

        if (message.Contains("private video", StringComparison.OrdinalIgnoreCase))
        {
            return (new FootageResolution.Unavailable("the video is private"), true);
        }

        return (new FootageResolution.Unavailable($"yt-dlp failed: {(message.Length > 160 ? message[..160] + "…" : message)}"), false);
    }

    private long ElapsedMs(long started) => (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;

    // "ERROR: [twitch:vod] 1: " before the message itself.
    [GeneratedRegex(@"^ERROR:\s*(\[[^\]]*\]\s*)?([^\s:]+:\s+)?")]
    private static partial Regex ErrorPrefix();
}
