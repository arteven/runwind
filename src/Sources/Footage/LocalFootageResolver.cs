using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Tools;

namespace Runwind.Sources.Footage;

/// <summary>
/// The adapter for Footage the Recorder wrote in the recordings folder: a locator names the file, and the folder is read on every
/// resolve, so moving the files and pointing the Recordings folder setting at them breaks no Footage. It needs no tool. A file that
/// is not there is the Footage's "unavailable".
/// </summary>
/// <param name="recordingsFolder">Where recordings are now: the Recordings folder setting.</param>
public sealed class LocalFootageResolver(Func<string> recordingsFolder, ILogger<LocalFootageResolver> logger) : IFootageResolver
{
    public bool Handles(FootageLocator locator) => locator is FootageLocator.Local;

    public IReadOnlyList<Tool> ToolsFor(FootageLocator locator) => [];

    public Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        Task.FromResult(Find(locator) switch
        {
            Found found => (FootageResolution)new FootageResolution.LocalFile(found.Path),
            NotFound missing => new FootageResolution.Unavailable(missing.Reason),
            _ => throw new InvalidOperationException("Unhandled lookup"),
        });

    public Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        Task.FromResult(Find(locator) switch
        {
            Found => (FootageAvailability)new FootageAvailability.Available(),
            NotFound missing => new FootageAvailability.Gone(missing.Reason),
            _ => throw new InvalidOperationException("Unhandled lookup"),
        });

    private Lookup Find(FootageLocator locator)
    {
        if (locator is not FootageLocator.Local { FileName: var name })
        {
            throw new ArgumentException("Not a local Footage locator", nameof(locator));
        }

        // A name is a bare file name: whatever else a file says it is can't point outside the folder.
        if (name.Length == 0 || Path.GetFileName(name) != name)
        {
            logger.LogWarning("Local Footage names {FileName}, which is not a file name", name);
            return new NotFound("the recording's name isn't a file name");
        }

        var folder = recordingsFolder();
        var path = Path.Combine(folder, name);
        if (!File.Exists(path))
        {
            logger.LogWarning("Local Footage {FileName} is not in the recordings folder {Folder}", name, folder);
            return new NotFound("the recording isn't in the recordings folder");
        }

        return new Found(path);
    }

    private abstract record Lookup;

    private sealed record Found(string Path) : Lookup;

    private sealed record NotFound(string Reason) : Lookup;
}
