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
}
