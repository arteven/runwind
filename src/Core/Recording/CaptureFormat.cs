namespace Runwind.Core.Recording;

/// <summary>How tall the video may be. The window's aspect is kept and the picture is never scaled up.</summary>
public enum CaptureResolution
{
    /// <summary>The window's own size.</summary>
    Native,
    P1440,
    P1080,
    P720,
}

/// <summary>The video codecs Runwind records with, through the plain VA-API encoders.</summary>
public enum VideoCodec
{
    H264,
    Hevc,
    Av1,
}

/// <summary>gpu-screen-recorder's quality steps, a constant-quality bitrate.</summary>
public enum CaptureQuality
{
    Medium,
    High,
    VeryHigh,
    Ultra,
}

/// <summary>Whose sound is recorded.</summary>
public enum SoundSource
{
    /// <summary>Everything you hear: the system's default output.</summary>
    Everything,

    /// <summary>The game's own sound. It is silent while the game is in the background, unless its Sound in Background is on.</summary>
    WorldOfWarcraft,
}

/// <summary>The video and audio settings a capture engine records with. The defaults are what a fresh install records with.</summary>
/// <param name="Resolution">How tall the video may be.</param>
/// <param name="FrameRate">Frames a second: 30 or 60.</param>
/// <param name="Codec">The codec the video is encoded in.</param>
/// <param name="Quality">The quality step.</param>
/// <param name="Sound">Whose sound goes on the one audio track.</param>
/// <param name="Microphone">Whether the default microphone is mixed into that track.</param>
public sealed record CaptureFormat(
    CaptureResolution Resolution = CaptureResolution.Native,
    int FrameRate = CaptureFormat.DefaultFrameRate,
    VideoCodec Codec = VideoCodec.H264,
    CaptureQuality Quality = CaptureQuality.High,
    SoundSource Sound = SoundSource.Everything,
    bool Microphone = false)
{
    public const int DefaultFrameRate = 60;

    /// <summary>The frame rates there are to choose from.</summary>
    public static IReadOnlyList<int> FrameRates { get; } = [30, 60];

    /// <summary>How a codec is written on the screen.</summary>
    public static string Label(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => "H.264",
        VideoCodec.Hevc => "HEVC",
        VideoCodec.Av1 => "AV1",
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, "No label for this."),
    };
}
