using System.Collections.Immutable;

namespace Runwind.Core.GameData.BossMods;

/// <summary>The copy of the boss mods the cache keeps: what each module warns of, and nothing else of theirs.</summary>
internal static class BossModCodec
{
    /// <summary>Changes with the layout, or with what goes into it: an older copy is then downloaded again.</summary>
    public const int Format = 1;

    private const int Magic = 0x314d4252; // "RBM1"

    public static byte[] Encode(IReadOnlyList<BossModule> modules)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(Magic);
        writer.Write(modules.Count);
        foreach (var module in modules)
        {
            Write(writer, module.Zones);
            Write(writer, module.Encounters);
            Write(writer, module.Options);
            Write(writer, module.Auras);
        }

        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">The bytes are no such copy.</exception>
    public static BossModPart Decode(byte[] copy)
    {
        using var input = new MemoryStream(copy, writable: false);
        using var reader = new BinaryReader(input);
        try
        {
            if (reader.ReadInt32() != Magic)
            {
                throw new InvalidDataException("These are not the modules of a boss-mod copy.");
            }

            var modules = new BossModule[Count(reader, 4 * sizeof(int))];
            for (var index = 0; index < modules.Length; index++)
            {
                modules[index] = new BossModule(Ids(reader), Ids(reader), Ids(reader), Ids(reader));
            }

            return new BossModPart([.. modules]);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("The boss-mod copy breaks off.", ex);
        }
    }

    private static void Write(BinaryWriter writer, ImmutableArray<int> ids)
    {
        writer.Write(ids.Length);
        foreach (var id in ids)
        {
            writer.Write(id);
        }
    }

    private static ImmutableArray<int> Ids(BinaryReader reader)
    {
        var ids = new int[Count(reader, sizeof(int))];
        for (var index = 0; index < ids.Length; index++)
        {
            ids[index] = reader.ReadInt32();
        }

        return [.. ids];
    }

    // How many records of at least this size follow: a count of more than would fit is a damaged one.
    private static int Count(BinaryReader reader, int recordSize)
    {
        var count = reader.ReadInt32();
        return count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / recordSize
            ? count
            : throw new InvalidDataException("The boss-mod copy breaks off.");
    }
}

/// <summary>What the boss mods say: which spells are warned of in which instance and encounter. It knows nothing of spells beyond that.</summary>
internal sealed class BossModPart(ImmutableArray<BossModule> modules) : GameDataPart
{
    // Modules that warn of nothing say nothing of which abilities are dangerous.
    public override GameDataKinds Provides =>
        modules.Any(module => !module.Options.IsEmpty || !module.Auras.IsEmpty) ? GameDataKinds.DangerFlags : GameDataKinds.None;

    public override GameSpell? Spell(int id) => null;

    public override IEnumerable<int> BossModSpells(int zone, IReadOnlySet<int> encounters) => modules
        .Where(module => (zone != 0 && module.Zones.Contains(zone)) || module.Encounters.Any(encounters.Contains))
        .SelectMany(module => module.Options.Concat(module.Auras))
        .Distinct();
}
