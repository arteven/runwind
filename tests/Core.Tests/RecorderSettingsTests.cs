using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RecorderSettingsTests
{
    private static readonly AppLocations Locations = AppLocations.Resolve(isWindows: false, _ => null, "/home/ada");
    private readonly InMemoryRecorderSettingsStore _store = new();
    private readonly FakeLogger<RecorderSettingsSession> _logger = new();

    private RecorderSettingsSession NewSession() => new(_store, Locations, _logger);

    [Fact]
    public void Settings_survive_a_round_trip_through_JSON()
    {
        var settings = new RecorderSettings(true, "/mnt/video", 8, 3, 12);

        RecorderSettings.TryParse(settings.ToJson()).ShouldBe(settings);
        RecorderSettings.TryParse("not json"u8).ShouldBeNull();
    }

    [Fact]
    public void The_default_recordings_folder_is_Videos_Runwind_under_home()
    {
        Locations.DefaultRecordingsDir.ShouldBe(Path.Combine("/home/ada", "Videos", "Runwind"));
    }

    [Fact]
    public async Task Nothing_saved_means_auto_record_off_the_default_folder_and_the_default_times()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        session.AutoRecord.ShouldBeFalse();
        session.RecordingsFolder.ShouldBe(Locations.DefaultRecordingsDir);
        session.Rules.ShouldBe(new RecordingRulesSettings());
    }

    [Fact]
    public async Task Every_setting_is_saved_and_a_new_session_over_the_same_store_has_it_back()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        (await session.SetAutoRecordAsync(true, CancellationToken.None)).ShouldBeTrue();
        (await session.SetRecordingsFolderAsync("/mnt/video", CancellationToken.None)).ShouldBeTrue();
        (await session.SetTailAsync(TimeSpan.FromSeconds(9), CancellationToken.None)).Saved.ShouldBeTrue();
        (await session.SetSilenceAsync(TimeSpan.FromMinutes(15), CancellationToken.None)).Saved.ShouldBeTrue();
        (await session.SetGraceAsync(TimeSpan.FromMinutes(4), CancellationToken.None)).Saved.ShouldBeTrue();

        var restarted = NewSession();
        await restarted.LoadAsync(CancellationToken.None);
        restarted.AutoRecord.ShouldBeTrue();
        restarted.RecordingsFolder.ShouldBe("/mnt/video");
        restarted.Rules.ShouldBe(new RecordingRulesSettings { Tail = TimeSpan.FromSeconds(9), Grace = TimeSpan.FromMinutes(4), Silence = TimeSpan.FromMinutes(15) });
    }

    [Fact]
    public async Task Characters_added_by_hand_are_saved_in_order_and_a_new_session_has_them_back()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        (await session.AddCharacterAsync("Pookiexo", CancellationToken.None)).ShouldBeTrue();
        (await session.AddCharacterAsync("Brannox", CancellationToken.None)).ShouldBeTrue();
        (await session.AddCharacterAsync("pookiexo", CancellationToken.None)).ShouldBeTrue();

        var restarted = NewSession();
        await restarted.LoadAsync(CancellationToken.None);
        restarted.AddedCharacters.ShouldBe(["Pookiexo", "Brannox"]);
        _store.Writes.Count.ShouldBe(2);
        RecorderSettings.TryParse(_store.Saved.ToJson())!.YourCharacters.ShouldBe(["Pookiexo", "Brannox"]);
    }

    [Fact]
    public async Task Blank_and_repeated_names_in_the_saved_file_are_dropped()
    {
        _store.Saved = new RecorderSettings(YourCharacters: ["Pookiexo", " ", "POOKIEXO", " Brannox "]);
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.AddedCharacters.ShouldBe(["Pookiexo", "Brannox"]);
    }

    [Fact]
    public async Task Choosing_the_default_folder_goes_back_to_following_the_default()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        await session.SetRecordingsFolderAsync("/mnt/video", CancellationToken.None);

        await session.SetRecordingsFolderAsync(Locations.DefaultRecordingsDir, CancellationToken.None);

        _store.Saved.RecordingsFolder.ShouldBeNull();
    }

    [Fact]
    public async Task A_setting_changed_raises_Changed()
    {
        var session = NewSession();
        var raised = 0;
        session.Changed += (_, _) => raised++;

        await session.SetAutoRecordAsync(true, CancellationToken.None);
        await session.SetAutoRecordAsync(true, CancellationToken.None);

        raised.ShouldBe(1);
    }

    [Fact]
    public async Task A_setting_that_cannot_be_saved_applies_and_says_so_and_the_next_save_writes_it()
    {
        var session = NewSession();
        _store.SaveFailure = new IOException("disk full");

        (await session.SetAutoRecordAsync(true, CancellationToken.None)).ShouldBeFalse();
        session.AutoRecord.ShouldBeTrue();

        _store.SaveFailure = null;
        (await session.SetTailAsync(TimeSpan.FromSeconds(7), CancellationToken.None)).Saved.ShouldBeTrue();
        _store.Saved.AutoRecord.ShouldBe(true);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error);
    }

    [Theory]
    [InlineData(-1, 2, 10)]
    [InlineData(61, 2, 10)]
    [InlineData(5, 0, 10)]
    [InlineData(5, 10, 10)]
    [InlineData(5, 11, 10)]
    public void Times_that_cannot_work_together_have_a_problem(int tailSeconds, int graceMinutes, int silenceMinutes)
    {
        var rules = new RecordingRulesSettings { Tail = TimeSpan.FromSeconds(tailSeconds), Grace = TimeSpan.FromMinutes(graceMinutes), Silence = TimeSpan.FromMinutes(silenceMinutes) };

        rules.Problem().ShouldNotBeNull();
    }

    [Fact]
    public void The_default_times_have_no_problem()
    {
        new RecordingRulesSettings().Problem().ShouldBeNull();
    }

    [Fact]
    public async Task A_refused_time_changes_nothing_and_saves_nothing()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        var change = await session.SetGraceAsync(TimeSpan.FromMinutes(10), CancellationToken.None);

        change.Problem.ShouldNotBeNull();
        session.Rules.Grace.ShouldBe(new RecordingRulesSettings().Grace);
        _store.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Saved_times_that_cannot_work_together_fall_back_to_the_defaults_with_a_warning()
    {
        _store.Saved = new RecorderSettings(GraceMinutes: 30, SilenceMinutes: 5);
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.Rules.ShouldBe(new RecordingRulesSettings());
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task A_saved_folder_that_is_not_a_full_path_falls_back_to_the_default()
    {
        _store.Saved = new RecorderSettings(RecordingsFolder: "relative/dir");
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.RecordingsFolder.ShouldBe(Locations.DefaultRecordingsDir);
    }

    [Fact]
    public async Task The_recorder_settings_are_not_in_the_view_settings_and_a_view_reset_leaves_them_be()
    {
        var recorder = NewSession();
        await recorder.SetAutoRecordAsync(true, CancellationToken.None);
        var viewStore = new InMemoryViewSettingsStore();
        var view = new ViewSettingsSession(viewStore, NullLogger<ViewSettingsSession>.Instance);

        await view.ResetAsync(CancellationToken.None);

        recorder.AutoRecord.ShouldBeTrue();
        _store.Saved.AutoRecord.ShouldBe(true);
        Locations.RecorderSettingsFile.ShouldNotBe(Locations.ViewSettingsFile);
        System.Text.Encoding.UTF8.GetString(viewStore.Saved.ToJson()).ShouldNotContain("autoRecord");
    }

    [Fact]
    public async Task The_WoW_logs_folder_is_none_until_chosen_and_is_kept_when_it_is()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        session.WowLogsFolder.ShouldBeNull();

        (await session.SetWowLogsFolderAsync("/mnt/wow/_retail_/Logs", CancellationToken.None)).ShouldBeTrue();

        session.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
        _store.Saved.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
        var next = NewSession();
        await next.LoadAsync(CancellationToken.None);
        next.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
    }

    [Fact]
    public async Task A_saved_WoW_logs_folder_that_is_not_a_full_path_is_ignored_with_a_warning()
    {
        _store.Saved = new RecorderSettings(WowLogsFolder: "Logs");
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.WowLogsFolder.ShouldBeNull();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("WoW logs folder is not a full path", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_size_cap_and_the_floor_start_at_100_and_10_GB_and_are_kept_when_changed()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        session.Storage.ShouldBe(new StorageLimits(100_000_000_000, 10_000_000_000));

        (await session.SetSizeCapAsync(250, CancellationToken.None)).ShouldBe(new SettingChange(null, true));
        (await session.SetFreeSpaceFloorAsync(20, CancellationToken.None)).ShouldBe(new SettingChange(null, true));

        session.Storage.ShouldBe(new StorageLimits(250_000_000_000, 20_000_000_000));
        _store.Saved.ShouldBe(new RecorderSettings(SizeCapGb: 250, FreeSpaceFloorGb: 20));
        var next = NewSession();
        await next.LoadAsync(CancellationToken.None);
        next.SizeCapGb.ShouldBe(250);
        next.FreeSpaceFloorGb.ShouldBe(20);
    }

    [Fact]
    public async Task Setting_the_defaults_back_clears_the_saved_choice()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        await session.SetSizeCapAsync(250, CancellationToken.None);

        await session.SetSizeCapAsync(100, CancellationToken.None);

        _store.Saved.SizeCapGb.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100_001)]
    public async Task A_size_cap_that_makes_no_sense_is_refused_and_nothing_changes(int gb)
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        var change = await session.SetSizeCapAsync(gb, CancellationToken.None);

        change.Problem.ShouldNotBeNull();
        session.SizeCapGb.ShouldBe(100);
        _store.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(100_001)]
    public async Task A_floor_under_the_2_GB_a_Recording_stops_at_is_refused(int gb)
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);

        var change = await session.SetFreeSpaceFloorAsync(gb, CancellationToken.None);

        change.Problem.ShouldNotBeNull();
        session.FreeSpaceFloorGb.ShouldBe(10);
    }

    [Fact]
    public async Task A_saved_cap_or_floor_that_cannot_be_used_is_ignored_with_a_warning()
    {
        _store.Saved = new RecorderSettings(SizeCapGb: 0, FreeSpaceFloorGb: 1);
        var session = NewSession();

        await session.LoadAsync(CancellationToken.None);

        session.Storage.ShouldBe(StorageLimits.Default);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("size cap", StringComparison.Ordinal));
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Message.Contains("floor", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Turning_Auto_record_on_for_the_first_time_is_announced_once()
    {
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        var announced = 0;
        session.AutoRecordFirstTurnedOn += (_, _) => announced++;

        await session.SetAutoRecordAsync(true, CancellationToken.None);
        await session.SetAutoRecordAsync(false, CancellationToken.None);
        await session.SetAutoRecordAsync(true, CancellationToken.None);

        announced.ShouldBe(1);
    }

    [Fact]
    public async Task Auto_record_already_chosen_in_an_earlier_run_is_not_a_first_time()
    {
        _store.Saved = new RecorderSettings(AutoRecord: false);
        var session = NewSession();
        await session.LoadAsync(CancellationToken.None);
        var announced = 0;
        session.AutoRecordFirstTurnedOn += (_, _) => announced++;

        await session.SetAutoRecordAsync(true, CancellationToken.None);

        announced.ShouldBe(0);
    }

    [Fact]
    public async Task A_folder_the_Recorder_found_from_another_thread_is_set_and_saved_on_the_thread_the_session_was_loaded_on()
    {
        var context = new RecordingContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        RecorderSettingsSession session;
        try
        {
            session = NewSession();
            await session.LoadAsync(CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var saved = await Task.Run(() => session.RememberWowLogsFolderAsync("/mnt/wow/_retail_/Logs", CancellationToken.None), CancellationToken.None);

        saved.ShouldBeTrue();
        context.Posted.ShouldBe(1);
        session.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
        _store.Saved.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
    }

    [Fact]
    public async Task A_folder_found_while_the_UI_thread_has_ended_gives_up_when_the_Recorder_is_stopped_instead_of_hanging_shutdown()
    {
        var context = new RecordingContext { RunsPosts = false };
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        RecorderSettingsSession session;
        try
        {
            session = NewSession();
            await session.LoadAsync(CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        using var stopping = new CancellationTokenSource();
        var remembering = Task.Run(() => session.RememberWowLogsFolderAsync("/mnt/wow/_retail_/Logs", stopping.Token), CancellationToken.None);
        await stopping.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await remembering.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_folder_found_while_the_UI_thread_has_ended_is_set_and_saved_on_the_Recorders_thread_after_a_short_wait()
    {
        var context = new RecordingContext { RunsPosts = false };
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        RecorderSettingsSession session;
        try
        {
            session = NewSession();
            await session.LoadAsync(CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        // Not cancellable, as the Recorder calls it: the stop of the Recorder waits on it.
        var saved = await Task.Run(() => session.RememberWowLogsFolderAsync("/mnt/wow/_retail_/Logs", CancellationToken.None), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        saved.ShouldBeTrue();
        session.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
        _store.Saved.WowLogsFolder.ShouldBe("/mnt/wow/_retail_/Logs");
    }

    // A context that runs what is posted to it at once, on the posting thread, and counts the posts.
    private sealed class RecordingContext : SynchronizationContext
    {
        public int Posted { get; private set; }

        public bool RunsPosts { get; init; } = true;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Posted++;
            if (RunsPosts)
            {
                d(state);
            }
        }
    }
}
