using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.Testing;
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

    // The ⋯ of the top row, the Run with the Log: every row has one.
    private static Button TopRowMenu(SnapshotScene scene) => scene.Window.GetVisualDescendants().OfType<Button>()
        .Single(button => button.Name == "RunMenu" && button.IsEffectivelyVisible && button.DataContext == scene.Shell.Library.Runs[0]);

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
    public async Task Every_row_has_the_menu_and_only_a_Run_with_a_Log_has_the_Log_items_in_it()
    {
        var items = await InLibraryAsync(scene =>
        {
            var menus = scene.Window.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "RunMenu" && button.IsEffectivelyVisible).ToList();
            return Task.FromResult(menus.Select(menu =>
            {
                Click(scene, menu);
                var shown = ShownItems(scene);
                menu.Flyout!.Hide();
                SnapshotInput.Settle();
                return shown;
            }).ToList());
        });

        items.Count.ShouldBe(2);
        items[0].ShouldBe(["Refresh from Raider.IO", "Re-download Log", "Replace Log…", "Remove from Library"]);
        items[1].ShouldBe(["Refresh from Raider.IO", "Remove from Library"]);
    }

    private static List<string?> ShownItems(SnapshotScene scene) =>
        [.. scene.Window.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("menu-item") && button.IsEffectivelyVisible).Select(button => button.Content as string)];

    [Fact]
    public async Task Choosing_Re_download_Log_on_a_row_runs_it_and_closes_the_menu()
    {
        var (opened, closed, status, filesBefore, filesAfter) = await InLibraryAsync(async scene =>
        {
            var filesBefore = scene.LibraryStore.LogFiles.Values.Single();
            var menu = TopRowMenu(scene);
            Click(scene, menu);
            var opened = menu.Flyout!.IsOpen;
            Click(scene, Item(scene, "Re-download Log"));
            await scene.Shell.Library.Runs[0].RedownloadLogCommand.ExecutionTask.ShouldNotBeNull();
            SnapshotInput.Settle();
            return (opened, !menu.Flyout.IsOpen, scene.Shell.Library.Runs[0].LogStatus.IsShown, filesBefore, scene.LibraryStore.LogFiles.Values.Single());
        });

        opened.ShouldBeTrue();
        closed.ShouldBeTrue();
        status.ShouldBeFalse();
        filesAfter.ShouldNotBeSameAs(filesBefore);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Choosing_Refresh_from_Raider_IO_runs_it_and_closes_the_menu(bool inReplay)
    {
        static async Task<(bool Closed, int Requests)> RefreshFromAsync(SnapshotScene scene, Button menu, Func<Task?> execution)
        {
            var asked = scene.RunOrigin.Requests.Count;
            Click(scene, menu);
            Click(scene, Item(scene, "Refresh from Raider.IO"));
            await execution().ShouldNotBeNull();
            SnapshotInput.Settle();
            return (!menu.Flyout!.IsOpen, scene.RunOrigin.Requests.Count - asked);
        }

        var (closed, requests) = inReplay
            ? await InReplayAsync((scene, replay) => RefreshFromAsync(scene, (Button)Named(scene, "RunMenu"), () => replay.RefreshCommand.ExecutionTask))
            : await InLibraryAsync(scene => RefreshFromAsync(scene, TopRowMenu(scene), () => scene.Shell.Library.Runs[0].RefreshCommand.ExecutionTask));

        closed.ShouldBeTrue();
        requests.ShouldBe(1);
    }

    [Fact]
    public async Task Choosing_Replace_Log_on_a_row_puts_up_the_field_and_Esc_takes_it_away()
    {
        var (fieldUp, fieldGone) = await InLibraryAsync(scene =>
        {
            var menu = TopRowMenu(scene);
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
    public async Task A_replace_field_put_up_on_a_second_row_takes_the_focus_from_the_first()
    {
        await InLibraryAsync(async scene =>
        {
            const string code = "DesignSecondRun1";
            var second = SnapshotScene.DesignRuns[1];
            scene.LogSource.Add(SampleLogs.RunA(second.Dungeon, second.Level, (long)second.ClearTime.TotalMilliseconds) with { Code = code });
            await scene.OpenDesignRunAsync(1, $"https://www.warcraftlogs.com/reports/{code}#fight={SampleLogs.RunAFight}");
            ((Runwind.ViewModels.Replay.ReplayViewModel)scene.Shell.CurrentScreen).BackCommand.Execute(null);
            SnapshotInput.Settle();
            var menus = scene.Window.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "RunMenu" && button.IsEffectivelyVisible).ToList();
            menus.Count.ShouldBe(2);

            foreach (var menu in menus)
            {
                Click(scene, menu);
                Click(scene, Item(scene, "Replace Log…"));
                var field = scene.Window.GetVisualDescendants().OfType<TextBox>()
                    .Single(box => box.Name == "ReplaceField" && box.IsEffectivelyVisible && box.DataContext == menu.DataContext);
                field.IsFocused.ShouldBeTrue();
            }

            return true;
        });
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
            await replay.RedownloadLogCommand.ExecutionTask.ShouldNotBeNull();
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

    private static void Press(SnapshotScene scene, Key key, PhysicalKey physical, string? text = null)
    {
        scene.Window.KeyPress(key, RawInputModifiers.None, physical, text);
        if (text is not null)
        {
            scene.Window.KeyTextInput(text);
        }

        scene.Window.KeyRelease(key, RawInputModifiers.None, physical, text);
        SnapshotInput.Settle();
    }

    // The replace field, put up from the header's menu.
    private static TextBox OpenReplaceField(SnapshotScene scene)
    {
        Click(scene, Named(scene, "RunMenu"));
        Click(scene, Item(scene, "Replace Log…"));
        return (TextBox)Named(scene, "ReplaceField");
    }

    [Fact]
    public async Task Typing_in_the_Replay_replace_field_edits_the_link_and_leaves_the_Replay_where_it_was()
    {
        await InReplayAsync((scene, replay) =>
        {
            replay.SeekForwardCommand.Execute(null);
            replay.SeekForwardCommand.Execute(null);
            replay.ZoomInCommand.Execute(null);
            var (position, start, span) = (replay.Position, replay.ViewStart, replay.ViewSpan);
            var field = OpenReplaceField(scene);
            field.IsFocused.ShouldBeTrue();
            scene.Window.KeyTextInput("abc");

            Press(scene, Key.Left, PhysicalKey.ArrowLeft);
            field.CaretIndex.ShouldBe(2);
            Press(scene, Key.Right, PhysicalKey.ArrowRight);
            field.CaretIndex.ShouldBe(3);
            Press(scene, Key.OemMinus, PhysicalKey.Minus, "-");
            Press(scene, Key.OemPlus, PhysicalKey.Equal, "=");
            Press(scene, Key.D0, PhysicalKey.Digit0, "0");
            Press(scene, Key.OemComma, PhysicalKey.Comma, ",");
            Press(scene, Key.OemPeriod, PhysicalKey.Period, ".");
            Press(scene, Key.Space, PhysicalKey.Space, " ");

            field.Text.ShouldBe("abc-=0,. ");
            replay.Position.ShouldBe(position);
            replay.ViewStart.ShouldBe(start);
            replay.ViewSpan.ShouldBe(span);
            replay.IsPlaying.ShouldBeFalse();

            // With the field gone the keys are the Replay's again.
            Press(scene, Key.Escape, PhysicalKey.Escape);
            Press(scene, Key.Right, PhysicalKey.ArrowRight);
            replay.Position.ShouldNotBe(position);
            return Task.FromResult(true);
        });
    }

    [Fact]
    public async Task The_Replay_keys_work_while_a_replacement_downloads()
    {
        await InReplayAsync(async (scene, replay) =>
        {
            var position = replay.Position;
            var field = OpenReplaceField(scene);
            scene.Window.KeyTextInput(SnapshotScene.DesignLogLink);
            var gate = new TaskCompletionSource();
            scene.LogSource.RequestsBeforeGate = scene.LogSource.Requests.Count;
            scene.LogSource.Gate = gate.Task;
            Press(scene, Key.Enter, PhysicalKey.Enter);
            field.IsEffectivelyEnabled.ShouldBeFalse();

            Press(scene, Key.Right, PhysicalKey.ArrowRight);
            var moved = replay.Position != position;

            gate.SetResult();
            await Task.Delay(50);
            SnapshotInput.Settle();
            moved.ShouldBeTrue();
            return true;
        });
    }

    private static Control Named(SnapshotScene scene, string name) =>
        scene.Window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == name);
}
