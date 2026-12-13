using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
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

    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hidden_rows_and_the_categories_off_are_kept_by_role_in_the_file_and_read_back()
    {
        var store = new InMemoryViewSettingsStore();
        var session = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());

        await session.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.Mana), hidden: true, Cancel);
        await session.SetRowHiddenAsync(PartyRole.Tank, new LaneRow(LaneRowKind.Cooldown, "Barkskin"), hidden: true, Cancel);
        await session.SetCastCategoryAsync(PartyRole.Dps, CastCategory.Offensive, shown: true, Cancel);

        var written = Encoding.UTF8.GetString(store.Saved.ToJson());
        written.ShouldContain("\"healer\"");
        written.ShouldContain("\"cooldown:Barkskin\"");
        written.ShouldContain("\"uncategorisedother\"");
        var reopened = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());
        await reopened.LoadAsync(Cancel);
        reopened.LaneFiltersOf(PartyRole.Healer).HiddenRows.ShouldBe([new LaneRow(LaneRowKind.Mana)]);
        reopened.LaneFiltersOf(PartyRole.Tank).HiddenRows.ShouldBe([new LaneRow(LaneRowKind.Cooldown, "Barkskin")]);
        reopened.LaneFiltersOf(PartyRole.Dps).CategoriesOff.ShouldBe([CastCategory.UncategorisedOther]);
        reopened.LaneFiltersOf(PartyRole.Healer).CategoriesOff.ShouldBe([CastCategory.Offensive, CastCategory.UncategorisedOther]);
    }

    [Fact]
    public async Task A_role_with_default_categories_and_no_hidden_rows_writes_nothing()
    {
        var store = new InMemoryViewSettingsStore();
        var session = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());
        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: false, Cancel);
        await session.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.Mana), hidden: true, Cancel);

        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: true, Cancel);
        await session.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.Mana), hidden: false, Cancel);

        store.Saved.HiddenRows.ShouldBeNull();
        store.Saved.CastCategoriesOff.ShouldBeNull();
    }

    [Fact]
    public async Task Saved_names_that_are_no_row_or_category_are_left_out_with_a_warning_and_the_rest_stand()
    {
        var store = new InMemoryViewSettingsStore
        {
            Saved = ViewSettings.TryParse(
                """
                {"hiddenRows":{"healer":["mana","nonsense","cooldown:","cooldown"],"wizard":["debuffs"]},
                 "castCategoriesOff":{"healer":["healing","nope",null]}}
                """u8)!,
        };
        var logger = new FakeLogger<ViewSettingsSession>();
        var session = new ViewSettingsSession(store, logger);

        await session.LoadAsync(Cancel);

        session.LaneFiltersOf(PartyRole.Healer).HiddenRows.ShouldBe([new LaneRow(LaneRowKind.Mana)]);
        session.LaneFiltersOf(PartyRole.Healer).CategoriesOff.ShouldBe([CastCategory.Healing]);
        session.LaneFiltersOf(PartyRole.Tank).ShouldBe(LaneFilters.Default);
        logger.Collector.GetSnapshot().Count(record => record.Level == LogLevel.Warning).ShouldBe(5);
    }

    [Fact]
    public async Task Resetting_the_categories_leaves_the_rows_and_resetting_the_rows_leaves_the_categories()
    {
        var session = new ViewSettingsSession(new InMemoryViewSettingsStore(), new FakeLogger<ViewSettingsSession>());
        await session.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.Mana), hidden: true, Cancel);
        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: false, Cancel);

        await session.ResetCastCategoriesAsync(PartyRole.Healer, Cancel);

        session.LaneFiltersOf(PartyRole.Healer).HasDefaultCategories.ShouldBeTrue();
        session.LaneFiltersOf(PartyRole.Healer).HiddenRows.ShouldBe([new LaneRow(LaneRowKind.Mana)]);

        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: false, Cancel);
        await session.ResetRowsAsync(PartyRole.Healer, Cancel);

        session.LaneFiltersOf(PartyRole.Healer).HiddenRows.ShouldBeEmpty();
        session.LaneFiltersOf(PartyRole.Healer).CategoriesOff.ShouldContain(CastCategory.Healing);
    }

    [Fact]
    public async Task A_choice_that_cannot_be_written_applies_and_is_written_by_the_next_save()
    {
        var store = new InMemoryViewSettingsStore { SaveFailure = new UnauthorizedAccessException("read-only") };
        var session = new ViewSettingsSession(store, new FakeLogger<ViewSettingsSession>());

        (await session.SetRowHiddenAsync(PartyRole.Healer, new LaneRow(LaneRowKind.Mana), hidden: true, Cancel)).ShouldBeFalse();

        session.LaneFiltersOf(PartyRole.Healer).Shows(new LaneRow(LaneRowKind.Mana)).ShouldBeFalse();
        store.SaveFailure = null;
        (await session.SetCastCategoryAsync(PartyRole.Dps, CastCategory.Offensive, shown: true, Cancel)).ShouldBeTrue();
        store.Saved.HiddenRows!["healer"].ShouldBe(["mana"]);
    }

    [Fact]
    public async Task A_change_raises_FiltersChanged_once_and_a_choice_that_changes_nothing_raises_none()
    {
        var session = new ViewSettingsSession(new InMemoryViewSettingsStore(), new FakeLogger<ViewSettingsSession>());
        var raised = 0;
        session.FiltersChanged += (_, _) => raised++;

        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: true, Cancel);
        await session.SetCastCategoryAsync(PartyRole.Healer, CastCategory.Healing, shown: false, Cancel);
        await session.ResetAsync(Cancel);

        raised.ShouldBe(2);
    }
}
