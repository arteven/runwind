using System.Diagnostics;
using System.Text;
using System.ComponentModel;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Runwind.Recorder.Capture;

/// <summary>Runs programs as child processes of Runwind, with no shell and no window.</summary>
public sealed class SystemChildProcessHost(ILogger<SystemChildProcessHost> logger) : IChildProcessHost
{
    // How long the output gets to finish after the program has ended: a helper it started can keep the pipes open for good.
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(1);

    public IChildProcess Start(string program, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        try
        {
            process.Start();
        }
        catch
        {
            process.Dispose();
            throw;
        }

        return new SystemChildProcess(process, logger);
    }

    private sealed class SystemChildProcess : IChildProcess
    {
        private readonly Process _process;
        private readonly ILogger _logger;
        private readonly Channel<string> _output = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

        public SystemChildProcess(Process process, ILogger logger)
        {
            _process = process;
            _logger = logger;
            Id = process.Id;
            var pumps = Task.WhenAll(PumpAsync(process.StandardOutput), PumpAsync(process.StandardError));
            Exited = WaitAsync(pumps);
        }

        public int Id { get; }

        public ChannelReader<string> Output => _output.Reader;

        public Task<int> Exited { get; }

        public void Kill()
        {
            try
            {
                _process.Kill(entireProcessTree: false);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogDebug(ex, "Process {ProcessId} was already over when it was killed", Id);
            }
            catch (Win32Exception ex)
            {
                _logger.LogWarning(ex, "Process {ProcessId} could not be killed", Id);
            }
        }

        public void Dispose()
        {
            Kill();
            Exited.ContinueWith(_ => _process.Dispose(), TaskScheduler.Default);
        }

        private async Task PumpAsync(StreamReader reader)
        {
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    _output.Writer.TryWrite(line);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // The process was disposed while a helper still held its pipes.
                _logger.LogDebug(ex, "The output of process {ProcessId} was closed under the reader", Id);
            }
        }

        private async Task<int> WaitAsync(Task pumps)
        {
            await _process.WaitForExitAsync();
            if (await Task.WhenAny(pumps, Task.Delay(DrainLimit)) != pumps)
            {
                _logger.LogWarning("Process {ProcessId} ended but its output stayed open: a program it started still holds it", Id);
            }

            _output.Writer.TryComplete();
            return _process.ExitCode;
        }
    }
}
