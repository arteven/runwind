using Avalonia.Controls;
using Runwind.App.Snapshots;
using Shouldly;

namespace Runwind.App.Tests;

// What a second launch asks of the first window: come forward.
public class MainWindowTests
{
    [Fact]
    public async Task A_minimized_window_is_restored_and_shown_when_asked_to_come_forward()
    {
        var state = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            scene.Window.WindowState = WindowState.Minimized;

            scene.Window.BringToFront();

            return Task.FromResult((scene.Window.WindowState, scene.Window.IsVisible));
        });

        state.WindowState.ShouldBe(WindowState.Normal);
        state.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public async Task A_hidden_window_is_shown_when_asked_to_come_forward()
    {
        var visible = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();

            scene.Window.BringToFront();

            return Task.FromResult(scene.Window.IsVisible);
        });

        visible.ShouldBeTrue();
    }
}
