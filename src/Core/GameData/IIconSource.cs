namespace Runwind.Core.GameData;

/// <summary>The host spell icons come from. It hands over raw bytes, one icon at a time; <see cref="SpellIcons"/> decides which and when.</summary>
public interface IIconSource
{
    /// <summary>Whose icons these are, as the status list and Settings name them: "Wowhead".</summary>
    string Name { get; }

    /// <summary>The address they come from, for the words of a failure.</summary>
    string Host { get; }

    Task<IconDownload> DownloadAsync(IconName name, CancellationToken cancellationToken);
}

/// <summary>What asking for an icon came to. A closed type.</summary>
public abstract record IconDownload
{
    private IconDownload() { }

    public sealed record Downloaded(byte[] Body) : IconDownload;

    /// <summary>The host doesn't have it or couldn't be reached. <paramref name="Reason"/> is a few words: "HTTP 404", "offline".</summary>
    public sealed record Unavailable(string Reason) : IconDownload;
}
