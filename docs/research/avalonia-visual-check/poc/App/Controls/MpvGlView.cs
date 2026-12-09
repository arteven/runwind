using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;

namespace VisualCheck.Controls;

/// <summary>libmpv render API (OpenGL) into Avalonia's OpenGlControlBase: the path chosen in #7.</summary>
public sealed unsafe class MpvGlView : OpenGlControlBase
{
    public static readonly StyledProperty<string?> PathProperty =
        AvaloniaProperty.Register<MpvGlView, string?>(nameof(Path));
    public string? Path { get => GetValue(PathProperty); set => SetValue(PathProperty, value); }

    nint _mpv, _ctx;
    static GlInterface? s_gl;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void* GetProc(void* _, byte* name) => (void*)s_gl!.GetProcAddress(Marshal.PtrToStringUTF8((nint)name)!);

    protected override void OnOpenGlInit(GlInterface gl)
    {
        Console.Error.WriteLine($"[MpvGlView] OnOpenGlInit: GL {gl.ContextInfo.Version}");
        if (Path is null || !IsVisible) return;
        s_gl = gl;
        _mpv = Mpv.CreatePlayer();
        var api = Marshal.StringToCoTaskMemUTF8("opengl");
        var init = new Mpv.OpenGlInitParams { GetProcAddress = &GetProc };
        var ps = stackalloc Mpv.RenderParam[]
        {
            new() { Type = Mpv.ParamApiType, Data = (void*)api },
            new() { Type = Mpv.ParamOpenGlInitParams, Data = &init },
            new() { Type = Mpv.ParamInvalid },
        };
        var rc = Mpv.RenderContextCreate(out _ctx, _mpv, ps);
        Marshal.FreeCoTaskMem(api);
        Console.Error.WriteLine($"[MpvGlView] mpv_render_context_create = {rc}");
        Mpv.RegisterUpdate(_ctx, () => Dispatcher.UIThread.Post(RequestNextFrameRendering));
        Mpv.Cmd(_mpv, "loadfile", Path);
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_ctx == 0) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var fbo = new Mpv.OpenGlFbo { Fbo = fb, W = (int)(Bounds.Width * scale), H = (int)(Bounds.Height * scale) };
        int flip = 1;
        var ps = stackalloc Mpv.RenderParam[]
        {
            new() { Type = Mpv.ParamOpenGlFbo, Data = &fbo },
            new() { Type = Mpv.ParamFlipY, Data = &flip },
            new() { Type = Mpv.ParamInvalid },
        };
        Mpv.RenderContextRender(_ctx, ps);
    }

    // A paused player sends no updates, so redraw on resize or the new FBO stays empty.
    protected override void OnSizeChanged(Avalonia.Controls.SizeChangedEventArgs e) { base.OnSizeChanged(e); RequestNextFrameRendering(); }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_ctx != 0) Mpv.RenderContextFree(_ctx);
        if (_mpv != 0) Mpv.TerminateDestroy(_mpv);
        _ctx = _mpv = 0;
    }
}
