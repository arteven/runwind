namespace Runwind.Core.Logs;

/// <summary>
/// Where a Log lives. A closed type: a new kind of Log is a new case here, plus an
/// <see cref="IWarcraftLogsLogSource"/> adapter and a case in <see cref="LogRegistry"/>.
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
}
