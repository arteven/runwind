using Runwind.Core.Tools;
using Shouldly;

namespace Runwind.Core.Tests;

public class ToolVersionTests
{
    [Theory]
    [InlineData("2026.12.06", new[] { 2026, 12, 6 })]
    [InlineData("2.9.8-rc.1", new[] { 2, 9, 8 })]
    [InlineData("  2.5 ", new[] { 2, 5 })]
    [InlineData("2025.11.12.232540", new[] { 2025, 11, 12, 232540 })]
    public void Dotted_numbers_are_read_and_the_rest_ignored(string text, int[] expected)
    {
        ToolVersion.TryParse(text).ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData(".5")]
    public void Anything_else_is_not_a_version(string text)
    {
        ToolVersion.TryParse(text).ShouldBeNull();
    }

    [Theory]
    [InlineData("2.9.8", "2.3.0", true)]
    [InlineData("2.3", "2.3.0", true)]
    [InlineData("2.2.99", "2.3.0", false)]
    [InlineData("2026.1.1", "2025.11.12", true)]
    [InlineData("1.99", "2.0", false)]
    [InlineData("2.3.0.1", "2.3.0", true)]
    public void A_version_is_at_least_a_minimum_when_it_is_not_older(string version, string minimum, bool expected)
    {
        ToolVersion.AtLeast(ToolVersion.TryParse(version)!, ToolVersion.TryParse(minimum)!).ShouldBe(expected);
    }
}
