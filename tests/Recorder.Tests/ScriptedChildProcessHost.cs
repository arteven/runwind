using System.Threading.Channels;
using Runwind.Recorder.Capture;

namespace Runwind.Recorder.Tests;

/// <summary>
/// A process host a test scripts: no program runs. What a started "process" prints and when it ends is up to the test, which gets it
/// as the program starts (<see cref="OnStart"/>) or later through <see cref="Processes"/>.
/// </summary>
public sealed class ScriptedChildProcessHost : IChildProcessHost
{
    /// <summary>Runs as a program is started, before the caller has the process: a script for what it prints and how it ends.</summary>
    public Action<ScriptedChildProcess>? OnStart { get; set; }

    /// <summary>Every process started, in order.</summary>
    public List<ScriptedChildProcess> Processes { get; } = [];

    public IChildProcess Start(string program, IReadOnlyList<string> arguments)
    {
        var process = new ScriptedChildProcess(Processes.Count + 1000, program, arguments);
        Processes.Add(process);
        OnStart?.Invoke(process);
        return process;
    }
}

/// <summary>A child process a test runs by hand.</summary>
public sealed class ScriptedChildProcess(int id, string program, IReadOnlyList<string> arguments) : IChildProcess
{
    private readonly Channel<string> _output = Channel.CreateUnbounded<string>();
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Id { get; } = id;

    public string Program { get; } = program;

    public IReadOnlyList<string> Arguments { get; } = arguments;

    public ChannelReader<string> Output => _output.Reader;

    public Task<int> Exited => _exited.Task;

    /// <summary>Whether <see cref="Kill"/> was called while it ran.</summary>
    public bool Killed { get; private set; }

    public bool Disposed { get; private set; }

    /// <summary>The program prints a line.</summary>
    public void Print(string line) => _output.Writer.TryWrite(line);

    /// <summary>The program ends with this exit code, and its output with it.</summary>
    public void Exit(int code)
    {
        _output.Writer.TryComplete();
        _exited.TrySetResult(code);
    }

    public void Kill()
    {
        if (_exited.Task.IsCompleted)
        {
            return;
        }

        Killed = true;
        Exit(137);
    }

    public void Dispose()
    {
        Disposed = true;
        Kill();
    }
}
