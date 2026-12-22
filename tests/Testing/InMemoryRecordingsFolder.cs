using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>
/// A recordings folder that lives in memory: folders get made by being checked, unless they are set not to take a file.
/// It also holds videos that are only a size (<see cref="AddVideo"/>) and a disk with room set by <see cref="FreeBytes"/>: a video
/// deleted gives its size back to the room.
/// </summary>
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
        if (Videos.Remove((folder, fileName), out var bytes))
        {
            FreeBytes += bytes;
        }

        return Task.CompletedTask;
    }

    /// <summary>The videos in the folders, by folder and name, with their sizes: they hold no bytes, and taking room is all they do.</summary>
    public Dictionary<(string Folder, string Name), long> Videos { get; } = [];

    /// <summary>The room left on the disk, which every folder shares. Plenty until a test says otherwise.</summary>
    public long FreeBytes { get; set; } = 1_000_000_000_000;

    /// <summary>Every folder asked its free space, oldest first.</summary>
    public List<string> FreeSpaceAsked { get; } = [];

    /// <summary>Puts a video of <paramref name="bytes"/> in <paramref name="folder"/>. The room left is not changed: set <see cref="FreeBytes"/> for that.</summary>
    public void AddVideo(string folder, string fileName, long bytes) => Videos[(folder, fileName)] = bytes;

    public Task<IReadOnlyList<string>> ListFilesAsync(string folder, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Files.Keys.Concat(Videos.Keys).Where(key => key.Folder == folder).Select(key => key.Name).Order(StringComparer.Ordinal)]);

    /// <summary>Set to make the free space unknown: <see cref="FreeSpaceAsync"/> answers null.</summary>
    public bool FreeSpaceUnknown { get; set; }

    /// <summary>Runs once, the next time the folder's files are listed, after the list is read: something that happens meanwhile.</summary>
    public Action? AfterNextListing { get; set; }

    public Task<IReadOnlyList<FolderFile>> ListFileSizesAsync(string folder, CancellationToken cancellationToken)
    {
        IReadOnlyList<FolderFile> listing = ListedFileSizes(folder);
        var meanwhile = AfterNextListing;
        AfterNextListing = null;
        meanwhile?.Invoke();
        return Task.FromResult(listing);
    }

    private FolderFile[] ListedFileSizes(string folder) =>
        [
            .. Files.Where(file => file.Key.Folder == folder).Select(file => new FolderFile(file.Key.Name, file.Value.Length))
                .Concat(Videos.Where(video => video.Key.Folder == folder).Select(video => new FolderFile(video.Key.Name, video.Value)))
                .OrderBy(file => file.Name, StringComparer.Ordinal)];

    public Task<long?> FreeSpaceAsync(string folder, CancellationToken cancellationToken)
    {
        FreeSpaceAsked.Add(folder);
        return Task.FromResult<long?>(FreeSpaceUnknown ? null : FreeBytes);
    }

    public Task<byte[]?> ReadFileAsync(string folder, string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(Files.GetValueOrDefault((folder, fileName)));

    public Task MoveFileAsync(string folder, string fileName, string newFileName, CancellationToken cancellationToken)
    {
        Files[(folder, newFileName)] = Files[(folder, fileName)];
        Files.Remove((folder, fileName));
        return Task.CompletedTask;
    }
}
