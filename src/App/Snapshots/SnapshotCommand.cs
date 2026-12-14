using Avalonia.Threading;

namespace Runwind.App.Snapshots;

/// <summary>
/// <c>runwind --snapshot &lt;state&gt; [--out &lt;file&gt;]</c> renders one design-data state to a PNG, and
/// <c>runwind --snapshot-all --out &lt;folder&gt;</c> renders every state into a folder (that is how goldens are
/// regenerated). Headless: it opens no window and touches no network, settings or credentials.
/// </summary>
public static class SnapshotCommand
{
    public const string SnapshotFlag = "--snapshot";
    public const string SnapshotAllFlag = "--snapshot-all";
    public const string OutFlag = "--out";
    public const string DefaultFolder = "artifacts/snapshots";

    public static bool Handles(IReadOnlyList<string> args) => args.Count > 0 && args[0] is SnapshotFlag or SnapshotAllFlag;

    /// <summary>Runs the command and returns the process exit code: 0 done, 2 bad arguments.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var all = args[0] == SnapshotAllFlag;
        var rest = args.Skip(1).ToList();
        var outPath = TakeOption(rest, OutFlag);

        List<SnapshotState> states;
        if (all)
        {
            if (rest.Count > 0 || outPath is null)
            {
                return Usage(error, $"{SnapshotAllFlag} takes only {OutFlag} <folder>.");
            }

            states = [.. SnapshotState.All];
        }
        else
        {
            if (rest.Count != 1)
            {
                return Usage(error, $"{SnapshotFlag} takes one state name.");
            }

            var state = SnapshotState.Find(rest[0]);
            if (state is null)
            {
                return Usage(error, $"Unknown state '{rest[0]}'.");
            }

            states = [state];
        }

        // Avalonia sets up once per process and its UI thread is this one.
        SnapshotRenderer.BuildAvaloniaApp().SetupWithoutStarting();
        foreach (var (state, path) in states.Select(state => (state, PathFor(state, outPath, all))))
        {
            Render(state, path);
            output.WriteLine(path);
        }

        return 0;
    }

    /// <summary>One line per state, for the message an unknown name gets.</summary>
    public static string KnownStates() =>
        string.Join(Environment.NewLine, SnapshotState.All.Select(state => $"  {state.Name,-26} {state.Description}"));

    private static string PathFor(SnapshotState state, string? outPath, bool all) =>
        all ? Path.Combine(outPath!, state.Name + ".png") : outPath ?? Path.Combine(DefaultFolder, state.Name + ".png");

    private static int Usage(TextWriter error, string problem)
    {
        error.WriteLine(problem);
        error.WriteLine($"Usage: runwind {SnapshotFlag} <state> [{OutFlag} <file>]   |   runwind {SnapshotAllFlag} {OutFlag} <folder>");
        error.WriteLine("Known states:");
        error.WriteLine(KnownStates());
        return 2;
    }

    private static string? TakeOption(List<string> args, string name)
    {
        var index = args.IndexOf(name);
        if (index < 0 || index == args.Count - 1)
        {
            return null;
        }

        var value = args[index + 1];
        args.RemoveRange(index, 2);
        return value;
    }

    private static void Render(SnapshotState state, string path)
    {
        // Nothing runs the UI thread, so the loop below is what lets the render's awaits continue.
        // Everything here is in memory, so it finishes at once.
        using var done = new CancellationTokenSource();
        var render = SnapshotRenderer.RenderAsync(state);
        _ = render.ContinueWith(_ => done.Cancel(), TaskScheduler.Default);
        Dispatcher.UIThread.MainLoop(done.Token);

        var frame = render.GetAwaiter().GetResult();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        SnapshotRenderer.SavePng(frame, file);
    }
}
