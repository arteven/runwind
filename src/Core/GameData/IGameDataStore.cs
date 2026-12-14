namespace Runwind.Core.GameData;

/// <summary>
/// The game-data cache: the latest good copy of each source, and nothing older, and the spell icons, which
/// never expire. It is disposable, so whatever can't be read is not there.
/// </summary>
public interface IGameDataStore
{
    /// <summary>The copy of <paramref name="source"/>, or null when there is none that can be read.</summary>
    Task<GameDataCopy?> LoadAsync(GameDataSourceId source, CancellationToken cancellationToken);

    /// <summary>Puts <paramref name="copy"/> in the place of the source's copy. The old one stays until the new one is whole.</summary>
    Task SaveAsync(GameDataSourceId source, GameDataCopy copy, CancellationToken cancellationToken);

    /// <summary>Notes that the source's copy, unchanged, was found to be current.</summary>
    Task MarkCheckedAsync(GameDataSourceId source, GameDataCopyInfo info, CancellationToken cancellationToken);

    /// <summary>The cached icon, or null when there is none that can be read.</summary>
    Task<byte[]?> LoadIconAsync(IconName name, CancellationToken cancellationToken);

    /// <summary>Puts an icon in the cache, whole or not at all. A new copy of a source leaves the icons as they are.</summary>
    Task SaveIconAsync(IconName name, byte[] body, CancellationToken cancellationToken);
}

/// <summary>Which copy of a source the cache has.</summary>
/// <param name="Version">The source's own version of it.</param>
/// <param name="Format">The shape of its bytes (<see cref="IGameDataReader.Format"/>).</param>
/// <param name="DownloadedAt">When it was downloaded.</param>
/// <param name="CheckedAt">When it was last found to be current.</param>
public sealed record GameDataCopyInfo(string Version, int Format, DateTimeOffset DownloadedAt, DateTimeOffset CheckedAt);

/// <summary>A source's copy in the cache.</summary>
public sealed record GameDataCopy(GameDataCopyInfo Info, byte[] Content);
