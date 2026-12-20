using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>The game, running or not as a test says.</summary>
public sealed class InMemoryWowProcess : IWowProcess
{
    public bool Running { get; set; }

    public Task<bool> IsRunningAsync(CancellationToken cancellationToken) => Task.FromResult(Running);
}
