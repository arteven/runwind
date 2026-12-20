using System.Text.Json.Nodes;
using Runwind.Core.Locations;
using Runwind.RecorderReport;

// `mise run recorder-report`: reads the Recorder's diagnostic log and the Runs it made, prints pass or fail per check and
// saves the frames around Key start as PNGs. See docs/dev/recorder-smoke.md. It writes nothing into the repository.
var locations = AppLocations.Resolve(OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
var stamp = TimeProvider.System.GetLocalNow().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine(ReportOptions.Usage);
    return 0;
}

var options = ReportOptions.Parse(
    args,
    defaultLog: locations.LogDir,
    defaultLibrary: locations.LibraryDir,
    defaultRecordings: RecordingsFolder(locations),
    defaultOut: Path.Combine(locations.StateDir, "recorder-report", stamp),
    out var error);
if (options is null)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine();
    Console.Error.WriteLine(ReportOptions.Usage);
    return 2;
}

return await new ReportRunner(options, Console.Out).RunAsync(CancellationToken.None);

// The folder chosen in Settings → Recording, which recorder.json keeps; the default folder when none was.
static string RecordingsFolder(AppLocations locations)
{
    try
    {
        if (File.Exists(locations.RecorderSettingsFile) && JsonNode.Parse(File.ReadAllText(locations.RecorderSettingsFile)) is JsonObject settings
            && settings["recordingsFolder"]?.GetValue<string>() is { Length: > 0 } folder)
        {
            return folder;
        }
    }
    catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException or InvalidOperationException)
    {
        Console.Error.WriteLine($"{locations.RecorderSettingsFile} can't be read ({exception.Message}): using the default recordings folder.");
    }

    return locations.DefaultRecordingsDir;
}
