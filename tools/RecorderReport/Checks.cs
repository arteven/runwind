using System.Globalization;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.RecorderReport;

public enum CheckStatus
{
    Pass,
    Fail,

    /// <summary>The session gave nothing to judge it by: not a failure, but not proof either.</summary>
    Skip,
}

public sealed record CheckResult(string Name, CheckStatus Status, string Detail);

/// <summary>A stretch of the session in which WoW was hidden, as the owner noted it (<c>--hidden 20:31:10-20:31:50</c>).</summary>
public sealed record HiddenWindow(TimeSpan From, TimeSpan To);

/// <summary>What a Run of the session is, once read from the Library.</summary>
public sealed record SessionRun(SessionRecording Recording, RunRecord? Run);

/// <summary>
/// The report's checks, each a pure function of what the diagnostic log and the Library say. They are the
/// "Repeated each patch" list of <c>docs/dev/recorder-smoke.md</c>.
/// </summary>
public static class Checks
{
    /// <summary>The countdown against Key start has to agree to this much (spec: "Accuracy target").</summary>
    public static readonly TimeSpan CountdownTolerance = TimeSpan.FromMilliseconds(500);

    /// <summary>No frame-rate line for this long is a stall, and capture that hasn't printed one by then didn't start.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);

    /// <summary>The Outcomes a session expects, one per Recording in the order they were made.</summary>
    public enum Expected
    {
        /// <summary>A key played to its end: Timed or Over time.</summary>
        Completed,
        Abandoned,
    }

    public static IReadOnlyList<CheckResult> All(SessionFacts facts, IReadOnlyList<SessionRun> runs, DateTimeOffset sessionEnd, TimeSpan? countdownZero, IReadOnlyList<HiddenWindow> hidden, IReadOnlyList<Expected> expected) =>
    [
        Countdown(runs, countdownZero),
        FrameRatesWhileHidden(facts, sessionEnd, hidden),
        StartLimitOfCapture(facts),
        Outcomes(runs, expected),
        ReEntry(facts),
    ];

    /// <summary>Where the Sync says the countdown reaches zero in the video: Key start.</summary>
    public static FootageTime? PredictedKeyStart(SessionRun run) =>
        run.Run?.Footage.FirstOrDefault(footage => footage.Sync is { Origin: SyncOrigin.Recorded })?.Sync is { } sync ? sync.ToFootage(LogTime.KeyStart) : null;

    /// <summary>Countdown against Key start: the video time at which you read the countdown reach zero, against the Sync's.</summary>
    public static CheckResult Countdown(IReadOnlyList<SessionRun> runs, TimeSpan? countdownZero)
    {
        const string Name = "Countdown against Key start";
        var first = runs.FirstOrDefault(run => PredictedKeyStart(run) is not null);
        if (first is null)
        {
            return new CheckResult(Name, CheckStatus.Fail, "No Run of the session has a Sync read from the recording's clock.");
        }

        var predicted = TimeSpan.FromMilliseconds(PredictedKeyStart(first)!.Value.Milliseconds);
        if (countdownZero is not { } read)
        {
            return new CheckResult(Name, CheckStatus.Skip, $"Run {first.Recording.Id.Value}: the Sync puts Key start at {Seconds(predicted)} in the video. Read the countdown reach zero in the saved frames and run again with --countdown-zero <seconds>.");
        }

        var apart = (read - predicted).Duration();
        return new CheckResult(
            Name,
            apart <= CountdownTolerance ? CheckStatus.Pass : CheckStatus.Fail,
            $"Run {first.Recording.Id.Value}: Key start at {Seconds(predicted)} by the Sync, {Seconds(read)} by the countdown: {Seconds(apart)} apart (limit {Seconds(CountdownTolerance)}).");
    }

    /// <summary>Frame-rate lines while WoW is hidden: none of the Recording, or of a noted hidden window, goes 10 s without one.</summary>
    public static CheckResult FrameRatesWhileHidden(SessionFacts facts, DateTimeOffset sessionEnd, IReadOnlyList<HiddenWindow> hidden)
    {
        const string Name = "Frame-rate lines while WoW is hidden";
        if (facts.Recordings.Count == 0)
        {
            return new CheckResult(Name, CheckStatus.Fail, "The session has no Recording to look at.");
        }

        if (facts.FrameRates.Count == 0)
        {
            return new CheckResult(Name, CheckStatus.Fail, "The log has no frame-rate lines. Frame-rate lines are logged at Debug: start Runwind with RUNWIND_LOG_LEVEL=Debug.");
        }

        var stretches = facts.Recordings
            .Select(recording => (Label: $"Recording {recording.Id.Value}", From: recording.StartedAt, To: recording.StoppedAt ?? sessionEnd))
            .ToList();
        var day = facts.Recordings[0].StartedAt;
        stretches.AddRange(hidden.Select(window => (
            Label: $"hidden {window.From:hh\\:mm\\:ss}-{window.To:hh\\:mm\\:ss}",
            From: At(day, window.From),
            To: At(day, window.To))));

        var failures = new List<string>();
        var longest = TimeSpan.Zero;
        foreach (var (label, from, to) in stretches)
        {
            var gap = LongestGap(facts.FrameRates, from, to);
            longest = TimeSpan.FromTicks(Math.Max(longest.Ticks, gap.Ticks));
            if (gap >= StartLimit)
            {
                failures.Add($"{label}: {Seconds(gap)} without a frame-rate line");
            }
        }

        var noted = hidden.Count == 0 ? " No --hidden window was given, so only the whole Recordings were looked at." : string.Empty;
        return failures.Count > 0
            ? new CheckResult(Name, CheckStatus.Fail, string.Join("; ", failures) + ".")
            : new CheckResult(Name, CheckStatus.Pass, $"The longest stretch without a frame-rate line is {Seconds(longest)} (limit {Seconds(StartLimit)}).{noted}");
    }

    /// <summary>The 10 s start limit: each launch of the engine prints its first frame-rate line within 10 s, unless the KDE picker was expected.</summary>
    public static CheckResult StartLimitOfCapture(SessionFacts facts)
    {
        const string Name = "10 s start limit";
        if (facts.CaptureLaunches.Count == 0)
        {
            return new CheckResult(Name, CheckStatus.Skip, "The engine wasn't started in this session. Restart WoW while Runwind runs.");
        }

        var details = new List<string>();
        var failed = false;
        foreach (var launch in facts.CaptureLaunches)
        {
            var first = facts.FrameRates.Where(at => at >= launch).Select(at => (DateTimeOffset?)at).FirstOrDefault();
            var picker = facts.PickerRetries.Any(at => at >= launch && (first is null || at <= first));
            if (picker)
            {
                details.Add($"launch at {launch:HH:mm:ss}: the KDE picker was expected, so the limit doesn't hold");
            }
            else if (first is null)
            {
                failed = true;
                details.Add($"launch at {launch:HH:mm:ss}: no frame-rate line followed");
            }
            else
            {
                var took = first.Value - launch;
                failed |= took > StartLimit;
                details.Add($"launch at {launch:HH:mm:ss}: first frame-rate line after {Seconds(took)}");
            }
        }

        return new CheckResult(Name, failed ? CheckStatus.Fail : CheckStatus.Pass, string.Join("; ", details) + $" (limit {Seconds(StartLimit)}).");
    }

    /// <summary>Start and stop Outcomes: each Recording became a Run, none ended Unknown, and they ended as the session was played.</summary>
    public static CheckResult Outcomes(IReadOnlyList<SessionRun> runs, IReadOnlyList<Expected> expected)
    {
        const string Name = "Start/stop Outcomes";
        if (runs.Count != expected.Count)
        {
            return new CheckResult(Name, CheckStatus.Fail, $"Expected {expected.Count} Recording(s) ({string.Join(", ", expected)}), the session has {runs.Count}.");
        }

        var problems = new List<string>();
        var seen = new List<string>();
        for (var i = 0; i < runs.Count; i++)
        {
            var (recording, run) = runs[i];
            var key = $"{recording.Dungeon} +{recording.Level}";
            if (run is null)
            {
                problems.Add($"{key} ({recording.Id.Value}) has no Run in the Library");
                continue;
            }

            var outcome = run.Summary.Outcome;
            seen.Add($"{key}: {Describe(outcome)}");
            var matches = expected[i] switch
            {
                Expected.Completed => outcome is Outcome.Timed or Outcome.OverTime,
                Expected.Abandoned => outcome is Outcome.Abandoned,
                _ => false,
            };
            if (!matches)
            {
                problems.Add($"{key} ended {Describe(outcome)}, expected {expected[i]}");
            }

            problems.AddRange(recording.Errors.Select(error => $"{key}: {error}"));
        }

        return problems.Count > 0
            ? new CheckResult(Name, CheckStatus.Fail, string.Join("; ", problems) + ".")
            : new CheckResult(Name, CheckStatus.Pass, string.Join("; ", seen) + ".");
    }

    /// <summary>Re-entry: a start line seen again for the same key while it was recording opened no second Recording.</summary>
    public static CheckResult ReEntry(SessionFacts facts)
    {
        const string Name = "Re-entry";
        var repeated = facts.KeyStarts
            .GroupBy(start => (start.Dungeon, start.Level, start.InstanceId))
            .Where(group => group.Count() > 1)
            .ToList();
        if (repeated.Count == 0)
        {
            return new CheckResult(Name, CheckStatus.Skip, "No start line was seen twice: walk out of the key and back in during the first one.");
        }

        var details = new List<string>();
        var failed = false;
        foreach (var group in repeated)
        {
            var (dungeon, level, _) = group.Key;
            var opened = facts.Recordings.Count(recording => recording.Dungeon == dungeon && recording.Level == level);
            failed |= opened != 1;
            details.Add($"{dungeon} +{level}: {group.Count()} start lines, {opened} Recording(s)");
        }

        return new CheckResult(Name, failed ? CheckStatus.Fail : CheckStatus.Pass, string.Join("; ", details) + ".");
    }

    /// <summary>The longest time between two frame-rate lines in [from, to], the ends of the stretch counting as lines.</summary>
    public static TimeSpan LongestGap(IReadOnlyList<DateTimeOffset> frames, DateTimeOffset from, DateTimeOffset to)
    {
        var longest = TimeSpan.Zero;
        var previous = from;
        foreach (var at in frames.Where(at => at >= from && at <= to).Order())
        {
            longest = TimeSpan.FromTicks(Math.Max(longest.Ticks, (at - previous).Ticks));
            previous = at;
        }

        return TimeSpan.FromTicks(Math.Max(longest.Ticks, (to - previous).Ticks));
    }

    private static DateTimeOffset At(DateTimeOffset day, TimeSpan timeOfDay) => new DateTimeOffset(day.Year, day.Month, day.Day, 0, 0, 0, day.Offset) + timeOfDay;

    private static string Describe(Outcome outcome) => outcome switch
    {
        Outcome.Timed => "Timed",
        Outcome.OverTime => "Over time",
        Outcome.Abandoned => "Abandoned",
        Outcome.Unknown unknown => $"Unknown ({unknown.Reason})",
        _ => outcome.ToString() ?? "?",
    };

    internal static string Seconds(TimeSpan span) => span.TotalSeconds.ToString("0.0##", CultureInfo.InvariantCulture) + " s";
}
