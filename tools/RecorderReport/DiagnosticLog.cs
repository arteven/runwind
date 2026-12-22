using System.Globalization;
using System.Text.RegularExpressions;

namespace Runwind.RecorderReport;

/// <summary>One line of the Recorder's diagnostic log (<c>recorder-yyyyMMdd.log</c>): when, how serious, and what it said.</summary>
public sealed record DiagnosticLine(DateTimeOffset At, string Level, string Message);

/// <summary>
/// The Recorder's diagnostic log, read back. A line is <c>2026-12-20 14:03:22.123 +01:00 [INF] message</c>; anything that
/// doesn't start that way (an exception's stack, a blank line) belongs to the line before it and is left out.
/// </summary>
public sealed partial class DiagnosticLog(IReadOnlyList<DiagnosticLine> lines)
{
    /// <summary>What the Recorder logs when it starts: the beginning of a session.</summary>
    public const string StartingMessage = "The Recorder is starting";

    public IReadOnlyList<DiagnosticLine> Lines { get; } = lines;

    public static DiagnosticLog Parse(IEnumerable<string> text)
    {
        var lines = new List<DiagnosticLine>();
        foreach (var raw in text)
        {
            var match = LinePattern().Match(raw);
            if (match.Success && DateTimeOffset.TryParseExact(match.Groups["at"].Value, "yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            {
                lines.Add(new DiagnosticLine(at, match.Groups["level"].Value, match.Groups["message"].Value));
            }
        }

        return new DiagnosticLog(lines);
    }

    /// <summary>The lines of one session: from <paramref name="since"/> when given, else from the last time the Recorder started.</summary>
    public DiagnosticLog Session(DateTimeOffset? since)
    {
        if (since is { } from)
        {
            return new DiagnosticLog([.. Lines.Where(line => line.At >= from)]);
        }

        var last = -1;
        for (var i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].Message == StartingMessage)
            {
                last = i;
            }
        }

        return new DiagnosticLog(last < 0 ? Lines : [.. Lines.Skip(last)]);
    }

    [GeneratedRegex(@"^(?<at>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} [+-]\d{2}:\d{2}) \[(?<level>[A-Z]{3})\] (?<message>.*)$")]
    private static partial Regex LinePattern();
}
