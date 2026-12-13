using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Runwind.App.Snapshots;
using Runwind.Core.Time;
using Shouldly;

namespace Runwind.App.Tests;

// The spell icons on screen: a mark drawn as a glyph is drawn again as its icon when that arrives.
public partial class ReplayViewTests
{
    [Fact]
    public Task A_mark_is_drawn_again_from_glyph_to_icon_as_the_icon_arrives() => TestApp.OnUiThread(async () =>
    {
        using var scene = SnapshotScene.Create();
        scene.IconSource.Gate = new TaskCompletionSource();
        scene.SaveValidClient();
        await scene.Shell.StartAsync(CancellationToken.None);
        var replay = await scene.OpenDesignReplayAsync();
        scene.Window.Width = SnapshotRenderer.Width;
        scene.Window.Height = SnapshotRenderer.Height;
        scene.Window.Show();
        replay.SeekTo(new LogTime(652_000));
        SnapshotInput.Settle();
        var model = replay.Model;
        var glyphs = Frame(scene);

        scene.IconSource.Gate.SetResult();
        await replay.IconsTask;
        SnapshotInput.Settle();

        Frame(scene).ShouldNotBe(glyphs);
        replay.Model.ShouldBeSameAs(model);
        return true;
    });

    // The window as drawn, as a picture's bytes.
    private static byte[] Frame(SnapshotScene scene)
    {
        using var bitmap = scene.Window.CaptureRenderedFrame().ShouldNotBeNull();
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }
}
