using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The Encounter Journal and the boss timeline, read from the committed excerpts of Den of Nalorakk's rows.
public sealed class Db2DangerTableTests
{
    private static GameDataPart Load()
    {
        var reader = new Db2GameDataReader(Db2Expectations.None);
        using var files = FixtureGameData.Db2();
        return reader.Load(reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);
    }

    [Theory]
    [InlineData(3207, 1234681, JournalFlags.Healer)] // Ravenous Bellow
    [InlineData(3207, 1235072, JournalFlags.Important)] // one section per difficulty
    [InlineData(3208, 1235548, JournalFlags.Healer)] // Glacial Torment, which is Magic too
    [InlineData(3208, 1235656, JournalFlags.Important)] // Frozen Tempest
    [InlineData(3209, 1297792, JournalFlags.Healer)] // Overwhelming Onslaught, a Mythic icon beside it
    [InlineData(3209, 1243002, JournalFlags.Important)] // Fury of the War God
    public void A_boss_s_spell_has_the_warnings_of_its_journal_sections(int encounter, int spell, JournalFlags flags)
    {
        Load().JournalSpells(encounter).ShouldContain(new JournalSpell(spell, flags));
    }

    [Theory]
    [InlineData(1234846)] // Poison only
    [InlineData(1235829)] // Interruptible only
    [InlineData(1242860)] // no icon
    [InlineData(1297797)] // Tank only
    public void A_spell_with_no_warning_icon_is_not_warned_of(int spell)
    {
        var part = Load();

        ((int[])[3207, 3208, 3209]).SelectMany(part.JournalSpells).ShouldNotContain(warned => warned.SpellId == spell);
    }

    [Fact]
    public void The_boss_timeline_holds_the_High_rows_of_an_encounter_and_no_other()
    {
        // Frozen Tempest, Spoiled Supplies and Fury of the War God. Not Echoing Maul (Medium), nor the dungeon's High
        // rows tied to no encounter: Volatile Totem, Scavenge and Harsh Winds.
        Load().BossTimelineSpells.ShouldBe([1234233, 1235656, 1243011]);
    }

    [Theory]
    [InlineData("JournalEncounter", "ID\n", "JournalEncounter has no DungeonEncounterID column")]
    [InlineData("JournalEncounterSection", "ID,JournalEncounterID,SpellID\n", "JournalEncounterSection has no IconFlags column")]
    [InlineData("EncounterEvent", "ID,SpellID,DungeonEncounterID\n", "EncounterEvent has no Severity column")]
    public void A_table_without_its_columns_is_refused(string table, string content, string reason)
    {
        var tables = new Dictionary<string, string>(SampleGameData.Db2()) { [table] = content };

        Read(Db2Expectations.None, tables).ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe(reason);
    }

    [Fact]
    public void Tables_that_warn_of_too_few_spells_are_refused()
    {
        var tables = SampleGameData.Db2(journal: [(3209, 101, 16)], timeline: [(101, 2, 3209)]);

        Read(Db2Expectations.None with { MinimumJournalSpells = 2 }, tables).ShouldBeOfType<GameDataRead.Rejected>()
            .Reason.ShouldBe("the Encounter Journal warns of 1 spells, expected at least 2");
        Read(Db2Expectations.None with { MinimumTimelineSpells = 2 }, tables).ShouldBeOfType<GameDataRead.Rejected>()
            .Reason.ShouldBe("EncounterEvent rates 1 spells High, expected at least 2");
    }

    private static GameDataRead Read(Db2Expectations expected, IReadOnlyDictionary<string, string> tables) =>
        new Db2GameDataReader(expected).Read(new InMemoryGameDataFiles(tables));
}
