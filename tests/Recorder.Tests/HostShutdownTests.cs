using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Runwind.Core.Recording;
using Shouldly;

namespace Runwind.Recorder.Tests;

// What Main runs once the UI loop has ended: Avalonia's synchronization context is still on the main thread and nothing pumps it.
public class HostShutdownTests
{
    private const string Header = "12/15/2026 22:00:00.0001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1";

    [Fact]
    public async Task Stopping_the_Recorder_while_a_log_is_followed_with_capture_running_completes_from_a_dead_UI_context()
    {
        var harness = await RecorderHarness.StartedWithCaptureAsync();
        await harness.Tail.OpenAsync(RecorderHarness.LogFile, existing: false, Header);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Following, "following");
        var host = new RecorderHost(harness);

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var main = new Thread(() =>
        {
            // The UI loop has ended: this context takes what is posted to it and never runs it.
            SynchronizationContext.SetSynchronizationContext(new DeadContext());
            try
            {
                HostShutdown.Run(host);
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        main.Start();

        await done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Stopped>();
        harness.Capture.IsRunning.ShouldBeFalse();
    }

    private sealed class DeadContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new InvalidOperationException("The UI loop has ended.");
    }

    // The host of the app, with the Recorder its one hosted service.
    private sealed class RecorderHost(RecorderHarness harness) : IHost, IAsyncDisposable
    {
        public IServiceProvider Services { get; } = new ServiceCollection().BuildServiceProvider();

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default) => harness.Recorder.StopAsync(cancellationToken);

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => harness.DisposeAsync();
    }
}
