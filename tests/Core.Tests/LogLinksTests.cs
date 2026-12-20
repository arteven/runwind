using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Shouldly;

namespace Runwind.Core.Tests;

public class LogLinksTests
{
    [Theory]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678", "aBcDeFgH12345678", null)]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678#fight=12", "aBcDeFgH12345678", 12)]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678#fight=12&type=damage-done&source=4", "aBcDeFgH12345678", 12)]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678?fight=7", "aBcDeFgH12345678", 7)]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678#fight=last", "aBcDeFgH12345678", null)]
    [InlineData("https://www.warcraftlogs.com/reports/aBcDeFgH12345678/", "aBcDeFgH12345678", null)]
    [InlineData("https://de.warcraftlogs.com/reports/aBcDeFgH12345678", "aBcDeFgH12345678", null)]
    [InlineData("warcraftlogs.com/reports/aBcDeFgH12345678#fight=3", "aBcDeFgH12345678", 3)]
    [InlineData("  http://WARCRAFTLOGS.com/reports/aBcDeFgH12345678  ", "aBcDeFgH12345678", null)]
    public void A_report_link_names_the_report_and_the_fight_when_it_has_one(string link, string code, int? fight)
    {
        LogLinks.TryParse(link, out var locator).ShouldBeTrue();

        locator.ShouldBe(new LogLocator.WarcraftLogs(code, fight));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("aBcDeFgH12345678")]
    [InlineData("https://example.com/reports/aBcDeFgH12345678")]
    [InlineData("https://evilwarcraftlogs.com/reports/aBcDeFgH12345678")]
    [InlineData("https://www.warcraftlogs.com/")]
    [InlineData("https://www.warcraftlogs.com/reports/")]
    [InlineData("https://www.warcraftlogs.com/guild/id/1")]
    [InlineData("https://www.warcraftlogs.com/reports/not%20a%20code")]
    [InlineData("ftp://www.warcraftlogs.com/reports/aBcDeFgH12345678")]
    [InlineData("https://raiderio.com/mythic-plus-runs/season-tww-3/100-24-den-of-nalorakk")]
    public void Anything_else_is_not_a_Log_link(string? text)
    {
        LogLinks.TryParse(text, out _).ShouldBeFalse();
    }

    [Fact]
    public async Task The_pasted_link_finder_finds_a_Log_from_a_link_and_nothing_from_other_text()
    {
        var finder = new PastedLinkLogFinder();
        var found = await finder.FindAsync(new LogSearch.PastedLink("https://www.warcraftlogs.com/reports/aBcDeFgH12345678#fight=2"), TestContext.Current.CancellationToken);
        var none = await finder.FindAsync(new LogSearch.PastedLink("hello"), TestContext.Current.CancellationToken);

        found.ShouldBe(new LogFindResult.Found(new LogLocator.WarcraftLogs("aBcDeFgH12345678", 2)));
        none.ShouldBeOfType<LogFindResult.NotFound>();
    }

    [Fact]
    public void A_search_nobody_handles_is_a_clear_error()
    {
        var registry = new LogRegistry([], [], new WarcraftLogsBudget(TimeProvider.System, NullLogger<WarcraftLogsBudget>.Instance), TimeProvider.System, NullLoggerFactory.Instance);

        Should.Throw<InvalidOperationException>(() => registry.FinderFor(new LogSearch.PastedLink("x"))).Message.ShouldContain("No Log finder");
        Should.Throw<InvalidOperationException>(() => registry.SourceFor(new LogLocator.WarcraftLogs("aBcDeFgH12345678", 1))).Message.ShouldContain("No Log source");
    }

    [Fact]
    public void A_Warcraft_Logs_Log_is_downloaded() =>
        LogRegistry.IsDownloaded(new LogLocator.WarcraftLogs("aBcDeFgH12345678", 1)).ShouldBeTrue();

    [Fact]
    public void A_character_page_escapes_a_name_with_letters_a_URL_cannot_hold()
    {
        var page = LogLinks.CharacterPage(new RunCharacter("Ærin", "eu", "twisting-nether"));

        page.AbsoluteUri.ShouldBe("https://www.warcraftlogs.com/character/eu/twisting-nether/%C3%86rin");
    }
}
