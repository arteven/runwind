namespace Runwind.Core.GameData;

/// <summary>Picks the <see cref="IGameDataReader"/> for a <see cref="GameDataSourceId"/>.</summary>
public sealed class GameDataReaderRegistry(IEnumerable<IGameDataReader> readers)
{
    private readonly IGameDataReader[] _readers = [.. readers];

    /// <exception cref="InvalidOperationException">No adapter reads this source.</exception>
    public IGameDataReader ReaderFor(GameDataSourceId source) =>
        _readers.FirstOrDefault(reader => reader.Handles(source))
        ?? throw new InvalidOperationException($"No game-data reader for {source}.");
}
