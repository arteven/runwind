using System.Globalization;
using System.Text;

namespace Runwind.Core.WarcraftLogs;

/// <summary>What a Run is, as far as matching a Log to it goes.</summary>
public sealed record LogRunKey(string Dungeon, int Level, TimeSpan ClearTime);

/// <summary>
/// One field in which a fight differs from the Run, with both values so a refusal can say what the
/// Log has and what Raider.IO has. A closed type.
/// </summary>
public abstract record LogDifference
{
    private LogDifference() { }

    /// <summary>Not a Mythic+ fight (difficulty 10 with a key level).</summary>
    public sealed record NotMythicPlus : LogDifference;

    /// <summary><paramref name="InLog"/> is null when the Log names no dungeon.</summary>
    public sealed record Dungeon(string? InLog, string OnRun) : LogDifference;

    /// <summary><paramref name="InLog"/> is null when the Log has no key level.</summary>
    public sealed record KeyLevel(int? InLog, int OnRun) : LogDifference;

    /// <summary><paramref name="InLog"/> is null when the Log has no clear time.</summary>
    public sealed record ClearTime(TimeSpan? InLog, TimeSpan OnRun) : LogDifference;
}

/// <summary>What looking for the Run's fight in a report came to.</summary>
public abstract record LogMatchResult
{
    private LogMatchResult() { }

    /// <summary>The fight that is this Run.</summary>
    public sealed record Matched(ReportFight Fight) : LogMatchResult;

    /// <summary>No fight is this Run. <paramref name="Differences"/> are what is wrong with the closest one, never empty.</summary>
    public sealed record Mismatched(IReadOnlyList<LogDifference> Differences) : LogMatchResult;
}

/// <summary>
/// The rule that decides which fight of a report is a Run: it is Mythic+, the same dungeon, the
/// same key level and its <c>keystoneTime</c> equals Raider.IO's clear time to the millisecond.
/// Absolute time is never compared: two uploaders of one key agree on the clear time and nothing else.
/// </summary>
public static class LogMatch
{
    /// <summary>
    /// The fight the link names when it matches. If it doesn't, or the link names none, the first
    /// fight of the report that does. A mismatch reports the differences of the named fight, or of
    /// the closest Mythic+ fight when none is named.
    /// </summary>
    public static LogMatchResult Find(LogRunKey run, IReadOnlyList<ReportFight> fights, int? named)
    {
        if (named is { } id && fights.FirstOrDefault(fight => fight.Id == id) is { } linked && Differences(run, linked).Count == 0)
        {
            return new LogMatchResult.Matched(linked);
        }

        foreach (var fight in fights)
        {
            if (Differences(run, fight).Count == 0)
            {
                return new LogMatchResult.Matched(fight);
            }
        }

        var reference = fights.FirstOrDefault(fight => fight.Id == named)
            ?? fights.Where(IsMythicPlus).OrderBy(fight => Differences(run, fight).Count).FirstOrDefault();
        var differences = reference is null ? [new LogDifference.NotMythicPlus()] : Differences(run, reference);
        return new LogMatchResult.Mismatched(differences);
    }

    public static IReadOnlyList<LogDifference> Differences(LogRunKey run, ReportFight fight)
    {
        if (!IsMythicPlus(fight))
        {
            return [new LogDifference.NotMythicPlus()];
        }

        var differences = new List<LogDifference>();
        if (fight.Zone is null || Normalise(fight.Zone) != Normalise(run.Dungeon))
        {
            differences.Add(new LogDifference.Dungeon(fight.Zone, run.Dungeon));
        }

        if (fight.KeystoneLevel != run.Level)
        {
            differences.Add(new LogDifference.KeyLevel(fight.KeystoneLevel, run.Level));
        }

        if (fight.KeystoneTime != (long)run.ClearTime.TotalMilliseconds)
        {
            differences.Add(new LogDifference.ClearTime(fight.KeystoneTime is { } time ? TimeSpan.FromMilliseconds(time) : null, run.ClearTime));
        }

        return differences;
    }

    private static bool IsMythicPlus(ReportFight fight) => fight.Difficulty == WarcraftLogsReportParser.MythicPlusDifficulty && fight.KeystoneLevel is > 0;

    // Raider.IO and Warcraft Logs spell a dungeon alike up to case, punctuation and a leading "The".
    private static string Normalise(string name)
    {
        var letters = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                letters.Append(char.ToLowerInvariant(c));
            }
        }

        var text = letters.ToString();
        return text.StartsWith("the", StringComparison.Ordinal) && text.Length > 3 ? text[3..] : text;
    }
}
