namespace Runwind.Core.Recording;

/// <summary>The folder recordings are written to: making it and checking that a file can be written there.</summary>
public interface IRecordingsFolder
{
    /// <summary>
    /// Makes <paramref name="folder"/> when it isn't there, then checks that a file can be written in it. Why it can't
    /// is logged.
    /// </summary>
    Task<FolderCheck> EnsureWritableAsync(string folder, CancellationToken cancellationToken);
}

/// <summary>What checking the recordings folder came to. A closed type.</summary>
public abstract record FolderCheck
{
    private FolderCheck() { }

    public sealed record Writable : FolderCheck;

    public sealed record Unwritable : FolderCheck;
}
