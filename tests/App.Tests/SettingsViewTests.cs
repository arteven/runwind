using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.Core.Settings;
using Shouldly;

namespace Runwind.App.Tests;

// Settings in a real (headless) window: the categories, Hidden spells and Storage.
public class SettingsViewTests
{
    // Runs the test body with Settings open in a shown window, one spell hidden.
    private static Task<T> InSettingsAsync<T>(Func<SnapshotScene, T> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        scene.ViewSettingsStore.Saved = new ViewSettings(HiddenSpells: [new("enemy", "Auto Attack")]);
        await scene.Shell.StartAsync(CancellationToken.None);
        scene.Shell.Library.OpenSettingsCommand.Execute(null);
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        return body(scene);
    });

    private static T Named<T>(SnapshotScene scene, string name)
        where T : Control =>
        scene.Window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static Button Reading(SnapshotScene scene, string content) =>
        scene.Window.GetVisualDescendants().OfType<Button>().First(button => button.IsEffectivelyVisible && button.Content as string == content);

    private static void Click(SnapshotScene scene, Control control)
    {
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), scene.Window)!.Value;
        scene.Window.MouseMove(middle);
        SnapshotInput.Settle();
        scene.Window.MouseDown(middle, MouseButton.Left);
        scene.Window.MouseUp(middle, MouseButton.Left);
        SnapshotInput.Settle();
    }

    private static string Lit(SnapshotScene scene) =>
        Named<StackPanel>(scene, "Categories").Children.OfType<Button>().Single(button => button.Classes.Contains("on")).Content.ShouldBeOfType<string>();

    [Fact]
    public async Task A_category_scrolls_to_its_section_and_is_lit_and_scrolling_back_lights_the_one_in_view()
    {
        var (first, chosen, scrolled, section, back) = await InSettingsAsync(scene =>
        {
            var sections = Named<ScrollViewer>(scene, "Sections");
            var first = Lit(scene);
            Click(scene, Reading(scene, "Hidden spells"));
            var chosen = Lit(scene);
            var scrolled = sections.Offset.Y;
            var section = Named<StackPanel>(scene, "HiddenSpellsSection").TranslatePoint(default, sections)!.Value.Y;
            sections.Offset = default;
            SnapshotInput.Settle();
            return (first, chosen, scrolled, section, Lit(scene));
        });

        first.ShouldBe("Recording");
        chosen.ShouldBe("Hidden spells");
        scrolled.ShouldBeGreaterThan(0);
        section.ShouldBeInRange(0, 500);
        back.ShouldBe("Recording");
    }

    [Fact]
    public async Task At_the_end_of_the_page_the_last_category_is_lit()
    {
        var lit = await InSettingsAsync(scene =>
        {
            var sections = Named<ScrollViewer>(scene, "Sections");
            sections.ScrollToEnd();
            SnapshotInput.Settle();
            return Lit(scene);
        });

        lit.ShouldBe("Storage");
    }

    [Fact]
    public async Task Show_brings_a_hidden_spell_back()
    {
        var hidden = await InSettingsAsync(scene =>
        {
            Click(scene, Reading(scene, "Hidden spells"));
            Click(scene, Reading(scene, "Show"));
            return scene.Shell.Settings.HiddenSpells.Count;
        });

        hidden.ShouldBe(0);
    }

    [Fact]
    public async Task Open_folder_opens_the_folder_of_its_line()
    {
        var (opened, library) = await InSettingsAsync(scene =>
        {
            Click(scene, Reading(scene, "Storage"));
            Click(scene, Reading(scene, "Open folder"));
            return (scene.Folders.Opened.ToArray(), scene.Shell.Settings.StorageFolders[0].Path);
        });

        opened.ShouldBe([library]);
    }

    [Fact]
    public async Task Reset_view_settings_asks_for_a_second_click()
    {
        var (afterFirst, afterSecond, open) = await InSettingsAsync(scene =>
        {
            Click(scene, Reading(scene, "Storage"));
            var reset = Named<Button>(scene, "ResetViewSettings");
            Click(scene, reset);
            var afterFirst = scene.Shell.Settings.HiddenSpells.Count;
            Click(scene, Named<Button>(scene, "ConfirmReset"));
            return (afterFirst, scene.Shell.Settings.HiddenSpells.Count, reset.Flyout!.IsOpen);
        });

        afterFirst.ShouldBe(1);
        afterSecond.ShouldBe(0);
        open.ShouldBeFalse();
    }
}
