using Runwind.Core.Replay;

namespace Runwind.Core.Logs;

/// <summary>
/// Turns the raw responses kept for one kind of Log into <see cref="CombatEvents"/>. Pure: no I/O.
/// Only the parser for a host knows that host's field names.
/// </summary>
public interface ILogParser
{
    /// <summary>True when this adapter reads Logs of <paramref name="locator"/>'s kind.</summary>
    bool Handles(LogLocator locator);

    LogParseResult Parse(IReadOnlyList<LogFile> files);
}

/// <summary>What reading a Log came to. A closed type.</summary>
public abstract record LogParseResult
{
    private LogParseResult() { }

    public sealed record Parsed(CombatEvents Events) : LogParseResult;

    /// <summary>The responses aren't what the host is meant to send, or some are missing.</summary>
    public sealed record Unreadable(string Reason) : LogParseResult;
}
