using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Runwind.Playback.Mpv;

namespace Runwind.App.Controls.Video;

/// <summary>
/// The fallback when OpenGL does not work: mpv draws each frame on the CPU into a bitmap, which this
/// control then draws. Slower than OpenGL, and the same player and the same Sync behaviour.
/// </summary>
internal sealed class MpvSoftwareSurface(MpvFootagePlayer player, string? fallbackReason = null) : Control, IVideoRenderSurface
{
    private MpvRenderContext? _context;
    private WriteableBitmap? _bitmap;
    private long _framesRendered;
    private volatile bool _captureCenterPixel;

    public long FramesRendered => Interlocked.Read(ref _framesRendered);

    public string? Failure { get; private set; }

    public bool CaptureCenterPixel
    {
        get => _captureCenterPixel;
        set => _captureCenterPixel = value;
    }

    public (byte Red, byte Green, byte Blue)? CenterPixel { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        switch (player.CreateSoftwareRenderContext(fallbackReason))
        {
            case RenderContextResult.Created created:
                _context = created.Context;
                _context.SetUpdateCallback(() => Dispatcher.UIThread.Post(RenderFrame, DispatcherPriority.Render));
                RenderFrame();
                break;
            case RenderContextResult.Unavailable unavailable:
                Failure = unavailable.Reason;
                break;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _context?.Dispose();
        _context = null;
        _bitmap?.Dispose();
        _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }

    // A new bitmap of the new size, drawn into at once: mpv does not redraw a paused video by itself.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _bitmap?.Dispose();
        _bitmap = null;
        RenderFrame();
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is not null)
        {
            context.DrawImage(_bitmap, new Rect(_bitmap.Size), new Rect(Bounds.Size));
        }
    }

    // bgr0: blue, green, red, then the unused byte.
    private static unsafe (byte, byte, byte) ReadCenterPixel(ILockedFramebuffer frame)
    {
        var pixel = (byte*)frame.Address + (frame.Size.Height / 2 * frame.RowBytes) + (frame.Size.Width / 2 * 4);
        return (pixel[2], pixel[1], pixel[0]);
    }

    private void RenderFrame()
    {
        if (_context is null)
        {
            return;
        }

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var size = new PixelSize((int)Math.Ceiling(Bounds.Width * scaling), (int)Math.Ceiling(Bounds.Height * scaling));
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // Opaque, and the render call fills the alpha byte: mpv's `bgr0` frames carry no alpha of their own.
        _bitmap ??= new WriteableBitmap(size, new Vector(96 * scaling, 96 * scaling), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var frame = _bitmap.Lock())
        {
            _context.RenderSoftware(frame.Size.Width, frame.Size.Height, frame.Address, frame.RowBytes);
            if (CaptureCenterPixel)
            {
                CenterPixel = ReadCenterPixel(frame);
            }
        }

        Interlocked.Increment(ref _framesRendered);
        InvalidateVisual();
    }
}
