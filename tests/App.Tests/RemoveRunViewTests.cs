using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.ViewModels.Replay;
using Shouldly;

namespace Runwind.App.Tests;

// The question asked before a Run is removed, in a real (headless) window: asked from either ⋯ menu, and holding
// the keys and the pointer until it is answered.
public class RemoveRunViewTests
{
    private static Task InWindowAsync(Func<SnapshotScene, Task> body, bool inReplay = false) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        if (inReplay)
        {
            await scene.OpenDesignReplayAsync();
        }
        else
        {
            await scene.OpenDesignRunAsync(1);
        }

        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        await body(scene);
        return true;
    });

    private static void Click(SnapshotScene scene, Control control) =>
        Click(scene, control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), scene.Window)!.Value);

    private static void Click(SnapshotScene scene, Point at)
    {
        scene.Window.MouseMove(at);
        SnapshotInput.Settle();
        scene.Window.MouseDown(at, MouseButton.Left);
        scene.Window.MouseUp(at, MouseButton.Left);
        SnapshotInput.Settle();
    }

    private static void Press(SnapshotScene scene, Key key, PhysicalKey physical)
    {
        scene.Window.KeyPress(key, RawInputModifiers.None, physical, null);
        scene.Window.KeyRelease(key, RawInputModifiers.None, physical, null);
        SnapshotInput.Settle();
    }

    private static T Shown<T>(SnapshotScene scene, string name)
        where T : Control => scene.Window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name && control.IsEffectivelyVisible);

    // Chooses Remove from Library in the ⋯ menu of the screen shown.
    private static void Ask(SnapshotScene scene)
    {
        // In the Library it is the top row's: the last Run opened.
        var menu = scene.Window.GetVisualDescendants().OfType<Button>().First(button => button.Name == "RunMenu" && button.IsEffectivelyVisible);
        Click(scene, menu);
        Click(scene, scene.Window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Remove from Library"));
        menu.Flyout!.IsOpen.ShouldBeFalse();
        scene.Shell.RemoveConfirmation.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_question_takes_the_keys_on_Cancel_and_Esc_answers_it_with_no(bool inReplay)
    {
        await InWindowAsync(scene =>
        {
            var runs = scene.LibraryStore.Runs.Count;
            Ask(scene);
            Shown<Button>(scene, "RemoveCancel").IsFocused.ShouldBeTrue();

            Press(scene, Key.Escape, PhysicalKey.Escape);

            scene.Shell.RemoveConfirmation.ShouldBeNull();
            scene.LibraryStore.Runs.Count.ShouldBe(runs);
            return Task.CompletedTask;
        }, inReplay);
    }

    [Fact]
    public async Task The_keys_stay_on_the_question_and_the_Replay_takes_none_of_them()
    {
        await InWindowAsync(
            scene =>
            {
                var replay = (ReplayViewModel)scene.Shell.CurrentScreen;
                var position = replay.Position;
                Ask(scene);

                // A click beside the panel changes nothing, and Tab goes round its two buttons.
                Click(scene, new Point(40, 300));
                Press(scene, Key.Right, PhysicalKey.ArrowRight);
                replay.Position.ShouldBe(position);
                for (var i = 0; i < 3; i++)
                {
                    Press(scene, Key.Tab, PhysicalKey.Tab);
                    var focused = TopLevel.GetTopLevel(scene.Window)!.FocusManager!.GetFocusedElement() as Control;
                    focused.ShouldNotBeNull().Name.ShouldBeOneOf("RemoveCancel", "RemoveConfirm");
                }

                Press(scene, Key.Escape, PhysicalKey.Escape);
                scene.Shell.RemoveConfirmation.ShouldBeNull();

                // Answered, the keys are the Replay's again.
                Press(scene, Key.Right, PhysicalKey.ArrowRight);
                replay.Position.ShouldNotBe(position);
                return Task.CompletedTask;
            },
            inReplay: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remove_deletes_the_Run_and_shows_the_Library_without_it(bool inReplay)
    {
        await InWindowAsync(async scene =>
        {
            var runs = scene.LibraryStore.Runs.Count;
            Ask(scene);

            Click(scene, Shown<Button>(scene, "RemoveConfirm"));
            await Task.Delay(50);
            SnapshotInput.Settle();

            scene.LibraryStore.Runs.Count.ShouldBe(runs - 1);
            scene.Shell.Library.Runs.Count.ShouldBe(runs - 1);
            scene.Shell.CurrentScreen.ShouldBeSameAs(scene.Shell.Library);
            scene.Window.GetVisualDescendants().OfType<Button>().ShouldNotContain(button => button.Name == "RemoveConfirm");
        }, inReplay);
    }
}
