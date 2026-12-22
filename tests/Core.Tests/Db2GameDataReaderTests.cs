using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public sealed class Db2GameDataReaderTests
{
    private static readonly Db2GameDataReader Reader = new(Db2Expectations.None);

    [Theory]
    [InlineData(33206, "Reduces all damage taken by a friendly target by 40% for 8 sec. Castable while stunned.")]
    [InlineData(102342, "The target's skin becomes as tough as Ironwood, reducing damage taken by 20% for 12 sec.")]
    [InlineData(57994, "Disrupts the target's concentration with a burst of wind, interrupting spellcasting and preventing any spell in that school from being cast for 4 sec.")]
    [InlineData(77130, "Removes all Magic effects from a friendly target.")]
    [InlineData(1238801, "The totem drives players into an insatiable hunger, reducing their maximum health by 15% for 25 sec. This effect stacks.")]
    public void A_description_has_its_values_filled_in(int spell, string description) =>
        Spell(spell).Description.ShouldBe(description);

    // An amount scales with the caster's stats or the key level: whatever number the table holds is not it.
    [Theory]
    [InlineData(61295, "Restorative waters wash over a friendly target, healing them for X and an additional X over 18 sec.")]
    [InlineData(1235549, "The Sentinel of Winter assaults players with freezing temperatures, inflicting X Frost damage every 2 sec for 16 sec.")]
    public void An_amount_that_scales_is_never_shown_as_a_number(int spell, string description) =>
        Spell(spell).Description.ShouldBe(description);

    // A variable of more than one letter isn't one the tables settle, and none of it is left in the text.
    [Theory]
    [InlineData(974, "Protects the target with an earthen shield, increasing your healing on them by 20% and healing them for X when they take damage. This heal can only occur once every X sec. Maximum 9 charges.\nEarth Shield can only be placed on one target at a time. Only one Elemental Shield can be active on the Shaman.")]
    [InlineData(306870, "The caster imbues their weapon with the power of Lightning, striking their target for X Nature damage.\nThe strike leaves a charge of capacitance on the victim that remains for 20 sec.")]
    public void A_variable_that_is_not_known_is_replaced_whole(int spell, string description) =>
        Spell(spell).Description.ShouldBe(description);

    [Fact]
    public void A_description_that_is_another_spells_is_that_one()
    {
        Spell(1235548).Description.ShouldBe(Spell(1235549).Description);
    }

    [Fact]
    public void A_spells_name_is_put_where_the_description_asks_for_it()
    {
        var description = Spell(1235125).Description;

        description.ShouldStartWith("Gathering from his pile of meat, the Hoardmonger unlocks Hearty Bellow.\nThe Hoardmonger lets out a mighty roar, inflicting X Physical damage");
    }

    [Theory]
    [InlineData(33206, 180)] // A charge spell: the cooldown is its charge's recovery, not the 1.5 s of its own.
    [InlineData(102342, 90)]
    [InlineData(57994, 12)]
    [InlineData(740, 180)] // A category's cooldown, with none of its own.
    [InlineData(61295, 6)]
    [InlineData(5394, 30)]
    [InlineData(77472, 0)]
    public void A_spell_has_its_cooldown(int spell, int seconds) =>
        Spell(spell).Cooldown.ShouldBe(TimeSpan.FromSeconds(seconds));

    [Theory]
    [InlineData(77472, 2000)]
    [InlineData(48438, 1500)]
    [InlineData(57994, 0)]
    public void A_spell_has_its_cast_time(int spell, int milliseconds) =>
        Spell(spell).CastTime.ShouldBe(TimeSpan.FromMilliseconds(milliseconds));

    [Theory]
    [InlineData(1235549, DispelType.Magic)]
    [InlineData(1238801, DispelType.Curse)]
    [InlineData(1234846, DispelType.Poison)]
    [InlineData(1238439, DispelType.Bleed)]
    [InlineData(77472, DispelType.None)]
    public void A_spell_has_its_dispel_type(int spell, DispelType dispel) =>
        Spell(spell).Dispel.ShouldBe(dispel);

    // SpellMisc.SpellIconFileDataID, then ManifestInterfaceData's name for that file.
    [Theory]
    [InlineData(33206, "spell_holy_painsupression")]
    [InlineData(2825, "spell_nature_bloodlust")]
    [InlineData(102342, "spell_druid_ironbark")]
    public void A_spell_has_the_icon_its_file_id_names(int spell, string icon) =>
        Spell(spell).Icon.ShouldBe(IconName.Of(icon));

    [Fact]
    public void A_spell_whose_icon_file_the_manifest_does_not_list_has_no_icon()
    {
        var files = FixtureGameData.Db2Tables();
        files["ManifestInterfaceData"] = "ID,FilePath,FileName\n999,Interface\\ICONS\\,Other.blp\n";

        Load(new InMemoryGameDataFiles(files)).Spell(33206)!.Icon.ShouldBeNull();
    }

    [Fact]
    public void A_download_without_the_manifest_still_reads_and_gives_no_icons()
    {
        var files = FixtureGameData.Db2Tables();
        files.Remove("ManifestInterfaceData");

        Load(new InMemoryGameDataFiles(files)).Spell(33206)!.Icon.ShouldBeNull();
    }

    [Fact]
    public void The_catalog_names_a_spells_icon()
    {
        var catalog = new GameDataCatalog([Load(FixtureGameData.Db2())]);

        catalog.IconOf(33206).ShouldBe(IconName.Of("Spell_Holy_PainSupression.blp"));
        catalog.IconOf(999_999_999).ShouldBeNull();
    }

    [Fact]
    public void The_part_says_it_knows_dispel_types_and_knows_nothing_of_a_spell_the_tables_lack()
    {
        var part = Load(FixtureGameData.Db2());

        part.Provides.ShouldBe(GameDataKinds.DispelTypes | GameDataKinds.DangerFlags);
        part.Spell(999_999_999).ShouldBeNull();
        part.Spell(57994)!.Name.ShouldBe("Wind Shear");
    }

    // Sated, Exhaustion, Temporal Displacement, Insanity and both Fatigued: the family shares one SpellLabel.
    [Theory]
    [InlineData(57723)]
    [InlineData(57724)]
    [InlineData(80354)]
    [InlineData(95809)]
    [InlineData(160455)]
    [InlineData(264689)]
    [InlineData(390435)]
    public void The_debuffs_a_Lust_leaves_are_known_by_their_label(int spell) => Spell(spell).LocksOutLust.ShouldBeTrue();

    [Theory]
    [InlineData(2825)] // Bloodlust itself has labels too, others.
    [InlineData(57994)]
    public void No_other_spell_locks_out_Lust(int spell) => Spell(spell).LocksOutLust.ShouldBeFalse();

    [Fact]
    public void A_download_where_too_few_spells_carry_that_label_is_refused()
    {
        var reader = new Db2GameDataReader(Db2Expectations.None with { MinimumLustLockouts = 8 });

        reader.Read(FixtureGameData.Db2()).ShouldBeOfType<GameDataRead.Rejected>()
            .Reason.ShouldBe("SpellLabel gives label 933 to 7 spells, expected at least 8");
    }

    // The start of a copy, then a count of spells that cannot be.
    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(1)]
    public void A_copy_with_a_wrong_count_is_no_copy(int count)
    {
        byte[] copy = [.. "RSP1"u8, .. BitConverter.GetBytes(count)];

        Should.Throw<InvalidDataException>(() => Reader.Load(copy));
    }

    private static GameSpell Spell(int id) => Load(FixtureGameData.Db2()).Spell(id).ShouldNotBeNull();

    private static GameDataPart Load(IGameDataFiles files)
    {
        var copy = Reader.Read(files).ShouldBeOfType<GameDataRead.Copy>();
        return Reader.Load(copy.Content);
    }
}
