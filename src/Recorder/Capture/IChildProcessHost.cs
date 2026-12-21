using System.Threading.Channels;

namespace Runwind.Recorder.Capture;

/// <summary>
/// Starts a program that keeps running and is talked to while it does, which the process runner (it waits for the end) can't.
/// The capture driver's own small process host: one production adapter, <see cref="SystemChildProcessHost"/>.
/// </summary>
public interface IChildProcessHost
{
    /// <summary>Starts <paramref name="program"/> with no shell and no window. Throws <see cref="System.ComponentModel.Win32Exception"/> when it can't be started.</summary>
    IChildProcess Start(string program, IReadOnlyList<string> arguments);
}

/// <summary>A child process that is running or has ended.</summary>
public interface IChildProcess : IDisposable
{
    int Id { get; }

    /// <summary>Everything the program writes, standard output and error together, a line at a time. Completes when both ends close.</summary>
    ChannelReader<string> Output { get; }

    /// <summary>Completes with the exit code when the program ends.</summary>
    Task<int> Exited { get; }

    /// <summary>Ends the program at once, with no chance to clean up. Does nothing when it has ended.</summary>
    void Kill();
}
