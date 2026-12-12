using System.Runtime.InteropServices;

namespace Runwind.Playback.Mpv;

/// <summary>
/// Our own thin binding to libmpv: only the ~20 functions Runwind calls, declared against
/// <c>mpv/client.h</c> and <c>mpv/render.h</c> (client API 2.x). Nothing here loads libmpv by
/// itself: <see cref="MpvLibrary"/> finds it first and the resolver it installs hands it over, so
/// the app starts without libmpv and these functions are only called once it has loaded.
/// </summary>
internal static unsafe partial class MpvNative
{
    // The name the resolver in MpvLibrary maps to whichever libmpv it found.
    internal const string Library = "mpv";

    // mpv_format
    internal const int FormatNone = 0;
    internal const int FormatFlag = 3;
    internal const int FormatDouble = 5;

    // mpv_event_id
    internal const int EventShutdown = 1;
    internal const int EventIdLogMessage = 2;
    internal const int EventIdEndFile = 7;
    internal const int EventFileLoaded = 8;
    internal const int EventSeek = 20;
    internal const int EventPlaybackRestart = 21;
    internal const int EventPropertyChange = 22;

    // mpv_end_file_reason
    internal const int EndFileReasonError = 4;

    // mpv_error
    internal const int ErrorVoInitFailed = -15;
    internal const int ErrorInvalidParameter = -4;

    // mpv_log_level
    internal const int LogLevelFatal = 10;
    internal const int LogLevelError = 20;
    internal const int LogLevelWarn = 30;

    // mpv_render_param_type
    internal const int RenderParamInvalid = 0;
    internal const int RenderParamApiType = 1;
    internal const int RenderParamOpenGlInitParams = 2;
    internal const int RenderParamOpenGlFbo = 3;
    internal const int RenderParamFlipY = 4;
    internal const int RenderParamX11Display = 8;
    internal const int RenderParamBlockForTargetTime = 12;
    internal const int RenderParamSwSize = 17;
    internal const int RenderParamSwFormat = 18;
    internal const int RenderParamSwStride = 19;
    internal const int RenderParamSwPointer = 20;

    // mpv_render_update_flag
    internal const ulong RenderUpdateFrame = 1;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Event
    {
        public int EventId;
        public int Error;
        public ulong ReplyUserData;
        public void* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventProperty
    {
        public byte* Name;
        public int Format;
        public void* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventLogMessage
    {
        public byte* Prefix;
        public byte* Level;
        public byte* Text;
        public int LogLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct EventEndFile
    {
        public int Reason;
        public int Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RenderParam
    {
        public int Type;
        public void* Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct OpenGlInitParams
    {
        public delegate* unmanaged<void*, byte*, void*> GetProcAddress;
        public void* GetProcAddressContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct OpenGlFbo
    {
        public int Fbo;
        public int Width;
        public int Height;
        public int InternalFormat;
    }

    [LibraryImport(Library)]
    internal static partial ulong mpv_client_api_version();

    [LibraryImport(Library)]
    internal static partial nint mpv_create();

    [LibraryImport(Library)]
    internal static partial int mpv_initialize(nint ctx);

    [LibraryImport(Library)]
    internal static partial void mpv_terminate_destroy(nint ctx);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int mpv_set_option_string(nint ctx, string name, string data);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int mpv_set_property_string(nint ctx, string name, string data);

    [LibraryImport(Library)]
    internal static partial int mpv_command(nint ctx, byte** args);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int mpv_get_property(nint ctx, string name, int format, void* data);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial byte* mpv_get_property_string(nint ctx, string name);

    [LibraryImport(Library)]
    internal static partial void mpv_free(void* data);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int mpv_observe_property(nint ctx, ulong replyUserData, string name, int format);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int mpv_request_log_messages(nint ctx, string minLevel);

    [LibraryImport(Library)]
    internal static partial Event* mpv_wait_event(nint ctx, double timeout);

    [LibraryImport(Library)]
    internal static partial void mpv_wakeup(nint ctx);

    [LibraryImport(Library)]
    internal static partial byte* mpv_error_string(int error);

    [LibraryImport(Library)]
    internal static partial int mpv_render_context_create(nint* result, nint mpv, RenderParam* parameters);

    [LibraryImport(Library)]
    internal static partial void mpv_render_context_set_update_callback(nint renderContext, delegate* unmanaged<void*, void> callback, void* callbackContext);

    [LibraryImport(Library)]
    internal static partial ulong mpv_render_context_update(nint renderContext);

    [LibraryImport(Library)]
    internal static partial int mpv_render_context_render(nint renderContext, RenderParam* parameters);

    [LibraryImport(Library)]
    internal static partial void mpv_render_context_report_swap(nint renderContext);

    [LibraryImport(Library)]
    internal static partial void mpv_render_context_free(nint renderContext);

    /// <summary>mpv's own text for an error code, such as "loading failed".</summary>
    internal static string ErrorText(int error) =>
        Marshal.PtrToStringUTF8((nint)mpv_error_string(error)) ?? $"mpv error {error}";

    /// <summary>Runs <c>mpv_command</c> with each argument as a string. Returns the mpv error code (0 or more is success).</summary>
    internal static int Command(nint ctx, params string[] args)
    {
        var pointers = new byte*[args.Length + 1];
        try
        {
            for (var i = 0; i < args.Length; i++)
            {
                pointers[i] = (byte*)Marshal.StringToCoTaskMemUTF8(args[i]);
            }

            fixed (byte** array = pointers)
            {
                return mpv_command(ctx, array);
            }
        }
        finally
        {
            for (var i = 0; i < args.Length; i++)
            {
                Marshal.FreeCoTaskMem((nint)pointers[i]);
            }
        }
    }
}
