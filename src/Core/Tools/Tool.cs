namespace Runwind.Core.Tools;

/// <summary>A program or library of the machine's that Runwind uses and doesn't ship.</summary>
public enum Tool
{
    /// <summary>Says where Twitch and YouTube videos stream from.</summary>
    YtDlp,

    /// <summary>The JavaScript runtime yt-dlp needs for YouTube.</summary>
    Deno,

    /// <summary>Plays the Footage.</summary>
    Libmpv,

    /// <summary>Captures the WoW window for a Recording.</summary>
    GpuScreenRecorder,

    /// <summary>Trims a finished Recording.</summary>
    Ffmpeg,
}

public static class ToolNames
{
    /// <summary>The tool's own name, for the screen and the log.</summary>
    public static string Name(this Tool tool) => tool switch
    {
        Tool.YtDlp => "yt-dlp",
        Tool.Deno => "Deno",
        Tool.Libmpv => "libmpv",
        Tool.GpuScreenRecorder => "gpu-screen-recorder",
        Tool.Ffmpeg => "ffmpeg",
        _ => throw new InvalidOperationException($"Unhandled tool {tool}"),
    };

    /// <summary>True for the tools only recording needs: they are of no concern while Auto-record is off.</summary>
    public static bool IsForRecording(this Tool tool) => tool is Tool.GpuScreenRecorder or Tool.Ffmpeg;
}
