using System.Text;

namespace Runwind.Core.GameData.Db2;

/// <summary>
/// The copy of the DB2 tables the cache keeps: one record per spell that has anything to say, its
/// length ahead of it, so loading is one pass that reads no text until a spell is asked for.
/// </summary>
internal static class SpellTableCodec
{
    /// <summary>Changes with the layout, or with what goes into it: an older copy is then downloaded again.</summary>
    public const int Format = 3;

    private const int Magic = 0x31505352; // "RSP1"

    public static byte[] Encode(IReadOnlyList<(int Id, GameSpell Spell)> spells)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8);
        writer.Write(Magic);
        writer.Write(spells.Count);
        foreach (var (id, spell) in spells)
        {
            writer.Write(id);
            var length = output.Position;
            writer.Write(0);
            writer.Write(spell.Name);
            writer.Write(spell.Description);
            writer.Write(spell.AuraDescription);
            writer.Write((int)spell.Cooldown.TotalMilliseconds);
            writer.Write(spell.Charges);
            writer.Write((int)spell.CastTime.TotalMilliseconds);
            writer.Write((int)spell.Dispel);
            writer.Write(spell.LocksOutLust);
            var end = output.Position;
            output.Position = length;
            writer.Write((int)(end - length - sizeof(int)));
            output.Position = end;
        }

        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">The bytes are no such copy.</exception>
    public static SpellTable Decode(byte[] copy)
    {
        using var input = new MemoryStream(copy, writable: false);
        using var reader = new BinaryReader(input, Encoding.UTF8);
        try
        {
            if (reader.ReadInt32() != Magic)
            {
                throw new InvalidDataException("These are not the spells of a game-data copy.");
            }

            var count = reader.ReadInt32();
            // Each record is at least its id and its length: a count of more than would fit is a damaged one.
            if (count < 0 || count > (copy.Length - input.Position) / (2 * sizeof(int)))
            {
                throw new InvalidDataException("The game-data copy breaks off.");
            }

            var records = new Dictionary<int, (int Start, int Length)>(count);
            for (var index = 0; index < count; index++)
            {
                var id = reader.ReadInt32();
                var length = reader.ReadInt32();
                var start = (int)input.Position;
                if (length < 0 || length > copy.Length - start)
                {
                    throw new InvalidDataException("The game-data copy breaks off.");
                }

                records[id] = (start, length);
                input.Position = start + length;
            }

            return new SpellTable(copy, records);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("The game-data copy breaks off.", ex);
        }
    }

    internal sealed class SpellTable(byte[] copy, Dictionary<int, (int Start, int Length)> records) : GameDataPart
    {
        public override GameDataKinds Provides => GameDataKinds.DispelTypes;

        public override GameSpell? Spell(int id)
        {
            if (!records.TryGetValue(id, out var record))
            {
                return null;
            }

            using var reader = new BinaryReader(new MemoryStream(copy, record.Start, record.Length, writable: false), Encoding.UTF8);
            return new GameSpell(
                reader.ReadString(),
                reader.ReadString(),
                reader.ReadString(),
                TimeSpan.FromMilliseconds(reader.ReadInt32()),
                reader.ReadInt32(),
                TimeSpan.FromMilliseconds(reader.ReadInt32()),
                (DispelType)reader.ReadInt32())
            {
                LocksOutLust = reader.ReadBoolean(),
            };
        }
    }
}
