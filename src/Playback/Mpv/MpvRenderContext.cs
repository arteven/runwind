using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Runwind.Playback.Mpv;

/// <summary>What happened when a video surface asked for a render context.</summary>
public abstract record RenderContextResult
{
    private RenderContextResult() { }

    public sealed record Created(MpvRenderContext Context) : RenderContextResult;

    /// <summary>libmpv is missing, or refused the surface. The surface stays on its placeholder.</summary>
    public sealed record Unavailable(string Reason) : RenderContextResult;
}

/// <summary>
/// mpv's render API: how a video surface in the window gets the frames to draw. The surface owns it:
/// it creates it on its render thread (for OpenGL, with the GL context current) and disposes it there,
/// before the player is disposed.
/// </summary>
public sealed unsafe class MpvRenderContext : IDisposable
{
    private readonly nint _context;
    private readonly GCHandle _self;
    private readonly Action _onLeaving;
    private readonly Action _onFreed;
    private GCHandle _procAddress;
    private Action? _onUpdate;
    private bool _disposed;

    private MpvRenderContext(nint context, GCHandle procAddress, Action onLeaving, Action onFreed)
    {
        _context = context;
        _onLeaving = onLeaving;
        _onFreed = onFreed;
        _self = GCHandle.Alloc(this);
        _procAddress = procAddress;
    }

    internal static RenderContextResult CreateOpenGl(
        nint mpv, Func<string, nint> getProcAddress, nint x11Display, ILogger logger, Action onLeaving, Action onFreed)
    {
        // Kept alive for as long as the context: mpv may call it again after creation.
        var procAddressHandle = GCHandle.Alloc(getProcAddress);
        {
            var init = new MpvNative.OpenGlInitParams
            {
                GetProcAddress = &ResolveProcAddress,
                GetProcAddressContext = (void*)GCHandle.ToIntPtr(procAddressHandle),
            };
            fixed (byte* api = "opengl\0"u8)
            {
                var display = x11Display;
                var parameters = stackalloc MpvNative.RenderParam[4];
                parameters[0] = new() { Type = MpvNative.RenderParamApiType, Data = api };
                parameters[1] = new() { Type = MpvNative.RenderParamOpenGlInitParams, Data = &init };
                parameters[2] = x11Display != 0
                    ? new() { Type = MpvNative.RenderParamX11Display, Data = (void*)display }
                    : new() { Type = MpvNative.RenderParamInvalid };
                parameters[3] = new() { Type = MpvNative.RenderParamInvalid };

                return Create(mpv, parameters, procAddressHandle, logger, "OpenGL", onLeaving, onFreed);
            }
        }
    }

    internal static RenderContextResult CreateSoftware(nint mpv, ILogger logger, Action onLeaving, Action onFreed)
    {
        fixed (byte* api = "sw\0"u8)
        {
            var parameters = stackalloc MpvNative.RenderParam[2];
            parameters[0] = new() { Type = MpvNative.RenderParamApiType, Data = api };
            parameters[1] = new() { Type = MpvNative.RenderParamInvalid };
            return Create(mpv, parameters, default, logger, "software", onLeaving, onFreed);
        }
    }

    private static RenderContextResult Create(
        nint mpv, MpvNative.RenderParam* parameters, GCHandle procAddress, ILogger logger, string api, Action onLeaving, Action onFreed)
    {
        nint context;
        var error = MpvNative.mpv_render_context_create(&context, mpv, parameters);
        if (error < 0)
        {
            var reason = $"mpv refused the {api} render context: {MpvNative.ErrorText(error)}";
            logger.LogWarning("mpv refused the {Api} render context: {Reason}", api, MpvNative.ErrorText(error));
            if (procAddress.IsAllocated)
            {
                procAddress.Free();
            }

            return new RenderContextResult.Unavailable(reason);
        }

        logger.LogInformation("Created the {Api} render context", api);
        return new RenderContextResult.Created(new MpvRenderContext(context, procAddress, onLeaving, onFreed));
    }

    /// <summary>
    /// Called when mpv has something new to draw. It runs on an mpv thread: do nothing here but ask the
    /// UI thread to render, and never call back into this context.
    /// </summary>
    public void SetUpdateCallback(Action? onUpdate)
    {
        _onUpdate = onUpdate;
        MpvNative.mpv_render_context_set_update_callback(
            _context,
            onUpdate is null ? null : &OnUpdate,
            onUpdate is null ? null : (void*)GCHandle.ToIntPtr(_self));
    }

    /// <summary>
    /// Draws the current frame into the OpenGL framebuffer <paramref name="framebuffer"/> of the given
    /// pixel size. Draws even when nothing is new, which is how a paused video is redrawn after a resize.
    /// </summary>
    public void RenderOpenGl(int framebuffer, int width, int height)
    {
        var fbo = new MpvNative.OpenGlFbo { Fbo = framebuffer, Width = width, Height = height };
        var flipY = 1;
        // Don't wait for the frame's target time: Avalonia paces the frames and the UI thread is rendering.
        var blockForTargetTime = 0;
        var parameters = stackalloc MpvNative.RenderParam[4];
        parameters[0] = new() { Type = MpvNative.RenderParamOpenGlFbo, Data = &fbo };
        parameters[1] = new() { Type = MpvNative.RenderParamFlipY, Data = &flipY };
        parameters[2] = new() { Type = MpvNative.RenderParamBlockForTargetTime, Data = &blockForTargetTime };
        parameters[3] = new() { Type = MpvNative.RenderParamInvalid };

        MpvNative.mpv_render_context_update(_context);
        MpvNative.mpv_render_context_render(_context, parameters);
        MpvNative.mpv_render_context_report_swap(_context);
    }

    /// <summary>
    /// Draws the current frame into <paramref name="pixels"/> as <c>Bgra8888</c>, fully opaque. mpv draws
    /// <c>bgr0</c>, whose fourth byte is not alpha and is left at 0, so it is set to 255 here: a bitmap
    /// that kept mpv's 0 would draw as transparent wherever the alpha is looked at.
    /// </summary>
    public void RenderSoftware(int width, int height, nint pixels, int stride)
    {
        var size = stackalloc int[2] { width, height };
        var strideBytes = (nuint)stride;
        fixed (byte* format = "bgr0\0"u8)
        {
            var parameters = stackalloc MpvNative.RenderParam[5];
            parameters[0] = new() { Type = MpvNative.RenderParamSwSize, Data = size };
            parameters[1] = new() { Type = MpvNative.RenderParamSwFormat, Data = format };
            parameters[2] = new() { Type = MpvNative.RenderParamSwStride, Data = &strideBytes };
            parameters[3] = new() { Type = MpvNative.RenderParamSwPointer, Data = (void*)pixels };
            parameters[4] = new() { Type = MpvNative.RenderParamInvalid };

            MpvNative.mpv_render_context_update(_context);
            MpvNative.mpv_render_context_render(_context, parameters);
        }

        MakeOpaque((byte*)pixels, width, height, stride);
    }

    private static void MakeOpaque(byte* pixels, int width, int height, int stride)
    {
        for (var y = 0; y < height; y++)
        {
            var row = (uint*)(pixels + ((long)y * stride));
            for (var x = 0; x < width; x++)
            {
                row[x] |= 0xFF000000u;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        // Told before the free, so that when mpv reports the video ended, the player already knows the surface
        // is going. And after it, so that the player never counts the context gone while it still exists.
        _onLeaving();
        MpvNative.mpv_render_context_set_update_callback(_context, null, null);
        MpvNative.mpv_render_context_free(_context);
        _onFreed();
        _self.Free();
        if (_procAddress.IsAllocated)
        {
            _procAddress.Free();
        }
    }

    [UnmanagedCallersOnly]
    private static void OnUpdate(void* context)
    {
        if (GCHandle.FromIntPtr((nint)context).Target is MpvRenderContext self)
        {
            self._onUpdate?.Invoke();
        }
    }

    [UnmanagedCallersOnly]
    private static void* ResolveProcAddress(void* context, byte* name)
    {
        var resolve = (Func<string, nint>)GCHandle.FromIntPtr((nint)context).Target!;
        return (void*)resolve(Marshal.PtrToStringUTF8((nint)name)!);
    }
}
