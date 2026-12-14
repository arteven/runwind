using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Runwind.Core.GameData.Db2;

namespace Runwind.Core.GameData.OmniCd;

/// <summary>
/// Reads OmniCD's retail spell list (<c>Spells_Mainline.lua</c>) into what each player ability is for, above all which are
/// personal, external, healing and raid cooldowns, and how long the addon says each takes to come back. The list is all
/// rights reserved: it is read on the user's machine and its copy is never shipped. The release is the GitHub mirror's, and its version the addon's, not the
/// mirror's daily tag.
/// </summary>
public sealed partial class OmniCdGameDataReader(OmniCdExpectations expected) : IGameDataReader
{
    /// <summary>The file of the addon's zip that holds the list.</summary>
    public const string ListFile = "Spells_Mainline";

    // What OmniCD calls the abilities of each category: a tank's defensives are personal ones. Every type it has that is
    // not here (crowd control, movement, trinkets and so on) is utility.
    private static readonly Dictionary<string, AbilityCategory> Types = new(StringComparer.Ordinal)
    {
        ["defensive"] = AbilityCategory.Personal,
        ["tankDefensive"] = AbilityCategory.Personal,
        ["externalDefensive"] = AbilityCategory.External,
        ["heal"] = AbilityCategory.Healing,
        ["raidDefensive"] = AbilityCategory.Raid,
        ["dispel"] = AbilityCategory.Dispel,
        ["interrupt"] = AbilityCategory.Interrupt,
        ["offensive"] = AbilityCategory.Offensive,
    };

    public int Format => OmniCdCodec.Format;

    public IReadOnlyList<GameDataFileRequest> Files { get; } = [new(ListFile, 110_000)];

    public bool Handles(GameDataSourceId source) => source == GameDataSourceId.OmniCd;

    public string? VersionOf(byte[] release)
    {
        try
        {
            using var document = JsonDocument.Parse(release);
            if (!document.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.TryGetProperty("name", out var name)
                    && name.ValueKind == JsonValueKind.String
                    && AssetVersion().Match(name.GetString()!) is { Success: true } match)
                {
                    return match.Groups[1].Value;
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The name the mirror's zip of a version has: the one asset with no game flavour in its name.</summary>
    public static string AssetName(string version) => $"omnicd-v{version}.zip";

    public GameDataRead Read(IGameDataFiles files)
    {
        try
        {
            using var stream = files.Open(ListFile) ?? throw new GameDataRejectedException($"there is no {ListFile} file");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var list = LuaReader.ReadAssigned(reader.ReadToEnd(), "E.spell_db")
                ?? throw new GameDataRejectedException("the list holds no E.spell_db table");
            return new GameDataRead.Copy(OmniCdCodec.Encode(Abilities(list)));
        }
        catch (GameDataRejectedException ex)
        {
            return new GameDataRead.Rejected(ex.Message);
        }
    }

    public GameDataPart Load(byte[] copy) => OmniCdCodec.Decode(copy);

    // Each ability by its cast's id, and by its aura's where no cast has that id.
    private List<PlayerAbility> Abilities(LuaTable list)
    {
        var records = 0;
        var perType = Types.Keys.ToDictionary(type => type, _ => 0, StringComparer.Ordinal);
        var abilities = new List<PlayerAbility>();
        foreach (var record in list.Fields.Values.OfType<LuaTable>().SelectMany(classTable => classTable.Items.OfType<LuaTable>()))
        {
            if (record.Number("spellID") is not { } spell || spell < 1 || spell > int.MaxValue)
            {
                continue;
            }

            records++;
            if (record.Text("type") is not { } type)
            {
                continue;
            }

            if (Types.TryGetValue(type, out var category))
            {
                perType[type]++;
            }
            else
            {
                category = AbilityCategory.Utility;
            }

            var buff = record.Number("buff") is { } aura and >= 1 and <= int.MaxValue ? (int)aura : 0;
            abilities.Add(new PlayerAbility((int)spell, category, Cooldown(record)) { BuffId = buff == (int)spell ? 0 : buff });
        }

        if (records < expected.MinimumRecords)
        {
            throw new GameDataRejectedException($"the list has {records} spells, expected at least {expected.MinimumRecords}");
        }

        foreach (var (type, count) in perType)
        {
            if (count < expected.MinimumOfEachType)
            {
                throw new GameDataRejectedException($"the list has {count} spells of type {type}, expected at least {expected.MinimumOfEachType}");
            }
        }

        return abilities;
    }

    // `duration` is the cooldown in seconds: one number, or by spec with a default. Without the spec the default, else the shortest.
    private static TimeSpan Cooldown(LuaTable record)
    {
        double? seconds = record.Number("duration");
        if (seconds is null && record.Table("duration") is { } bySpec)
        {
            seconds = bySpec.Number("default") ?? bySpec.Fields.Values.OfType<double>().Order().Cast<double?>().FirstOrDefault();
        }

        return seconds is > 0 and < 86_400 ? TimeSpan.FromSeconds(seconds.Value) : TimeSpan.Zero;
    }

    [GeneratedRegex(@"^omnicd-v(\d+(?:\.\d+)*)\.zip$")]
    private static partial Regex AssetVersion();
}
