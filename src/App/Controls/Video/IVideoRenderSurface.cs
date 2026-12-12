namespace Runwind.App.Controls.Video;

/// <summary>One way of drawing mpv's frames into the window.</summary>
internal interface IVideoRenderSurface
{
    /// <summary>How many frames have been drawn. For the video check; nothing else reads it.</summary>
    long FramesRendered { get; }

    /// <summary>The colour (red, green, blue) of the centre pixel of the last frame drawn, or null before one was.</summary>
    (byte Red, byte Green, byte Blue)? CenterPixel { get; }

    /// <summary>Why the surface could not start (libmpv missing, or mpv refused it); null while it can.</summary>
    string? Failure { get; }
}
