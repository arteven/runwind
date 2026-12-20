using System.Globalization;

namespace Runwind.Core.CombatLog;

/// <summary>How the combat log writes units: GUIDs and the flags that say whose a unit is.</summary>
internal static class Units
{
    public const string NoGuid = "0000000000000000";

    private const uint Mine = 0x1;
    private const uint Party = 0x2;
    private const uint Raid = 0x4;
    private const uint Friendly = 0x10;
    private const uint Hostile = 0x40;
    private const uint PlayerControlled = 0x100;
    private const uint PlayerType = 0x400;
    private const uint NpcType = 0x800;
    private const uint PetType = 0x1000;
    private const uint GuardianType = 0x2000;

    public static bool IsPlayer(string guid) => guid.StartsWith("Player-", StringComparison.Ordinal);

    public static bool IsPet(string guid) => guid.StartsWith("Pet-", StringComparison.Ordinal);

    public static bool IsCreature(string guid) =>
        guid.StartsWith("Creature-", StringComparison.Ordinal) || guid.StartsWith("Vehicle-", StringComparison.Ordinal);

    public static bool IsNone(string guid) => guid is NoGuid or "nil" or "";

    /// <summary>The game's id of the creature a <c>Creature-0-server-instance-zone-npc-spawn</c> GUID is, or 0.</summary>
    public static int NpcId(string guid)
    {
        var parts = guid.Split('-');
        return IsCreature(guid) && parts.Length > 5 && int.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
    }

    /// <summary>The realm id of a <c>Player-realm-id</c> GUID, or 0.</summary>
    public static int RealmId(string guid)
    {
        var parts = guid.Split('-');
        return IsPlayer(guid) && parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
    }

    public static uint Flags(string text) =>
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var flags)
            ? flags
            : 0;

    /// <summary>Mine, in the party or in the raid: not an outsider.</summary>
    public static bool InParty(uint flags) => (flags & (Mine | Party | Raid)) != 0;

    public static bool IsHostile(uint flags) => (flags & Hostile) != 0;

    /// <summary>A hostile creature of its own: not a player, and not another unit's pet or guardian (a totem, an add it summoned to fight beside it).</summary>
    public static bool IsHostileNpc(string guid, uint flags) =>
        IsCreature(guid) && IsHostile(flags) && (flags & NpcType) != 0 && (flags & (PetType | GuardianType)) == 0;

    /// <summary>The unit of the player whose game wrote the log: mine, friendly, player-controlled and a player (<c>0x511</c>).</summary>
    public static bool IsMine(uint flags) => (flags & (Mine | Friendly | PlayerControlled | PlayerType)) == (Mine | Friendly | PlayerControlled | PlayerType);

    /// <summary>The realm name in a player's <c>Name-Realm</c>, or empty when the line gives none.</summary>
    public static string Realm(string guid, string raw)
    {
        if (!IsPlayer(guid))
        {
            return string.Empty;
        }

        // Name-Realm, which a log may follow with a region (Name-Realm-EU).
        var parts = raw.Split('-');
        return parts.Length > 1 && parts[0].Length > 0 ? parts[1] : string.Empty;
    }

    /// <summary>A unit's name as the Replay knows it: a player's without their realm, and empty for no unit.</summary>
    public static string Name(string guid, string raw)
    {
        if (IsNone(guid) || raw == "nil")
        {
            return string.Empty;
        }

        if (IsPlayer(guid))
        {
            var dash = raw.IndexOf('-');
            return dash > 0 ? raw[..dash] : raw;
        }

        return raw;
    }
}
