using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.App.Controls.Video;
using Runwind.App.Snapshots;
using Runwind.Core.Footage;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Playback.Mpv;
using Shouldly;

namespace Runwind.App.Tests.Video;

public class VideoSurfaceTests
{
    // The placeholder under the surface: #08090a, from the design boards.
    private static readonly (byte R, byte G, byte B) Placeholder = (0x08, 0x09, 0x0a);

    private static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "clip-30fps-2s.mp4");

    private static readonly string SampleWithSound = Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", "clip-30fps-2s-sound.mp4");

    [Theory]
    [InlineData(VideoRenderMode.OpenGl)]
    [InlineData(VideoRenderMode.Software)]
    public Task With_no_player_the_placeholder_is_what_is_drawn(VideoRenderMode mode) => TestApp.OnUiThread(() =>
    {
        var window = Show(new VideoSurface { RenderMode = mode });

        CenterPixel(window).ShouldBe(Placeholder);
        return Task.FromResult(0);
    });

    [Theory]
    [InlineData(VideoRenderMode.OpenGl)]
    [InlineData(VideoRenderMode.Software)]
    public Task Without_libmpv_the_surface_stays_on_the_placeholder_and_nothing_throws(VideoRenderMode mode) => TestApp.OnUiThread(async () =>
    {
        await using var player = new MpvFootagePlayer(
            new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false),
            NoToolPrograms.Instance,
            new FakeLogger<MpvFootagePlayer>(),
            TimeProvider.System);

        var window = Show(new VideoSurface { Player = player, RenderMode = mode });

        CenterPixel(window).ShouldBe(Placeholder);
        return 0;
    });

    // The headless compositor can't share an OpenGL surface, and here there is no libmpv to draw in software either.
    [Fact]
    public Task Why_the_surface_gave_up_on_OpenGL_is_logged_even_when_software_cannot_draw_either() => TestApp.OnUiThread(async () =>
    {
        var logger = new FakeLogger<MpvFootagePlayer>();
        await using var player = new MpvFootagePlayer(
            new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false),
            NoToolPrograms.Instance,
            logger,
            TimeProvider.System);

        Show(new VideoSurface { Player = player, RenderMode = VideoRenderMode.OpenGl });

        logger.Collector.GetSnapshot().ShouldContain(record =>
            record.Level == LogLevel.Warning && record.Message.Contains("falls back to software rendering"));
        return 0;
    });

    // Software rendering draws in headless Avalonia, so this runs the whole path: libmpv, the render
    // API into a bitmap, and the bitmap on screen. (OpenGL can't be drawn headless: the video check
    // covers it on a real display.)
    [Fact]
    [Native]
    public Task The_software_surface_draws_the_paused_frame_opaque_and_redraws_it_after_a_resize() => TestApp.OnUiThread(async () =>
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
        var surface = new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software };
        var window = Show(surface);
        try
        {
            await player.OpenAsync(new FootageSource.LocalFile(Sample), CancellationToken.None);
            await player.SeekAsync(new FootageTime(1000), CancellationToken.None);

            // The testsrc pattern's centre is never the placeholder's near-black.
            var drawn = await WaitForPicture(window);
            drawn.ShouldNotBeNull("no video frame was drawn");
            drawn.Value.Alpha.ShouldBe((byte)255, "the unused fourth byte of a bgr0 frame must not become transparency");

            // Paused: mpv sends no new frame, so only the resize can bring the picture back. Let any
            // update mpv still has in flight arrive first, so that it can't be what brings it back.
            await Task.Delay(500);
            SnapshotInput.Settle();
            window.Width += 100;
            window.Height += 60;
            SnapshotInput.Settle();
            var redrawn = await WaitForPicture(window);
            redrawn.ShouldNotBeNull("the paused video went blank after a resize");
        }
        finally
        {
            // The surface lets go of mpv when its window closes, and must do so before the player goes.
            window.Close();
            SnapshotInput.Settle();
        }

        return 0;
    });

    // The Replay is left for Settings and come back to, which makes a new surface for the video that
    // was open. (Where the surface comes after the Footage was opened, as on mpv 0.40, it must show it too.)
    [Fact]
    [Native]
    public Task A_new_surface_shows_the_Footage_that_was_open_on_the_one_before() => TestApp.OnUiThread(async () =>
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
        var window = Show(new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software });
        try
        {
            (await player.OpenAsync(new FootageSource.LocalFile(SampleWithSound), CancellationToken.None)).ShouldBeOfType<FootagePlayerResult.Done>();
            await player.SeekAsync(new FootageTime(1000), CancellationToken.None);
            (await WaitForPicture(window)).ShouldNotBeNull("no video frame was drawn");

            window.Content = null;
            SnapshotInput.Settle();
            window.Content = new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software };
            SnapshotInput.Settle();

            (await WaitForPicture(window)).ShouldNotBeNull("the video stayed blank on the second surface");
            await Task.Delay(300);
            player.Position.Milliseconds.ShouldBeInRange(966, 1034);
            (await player.SeekAsync(new FootageTime(500), CancellationToken.None)).ShouldBeOfType<FootagePlayerResult.Done>();
        }
        finally
        {
            window.Close();
            SnapshotInput.Settle();
        }

        return 0;
    });

    // Detach: the video leaves the main window's surface for one in a window of its own, playing, and Dock takes it back.
    [Fact]
    [Native]
    public Task The_video_moves_to_a_surface_in_another_window_and_back_while_it_plays() => TestApp.OnUiThread(async () =>
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
        var main = Show(new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software });
        var other = Show(new Border());
        try
        {
            (await player.OpenAsync(new FootageSource.LocalFile(SampleWithSound), CancellationToken.None)).ShouldBeOfType<FootagePlayerResult.Done>();
            (await WaitForPicture(main)).ShouldNotBeNull("no video frame was drawn");
            await player.PlayAsync(CancellationToken.None);

            // The surface that has the video goes before the next one asks for the player.
            main.Content = null;
            SnapshotInput.Settle();
            other.Content = new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software };
            SnapshotInput.Settle();
            (await WaitForPicture(other)).ShouldNotBeNull("the video stayed blank in the window it moved to");
            player.IsPlaying.ShouldBeTrue();

            other.Content = null;
            SnapshotInput.Settle();
            main.Content = new VideoSurface { Player = player, RenderMode = VideoRenderMode.Software };
            SnapshotInput.Settle();
            (await WaitForPicture(main)).ShouldNotBeNull("the video stayed blank in the window it came back to");
            player.IsPlaying.ShouldBeTrue();
        }
        finally
        {
            other.Close();
            main.Close();
            SnapshotInput.Settle();
        }

        return 0;
    });

    // The headless compositor, like a software-rendered desktop, can't share an OpenGL surface.
    [Fact]
    [Native]
    public Task Where_OpenGL_cannot_be_shown_the_surface_draws_in_software() => TestApp.OnUiThread(async () =>
    {
        await using var player = new MpvFootagePlayer(new MpvPlayerOptions(), NoToolPrograms.Instance, new FakeLogger<MpvFootagePlayer>(), TimeProvider.System);
        var window = Show(new VideoSurface { Player = player, RenderMode = VideoRenderMode.OpenGl });
        try
        {
            await player.OpenAsync(new FootageSource.LocalFile(Sample), CancellationToken.None);
            await player.SeekAsync(new FootageTime(1000), CancellationToken.None);

            (await WaitForPicture(window)).ShouldNotBeNull("no video frame was drawn");
        }
        finally
        {
            window.Close();
            SnapshotInput.Settle();
        }

        return 0;
    });

    private static Window Show(Control content)
    {
        var window = new Window { Width = 320, Height = 180, Content = content };
        window.Show();
        window.SetRenderScaling(1.0);
        SnapshotInput.Settle();
        return window;
    }

    private static (byte R, byte G, byte B) CenterPixel(Window window)
    {
        var pixel = Pixel(window);
        return (pixel.Red, pixel.Green, pixel.Blue);
    }

    private static async Task<(byte Red, byte Green, byte Blue, byte Alpha)?> WaitForPicture(Window window)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            SnapshotInput.Settle();
            var pixel = Pixel(window);
            if ((pixel.Red, pixel.Green, pixel.Blue) != Placeholder)
            {
                return pixel;
            }

            await Task.Delay(50);
        }

        return null;
    }

    private static (byte Red, byte Green, byte Blue, byte Alpha) Pixel(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var locked = frame.Lock();
        var size = frame.PixelSize;
        var offset = (size.Height / 2 * locked.RowBytes) + (size.Width / 2 * 4);
        var bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(locked.Address + offset, bytes, 0, 4);

        return frame.Format == Avalonia.Platform.PixelFormat.Bgra8888
            ? (bytes[2], bytes[1], bytes[0], bytes[3])
            : (bytes[0], bytes[1], bytes[2], bytes[3]);
    }
}
