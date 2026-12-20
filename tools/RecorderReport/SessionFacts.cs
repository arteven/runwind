using System.Globalization;
using System.Text.RegularExpressions;
using Runwind.Core.Runs;

namespace Runwind.RecorderReport;

/// <summary>A Recording the Recorder opened in the session, from its own lines.</summary>
/// <param name="StoppedAt">When it stopped; null when the log ends first.</param>
/// <param name="Errors">The error lines that name this Recording.</param>
public sealed record SessionRecording(RunId Id, string Dungeon, int Level, DateTimeOffset StartedAt, DateTimeOffset? StoppedAt, IReadOnlyList<string> Errors);

/// <summary>A start line of a key the Recorder saw.</summary>
public sealed record SeenKeyStart(DateTimeOffset At, string Dungeon, int Level, string InstanceId);

/// <summary>
/// What the Recorder's lines say about a session, found by the wording the Recorder logs them in
/// (<c>docs/dev/recorder-smoke.md</c> lists them). A line it doesn't know is ignored.
/// </summary>
public sealed partial record SessionFacts(
    IReadOnlyList<SessionRecording> Recordings,
    IReadOnlyList<SeenKeyStart> KeyStarts,
    IReadOnlyList<DateTimeOffset> CaptureLaunches,
    IReadOnlyList<DateTimeOffset> FrameRates,
    IReadOnlyList<DateTimeOffset> PickerRetries)
{
    public static SessionFacts Read(DiagnosticLog session)
    {
        var recordings = new List<SessionRecording>();
        var keyStarts = new List<SeenKeyStart>();
        var launches = new List<DateTimeOffset>();
        var frames = new List<DateTimeOffset>();
        var pickers = new List<DateTimeOffset>();
        foreach (var line in session.Lines)
        {
            if (RecordingOpened().Match(line.Message) is { Success: true } opened && RunId.TryParse(opened.Groups["id"].Value, out var id))
            {
                recordings.Add(new SessionRecording(id, opened.Groups["dungeon"].Value, int.Parse(opened.Groups["level"].Value, CultureInfo.InvariantCulture), line.At, null, []));
            }
            else if (KeyStart().Match(line.Message) is { Success: true } start)
            {
                keyStarts.Add(new SeenKeyStart(line.At, start.Groups["dungeon"].Value, int.Parse(start.Groups["level"].Value, CultureInfo.InvariantCulture), start.Groups["instance"].Value));
            }
            else if (line.Message.StartsWith(CaptureLaunch, StringComparison.Ordinal))
            {
                launches.Add(line.At);
            }
            else if (line.Message.StartsWith(CaptureFrameRate, StringComparison.Ordinal))
            {
                frames.Add(line.At);
            }
            else if (line.Message.Contains(RetryWithoutToken, StringComparison.Ordinal))
            {
                pickers.Add(line.At);
            }
            else if (RecordingStopped().Match(line.Message) is { Success: true } stopped)
            {
                Update(recordings, stopped.Groups["id"].Value, recording => recording with { StoppedAt = line.At });
            }
            else if (line.Level == "ERR" && ErrorNamingRecording().Match(line.Message) is { Success: true } error)
            {
                Update(recordings, error.Groups["id"].Value, recording => recording with { Errors = [.. recording.Errors, line.Message] });
            }
        }

        return new SessionFacts(recordings, keyStarts, launches, frames, pickers);
    }

    /// <summary>The Recorder starts the capture engine. Logged as <c>Starting gpu-screen-recorder …</c>.</summary>
    public const string CaptureLaunch = "Starting gpu-screen-recorder";

    /// <summary>One frame-rate line of the engine's output, logged at Debug as <c>Capture frame rate: 60</c>.</summary>
    public const string CaptureFrameRate = "Capture frame rate:";

    /// <summary>What gpu-screen-recorder says when the KDE picker is coming back (the 10 s start limit doesn't hold while it is).</summary>
    public const string RetryWithoutToken = "retrying without restore_token";

    private static void Update(List<SessionRecording> recordings, string id, Func<SessionRecording, SessionRecording> change)
    {
        var index = recordings.FindLastIndex(recording => recording.Id.Value == id);
        if (index >= 0)
        {
            recordings[index] = change(recordings[index]);
        }
    }

    [GeneratedRegex(@"^Recording (?<dungeon>.+?) \+(?<level>\d+) as Run (?<id>[0-9A-Z]{26}), from ")]
    private static partial Regex RecordingOpened();

    [GeneratedRegex(@"^Saw a key start: (?<dungeon>.+?) \+(?<level>\d+) \(instance (?<instance>\d+)\) at ")]
    private static partial Regex KeyStart();

    [GeneratedRegex(@"^Recording (?<id>[0-9A-Z]{26}) stopped as ")]
    private static partial Regex RecordingStopped();

    [GeneratedRegex(@"(?:Recording|Log slice of Recording) (?<id>[0-9A-Z]{26})")]
    private static partial Regex ErrorNamingRecording();
}
