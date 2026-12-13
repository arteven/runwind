using Runwind.Core.Locations;

namespace Runwind.Testing;

/// <summary>A file dialog that shows nothing and answers with <see cref="Next"/>.</summary>
public sealed class InMemoryFilePicker : IFilePicker
{
    public FilePick Next { get; set; } = new FilePick.Cancelled();

    /// <summary>The folder every dialog was asked to open in, oldest first.</summary>
    public List<string?> Asked { get; } = [];

    public Task<FilePick> PickFileAsync(string title, string? startIn, CancellationToken cancellationToken)
    {
        Asked.Add(startIn);
        return Task.FromResult(Next);
    }
}
