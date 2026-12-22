using Runwind.Core.GameData;
using Shouldly;

namespace Runwind.Core.Tests;

public sealed class IconNameTests
{
    [Theory]
    [InlineData("spell_holy_flashheal.jpg", "spell_holy_flashheal")]
    [InlineData("Spell_Holy_FlashHeal.JPG", "spell_holy_flashheal")]
    [InlineData("ability_rogue_shuriken-storm.jpg", "ability_rogue_shuriken-storm")]
    [InlineData("8268563.jpg", "8268563")]
    [InlineData("Spell_Holy_FlashHeal.blp", "spell_holy_flashheal")] // the game's own name for it, as its tables have it
    [InlineData("Spell_druid_ironbark.BLP", "spell_druid_ironbark")]
    public void A_Log_s_file_name_names_an_icon_in_lower_case(string file, string name)
    {
        var icon = IconName.Of(file).ShouldNotBeNull();

        icon.Value.ShouldBe(name);
        icon.FileName.ShouldBe(name + ".jpg");
        icon.ShouldBe(IconName.Of(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".jpg")]
    [InlineData(".blp")]
    [InlineData("../credentials.jpg")]
    [InlineData("..")]
    [InlineData("a/b.jpg")]
    [InlineData("a\\b.jpg")]
    [InlineData("a?size=large.jpg")]
    public void What_is_no_plain_file_name_names_no_icon(string? file) => IconName.Of(file).ShouldBeNull();
}
