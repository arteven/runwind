using Runwind.Core.Footage;
using Runwind.Core.Tools;

namespace Runwind.Sources.Footage;

/// <summary>
/// The adapter for Footage the Recorder wrote in the recordings folder. Playing a recording comes later, so it answers that there
/// is nothing to play yet: the Replay shows the Footage as unavailable and runs along the Log. It needs no tool.
/// </summary>
public sealed class LocalFootageResolver : IFootageResolver
{
    private const string Reason = "recorded video can't be played yet";

    public bool Handles(FootageLocator locator) => locator is FootageLocator.Local;

    public IReadOnlyList<Tool> ToolsFor(FootageLocator locator) => [];

    public Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        Task.FromResult<FootageResolution>(new FootageResolution.Unavailable(Reason));

    public Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        Task.FromResult<FootageAvailability>(new FootageAvailability.Unknown(Reason));
}
