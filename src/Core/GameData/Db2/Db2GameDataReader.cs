using System.Text.Json;
using System.Text.RegularExpressions;

namespace Runwind.Core.GameData.Db2;

/// <summary>
/// Reads the DB2 tables wago.tools serves as CSV into what is known of each spell: its name and
/// description, cooldown, cast time, dispel type and whether it locks out Lust; which spells the Encounter Journal warns of in
/// which boss encounter; and which the boss timeline rates High. Tables are read by column name, and a row of a difficulty
/// Mythic+ doesn't use, or a value of a kind that isn't known, is passed over.
/// </summary>
public sealed partial class Db2GameDataReader(Db2Expectations expected) : IGameDataReader
{
    // Mythic Keystone, then what the game falls back on for a spell that has no row of its own there
    // (Difficulty.FallbackDifficultyID): Mythic, Heroic, Normal, and the row for every difficulty.
    private static readonly int[] Difficulties = [8, 23, 2, 1, 0];

    // The effects and auras whose base points are an amount of health: damage, healing and absorbs.
    // What the game deals is worked out as it happens, so the number in the table is not it.
    private static readonly HashSet<int> AmountEffects = [2, 7, 9, 10, 17, 31, 58, 75, 121];
    private static readonly HashSet<int> AmountAuras = [3, 8, 15, 53, 69, 97, 162, 301];

    // The types the Debuffs row and the tooltips go by. The tables must still number them so.
    private static readonly (int Id, string Name)[] DispelTypes =
        [(1, "Magic"), (2, "Curse"), (3, "Disease"), (4, "Poison"), (9, "Enrage"), (11, "Bleed")];

    /// <summary>
    /// The <c>SpellLabel</c> the game gives the debuffs a Lust leaves, and nothing else: Sated, Exhaustion, Temporal
    /// Displacement, Insanity and Fatigued.
    /// </summary>
    public const int LustLockoutLabel = 933;

    // EncounterEvent.Severity: Low 0, Medium 1, High 2.
    private const int HighSeverity = 2;

    private const JournalFlags Warnings = JournalFlags.Healer | JournalFlags.Deadly | JournalFlags.Important;

    private const string Names = "SpellName";
    private const string IconFiles = "ManifestInterfaceData";

    public int Format => SpellTableCodec.Format;

    public IReadOnlyList<GameDataFileRequest> Files { get; } =
    [
        new("SpellDispelType", 400),
        // The game's 12.2 moves the names into Spell, so a download without this table may still be whole.
        new(Names, 11_000_000, Optional: true),
        new("Spell", 24_000_000),
        new("SpellMisc", 46_000_000),
        new("SpellEffect", 58_000_000),
        new("SpellCooldowns", 1_000_000),
        new("SpellCategories", 3_000_000),
        new("SpellCategory", 60_000),
        new("SpellAuraOptions", 1_100_000),
        // Only for the icons: a download without it is still whole.
        new(IconFiles, 9_400_000, Optional: true),
        new("SpellCastTimes", 4_000),
        new("SpellDuration", 9_000),
        new("SpellRadius", 6_000),
        new("SpellLabel", 2_500_000),
        new("JournalEncounter", 400_000),
        new("JournalEncounterSection", 3_200_000),
        new("EncounterEvent", 30_000),
    ];

    public bool Handles(GameDataSourceId source) => source == GameDataSourceId.Db2;

    public string? VersionOf(byte[] release)
    {
        try
        {
            using var document = JsonDocument.Parse(release);
            return document.RootElement.TryGetProperty("wow", out var retail)
                && retail.TryGetProperty("version", out var version)
                && version.GetString() is { } build
                && Build().IsMatch(build)
                    ? build
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public GameDataRead Read(IGameDataFiles files)
    {
        try
        {
            return new GameDataRead.Copy(SpellTableCodec.Encode(Spells(files), Journal(files), Timeline(files)));
        }
        catch (GameDataRejectedException ex)
        {
            return new GameDataRead.Rejected(ex.Message);
        }
    }

    public GameDataPart Load(byte[] copy) => SpellTableCodec.Decode(copy);

    private List<(int Id, GameSpell Spell)> Spells(IGameDataFiles files)
    {
        var templates = new SpellTemplates();
        CheckDispelTypes(files);

        var hasNameTable = ReadNames(files, templates);
        Table(files, "Spell", table =>
        {
            var (id, description, aura) = (table.Column("ID"), table.Column("Description_lang"), table.Column("AuraDescription_lang"));
            var name = hasNameTable ? -1 : table.Column("Name_lang");
            while (table.Read())
            {
                var spell = table.Integer(id);
                Keep(templates.Descriptions, spell, table.Field(description));
                Keep(templates.AuraDescriptions, spell, table.Field(aura));
                if (name >= 0)
                {
                    Keep(templates.Names, spell, table.Field(name));
                }
            }
        });

        var castTimes = Lookup(files, "SpellCastTimes", "Base");
        var durations = Lookup(files, "SpellDuration", "Duration");
        var radii = Radii(files);

        var iconFiles = IconFileNames(files);
        var icons = new Dictionary<int, IconName>();
        var casts = new Dictionary<int, int>();
        foreach (var (spell, (cast, duration, icon)) in ByDifficulty(files, "SpellMisc", ["CastingTimeIndex", "DurationIndex", "SpellIconFileDataID"], (table, columns) => (table.Integer(columns[0]), table.Integer(columns[1]), table.Integer(columns[2]))))
        {
            if (iconFiles.GetValueOrDefault(icon) is { } iconName)
            {
                icons[spell] = iconName;
            }

            if (castTimes.TryGetValue(cast, out var milliseconds) && milliseconds > 0)
            {
                casts[spell] = milliseconds;
            }

            if (durations.TryGetValue(duration, out var lasts))
            {
                templates.Durations[spell] = lasts;
            }
        }

        ReadEffects(files, templates, radii);
        ReadAuraOptions(files, templates);
        var cooldowns = ByDifficulty(files, "SpellCooldowns", ["RecoveryTime", "CategoryRecoveryTime"], (table, columns) => Math.Max(table.Integer(columns[0]), table.Integer(columns[1])));
        var categories = ByDifficulty(files, "SpellCategories", ["DispelType", "ChargeCategory"], (table, columns) => (Dispel: table.Integer(columns[0]), Charge: table.Integer(columns[1])));
        var charges = Charges(files);
        var lockouts = LustLockouts(files);

        var ids = new HashSet<int>(templates.Descriptions.Keys);
        ids.UnionWith(templates.AuraDescriptions.Keys);
        ids.UnionWith(cooldowns.Where(item => item.Value > 0).Select(item => item.Key));
        ids.UnionWith(casts.Keys);
        ids.UnionWith(lockouts);
        ids.UnionWith(categories.Where(item => item.Value.Dispel != 0 || charges.ContainsKey(item.Value.Charge)).Select(item => item.Key));

        var formatter = new SpellDescriptionFormatter(templates);
        var spells = new List<(int, GameSpell)>(ids.Count);
        foreach (var id in ids.Order())
        {
            var category = categories.GetValueOrDefault(id);

            // A spell with charges comes back a charge at a time: that is its cooldown, not its own short one.
            var cooldown = cooldowns.GetValueOrDefault(id);
            var count = 0;
            if (charges.TryGetValue(category.Charge, out var charge))
            {
                (cooldown, count) = (charge.Recovery, charge.Count);
            }

            spells.Add((id, new GameSpell(
                templates.Names.GetValueOrDefault(id, string.Empty),
                formatter.Description(id),
                formatter.AuraDescription(id),
                TimeSpan.FromMilliseconds(cooldown),
                count,
                TimeSpan.FromMilliseconds(casts.GetValueOrDefault(id)),
                Enum.IsDefined((DispelType)category.Dispel) ? (DispelType)category.Dispel : DispelType.None)
            {
                LocksOutLust = lockouts.Contains(id),
                Icon = icons.GetValueOrDefault(id),
            }));
        }

        return spells;
    }

    // The spells the journal warns of, by the boss encounter as the Log numbers it. A journal encounter is tied to one.
    private List<(int Encounter, JournalSpell Spell)> Journal(IGameDataFiles files)
    {
        var encounters = Lookup(files, "JournalEncounter", "DungeonEncounterID");
        var warned = new Dictionary<(int Encounter, int Spell), JournalFlags>();
        Table(files, "JournalEncounterSection", table =>
        {
            var (encounter, spell, icons) = (table.Column("JournalEncounterID"), table.Column("SpellID"), table.Column("IconFlags"));
            while (table.Read())
            {
                var flags = (JournalFlags)table.Integer(icons) & Warnings;
                var id = table.Integer(spell);
                if (flags != JournalFlags.None && id > 0 && encounters.GetValueOrDefault(table.Integer(encounter)) is > 0 and var dungeonEncounter)
                {
                    // One section per difficulty: the spell has the warnings of all of them.
                    warned[(dungeonEncounter, id)] = warned.GetValueOrDefault((dungeonEncounter, id)) | flags;
                }
            }
        });

        // Icons the game has renumbered would take every warning away without a word.
        return warned.Count >= expected.MinimumJournalSpells
            ? [.. warned.OrderBy(item => item.Key).Select(item => (item.Key.Encounter, new JournalSpell(item.Key.Spell, item.Value)))]
            : throw new GameDataRejectedException($"the Encounter Journal warns of {warned.Count} spells, expected at least {expected.MinimumJournalSpells}");
    }

    // A row tied to no encounter names its spell by an id the Log doesn't record, so it is left out.
    private List<int> Timeline(IGameDataFiles files)
    {
        var spells = new HashSet<int>();
        Table(files, "EncounterEvent", table =>
        {
            var (spell, severity, encounter) = (table.Column("SpellID"), table.Column("Severity"), table.Column("DungeonEncounterID"));
            while (table.Read())
            {
                if (table.Integer(severity) == HighSeverity && table.Integer(encounter) > 0 && table.Integer(spell) is > 0 and var id)
                {
                    spells.Add(id);
                }
            }
        });

        return spells.Count >= expected.MinimumTimelineSpells
            ? [.. spells.Order()]
            : throw new GameDataRejectedException($"EncounterEvent rates {spells.Count} spells High, expected at least {expected.MinimumTimelineSpells}");
    }

    // Opens a table, reads it and sees that it is as long as it should be.
    private void Table(IGameDataFiles files, string name, Action<CsvTable> read)
    {
        using var stream = files.Open(name) ?? throw new GameDataRejectedException($"there is no {name} table");
        using var table = new CsvTable(name, stream);
        read(table);
        if (expected.MinimumRows.TryGetValue(name, out var minimum) && table.Rows < minimum)
        {
            throw new GameDataRejectedException($"{name} has {table.Rows} rows, expected at least {minimum}");
        }
    }

    private void CheckDispelTypes(IGameDataFiles files)
    {
        var names = new Dictionary<int, string>();
        Table(files, "SpellDispelType", table =>
        {
            var (id, name) = (table.Column("ID"), table.Column("Name_lang"));
            while (table.Read())
            {
                names[table.Integer(id)] = table.Text(name);
            }
        });

        foreach (var (id, name) in DispelTypes)
        {
            if (names.GetValueOrDefault(id) is var found && !string.Equals(found, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new GameDataRejectedException($"SpellDispelType has \"{found}\" as type {id}, expected {name}");
            }
        }
    }

    // False when the download has no table of names of its own.
    private bool ReadNames(IGameDataFiles files, SpellTemplates templates)
    {
        using (var found = files.Open(Names))
        {
            if (found is null)
            {
                return false;
            }
        }

        Table(files, Names, table =>
        {
            var (id, name) = (table.Column("ID"), table.Column("Name_lang"));
            while (table.Read())
            {
                Keep(templates.Names, table.Integer(id), table.Field(name));
            }
        });
        return true;
    }

    // The icon each file id of the game's interface is, empty when the download has no table of them.
    private Dictionary<int, IconName> IconFileNames(IGameDataFiles files)
    {
        var names = new Dictionary<int, IconName>();
        using (var found = files.Open(IconFiles))
        {
            if (found is null)
            {
                return names;
            }
        }

        Table(files, IconFiles, table =>
        {
            var (id, name) = (table.Column("ID"), table.Column("FileName"));
            while (table.Read())
            {
                if (IconName.Of(table.Text(name)) is { } icon)
                {
                    names[table.Integer(id)] = icon;
                }
            }
        });
        return names;
    }

    private static void Keep(Dictionary<int, string> texts, int spell, ReadOnlySpan<char> text)
    {
        if (!text.IsEmpty)
        {
            texts[spell] = text.ToString();
        }
    }

    private Dictionary<int, int> Lookup(IGameDataFiles files, string name, string value)
    {
        var values = new Dictionary<int, int>();
        Table(files, name, table =>
        {
            var (id, column) = (table.Column("ID"), table.Column(value));
            while (table.Read())
            {
                values[table.Integer(id)] = table.Integer(column);
            }
        });
        return values;
    }

    private Dictionary<int, float> Radii(IGameDataFiles files)
    {
        var values = new Dictionary<int, float>();
        Table(files, "SpellRadius", table =>
        {
            var (id, radius) = (table.Column("ID"), table.Column("Radius"));
            while (table.Read())
            {
                values[table.Integer(id)] = (float)table.Number(radius);
            }
        });
        return values;
    }

    // One value per spell of a table with rows per difficulty: the row Mythic+ plays.
    private Dictionary<int, T> ByDifficulty<T>(IGameDataFiles files, string name, string[] columns, Func<CsvTable, int[], T> value)
    {
        var values = new Dictionary<int, (int Rank, T Value)>();
        Table(files, name, table =>
        {
            var (spell, difficulty) = (table.Column("SpellID"), table.Column("DifficultyID"));
            var at = columns.Select(table.Column).ToArray();
            while (table.Read())
            {
                var rank = Array.IndexOf(Difficulties, table.Integer(difficulty));
                if (rank < 0)
                {
                    continue;
                }

                var id = table.Integer(spell);
                if (!values.TryGetValue(id, out var kept) || rank < kept.Rank)
                {
                    values[id] = (rank, value(table, at));
                }
            }
        });
        return values.ToDictionary(item => item.Key, item => item.Value.Value);
    }

    private void ReadEffects(IGameDataFiles files, SpellTemplates templates, Dictionary<int, float> radii)
    {
        var ranks = new Dictionary<(int, int), int>();
        Table(files, "SpellEffect", table =>
        {
            var spell = table.Column("SpellID");
            var difficulty = table.Column("DifficultyID");
            var index = table.Column("EffectIndex");
            var effect = table.Column("Effect");
            var aura = table.Column("EffectAura");
            var points = table.Column("EffectBasePointsF");
            var coefficient = table.Column("Coefficient");
            var attackPower = table.Column("BonusCoefficientFromAP");
            var spellPower = table.Column("EffectBonusCoefficient");
            var period = table.Column("EffectAuraPeriod");
            var radius = table.Column("EffectRadiusIndex_0");
            var widest = table.Column("EffectRadiusIndex_1");
            var amplitude = table.Column("EffectAmplitude");
            var chain = table.Column("EffectChainTargets");
            while (table.Read())
            {
                var rank = Array.IndexOf(Difficulties, table.Integer(difficulty));
                if (rank < 0)
                {
                    continue;
                }

                // Numbered from 1, as a description's token numbers them.
                var key = (table.Integer(spell), table.Integer(index) + 1);
                if (ranks.TryGetValue(key, out var kept) && kept <= rank)
                {
                    continue;
                }

                ranks[key] = rank;
                var id = table.Integer(effect);
                var applied = table.Integer(aura);
                var reach = table.Integer(radius);
                templates.Effects[key] = new SpellEffect(
                    Points: (float)table.Number(points),
                    IsAmount: applied != 0 ? AmountAuras.Contains(applied) : AmountEffects.Contains(id),
                    IsScaled: table.Number(coefficient) != 0 || table.Number(attackPower) != 0 || (id == 3 && table.Number(spellPower) != 0),
                    PeriodMs: table.Integer(period),
                    Radius: radii.GetValueOrDefault(reach != 0 ? reach : table.Integer(widest)),
                    Amplitude: (float)table.Number(amplitude),
                    ChainTargets: table.Integer(chain));
            }
        });
    }

    private void ReadAuraOptions(IGameDataFiles files, SpellTemplates templates)
    {
        foreach (var (spell, (stacks, charges, chance)) in ByDifficulty(files, "SpellAuraOptions", ["CumulativeAura", "ProcCharges", "ProcChance"], (table, columns) => (table.Integer(columns[0]), table.Integer(columns[1]), table.Integer(columns[2]))))
        {
            templates.MaxStacks[spell] = stacks;
            templates.ProcCharges[spell] = charges;
            templates.ProcChances[spell] = chance;
        }
    }

    // The charge categories that bring a charge back over time, by id.
    private Dictionary<int, (int Recovery, int Count)> Charges(IGameDataFiles files)
    {
        var values = new Dictionary<int, (int, int)>();
        Table(files, "SpellCategory", table =>
        {
            var (id, count, recovery) = (table.Column("ID"), table.Column("MaxCharges"), table.Column("ChargeRecoveryTime"));
            while (table.Read())
            {
                if (table.Integer(recovery) is > 0 and var milliseconds)
                {
                    values[table.Integer(id)] = (milliseconds, table.Integer(count));
                }
            }
        });
        return values;
    }

    private HashSet<int> LustLockouts(IGameDataFiles files)
    {
        var spells = new HashSet<int>();
        Table(files, "SpellLabel", table =>
        {
            var (label, spell) = (table.Column("LabelID"), table.Column("SpellID"));
            while (table.Read())
            {
                if (table.Integer(label) == LustLockoutLabel)
                {
                    spells.Add(table.Integer(spell));
                }
            }
        });

        // A label the game has renumbered would take every Lust window away without a word.
        return spells.Count >= expected.MinimumLustLockouts
            ? spells
            : throw new GameDataRejectedException($"SpellLabel gives label {LustLockoutLabel} to {spells.Count} spells, expected at least {expected.MinimumLustLockouts}");
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+\.\d+$")]
    private static partial Regex Build();
}
