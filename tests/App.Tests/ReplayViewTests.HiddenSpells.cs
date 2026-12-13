using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Controls.Timeline;
using Runwind.App.Snapshots;
using Runwind.Testing;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// Hiding a spell from the screen: the right-click on a mark or on an ability row's name.
public partial class ReplayViewTests
{
    private static void RightClick(SnapshotScene scene, Point at)
    {
        scene.Window.MouseMove(at);
        SnapshotInput.Settle();
        scene.Window.MouseDown(at, MouseButton.Right);
        scene.Window.MouseUp(at, MouseButton.Right);
        SnapshotInput.Settle();
    }

    private static Button[] SpellMenuLines(SnapshotScene scene) =>
        [.. scene.Window.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "HideSpell")];

    // The middle of the first mark of the Enemy row that is wholly in view.
    private static (Point At, string Ability) EnemyMark(SnapshotScene scene, ReplayViewModel replay, TimelinePlot plot)
    {
        var viewport = new TimelineViewport(replay.ViewStart, replay.ViewSpan, plot.Bounds.Width);
        var cast = replay.Enemies.OnRow.First(cast => cast.Time >= replay.ViewStart);
        var y = replay.Layout.TopOf(TimelineRow.Enemy) + (TimelineLayout.EnemyHeight / 2.0);
        return (InPlot(scene, plot, viewport.XOf(cast.Time) + 6, y), cast.Ability);
    }

    [Fact]
    public async Task A_right_click_on_a_mark_offers_to_hide_its_spell_and_choosing_it_hides_it()
    {
        var (offered, ability, left, moved) = await InReplayAsync((scene, replay, plot) =>
        {
            var (at, ability) = EnemyMark(scene, replay, plot);
            var (position, view) = (replay.Position, replay.View);
            RightClick(scene, at);
            var lines = SpellMenuLines(scene);
            var offered = lines.Select(line => line.Content as string).ToArray();
            var moved = replay.Position != position || replay.View != view;
            Click(scene, lines[0]);
            return Task.FromResult((offered, ability, replay.Enemies.Casts.Count(cast => cast.Ability == ability), moved));
        });

        offered.ShouldContain($"Hide {ability}");
        moved.ShouldBeFalse("a right-click neither seeks nor pans");
        left.ShouldBe(0);
    }

    [Fact]
    public async Task A_right_click_where_there_is_no_spell_opens_no_menu()
    {
        var lines = await InReplayAsync((scene, replay, plot) =>
        {
            var y = replay.Layout.TopOf(TimelineRow.Pulls) + 4.0;
            RightClick(scene, InPlot(scene, plot, plot.Bounds.Width / 2, y));
            return Task.FromResult(SpellMenuLines(scene).Length);
        });

        lines.ShouldBe(0);
    }

    [Fact]
    public async Task A_right_click_on_an_ability_row_s_name_offers_to_hide_it()
    {
        var (offered, label) = await InReplayAsync((scene, replay, _) =>
        {
            replay.ToggleEnemyRowCommand.Execute(null);
            SnapshotInput.Settle();
            var row = replay.Layout.Rows.First(row => row.Row == TimelineRow.EnemyAbility);
            var headers = scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single();
            var y = replay.Layout.TopOf(TimelineRow.EnemyAbility, 0) + (row.Height / 2.0);
            RightClick(scene, headers.TranslatePoint(new Point(30, y), scene.Window)!.Value);
            return Task.FromResult((SpellMenuLines(scene).Select(line => line.Content as string).ToArray(), row.Label));
        });

        offered.ShouldBe([$"Hide {label}"]);
    }

    [Fact]
    public async Task A_right_click_on_a_tank_s_cooldown_row_name_offers_to_hide_it()
    {
        var (offered, label) = await TestApp.OnUiThread(async () =>
        {
            using var scene = SnapshotScene.Create();
            scene.HaveGameData(SampleGameData.Db2(), omniCd: FixtureGameData.OmniCd());
            scene.SaveValidClient();
            await scene.Shell.StartAsync(CancellationToken.None);
            var replay = await scene.OpenDesignReplayAsync();
            scene.Window.Width = SnapshotRenderer.Width;
            scene.Window.Height = SnapshotRenderer.Height;
            scene.Window.Show();
            replay.ToggleTrackedCommand.Execute(0);
            SnapshotInput.Settle();
            var row = replay.Layout.Rows.First(row => row.Row == TimelineRow.Cooldown);
            var headers = scene.Window.GetVisualDescendants().OfType<TimelineRowHeaders>().Single();
            var y = replay.Layout.TopOf(TimelineRow.Cooldown, 0, row.Ability) + (row.Height / 2.0);
            RightClick(scene, headers.TranslatePoint(new Point(30, y), scene.Window)!.Value);
            return (SpellMenuLines(scene).Select(line => line.Content as string).ToArray(), row.Label);
        });

        offered.ShouldBe([$"Hide {label}"]);
    }
}
