using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Shouldly;

namespace Runwind.App.Tests;

// The Run's ⋯ menu in a real (headless) window: on the Library row and in the Replay's run header.
public class RunMenuViewTests
{
    private static Task<T> InLibraryAsync<T>(Func<SnapshotScene, Task<T>> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        await scene.OpenDesignRunAsync(1);
        await scene.OpenDesignRunAsync(0, SnapshotScene.DesignLogLink);
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        return await body(scene);
    });

    private static Task<T> InReplayAsync<T>(Func<SnapshotScene, Runwind.ViewModels.Replay.ReplayViewModel, Task<T>> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        return await body(scene, replay);
    });

    // Every row has its own copy of a control; the ones on screen are the Run's that has the menu.
    private static T Shown<T>(SnapshotScene scene, string name)
        where T : Control => scene.Window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name && control.IsEffectivelyVisible);

    private static void Click(SnapshotScene scene, Control control)
    {
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), scene.Window)!.Value;
        scene.Window.MouseMove(middle);
        SnapshotInput.Settle();
        scene.Window.MouseDown(middle, MouseButton.Left);
        scene.Window.MouseUp(middle, MouseButton.Left);
        SnapshotInput.Settle();
    }

    private static Button Item(SnapshotScene scene, string text) =>
        scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("menu-item") && button.Content as string == text);

    [Fact]
    public async Task Only_a_Run_with_a_Log_has_the_menu_on_its_row()
    {
        var (withMenu, rows) = await InLibraryAsync(scene => Task.FromResult((
            scene.Window.GetVisualDescendants().OfType<Button>().Count(button => button.Name == "RunMenu" && button.IsEffectivelyVisible),
            scene.Shell.Library.Runs.Count)));

        rows.ShouldBe(2);
        withMenu.ShouldBe(1);
    }

    [Fact]
    public async Task Choosing_Re_download_Log_on_a_row_runs_it_and_closes_the_menu()
    {
        var (opened, closed, status, filesBefore, filesAfter) = await InLibraryAsync(async scene =>
        {
            var filesBefore = scene.LibraryStore.LogFiles.Values.Single();
            var menu = Shown<Button>(scene, "RunMenu");
            Click(scene, menu);
            var opened = menu.Flyout!.IsOpen;
            Click(scene, Item(scene, "Re-download Log"));
            await Task.Delay(50);
            SnapshotInput.Settle();
            return (opened, !menu.Flyout.IsOpen, scene.Shell.Library.Runs[0].LogStatus.IsShown, filesBefore, scene.LibraryStore.LogFiles.Values.Single());
        });

        opened.ShouldBeTrue();
        closed.ShouldBeTrue();
        status.ShouldBeFalse();
        filesAfter.ShouldNotBeSameAs(filesBefore);
    }

    [Fact]
    public async Task Choosing_Replace_Log_on_a_row_puts_up_the_field_and_Esc_takes_it_away()
    {
        var (fieldUp, fieldGone) = await InLibraryAsync(scene =>
        {
            var menu = Shown<Button>(scene, "RunMenu");
            Click(scene, menu);
            Click(scene, Item(scene, "Replace Log…"));
            var up = scene.Shell.Library.Runs[0].IsReplacing && Shown<TextBox>(scene, "ReplaceField").IsEffectivelyVisible;
            scene.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            SnapshotInput.Settle();
            return Task.FromResult((up, !scene.Shell.Library.Runs[0].IsReplacing));
        });

        fieldUp.ShouldBeTrue();
        fieldGone.ShouldBeTrue();
    }

    [Fact]
    public async Task The_Replay_header_menu_re_downloads_the_Log_and_replaces_it_from_the_field_above_the_timeline()
    {
        var (redownloaded, fieldUp, closedByEsc) = await InReplayAsync(async (scene, replay) =>
        {
            var filesBefore = scene.LibraryStore.LogFiles.Values.Single();
            var menu = Named(scene, "RunMenu");
            Click(scene, menu);
            Click(scene, Item(scene, "Re-download Log"));
            await Task.Delay(50);
            await replay.LoadTask;
            SnapshotInput.Settle();
            var redownloaded = !ReferenceEquals(scene.LibraryStore.LogFiles.Values.Single(), filesBefore);

            Click(scene, menu);
            Click(scene, Item(scene, "Replace Log…"));
            var fieldUp = replay.IsReplacingLog && Named(scene, "ReplaceBlock").IsEffectivelyVisible;
            scene.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            SnapshotInput.Settle();
            return (redownloaded, fieldUp, !replay.IsReplacingLog);
        });

        redownloaded.ShouldBeTrue();
        fieldUp.ShouldBeTrue();
        closedByEsc.ShouldBeTrue();
    }

    private static Control Named(SnapshotScene scene, string name) =>
        scene.Window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == name);
}
