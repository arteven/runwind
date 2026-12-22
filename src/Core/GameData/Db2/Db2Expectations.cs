namespace Runwind.Core.GameData.Db2;

/// <summary>
/// How many rows each table must at least have for a download to be believed, and how many spells of the kinds that
/// are picked out by a number must be found. Columns and dispel type values are always checked.
/// </summary>
public sealed record Db2Expectations(IReadOnlyDictionary<string, int> MinimumRows)
{
    /// <summary>How many spells must carry the label of the debuffs a Lust leaves.</summary>
    public int MinimumLustLockouts { get; init; }

    /// <summary>How many spells the Encounter Journal must warn of.</summary>
    public int MinimumJournalSpells { get; init; }

    /// <summary>How many spells the boss timeline must rate High in an encounter.</summary>
    public int MinimumTimelineSpells { get; init; }

    /// <summary>No row counts: for excerpts of the tables.</summary>
    public static Db2Expectations None { get; } = new(new Dictionary<string, int>());

    /// <summary>About half of what retail had in December 2026.</summary>
    public static Db2Expectations Live { get; } = new(new Dictionary<string, int>
    {
        ["Spell"] = 200_000,
        ["SpellName"] = 200_000,
        ["SpellEffect"] = 300_000,
        ["SpellMisc"] = 200_000,
        ["ManifestInterfaceData"] = 70_000,
        ["SpellCooldowns"] = 15_000,
        ["SpellCategories"] = 40_000,
        ["SpellCategory"] = 500,
        ["SpellAuraOptions"] = 10_000,
        ["SpellCastTimes"] = 100,
        ["SpellDuration"] = 200,
        ["SpellRadius"] = 100,
        ["SpellLabel"] = 70_000,
        ["JournalEncounter"] = 500,
        ["JournalEncounterSection"] = 10_000,
        ["EncounterEvent"] = 400,
    })
    {
        MinimumLustLockouts = 4,
        MinimumJournalSpells = 1_000,
        MinimumTimelineSpells = 100,
    };
}
