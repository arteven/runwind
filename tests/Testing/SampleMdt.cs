using System.Globalization;
using System.Text;

namespace Runwind.Testing;

/// <summary>
/// Hand-written dungeon files in the shape of Mythic Dungeon Tools' (MDT), as of its 6.3.35 release: nothing of the addon's
/// own is copied. Each dungeon is one file, which names its map id and lists its enemies with the spells they cast.
/// </summary>
public static class SampleMdt
{
    /// <summary>The map id of Den of Nalorakk, as Raider.IO and MDT number it.</summary>
    public const int DenOfNalorakk = 586;

    /// <summary>One enemy: the game's id for what it is, its name, and its spells.</summary>
    public sealed record Enemy(int Id, string Name, params Spell[] Spells);

    /// <param name="Flags">The keys MDT sets to true on the spell: "interruptible", "magic", "bleed"…</param>
    public sealed record Spell(int Id, params string[] Flags);

    /// <summary>The files of an addon with these dungeons; with none, a Den of Nalorakk whose one spell no Run has.</summary>
    public static IReadOnlyDictionary<string, string> Files(params string[] dungeons) =>
        (dungeons.Length > 0 ? dungeons : [Dungeon(DenOfNalorakk, new Enemy(1, "Nobody", new Spell(999_999)))])
            .Select((text, index) => KeyValuePair.Create($"MythicDungeonTools/MythicDungeonTools/Midnight/Dungeon{index}.lua", text))
            .ToDictionary(StringComparer.Ordinal);

    public static string Dungeon(int mapId, params Enemy[] enemies)
    {
        // The index MDT files a dungeon under is its own, and is no map id.
        var lua = new StringBuilder("local _, MDT = ...\nlocal dungeonIndex = 7\n");
        lua.Append(CultureInfo.InvariantCulture, $"MDT.mapInfo[dungeonIndex] = {{\n  shortName = L[\"ShortName\"],\n  mapID = {mapId}\n}};\n");
        lua.Append("MDT.dungeonEnemies[dungeonIndex] = {\n");
        for (var index = 0; index < enemies.Length; index++)
        {
            var enemy = enemies[index];
            lua.Append(CultureInfo.InvariantCulture, $"  [{index + 1}] = {{\n    [\"name\"] = \"{enemy.Name}\",\n    [\"id\"] = {enemy.Id},\n    [\"count\"] = 7,\n    [\"spells\"] = {{\n");
            foreach (var spell in enemy.Spells)
            {
                lua.Append(CultureInfo.InvariantCulture, $"      [{spell.Id}] = {{\n{string.Concat(spell.Flags.Select(flag => $"        [\"{flag}\"] = true,\n"))}      }},\n");
            }

            lua.Append("    },\n    [\"clones\"] = {\n      [1] = { [\"x\"] = 92.04, [\"y\"] = -439.15, [\"g\"] = 16 }, -- a placement\n    },\n  },\n");
        }

        return lua.Append("};\n").ToString();
    }
}
