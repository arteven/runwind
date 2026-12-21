using System.Diagnostics;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Recorder.Capture;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The leftover-capture stopper against real processes: one that runs as gpu-screen-recorder (a sleep with that name), one that doesn't.
public sealed class ProcLeftoverCaptureStopperTests : IDisposable
{
    private readonly List<Process> _started = [];

    public ProcLeftoverCaptureStopperTests() => Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/bin/bash"), "Needs Linux's /proc and bash");

    public void Dispose()
    {
        foreach (var process in _started)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            process.Dispose();
        }
    }

    [Fact]
    public async Task A_process_running_as_gpu_screen_recorder_is_stopped()
    {
        var process = await StartAsync("exec -a /usr/bin/gpu-screen-recorder sleep 60", "gpu-screen-recorder");

        var result = await Stopper().StopAsync(process.Id, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<LeftoverStop.Stopped>();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.HasExited.ShouldBeTrue();
    }

    [Fact]
    public async Task A_process_that_is_another_program_is_left_running()
    {
        var process = await StartAsync("exec sleep 60", "sleep");

        var result = await Stopper().StopAsync(process.Id, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<LeftoverStop.NotCapture>();
        process.HasExited.ShouldBeFalse("a reused process id is never killed");
    }

    [Fact]
    public async Task A_program_with_the_name_inside_its_own_is_left_running()
    {
        var process = await StartAsync("exec -a /usr/bin/gpu-screen-recorder-gtk sleep 60", "gpu-screen-recorder-gtk");

        var result = await Stopper().StopAsync(process.Id, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<LeftoverStop.NotCapture>();
        process.HasExited.ShouldBeFalse("only gpu-screen-recorder itself is stopped");
    }

    [Fact]
    public async Task A_process_that_is_gone_is_not_running()
    {
        using var finished = Process.Start(new ProcessStartInfo("/bin/true") { UseShellExecute = false }).ShouldNotBeNull();
        await finished.WaitForExitAsync(TestContext.Current.CancellationToken);

        var result = await Stopper().StopAsync(finished.Id, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<LeftoverStop.NotRunning>();
    }

    private static ProcLeftoverCaptureStopper Stopper() => new(new FakeLogger<ProcLeftoverCaptureStopper>());

    // Starts a shell that becomes the program, and waits until /proc says it has.
    private async Task<Process> StartAsync(string script, string expectedProgram)
    {
        var process = Process.Start(new ProcessStartInfo("/bin/bash") { ArgumentList = { "-c", script }, UseShellExecute = false }).ShouldNotBeNull();
        _started.Add(process);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!(File.Exists($"/proc/{process.Id}/cmdline") && Path.GetFileName((await File.ReadAllTextAsync($"/proc/{process.Id}/cmdline", TestContext.Current.CancellationToken)).Split('\0')[0]) == expectedProgram))
        {
            (DateTime.UtcNow < deadline).ShouldBeTrue($"{expectedProgram} to start");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        return process;
    }
}
