namespace Runwind.Core.Recording;

/// <summary>
/// Stops a capture child that outlived the Runwind that started it, found by the process id a Recording's sidecar kept. An extension
/// point with one production adapter (Linux's, in the Recorder), and a scripted fake for tests.
/// </summary>
public interface ILeftoverCaptureStopper
{
    /// <summary>
    /// Stops the capture program running as <paramref name="processId"/>, when that process still is one: an id is reused over time,
    /// and a process that is something else is never touched.
    /// </summary>
    Task<LeftoverStop> StopAsync(int processId, CancellationToken cancellationToken);
}

/// <summary>What looking for a leftover capture child came to. A closed type.</summary>
public abstract record LeftoverStop
{
    private LeftoverStop() { }

    /// <summary>No such process: the child ended with Runwind.</summary>
    public sealed record NotRunning : LeftoverStop;

    /// <summary>The process was the capture program, and it is stopped.</summary>
    public sealed record Stopped : LeftoverStop;

    /// <summary>The id is now another program's, which is left alone.</summary>
    public sealed record NotCapture : LeftoverStop;

    /// <summary>It is the capture program, and it could not be stopped.</summary>
    public sealed record Failed(string Reason) : LeftoverStop;
}
