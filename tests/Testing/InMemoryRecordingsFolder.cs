using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A recordings folder that lives in memory: folders get made by being checked, unless they are set not to take a file.</summary>
public sealed class InMemoryRecordingsFolder : IRecordingsFolder
{
    /// <summary>The folders that exist, as made by a check.</summary>
    public HashSet<string> Made { get; } = [];

    /// <summary>The folders that can't be written to: a check of one says so and makes nothing.</summary>
    public HashSet<string> Unwritable { get; } = [];

    /// <summary>Every folder checked, oldest first.</summary>
    public List<string> Checked { get; } = [];

    public Task<FolderCheck> EnsureWritableAsync(string folder, CancellationToken cancellationToken)
    {
        Checked.Add(folder);
        if (Unwritable.Contains(folder))
        {
            return Task.FromResult<FolderCheck>(new FolderCheck.Unwritable());
        }

        Made.Add(folder);
        return Task.FromResult<FolderCheck>(new FolderCheck.Writable());
    }

    /// <summary>The files in the folders (the small ones written, and any a test puts there), by folder and name.</summary>
    public Dictionary<(string Folder, string Name), byte[]> Files { get; } = [];

    public Task WriteFileAsync(string folder, string fileName, byte[] contents, CancellationToken cancellationToken)
    {
        Files[(folder, fileName)] = contents;
        return Task.CompletedTask;
    }

    public Task DeleteFileAsync(string folder, string fileName, CancellationToken cancellationToken)
    {
        Files.Remove((folder, fileName));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListFilesAsync(string folder, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Files.Keys.Where(key => key.Folder == folder).Select(key => key.Name).Order(StringComparer.Ordinal)]);

    public Task<byte[]?> ReadFileAsync(string folder, string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(Files.GetValueOrDefault((folder, fileName)));

    public Task MoveFileAsync(string folder, string fileName, string newFileName, CancellationToken cancellationToken)
    {
        Files[(folder, newFileName)] = Files[(folder, fileName)];
        Files.Remove((folder, fileName));
        return Task.CompletedTask;
    }
}
