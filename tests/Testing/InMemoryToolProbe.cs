using Runwind.Core.Tools;

namespace Runwind.Testing;

/// <summary>
/// A tool probe that looks at no disk: with no path set it finds <see cref="Installed"/>, and at a path
/// what <see cref="At"/> says is there.
/// </summary>
public sealed class InMemoryToolProbe(Tool tool) : IToolProbe
{
    public Tool Tool { get; } = tool;

    /// <summary>What looking with no path set finds. Installed and new enough until a test says otherwise.</summary>
    public ToolState Installed { get; set; } = tool switch
    {
        Tool.YtDlp => new ToolState.Found("/usr/bin/yt-dlp", "2026.12.06"),
        Tool.Deno => new ToolState.Found("/usr/bin/deno", "2.9.8"),
        Tool.GpuScreenRecorder => new ToolState.Found("/usr/bin/gpu-screen-recorder", "6.1.7")
        {
            RecorderInfo = new GpuScreenRecorderInfo(RecorderCodecs.H264 | RecorderCodecs.Hevc | RecorderCodecs.Av1, RecorderCaptureOptions.Portal),
        },
        Tool.Ffmpeg => new ToolState.Found("/usr/bin/ffmpeg", "7.1.1"),
        _ => new ToolState.Found("libmpv.so.2", "2.5"),
    };

    /// <summary>What is at each path the user might set. A path not here has nothing.</summary>
    public Dictionary<string, ToolState> At { get; } = [];

    /// <summary>The path of every probe, in order.</summary>
    public List<string?> Probed { get; } = [];

    /// <summary>While set, a probe waits for this task.</summary>
    public Task? Gate { get; set; }

    public async Task<ToolState> ProbeAsync(string? userPath, CancellationToken cancellationToken)
    {
        Probed.Add(userPath);
        if (Gate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        return userPath is null ? Installed : At.GetValueOrDefault(userPath) ?? new ToolState.Missing($"{userPath} is not there.");
    }
}
