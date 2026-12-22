using System.IO.Compression;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// The committed sample Runs in <c>tests/fixtures/runs/</c>, in the real Library folder format and
/// pseudonymised by <c>mise run fixtures</c>. Test projects get the folder copied next to their
/// binaries (<c>tests/Directory.Build.props</c>).
/// </summary>
public static class FixtureRuns
{
    /// <summary>A timed +1 Run with one YouTube Footage and one character that logged it.</summary>
    public static readonly FixtureRun A = new(RunId.Parse("01J0KEYAAAAAAAAAAAAAAAAAAA"), new RunOrigin.RaiderIo("season-mn-1", 39954426));

    /// <summary>A depleted Run with no Footage and no Log uploader named.</summary>
    public static readonly FixtureRun B = new(RunId.Parse("01J0KEYBBBBBBBBBBBBBBBBBBB"), new RunOrigin.RaiderIo("season-tww-2", 1));

    public static IReadOnlyList<FixtureRun> All { get; } = [A, B];

    /// <summary>A recorded Murder Row +18 that was abandoned, its slice of the combat log in full.</summary>
    public static readonly RecordedFixtureRun MurderRow = new(RunId.Parse("01J0KEYHHHHHHHHHHHHHHHHHHH"));

    /// <summary>A recorded Voidscar Arena +16 that was timed, its slice cut to the start, the first trash Pulls, the bosses and the end.</summary>
    public static readonly RecordedFixtureRun Voidscar = new(RunId.Parse("01J0KEYJJJJJJJJJJJJJJJJJJJ"));

    /// <summary>The recorded sample Runs: Runs of the Recorder, whose Log is a slice of a combat log.</summary>
    public static IReadOnlyList<RecordedFixtureRun> Recorded { get; } = [MurderRow, Voidscar];

    /// <summary>The folder that holds the fixtures: <c>fixtures/</c> next to the test binaries.</summary>
    public static string Root { get; } = FindRoot();

    // Test projects have the folder next to their binaries. A design-data state rendered by `runwind --snapshot` has none there: it
    // reads the repository's own, found above the binaries.
    private static string FindRoot()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "fixtures");
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); !Directory.Exists(beside) && folder is not null; folder = folder.Parent)
        {
            var repository = Path.Combine(folder.FullName, "tests", "fixtures");
            if (Directory.Exists(repository))
            {
                return repository;
            }
        }

        return beside;
    }

    /// <summary>The committed 2 s clip (<c>footage/clip-30fps-2s.mp4</c>), which a test copies into a recordings folder as a sample Run's Recording.</summary>
    public static string Clip => Path.Combine(Root, "footage", "clip-30fps-2s.mp4");

    /// <summary>The fixture Library: one folder per Run.</summary>
    public static string RunsFolder => Path.Combine(Root, "runs");

    /// <summary>Hashes of the real names the fixtures were made from (<see cref="RunPseudonymiser.Hash"/>).</summary>
    public static string DenyListFile => Path.Combine(Root, "deny-list.sha256");

    /// <summary>The Raider.IO response of a fixture, decompressed.</summary>
    public static byte[] ReadSnapshot(FixtureRun run)
    {
        using var input = new GZipStream(File.OpenRead(Path.Combine(RunsFolder, run.Id.Value, "rio.json.gz")), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>The <c>log/</c> folder of a fixture, which holds the gzipped Warcraft Logs responses of its Log. Missing until <c>mise run fixtures</c> has downloaded them.</summary>
    public static string LogFolder(FixtureRun run) => Path.Combine(RunsFolder, run.Id.Value, "log");

    /// <summary>Whether the fixtures hold the Logs of Runs A and B.</summary>
    public static bool HasLogs => All.All(run => Directory.Exists(LogFolder(run)));

    /// <summary>The file of a fixture's Log, decompressed: <c>report</c>, <c>fight</c>, <c>abilities</c> or <c>events-&lt;stream&gt;-&lt;page&gt;</c>.</summary>
    public static byte[] ReadLogFile(FixtureRun run, string name)
    {
        var path = Directory.EnumerateFiles(LogFolder(run), name + ".json.gz", SearchOption.AllDirectories).Single();
        using var input = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>The slice of the combat log that is the Log of a recorded sample Run, decompressed: <c>log/local/slice.txt.gz</c>.</summary>
    public static byte[] ReadSlice(RecordedFixtureRun run)
    {
        using var input = new GZipStream(File.OpenRead(Path.Combine(RunsFolder, run.Id.Value, "log", "local", "slice.txt.gz")), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>Copies the fixture Library to <paramref name="destination"/>, so a test can write to it freely.</summary>
    public static void CopyTo(string destination)
    {
        foreach (var file in Directory.EnumerateFiles(RunsFolder, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(RunsFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}

public sealed record FixtureRun(RunId Id, RunOrigin.RaiderIo Origin);

/// <summary>A recorded sample Run: its origin is its own id.</summary>
public sealed record RecordedFixtureRun(RunId Id)
{
    public RunOrigin.Recorded Origin => new(Id);

    /// <summary>The name of the recording's file, in the recordings folder, which the sample Run names but the fixtures don't hold.</summary>
    public string FootageFile => Id.Value + ".mp4";
}
