using System.Runtime.InteropServices;

namespace Runwind.App.Controls.Video;

/// <summary>
/// The process's connection to the X server, for mpv's VA-API hardware decoding. mpv needs the display
/// to share decoded frames with an EGL context ("zero-copy"); Avalonia doesn't hand its own out.
/// </summary>
internal static class X11Display
{
    private static readonly Lazy<nint> Display = new(Open);

    /// <summary>The display, or 0 where there is none (not Linux, no X server, no libX11). Never throws.</summary>
    internal static nint Get() => Display.Value;

    private static nint Open()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return 0;
        }

        try
        {
            if (!NativeLibrary.TryLoad("libX11.so.6", out var library)
                || !NativeLibrary.TryGetExport(library, "XOpenDisplay", out var export))
            {
                return 0;
            }

            return Marshal.GetDelegateForFunctionPointer<XOpenDisplay>(export)(0);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return 0;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint XOpenDisplay(nint displayName);
}
