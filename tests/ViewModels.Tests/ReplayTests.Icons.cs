using System.Text;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The spell icons on the Replay's marks: fetched as a Run opens, on the marks as they arrive, and left out when the
// host fails. None of it needs game data: the Log names the icons.
public partial class ReplayTests
{
    private static readonly IconName SmashIcon = IconNameOf("Crushing Smash");

    private InMemoryIconSource Icons => _harness.IconSource;

    private static IconName IconNameOf(string ability) => IconName.Of(WarcraftLogsReportJson.IconOf(ability)).ShouldNotBeNull();

    private static List<PointMark> PointsOn(ReplayViewModel replay, TimelineRow row, int lane = 0) =>
    [
        .. replay.MarksOn(replay.Layout.Of(row, lane), new TimelineViewport(replay.Model.ShouldNotBeNull().Pulls[0].Start, replay.Model.End - Runwind.Core.Time.LogTime.Zero, 100_000))
            .Items.OfType<RowItem.Single>().Select(item => item.Mark),
    ];

    private static PointMark SmashMark(ReplayViewModel replay) => PointsOn(replay, TimelineRow.Enemy).First(mark => mark.Name == "Crushing Smash");

    // Run A's Replay with its model built and its icons still on their way.
    private async Task<ReplayViewModel> ReplayWithIconsHeldAsync()
    {
        Icons.Gate = new TaskCompletionSource();
        var replay = await ReplayOfRunAAsync();
        replay.IconsTask.IsCompleted.ShouldBeFalse();
        return replay;
    }

    private async Task ReleaseIconsAsync(ReplayViewModel replay)
    {
        Icons.Gate.ShouldNotBeNull().SetResult();
        await replay.IconsTask;
    }

    private async Task<ReplayViewModel> ReplayWithIconsAsync()
    {
        var replay = await ReplayOfRunAAsync();
        await replay.IconsTask;
        return replay;
    }

    [Fact]
    public async Task Opening_a_Run_fetches_only_the_icons_the_cache_lacks_a_few_at_a_time()
    {
        byte[] cached = [0xFF, 0xD8, 0xFF, 0x01];
        _harness.GameDataStore.Icons[SmashIcon] = cached;

        var replay = await ReplayWithIconsHeldAsync();

        Icons.Requests.Count.ShouldBe(SpellIcons.AtOnce);
        await ReleaseIconsAsync(replay);

        Icons.MostAtOnce.ShouldBe(SpellIcons.AtOnce);
        Icons.Requests.ShouldNotContain(SmashIcon);
        Icons.Requests.ShouldContain(IconNameOf("Primal Roar"));
        Icons.Requests.ShouldBe(Icons.Requests.Distinct());
        _harness.GameDataStore.Icons.Keys.ShouldBe([.. Icons.Requests, SmashIcon], ignoreOrder: true);
        replay.IconOf(SmashMark(replay)).ShouldBe(cached);
    }

    [Fact]
    public async Task A_mark_has_no_icon_until_it_arrives_and_is_then_drawn_again_without_a_rebuild()
    {
        var replay = await ReplayWithIconsHeldAsync();
        var (model, mark) = (replay.Model, SmashMark(replay));
        var repaints = 0;
        replay.PropertyChanged += (_, e) => repaints += e.PropertyName == nameof(ReplayViewModel.IconsArrived) ? 1 : 0;
        replay.IconOf(mark).ShouldBeNull();

        await ReleaseIconsAsync(replay);

        replay.IconOf(mark).ShouldNotBeNull();
        repaints.ShouldBeGreaterThan(0);
        replay.Model.ShouldBeSameAs(model);
    }

    [Fact]
    public async Task Presses_interrupts_and_dispels_have_their_icons_those_of_a_totem_too()
    {
        var replay = await ReplayWithIconsAsync();

        var done = PointsOn(replay, TimelineRow.DispelsAndInterrupts, HealerLane);
        var casts = PointsOn(replay, TimelineRow.Casts, HealerLane);

        done.ShouldNotBeEmpty();
        casts.ShouldNotBeEmpty();
        done.Concat(casts).ShouldAllBe(mark => replay.IconOf(mark) != null);
        Encoding.UTF8.GetString(replay.IconOf(done.First(mark => mark.Name == "Wind Shear")).ShouldNotBeNull()[3..]).ShouldBe("wind_shear");
    }

    [Fact]
    public async Task The_Casts_row_draws_no_cast_bars_under_its_ticks()
    {
        var replay = await ReplayWithIconsAsync();
        var view = new TimelineViewport(replay.Model.ShouldNotBeNull().Pulls[0].Start, replay.Model.End - Runwind.Core.Time.LogTime.Zero, 100_000);
        PointsOn(replay, TimelineRow.Casts, HealerLane).ShouldContain(mark => ((PlayerPress)mark.Subject).CastTime > TimeSpan.Zero);

        replay.MarksOn(replay.Layout.Of(TimelineRow.Casts, HealerLane), view).Bars.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_icon_keeps_the_glyph_for_the_session_and_is_asked_for_again_after_a_restart()
    {
        Icons.Missing.Add(SmashIcon);
        var replay = await ReplayWithIconsAsync();
        replay.IconOf(SmashMark(replay)).ShouldBeNull();
        replay.BackCommand.Execute(null);

        Library.Runs.Single().OpenCommand.Execute(null);
        var again = _shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await again.LoadTask;
        await again.IconsTask;

        Icons.Requests.Count(name => name == SmashIcon).ShouldBe(1);
        again.IconOf(SmashMark(again)).ShouldBeNull();

        Icons.Missing.Clear();
        var shell = RestartedShell();
        await shell.StartAsync(Cancel);
        shell.Library.Runs.Single().OpenCommand.Execute(null);
        var restarted = shell.CurrentScreen.ShouldBeOfType<ReplayViewModel>();
        await restarted.LoadTask;
        await restarted.IconsTask;

        Icons.Requests.Count(name => name == SmashIcon).ShouldBe(2);
        restarted.IconOf(SmashMark(restarted)).ShouldNotBeNull();
    }

    [Fact]
    public async Task What_is_no_JPEG_is_neither_kept_nor_drawn()
    {
        Icons.Body = name => name == SmashIcon ? Encoding.UTF8.GetBytes("<html>no</html>") : [0xFF, 0xD8, 0xFF];

        var replay = await ReplayWithIconsAsync();

        replay.IconOf(SmashMark(replay)).ShouldBeNull();
        _harness.GameDataStore.Icons.ShouldNotContainKey(SmashIcon);
    }

    [Fact]
    public async Task An_icon_that_can_t_be_saved_is_still_drawn()
    {
        _harness.GameDataStore.SaveFailure = new IOException("disk full");

        var replay = await ReplayWithIconsAsync();

        replay.IconOf(SmashMark(replay)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Leaving_the_Replay_leaves_the_downloads_to_finish()
    {
        var replay = await ReplayWithIconsHeldAsync();

        replay.BackCommand.Execute(null);
        Icons.Gate.ShouldNotBeNull().SetResult();
        await replay.IconsTask;
        await Until(() => _harness.GameDataStore.Icons.Count == Icons.Requests.Count && !_harness.SpellIcons.Status.IsDownloading);

        _harness.GameDataStore.Icons.ShouldContainKey(SmashIcon);
    }

    // The app started again over the same files and hosts.
    private ShellViewModel RestartedShell()
    {
        var library = _harness.Restart();
        var statusBar = new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
        return new ShellViewModel(_session, library, _harness.NewSettings(_session), statusBar, _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(1, timeout.Token);
        }
    }
}
