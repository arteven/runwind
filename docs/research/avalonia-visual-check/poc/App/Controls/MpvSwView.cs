using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace VisualCheck.Controls;

/// <summary>libmpv software render API into a WriteableBitmap: the "software fallback" from #7.
/// Needs no GL, so it also works on the headless platform.</summary>
public sealed unsafe class MpvSwView : Control
{
    public static readonly StyledProperty<string?> PathProperty =
        AvaloniaProperty.Register<MpvSwView, string?>(nameof(Path));
    public string? Path { get => GetValue(PathProperty); set => SetValue(PathProperty, value); }

    nint _mpv, _ctx;
    WriteableBitmap? _bmp;
    public int FramesRendered { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Path is null || !IsVisible || _mpv != 0) return;
        _mpv = Mpv.CreatePlayer();
        var api = Marshal.StringToCoTaskMemUTF8("sw");
        var ps = stackalloc Mpv.RenderParam[]
        {
            new() { Type = Mpv.ParamApiType, Data = (void*)api },
            new() { Type = Mpv.ParamInvalid },
        };
        var rc = Mpv.RenderContextCreate(out _ctx, _mpv, ps);
        Marshal.FreeCoTaskMem(api);
        Console.Error.WriteLine($"[MpvSwView] mpv_render_context_create(sw) = {rc}");
        Mpv.RegisterUpdate(_ctx, () => Dispatcher.UIThread.Post(RenderFrame));
        Mpv.Cmd(_mpv, "loadfile", Path);
    }

    /// <summary>Pull the current frame into the bitmap. Public so a snapshot can force it synchronously.</summary>
    public void RenderFrame()
    {
        if (_ctx == 0 || Bounds.Width < 1) return;
        var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
        if (_bmp is null || _bmp.PixelSize != size)
            _bmp = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = _bmp.Lock())
        {
            var sz = stackalloc int[] { size.Width, size.Height };
            var fmt = Marshal.StringToCoTaskMemUTF8("bgr0");
            nuint stride = (nuint)fb.RowBytes;
            var ps = stackalloc Mpv.RenderParam[]
            {
                new() { Type = Mpv.ParamSwSize, Data = sz },
                new() { Type = Mpv.ParamSwFormat, Data = (void*)fmt },
                new() { Type = Mpv.ParamSwStride, Data = &stride },
                new() { Type = Mpv.ParamSwPointer, Data = (void*)fb.Address },
                new() { Type = Mpv.ParamInvalid },
            };
            if (Mpv.RenderContextRender(_ctx, ps) >= 0) FramesRendered++;
            // "bgr0": the 4th byte is unspecified garbage (render.h), so force it opaque.
            var px = (uint*)fb.Address;
            for (var y = 0; y < size.Height; y++, px = (uint*)((byte*)px + fb.RowBytes))
                for (var x = 0; x < size.Width; x++) px[x] |= 0xFF000000;
            Marshal.FreeCoTaskMem(fmt);
        }
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Dispatcher.UIThread.Post(RenderFrame); }

    public override void Render(DrawingContext ctx)
    {
        if (_bmp is not null) ctx.DrawImage(_bmp, new Rect(Bounds.Size));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_ctx != 0) Mpv.RenderContextFree(_ctx);
        if (_mpv != 0) Mpv.TerminateDestroy(_mpv);
        _ctx = _mpv = 0;
    }
}
