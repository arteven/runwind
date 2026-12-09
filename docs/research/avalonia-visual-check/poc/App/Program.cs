using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using VisualCheck.Controls;
using VisualCheck.ViewModels;

namespace VisualCheck;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var i = Array.IndexOf(args, "--snapshot");
        if (i >= 0) return Snapshot(args[i + 1], Opt(args, "--scale", 1.0), Opt(args, "--width", 1280), Opt(args, "--height", 720));
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Used by the real app and by the IDE / standalone previewer (Avalonia.Designer.HostApp looks for this method).
    public static AppBuilder BuildAvaloniaApp()
    {
        var b = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        // Under Xvfb the only GL is Mesa llvmpipe, which Avalonia blacklists for GLX by default
        // (X11PlatformOptions.GlxRendererBlacklist), so OpenGlControlBase never initializes.
        // VISUALCHECK_X11_GL=glx|egl forces a GL backend for screenshot runs.
        switch (Environment.GetEnvironmentVariable("VISUALCHECK_X11_GL"))
        {
            case "glx": b = b.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Glx], GlxRendererBlacklist = [] }); break;
            case "egl": b = b.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Egl] }); break;
        }
        return b;
    }

    // Headless + Skia: real pixels, no display server, no GPU.
    public static AppBuilder BuildHeadless() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();

    /// <summary>Render the main window with sample data to a PNG, then exit. An agent's "look at it" command.</summary>
    static int Snapshot(string path, double scale, double width, double height)
    {
        BuildHeadless().SetupWithoutStarting();
        var window = new MainWindow { DataContext = DesignData.Create(), Width = width, Height = height };
        window.Show();
        if (scale != 1.0) window.SetRenderScaling(scale);
        Dispatcher.UIThread.RunJobs();

        // libmpv software path: give mpv a moment to decode the first frame, then pull it synchronously.
        var sw = window.SwVideo;
        if (sw is { IsVisible: true })
        {
            var until = DateTime.UtcNow.AddSeconds(5);
            while (sw.FramesRendered == 0 && DateTime.UtcNow < until)
            {
                Thread.Sleep(100);
                Dispatcher.UIThread.RunJobs();
            }
            Thread.Sleep(500);
            sw.RenderFrame();
            Console.Error.WriteLine($"[snapshot] sw frames rendered: {sw.FramesRendered}");
        }

        var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame (UseHeadlessDrawing must be false)");
        frame.Save(path);
        Console.WriteLine($"wrote {path} ({frame.PixelSize.Width}x{frame.PixelSize.Height})");
        window.Close();
        return 0;
    }

    static double Opt(string[] a, string name, double d) { var i = Array.IndexOf(a, name); return i >= 0 ? double.Parse(a[i + 1], System.Globalization.CultureInfo.InvariantCulture) : d; }
}
