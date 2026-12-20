namespace Runwind.Core.Logs;

/// <summary>
/// Where a Log lives. A closed type: a new kind of Log is a new case here and a case in <see cref="LogRegistry"/>.
/// A kind downloaded from a new host brings its own source seam, as Warcraft Logs has <c>IWarcraftLogsLogSource</c>;
/// a Log read from a file on this machine needs no source at all.
/// </summary>
public abstract record LogLocator
{
    private LogLocator() { }

    /// <summary>
    /// A Warcraft Logs report and, when the link named one, the fight in it. A locator a Run keeps
    /// always names its fight; one read from a pasted link may not.
    /// </summary>
    public sealed record WarcraftLogs(string ReportCode, int? Fight) : LogLocator
    {
        public override string ToString() => Fight is { } fight ? $"warcraftlogs:{ReportCode}#{fight}" : $"warcraftlogs:{ReportCode}";
    }

    /// <summary>
    /// The slice of the player's own combat log that the Recorder kept with the Run, in <c>log/local/slice.txt.gz</c>. It names
    /// nothing else: the Run has one such Log, and it is never downloaded.
    /// </summary>
    public sealed record Local : LogLocator
    {
        public override string ToString() => "local";
    }
}
