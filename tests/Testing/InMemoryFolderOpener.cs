using Runwind.Core.Locations;

namespace Runwind.Testing;

/// <summary>A file manager that opens nothing and remembers what it was asked to.</summary>
public sealed class InMemoryFolderOpener : IFolderOpener
{
    /// <summary>Every folder opened, oldest first.</summary>
    public List<string> Opened { get; } = [];

    /// <summary>While set, <see cref="OpenAsync"/> opens nothing and says so.</summary>
    public bool Fails { get; set; }

    public Task<bool> OpenAsync(string folder, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            return Task.FromResult(false);
        }

        Opened.Add(folder);
        return Task.FromResult(true);
    }
}
