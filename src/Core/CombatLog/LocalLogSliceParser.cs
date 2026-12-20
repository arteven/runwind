using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.CombatLog;

/// <summary>
/// Reads a recorded Run's Log, the slice of the game's own combat log, into combat events. Pure: the slice is already in memory.
/// A Log read from a file on this machine is never downloaded.
/// </summary>
public sealed class LocalLogSliceParser : ILogParser
{
    public bool Handles(LogLocator locator) => locator is LogLocator.Local;

    public LogParseResult Parse(IReadOnlyList<LogFile> files)
    {
        if (files.All(file => file.Name != LogRegistry.LocalSliceName))
        {
            return new LogParseResult.Unreadable("The Log slice is missing");
        }

        return RecordedLog.Read(files) is { } key
            ? new LogParseResult.Parsed(key.Events)
            : new LogParseResult.Unreadable("The Log slice holds no key");
    }
}
