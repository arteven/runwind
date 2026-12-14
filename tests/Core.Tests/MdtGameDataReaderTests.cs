using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Mdt;
using Runwind.Testing;
using Shouldly;
using Enemy = Runwind.Testing.SampleMdt.Enemy;
using Spell = Runwind.Testing.SampleMdt.Spell;

namespace Runwind.Core.Tests;

// What the reader makes of MDT's files, where a Replay wouldn't show it.
public sealed class MdtGameDataReaderTests
{
    private const int Den = SampleMdt.DenOfNalorakk;

    private readonly FakeLogger<MdtGameDataReader> _logger = new();

    private MdtGameDataReader Reader(MdtExpectations? expected = null) => new(expected ?? MdtExpectations.None, _logger);

    private static string Dungeon(int mapId, params int[] spells) =>
        SampleMdt.Dungeon(mapId, new Enemy(1, "Keeper", [.. spells.Select(id => new Spell(id))]));

    private GameDataPart Load(params (string Path, string Lua)[] files)
    {
        var reader = Reader();
        var read = reader.Read(new InMemoryGameDataFiles(files.ToDictionary(file => file.Path, file => file.Lua)));
        return reader.Load(read.ShouldBeOfType<GameDataRead.Copy>().Content);
    }

    [Fact]
    public void Every_Lua_file_is_scanned_whatever_its_folder()
    {
        var part = Load(("MythicDungeonTools/Somewhere/Else/renamed.lua", Dungeon(Den, 101)), ("Other/top.lua", Dungeon(584, 102)));

        part.EnemySpells(Den).ShouldBe([101]);
        part.EnemySpells(584).ShouldBe([102]);
    }

    [Fact]
    public void A_table_that_cannot_be_read_is_left_out_with_a_warning_and_the_others_stay()
    {
        var part = Load(("broken.lua", "MDT.dungeonEnemies[dungeonIndex] = {\n  [1] = { [\"id\"] = 1,"), ("whole.lua", Dungeon(Den, 101)));

        part.EnemySpells(Den).ShouldBe([101]);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public void A_commented_out_table_and_an_empty_one_give_nothing()
    {
        var part = Load(("a.lua", "-- MDT.dungeonEnemies[dungeonIndex] = {\nMDT.dungeonEnemies[dungeonIndex] = {}\n"), ("b.lua", Dungeon(Den, 101)));

        part.EnemySpells(Den).ShouldBe([101]);
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public void A_current_dungeon_whose_enemies_cast_nothing_fails_the_check()
    {
        var files = new InMemoryGameDataFiles(SampleMdt.Files(Dungeon(Den, 101), Dungeon(584)));

        Reader(new MdtExpectations([Den, 584, 585], 0)).Read(files)
            .ShouldBe(new GameDataRead.Rejected("no enemy spells for dungeon map id 584, 585"));
    }

    [Fact]
    public void A_check_that_fails_beside_unreadable_tables_says_so()
    {
        var files = new InMemoryGameDataFiles(new Dictionary<string, string>
        {
            ["broken.lua"] = "MDT.dungeonEnemies[dungeonIndex] = {\n  [1] = { [\"id\"] = 1,",
            ["whole.lua"] = Dungeon(584, 101),
        });

        Reader(new MdtExpectations([Den], 0)).Read(files)
            .ShouldBe(new GameDataRead.Rejected("no enemy spells for dungeon map id 586 (tables that couldn't be read: 1)"));
    }

    [Fact]
    public void Too_few_spells_fail_the_check() =>
        Reader(new MdtExpectations([Den], 3)).Read(new InMemoryGameDataFiles(SampleMdt.Files(Dungeon(Den, 101, 102))))
            .ShouldBe(new GameDataRead.Rejected("only 2 enemy spells, expected at least 3"));

    [Fact]
    public void The_enemies_that_cast_a_spell_come_by_name()
    {
        var part = Load(("a.lua", SampleMdt.Dungeon(Den, new Enemy(1, "Swooper", new Spell(101)), new Enemy(2, "Keeper", new Spell(101)))));

        part.EnemyAbility(101, Den).ShouldNotBeNull().Casters.Select(npc => npc.Name).ShouldBe(["Keeper", "Swooper"]);
    }

    [Fact]
    public void A_damaged_copy_is_refused()
    {
        var copy = Reader().Read(new InMemoryGameDataFiles(SampleMdt.Files(Dungeon(Den, 101))))
            .ShouldBeOfType<GameDataRead.Copy>().Content;

        Should.Throw<InvalidDataException>(() => Reader().Load(copy[..^2]));
        Should.Throw<InvalidDataException>(() => Reader().Load([1, 2, 3, 4, 5]));
        Should.Throw<InvalidDataException>(() => Reader().Load([]));
    }

    [Theory]
    [InlineData("""{"tag_name":"6.3.35","assets":[{"name":"MythicDungeonTools-6.3.35.zip"},{"name":"release.json"}]}""", "6.3.35")]
    [InlineData("""{"tag_name":"6.3.35","assets":[{"name":"release.json"}]}""", null)]
    [InlineData("""{"tag_name":"../evil","assets":[{"name":"MythicDungeonTools-../evil.zip"}]}""", null)]
    [InlineData("""{"message":"Not Found"}""", null)]
    [InlineData("not json", null)]
    public void A_release_s_version_is_its_tag_when_it_holds_that_zip(string release, string? version) =>
        Reader().VersionOf(Encoding.UTF8.GetBytes(release)).ShouldBe(version);
}
