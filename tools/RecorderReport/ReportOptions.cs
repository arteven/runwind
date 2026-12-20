using System.Globalization;

namespace Runwind.RecorderReport;

/// <summary>What <c>mise run recorder-report</c> was asked, with each folder's default already resolved.</summary>
/// <param name="Log">A <c>recorder-*.log</c> file, or the folder that holds them.</param>
/// <param name="Library">The Library folder: one folder per Run.</param>
/// <param name="Recordings">The recordings folder the Footage files are in.</param>
/// <param name="Out">Where the frames go. Never inside a git working tree.</param>
/// <param name="Since">The start of the session; null for the last time the Recorder started.</param>
/// <param name="CountdownZero">The video time at which the countdown was read to reach zero, in the first Run.</param>
public sealed record ReportOptions(
    string Log,
    string Library,
    string Recordings,
    string Out,
    DateTimeOffset? Since,
    TimeSpan? CountdownZero,
    IReadOnlyList<HiddenWindow> Hidden,
    IReadOnlyList<Checks.Expected> Expected,
    string Ffmpeg)
{
    public static readonly IReadOnlyList<Checks.Expected> DefaultExpected = [Checks.Expected.Completed, Checks.Expected.Abandoned];

    public const string Usage = """
        mise run recorder-report [-- options]
          --log <file|folder>        The Recorder's diagnostic log (default: the newest recorder-*.log session in Runwind's log folder)
          --library <folder>         The Library folder (default: Runwind's)
          --recordings <folder>      The recordings folder (default: the one in Settings → Recording)
          --out <folder>             Where the frames around Key start are saved (default: a folder under Runwind's state folder; never inside a git repository)
          --since "yyyy-MM-dd HH:mm" Start of the session (default: the last time the Recorder started)
          --countdown-zero <s>       The video time, in seconds, at which you read the countdown reach zero in the first Run's saved frames
          --hidden <HH:mm:ss-HH:mm:ss>  A stretch in which WoW was hidden (repeatable)
          --expect <list>            How the session's keys ended, in order: completed, abandoned (default: completed,abandoned)
          --ffmpeg <path>            ffmpeg (default: the one on PATH)
        """;

    /// <summary>Reads the arguments; an unknown or incomplete one is <paramref name="error"/>.</summary>
    public static ReportOptions? Parse(IReadOnlyList<string> args, string defaultLog, string defaultLibrary, string defaultRecordings, string defaultOut, out string? error)
    {
        error = null;
        string log = defaultLog, library = defaultLibrary, recordings = defaultRecordings, output = defaultOut, ffmpeg = "ffmpeg";
        DateTimeOffset? since = null;
        TimeSpan? countdownZero = null;
        var hidden = new List<HiddenWindow>();
        IReadOnlyList<Checks.Expected> expected = DefaultExpected;
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            if (i + 1 >= args.Count)
            {
                error = $"{name} needs a value.";
                return null;
            }

            var value = args[++i];
            switch (name)
            {
                case "--log": log = value; break;
                case "--library": library = value; break;
                case "--recordings": recordings = value; break;
                case "--out": output = value; break;
                case "--ffmpeg": ffmpeg = value; break;
                case "--since":
                    if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var from))
                    {
                        error = $"--since: '{value}' is not a date and time.";
                        return null;
                    }

                    since = from;
                    break;
                case "--countdown-zero":
                    if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds < 0)
                    {
                        error = $"--countdown-zero: '{value}' is not a number of seconds.";
                        return null;
                    }

                    countdownZero = TimeSpan.FromSeconds(seconds);
                    break;
                case "--hidden":
                    var parts = value.Split('-');
                    if (parts.Length != 2 || !TimeSpan.TryParse(parts[0], CultureInfo.InvariantCulture, out var start) || !TimeSpan.TryParse(parts[1], CultureInfo.InvariantCulture, out var end) || end <= start)
                    {
                        error = $"--hidden: '{value}' is not HH:mm:ss-HH:mm:ss.";
                        return null;
                    }

                    hidden.Add(new HiddenWindow(start, end));
                    break;
                case "--expect":
                    var list = new List<Checks.Expected>();
                    foreach (var word in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!Enum.TryParse<Checks.Expected>(word, ignoreCase: true, out var one))
                        {
                            error = $"--expect: '{word}' is neither completed nor abandoned.";
                            return null;
                        }

                        list.Add(one);
                    }

                    expected = list;
                    break;
                default:
                    error = $"Unknown option {name}.";
                    return null;
            }
        }

        return new ReportOptions(log, library, recordings, output, since, countdownZero, hidden, expected, ffmpeg);
    }
}
