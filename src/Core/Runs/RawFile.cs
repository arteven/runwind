namespace Runwind.Core.Runs;

/// <summary>
/// A raw response kept with a Run (ADR 0001), by name: the Raider.IO snapshot is one. The Library store keeps
/// and returns the bytes and doesn't know what they are; only the Run's <see cref="IRunFactsReader"/> does.
/// </summary>
public sealed record RawFile
{
    /// <param name="name">What the file is called in the Run: one plain file name, with no folder in it.</param>
    /// <param name="body">The bytes as they arrived.</param>
    /// <exception cref="ArgumentException">The name is empty, or has a folder in it.</exception>
    public RawFile(string name, byte[] body)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.AsSpan().IndexOfAny('/', '\\', '\0') >= 0)
        {
            throw new ArgumentException($"'{name}' is not a plain file name.", nameof(name));
        }

        Name = name;
        Body = body;
    }

    public string Name { get; }

    public byte[] Body { get; }
}
