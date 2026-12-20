using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// Zooming and panning the timeline: the keys, the wheel, the Run overview, and the span that is kept.
public partial class ReplayTests
{
    private static readonly TimeSpan Rounding = TimeSpan.FromMilliseconds(1);

    // A second Run with a Log of its own, so that two Replays can be opened.
    private async Task<ReplayViewModel> ReplayOfAnotherRunAsync(ShellViewModel shell, LibraryViewModel library)
    {
        _harness.LogSource.Add(SampleLogs.RunA(RunB.Dungeon, RunB.Level, (long)RunB.ClearTime.TotalMilliseconds) with { Code = "DesignReport0002" });
        library.Link = RunB.Link;
        library.LogLink = $"https://www.warcraftlogs.com/reports/DesignReport0002#fight={SampleLogs.RunAFight}";
        await library.OpenCommand.ExecuteAsync(null);
        library.Runs.Single(row => row.DungeonLevel.StartsWith(RunB.Dungeon, StringComparison.Ordinal)).OpenCommand.Execute(null);
        var replay = shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await replay.LoadTask;
        return replay;
    }

    // The app closed and opened again over the same files.
    private async Task<(ShellViewModel Shell, LibraryViewModel Library)> RestartAsync()
    {
        var library = _harness.Restart();
        var shell = new ShellViewModel(_session, library, _harness.NewSettings(_session), new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
        await shell.StartAsync(Cancel);
        return (shell, library);
    }

    private static LogTime Centre(ReplayViewModel replay) => replay.ViewStart + (replay.ViewSpan / 2);

    // How far across the view a time is, 0 at its left edge and 1 at its right.
    private static double Across(ReplayViewModel replay, LogTime time) => (time - replay.ViewStart) / replay.ViewSpan;

    private static TimeSpan WholeRunAndTwoPercent(ReplayViewModel replay) =>
        TimeSpan.FromMilliseconds(Math.Round(replay.Model!.End.Milliseconds * 1.02));

    [Fact]
    public async Task Zooming_in_stops_at_5_seconds_and_out_at_the_whole_Run_and_2_percent()
    {
        var replay = await ReplayOfRunAAsync();

        for (var press = 0; press < 30; press++)
        {
            replay.ZoomInCommand.Execute(null);
        }

        replay.ViewSpan.ShouldBe(TimeSpan.FromSeconds(5));

        for (var press = 0; press < 30; press++)
        {
            replay.ZoomOutCommand.Execute(null);
        }

        replay.ViewSpan.ShouldBe(WholeRunAndTwoPercent(replay));
    }

    [Fact]
    public async Task A_press_of_zoom_changes_the_span_one_and_a_half_times()
    {
        var replay = await ReplayOfRunAAsync();

        replay.ZoomInCommand.Execute(null);
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(2));

        replay.ZoomOutCommand.Execute(null);
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task Zoom_keys_anchor_on_the_playhead_while_it_is_in_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Pan(TimeSpan.FromMinutes(5));
        replay.SeekTo(replay.ViewStart + TimeSpan.FromSeconds(45));
        var before = Across(replay, replay.Position);

        replay.ZoomInCommand.Execute(null);

        Across(replay, replay.Position).ShouldBe(before, 0.001);
    }

    [Fact]
    public async Task Zoom_keys_anchor_on_the_centre_while_the_playhead_is_out_of_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Pan(TimeSpan.FromMinutes(10));
        replay.Position.ShouldBeLessThan(replay.ViewStart);
        var centre = Centre(replay);

        replay.ZoomInCommand.Execute(null);

        (Centre(replay) - centre).Duration().ShouldBeLessThanOrEqualTo(Rounding);
    }

    [Fact]
    public async Task Whole_Run_shows_the_Run_from_one_end_to_the_other()
    {
        var replay = await ReplayOfRunAAsync();

        replay.WholeRunCommand.Execute(null);

        replay.ViewSpan.ShouldBe(WholeRunAndTwoPercent(replay));
        replay.ViewStart.ShouldBeLessThan(LogTime.Zero);
        (replay.ViewStart + replay.ViewSpan).ShouldBeGreaterThan(replay.Model!.End);
    }

    [Fact]
    public async Task Panning_stops_at_both_ends_of_the_Run()
    {
        var replay = await ReplayOfRunAAsync();

        replay.Pan(TimeSpan.FromHours(-1));
        replay.ViewStart.ShouldBe(LogTime.Zero);

        replay.Pan(TimeSpan.FromHours(1));
        (replay.ViewStart + replay.ViewSpan).ShouldBe(replay.Model!.End);
    }

    [Fact]
    public async Task The_wheel_zooms_at_the_cursor_and_Shift_with_it_pans()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Pan(TimeSpan.FromMinutes(5));
        var cursor = replay.ViewStart + TimeSpan.FromSeconds(30);
        var across = Across(replay, cursor);

        replay.Wheel(cursor, 0, 1, shift: false, ctrl: false);

        replay.ViewSpan.ShouldBeLessThan(TimeSpan.FromMinutes(3));
        Across(replay, cursor).ShouldBe(across, 0.001);

        var (start, span) = (replay.ViewStart, replay.ViewSpan);
        replay.Wheel(cursor, 0, -1, shift: true, ctrl: false);

        replay.ViewSpan.ShouldBe(span);
        replay.ViewStart.ShouldBeGreaterThan(start);
    }

    [Fact]
    public async Task Settings_swaps_what_the_wheel_and_Shift_with_it_do_and_that_is_remembered()
    {
        var replay = await ReplayOfRunAAsync();
        _shell.Settings.MouseWheel!.Mode.ShouldBe(MouseWheelMode.Zooms);
        _shell.Settings.MouseWheelChoices.Select(choice => choice.ToString()).ShouldBe(["Zooms (Shift pans)", "Pans (Ctrl zooms)"]);

        _shell.Settings.MouseWheel = _shell.Settings.MouseWheelChoices[1];
        await _shell.Settings.SaveTask;

        replay.Wheel(replay.Position, 0, -1, shift: false, ctrl: false);
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
        replay.ViewStart.ShouldBeGreaterThan(LogTime.KeyStart);

        replay.Wheel(replay.ViewStart, 0, 1, shift: true, ctrl: false);
        replay.ViewSpan.ShouldBeLessThan(TimeSpan.FromMinutes(3));

        var span = replay.ViewSpan;
        replay.Wheel(replay.ViewStart, 0, 1, shift: false, ctrl: true);
        replay.ViewSpan.ShouldBeLessThan(span);

        _harness.ViewSettingsStore.Saved.MouseWheel.ShouldBe("pans");
        replay.BackCommand.Execute(null);
        var (shell, _) = await RestartAsync();
        shell.Settings.MouseWheel!.Mode.ShouldBe(MouseWheelMode.Pans);
    }

    [Fact]
    public async Task A_mouse_wheel_choice_that_cannot_be_saved_still_applies_and_Settings_says_so()
    {
        await StartAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        _shell.Settings.MouseWheel = _shell.Settings.MouseWheelChoices[1];
        await _shell.Settings.SaveTask;

        _shell.Settings.MouseWheel!.Mode.ShouldBe(MouseWheelMode.Pans);
        _shell.Settings.ShowsMouseWheelSaveError.ShouldBeTrue();
        _shell.Settings.ShowsSaveError.ShouldBeFalse();
    }

    [Fact]
    public async Task The_zoom_span_is_kept_across_a_restart_and_another_Run_opens_at_Key_start_with_it()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ZoomInCommand.Execute(null);
        replay.ZoomInCommand.Execute(null);
        replay.Pan(TimeSpan.FromMinutes(5));
        await replay.SaveTask;
        replay.BackCommand.Execute(null);

        var (shell, library) = await RestartAsync();
        var another = await ReplayOfAnotherRunAsync(shell, library);

        another.ViewSpan.ShouldBe(TimeSpan.FromSeconds(80));
        another.ViewStart.ShouldBe(LogTime.KeyStart);
    }

    [Fact]
    public async Task A_saved_span_longer_than_the_Run_shows_the_whole_Run_and_stays_saved()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomSpanMs: 3_600_000);

        var replay = await ReplayOfRunAAsync();

        replay.ViewSpan.ShouldBe(WholeRunAndTwoPercent(replay));
        replay.Pan(TimeSpan.FromSeconds(10));
        _harness.ViewSettingsStore.Saved.ZoomSpanMs.ShouldBe(3_600_000);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5000L)]
    [InlineData(long.MaxValue)]
    public async Task A_saved_span_that_makes_no_sense_opens_the_usual_3_minutes(long saved)
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomSpanMs: saved);

        var replay = await ReplayOfRunAAsync();

        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task A_zoom_that_cannot_be_saved_still_applies_and_the_play_bar_says_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        replay.ZoomInCommand.Execute(null);
        await replay.SaveTask;

        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(2));
        replay.ShowsViewSettingUnsaved.ShouldBeTrue();

        _harness.ViewSettingsStore.SaveFailure = null;
        replay.ZoomInCommand.Execute(null);
        await replay.SaveTask;

        replay.ShowsViewSettingUnsaved.ShouldBeFalse();
    }

    [Fact]
    public async Task Only_the_last_zoom_s_save_says_whether_the_zoom_is_kept()
    {
        var replay = await ReplayOfRunAAsync();
        var gate = _harness.ViewSettingsStore.SaveGate = new SemaphoreSlim(0);
        replay.ZoomInCommand.Execute(null);
        var first = replay.SaveTask;
        replay.ZoomInCommand.Execute(null);

        // The first zoom's write fails while the second zoom's still waits.
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");
        gate.Release();
        await first;

        replay.ShowsViewSettingUnsaved.ShouldBeFalse();

        gate.Release();
        await replay.SaveTask;

        replay.ShowsViewSettingUnsaved.ShouldBeTrue();
    }

    [Fact]
    public async Task Dragging_the_overview_s_window_pans_and_its_edges_zoom()
    {
        var replay = await ReplayOfRunAAsync();
        var view = replay.View;

        replay.DragView(new OverviewDrag(OverviewPart.Window, view, TimeSpan.FromMinutes(5)));
        replay.View.ShouldBe(view with { Start = view.Start + TimeSpan.FromMinutes(5) });

        view = replay.View;
        replay.DragView(new OverviewDrag(OverviewPart.EndEdge, view, TimeSpan.FromMinutes(1)));
        replay.View.ShouldBe(view with { Span = TimeSpan.FromMinutes(4) });

        view = replay.View;
        replay.DragView(new OverviewDrag(OverviewPart.StartEdge, view, TimeSpan.FromMinutes(2)));
        replay.ViewSpan.ShouldBe(TimeSpan.FromMinutes(2));
        (replay.ViewStart + replay.ViewSpan).ShouldBe(view.Start + view.Span);
        await replay.SaveTask;
        _harness.ViewSettingsStore.Saved.ZoomSpanMs.ShouldBe(120_000);
    }

    [Fact]
    public async Task A_seek_outside_the_view_brings_the_view_to_it()
    {
        var replay = await ReplayOfRunAAsync();
        replay.Pan(TimeSpan.FromMinutes(10));

        // Both ends outside: the seek's target, and the playhead it leaves.
        replay.SeekTo(new LogTime(1_200_000));

        replay.View.Contains(new LogTime(1_200_000)).ShouldBeTrue();

        replay.Pan(TimeSpan.FromMinutes(-10));
        replay.SeekForwardCommand.Execute(null);

        replay.View.Contains(replay.Position).ShouldBeTrue();
    }

    [Fact]
    public async Task A_view_panned_or_zoomed_away_from_the_playhead_stays_there_while_it_plays()
    {
        var replay = await ReplayOfRunAAsync();
        replay.TogglePlayCommand.Execute(null);
        replay.Pan(TimeSpan.FromMinutes(10));
        var view = replay.View;

        _harness.Time.Advance(TimeSpan.FromSeconds(2));

        replay.Position.ShouldBeGreaterThan(LogTime.KeyStart);
        replay.View.ShouldBe(view);
    }

    [Fact]
    public async Task A_playhead_that_plays_out_of_a_narrow_view_takes_the_view_with_it()
    {
        var replay = await ReplayOfRunAAsync();
        for (var press = 0; press < 30; press++)
        {
            replay.ZoomInCommand.Execute(null);
        }

        replay.TogglePlayCommand.Execute(null);
        for (var frame = 0; frame < 20 * 62; frame++)
        {
            _harness.Time.Advance(TimeSpan.FromMilliseconds(16));
            replay.View.Contains(replay.Position).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task The_expanded_Enemy_row_follows_the_Pull_that_a_zoom_leaves_in_view()
    {
        var replay = await ReplayOfRunAAsync();
        replay.ToggleEnemyRowCommand.Execute(null);

        replay.WholeRunCommand.Execute(null);

        // The playhead is at Key start, before any Pull: the longest Pull in view takes the rows.
        var longest = replay.Model!.Pulls.MaxBy(pull => pull.Length)!;
        replay.Enemies.ExpandedOn.ShouldBe(longest);
    }
}
