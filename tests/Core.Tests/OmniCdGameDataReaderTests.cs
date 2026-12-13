using System.Text;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Core.GameData.OmniCd;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// OmniCD's spell list: the committed excerpt is real records of the real file (tests/fixtures/gamedata/omnicd).
public sealed class OmniCdGameDataReaderTests
{
    private static readonly OmniCdGameDataReader Reader = new(OmniCdExpectations.None);

    private static GameDataRead Read(string list) =>
        Reader.Read(new InMemoryGameDataFiles(new Dictionary<string, string> { [OmniCdGameDataReader.ListFile] = list }));

    private static GameDataPart Part(string list) => Reader.Load(Read(list).ShouldBeOfType<GameDataRead.Copy>().Content);

    private static GameDataPart Excerpt() => Part(FixtureGameData.OmniCdList);

    private static PlayerAbility Ability(int id) => Excerpt().Ability(id).ShouldNotBeNull();

    [Theory]
    [InlineData(22812, AbilityCategory.Personal)] // Barkskin: defensive
    [InlineData(61336, AbilityCategory.Personal)] // Survival Instincts
    [InlineData(102342, AbilityCategory.External)] // Ironbark: externalDefensive
    [InlineData(33206, AbilityCategory.External)] // Pain Suppression
    [InlineData(5394, AbilityCategory.Healing)] // Healing Stream Totem: heal
    [InlineData(98008, AbilityCategory.Raid)] // Spirit Link Totem: raidDefensive
    [InlineData(97462, AbilityCategory.Raid)] // Rallying Cry
    public void An_ability_is_of_the_category_OmniCD_types_it_as(int spell, AbilityCategory category) =>
        Ability(spell).Category.ShouldBe(category);

    [Theory]
    [InlineData(57994, AbilityCategory.Interrupt)] // Wind Shear: interrupt
    [InlineData(77130, AbilityCategory.Dispel)] // Purify Spirit: dispel
    [InlineData(2825, AbilityCategory.Offensive)] // Bloodlust: offensive
    [InlineData(192058, AbilityCategory.Utility)] // Capacitor Totem: aoeCC, one of the many types with no name of their own here
    [InlineData(336126, AbilityCategory.Utility)] // A PvP trinket
    public void An_ability_that_is_no_cooldown_has_a_category_too(int spell, AbilityCategory category) =>
        Ability(spell).Category.ShouldBe(category);

    [Fact]
    public void A_spell_not_in_the_list_is_no_ability() => Excerpt().Ability(9999999).ShouldBeNull();

    [Theory]
    [InlineData("offensive", "heal")]
    [InlineData("heal", "offensive")]
    public void A_spell_listed_both_as_a_cooldown_and_as_something_else_is_the_cooldown(string first, string second)
    {
        var part = Part($$"""
            E.spell_db = { ["X"] = {
              { ["type"]="{{first}}",["duration"]=60,["spellID"]=1, },
              { ["type"]="{{second}}",["duration"]=60,["spellID"]=1, },
            }, }
            """);

        part.Ability(1).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Healing);
    }

    [Fact]
    public void A_tank_s_defensive_is_a_personal_one()
    {
        var part = Part("""
            E.spell_db = {
              ["DEATHKNIGHT"] = {
                { ["class"]="DEATHKNIGHT",["type"]="tankDefensive",["buff"]=55233,["name"]="Vampiric Blood",["duration"]=90,["spellID"]=55233, },
              },
            }
            """);

        part.Ability(55233).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Personal);
    }

    [Theory]
    [InlineData(102342, 90)]
    [InlineData(61336, 180)]
    [InlineData(5394, 30)]
    public void An_ability_has_the_cooldown_the_list_gives_in_seconds(int spell, int seconds) =>
        Ability(spell).Cooldown.ShouldBe(TimeSpan.FromSeconds(seconds));

    [Fact]
    public void A_cooldown_given_by_spec_is_the_default_one()
    {
        // Barkskin: 45 s for Guardian, 60 s otherwise.
        Ability(22812).Cooldown.ShouldBe(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void A_cooldown_by_spec_with_no_default_is_the_shortest()
    {
        var part = Part("""E.spell_db = { ["X"] = { { ["type"]="defensive",["duration"]={[104]=45,[105]=30},["spellID"]=1, }, }, }""");

        part.Ability(1).ShouldNotBeNull().Cooldown.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void An_ability_with_no_cooldown_has_none()
    {
        var part = Part("""E.spell_db = { ["X"] = { { ["type"]="heal",["spellID"]=1, }, { ["type"]="heal",["duration"]=E.HEALER_SPEC,["spellID"]=2, }, }, }""");

        part.Ability(1).ShouldNotBeNull().Cooldown.ShouldBe(TimeSpan.Zero);
        part.Ability(2).ShouldNotBeNull().Cooldown.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void The_aura_an_ability_leaves_is_asked_for_by_its_own_id_and_names_the_cast()
    {
        // Rallying Cry is cast as 97462 and leaves the buff 97463.
        var byCast = Ability(97462);
        var byAura = Ability(97463);

        byAura.ShouldBe(byCast);
        (byAura.SpellId, byAura.BuffId).ShouldBe((97462, 97463));
    }

    [Fact]
    public void An_aura_id_that_is_another_spell_s_cast_id_is_that_cast()
    {
        // Avenging Wrath (healing) is cast as 384376 and leaves 31884, which is itself an offensive spell's cast.
        var part = Part("""
            E.spell_db = { ["X"] = {
              { ["type"]="heal",["buff"]=5,["duration"]=60,["spellID"]=10, },
              { ["type"]="defensive",["buff"]=6,["duration"]=90,["spellID"]=5, },
            }, }
            """);

        part.Ability(5).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Personal);
        part.Ability(10).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Healing);
    }

    [Fact]
    public void A_record_broken_over_two_lines_and_a_comment_read_as_they_do_in_the_real_file()
    {
        // The excerpt has Avenging Wrath's healing record broken over two lines, and a comment among the PvP trinkets.
        Ability(384376).Category.ShouldBe(AbilityCategory.Healing);
    }

    [Fact]
    public void The_list_provides_cooldown_categories_and_nothing_of_any_single_spell()
    {
        var part = Excerpt();

        part.Provides.ShouldBe(GameDataKinds.CooldownCategories);
        part.Spell(22812).ShouldBeNull();
    }

    [Fact]
    public void A_list_with_no_spell_in_it_provides_nothing()
    {
        Part("E.spell_db = {\n}\n").Provides.ShouldBe(GameDataKinds.None);
    }

    [Fact]
    public void The_version_is_the_addon_s_not_the_mirror_s_daily_tag()
    {
        var release = Encoding.UTF8.GetBytes("""
            {"tag_name":"v2026.12.13.07.19","assets":[
              {"name":"omnicd-v2.8.35.1.-bc.zip"},{"name":"omnicd-v2.8.35.1.-classic.zip"},{"name":"omnicd-v2.8.35.1.zip"}]}
            """);

        Reader.VersionOf(release).ShouldBe("2.8.35.1");
        OmniCdGameDataReader.AssetName("2.8.35.1").ShouldBe("omnicd-v2.8.35.1.zip");
    }

    [Theory]
    [InlineData("""{"assets":[{"name":"omnicd-v2.8.35.1.-bc.zip"}]}""")]
    [InlineData("""{"assets":[]}""")]
    [InlineData("""{"tag_name":"v1"}""")]
    [InlineData("""{"assets":"none"}""")]
    [InlineData("""[1,2]""")]
    [InlineData("not json")]
    public void A_release_with_no_plain_zip_names_no_version(string release) => Reader.VersionOf(Encoding.UTF8.GetBytes(release)).ShouldBeNull();

    [Fact]
    public void The_copy_the_cache_keeps_reads_back_as_it_was_made()
    {
        var read = Read(FixtureGameData.OmniCdList).ShouldBeOfType<GameDataRead.Copy>();

        var again = Reader.Load(read.Content);

        again.Ability(5394).ShouldBe(Ability(5394));
    }

    [Fact]
    public void A_copy_that_is_not_one_is_refused_when_loaded()
    {
        Should.Throw<InvalidDataException>(() => Reader.Load([1, 2, 3, 4, 5, 6, 7, 8]));
        Should.Throw<InvalidDataException>(() => Reader.Load([]));

        // The real header and a count more records than the bytes hold.
        var copy = Read(FixtureGameData.OmniCdList).ShouldBeOfType<GameDataRead.Copy>().Content;
        Should.Throw<InvalidDataException>(() => Reader.Load(copy[..20]));
    }

    [Fact]
    public void A_download_with_no_list_file_is_refused_and_says_so()
    {
        var read = Reader.Read(new InMemoryGameDataFiles(new Dictionary<string, string>()));

        read.ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe("there is no Spells_Mainline file");
    }

    [Fact]
    public void A_file_with_no_spell_db_is_refused_and_says_so()
    {
        Read("local E = {}\nE.other = {}\n").ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe("the list holds no E.spell_db table");
    }

    [Theory]
    [InlineData("E.spell_db = { ['X'] = { { ['spellID']=1")]
    [InlineData("E.spell_db = { ['X'] = { { ['spellID']='unfinished")]
    public void A_file_that_breaks_off_is_refused(string list) => Read(list).ShouldBeOfType<GameDataRead.Rejected>();

    [Fact]
    public void A_file_that_nests_too_deep_is_refused()
    {
        var list = "E.spell_db = " + new string('{', 40) + new string('}', 40);

        Read(list).ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldContain("nests too deep");
    }

    [Fact]
    public void A_list_with_too_few_spells_fails_the_live_check_and_the_reason_says_how_few()
    {
        var live = new OmniCdGameDataReader(OmniCdExpectations.Live);

        var read = live.Read(new InMemoryGameDataFiles(FixtureGameData.OmniCd()));

        read.ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe("the list has 18 spells, expected at least 350");
    }

    [Fact]
    public void A_list_with_too_few_of_a_type_fails_the_check_and_names_the_type()
    {
        var reader = new OmniCdGameDataReader(new OmniCdExpectations(MinimumRecords: 2, MinimumOfEachType: 1));
        const string list = """E.spell_db = { ["X"] = { { ["type"]="heal",["spellID"]=1, }, { ["type"]="defensive",["spellID"]=2, }, }, }""";

        var read = reader.Read(new InMemoryGameDataFiles(new Dictionary<string, string> { [OmniCdGameDataReader.ListFile] = list }));

        // The types are checked in the order they are declared.
        read.ShouldBeOfType<GameDataRead.Rejected>().Reason.ShouldBe("the list has 0 spells of type tankDefensive, expected at least 1");
    }

    [Fact]
    public void A_type_it_does_not_know_is_utility_and_a_field_it_does_not_know_is_passed_over()
    {
        var part = Part("""
            E.spell_db = { ["X"] = {
              { ["type"]="somethingNew",["spellID"]=1,["fancy"]={1,2,{3}}, },
              { ["type"]="heal",["spellID"]=2,["fancy"]="yes",["mystery"]=SomeCall(1, "a,b"), },
            }, }
            """);

        part.Ability(1).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Utility);
        part.Ability(2).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Healing);
    }

    [Fact]
    public void A_record_with_no_usable_spell_id_is_passed_over()
    {
        var part = Part("""E.spell_db = { ["X"] = { { ["type"]="heal", }, { ["type"]="heal",["spellID"]=0, }, { ["type"]="heal",["spellID"]="abc", }, { ["type"]="heal",["spellID"]=7, }, }, }""");

        part.Ability(7).ShouldNotBeNull();
        part.Ability(0).ShouldBeNull();
    }

    [Fact]
    public void Of_two_records_for_one_spell_the_first_is_the_one()
    {
        var part = Part("""E.spell_db = { ["X"] = { { ["type"]="heal",["spellID"]=1,["duration"]=30, }, { ["type"]="defensive",["spellID"]=1,["duration"]=90, }, }, }""");

        part.Ability(1).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Healing);
    }

    [Fact]
    public void Strings_comments_and_other_spacing_of_a_list_read_the_same()
    {
        var part = Part("""
            -- a comment, and one with { braces }
            --[[ and a block
                 { ["type"]="heal",["spellID"]=99, }
            ]]
            E.spell_db={["X"]={{["type"]='heal',["name"]="Say \"hi\", } {",["spellID"]=3},{["type"]="heal";["spellID"]=4;};};}
            """);

        part.Ability(3).ShouldNotBeNull();
        part.Ability(4).ShouldNotBeNull();
        part.Ability(99).ShouldBeNull();
    }

    [Fact]
    public void The_reader_handles_only_the_OmniCD_source_and_asks_for_the_one_list_file()
    {
        Reader.Handles(GameDataSourceId.OmniCd).ShouldBeTrue();
        Reader.Handles(GameDataSourceId.Db2).ShouldBeFalse();
        Reader.Files.Select(file => file.Name).ShouldBe([OmniCdGameDataReader.ListFile]);
    }

    [Fact]
    public void The_catalog_takes_a_cooldown_from_the_game_s_tables_and_from_the_list_only_when_they_have_none()
    {
        // The tables say Barkskin takes 45 s, as it does with a talent; the list says 60 s. Healing Stream Totem they know nothing of.
        var catalog = new GameDataCatalog([new BarkskinTables(), Excerpt()]);

        catalog.CooldownOf(catalog.Ability(22812)!).ShouldBe(TimeSpan.FromSeconds(45));
        catalog.CooldownOf(catalog.Ability(5394)!).ShouldBe(TimeSpan.FromSeconds(30));
        catalog.Provides.ShouldBe(GameDataKinds.DispelTypes | GameDataKinds.CooldownCategories);
    }

    [Fact]
    public void A_tables_cooldown_of_none_is_no_cooldown_to_go_by()
    {
        var catalog = new GameDataCatalog([new BarkskinTables(cooldown: TimeSpan.Zero), Excerpt()]);

        catalog.CooldownOf(catalog.Ability(22812)!).ShouldBe(TimeSpan.FromSeconds(60));
    }

    private sealed class BarkskinTables(TimeSpan? cooldown = null) : GameDataPart
    {
        public override GameDataKinds Provides => GameDataKinds.DispelTypes;

        public override GameSpell? Spell(int id) =>
            id == 22812 ? new GameSpell("Barkskin", string.Empty, string.Empty, cooldown ?? TimeSpan.FromSeconds(45), 0, TimeSpan.Zero, DispelType.None) : null;
    }
}
