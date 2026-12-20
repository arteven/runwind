namespace Runwind.Core.Footage;

public enum FootagePlatform
{
    Twitch,
    YouTube,
}

/// <summary>
/// Where a piece of Footage lives, as the Library keeps it: the platform's id of the video, never a
/// stream address. A closed type: the registry picks the resolver by it, and a later kind of Footage
/// (a local Recording) is one more case here.
/// </summary>
public abstract record FootageLocator
{
    private FootageLocator() { }

    /// <summary>The platform the video is on.</summary>
    public abstract FootagePlatform Platform { get; }

    /// <summary>The video's id on its platform: what the logs call it.</summary>
    public abstract string Id { get; }

    public sealed record Twitch(string VideoId) : FootageLocator
    {
        public override FootagePlatform Platform => FootagePlatform.Twitch;

        public override string Id => VideoId;
    }

    public sealed record YouTube(string VideoId) : FootageLocator
    {
        public override FootagePlatform Platform => FootagePlatform.YouTube;

        public override string Id => VideoId;
    }

    public static FootageLocator For(FootagePlatform platform, string videoId) => platform switch
    {
        FootagePlatform.Twitch => new Twitch(videoId),
        FootagePlatform.YouTube => new YouTube(videoId),
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown Footage platform."),
    };
}
