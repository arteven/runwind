using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Runwind.Core.GameData.Db2;

namespace Runwind.Core.GameData.Mdt;

/// <summary>One dungeon as MDT tells it. A <paramref name="MapId"/> of 0 is one it doesn't say.</summary>
internal sealed record MdtDungeon(int MapId, ImmutableArray<MdtEnemy> Enemies);

internal sealed record MdtEnemy(int Id, string Name, ImmutableArray<MdtSpell> Spells);

/// <param name="Flags">How what it leaves can be removed.</param>
internal sealed record MdtSpell(int Id, bool IsInterruptible, ImmutableArray<DispelType> Flags);

/// <summary>
/// Reads the dungeons of one Lua file of MDT: each table assigned to <c>dungeonEnemies[…]</c>, with the map id of the
/// <c>mapInfo[…]</c> table the same file assigns under the same index. The index only pairs the two: it is MDT's own, and
/// nothing is kept by it. Keys it doesn't know are passed over.
/// </summary>
internal static partial class MdtDungeonReader
{
    private static readonly (string Key, DispelType Flag)[] FlagKeys =
    [
        ("magic", DispelType.Magic),
        ("curse", DispelType.Curse),
        ("disease", DispelType.Disease),
        ("poison", DispelType.Poison),
        ("enrage", DispelType.Enrage),
        ("bleed", DispelType.Bleed),
    ];

    /// <returns>The dungeons of the file, and how many of its tables couldn't be read and were left out.</returns>
    public static (ImmutableArray<MdtDungeon> Dungeons, int Unreadable) Read(string lua)
    {
        var text = LuaText.WithoutComments(lua);
        var unreadable = 0;
        var mapIds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Match match in MapInfo().Matches(text))
        {
            if (TableAt(text, match, ref unreadable)?.Number("mapID") is { } mapId)
            {
                mapIds[match.Groups[1].Value] = (int)mapId;
            }
        }

        var dungeons = ImmutableArray.CreateBuilder<MdtDungeon>();
        foreach (Match match in DungeonEnemies().Matches(text))
        {
            if (TableAt(text, match, ref unreadable) is { } table && Enemies(table) is { IsEmpty: false } enemies)
            {
                dungeons.Add(new MdtDungeon(mapIds.GetValueOrDefault(match.Groups[1].Value), enemies));
            }
        }

        return (dungeons.ToImmutable(), unreadable);
    }

    // The table whose brace ends the match, or null when it can't be read.
    private static LuaTable? TableAt(string text, Match match, ref int unreadable)
    {
        try
        {
            return LuaReader.ReadAt(text, match.Index + match.Length - 1);
        }
        catch (GameDataRejectedException)
        {
            unreadable++;
            return null;
        }
    }

    // Enemies with an id and a spell: the others say nothing of who casts what.
    private static ImmutableArray<MdtEnemy> Enemies(LuaTable dungeon) =>
    [
        .. from entry in dungeon.Fields.Values.Concat(dungeon.Items).OfType<LuaTable>()
           let id = entry.Number("id")
           let spells = entry.Table("spells") is { } table ? Spells(table) : []
           where id > 0 && !spells.IsEmpty
           select new MdtEnemy((int)id.Value, entry.Text("name") ?? string.Empty, spells),
    ];

    private static ImmutableArray<MdtSpell> Spells(LuaTable spells) =>
    [
        .. from entry in spells.Fields
           let id = int.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0
           where id > 0
           let flags = entry.Value as LuaTable
           select new MdtSpell(
               id,
               IsSet(flags, "interruptible"),
               [.. FlagKeys.Where(known => IsSet(flags, known.Key)).Select(known => known.Flag)]),
    ];

    private static bool IsSet(LuaTable? spell, string key) => spell?.Fields.GetValueOrDefault(key) is true;

    [GeneratedRegex(@"\bmapInfo\s*\[\s*([^\]\s]+)\s*\]\s*=\s*\{")]
    private static partial Regex MapInfo();

    [GeneratedRegex(@"\bdungeonEnemies\s*\[\s*([^\]\s]+)\s*\]\s*=\s*\{")]
    private static partial Regex DungeonEnemies();
}
