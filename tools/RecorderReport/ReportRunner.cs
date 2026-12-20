using System.Globalization;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.RecorderReport;

/// <summary>
/// Reads the Recorder's diagnostic log and the Library, prints pass or fail per check, and saves the frames around
/// Key start. It only reads the log, the Library and the Recordings; the one thing it writes is the PNGs, and not into a git repository.
/// </summary>
public sealed class ReportRunner(ReportOptions options, TextWriter output)
{
    private const string LogPattern = "recorder-*.log";

    /// <summary>0 when no check failed, 1 when one did, 2 when the report couldn't be made.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        if (IsInsideGitRepository(options.Out))
        {
            output.WriteLine($"--out {options.Out} is inside a git repository. The report never writes into one: choose a folder outside it.");
            return 2;
        }

        var files = LogFiles(options.Log);
        if (files.Count == 0)
        {
            output.WriteLine($"No {LogPattern} found at {options.Log}. Run Runwind with Auto-record on, or give --log.");
            return 2;
        }

        var lines = new List<string>();
        foreach (var file in files)
        {
            lines.AddRange(await File.ReadAllLinesAsync(file, cancellationToken));
        }

        var session = DiagnosticLog.Parse(lines).Session(options.Since);
        var facts = SessionFacts.Read(session);
        var runs = new List<SessionRun>();
        foreach (var recording in facts.Recordings)
        {
            runs.Add(new SessionRun(recording, await ReadRunAsync(recording.Id, cancellationToken)));
        }

        output.WriteLine($"Log        {string.Join(", ", files)}");
        output.WriteLine($"Session    {(session.Lines.Count > 0 ? session.Lines[0].At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "(empty)")}, {session.Lines.Count} lines, {facts.Recordings.Count} Recording(s)");
        output.WriteLine($"Library    {options.Library}");
        output.WriteLine();

        var sessionEnd = session.Lines.Count > 0 ? session.Lines[^1].At : DateTimeOffset.MinValue;
        var results = Checks.All(facts, runs, sessionEnd, options.CountdownZero, options.Hidden, options.Expected);
        foreach (var result in results)
        {
            output.WriteLine($"{Label(result.Status)}  {result.Name}");
            output.WriteLine($"      {result.Detail}");
        }

        await SaveFramesAsync(runs, cancellationToken);

        var failed = results.Count(result => result.Status == CheckStatus.Fail);
        output.WriteLine();
        output.WriteLine($"{results.Count(result => result.Status == CheckStatus.Pass)} passed, {failed} failed, {results.Count(result => result.Status == CheckStatus.Skip)} skipped.");
        return failed > 0 ? 1 : 0;
    }

    private async Task SaveFramesAsync(IReadOnlyList<SessionRun> runs, CancellationToken cancellationToken)
    {
        output.WriteLine();
        var saver = new FrameSaver(options.Ffmpeg);
        var any = false;
        foreach (var run in runs)
        {
            if (Checks.PredictedKeyStart(run) is not { } keyStart
                || run.Run!.Footage.FirstOrDefault(footage => footage.Locator is FootageLocator.Local)?.Locator is not FootageLocator.Local local)
            {
                continue;
            }

            var video = Path.Combine(options.Recordings, local.FileName);
            if (!File.Exists(video))
            {
                output.WriteLine($"Frames     {run.Recording.Id.Value}: {video} is not there.");
                continue;
            }

            try
            {
                var folder = Path.Combine(options.Out, run.Recording.Id.Value);
                var saved = await saver.SaveAsync(video, run.Recording.Id.Value, keyStart.Milliseconds / 1000.0, folder, cancellationToken);
                output.WriteLine($"Frames     {run.Recording.Id.Value}: {saved.Count} saved around Key start ({keyStart.Milliseconds / 1000.0:0.###} s) in {folder}");
                any = true;
            }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                output.WriteLine($"Frames     none saved: {options.Ffmpeg} can't be run ({exception.Message}). Install ffmpeg or give --ffmpeg.");
                return;
            }
        }

        if (!any)
        {
            output.WriteLine("Frames     none saved: no Run of the session has a Recording with a Sync from its clock.");
        }
    }

    private async Task<RunRecord?> ReadRunAsync(RunId id, CancellationToken cancellationToken)
    {
        var path = Path.Combine(options.Library, id.Value, "run.json");
        if (!File.Exists(path))
        {
            return null;
        }

        var read = RunFileCodec.Current.Decode(await File.ReadAllBytesAsync(path, cancellationToken));
        return (read as RunFileRead.Read)?.Run;
    }

    private static List<string> LogFiles(string path) =>
        File.Exists(path)
            ? [path]
            : Directory.Exists(path)
                ? [.. Directory.EnumerateFiles(path, LogPattern).Order(StringComparer.Ordinal)]
                : [];

    private static string Label(CheckStatus status) => status switch
    {
        CheckStatus.Pass => "PASS",
        CheckStatus.Fail => "FAIL",
        _ => "SKIP",
    };

    /// <summary>True when <paramref name="path"/> is in a folder that has a <c>.git</c> in it or above it.</summary>
    public static bool IsInsideGitRepository(string path)
    {
        for (var folder = new DirectoryInfo(Path.GetFullPath(path)); folder is not null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, ".git")) || File.Exists(Path.Combine(folder.FullName, ".git")))
            {
                return true;
            }
        }

        return false;
    }
}
