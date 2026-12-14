using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Runwind.Sources.Processes;

/// <summary>Runs programs as child processes, with no shell and no window.</summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    // "No such file or directory", the same number on Unix (ENOENT) and Windows (ERROR_FILE_NOT_FOUND).
    private const int NoSuchFile = 2;

    public async Task<ProcessRun> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == NoSuchFile)
        {
            return new ProcessRun.NotFound();
        }

        try
        {
            // Both at once: a program that fills one pipe while the other is read would otherwise wait for ever.
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return new ProcessRun.Exited(process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            // Its children too: yt-dlp can start a JavaScript runtime.
            process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
