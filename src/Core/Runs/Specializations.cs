using System.Collections.Frozen;

namespace Runwind.Core.Runs;

/// <summary>
/// The game's specialization ids, which a combat log's <c>COMBATANT_INFO</c> line gives for each player, and what follows
/// from one: the class, the spec's name and the role.
/// </summary>
/// <remarks>
/// A hand-kept table of ChrSpecialization rows (the id, class, name and role), not the game-data cache's DB2 download: a
/// recorded Run must read before any game data has been downloaded, and spec ids never change once the game has given them.
/// A new spec is a new row here. This is a decision for the owner to confirm (CODING_STANDARDS, "Assets and third-party data").
/// </remarks>
public static class Specializations
{
    private static readonly FrozenDictionary<int, Specialization> ById = new Specialization[]
    {
        new(250, "Death Knight", "Blood", PartyRole.Tank),
        new(251, "Death Knight", "Frost", PartyRole.Dps),
        new(252, "Death Knight", "Unholy", PartyRole.Dps),
        new(577, "Demon Hunter", "Havoc", PartyRole.Dps),
        new(581, "Demon Hunter", "Vengeance", PartyRole.Tank),
        new(1480, "Demon Hunter", "Devourer", PartyRole.Dps),
        new(102, "Druid", "Balance", PartyRole.Dps),
        new(103, "Druid", "Feral", PartyRole.Dps),
        new(104, "Druid", "Guardian", PartyRole.Tank),
        new(105, "Druid", "Restoration", PartyRole.Healer),
        new(1467, "Evoker", "Devastation", PartyRole.Dps),
        new(1468, "Evoker", "Preservation", PartyRole.Healer),
        new(1473, "Evoker", "Augmentation", PartyRole.Dps),
        new(253, "Hunter", "Beast Mastery", PartyRole.Dps),
        new(254, "Hunter", "Marksmanship", PartyRole.Dps),
        new(255, "Hunter", "Survival", PartyRole.Dps),
        new(62, "Mage", "Arcane", PartyRole.Dps),
        new(63, "Mage", "Fire", PartyRole.Dps),
        new(64, "Mage", "Frost", PartyRole.Dps),
        new(268, "Monk", "Brewmaster", PartyRole.Tank),
        new(269, "Monk", "Windwalker", PartyRole.Dps),
        new(270, "Monk", "Mistweaver", PartyRole.Healer),
        new(65, "Paladin", "Holy", PartyRole.Healer),
        new(66, "Paladin", "Protection", PartyRole.Tank),
        new(70, "Paladin", "Retribution", PartyRole.Dps),
        new(256, "Priest", "Discipline", PartyRole.Healer),
        new(257, "Priest", "Holy", PartyRole.Healer),
        new(258, "Priest", "Shadow", PartyRole.Dps),
        new(259, "Rogue", "Assassination", PartyRole.Dps),
        new(260, "Rogue", "Outlaw", PartyRole.Dps),
        new(261, "Rogue", "Subtlety", PartyRole.Dps),
        new(262, "Shaman", "Elemental", PartyRole.Dps),
        new(263, "Shaman", "Enhancement", PartyRole.Dps),
        new(264, "Shaman", "Restoration", PartyRole.Healer),
        new(265, "Warlock", "Affliction", PartyRole.Dps),
        new(266, "Warlock", "Demonology", PartyRole.Dps),
        new(267, "Warlock", "Destruction", PartyRole.Dps),
        new(71, "Warrior", "Arms", PartyRole.Dps),
        new(72, "Warrior", "Fury", PartyRole.Dps),
        new(73, "Warrior", "Protection", PartyRole.Tank),
    }.ToFrozenDictionary(spec => spec.Id);

    /// <summary>The specialization with this id, or null for an id this list doesn't know (a spec a later patch adds).</summary>
    public static Specialization? Find(int id) => ById.GetValueOrDefault(id);
}

/// <summary>One specialization: <paramref name="ClassName"/> is "Death Knight", <paramref name="Name"/> is "Blood".</summary>
public sealed record Specialization(int Id, string ClassName, string Name, PartyRole Role)
{
    /// <summary>The class as a lower-case, hyphenated slug ("death-knight").</summary>
    public string ClassSlug => ClassName.ToLowerInvariant().Replace(' ', '-');
}
