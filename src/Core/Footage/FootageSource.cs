namespace Runwind.Core.Footage;

/// <summary>What a Footage player can open: the closed set of places a video comes from.</summary>
public abstract record FootageSource
{
    private FootageSource() { }

    /// <summary>A video file on this machine.</summary>
    public sealed record LocalFile(string Path) : FootageSource;

    /// <summary>A video the player streams. The address is signed, so it is never logged in full.</summary>
    public sealed record Stream(Uri Address) : FootageSource;
}
