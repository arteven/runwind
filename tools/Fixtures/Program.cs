using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Sources.Library;
using Runwind.Sources.RaiderIo;
using Runwind.Testing;

// `mise run fixtures`: downloads the sample Runs from Raider.IO, pseudonymises them and writes them
// as a Library folder into tests/fixtures/. Run it from the repo root; pass another folder to write elsewhere.
var output = args.Length > 0 ? args[0] : Path.Combine("tests", "fixtures");
var runsFolder = Path.Combine(output, "runs");

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
var source = new HttpRaiderIoRunOriginSource(http, TimeProvider.System, "Runwind-fixtures/0", NullLogger<HttpRaiderIoRunOriginSource>.Instance);
var registry = new RunOriginRegistry([source]);
var store = new FolderLibraryStore(runsFolder, RunFileCodec.Current, NullLogger<FolderLibraryStore>.Instance);

var denied = new SortedSet<string>(StringComparer.Ordinal);
var written = new List<(FixtureRun Run, byte[] Body)>();
foreach (var fixture in FixtureRuns.All)
{
    Console.WriteLine($"Fetching {fixture.Origin}…");
    var response = await source.FetchAsync(fixture.Origin, CancellationToken.None);
    if (response is not RunOriginResponse.Fetched fetched)
    {
        Console.Error.WriteLine($"Could not fetch {fixture.Origin}: {response}");
        return 1;
    }

    var pseudonymised = RunPseudonymiser.Apply(fetched.Body);
    denied.UnionWith(pseudonymised.DeniedHashes);

    if (registry.Parse(fixture.Origin, pseudonymised.Body) is not RunFactsResult.Parsed parsed)
    {
        Console.Error.WriteLine($"{fixture.Origin} does not parse after pseudonymising.");
        return 1;
    }

    var folder = Path.Combine(runsFolder, fixture.Id.Value);
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }

    await store.AddAsync(RunRecord.From(fixture.Id, parsed.Facts), pseudonymised.Body, CancellationToken.None);
    written.Add((fixture, pseudonymised.Body));
    Console.WriteLine($"Wrote {folder}");
}

Directory.CreateDirectory(output);
var denyList = Path.Combine(output, "deny-list.sha256");
await File.WriteAllLinesAsync(denyList, denied);
Console.WriteLine($"Wrote {denyList} ({denied.Count} hashes)");

// Nothing real may survive: check what was just written against the deny-list.
var leaks = 0;
foreach (var (fixture, body) in written)
{
    leaks += RunPseudonymiser.FindDenied(body, denied).Count;
    leaks += RunPseudonymiser.FindDenied(await File.ReadAllBytesAsync(Path.Combine(runsFolder, fixture.Id.Value, FolderLibraryStore.RunFileName)), denied).Count;
}

if (leaks > 0)
{
    Console.Error.WriteLine($"{leaks} real name(s) survived pseudonymisation. Nothing should be committed.");
    return 1;
}

return 0;
