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

    [Fact]
    public void The_cooldown_threshold_survives_a_round_trip_and_is_optional()
    {
        ViewSettings.TryParse(new ViewSettings(CooldownFromSeconds: 90).ToJson())!.CooldownFromSeconds.ShouldBe(90);
        ViewSettings.TryParse("""{"logLevel":"Debug"}"""u8)!.CooldownFromSeconds.ShouldBeNull();
    }

    [Fact]
    public async Task A_saved_cooldown_threshold_Settings_does_not_offer_falls_back_to_the_default_with_a_warning()
    {
        var store = new InMemoryViewSettingsStore { Saved = new ViewSettings(CooldownFromSeconds: 45) };
        var logger = new FakeLogger<ViewSettingsSession>();
        var session = new ViewSettingsSession(store, logger);

        await session.LoadAsync(TestContext.Current.CancellationToken);

        session.CooldownFrom.ShouldBe(CooldownThreshold.Default);
        var warning = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain("45 s");
    }

    [Fact]
    public async Task A_new_cooldown_threshold_is_saved_and_tells_the_model_changed_and_a_reset_puts_it_back()
    {
        var store = new InMemoryViewSettingsStore();
        var session = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());
        var cancel = TestContext.Current.CancellationToken;
        var changes = 0;
        session.Changed += (_, _) => changes++;

        (await session.SetCooldownFromAsync(CooldownThreshold.FromSeconds(120)!, cancel)).ShouldBeTrue();

        session.CooldownFrom.Length.ShouldBe(TimeSpan.FromMinutes(2));
        store.Saved.CooldownFromSeconds.ShouldBe(120);
        changes.ShouldBe(1);

        // The same again changes nothing.
        await session.SetCooldownFromAsync(CooldownThreshold.FromSeconds(120)!, cancel);
        changes.ShouldBe(1);

        await session.ResetAsync(cancel);

        session.CooldownFrom.ShouldBe(CooldownThreshold.Default);
        store.Saved.CooldownFromSeconds.ShouldBeNull();
        changes.ShouldBe(2);
    }

    [Fact]
    public async Task A_saved_mouse_wheel_choice_that_is_not_one_falls_back_to_zooming_with_a_warning()
    {
        var store = new InMemoryViewSettingsStore { Saved = new ViewSettings(MouseWheel: "scrolls") };
        var logger = new FakeLogger<ViewSettingsSession>();
        var session = new ViewSettingsSession(store, logger);

        await session.LoadAsync(TestContext.Current.CancellationToken);

        session.MouseWheel.ShouldBe(MouseWheelMode.Zooms);
        var warning = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain("scrolls");
    }

    [Fact]
    public async Task A_zoom_span_overtaken_while_it_waits_to_be_saved_is_not_written()
    {
        var gate = new SemaphoreSlim(0);
        var store = new InMemoryViewSettingsStore { SaveGate = gate };
        var session = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());
        var cancel = TestContext.Current.CancellationToken;

        // The first is being written while two more turns of the wheel wait behind it.
        var first = session.SetZoomSpanAsync(TimeSpan.FromSeconds(60), cancel);
        var second = session.SetZoomSpanAsync(TimeSpan.FromSeconds(90), cancel);
        var third = session.SetZoomSpanAsync(TimeSpan.FromSeconds(120), cancel);
        gate.Release(3);

        (await Task.WhenAll(first, second, third)).ShouldBe([true, true, true]);
        store.Writes.Select(written => written.ZoomSpanMs).ShouldBe([60_000, 120_000]);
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
