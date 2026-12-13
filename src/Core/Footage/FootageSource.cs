namespace Runwind.Core.Footage;

/// <summary>What a Footage player can open: the closed set of places a video comes from.</summary>
public abstract record FootageSource
{
    private FootageSource() { }

    /// <summary>A video file on this machine.</summary>
    public sealed record LocalFile(string Path) : FootageSource;

    /// <summary>
    /// Footage the player fetches from a web address. The address is signed, so it is never logged in
    /// full: its host and <paramref name="FootageId"/> are.
    /// </summary>
    /// <param name="Audio">
    /// Where the sound comes from when <paramref name="Address"/> is the picture alone; signed like it. Null when the
    /// one address has both.
    /// </param>
    public sealed record Remote(Uri Address, string FootageId, Uri? Audio = null) : FootageSource;
}
