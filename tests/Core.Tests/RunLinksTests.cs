using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunLinksTests
{
    private static readonly RunOrigin Expected = new RunOrigin.RaiderIo("season-tww-2", 1234567);

    [Theory]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("https://www.raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("https://raider.io/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("https://www.raider.io/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("http://RAIDER.IO/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("  https://raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft  ")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft?ref=x#top")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/1234567")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/1234567/")]
    public void Both_link_forms_and_their_variants_name_the_same_Run(string link)
    {
        RunLinks.TryParse(link, out var origin).ShouldBeTrue();

        origin.ShouldBe(Expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello")]
    [InlineData("https://example.com/mythic-plus-runs/season-tww-2/1234567-12-darkflame-cleft")]
    [InlineData("https://raiderio.com.evil.example/mythic-plus-runs/season-tww-2/1234567-12-x")]
    [InlineData("https://raiderio.com/characters/us/area-52/Someone")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/abc-12-darkflame-cleft")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/0-12-x")]
    [InlineData("https://raiderio.com/mythic-plus-runs/Season_%20x/1234567-12-x")]
    [InlineData("ftp://raiderio.com/mythic-plus-runs/season-tww-2/1234567-12-x")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-2/99999999999999999999-12-x")]
    public void Anything_else_is_not_a_Run_link(string text)
    {
        RunLinks.TryParse(text, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_null_is_not_a_Run_link()
    {
        RunLinks.TryParse(null, out _).ShouldBeFalse();
    }
}
