using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The forms a description template takes that the excerpts don't happen to hold, on small made-up tables.
public sealed class Db2DescriptionTemplateTests
{
    // Spell 1: effect 1 is 20, effect 2 is -3000, effect 3 is 12 damage, effect 4 is 1, effect 5 is zero. It lasts 90 s.
    [Theory]
    [InlineData("$s1% and $s2", "20% and 3000")]
    [InlineData("${$s2/-1000} sec, ${$m1*2}.1%", "3 sec, 40.0%")]
    [InlineData("$/1000;s2 sec and $*2;s1", "3 sec and 40")]
    [InlineData("${($s1+$2s1)/10}", "2.5")]
    [InlineData("$s3 damage, ${$s3*2} in all, $s5 more", "X damage, X in all, X more")]
    [InlineData("${$max($s1,1)} and ${1/0} and $<total> and $z9", "X and X and X and X")]
    [InlineData("for $d, or $2d", "for 1.5 min, or X")]
    [InlineData("$sw1, $MW, $2proccooldown sec, $/10;st1 and ${$maxcast*2}; $s1sec", "X, X, X sec, X and X; 20sec")]
    [InlineData("$ec2s1% more, $s336134s2 damage, ${$s1s2*2} in all", "X% more, X damage, X in all")]
    [InlineData("$s4 $ltarget:targets; and $s1 $ltarget:targets; with $ghis:her; aim", "1 target and 20 targets with his aim")]
    [InlineData("$?s123[talented][plain] $?a1[x]?a2[y][z] $?c3[only]end", "plain z end")]
    [InlineData("$?DIFF8|?DIFF23[in a key][elsewhere], $?!DIFF8[never][always]", "in a key, always")]
    [InlineData("$?a1[$?a2[a][b]][${$s1*2}]", "40")]
    [InlineData("$?DIFF99999999999999999999[no][yes]", "yes")]
    [InlineData("|cFF33AA11Green|r |C0033AA11also|R $s1 |4day:days;", "Green also 20 days")]
    [InlineData("$@spellname2: $@spelldesc2 $@spellicon2 by $@auracaster", "Other: Adds 5. by the caster")]
    [InlineData("First.\r\n\r\n  Second   line. ", "First.\nSecond line.")]
    public void A_template_is_filled_in(string template, string description) =>
        Spell(Tables(template)).Description.ShouldBe(description);

    [Fact]
    public void Descriptions_that_quote_one_another_come_to_an_end()
    {
        var spell = Spell(Tables("A $@spelldesc1"));

        spell.Description.ShouldStartWith("A A");
        spell.Description.Length.ShouldBeLessThan(40);
    }

    // Effect 31 is a share of the weapon's damage: its points are not what the game deals.
    [Fact]
    public void Weapon_percent_damage_is_an_amount() =>
        Spell(Tables("$s1 damage", effects: "1,0,0,31,0,120")).Description.ShouldBe("X damage");

    [Fact]
    public void The_row_a_Mythic_Keystone_is_played_on_is_the_one_read()
    {
        var tables = Tables("$s1", effects: "1,0,0,3,0,10\n1,23,0,3,0,23\n1,8,0,3,0,8\n1,2,0,3,0,2\n1,16,0,3,0,16");

        Spell(tables).Description.ShouldBe("8");
    }

    [Theory]
    [InlineData("SpellEffect", "SpellEffect has no EffectIndex column", "SpellID,DifficultyID\n")]
    [InlineData("SpellDispelType", "SpellDispelType has \"Curse\" as type 1, expected Magic", "ID,Name_lang\n1,Curse\n")]
    [InlineData("Spell", "Spell breaks off inside a quoted field", "ID,Description_lang,AuraDescription_lang\n1,\"half")]
    [InlineData("Spell", "Spell breaks off in row 1", "ID,Description_lang,AuraDescription_lang\n1,half")]
    [InlineData("SpellDuration", "SpellDuration has \"soon\" where a whole number belongs, in row 1", "ID,Duration\n1,soon\n")]
    [InlineData("SpellRadius", "there is no SpellRadius table", null)]
    [InlineData("SpellDuration", "SpellDuration has two Duration columns", "ID,Duration,Duration\n1,5\n")]
    public void A_download_that_is_not_as_it_should_be_says_on_what(string table, string reason, string? content)
    {
        var tables = new Dictionary<string, string>(Tables("$s1"));
        if (content is null)
        {
            tables.Remove(table);
        }
        else
        {
            tables[table] = content;
        }

        var read = new Db2GameDataReader(Db2Expectations.None).Read(new InMemoryGameDataFiles(tables));

        read.ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe(reason);
    }

    [Fact]
    public void A_table_with_too_few_rows_is_not_believed()
    {
        var reader = new Db2GameDataReader(new Db2Expectations(new Dictionary<string, int> { ["SpellEffect"] = 100 }));

        var read = reader.Read(new InMemoryGameDataFiles(Tables("$s1")));

        read.ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe("SpellEffect has 6 rows, expected at least 100");
    }

    [Fact]
    public void Names_come_from_Spell_when_there_is_no_table_of_names()
    {
        var tables = new Dictionary<string, string>(Tables("$@spellname2"))
        {
            ["Spell"] = "ID,Name_lang,Description_lang,AuraDescription_lang\n1,Main,$@spellname2,\n2,Merged,,\n",
        };
        tables.Remove("SpellName");

        Spell(tables).ShouldSatisfyAllConditions(
            spell => spell.Name.ShouldBe("Main"),
            spell => spell.Description.ShouldBe("Merged"));
    }

    [Theory]
    [InlineData("""{"wow":{"version":"12.1.7.71423"}}""", "12.1.7.71423")]
    [InlineData("""{"wow":{"version":"../../etc"}}""", null)]
    [InlineData("""{"wow_beta":{"version":"12.1.7.71423"}}""", null)]
    [InlineData("""[1]""", null)]
    [InlineData("<html>", null)]
    public void The_version_is_the_retail_build_the_release_names(string release, string? version) =>
        new Db2GameDataReader(Db2Expectations.None).VersionOf(System.Text.Encoding.UTF8.GetBytes(release)).ShouldBe(version);

    // Each effect row: SpellID, DifficultyID, EffectIndex, Effect, EffectAura, EffectBasePointsF.
    private static Dictionary<string, string> Tables(string template, string effects = "1,0,0,3,0,20\n1,0,1,3,0,-3000\n1,0,2,2,0,12\n1,0,3,3,0,1\n1,0,4,3,0,0\n2,0,0,3,0,5")
    {
        var rows = string.Concat(effects.Split('\n').Select(row => row + ",0,0,0,0,0,0,0,0\n"));
        return new Dictionary<string, string>
        {
            ["SpellDispelType"] = "ID,Name_lang\n1,Magic\n2,Curse\n3,Disease\n4,Poison\n9,Enrage\n11,Bleed\n",
            ["SpellName"] = "ID,Name_lang\n1,Main\n2,Other\n",
            ["Spell"] = $"ID,Description_lang,AuraDescription_lang\n1,\"{template}\",\n2,Adds $s1.,\n",
            ["SpellMisc"] = "SpellID,DifficultyID,CastingTimeIndex,DurationIndex,SpellIconFileDataID\n1,0,0,1,0\n",
            ["SpellEffect"] = "SpellID,DifficultyID,EffectIndex,Effect,EffectAura,EffectBasePointsF,Coefficient,BonusCoefficientFromAP,EffectBonusCoefficient,EffectAuraPeriod,EffectRadiusIndex_0,EffectRadiusIndex_1,EffectAmplitude,EffectChainTargets\n" + rows,
            ["SpellCooldowns"] = "SpellID,DifficultyID,RecoveryTime,CategoryRecoveryTime\n",
            ["SpellCategories"] = "SpellID,DifficultyID,DispelType,ChargeCategory\n",
            ["SpellCategory"] = "ID,MaxCharges,ChargeRecoveryTime\n",
            ["SpellAuraOptions"] = "SpellID,DifficultyID,CumulativeAura,ProcCharges,ProcChance\n",
            ["SpellCastTimes"] = "ID,Base\n",
            ["SpellDuration"] = "ID,Duration\n1,90000\n",
            ["SpellRadius"] = "ID,Radius\n",
            ["SpellLabel"] = "ID,LabelID,SpellID\n",
            ["JournalEncounter"] = "ID,DungeonEncounterID\n",
            ["JournalEncounterSection"] = "ID,JournalEncounterID,SpellID,IconFlags\n",
            ["EncounterEvent"] = "ID,SpellID,Severity,DungeonEncounterID\n",
        };
    }

    private static GameSpell Spell(IReadOnlyDictionary<string, string> tables)
    {
        var reader = new Db2GameDataReader(Db2Expectations.None);
        var copy = reader.Read(new InMemoryGameDataFiles(tables)).ShouldBeOfType<GameDataRead.Copy>();
        return reader.Load(copy.Content).Spell(1).ShouldNotBeNull();
    }
}
