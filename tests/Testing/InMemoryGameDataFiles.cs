using System.Text;
using Runwind.Core.GameData;

namespace Runwind.Testing;

/// <summary>The files of a game-data download, held in memory.</summary>
public sealed class InMemoryGameDataFiles(IReadOnlyDictionary<string, string> files) : IGameDataFiles
{
    /// <summary>True once the reader of the download let it go.</summary>
    public bool IsDisposed { get; private set; }

    public IEnumerable<string> Names => files.Keys;

    public Stream? Open(string name) =>
        files.TryGetValue(name, out var text) ? new MemoryStream(Encoding.UTF8.GetBytes(text)) : null;

    public void Dispose() => IsDisposed = true;

    /// <summary>Every <c>.csv</c> file of <paramref name="folder"/>, each under its name without the extension.</summary>
    public static InMemoryGameDataFiles Folder(string folder) => new(
        Directory.GetFiles(folder, "*.csv").ToDictionary(file => Path.GetFileNameWithoutExtension(file), File.ReadAllText));
}
