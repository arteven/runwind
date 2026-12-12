namespace Runwind.Sources.Processes;

/// <summary>Runs another program to its end: how an adapter calls a tool.</summary>
public interface IProcessRunner
{
    /// <summary>Runs <paramref name="program"/> with the arguments, each passed as it is. Cancelling stops the program.</summary>
    Task<ProcessRun> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

/// <summary>What running a program came to. A closed type.</summary>
public abstract record ProcessRun
{
    private ProcessRun() { }

    public sealed record Exited(int ExitCode, string Output, string Error) : ProcessRun;

    /// <summary>There is no such program: not on <c>PATH</c> and not at that path.</summary>
    public sealed record NotFound : ProcessRun;
}
