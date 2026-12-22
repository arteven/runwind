using Avalonia.Controls;
using Runwind.App.Snapshots;
using Runwind.Core.Recording;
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

    private static readonly RecordingKey Key = new("Voidscar Arena", 2923, 16);

    [Fact]
    public async Task Minimising_hides_the_window_only_while_a_tray_icon_is_there_to_come_back_by()
    {
        var visible = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();

            scene.Window.WindowState = WindowState.Minimized;
            var withoutTray = scene.Window.IsVisible;

            scene.Window.WindowState = WindowState.Normal;
            scene.Window.MinimisesToTray = true;
            scene.Window.WindowState = WindowState.Minimized;

            return Task.FromResult((withoutTray, withTray: scene.Window.IsVisible));
        });

        visible.withoutTray.ShouldBeTrue("with no tray the window stays in the task bar");
        visible.withTray.ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_while_a_key_records_asks_first_and_the_window_stays_open()
    {
        var state = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            scene.RecorderStatus.Current = new RecorderStatus.Recording(Key, DateTimeOffset.UtcNow);
            var closed = false;
            scene.Window.Closed += (_, _) => closed = true;

            scene.Window.Close();

            return Task.FromResult((closed, scene.Window.IsVisible, asked: scene.Shell.QuitConfirmation is not null));
        });

        state.closed.ShouldBeFalse();
        state.IsVisible.ShouldBeTrue();
        state.asked.ShouldBeTrue();
    }

    [Fact]
    public async Task Cancel_leaves_the_window_open_and_the_key_recording()
    {
        var state = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            scene.RecorderStatus.Current = new RecorderStatus.Recording(Key, DateTimeOffset.UtcNow);
            scene.Window.Close();

            scene.Shell.QuitConfirmation!.CancelCommand.Execute(null);

            return Task.FromResult((scene.Window.IsVisible, asked: scene.Shell.QuitConfirmation is not null, recording: scene.Shell.Library.ActiveRecording.IsRecording));
        });

        state.IsVisible.ShouldBeTrue();
        state.asked.ShouldBeFalse();
        state.recording.ShouldBeTrue();
    }

    [Fact]
    public async Task Stop_and_quit_closes_the_window()
    {
        var closed = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            scene.RecorderStatus.Current = new RecorderStatus.Recording(Key, DateTimeOffset.UtcNow);
            var closed = false;
            scene.Window.Closed += (_, _) => closed = true;
            scene.Window.Close();

            scene.Shell.QuitConfirmation!.StopAndQuitCommand.Execute(null);

            return Task.FromResult(closed);
        });

        closed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_quit_the_host_asks_for_closes_the_window_during_a_key_without_asking()
    {
        // Ctrl+C or SIGTERM: nobody is at the window to answer, and the Recorder keeps the key as the app goes down.
        var state = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            scene.RecorderStatus.Current = new RecorderStatus.Recording(Key, DateTimeOffset.UtcNow);
            var closed = false;
            scene.Window.Closed += (_, _) => closed = true;

            scene.Window.QuitWithoutAsking();

            return Task.FromResult((closed, asked: scene.Shell.QuitConfirmation is not null));
        });

        state.closed.ShouldBeTrue();
        state.asked.ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_with_nothing_recording_closes_at_once()
    {
        var closed = await TestApp.OnUiThread(() =>
        {
            using var scene = SnapshotScene.Create();
            scene.Window.Show();
            var closed = false;
            scene.Window.Closed += (_, _) => closed = true;

            scene.Window.Close();

            return Task.FromResult(closed);
        });

        closed.ShouldBeTrue();
    }
}
