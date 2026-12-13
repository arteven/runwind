using Runwind.Core.Replay;
using Shouldly;

namespace Runwind.Core.Tests;

public sealed class CooldownThresholdTests
{
    [Fact]
    public void Settings_offers_15_s_30_s_1_1_5_2_and_3_minutes_and_30_s_is_the_default()
    {
        CooldownThreshold.Choices.Select(choice => choice.Length.TotalSeconds).ShouldBe([15, 30, 60, 90, 120, 180]);
        CooldownThreshold.Default.Length.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData(15, "15 s")]
    [InlineData(30, "30 s")]
    [InlineData(60, "1 min")]
    [InlineData(90, "1.5 min")]
    [InlineData(120, "2 min")]
    [InlineData(180, "3 min")]
    public void A_threshold_is_written_as_a_row_header_says_it(int seconds, string words) =>
        CooldownThreshold.FromSeconds(seconds)!.ToString().ShouldBe(words);

    [Theory]
    [InlineData(45)]
    [InlineData(0)]
    public void A_length_Settings_does_not_offer_is_no_choice(int seconds) => CooldownThreshold.FromSeconds(seconds).ShouldBeNull();

    [Fact]
    public void No_saved_length_is_no_choice() => CooldownThreshold.FromSeconds(null).ShouldBeNull();

    [Theory]
    [InlineData(29.9, false)]
    [InlineData(30, true)]
    [InlineData(180, true)]
    public void A_cooldown_at_or_over_the_threshold_reaches_it(double seconds, bool reaches) =>
        CooldownThreshold.Default.Reaches(TimeSpan.FromSeconds(seconds)).ShouldBe(reaches);
}
