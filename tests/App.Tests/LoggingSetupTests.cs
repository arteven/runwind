using Runwind.App.Logging;
using Serilog.Events;
using Shouldly;

namespace Runwind.App.Tests;

public sealed class LoggingSetupTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runwind-log-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void The_default_level_is_Information()
    {
        LoggingSetup.ResolveLevel(null, null).ShouldBe(LogEventLevel.Information);
    }

    [Fact]
    public void Debug_can_come_from_a_settings_value()
    {
        LoggingSetup.ResolveLevel(null, "Debug").ShouldBe(LogEventLevel.Debug);
    }

    [Fact]
    public void The_environment_variable_wins_over_the_settings_value()
    {
        LoggingSetup.ResolveLevel("Warning", "Debug").ShouldBe(LogEventLevel.Warning);
        LoggingSetup.ResolveLevel("debug", null).ShouldBe(LogEventLevel.Debug);
    }

    [Theory]
    [InlineData("loud")]
    [InlineData("")]
    [InlineData("42")]
    public void An_unrecognised_level_falls_back_to_the_next_source_then_to_Information(string junk)
    {
        LoggingSetup.ResolveLevel(junk, "Debug").ShouldBe(LogEventLevel.Debug);
        LoggingSetup.ResolveLevel(junk, junk).ShouldBe(LogEventLevel.Information);
    }

    [Fact]
    public void Logs_go_to_a_daily_file_and_Debug_stays_out_at_the_default_level()
    {
        var logger = LoggingSetup.CreateLogger(_folder, LogEventLevel.Information);
        logger.Information("something happened");
        logger.Debug("noise");
        (logger as IDisposable)!.Dispose();

        var file = Directory.GetFiles(_folder).ShouldHaveSingleItem();
        Path.GetFileName(file).ShouldMatch(@"^runwind-\d{8}\.log$");
        var text = File.ReadAllText(file);
        text.ShouldContain("something happened");
        text.ShouldNotContain("noise");
    }

    [Fact]
    public void Debug_shows_when_asked_for()
    {
        var logger = LoggingSetup.CreateLogger(_folder, LogEventLevel.Debug);
        logger.Debug("noise");
        (logger as IDisposable)!.Dispose();

        File.ReadAllText(Directory.GetFiles(_folder).Single()).ShouldContain("noise");
    }
}
