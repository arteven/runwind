namespace Runwind.Core.Recording;

/// <summary>The folder recordings are written to: making it, checking that a file can be written there, and the small files kept beside the videos.</summary>
public interface IRecordingsFolder
{
    /// <summary>
    /// Makes <paramref name="folder"/> when it isn't there, then checks that a file can be written in it. Why it can't
    /// is logged.
    /// </summary>
    Task<FolderCheck> EnsureWritableAsync(string folder, CancellationToken cancellationToken);

    /// <summary>Writes a small file (a Recording's sidecar) into <paramref name="folder"/>, replacing one of that name.</summary>
    Task WriteFileAsync(string folder, string fileName, byte[] contents, CancellationToken cancellationToken);

    /// <summary>Deletes a file from <paramref name="folder"/>. Nothing happens when it isn't there.</summary>
    Task DeleteFileAsync(string folder, string fileName, CancellationToken cancellationToken);

    /// <summary>The names of the files in <paramref name="folder"/>; none when the folder isn't there.</summary>
    Task<IReadOnlyList<string>> ListFilesAsync(string folder, CancellationToken cancellationToken);

    /// <summary>The contents of a small file in <paramref name="folder"/>; null when it isn't there or can't be read.</summary>
    Task<byte[]?> ReadFileAsync(string folder, string fileName, CancellationToken cancellationToken);

    /// <summary>Renames a file in <paramref name="folder"/>, replacing one of the new name.</summary>
    Task MoveFileAsync(string folder, string fileName, string newFileName, CancellationToken cancellationToken);
}

/// <summary>What checking the recordings folder came to. A closed type.</summary>
public abstract record FolderCheck
{
    private FolderCheck() { }

    public sealed record Writable : FolderCheck;

    public sealed record Unwritable : FolderCheck;
}
