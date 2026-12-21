using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.Library;
using Runwind.Sources.RaiderIo;
using Runwind.Sources.WarcraftLogs;
using Runwind.Testing;

// `mise run fixtures`: downloads the sample Runs from Raider.IO and their Logs from Warcraft Logs,
// pseudonymises them and writes them as a Library folder into tests/fixtures/. Run it from the repo
// root; pass another folder to write elsewhere. The Logs need a Warcraft Logs access token in
// $WCL_TOKEN (the sandbox has one; elsewhere, a client-credentials token of your own).
// `mise run fixtures -- --log <combat log> --key "Murder Row +18" …` writes the recorded sample Runs from your own combat log instead.
if (args.Contains("--log"))
{
    return await Runwind.Fixtures.LocalFixtures.RunAsync(args);
}

var token = Environment.GetEnvironmentVariable("WCL_TOKEN");
if (string.IsNullOrWhiteSpace(token))
{
    Console.Error.WriteLine("Set WCL_TOKEN to a Warcraft Logs access token: the fixtures include the Logs of Runs A and B.");
    return 1;
}

var output = args.Length > 0 ? args[0] : Path.Combine("tests", "fixtures");
var runsFolder = Path.Combine(output, "runs");

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
var source = new HttpRaiderIoRunOriginSource(http, TimeProvider.System, "Runwind-fixtures/0", NullLogger<HttpRaiderIoRunOriginSource>.Instance);
var readers = new RunFactsReaderRegistry([new RaiderIoRunFactsReader()]);
// These tools only add Runs, never remove one, so the recordings folder is never read.
var store = new FolderLibraryStore(runsFolder, () => Path.Combine(output, "recordings"), RunFileCodec.Current, NullLogger<FolderLibraryStore>.Instance);

// The real Log source over a session that always holds the one token we were given.
var session = new WarcraftLogsSession(
    new FixedTokenAuthSource(token),
    new InMemoryCredentialsStore { Saved = new WarcraftLogsCredentials("fixtures", "fixtures") },
    TimeProvider.System,
    NullLogger<WarcraftLogsSession>.Instance);
await session.LoadSavedAsync(CancellationToken.None);
var logSource = new HttpWarcraftLogsLogSource(http, session, TimeProvider.System, "Runwind-fixtures/0", NullLogger<HttpWarcraftLogsLogSource>.Instance);
var logs = new LogRegistry([], [logSource], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, NullLoggerFactory.Instance);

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

    var rawFiles = readers.RawFilesFrom(fixture.Origin, pseudonymised.Body);
    if (readers.Read(fixture.Origin, rawFiles) is not RunFactsResult.Parsed parsed)
    {
        Console.Error.WriteLine($"{fixture.Origin} does not parse after pseudonymising.");
        return 1;
    }

    var folder = Path.Combine(runsFolder, fixture.Id.Value);
    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, recursive: true);
    }

    await store.AddAsync(RunRecord.From(fixture.Id, parsed.Facts), rawFiles, CancellationToken.None);
    written.Add((fixture, pseudonymised.Body));
    Console.WriteLine($"Wrote {folder}");

    // The Log: found from the Run's own roster (who logged it first), then kept like any attached Log.
    var run = RunRecord.From(fixture.Id, parsed.Facts);
    var downloaded = await FindLogAsync(fetched.Body, new LogRunKey(parsed.Facts.Dungeon, parsed.Facts.Level, parsed.Facts.ClearTime));
    if (downloaded is null)
    {
        Console.Error.WriteLine($"Found no Log for {fixture.Origin}.");
        return 1;
    }

    var files = downloaded.Files.Select(Scrub).ToList();
    await store.AttachLogAsync(run with { Log = downloaded.Resolved, Summary = run.Summary with { HasLog = true } }, files, CancellationToken.None);
    Console.WriteLine($"Wrote the Log {downloaded.Resolved} ({files.Count} responses)");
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
    foreach (var file in Directory.EnumerateFiles(Path.Combine(runsFolder, fixture.Id.Value, FolderLibraryStore.LogFolderName), "*.json.gz", SearchOption.AllDirectories))
    {
        await using var gzip = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
        using var content = new MemoryStream();
        await gzip.CopyToAsync(content);
        leaks += RunPseudonymiser.FindDenied(content.ToArray(), denied).Count;
    }
}

if (leaks > 0)
{
    Console.Error.WriteLine($"{leaks} real name(s) survived pseudonymisation. Nothing should be committed.");
    return 1;
}

return 0;

// Looks for the Run's report among the recent reports of the characters that logged it, then the rest
// of the roster. The recentReports answers are only read, never written anywhere.
async Task<LogDownloadResult.Downloaded?> FindLogAsync(byte[] raiderIoBody, LogRunKey key)
{
    var tried = new HashSet<string>(StringComparer.Ordinal);
    foreach (var character in CandidateCharacters(raiderIoBody))
    {
        foreach (var code in await RecentReportCodesAsync(character))
        {
            if (!tried.Add(code))
            {
                continue;
            }

            var result = await logs.DownloadAsync(new LogLocator.WarcraftLogs(code, null), key, null, CancellationToken.None);
            switch (result)
            {
                case LogDownloadResult.Downloaded downloaded:
                    return downloaded;
                case LogDownloadResult.Mismatched or LogDownloadResult.Private or LogDownloadResult.NotFound:
                    continue;
                default:
                    Console.Error.WriteLine($"Warcraft Logs: {result}");
                    return null;
            }
        }
    }

    return null;
}

// Who to ask, in order: the characters Raider.IO says logged the Run, then everyone else on the roster.
static List<(string Name, string Region, string Realm)> CandidateCharacters(byte[] raiderIoBody)
{
    using var document = JsonDocument.Parse(raiderIoBody);
    var root = document.RootElement;
    var loggers = root.TryGetProperty("loggedSources", out var sources)
        ? sources.EnumerateArray().Select(source => source.GetProperty("characterName").GetString()).OfType<string>().ToList()
        : [];

    var roster = new List<(string Name, string Region, string Realm)>();
    foreach (var entry in root.GetProperty("roster").EnumerateArray())
    {
        var character = entry.GetProperty("character");
        // "/characters/eu/ysondre/Healer1"
        var path = character.GetProperty("path").GetString()!.Split('/', StringSplitOptions.RemoveEmptyEntries);
        roster.Add((character.GetProperty("name").GetString()!, path[1], path[2]));
    }

    return [.. roster.OrderBy(member => loggers.Contains(member.Name) ? 0 : 1)];
}

async Task<List<string>> RecentReportCodesAsync((string Name, string Region, string Realm) character)
{
    var query = """query($name: String!, $server: String!, $region: String!) { characterData { character(name: $name, serverSlug: $server, serverRegion: $region) { recentReports(limit: 25) { data { code } } } } }""";
    var body = JsonSerializer.Serialize(new { query, variables = new { name = character.Name, server = character.Realm, region = character.Region } });
    using var request = new HttpRequestMessage(HttpMethod.Post, "https://www.warcraftlogs.com/api/v2/client")
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var response = await http.SendAsync(request);
    if (!response.IsSuccessStatusCode)
    {
        return [];
    }

    var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync());
    return [.. answer?["data"]?["characterData"]?["character"]?["recentReports"]?["data"]?.AsArray().Select(report => report?["code"]?.GetValue<string>()).OfType<string>() ?? []];
}

// A report's title can name its uploader or guild, so it never leaves the machine.
static LogFile Scrub(LogFile file)
{
    if (file.Name != "fight" || JsonNode.Parse(file.Body) is not JsonObject root || root["data"]?["reportData"]?["report"] is not JsonObject report)
    {
        return file;
    }

    report["title"] = "Report";
    return file with { Body = Encoding.UTF8.GetBytes(root.ToJsonString()) };
}

// Hands the session the token we were given, whatever the client.
internal sealed class FixedTokenAuthSource(string token) : IWarcraftLogsAuthSource
{
    public Task<WarcraftLogsAuthResult> RequestAccessTokenAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken) =>
        Task.FromResult<WarcraftLogsAuthResult>(new WarcraftLogsAuthResult.Granted(new AccessToken(token), DateTimeOffset.UtcNow.AddHours(1)));
}
