using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using VisualCheck.Controls;
using VisualCheck.ViewModels;

namespace VisualCheck.Tests;

public class ReplayScreenTests
{
    // 1) Plain capture: what an agent needs to *look* at the screen. Writes artifacts/*.png.
    [AvaloniaFact]
    public void Capture_main_window_to_png()
    {
        var window = new MainWindow { DataContext = DesignData.Create() };
        window.Show();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Directory.CreateDirectory("artifacts");
        frame!.Save("artifacts/main-window.png");
        Assert.Equal(1280, frame.PixelSize.Width);
    }

    // 2) A single custom-drawn control in isolation.
    [AvaloniaFact]
    public void Timeline_alone()
    {
        var vm = DesignData.Create();
        var window = new Window
        {
            Width = 800, Height = 80,
            Content = new TimelineControl { Duration = vm.Duration, Position = vm.Position, Events = vm.Events },
        };
        window.Show();
        Directory.CreateDirectory("artifacts");
        window.CaptureRenderedFrame()!.Save("artifacts/timeline.png");
    }

    // 3) Golden-image snapshot via Verify.Avalonia: *.verified.png next to this file, *.received.png on mismatch.
    [AvaloniaFact]
    public Task Replay_screen_snapshot()
    {
        var window = new MainWindow { DataContext = DesignData.Create() };
        window.Show();
        return Verify(window);
    }
}
