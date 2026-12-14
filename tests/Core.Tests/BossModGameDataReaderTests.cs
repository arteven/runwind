using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Core.GameData.BossMods;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The shapes a module takes, one rule each. The modules are hand-made: the addons' own are all rights reserved.
public sealed class BossModGameDataReaderTests
{
    private const int Zone = 2825;

    private readonly FakeLogger<BossModGameDataReader> _logger = new();

    private BossModGameDataReader Reader => new(BossModExpectations.None, _logger);

    private static InMemoryGameDataFiles Files(params string[] modules) => new(SampleBossMods.Files(modules));

    private GameDataPart Load(params string[] modules) =>
        Reader.Load(Reader.Read(Files(modules)).ShouldBeOfType<GameDataRead.Copy>().Content);

    private int[] Spells(string module, int zone = Zone, params int[] encounters) =>
        [.. Load(module).BossModSpells(zone, encounters.ToHashSet()).Order()];

    private static string Module(string body, string zone = "2825") =>
        $$"""
        local mod, CL = BigWigs:NewBoss("Sample", {{zone}})
        if not mod then return end
        {{body}}
        """;

    [Fact]
    public void An_aura_entry_names_one_spell_or_several()
    {
        var module = Module("""
            mod:SetAuraData({
                {101, header = 241816, dispel = "bleed", tip = CL.note:format(mod:SpellName(999))},
                {102, 103, sound = "alarm"},
                {104, header = mod:SpellName(999)},
            })
            """);

        Spells(module).ShouldBe([101, 102, 103, 104]);
    }

    [Fact]
    public void Options_are_spells_alone_or_first_in_a_table_and_nothing_else()
    {
        var module = Module("""
            local autotalk = mod:AddAutoTalkOption(true)
            function mod:GetOptions()
                return {
                    autotalk,
                    101, -- An ability
                    {102, "CASTBAR"},
                    "custom_on_something",
                    {"stages", "INFOBOX"},
                    -103, -- a journal section
                    {-104, "TANK"},
                }, {
                    [999] = "A header",
                }
            end
            """);

        Spells(module).ShouldBe([101, 102]);
    }

    [Fact]
    public void A_module_s_options_for_every_game_it_runs_on_count()
    {
        var module = Module("""
            if mod:Retail() then
                function mod:GetOptions()
                    if true then
                        return { 101 }
                    end
                end
            else
                function mod:GetOptions()
                    return { 102 }
                end
            end
            function mod:OnBossEnable()
                return { 999 }
            end
            """);

        Spells(module).ShouldBe([101, 102]);
    }

    [Fact]
    public void A_commented_line_says_nothing()
    {
        var module = Module("""
            -- mod:SetAuraData({ {901} })
            --[[
            function mod:GetOptions()
                return { 902 }
            end
            ]]
            mod:SetAuraData({
                {101, note = "a -- dash in a string"}, -- {903}
                -- {904},
                {102},
            })
            """);

        Spells(module).ShouldBe([101, 102]);
    }

    [Theory]
    [InlineData("2825", 2825)]
    [InlineData("{1762, 2825, -- a comment, with a comma\n 2859}", 2825)]
    [InlineData("{595, 2849}, 613", 2849)]
    [InlineData("UnitFactionGroup(\"player\") == \"Horde\" and 1043 or 369", 369)]
    public void A_module_is_of_every_zone_it_names(string zone, int asked)
    {
        Spells(Module("mod:SetAuraData({ {101} })", zone), asked).ShouldBe([101]);
    }

    [Theory]
    [InlineData("-2413, 2829", 2413)] // a world boss's map
    [InlineData("2825, 2778", 2778)] // the journal's number for the boss is no zone
    [InlineData("2825", 0)] // a Log with no zone
    public void A_module_is_of_no_other_zone(string zone, int asked)
    {
        Spells(Module("mod:SetAuraData({ {101} })", zone), asked).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("3209", 3209)]
    [InlineData("{2051, 2052}", 2052)]
    [InlineData("mod:Classic(639, 1920)", 1920)]
    public void A_boss_module_is_of_every_encounter_it_names(string ids, int encounter)
    {
        var module = Module($"mod:SetEncounterID({ids})\nmod:SetAuraData({{ {{101}} }})");

        Spells(module, zone: 1, encounter).ShouldBe([101]);
    }

    [Fact]
    public void Each_module_of_a_file_is_its_own()
    {
        var file = Module("mod:SetAuraData({ {101} })") + "\n" + Module("mod:SetAuraData({ {102} })", "1762");

        Spells(file).ShouldBe([101]);
        Spells(file, 1762).ShouldBe([102]);
    }

    [Fact]
    public void Every_Lua_file_is_read_wherever_it_is()
    {
        var files = new InMemoryGameDataFiles(new Dictionary<string, string>
        {
            ["BigWigs/BigWigs_Somewhere/New/Folder/Boss.LUA"] = Module("mod:SetAuraData({ {101} })"),
            ["LittleWigs/Loose.lua"] = Module("mod:SetAuraData({ {102} })"),
            ["LittleWigs/LittleWigs.toc"] = Module("mod:SetAuraData({ {999} })"),
        });

        var part = Reader.Load(Reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);

        part.BossModSpells(Zone, new HashSet<int>()).Order().ShouldBe([101, 102]);
    }

    [Fact]
    public void A_list_that_breaks_off_is_left_out_and_noted_and_the_rest_is_read()
    {
        var broken = Module("mod:SetAuraData({ {101},");

        var part = Load(broken, Module("mod:SetAuraData({ {102} })"));

        part.BossModSpells(Zone, new HashSet<int>()).ShouldBe([102]);
        var warning = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldBe("1 lists of the boss mods' modules couldn't be read and were left out");
    }

    [Fact]
    public void A_part_with_no_warning_tells_nothing_of_which_abilities_are_dangerous()
    {
        Load(Module("")).Provides.ShouldBe(GameDataKinds.None);
        Load(Module("mod:SetAuraData({ {101} })")).Provides.ShouldBe(GameDataKinds.DangerFlags);
    }

    [Theory]
    [InlineData(2, 0, 0, "only 1 modules, expected at least 2")]
    [InlineData(1, 1, 0, "no modules with options")]
    [InlineData(1, 0, 1, "no SetAuraData records")]
    public void A_download_with_less_than_an_addon_holds_is_refused(int modules, int options, int auras, string reason)
    {
        var reader = new BossModGameDataReader(new BossModExpectations(modules, options, auras), _logger);

        reader.Read(Files(Module(""))).ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe(reason);
    }

    [Fact]
    public void A_damaged_copy_is_no_copy()
    {
        var copy = Reader.Read(Files(Module("mod:SetAuraData({ {101} })"))).ShouldBeOfType<GameDataRead.Copy>().Content;

        Should.Throw<InvalidDataException>(() => Reader.Load(copy[..^2]));
        Should.Throw<InvalidDataException>(() => Reader.Load([1, 2, 3, 4, 5]));
    }

    [Fact]
    public void The_version_is_that_of_both_releases_zips()
    {
        var release = """
            [{"tag_name":"v430.1","assets":[{"name":"release.json"},{"name":"BigWigs-v430.1.zip"}]},
             {"tag_name":"v12.1.31","assets":[{"name":"LittleWigs-v12.1.31.zip"}]}]
            """u8.ToArray();

        var version = Reader.VersionOf(release);

        version.ShouldBe("v430.1 / v12.1.31");
        BossModGameDataReader.AssetsOf(version!).Select(asset => asset.FileName).ShouldBe(["BigWigs-v430.1.zip", "LittleWigs-v12.1.31.zip"]);
    }

    [Theory]
    [InlineData("""{"assets":[]}""")]
    [InlineData("""[{"assets":[{"name":"BigWigs-v1.zip"}]}]""")]
    [InlineData("""[{"assets":[{"name":"BigWigs-v1.zip"}]},{"assets":[{"name":"release.json"}]}]""")]
    [InlineData("not json")]
    public void A_release_without_both_zips_names_no_version(string release)
    {
        Reader.VersionOf(System.Text.Encoding.UTF8.GetBytes(release)).ShouldBeNull();
    }
}
