using Runwind.Core.Locations;

namespace Runwind.Testing;

/// <summary>A folder dialog that shows nothing and answers with <see cref="Next"/>.</summary>
public sealed class InMemoryFolderPicker : IFolderPicker
{
    public FolderPick Next { get; set; } = new FolderPick.Cancelled();

    /// <summary>The folder every dialog was asked to open in, oldest first.</summary>
    public List<string?> Asked { get; } = [];

    public Task<FolderPick> PickFolderAsync(string title, string? startIn, CancellationToken cancellationToken)
    {
        Asked.Add(startIn);
        return Task.FromResult(Next);
    }
}
