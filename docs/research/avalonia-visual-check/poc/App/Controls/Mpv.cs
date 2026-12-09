using System.Runtime.InteropServices;

namespace VisualCheck.Controls;

/// <summary>Minimal libmpv P/Invoke (client + render API), just enough for the spike.</summary>
internal static unsafe partial class Mpv
{
    const string Lib = "libmpv.so.2";

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderParam { public int Type; public void* Data; }
    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlInitParams { public delegate* unmanaged[Cdecl]<void*, byte*, void*> GetProcAddress; public void* Ctx; }
    [StructLayout(LayoutKind.Sequential)]
    public struct OpenGlFbo { public int Fbo, W, H, InternalFormat; }

    public const int ParamInvalid = 0, ParamApiType = 1, ParamOpenGlInitParams = 2, ParamOpenGlFbo = 3, ParamFlipY = 4,
        ParamSwSize = 17, ParamSwFormat = 18, ParamSwStride = 19, ParamSwPointer = 20;

    [LibraryImport(Lib, EntryPoint = "mpv_create")] public static partial nint Create();
    [LibraryImport(Lib, EntryPoint = "mpv_initialize")] public static partial int Initialize(nint h);
    [LibraryImport(Lib, EntryPoint = "mpv_set_option_string", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int SetOptionString(nint h, string name, string value);
    [LibraryImport(Lib, EntryPoint = "mpv_command")] public static partial int Command(nint h, byte** args);
    [LibraryImport(Lib, EntryPoint = "mpv_terminate_destroy")] public static partial void TerminateDestroy(nint h);
    [LibraryImport(Lib, EntryPoint = "mpv_render_context_create")]
    public static partial int RenderContextCreate(out nint ctx, nint h, RenderParam* p);
    [LibraryImport(Lib, EntryPoint = "mpv_render_context_render")]
    public static partial int RenderContextRender(nint ctx, RenderParam* p);
    [LibraryImport(Lib, EntryPoint = "mpv_render_context_set_update_callback")]
    public static partial void SetUpdateCallback(nint ctx, delegate* unmanaged[Cdecl]<void*, void> cb, void* data);
    [LibraryImport(Lib, EntryPoint = "mpv_render_context_free")] public static partial void RenderContextFree(nint ctx);

    public static void Cmd(nint h, params string[] args)
    {
        var ptrs = args.Select(a => Marshal.StringToCoTaskMemUTF8(a)).Append(0).ToArray();
        try { fixed (nint* p = ptrs) Command(h, (byte**)p); }
        finally { foreach (var p in ptrs) Marshal.FreeCoTaskMem(p); }
    }

    public static nint CreatePlayer()
    {
        var h = Create();
        SetOptionString(h, "vo", "libmpv");
        SetOptionString(h, "hwdec", "no");
        SetOptionString(h, "pause", "yes");   // deterministic: show one frame
        SetOptionString(h, "start", "5");
        SetOptionString(h, "audio", "no");
        Initialize(h);
        return h;
    }

    // Update callback comes from an mpv thread; route it to whoever owns the context.
    static readonly Dictionary<nint, Action> s_callbacks = new();
    static int s_next;
    public static void RegisterUpdate(nint ctx, Action a)
    {
        nint id; lock (s_callbacks) { id = ++s_next; s_callbacks[id] = a; }
        SetUpdateCallback(ctx, &OnUpdate, (void*)id);
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void OnUpdate(void* data)
    {
        Action? a; lock (s_callbacks) s_callbacks.TryGetValue((nint)data, out a);
        a?.Invoke();
    }
}
