using Runwind.Core.Runs;

namespace Runwind.Core.Footage;

/// <summary>
/// Where a piece of Footage lives, as the Library keeps it: the platform's id of the video, never a
/// stream address. A closed type: the registry picks the resolver by it.
/// </summary>
public abstract record FootageLocator
{
    private FootageLocator() { }

    public sealed record Twitch(string VideoId) : FootageLocator;

    public sealed record YouTube(string VideoId) : FootageLocator;

    public static FootageLocator For(FootagePlatform platform, string videoId) => platform switch
    {
        FootagePlatform.Twitch => new Twitch(videoId),
        FootagePlatform.YouTube => new YouTube(videoId),
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown Footage platform."),
    };
}
