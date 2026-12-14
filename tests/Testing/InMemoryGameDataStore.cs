using Runwind.Core.GameData;

namespace Runwind.Testing;

/// <summary>A game-data cache that lives in memory.</summary>
public sealed class InMemoryGameDataStore : IGameDataStore
{
    public Dictionary<GameDataSourceId, GameDataCopy> Copies { get; } = [];

    /// <summary>While set, <see cref="SaveAsync"/> and <see cref="SaveIconAsync"/> fail with this.</summary>
    public Exception? SaveFailure { get; set; }

    /// <summary>The cached icons, by name.</summary>
    public Dictionary<IconName, byte[]> Icons { get; } = [];

    public Task<byte[]?> LoadIconAsync(IconName name, CancellationToken cancellationToken) =>
        Task.FromResult(Icons.GetValueOrDefault(name));

    public Task SaveIconAsync(IconName name, byte[] body, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        Icons[name] = body;
        return Task.CompletedTask;
    }

    public Task<GameDataCopy?> LoadAsync(GameDataSourceId source, CancellationToken cancellationToken) =>
        Task.FromResult(Copies.GetValueOrDefault(source));

    public Task SaveAsync(GameDataSourceId source, GameDataCopy copy, CancellationToken cancellationToken)
    {
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        Copies[source] = copy;
        return Task.CompletedTask;
    }

    public Task MarkCheckedAsync(GameDataSourceId source, GameDataCopyInfo info, CancellationToken cancellationToken)
    {
        Copies[source] = Copies[source] with { Info = info };
        return Task.CompletedTask;
    }
}
