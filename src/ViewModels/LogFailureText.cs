using System.Globalization;
using Runwind.Core.Library;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels;

/// <summary>
/// The words for a Log that couldn't be attached: one red line, saying exactly what to do. Shared
/// by every place a Log is attached from.
/// </summary>
internal static class LogFailureText
{
    private const string Private = "This Log is private. Make it unlisted or public on Warcraft Logs.";

    // Warcraft Logs answers a private report and a deleted one alike more often than not, so this is
    // what both get, and what a report that can't be read at all gets.
    private const string CannotRead = "Can't read this Log — it may be private or deleted.";

    public static string Of(AttachLogOutcome outcome) => outcome switch
    {
        AttachLogOutcome.BadLink => LibraryViewModel.BadLogLinkText,
        AttachLogOutcome.Mismatched mismatched => Mismatch(mismatched.Differences),
        AttachLogOutcome.Private => Private,
        AttachLogOutcome.NotFound => CannotRead,
        AttachLogOutcome.Unreadable => CannotRead,
        AttachLogOutcome.RateLimited => "Warcraft Logs is still limiting requests. Try again later.",
        AttachLogOutcome.CredentialsRejected => "Warcraft Logs rejected the API client. Check it in Settings.",
        AttachLogOutcome.Unavailable unavailable => $"{unavailable.Reason}. Try again later.",
        AttachLogOutcome.NotBuilt => "Couldn't build a timeline from this Log. Keeping your copy. Details are in the log.",
        AttachLogOutcome.NotSaved => "Couldn't save the Log to the Library. Details are in the log.",
        AttachLogOutcome.NotAttached => "Something went wrong. Details are in the log.",
        _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
    };

    /// <summary>
    /// Why a Log couldn't be downloaded again, as the tooltip of the red ! on the Run: nothing was pasted, so there
    /// is no field for a red line. Every one ends in what is true: the copy the Run has is still in use.
    /// </summary>
    public static string OfRedownload(AttachLogOutcome outcome) => outcome switch
    {
        AttachLogOutcome.Private or AttachLogOutcome.NotFound or AttachLogOutcome.Unreadable
            => "Can't re-download: the Log may be private or deleted. Keeping your copy.",
        AttachLogOutcome.Mismatched mismatched => $"Can't re-download: {Mismatch(mismatched.Differences)} Keeping your copy.",
        AttachLogOutcome.RateLimited => "Can't re-download: Warcraft Logs is still limiting requests. Keeping your copy.",
        AttachLogOutcome.CredentialsRejected => "Can't re-download: Warcraft Logs rejected the API client. Check it in Settings. Keeping your copy.",
        AttachLogOutcome.Unavailable unavailable => $"Can't re-download: {unavailable.Reason}. Keeping your copy.",
        AttachLogOutcome.NotBuilt => "Can't re-download: the new copy doesn't build a timeline. Keeping your copy.",
        AttachLogOutcome.NotSaved => "Can't re-download: the new copy couldn't be saved. Keeping your copy.",
        _ => "Can't re-download: something went wrong. Details are in the log. Keeping your copy.",
    };

    /// <summary>"This Log doesn't match the Run: key level 23 in the Log, 20 on Raider.IO. Clear time 31:02 in the Log, 29:14 on Raider.IO."</summary>
    public static string Mismatch(IReadOnlyList<LogDifference> differences)
    {
        var sentences = differences.Select((difference, index) =>
        {
            var text = Describe(difference);
            return index == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
        });
        return $"This Log doesn't match the Run: {string.Join(". ", sentences)}.";
    }

    private static string Describe(LogDifference difference) => difference switch
    {
        LogDifference.NotMythicPlus => "this fight isn't a Mythic+ run",
        LogDifference.Dungeon dungeon => $"dungeon {dungeon.InLog ?? "unknown"} in the Log, {dungeon.OnRun} on Raider.IO",
        LogDifference.KeyLevel level => $"key level {level.InLog?.ToString(CultureInfo.InvariantCulture) ?? "unknown"} in the Log, {level.OnRun} on Raider.IO",
        LogDifference.ClearTime time => $"clear time {Time(time.InLog, time.OnRun)} in the Log, {Time(time.OnRun, time.InLog)} on Raider.IO",
        _ => throw new InvalidOperationException($"Unhandled difference {difference.GetType().Name}"),
    };

    // Whole seconds, unless the two only differ by less than that: "29:14.218 vs 29:14.217" is the point.
    private static string Time(TimeSpan? time, TimeSpan? other)
    {
        if (time is not { } value)
        {
            return "unknown";
        }

        var text = $"{(int)value.TotalMinutes}:{value.Seconds:00}";
        return other is { } compared && (int)compared.TotalSeconds == (int)value.TotalSeconds ? $"{text}.{value.Milliseconds:000}" : text;
    }
}
