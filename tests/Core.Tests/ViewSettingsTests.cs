using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class ViewSettingsTests
{
    [Fact]
    public void Settings_survive_a_round_trip_through_JSON()
    {
        var parsed = ViewSettings.TryParse(new ViewSettings("Debug").ToJson());

        parsed.ShouldBe(new ViewSettings("Debug"));
    }

    [Fact]
    public void Text_that_is_not_settings_JSON_is_not_settings()
    {
        ViewSettings.TryParse("not json"u8).ShouldBeNull();
        ViewSettings.TryParse(Encoding.UTF8.GetBytes("{\"logLevel\": 5}")).ShouldBeNull();
    }

    [Fact]
    public void Settings_carry_no_credentials()
    {
        Encoding.UTF8.GetString(new ViewSettings("Debug").ToJson()).ShouldNotContain("secret", Case.Insensitive);
    }

    [Fact]
    public void The_video_render_setting_survives_a_round_trip_and_is_optional()
    {
        ViewSettings.TryParse(new ViewSettings(VideoRender: "Software").ToJson())!.VideoRender.ShouldBe("Software");
        ViewSettings.TryParse("""{"logLevel":"Debug"}"""u8)!.VideoRender.ShouldBeNull();
    }

    [Fact]
    public void The_Near_death_threshold_survives_a_round_trip_and_is_optional()
    {
        ViewSettings.TryParse(new ViewSettings(NearDeathAt: 5).ToJson())!.NearDeathAt.ShouldBe(5);
        ViewSettings.TryParse("""{"logLevel":"Debug"}"""u8)!.NearDeathAt.ShouldBeNull();
    }

    [Fact]
    public async Task A_saved_threshold_Settings_does_not_offer_falls_back_to_the_default_with_a_warning()
    {
        var store = new InMemoryViewSettingsStore { Saved = new ViewSettings(NearDeathAt: 15) };
        var logger = new FakeLogger<ViewSettingsSession>();
        var session = new ViewSettingsSession(store, logger);

        await session.LoadAsync(TestContext.Current.CancellationToken);

        session.NearDeathAt.ShouldBe(NearDeathThreshold.Default);
        var warning = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain("15%");
    }

    [Theory]
    [InlineData("software", VideoRenderMode.Software)]
    [InlineData(" OpenGl ", VideoRenderMode.OpenGl)]
    [InlineData("opengl", VideoRenderMode.OpenGl)]
    [InlineData(null, VideoRenderModes.Default)]
    [InlineData("", VideoRenderModes.Default)]
    [InlineData("vulkan", VideoRenderModes.Default)]
    [InlineData("7", VideoRenderModes.Default)]
    public void The_render_mode_comes_from_the_setting_and_falls_back_to_the_default(string? setting, VideoRenderMode expected) =>
        VideoRenderModes.Resolve(setting).ShouldBe(expected);
}
