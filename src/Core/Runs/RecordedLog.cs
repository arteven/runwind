using Runwind.Core.CombatLog;
using Runwind.Core.Logs;

namespace Runwind.Core.Runs;

/// <summary>Finds the key in a recorded Run's Log slice.</summary>
internal static class RecordedLog
{
    /// <summary>
    /// The key the slice holds: the Recorder cuts one key per slice, so it is the last one the parser found (a start line
    /// the game wrote again for the same key continues it). Null when there is none.
    /// </summary>
    public static LocalKey? Read(IReadOnlyList<LogFile> log)
    {
        var slice = log.FirstOrDefault(file => file.Name == LogRegistry.LocalSliceName);
        return slice is null ? null : LocalLogParser.Parse(slice.Body).Keys.LastOrDefault();
    }
}
