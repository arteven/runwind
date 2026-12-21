namespace Runwind.Core.Footage;

public enum FootagePlatform
{
    Twitch,
    YouTube,

    /// <summary>A file the Recorder wrote in the recordings folder.</summary>
    Local,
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

    /// <summary>The name of the Recording in the recordings folder when this is one; null for Footage on a platform.</summary>
    public virtual string? RecordingFile => null;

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

    /// <summary>A recording in the recordings folder, by file name only, so that the folder can move.</summary>
    public sealed record Local(string FileName) : FootageLocator
    {
        public override FootagePlatform Platform => FootagePlatform.Local;

        public override string Id => FileName;

        public override string? RecordingFile => FileName;

        /// <summary>
        /// True when <paramref name="name"/> is a bare file name: not empty, not "." or "..", and with no folder in it, so that
        /// it can't point outside the recordings folder.
        /// </summary>
        public static bool IsPlainFileName(string name) =>
            name.Length > 0 && name is not ("." or "..") && Path.GetFileName(name) == name;
    }

    public static FootageLocator For(FootagePlatform platform, string videoId) => platform switch
    {
        FootagePlatform.Twitch => new Twitch(videoId),
        FootagePlatform.YouTube => new YouTube(videoId),
        FootagePlatform.Local => new Local(videoId),
        _ => throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unknown Footage platform."),
    };
}
