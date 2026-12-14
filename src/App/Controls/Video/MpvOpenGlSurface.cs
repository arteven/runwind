using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using Runwind.Playback.Mpv;

namespace Runwind.App.Controls.Video;

/// <summary>
/// Draws mpv's frames into Avalonia's own OpenGL surface, through mpv's render API. There is no child
/// window, so the controls drawn over the video stay Avalonia's.
/// </summary>
internal sealed class MpvOpenGlSurface(MpvFootagePlayer player) : OpenGlControlBase, IVideoRenderSurface
{
    private const int GlRenderer = 0x1F01;

    private MpvRenderContext? _context;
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

    protected override void OnOpenGlInit(GlInterface gl)
    {
        var result = player.CreateOpenGlRenderContext(gl.GetProcAddress, X11Display.Get(), gl.GetString(GlRenderer), X11Display.Problem);
        switch (result)
        {
            case RenderContextResult.Created created:
                _context = created.Context;
                // mpv calls this from its own thread when a new frame is ready; render on the UI thread.
                _context.SetUpdateCallback(() => Dispatcher.UIThread.Post(RequestNextFrameRendering, DispatcherPriority.Render));
                break;
            case RenderContextResult.Unavailable unavailable:
                Failure = unavailable.Reason;
                break;
        }
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _context?.Dispose();
        _context = null;
    }

    // Draws on every render, new frame or not: a paused video is not redrawn by mpv after the window
    // is resized, so the redraw asked for here is what keeps it from going black.
    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_context is null)
        {
            return;
        }

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var width = (int)Math.Ceiling(Bounds.Width * scaling);
        var height = (int)Math.Ceiling(Bounds.Height * scaling);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        gl.Viewport(0, 0, width, height);
        _context.RenderOpenGl(fb, width, height);
        Interlocked.Increment(ref _framesRendered);
        if (CaptureCenterPixel)
        {
            CenterPixel = ReadCenterPixel(gl, fb, width, height);
        }
    }

    // One pixel read back from what was just drawn, so the video check can tell a picture from a black window.
    private static unsafe (byte, byte, byte) ReadCenterPixel(GlInterface gl, int framebuffer, int width, int height)
    {
        const int GlRgba = 0x1908;
        const int GlUnsignedByte = 0x1401;
        const int GlFramebuffer = 0x8D40;
        var pixel = stackalloc byte[4];
        gl.BindFramebuffer(GlFramebuffer, framebuffer);
        gl.ReadPixels(width / 2, height / 2, 1, 1, GlRgba, GlUnsignedByte, (nint)pixel);
        return (pixel[0], pixel[1], pixel[2]);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        RequestNextFrameRendering();
    }
}
