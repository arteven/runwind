namespace Runwind.Core.GameData;

/// <summary>
/// Reads one source's files: checks that they hold what they should, and boils them down to the copy
/// the cache keeps. Pure but for the streams it is handed.
/// </summary>
public interface IGameDataReader
{
    bool Handles(GameDataSourceId source);

    /// <summary>The shape of the copy <see cref="Read"/> makes. A copy of another shape is downloaded again.</summary>
    int Format { get; }

    /// <summary>The files of the source that are read.</summary>
    IReadOnlyList<GameDataFileRequest> Files { get; }

    /// <summary>The version a release response names, or null when it names none.</summary>
    string? VersionOf(byte[] release);

    /// <summary>Checks a download and boils it down, or says why it can't be used.</summary>
    GameDataRead Read(IGameDataFiles files);

    /// <summary>The copy <see cref="Read"/> made, ready to be asked.</summary>
    /// <exception cref="InvalidDataException">The bytes are no such copy.</exception>
    GameDataPart Load(byte[] copy);
}

/// <summary>What reading a download came to. A closed type.</summary>
public abstract record GameDataRead
{
    private GameDataRead() { }

    public sealed record Copy(byte[] Content) : GameDataRead;

    /// <summary>The download failed its check. <paramref name="Reason"/> says on what.</summary>
    public sealed record Rejected(string Reason) : GameDataRead;
}
