using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.ViewModels.Tests;

public class OutcomeDisplayTests
{
    [Theory]
    [InlineData(2, "+2")]
    [InlineData(null, "Timed")]
    public void A_Timed_Run_shows_its_upgrades_when_it_has_them(int? upgrades, string cell)
    {
        var outcome = new Outcome.Timed(upgrades);

        OutcomeDisplay.Cell(outcome).ShouldBe(cell);
        OutcomeDisplay.Name(outcome).ShouldBe("Timed");
        OutcomeDisplay.IsMuted(outcome).ShouldBeFalse();
        OutcomeDisplay.Tooltip(outcome).ShouldBeNull();
    }

    [Fact]
    public void Over_time_shows_as_Depleted_in_text_as_it_does_today()
    {
        OutcomeDisplay.Cell(new Outcome.OverTime()).ShouldBe("Depleted");
        OutcomeDisplay.IsMuted(new Outcome.OverTime()).ShouldBeTrue();
        OutcomeDisplay.Tooltip(new Outcome.OverTime()).ShouldBeNull();
    }

    [Fact]
    public void An_Abandoned_Run_shows_muted_text_with_no_tooltip()
    {
        OutcomeDisplay.Cell(new Outcome.Abandoned()).ShouldBe("Abandoned");
        OutcomeDisplay.IsMuted(new Outcome.Abandoned()).ShouldBeTrue();
        OutcomeDisplay.Tooltip(new Outcome.Abandoned()).ShouldBeNull();
    }

    [Theory]
    [InlineData(UnknownReason.LogWentSilent, "Unknown · the log went silent")]
    [InlineData(UnknownReason.GameClosed, "Unknown · the game closed")]
    [InlineData(UnknownReason.RecoveredAfterCrash, "Unknown · recovered after a crash")]
    public void An_Unknown_Run_shows_a_muted_question_mark_whose_tooltip_gives_the_reason(UnknownReason reason, string tooltip)
    {
        var outcome = new Outcome.Unknown(reason);

        OutcomeDisplay.Cell(outcome).ShouldBe("?");
        OutcomeDisplay.Name(outcome).ShouldBe("Unknown");
        OutcomeDisplay.IsMuted(outcome).ShouldBeTrue();
        OutcomeDisplay.Tooltip(outcome).ShouldBe(tooltip);
    }
}
