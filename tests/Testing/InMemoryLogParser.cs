using System.Collections.Immutable;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Testing;

/// <summary>
/// A Log parser that answers what a test says, whatever the files hold. Set <see cref="Gate"/> to hold
/// a parse part-way, so a test can look at the app while the Replay is being built.
/// </summary>
public sealed class InMemoryLogParser : ILogParser
{
    /// <summary>What every parse answers. Starts as a short Run with one trash Pull.</summary>
    public LogParseResult Result { get; set; } = new LogParseResult.Parsed(
        new CombatEvents(new LogTime(600_000), [new CombatPull("Pull 1", IsBoss: false, new LogTime(30_000), new LogTime(60_000), [])]));

    /// <summary>While set, a parse waits for this task before it answers. It runs on a thread-pool thread, so waiting blocks nothing the test needs.</summary>
    public Task? Gate { get; set; }

    /// <summary>The files each parse was given, in order.</summary>
    public List<IReadOnlyList<LogFile>> Parsed { get; } = [];

    /// <summary>A model with no Pulls, for a test that only needs the Replay to build.</summary>
    public static LogParseResult Empty(LogTime end) => new LogParseResult.Parsed(new CombatEvents(end, ImmutableArray<CombatPull>.Empty));

    public bool Handles(LogLocator locator) => true;

    public LogParseResult Parse(IReadOnlyList<LogFile> files)
    {
        Parsed.Add(files);
        Gate?.Wait();
        return Result;
    }
}
