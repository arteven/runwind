using System.Collections.Immutable;

namespace Runwind.Core.GameData.Mdt;

/// <summary>The copy of MDT the cache keeps: each dungeon's enemies and their spells, and nothing else of its.</summary>
internal static class MdtCodec
{
    /// <summary>Changes with the layout, or with what goes into it: an older copy is then downloaded again.</summary>
    public const int Format = 1;

    private const int Magic = 0x31544452; // "RDT1"

    // A spell's flags in one number: the lowest bit for interruptible, and one for each dispel type, by its number.
    private const int Interruptible = 1;

    public static byte[] Encode(IReadOnlyList<MdtDungeon> dungeons)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(Magic);
        writer.Write(dungeons.Count);
        foreach (var dungeon in dungeons)
        {
            writer.Write(dungeon.MapId);
            writer.Write(dungeon.Enemies.Length);
            foreach (var enemy in dungeon.Enemies)
            {
                writer.Write(enemy.Id);
                writer.Write(enemy.Name);
                writer.Write(enemy.Spells.Length);
                foreach (var spell in enemy.Spells)
                {
                    writer.Write(spell.Id);
                    writer.Write(spell.Flags.Aggregate(spell.IsInterruptible ? Interruptible : 0, (bits, flag) => bits | (1 << (int)flag)));
                }
            }
        }

        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">The bytes are no such copy.</exception>
    public static MdtPart Decode(byte[] copy)
    {
        using var input = new MemoryStream(copy, writable: false);
        using var reader = new BinaryReader(input);
        try
        {
            if (reader.ReadInt32() != Magic)
            {
                throw new InvalidDataException("These are not the dungeons of an MDT copy.");
            }

            var dungeons = new MdtDungeon[Count(reader, 2 * sizeof(int))];
            for (var index = 0; index < dungeons.Length; index++)
            {
                var mapId = reader.ReadInt32();
                var enemies = new MdtEnemy[Count(reader, 2 * sizeof(int))];
                for (var at = 0; at < enemies.Length; at++)
                {
                    var id = reader.ReadInt32();
                    var name = reader.ReadString();
                    var spells = new MdtSpell[Count(reader, 2 * sizeof(int))];
                    for (var next = 0; next < spells.Length; next++)
                    {
                        spells[next] = Spell(reader.ReadInt32(), reader.ReadInt32());
                    }

                    enemies[at] = new MdtEnemy(id, name, [.. spells]);
                }

                dungeons[index] = new MdtDungeon(mapId, [.. enemies]);
            }

            return new MdtPart(dungeons);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("The MDT copy breaks off.", ex);
        }
    }

    private static MdtSpell Spell(int id, int bits) => new(
        id,
        (bits & Interruptible) != 0,
        [.. Enum.GetValues<DispelType>().Where(flag => flag != DispelType.None && (bits & (1 << (int)flag)) != 0)]);

    // How many records of at least this size follow: a count of more than would fit is a damaged one.
    private static int Count(BinaryReader reader, int recordSize)
    {
        var count = reader.ReadInt32();
        return count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / recordSize
            ? count
            : throw new InvalidDataException("The MDT copy breaks off.");
    }
}

/// <summary>What MDT says: which enemies of which dungeon cast which spell, and what each spell is flagged with.</summary>
internal sealed class MdtPart : GameDataPart
{
    private readonly ILookup<int, (int MapId, CastingNpc Npc, MdtSpell Spell)> _bySpell;
    private readonly HashSet<int> _mapIds;

    public MdtPart(IReadOnlyList<MdtDungeon> dungeons)
    {
        _bySpell = dungeons
            .SelectMany(dungeon => dungeon.Enemies.SelectMany(enemy =>
                enemy.Spells.Select(spell => (dungeon.MapId, Npc: new CastingNpc(enemy.Id, enemy.Name), Spell: spell))))
            .ToLookup(entry => entry.Spell.Id);
        _mapIds = [.. dungeons.Select(dungeon => dungeon.MapId).Where(mapId => mapId != 0)];
    }

    // MDT lists nearly everything, so its list alone flags no ability as dangerous: it provides none of the kinds.
    public override GameDataKinds Provides => GameDataKinds.None;

    public override GameSpell? Spell(int id) => null;

    public override EnemyAbilityDetails? EnemyAbility(int spellId, int mapId)
    {
        var listed = _bySpell[spellId].Where(entry => IsOf(entry.MapId, mapId)).ToList();
        return listed.Count == 0
            ? null
            : new EnemyAbilityDetails(
                listed.Any(entry => entry.Spell.IsInterruptible),
                [.. listed.SelectMany(entry => entry.Spell.Flags).Distinct().Order()],
                [.. listed.Select(entry => entry.Npc).Distinct()]);
    }

    public override IEnumerable<int> EnemySpells(int mapId) => _bySpell
        .Where(spell => spell.Any(entry => IsOf(entry.MapId, mapId)))
        .Select(spell => spell.Key);

    // Whether a dungeon's entry counts for a Run in the dungeon asked for: any does when MDT has none of that map id.
    private bool IsOf(int listed, int asked) => listed == asked || !_mapIds.Contains(asked);
}
