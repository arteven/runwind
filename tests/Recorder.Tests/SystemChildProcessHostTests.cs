using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Recorder.Capture;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The real process host against /bin/sh.
public sealed class SystemChildProcessHostTests
{
    private readonly SystemChildProcessHost _host = new(NullLogger<SystemChildProcessHost>.Instance);

    public SystemChildProcessHostTests() => Assert.SkipUnless(OperatingSystem.IsLinux(), "The programs are Unix ones");

    [Fact]
    public async Task A_program_ends_with_its_exit_code_and_its_output_comes_a_line_at_a_time()
    {
        using var process = _host.Start("/bin/sh", ["-c", "echo one; echo two >&2; exit 3"]);

        (await process.Exited.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).ShouldBe(3);
        var lines = new List<string>();
        await foreach (var line in process.Output.ReadAllAsync(TestContext.Current.CancellationToken))
        {
            lines.Add(line);
        }

        lines.Order().ShouldBe(["one", "two"]);
    }

    [Fact]
    public async Task A_program_that_ends_while_something_it_started_keeps_its_output_open_still_ends()
    {
        // The helper (sleep) inherits the pipes and outlives the program, as a helper of gpu-screen-recorder could.
        using var process = _host.Start("/bin/sh", ["-c", "sleep 6 & exit 4"]);

        (await process.Exited.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken)).ShouldBe(4);
    }
}
