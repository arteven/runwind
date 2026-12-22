using System.Globalization;
using System.Text;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;

namespace Runwind.Testing;

/// <summary>
/// Hand-made DB2 tables for tests and design-data states, in the shape wago.tools serves them, holding what is said
/// of the spells of <see cref="SampleLogs"/>. The values are made up. Real excerpts are in
/// <see cref="FixtureGameData"/>.
/// </summary>
public static class SampleGameData
{
    public const int Smash = 9001;
    public const int Roar = 9002;
    public const int Hex = 9201;
    public const int Spores = 9202;
    public const int Riptide = 61295;
    public const int HealingWave = 77472;
    public const int WindShear = 57994;
    public const int SpiritLinkTotem = 98008;
    public const int Barkskin = 22812;
    public const int SurvivalInstincts = 61336;

    /// <summary>The debuff Bloodlust leaves: the one spell here that locks out Lust.</summary>
    public const int Sated = 57724;

    private static readonly Spell[] Spells =
    [
        new(Smash, "Crushing Smash", "Slams the ground in front of the caster, inflicting $s1 Physical damage and reducing movement speed by $s2% for $d.")
        {
            CastMs = 2000,
            DurationMs = 6000,
        },
        new(Roar, "Primal Roar", "Roars at all players, inflicting $s1 Nature damage.") { CastMs = 3000 },
        new(Hex, "Hex of Frailty", "Curses a player for $d.") { Aura = "Damage taken increased by $s2%.", DurationMs = 4000, Dispel = DispelType.Curse },
        new(Spores, "Toxic Spores", "Clouds a player in spores for $d.") { Aura = "Inflicting $s1 Nature damage every 2 sec.", DurationMs = 9000, Dispel = DispelType.Poison },
        new(Riptide, "Riptide", "Restorative waters wash over a friendly target, healing them for $s1 over $d.") { DurationMs = 18000, ChargeRecoveryMs = 6000, Charges = 2 },
        new(HealingWave, "Healing Wave", "An efficient wave of healing energy that restores $s1 of a friendly target's health.") { CastMs = 2000 },
        new(WindShear, "Wind Shear", "Disrupts the target's concentration, interrupting spellcasting for $d.") { DurationMs = 4000, CooldownMs = 12000 },
        new(SpiritLinkTotem, "Spirit Link Totem", "Summons a totem at the target location for $d, which redistributes health among all party and raid members within 10 yards.") { DurationMs = 6000, CooldownMs = 180_000 },
        new(Barkskin, "Barkskin", "Your skin becomes as tough as bark, reducing all damage you take by 20% for $d.") { DurationMs = 8000, CooldownMs = 60_000 },
        new(SurvivalInstincts, "Survival Instincts", "Reduces all damage you take by 50% for $d.") { DurationMs = 6000, ChargeRecoveryMs = 180_000, Charges = 2 },
        new(Sated, "Sated", "Cannot benefit from Bloodlust or other similar effects.") { DurationMs = 600_000, Label = Db2GameDataReader.LustLockoutLabel },
    ];

    /// <summary>The tables, by name.</summary>
    /// <param name="journal">The Encounter Journal's sections: a boss encounter, a spell and its flags. None unless given.</param>
    /// <param name="timeline">The boss timeline's rows: a spell, its severity and the encounter it is tied to, 0 for none. None unless given.</param>
    public static IReadOnlyDictionary<string, string> Db2(
        IReadOnlyList<(int Encounter, int Spell, int IconFlags)>? journal = null,
        IReadOnlyList<(int Spell, int Severity, int Encounter)>? timeline = null) =>
        Tables(Spells, journal ?? [], timeline ?? []);

    /// <summary>The tables with their columns and no spell in them: a whole download that knows nothing.</summary>
    public static IReadOnlyDictionary<string, string> Empty() => Tables([], [], []);

    /// <summary>The copy the cache would keep of <paramref name="tables"/>.</summary>
    public static GameDataCopy Copy(IReadOnlyDictionary<string, string> tables, string version, DateTimeOffset at)
    {
        var reader = new Db2GameDataReader(Db2Expectations.None);
        var read = reader.Read(new InMemoryGameDataFiles(tables)) as GameDataRead.Copy
            ?? throw new InvalidOperationException("The sample tables fail their own check.");
        return new GameDataCopy(new GameDataCopyInfo(version, reader.Format, at, at), read.Content);
    }

    private static Dictionary<string, string> Tables(
        IReadOnlyList<Spell> spells,
        IReadOnlyList<(int Encounter, int Spell, int IconFlags)> journal,
        IReadOnlyList<(int Spell, int Severity, int Encounter)> timeline)
    {
        var durations = spells.Where(spell => spell.DurationMs > 0).Select(spell => spell.DurationMs).Distinct().Order().ToList();
        var casts = spells.Where(spell => spell.CastMs > 0).Select(spell => spell.CastMs).Distinct().Order().ToList();
        var charged = spells.Where(spell => spell.Charges > 0).ToList();
        var encounters = journal.Select(section => section.Encounter).Distinct().Order().ToList();
        return new Dictionary<string, string>
        {
            ["SpellDispelType"] = Table("ID,Name_lang", ["1,Magic", "2,Curse", "3,Disease", "4,Poison", "9,Enrage", "11,Bleed"]),
            ["SpellName"] = Table("ID,Name_lang", spells.Select(spell => $"{spell.Id},{Quoted(spell.Name)}")),
            ["Spell"] = Table("ID,Description_lang,AuraDescription_lang", spells.Select(spell => $"{spell.Id},{Quoted(spell.Description)},{Quoted(spell.Aura)}")),
            ["SpellMisc"] = Table(
                "SpellID,DifficultyID,CastingTimeIndex,DurationIndex,SpellIconFileDataID",
                spells.Select(spell => $"{spell.Id},0,{casts.IndexOf(spell.CastMs) + 1},{durations.IndexOf(spell.DurationMs) + 1},0")),
            // Effect 1 is damage, so its number is never shown; effect 2 is a percentage.
            ["SpellEffect"] = Table(
                "SpellID,DifficultyID,EffectIndex,Effect,EffectAura,EffectBasePointsF,Coefficient,BonusCoefficientFromAP,EffectBonusCoefficient,EffectAuraPeriod,EffectRadiusIndex_0,EffectRadiusIndex_1,EffectAmplitude,EffectChainTargets",
                spells.SelectMany(spell => new[] { $"{spell.Id},0,0,2,0,7,0,0,0,0,0,0,0,0", $"{spell.Id},0,1,6,87,30,0,0,0,0,0,0,0,0" })),
            ["SpellCooldowns"] = Table("SpellID,DifficultyID,RecoveryTime,CategoryRecoveryTime", spells.Select(spell => $"{spell.Id},0,{Number(spell.CooldownMs)},0")),
            ["SpellCategories"] = Table(
                "SpellID,DifficultyID,DispelType,ChargeCategory",
                spells.Select(spell => $"{spell.Id},0,{Number((int)spell.Dispel)},{(spell.Charges > 0 ? Number(charged.IndexOf(spell) + 1) : "0")}")),
            ["SpellCategory"] = Table("ID,MaxCharges,ChargeRecoveryTime", charged.Select((spell, index) => $"{index + 1},{spell.Charges},{spell.ChargeRecoveryMs}")),
            ["SpellAuraOptions"] = Table("SpellID,DifficultyID,CumulativeAura,ProcCharges,ProcChance", []),
            ["SpellCastTimes"] = Table("ID,Base", casts.Select((milliseconds, index) => $"{index + 1},{milliseconds}")),
            ["SpellDuration"] = Table("ID,Duration", durations.Select((milliseconds, index) => $"{index + 1},{milliseconds}")),
            ["SpellRadius"] = Table("ID,Radius", []),
            // The journal numbers its encounters its own way.
            ["JournalEncounter"] = Table("ID,DungeonEncounterID", encounters.Select((encounter, index) => $"{index + 1},{encounter}")),
            ["JournalEncounterSection"] = Table(
                "ID,JournalEncounterID,SpellID,IconFlags",
                journal.Select((section, index) => $"{index + 1},{encounters.IndexOf(section.Encounter) + 1},{section.Spell},{section.IconFlags}")),
            ["EncounterEvent"] = Table(
                "ID,SpellID,Severity,DungeonEncounterID",
                timeline.Select((row, index) => $"{index + 1},{row.Spell},{row.Severity},{row.Encounter}")),
            ["SpellLabel"] = Table("ID,LabelID,SpellID", spells.Where(spell => spell.Label > 0).Select((spell, index) => $"{index + 1},{spell.Label},{spell.Id}")),
        };
    }

    private static string Table(string columns, IEnumerable<string> rows)
    {
        var table = new StringBuilder(columns).Append('\n');
        foreach (var row in rows)
        {
            table.Append(row).Append('\n');
        }

        return table.ToString();
    }

    private static string Quoted(string text) => $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record Spell(int Id, string Name, string Description)
    {
        public string Aura { get; init; } = string.Empty;

        public int CastMs { get; init; }

        public int DurationMs { get; init; }

        public int CooldownMs { get; init; }

        public int ChargeRecoveryMs { get; init; }

        public int Charges { get; init; }

        public DispelType Dispel { get; init; }

        public int Label { get; init; }
    }
}
