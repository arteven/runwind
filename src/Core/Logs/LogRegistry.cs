using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Runwind.Core.WarcraftLogs;
using static Runwind.Core.JsonFields;

namespace Runwind.Core.Logs;

/// <summary>
/// Picks the finder for a <see cref="LogSearch"/> and the source for a <see cref="LogLocator"/>,
/// knows how each kind of Log is downloaded, and how a locator is written to and read from
/// <c>run.json</c>. The one place that switches on the locator type.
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

    /// <summary>
    /// True when this kind of Log is downloaded from a host, which means it has a source and a download.
    /// A Log that isn't (one cut from a file on this machine) is kept, matched and read like any other, and has neither.
    /// </summary>
    public static bool IsDownloaded(LogLocator locator) => locator is LogLocator.WarcraftLogs;

    /// <exception cref="InvalidOperationException">No adapter fetches this kind of Log, or it is not downloaded.</exception>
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
        _ => throw new InvalidOperationException($"Cannot save a Log of locator {locator}."),
    };

    /// <exception cref="FormatException">The locator is of an unknown type or is missing a field.</exception>
    public static LogLocator Decode(JsonObject locator) => Str(locator, "type") switch
    {
        "warcraftlogs" => new LogLocator.WarcraftLogs(Str(locator, "report"), Int(locator, "fight")),
        var type => throw new FormatException($"unknown Log type '{type}'"),
    };

    /// <summary>The folder inside a Run's <c>log/</c> that holds this Log's files.</summary>
    public static string FolderName(LogLocator locator) => locator switch
    {
        LogLocator.WarcraftLogs { Fight: { } fight } warcraftLogs => $"{warcraftLogs.ReportCode}-{fight}",
        _ => throw new InvalidOperationException($"Cannot keep a Log of locator {locator}."),
    };
}
