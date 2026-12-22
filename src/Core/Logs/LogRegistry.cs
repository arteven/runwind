using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Runwind.Core.WarcraftLogs;
using static Runwind.Core.JsonFields;

namespace Runwind.Core.Logs;

/// <summary>
/// Picks the finder for a <see cref="LogSearch"/> and the source for a <see cref="LogLocator"/>,
/// knows how a downloaded kind of Log is downloaded (only Warcraft Logs so far), and how a locator is written to and read from
/// <c>run.json</c>. The one place that switches on the locator type. No kind of Log other than Warcraft Logs is handled yet.
/// </summary>
public sealed class LogRegistry(
    IEnumerable<ILogFinder> finders,
    IEnumerable<IWarcraftLogsLogSource> sources,
    WarcraftLogsBudget budget,
    TimeProvider timeProvider,
    ILoggerFactory loggerFactory)
{
    private readonly WarcraftLogsDownload _warcraftLogsDownload = new(budget, timeProvider, loggerFactory.CreateLogger<WarcraftLogsDownload>());
    private readonly ILogFinder[] _finders = [.. finders];
    private readonly IWarcraftLogsLogSource[] _sources = [.. sources];

    /// <exception cref="InvalidOperationException">No adapter finds Logs from this kind of search.</exception>
    public ILogFinder FinderFor(LogSearch search) =>
        _finders.FirstOrDefault(finder => finder.Handles(search))
        ?? throw new InvalidOperationException($"No Log finder for {search.GetType().Name}.");

    /// <exception cref="InvalidOperationException">No adapter fetches this kind of Log.</exception>
    public IWarcraftLogsLogSource SourceFor(LogLocator locator) =>
        _sources.FirstOrDefault(source => source.Handles(locator))
        ?? throw new InvalidOperationException($"No Log source for {locator.GetType().Name} ({locator}).");

    /// <summary>Downloads the Log <paramref name="locator"/> names, or the fight in it that is <paramref name="run"/>.</summary>
    public Task<LogDownloadResult> DownloadAsync(
        LogLocator locator,
        LogRunKey run,
        IProgress<LogProgress>? progress,
        CancellationToken cancellationToken) => locator switch
        {
            LogLocator.WarcraftLogs warcraftLogs => _warcraftLogsDownload.RunAsync(warcraftLogs, run, SourceFor(locator), progress, cancellationToken),
            _ => throw new InvalidOperationException($"No Log download for {locator.GetType().Name} ({locator})."),
        };

    /// <summary>True when this kind of Log can be downloaded: a local Log has nothing to download it from.</summary>
    public static bool CanDownload(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    /// <summary>
    /// How a kept Log differs from <paramref name="run"/>, from its raw responses alone: empty when it is still this Run's,
    /// null when they can't say.
    /// </summary>
    public static IReadOnlyList<LogDifference>? Differences(LogLocator locator, IReadOnlyList<LogFile> files, LogRunKey run) => locator switch
    {
        LogLocator.WarcraftLogs warcraftLogs => WarcraftLogsDownload.Differences(warcraftLogs, files, run),
        _ => throw new InvalidOperationException($"No Log match for {locator.GetType().Name} ({locator})."),
    };

    /// <summary>The locator as <c>run.json</c> keeps it. A kept locator names its fight.</summary>
    public static JsonObject Encode(LogLocator locator) => locator switch
    {
        LogLocator.WarcraftLogs { Fight: { } fight } warcraftLogs => new JsonObject { ["type"] = "warcraftlogs", ["report"] = warcraftLogs.ReportCode, ["fight"] = fight },
        LogLocator.Local => new JsonObject { ["type"] = "local" },
        _ => throw new InvalidOperationException($"Cannot save a Log of locator {locator}."),
    };

    /// <exception cref="FormatException">The locator is of an unknown type or is missing a field.</exception>
    public static LogLocator Decode(JsonObject locator) => Str(locator, "type") switch
    {
        "warcraftlogs" => new LogLocator.WarcraftLogs(Str(locator, "report"), Int(locator, "fight")),
        "local" => new LogLocator.Local(),
        var type => throw new FormatException($"unknown Log type '{type}'"),
    };

    /// <summary>The folder inside a Run's <c>log/</c> that holds this Log's files.</summary>
    public static string FolderName(LogLocator locator) => locator switch
    {
        LogLocator.WarcraftLogs { Fight: { } fight } warcraftLogs => $"{warcraftLogs.ReportCode}-{fight}",
        LogLocator.Local => "local",
        _ => throw new InvalidOperationException($"Cannot keep a Log of locator {locator}."),
    };

    /// <summary>The extension a kept Log's files have before the <c>.gz</c>: a Warcraft Logs response is JSON, a slice of the game's combat log is text.</summary>
    public static string FileExtension(LogLocator locator) => locator switch
    {
        LogLocator.WarcraftLogs => ".json",
        LogLocator.Local => ".txt",
        _ => throw new InvalidOperationException($"Cannot keep a Log of locator {locator}."),
    };

    /// <summary>What the slice of a recorded Run's combat log is called in its <see cref="LogFile"/>s (<c>slice.txt.gz</c> on disk).</summary>
    public const string LocalSliceName = "slice";
}
