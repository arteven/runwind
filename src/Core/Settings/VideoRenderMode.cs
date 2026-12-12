namespace Runwind.Core.Settings;

/// <summary>How the video is drawn into the window.</summary>
public enum VideoRenderMode
{
    /// <summary>mpv draws on the GPU, into the window's OpenGL surface. Fast, and the default.</summary>
    OpenGl,

    /// <summary>mpv draws on the CPU into a bitmap. Slower, but needs no working OpenGL: the fallback.</summary>
    Software,
}

public static class VideoRenderModes
{
    public const VideoRenderMode Default = VideoRenderMode.OpenGl;

    /// <summary>
    /// The mode named by the view setting (<c>opengl</c> or <c>software</c>, in any case).
    /// Anything missing or unrecognised gives the default.
    /// </summary>
    public static VideoRenderMode Resolve(string? setting) =>
        Enum.TryParse<VideoRenderMode>(setting?.Trim(), ignoreCase: true, out var mode) && Enum.IsDefined(mode)
            ? mode
            : Default;
}
