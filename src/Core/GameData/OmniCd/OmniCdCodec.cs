using System.Text;

namespace Runwind.Core.GameData.OmniCd;

/// <summary>The copy of the OmniCD list the cache keeps: the player abilities it lists, by every id they are asked by.</summary>
internal static class OmniCdCodec
{
    /// <summary>Changes with the layout, or with what goes into it: an older copy is then downloaded again.</summary>
    public const int Format = 3;

    private const int Magic = 0x31434f52; // "ROC1"

    // Auras the list doesn't name, each with the cast that leaves it. Spirit Link Totem is listed with its cast's id for a
    // buff, but what its totem puts on the party, and so what the Log's buffs carry, is another spell.
    private static readonly (int Cast, int Aura)[] UnlistedAuras = [(98008, 325174)];

    public static byte[] Encode(IReadOnlyList<PlayerAbility> abilities)
    {
        // What can be a cooldown claims its ids before anything else, so a spell the list has twice stays one. Within
        // each, a cast's id comes before any aura's, and the first of a list's spells that has it wins.
        var byId = new Dictionary<int, PlayerAbility>();
        foreach (var group in abilities.ToLookup(ability => ability.Category.CanBeCooldown()).OrderByDescending(group => group.Key))
        {
            foreach (var ability in group)
            {
                byId.TryAdd(ability.SpellId, ability);
            }

            foreach (var ability in group.Where(ability => ability.BuffId != 0))
            {
                byId.TryAdd(ability.BuffId, ability);
            }
        }

        foreach (var (cast, aura) in UnlistedAuras)
        {
            if (byId.TryGetValue(cast, out var ability))
            {
                byId.TryAdd(aura, ability);
            }
        }

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8);
        writer.Write(Magic);
        writer.Write(byId.Count);
        foreach (var (id, ability) in byId.OrderBy(item => item.Key))
        {
            writer.Write(id);
            writer.Write(ability.SpellId);
            writer.Write(ability.BuffId);
            writer.Write((byte)ability.Category);
            writer.Write((int)ability.Cooldown.TotalMilliseconds);
        }

        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">The bytes are no such copy.</exception>
    public static OmniCdPart Decode(byte[] copy)
    {
        using var input = new MemoryStream(copy, writable: false);
        using var reader = new BinaryReader(input, Encoding.UTF8);
        try
        {
            if (reader.ReadInt32() != Magic)
            {
                throw new InvalidDataException("These are not the abilities of an OmniCD copy.");
            }

            var count = reader.ReadInt32();
            const int record = (3 * sizeof(int)) + sizeof(byte) + sizeof(int);
            if (count < 0 || count > (copy.Length - input.Position) / record)
            {
                throw new InvalidDataException("The OmniCD copy breaks off.");
            }

            var abilities = new Dictionary<int, PlayerAbility>(count);
            for (var index = 0; index < count; index++)
            {
                var id = reader.ReadInt32();
                var (spell, buff, category, milliseconds) = (reader.ReadInt32(), reader.ReadInt32(), reader.ReadByte(), reader.ReadInt32());
                if (!Enum.IsDefined((AbilityCategory)category))
                {
                    throw new InvalidDataException("The OmniCD copy has a category that isn't known.");
                }

                abilities[id] = new PlayerAbility(spell, (AbilityCategory)category, TimeSpan.FromMilliseconds(milliseconds)) { BuffId = buff };
            }

            return new OmniCdPart(abilities);
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("The OmniCD copy breaks off.", ex);
        }
    }
}

/// <summary>What the OmniCD list says: what each ability is for, and how long it takes to come back. It knows nothing of spells beyond that.</summary>
internal sealed class OmniCdPart(Dictionary<int, PlayerAbility> abilities) : GameDataPart
{
    // A list with nothing in it says nothing of which abilities are cooldowns.
    public override GameDataKinds Provides => abilities.Count > 0 ? GameDataKinds.CooldownCategories : GameDataKinds.None;

    public override GameSpell? Spell(int id) => null;

    public override PlayerAbility? Ability(int id) => abilities.GetValueOrDefault(id);
}
