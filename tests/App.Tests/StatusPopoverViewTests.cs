using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Runwind.App.Snapshots;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.App.Tests;

// The status popover in a real (headless) window.
public class StatusPopoverViewTests
{
    [Fact]
    public async Task Every_game_data_source_s_name_shows_in_full()
    {
        var names = await TestApp.OnUiThread(async () =>
        {
            using var scene = SnapshotScene.Create();
            scene.SaveValidClient();
            await scene.Shell.StartAsync(CancellationToken.None);
            scene.Window.Width = SnapshotRenderer.Width;
            scene.Window.Height = SnapshotRenderer.Height;
            scene.Window.Show();
            SnapshotInput.Settle();
            scene.Shell.StatusBar.IsOpen = true;
            SnapshotInput.Settle();

            return scene.Window.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.DataContext is GameDataSourceViewModel source && block.Text == source.Name)
                .Select(block => (block.Text, Given: block.Bounds.Width, Needs: WidthOf(block)))
                .ToList();
        });

        names.Select(name => name.Text).ShouldContain("BigWigs + LittleWigs");
        names.Select(name => name.Text).ShouldContain("Mythic Dungeon Tools");
        names.Where(name => name.Given < name.Needs - 0.5).ShouldBeEmpty();
    }

    // How wide the text is with all the room it wants.
    private static double WidthOf(TextBlock shown)
    {
        var free = new TextBlock { Text = shown.Text, FontFamily = shown.FontFamily, FontSize = shown.FontSize, FontWeight = shown.FontWeight };
        free.Measure(Size.Infinity);
        return free.DesiredSize.Width;
    }
}
