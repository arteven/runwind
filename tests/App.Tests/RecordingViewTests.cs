using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.Core.Settings;
using Shouldly;

namespace Runwind.App.Tests;

// The Auto-record switch on the Library bar and Settings → Recording, in a real (headless) window.
public class RecordingViewTests
{
    private static Task<T> InWindowAsync<T>(RecorderSettings? saved, Func<SnapshotScene, T> body) => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.SaveValidClient();
        scene.RecorderSettingsStore.Saved = saved ?? new RecorderSettings();
        await scene.Shell.StartAsync(CancellationToken.None);
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        SnapshotInput.Settle();
        return body(scene);
    });

    private static T Named<T>(SnapshotScene scene, string name)
        where T : Control =>
        scene.Window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Click(SnapshotScene scene, Control control)
    {
        // The page is longer than the window: the control is scrolled into view, as a person would, before it is clicked.
        control.BringIntoView();
        SnapshotInput.Settle();
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), scene.Window)!.Value;
        scene.Window.MouseMove(middle);
        SnapshotInput.Settle();
        scene.Window.MouseDown(middle, MouseButton.Left);
        scene.Window.MouseUp(middle, MouseButton.Left);
        SnapshotInput.Settle();
    }

    [Fact]
    public async Task The_video_and_audio_lines_follow_the_free_space_floor_in_the_spec_order_and_a_choice_reaches_the_settings()
    {
        var (order, format) = await InWindowAsync(new RecorderSettings(AutoRecord: true), scene =>
        {
            scene.Shell.Library.OpenSettingsCommand.Execute(null);
            SnapshotInput.Settle();
            string[] names = ["FreeSpaceFloorGb", "Resolution", "FrameRate", "Codec", "Quality", "Sound", "Microphone", "AppliesFromNextKey", "TailSeconds"];
            var rows = names.Select(name => scene.Window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == name)).ToList();
            var tops = rows.Select(row => row.TranslatePoint(default, scene.Window)!.Value.Y).ToList();
            var combo = Named<ComboBox>(scene, "Quality");
            combo.SelectedIndex = 3;
            SnapshotInput.Settle();
            return (tops.SequenceEqual(tops.Order()), scene.Shell.Settings.VideoAudio.Quality.Label);
        });

        order.ShouldBeTrue();
        format.ShouldBe("Ultra");
    }

    [Fact]
    public async Task The_switch_is_muted_when_off_teal_when_on_and_clicking_it_flips_the_setting()
    {
        var (before, after, saved) = await InWindowAsync(null, scene =>
        {
            var button = Named<Button>(scene, "AutoRecord");
            var before = button.Classes.Contains("on");
            Click(scene, button);
            return (before, button.Classes.Contains("on"), scene.Shell.Library.Recording.AutoRecord);
        });

        before.ShouldBeFalse();
        after.ShouldBeTrue();
        saved.ShouldBeTrue();
    }

    [Fact]
    public async Task The_switch_tooltip_says_whether_Auto_record_is_on_or_off()
    {
        var (off, on) = await InWindowAsync(null, scene =>
        {
            var button = Named<Button>(scene, "AutoRecord");
            var off = ToolTip.GetTip(button);
            Click(scene, button);
            return (off, ToolTip.GetTip(button));
        });

        off.ShouldBe("Auto-record off");
        on.ShouldBe("Auto-record on");
    }

    [Fact]
    public async Task The_Settings_line_is_the_same_setting_and_with_it_off_only_that_line_shows()
    {
        var (offDetails, onDetails, switched) = await InWindowAsync(null, scene =>
        {
            scene.Shell.Library.OpenSettingsCommand.Execute(null);
            SnapshotInput.Settle();
            var details = Named<StackPanel>(scene, "RecordingDetails");
            var offDetails = details.IsEffectivelyVisible;
            scene.Shell.Library.Recording.ToggleAutoRecordCommand.Execute(null);
            SnapshotInput.Settle();
            return (offDetails, details.IsEffectivelyVisible, Named<ToggleSwitch>(scene, "AutoRecordSwitch").IsChecked);
        });

        offDetails.ShouldBeFalse();
        onDetails.ShouldBeTrue();
        switched.ShouldBe(true);
    }

    [Fact]
    public async Task The_folder_problem_shows_under_the_folder_line_only_while_Auto_record_is_on()
    {
        var (shown, hidden) = await InWindowAsync(new RecorderSettings(AutoRecord: true), scene =>
        {
            scene.RecordingsFolder.Unwritable.Add(SnapshotScene.DefaultRecordingsFolder);
            scene.Shell.Library.OpenSettingsCommand.Execute(null);
            scene.Shell.Settings.Recording.CheckTask.GetAwaiter().GetResult();
            SnapshotInput.Settle();
            var error = Named<TextBlock>(scene, "RecordingsFolderError");
            var shown = (error.IsEffectivelyVisible, error.Text);
            scene.Shell.Library.Recording.ToggleAutoRecordCommand.Execute(null);
            SnapshotInput.Settle();
            return (shown, error.IsEffectivelyVisible);
        });

        shown.IsEffectivelyVisible.ShouldBeTrue();
        shown.Text.ShouldBe($"Can't write to ~{Path.DirectorySeparatorChar}Videos{Path.DirectorySeparatorChar}Runwind");
        hidden.ShouldBeFalse();
    }

    [Fact]
    public async Task Add_puts_up_the_name_field_and_Your_characters_shows_the_character_added()
    {
        var (before, field, after, text) = await InWindowAsync(new RecorderSettings(AutoRecord: true, YourCharacters: ["Pookiexo"]), scene =>
        {
            scene.Shell.Library.OpenSettingsCommand.Execute(null);
            SnapshotInput.Settle();
            var box = Named<TextBox>(scene, "NewCharacter");
            var before = box.IsEffectivelyVisible;
            Click(scene, Named<Button>(scene, "AddCharacter"));
            var field = box.IsEffectivelyVisible;
            scene.Shell.Settings.Recording.NewCharacter = "Brannox";
            Click(scene, Named<Button>(scene, "ConfirmAddCharacter"));
            return (before, field, box.IsEffectivelyVisible, Named<TextBlock>(scene, "YourCharacters").Text);
        });

        before.ShouldBeFalse();
        field.ShouldBeTrue();
        after.ShouldBeFalse();
        text.ShouldBe("Pookiexo, Brannox");
    }

    [Fact]
    public async Task The_person_icon_shows_on_the_rows_of_a_character_of_yours_with_its_tooltip()
    {
        var (icons, tips) = await InWindowAsync(new RecorderSettings(YourCharacters: ["Healer1"]), scene =>
        {
            scene.OpenDesignRunsAsync().GetAwaiter().GetResult();
            SnapshotInput.Settle();
            var shown = scene.Window.GetVisualDescendants().OfType<Border>().Where(border => border.Name == "YouIcon" && border.IsEffectivelyVisible).ToList();
            return (shown.Count, shown.Select(icon => ToolTip.GetTip(icon)).Distinct().ToList());
        });

        icons.ShouldBe(3);
        tips.ShouldBe(["You played · Healer1"]);
    }
}
