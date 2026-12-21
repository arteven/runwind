using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A leftover-capture stopper a test scripts: it notes the process ids it was asked about and answers what it is told to.</summary>
public sealed class ScriptedLeftoverCaptureStopper : ILeftoverCaptureStopper
{
    /// <summary>What every stop answers.</summary>
    public LeftoverStop Answer { get; set; } = new LeftoverStop.NotRunning();

    /// <summary>The process ids asked about, oldest first.</summary>
    public List<int> Asked { get; } = [];

    public Task<LeftoverStop> StopAsync(int processId, CancellationToken cancellationToken)
    {
        Asked.Add(processId);
        return Task.FromResult(Answer);
    }
}
