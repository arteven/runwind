namespace Runwind.Core.GameData;

/// <summary>
/// Fetches one source of game data: which version is out, and its files. It hands over raw bytes;
/// the source's <see cref="IGameDataReader"/> says what is in them.
/// </summary>
public interface IGameDataSource
{
    GameDataSourceId Id { get; }

    /// <summary>Asks which version is out now.</summary>
    Task<GameDataRelease> FetchReleaseAsync(CancellationToken cancellationToken);

    /// <summary>Downloads the files of <paramref name="version"/>.</summary>
    /// <param name="files">The files the reader reads.</param>
    /// <param name="progress">How much is in, from 0 to 1. It may be told from any thread.</param>
    Task<GameDataDownload> DownloadAsync(
        string version,
        IReadOnlyList<GameDataFileRequest> files,
        IProgress<double> progress,
        CancellationToken cancellationToken);
}

/// <summary>One file of a download.</summary>
/// <param name="TypicalBytes">About how large it is, to tell how far a download has got.</param>
/// <param name="Optional">True when a source that doesn't have it is still whole.</param>
public sealed record GameDataFileRequest(string Name, long TypicalBytes, bool Optional = false);

/// <summary>What asking a source for its version came to. A closed type.</summary>
public abstract record GameDataRelease
{
    private GameDataRelease() { }

    public sealed record Fetched(byte[] Response) : GameDataRelease;

    /// <summary>The source couldn't be reached. <paramref name="Reason"/> is a few words: "offline".</summary>
    public sealed record Unavailable(string Reason) : GameDataRelease;
}

/// <summary>What a download came to. A closed type.</summary>
public abstract record GameDataDownload
{
    private GameDataDownload() { }

    /// <summary>The files are in. They are the caller's to dispose of.</summary>
    public sealed record Downloaded(IGameDataFiles Files) : GameDataDownload;

    /// <summary>The source couldn't be reached or broke off. <paramref name="Reason"/> is a few words.</summary>
    public sealed record Unavailable(string Reason) : GameDataDownload;
}

/// <summary>The files of one download, gone once disposed of.</summary>
public interface IGameDataFiles : IDisposable
{
    /// <summary>The name of every file the download has.</summary>
    IEnumerable<string> Names { get; }

    /// <summary>The file of this name, to read from its start, or null when the download has none.</summary>
    Stream? Open(string name);
}
