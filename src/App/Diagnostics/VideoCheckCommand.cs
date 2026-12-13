using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.X11;
using Microsoft.Extensions.Logging;
using Runwind.App.Controls.Video;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Playback.Mpv;
using Serilog;
using Serilog.Extensions.Logging;

namespace Runwind.App.Diagnostics;

/// <summary>
/// <c>runwind --video-check &lt;clip&gt; [--render opengl|software] [--egl] [--seconds N]</c>: plays a clip in a
/// real window through the video surface and reports whether frames were drawn. It is how the OpenGL and
/// software render modes are tried on a real desktop (and under Xvfb), and what picks the default render mode.
/// It touches no settings, credentials or network.
/// </summary>
public static class VideoCheckCommand
{
    public const string Flag = "--video-check";

    public static bool Handles(IReadOnlyList<string> args) => args.Count > 0 && args[0] == Flag;

    /// <summary>Runs the check and returns the exit code: 0 frames were drawn, 1 none were, 2 bad arguments.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var rest = args.Skip(1).ToList();
        var render = TakeOption(rest, "--render") ?? "opengl";
        var seconds = int.TryParse(TakeOption(rest, "--seconds"), out var parsed) ? parsed : 3;
        var egl = rest.Remove("--egl");
        if (rest.Count != 1 || !Enum.TryParse<VideoRenderMode>(render, ignoreCase: true, out var mode) || !Enum.IsDefined(mode))
        {
            error.WriteLine($"Usage: runwind {Flag} <clip> [--render opengl|software] [--egl] [--seconds N]");
            return 2;
        }

        var clip = Path.GetFullPath(rest[0]);
        if (!File.Exists(clip))
        {
            error.WriteLine($"No such clip: {clip}");
            return 2;
        }

        using var logger = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Console().CreateLogger();
        using var loggerFactory = new SerilogLoggerFactory(logger);
        var player = new MpvFootagePlayer(new MpvPlayerOptions(), NoToolPrograms.Instance, loggerFactory.CreateLogger<MpvFootagePlayer>(), TimeProvider.System);

        var exitCode = 1;
        var builder = AppBuilder.Configure<Application>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions
            {
                RenderingMode = egl
                    ? [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software]
                    : [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software],
            });

        var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnMainWindowClose };
        builder.SetupWithLifetime(lifetime);

        var surface = new VideoSurface { Player = player, RenderMode = mode };
        var window = new Window { Title = "Runwind video check", Width = 960, Height = 540, Content = surface };
        lifetime.MainWindow = window;
        window.Opened += async (_, _) =>
        {
            try
            {
                exitCode = await CheckAsync(player, surface, window, clip, mode, egl, seconds, output);
            }
            catch (Exception ex)
            {
                error.WriteLine($"The check failed: {ex}");
                exitCode = 1;
            }
            finally
            {
                lifetime.Shutdown(exitCode);
            }
        };

        var started = lifetime.Start([]);
        exitCode = exitCode == 0 ? 0 : started;
        player.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return exitCode;
    }

    private static async Task<int> CheckAsync(
        MpvFootagePlayer player, VideoSurface surface, Window window, string clip, VideoRenderMode mode, bool egl, int seconds, TextWriter output)
    {
        output.WriteLine($"Render mode: {mode}; X11 rendering: {(egl ? "EGL first" : "GLX first")}");
        await Task.Delay(500);

        var opened = await player.OpenAsync(new FootageSource.LocalFile(clip), CancellationToken.None);
        output.WriteLine($"Open: {opened}");
        if (opened is not FootagePlayerResult.Done)
        {
            return 1;
        }

        if (surface.Surface is { } drawing)
        {
            drawing.CaptureCenterPixel = true;
        }

        await player.PlayAsync(CancellationToken.None);
        var clock = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        var frames = surface.Surface?.FramesRendered ?? 0;
        output.WriteLine($"Played {clock.Elapsed.TotalSeconds:F1} s: {frames} frames drawn ({frames / clock.Elapsed.TotalSeconds:F1} per second)");
        output.WriteLine($"Position after playing: {player.Position}");
        var centre = surface.Surface?.CenterPixel;
        var drawsPicture = centre is { } rgb && (rgb.Red | rgb.Green | rgb.Blue) != 0;
        output.WriteLine($"Centre pixel (RGB): {(centre is { } c ? $"{c.Red}, {c.Green}, {c.Blue}" : "none")}{(drawsPicture ? string.Empty : "  <- black")}");
        output.WriteLine($"Decoder: {player.ReadProperty("video-codec")}; hwdec: {player.ReadProperty("hwdec-current") ?? "none"}");
        output.WriteLine($"Dropped frames: {player.ReadProperty("frame-drop-count")}; late frames: {player.ReadProperty("vo-delayed-frame-count")}");

        // Paused, the video must still be redrawn when the window is resized.
        await player.PauseAsync(CancellationToken.None);
        await player.SeekAsync(new FootageTime(1000), CancellationToken.None);
        await Task.Delay(300);
        var before = surface.Surface?.FramesRendered ?? 0;
        await Dispatcher.UIThread.InvokeAsync(() => window.Width += 120);
        await Task.Delay(500);
        var redrawn = (surface.Surface?.FramesRendered ?? 0) > before;
        output.WriteLine($"Paused redraw after a resize: {(redrawn ? "yes" : "NO")}");

        if (surface.Surface?.Failure is { } failure)
        {
            output.WriteLine($"The surface could not start: {failure}");
        }

        var ok = frames > 0 && drawsPicture && redrawn;
        output.WriteLine(ok ? "RESULT: ok" : "RESULT: failed");
        return ok ? 0 : 1;
    }

    private static string? TakeOption(List<string> args, string name)
    {
        var index = args.IndexOf(name);
        if (index < 0 || index + 1 >= args.Count)
        {
            return null;
        }

        var value = args[index + 1];
        args.RemoveRange(index, 2);
        return value;
    }
}
