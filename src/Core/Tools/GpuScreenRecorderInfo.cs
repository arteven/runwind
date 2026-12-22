using Runwind.Core.Recording;

namespace Runwind.Core.Tools;

/// <summary>The video codecs Runwind records with. gpu-screen-recorder's <c>_vulkan</c>, <c>_10bit</c>, <c>_hdr</c> and <c>_software</c> variants are not among them.</summary>
[Flags]
public enum RecorderCodecs
{
    None = 0,
    H264 = 1,
    Hevc = 2,
    Av1 = 4,
}

/// <summary>The ways of capturing that Runwind uses.</summary>
[Flags]
public enum RecorderCaptureOptions
{
    None = 0,

    /// <summary>The desktop portal's window picker: how a window is captured on Wayland.</summary>
    Portal = 1,
}

/// <summary>What <c>gpu-screen-recorder --info</c> said it can do, as far as Runwind uses it. Compared by value.</summary>
public sealed record GpuScreenRecorderInfo(RecorderCodecs Codecs, RecorderCaptureOptions CaptureOptions)
{
    /// <summary>Whether the GPU encodes <paramref name="codec"/>.</summary>
    public bool Encodes(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => Codecs.HasFlag(RecorderCodecs.H264),
        VideoCodec.Hevc => Codecs.HasFlag(RecorderCodecs.Hevc),
        VideoCodec.Av1 => Codecs.HasFlag(RecorderCodecs.Av1),
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, "No such codec."),
    };

    /// <summary>The codecs the GPU encodes, in the order they are offered.</summary>
    public IReadOnlyList<VideoCodec> EncodedCodecs => [.. Enum.GetValues<VideoCodec>().Where(Encodes)];

    /// <summary>
    /// Reads the output of <c>--info</c>: lines of <c>section=name</c>, then what the section lists, one thing a line
    /// (a <c>key|value</c> pair where it has a value). Sections and lines Runwind doesn't use are skipped.
    /// </summary>
    public static GpuScreenRecorderInfo Parse(string output)
    {
        var codecs = RecorderCodecs.None;
        var options = RecorderCaptureOptions.None;
        var section = string.Empty;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("section=", StringComparison.Ordinal))
            {
                section = line["section=".Length..];
                continue;
            }

            var name = line.Split('|')[0].Trim();
            switch (section)
            {
                case "video_codecs":
                    codecs |= name switch
                    {
                        "h264" => RecorderCodecs.H264,
                        "hevc" => RecorderCodecs.Hevc,
                        "av1" => RecorderCodecs.Av1,
                        _ => RecorderCodecs.None,
                    };
                    break;
                case "capture_options" when name == "portal":
                    options |= RecorderCaptureOptions.Portal;
                    break;
            }
        }

        return new GpuScreenRecorderInfo(codecs, options);
    }
}
