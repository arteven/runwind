using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Runwind.Core.GameData.Mdt;

/// <summary>
/// Reads the Mythic Dungeon Tools (MDT) addon into each dungeon's enemies and their spells. Every Lua file is scanned,
/// whatever its folder. MDT is GPL-2.0; it is read on the user's machine and nothing of it is shipped.
/// </summary>
public sealed partial class MdtGameDataReader(MdtExpectations expected, ILogger<MdtGameDataReader> logger) : IGameDataReader
{
    public const string Addon = "MythicDungeonTools";

    public int Format => MdtCodec.Format;

    /// <summary>One, standing for every Lua file of the addon.</summary>
    public IReadOnlyList<GameDataFileRequest> Files { get; } = [new(Addon, 14_500_000)];

    public bool Handles(GameDataSourceId source) => source == GameDataSourceId.Mdt;

    /// <summary>The release's zip of a version <see cref="VersionOf"/> named.</summary>
    public static string FileNameOf(string version) => $"{Addon}-{version}.zip";

    /// <summary>The release's tag, when it is a version number and the release holds the zip of that name.</summary>
    public string? VersionOf(byte[] release)
    {
        try
        {
            using var document = JsonDocument.Parse(release);
            var root = document.RootElement;
            return root.TryGetProperty("tag_name", out var tag)
                && tag.GetString() is { } version
                && Version().IsMatch(version)
                && root.TryGetProperty("assets", out var assets)
                && assets.ValueKind == JsonValueKind.Array
                && assets.EnumerateArray().Any(asset => asset.TryGetProperty("name", out var name) && name.GetString() == FileNameOf(version))
                    ? version
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public GameDataRead Read(IGameDataFiles files)
    {
        var dungeons = new List<MdtDungeon>();
        var unreadable = 0;
        foreach (var name in files.Names.Where(name => name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            using var stream = files.Open(name);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            var (found, broken) = MdtDungeonReader.Read(reader.ReadToEnd());
            dungeons.AddRange(found);
            unreadable += broken;
        }

        if (unreadable > 0)
        {
            logger.LogWarning("{Count} tables of MDT's dungeons couldn't be read and were left out", unreadable);
        }

        var missing = expected.CurrentDungeons.Where(mapId => dungeons.All(dungeon => dungeon.MapId != mapId)).ToList();
        if (missing.Count > 0)
        {
            return Rejected($"no enemy spells for dungeon map id {string.Join(", ", missing)}", unreadable);
        }

        var spells = dungeons.SelectMany(dungeon => dungeon.Enemies).SelectMany(enemy => enemy.Spells).Select(spell => spell.Id).Distinct().Count();
        if (spells == 0 || spells < expected.MinimumSpells)
        {
            return Rejected(spells == 0 ? "no enemy spells" : $"only {spells} enemy spells, expected at least {expected.MinimumSpells}", unreadable);
        }

        return new GameDataRead.Copy(MdtCodec.Encode(dungeons));
    }

    public GameDataPart Load(byte[] copy) => MdtCodec.Decode(copy);

    // A table left out may be why the check failed, so the reason the status shows says there was one.
    private static GameDataRead.Rejected Rejected(string reason, int unreadable) =>
        new(unreadable > 0 ? $"{reason} (tables that couldn't be read: {unreadable})" : reason);

    // It goes into the download's address, so nothing but a version number is taken.
    [GeneratedRegex(@"^v?\d+(\.\d+)*$")]
    private static partial Regex Version();
}
