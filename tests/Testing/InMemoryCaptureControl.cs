using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>What the Screen capture row's buttons ask of the Recorder, noted for a test or a design-data scene.</summary>
public sealed class InMemoryCaptureControl : ICaptureControl
{
    public bool HasChosenWindow { get; set; }

    /// <summary>How often Try again was asked.</summary>
    public int TryAgainCalls { get; private set; }

    /// <summary>How often Choose window again was asked.</summary>
    public int ChooseWindowAgainCalls { get; private set; }

    public Task TryAgainAsync(CancellationToken cancellationToken)
    {
        TryAgainCalls++;
        return Task.CompletedTask;
    }

    public Task ChooseWindowAgainAsync(CancellationToken cancellationToken)
    {
        ChooseWindowAgainCalls++;
        HasChosenWindow = false;
        return Task.CompletedTask;
    }
}
