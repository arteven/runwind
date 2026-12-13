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
/// is handed those addresses. mpv's own yt-dlp hook is not used, because it shifts Twitch timing by
/// about 63 s. There is one adapter per site, which says what to ask for and what its answers mean.
/// </summary>
/// <remarks>
/// Every run is logged with its exit code. A stream address is signed, so only its host is logged,
/// with the Footage id.
/// </remarks>
public abstract partial class YtDlpFootageResolver(
    YtDlpOptions options,
    IProcessRunner processes,
    TimeProvider timeProvider,
    ILogger logger) : IFootageResolver
{
    /// <summary>How long a run may take before it is stopped.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private const string Tool = "yt-dlp";

    // The JavaScript runtime yt-dlp runs a site's scripts with, looked up on PATH as yt-dlp looks it up.
    private const string DenoProgram = "deno";

    /// <summary>The site's name, for the log and for the screen.</summary>
    protected abstract string Platform { get; }

    /// <summary>What <c>-f</c> asks for.</summary>
    protected abstract string Format { get; }

    /// <summary>
    /// True when yt-dlp needs Deno for this site. It answers without it too, with fewer formats and no
    /// word of what is missing, so Deno is asked after before the run.
    /// </summary>
    protected virtual bool NeedsDeno => false;

    public abstract bool Handles(FootageLocator locator);

    /// <summary>The video's id and the page yt-dlp is pointed at, which is null when the id can't be one of the site's.</summary>
    protected abstract (string Id, string? Page) VideoOf(FootageLocator locator);

    /// <summary>
    /// What an error of yt-dlp's means, and whether it is about the video itself rather than about getting
    /// to it; null when the site's adapter doesn't know it.
    /// </summary>
    protected abstract (string Reason, bool AboutTheVideo)? Explain(string message);

    public async Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        (await RunAsync(locator, cancellationToken)).Resolution;

    // yt-dlp has no lighter question than the one playing asks, so a check is a resolve whose streams are dropped.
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
        var (id, page) = VideoOf(locator);
        if (page is null)
        {
            logger.LogWarning("{Platform} Footage {VideoId} is not a video id", Platform, id);
            return (new FootageResolution.Unavailable($"this is not a {Platform} video id"), true);
        }

        // The user's own yt-dlp configuration could change what comes out.
        string[] arguments = ["--ignore-config", "--no-playlist", "--no-warnings", "-f", Format, "-J", "--", page];

        using var timeout = new CancellationTokenSource(Timeout, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var started = timeProvider.GetTimestamp();
        ProcessRun run;
        try
        {
            if (NeedsDeno && !await DenoWorksAsync(id, either.Token))
            {
                return (new FootageResolution.ToolMissing("Deno"), false);
            }

            run = await processes.RunAsync(options.Program, arguments, either.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("yt-dlp for {Platform} Footage {VideoId} was stopped after {ElapsedMs} ms", Platform, id, ElapsedMs(started));
            return (new FootageResolution.Unavailable("yt-dlp took too long"), false);
        }
        catch (Exception ex) when (IsFailureToRun(ex))
        {
            logger.LogError(ex, "yt-dlp for {Platform} Footage {VideoId} could not be run", Platform, id);
            return (new FootageResolution.Unavailable("yt-dlp could not be run"), false);
        }

        if (run is not ProcessRun.Exited exited)
        {
            logger.LogWarning("yt-dlp was not found, so {Platform} Footage {VideoId} can't be resolved", Platform, id);
            return (new FootageResolution.ToolMissing(Tool), false);
        }

        logger.LogInformation("yt-dlp for {Platform} Footage {VideoId} exited with {ExitCode} in {ElapsedMs} ms", Platform, id, exited.ExitCode, ElapsedMs(started));
        return exited.ExitCode == 0 ? (ReadStreams(id, exited.Output), false) : Failure(id, exited.Error);
    }

    // What starting a program or reading its output can throw.
    private static bool IsFailureToRun(Exception ex) =>
        ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException;

    // yt-dlp goes on without a Deno whose version it can't get, just as without none.
    private async Task<bool> DenoWorksAsync(string id, CancellationToken cancellationToken)
    {
        ProcessRun run;
        try
        {
            run = await processes.RunAsync(DenoProgram, ["--version"], cancellationToken);
        }
        catch (Exception ex) when (IsFailureToRun(ex))
        {
            logger.LogError(ex, "Deno could not be run, so {Platform} Footage {VideoId} can't be resolved", Platform, id);
            return false;
        }

        if (run is ProcessRun.Exited { ExitCode: 0 })
        {
            return true;
        }

        if (run is ProcessRun.Exited failed)
        {
            logger.LogWarning("Deno exited with {ExitCode}, so {Platform} Footage {VideoId} can't be resolved", failed.ExitCode, Platform, id);
        }
        else
        {
            logger.LogWarning("Deno was not found, so {Platform} Footage {VideoId} can't be resolved", Platform, id);
        }

        return false;
    }

    private FootageResolution ReadStreams(string id, string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (StreamsIn(document.RootElement) is { } streams)
            {
                logger.LogInformation("Resolved {Platform} Footage {VideoId} to a stream on {Host}", Platform, id, streams.Video.Host);
                return new FootageResolution.Resolved(streams.Video, streams.Audio);
            }

            logger.LogWarning("yt-dlp gave no stream address for {Platform} Footage {VideoId}", Platform, id);
        }
        catch (JsonException ex)
        {
            // The exception names a position in the output, never its text.
            logger.LogWarning(ex, "yt-dlp's answer for {Platform} Footage {VideoId} is not JSON", Platform, id);
        }

        return new FootageResolution.Unavailable("yt-dlp gave no stream to play");
    }

    // One address for picture and sound, or, where the site serves them apart, one for each in "requested_formats".
    private static (Uri Video, Uri? Audio)? StreamsIn(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (answer.TryGetProperty("requested_formats", out var formats) && formats.ValueKind == JsonValueKind.Array)
        {
            var video = WebAddress(formats.EnumerateArray().FirstOrDefault(format => !IsSoundOnly(format)));
            var audio = WebAddress(formats.EnumerateArray().FirstOrDefault(IsSoundOnly));
            return video is not null && audio is not null ? (video, audio) : null;
        }

        return WebAddress(answer) is { } stream ? (stream, null) : null;
    }

    private static bool IsSoundOnly(JsonElement format) =>
        format.ValueKind == JsonValueKind.Object
        && format.TryGetProperty("vcodec", out var codec)
        && codec.ValueKind == JsonValueKind.String
        && codec.ValueEquals("none");

    private static Uri? WebAddress(JsonElement format) =>
        format.ValueKind == JsonValueKind.Object
        && format.TryGetProperty("url", out var url)
        && url.ValueKind == JsonValueKind.String
        && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var stream)
        && (stream.Scheme == Uri.UriSchemeHttps || stream.Scheme == Uri.UriSchemeHttp)
            ? stream
            : null;

    private (FootageResolution Resolution, bool AboutTheVideo) Failure(string id, string error)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(text => text.StartsWith("ERROR:", StringComparison.Ordinal)) ?? "ERROR: no reason given";
        var message = StreamAddresses.Redact(ErrorPrefix().Replace(line, string.Empty));
        logger.LogWarning("yt-dlp could not resolve {Platform} Footage {VideoId}: {Message}", Platform, id, message);

        var (reason, aboutTheVideo) = Explain(message)
            ?? ($"yt-dlp failed: {(message.Length > 160 ? message[..160] + "…" : message)}", false);
        return (new FootageResolution.Unavailable(reason), aboutTheVideo);
    }

    private long ElapsedMs(long started) => (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;

    // "ERROR: [twitch:vod] 1: " before the message itself.
    [GeneratedRegex(@"^ERROR:\s*(\[[^\]]*\]\s*)?([^\s:]+:\s+)?")]
    private static partial Regex ErrorPrefix();
}
