using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData.Db2;

namespace Runwind.Core.GameData.BossMods;

/// <summary>One addon of a boss-mod download: its release's zip, and the version of it.</summary>
public sealed record BossModAsset(string Addon, string Version)
{
    public string FileName => $"{Addon}-v{Version}.zip";
}

/// <summary>
/// Reads the BigWigs and LittleWigs addons into which spells each of their modules warns of, in which instance and boss
/// encounter. Every Lua file is scanned, whatever its folder. The addons are all rights reserved: they are read on the
/// user's machine and nothing of them is ever shipped. The source gives each file under its addon's name.
/// </summary>
public sealed partial class BossModGameDataReader(BossModExpectations expected, ILogger<BossModGameDataReader> logger) : IGameDataReader
{
    public const string BigWigs = "BigWigs";
    public const string LittleWigs = "LittleWigs";

    // How a version of both is written: "430.1 / v12.1.31", which stands as "v430.1 / v12.1.31".
    private const string Between = " / v";

    public int Format => BossModCodec.Format;

    /// <summary>One for each addon, standing for every Lua file of it.</summary>
    public IReadOnlyList<GameDataFileRequest> Files { get; } = [new(BigWigs, 4_700_000), new(LittleWigs, 1_800_000)];

    public bool Handles(GameDataSourceId source) => source == GameDataSourceId.BossMods;

    /// <summary>The zips of a version <see cref="VersionOf"/> named.</summary>
    public static IReadOnlyList<BossModAsset> AssetsOf(string version) =>
        version.Split(Between) is [var bigWigs, var littleWigs]
            ? [new(BigWigs, bigWigs), new(LittleWigs, littleWigs)]
            : throw new ArgumentException($"\"{version}\" is not a version of both addons.", nameof(version));

    /// <param name="release">The two releases' answers, BigWigs' and LittleWigs', as one list.</param>
    public string? VersionOf(byte[] release)
    {
        try
        {
            using var document = JsonDocument.Parse(release);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Array
                && root.GetArrayLength() == 2
                && VersionIn(root[0], BigWigs) is { } bigWigs
                && VersionIn(root[1], LittleWigs) is { } littleWigs
                    ? bigWigs + Between + littleWigs
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public GameDataRead Read(IGameDataFiles files)
    {
        var modules = new List<BossModule>();
        var unreadable = 0;
        foreach (var name in files.Names.Where(name => name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            using var stream = files.Open(name);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            var (found, broken) = BossModuleReader.Read(reader.ReadToEnd());
            modules.AddRange(found);
            unreadable += broken;
        }

        if (unreadable > 0)
        {
            logger.LogWarning("{Count} lists of the boss mods' modules couldn't be read and were left out", unreadable);
        }

        return Short(modules.Count, expected.MinimumModules, "modules")
            ?? Short(modules.Count(module => !module.Options.IsEmpty), expected.MinimumOptionModules, "modules with options")
            ?? Short(modules.Count(module => !module.Auras.IsEmpty), expected.MinimumAuraModules, "SetAuraData records")
            ?? new GameDataRead.Copy(BossModCodec.Encode(modules));
    }

    public GameDataPart Load(byte[] copy) => BossModCodec.Decode(copy);

    private static GameDataRead? Short(int found, int minimum, string what) => found >= minimum
        ? null
        : new GameDataRead.Rejected(found == 0 ? $"no {what}" : $"only {found} {what}, expected at least {minimum}");

    // The version in the name of a release's zip of the addon, whatever else the release holds.
    private static string? VersionIn(JsonElement release, string addon)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return assets.EnumerateArray()
            .Select(asset => asset.TryGetProperty("name", out var name) && name.GetString() is { } file ? Asset().Match(file) : Match.Empty)
            .Where(match => match.Success && match.Groups[1].Value == addon)
            .Select(match => match.Groups[2].Value)
            .FirstOrDefault();
    }

    [GeneratedRegex(@"^([A-Za-z]+)-v(\d+(?:\.\d+)*)\.zip$")]
    private static partial Regex Asset();
}
