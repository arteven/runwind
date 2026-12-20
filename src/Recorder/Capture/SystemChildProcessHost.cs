using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace Runwind.Recorder.Capture;

/// <summary>Runs programs as child processes of Runwind, with no shell and no window.</summary>
public sealed class SystemChildProcessHost : IChildProcessHost
{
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

        return new SystemChildProcess(process);
    }

    private sealed class SystemChildProcess : IChildProcess
    {
        private readonly Process _process;
        private readonly Channel<string> _output = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

        public SystemChildProcess(Process process)
        {
            _process = process;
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
            catch (InvalidOperationException)
            {
                // Already over.
            }
        }

        public void Dispose()
        {
            Kill();
            Exited.ContinueWith(_ => _process.Dispose(), TaskScheduler.Default);
        }

        private async Task PumpAsync(StreamReader reader)
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                _output.Writer.TryWrite(line);
            }
        }

        private async Task<int> WaitAsync(Task pumps)
        {
            await _process.WaitForExitAsync();
            await pumps;
            _output.Writer.TryComplete();
            return _process.ExitCode;
        }
    }
}
