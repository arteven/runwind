using System.Globalization;
using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Sources.Library;
using Runwind.Testing;

namespace Runwind.Fixtures;

/// <summary>
/// The recorded sample Runs: a key cut out of the owner's own combat log, pseudonymised and written into the fixture Library
/// the way the Recorder keeps a Run (<c>run.json</c> and <c>log/local/slice.txt.gz</c>). The keys are named, the Run ids
/// are fixed, and nothing is downloaded: <c>mise run fixtures -- --log &lt;file&gt; --key "Murder Row +18" --key "Voidscar Arena +16"</c>.
/// </summary>
internal static class LocalFixtures
{
    // How much of a cut key stays: the first minutes (the first trash Pulls), each boss encounter with its lead-in and aftermath, each player death with what led to it,
    // and the last seconds up to the end line.
    private static readonly TimeSpan CutHead = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan CutBossLead = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan CutBossTail = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CutDeathLead = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CutDeathTail = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CutTail = TimeSpan.FromSeconds(20);

    public static async Task<int> RunAsync(string[] args)
    {
        string? log = null;
        string output = Path.Combine("tests", "fixtures");
        var keys = new List<string>();
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--log" when index + 1 < args.Length:
                    log = args[++index];
                    break;
                case "--key" when index + 1 < args.Length:
                    keys.Add(args[++index]);
                    break;
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                default:
                    Console.Error.WriteLine($"Unknown argument '{args[index]}'. Usage: --log <file> --key \"<dungeon> +<level>\" [--key …] [--out <folder>]");
                    return 1;
            }
        }

        if (log is null || !File.Exists(log))
        {
            Console.Error.WriteLine("--log must name a combat log file (WoWCombatLog-….txt).");
            return 1;
        }

        var wanted = keys.Count > 0 ? keys : [.. RecordedFixtures.All.Select(fixture => fixture.Key)];
        var unknown = wanted.Where(key => RecordedFixtures.All.All(fixture => fixture.Key != key)).ToList();
        if (unknown.Count > 0)
        {
            Console.Error.WriteLine($"No recorded fixture is named {string.Join(", ", unknown.Select(key => $"'{key}'"))}. Known: {string.Join(", ", RecordedFixtures.All.Select(fixture => $"'{fixture.Key}'"))}.");
            return 1;
        }

        var runsFolder = Path.Combine(output, "runs");
        // These tools only add Runs, never remove one, so the recordings folder is never read.
        var store = new FolderLibraryStore(runsFolder, () => Path.Combine(output, "recordings"), RunFileCodec.Current, NullLogger<FolderLibraryStore>.Instance);
        var library = new RunLibrary(store, NullLogger<RunLibrary>.Instance);
        var readers = new RunFactsReaderRegistry([new RecordedRunFactsReader()]);
        var workflow = new AddRecordedRunWorkflow(readers, library, NullLogger<AddRecordedRunWorkflow>.Instance);

        var denyListPath = Path.Combine(output, "deny-list.sha256");
        var denied = new SortedSet<string>(File.Exists(denyListPath) ? File.ReadAllLines(denyListPath).Where(line => line.Length > 0) : [], StringComparer.Ordinal);

        var written = new List<(RecordedFixture Fixture, byte[] Slice)>();
        foreach (var key in wanted)
        {
            var fixture = RecordedFixtures.All.Single(candidate => candidate.Key == key);
            Console.WriteLine($"Reading {key} from {log}…");
            var slice = await SliceOfAsync(log, fixture);
            if (slice is null)
            {
                Console.Error.WriteLine($"{log} holds no {key}.");
                return 1;
            }

            var pseudonymised = LogPseudonymiser.Apply(slice);
            denied.UnionWith(pseudonymised.DeniedHashes);
            var body = Encoding.UTF8.GetBytes(pseudonymised.Text);

            var folder = Path.Combine(runsFolder, fixture.Id.Value);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            var outcome = await workflow.AddAsync(new RecordedRun(fixture.Id, body, fixture.Id.Value + ".mp4", new VideoState.Recorded()), CancellationToken.None);
            if (outcome is not AddRecordedRunOutcome.Created created)
            {
                Console.Error.WriteLine($"{key} was not kept: {outcome.GetType().Name}.");
                return 1;
            }

            written.Add((fixture, body));
            Console.WriteLine($"Wrote {folder}: {created.Run.Summary.Dungeon} +{created.Run.Summary.Level}, {created.Run.Summary.Outcome}, {body.Length / 1024} KiB of log");
        }

        Directory.CreateDirectory(output);
        await File.WriteAllLinesAsync(denyListPath, denied);
        Console.WriteLine($"Wrote {denyListPath} ({denied.Count} hashes)");

        // Nothing real may survive: check what was just written against the deny-list.
        var leaks = 0;
        foreach (var (fixture, body) in written)
        {
            leaks += LogPseudonymiser.FindDenied(body, denied).Count;
            leaks += RunPseudonymiser.FindDenied(await File.ReadAllBytesAsync(Path.Combine(runsFolder, fixture.Id.Value, FolderLibraryStore.RunFileName)), denied).Count;
        }

        if (leaks > 0)
        {
            Console.Error.WriteLine($"{leaks} real name(s) survived pseudonymisation. Nothing should be committed.");
            return 1;
        }

        return 0;
    }

    // The key's lines from its start line to its end, with the file's version header first: null when the log holds no such key.
    private static async Task<string?> SliceOfAsync(string path, RecordedFixture fixture)
    {
        string? header = null;
        var candidates = new List<(List<string> Lines, bool Ended)>();
        List<string>? open = null;
        var openKey = string.Empty;

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (await reader.ReadLineAsync() is { } line)
        {
            var at = line.IndexOf("  ", StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            var body = line.AsSpan(at + 2);
            if (header is null && body.StartsWith("COMBAT_LOG_VERSION,"))
            {
                header = line;
            }
            else if (body.StartsWith("CHALLENGE_MODE_START,"))
            {
                var key = KeyOf(body);
                if (open is not null && key == openKey)
                {
                    open.Add(line);
                    continue;
                }

                CloseOpen(ended: false);
                if (key == fixture.Key)
                {
                    open = [line];
                    openKey = key;
                }
            }
            else if (body.StartsWith("CHALLENGE_MODE_END,") && open is not null)
            {
                var fields = body.ToString().Split(',');
                var zeroed = fields.Length > 4 && fields[2] == "0" && fields[3] == "0" && fields[4] == "0";
                if (!zeroed)
                {
                    open.Add(line);
                }

                CloseOpen(ended: !zeroed);
            }
            else
            {
                open?.Add(line);
            }
        }

        CloseOpen(ended: false);
        var chosen = candidates.LastOrDefault(candidate => candidate.Ended);
        chosen = chosen.Lines is null ? candidates.LastOrDefault() : chosen;
        if (chosen.Lines is null || header is null)
        {
            return null;
        }

        var lines = chosen.Ended ? chosen.Lines : UntilExit(chosen.Lines);
        var kept = fixture.Cut ? Cut(lines) : lines;
        return header + "\n" + string.Join('\n', kept) + "\n";

        void CloseOpen(bool ended)
        {
            if (open is not null)
            {
                candidates.Add((open, ended));
                open = null;
            }
        }
    }

    // "CHALLENGE_MODE_START,"Murder Row",2813,587,18,[10,9,147]" is "Murder Row +18".
    private static string KeyOf(ReadOnlySpan<char> body)
    {
        var fields = body.ToString().Split(',');
        return $"{fields[1].Trim('"')} +{fields[4]}";
    }

    // A key that didn't end stops where the player left the dungeon: the first zone change after its start, which the slice keeps.
    // What the game logs next is the city, with players who are none of the party's.
    private static List<string> UntilExit(List<string> lines)
    {
        var exit = lines.FindIndex(line => line.Contains("  ZONE_CHANGE,", StringComparison.Ordinal));
        return exit < 0 ? lines : lines[..(exit + 1)];
    }

    private static List<string> Cut(List<string> lines)
    {
        var times = lines.Select(TimeOf).ToList();
        var start = times[0];
        var keep = new bool[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            keep[index] = times[index] - start <= CutHead || times[index] >= times[^1] - CutTail;
        }

        for (var index = 0; index < lines.Count; index++)
        {
            if (!lines[index].Contains("  ENCOUNTER_START,", StringComparison.Ordinal))
            {
                continue;
            }

            var end = index;
            while (end < lines.Count && !lines[end].Contains("  ENCOUNTER_END,", StringComparison.Ordinal))
            {
                end++;
            }

            var from = times[index] - CutBossLead;
            var to = (end < lines.Count ? times[end] : times[^1]) + CutBossTail;
            for (var line = 0; line < lines.Count; line++)
            {
                keep[line] |= times[line] >= from && times[line] <= to;
            }
        }

        // Every death of a player, with what led to it.
        for (var index = 0; index < lines.Count; index++)
        {
            if (!IsPlayerDeath(lines[index]))
            {
                continue;
            }

            var from = times[index] - CutDeathLead;
            var to = times[index] + CutDeathTail;
            for (var line = 0; line < lines.Count; line++)
            {
                keep[line] |= times[line] >= from && times[line] <= to;
            }
        }

        return [.. lines.Where((_, index) => keep[index])];
    }

    // A UNIT_DIED of a player whose last field isn't 1 (Feign Death).
    private static bool IsPlayerDeath(string line) =>
        line.Contains("  UNIT_DIED,", StringComparison.Ordinal) && line.Contains(",Player-", StringComparison.Ordinal) && !line.EndsWith(",1", StringComparison.Ordinal);

    // "12/15/2026 23:43:17.1821  EVENT,…": the stamp, to the tenth of a millisecond; the UTC offset digit is ignored, as the lines of one key share it.
    private static DateTime TimeOf(string line)
    {
        var stamp = line[..line.IndexOf("  ", StringComparison.Ordinal)];
        var main = stamp[..^1];
        return DateTime.ParseExact(main, "M/d/yyyy HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }
}

/// <summary>A key in the owner's log that is kept as a sample Run: which, under which id, and whether only the telling parts stay.</summary>
internal sealed record RecordedFixture(string Key, RunId Id, bool Cut);

internal static class RecordedFixtures
{
    public static IReadOnlyList<RecordedFixture> All { get; } =
    [
        new("Murder Row +18", FixtureRuns.MurderRow.Id, Cut: false),
        new("Voidscar Arena +16", FixtureRuns.Voidscar.Id, Cut: true),
    ];
}
