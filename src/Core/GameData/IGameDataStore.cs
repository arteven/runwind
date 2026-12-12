namespace Runwind.Core.GameData;

/// <summary>
/// The game-data cache: the latest good copy of each source, and nothing older. It is disposable, so
/// a copy that can't be read is no copy.
/// </summary>
public interface IGameDataStore
{
    /// <summary>The copy of <paramref name="source"/>, or null when there is none that can be read.</summary>
    Task<GameDataCopy?> LoadAsync(GameDataSourceId source, CancellationToken cancellationToken);

    /// <summary>Puts <paramref name="copy"/> in the place of the source's copy. The old one stays until the new one is whole.</summary>
    Task SaveAsync(GameDataSourceId source, GameDataCopy copy, CancellationToken cancellationToken);

    /// <summary>Notes that the source's copy, unchanged, was found to be current.</summary>
    Task MarkCheckedAsync(GameDataSourceId source, GameDataCopyInfo info, CancellationToken cancellationToken);
}

/// <summary>Which copy of a source the cache has.</summary>
/// <param name="Version">The source's own version of it.</param>
/// <param name="Format">The shape of its bytes (<see cref="IGameDataReader.Format"/>).</param>
/// <param name="DownloadedAt">When it was downloaded.</param>
/// <param name="CheckedAt">When it was last found to be current.</param>
public sealed record GameDataCopyInfo(string Version, int Format, DateTimeOffset DownloadedAt, DateTimeOffset CheckedAt);

/// <summary>A source's copy in the cache.</summary>
public sealed record GameDataCopy(GameDataCopyInfo Info, byte[] Content);
