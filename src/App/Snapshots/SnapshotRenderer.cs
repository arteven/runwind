using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Skia;

namespace Runwind.App.Snapshots;

/// <summary>
/// Renders a <see cref="SnapshotState"/> to a bitmap: the real window at a fixed size and scale,
/// drawn by Skia with the embedded font, so the same state is the same pixels on every machine.
/// </summary>
public static class SnapshotRenderer
{
    public const int Width = 1280;
    public const int Height = 720;
    public const double Scale = 1.0;

    /// <summary>
    /// The headless Avalonia app. Skia draws real pixels (the default drawing backend draws none)
    /// and the Inter font is embedded, so no host font is involved. The app takes an empty container:
    /// each scene brings its own.
    /// </summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure(() => new App(new EmptyServices()))
            .UseSkia()
            .UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();

    /// <summary>Renders the state. Avalonia must already be set up, and this must run on its UI thread.</summary>
    public static async Task<WriteableBitmap> RenderAsync(SnapshotState state)
    {
        // A spinning ring would be at a different angle in every frame.
        Controls.StatusIcon.AnimateByDefault = false;
        using var scene = SnapshotScene.Create();
        await state.Arrange(scene);

        var main = scene.Window;
        var window = state.Capture?.Invoke(scene) ?? main;
        foreach (var shown in new[] { main, window }.Distinct())
        {
            shown.Width = Width;
            shown.Height = Height;
            shown.Show();
            shown.SetRenderScaling(Scale);
        }

        SnapshotInput.Settle();

        if (state.Interact is not null)
        {
            await state.Interact(scene);
            SnapshotInput.Settle();
        }

        return window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The window produced no frame: headless drawing must be off.");
    }

    /// <summary>Writes the bitmap as a PNG.</summary>
    public static void SavePng(Bitmap bitmap, Stream stream) => bitmap.Save(stream, new PngBitmapEncoderOptions());

    // App wants a container for its Serilog logger only; scenes never use it.
    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(Serilog.ILogger) ? Serilog.Core.Logger.None : null;
    }
}
