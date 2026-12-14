namespace Runwind.App.Controls.Video;

/// <summary>One way of drawing mpv's frames into the window.</summary>
internal interface IVideoRenderSurface
{
    /// <summary>How many frames have been drawn. For the video check; nothing else reads it.</summary>
    long FramesRendered { get; }

    /// <summary>
    /// Whether to read back the centre pixel of each frame into <see cref="CenterPixel"/>. Off by default:
    /// in OpenGL the read stalls the GPU, which only the video check can afford.
    /// </summary>
    bool CaptureCenterPixel { get; set; }

    /// <summary>The colour (red, green, blue) of the centre pixel of the last frame drawn while <see cref="CaptureCenterPixel"/> was on, or null.</summary>
    (byte Red, byte Green, byte Blue)? CenterPixel { get; }

    /// <summary>Why the surface could not start (libmpv missing, or mpv refused it); null while it can.</summary>
    string? Failure { get; }
}
