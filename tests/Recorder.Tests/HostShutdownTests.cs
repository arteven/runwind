using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Runwind.Core.Library;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Threading;
using Runwind.Testing;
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

    [Fact]
    public async Task Stopping_during_a_key_keeps_the_Run_at_once_from_a_dead_UI_context()
    {
        // The Library and the settings are loaded on the UI's context, which ends once the key records.
        var ui = new EndingContext();
        var harness = await RecorderHarness.StartedWithCaptureAsync(uiContext: ui);
        await harness.PlayAsync(RecorderHarness.LinesOf(FixtureRuns.MurderRow));
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording, "the key recording");
        ui.End();
        var host = new RecorderHost(harness);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await RunOnAsync(ui, () =>
        {
            HostShutdown.Run(host);
            return Task.CompletedTask;
        });

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1.5), "no call waits out its 2 s for a UI loop that is gone");
        harness.LibraryLog.Collector.GetSnapshot().ShouldAllBe(record => record.Level < Microsoft.Extensions.Logging.LogLevel.Warning);
        (await harness.Store.ScanAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
    }

    // Runs on a thread of its own with `context` as its synchronization context, as the app's main thread is.
    private static Task RunOnAsync(SynchronizationContext context, Func<Task> work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                work().GetAwaiter().GetResult();
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }).Start();
        return done.Task;
    }

    // A UI context that runs what is posted to it until it ends, and takes it and drops it from then on.
    private sealed class EndingContext : SynchronizationContext
    {
        private volatile bool _ended;

        public void End() => _ended = true;

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (!_ended)
            {
                ThreadPool.QueueUserWorkItem(_ => d(state));
            }
        }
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
        public IServiceProvider Services { get; } = new ServiceCollection()
            .AddSingleton<IUiLoopBound>(harness.Library)
            .AddSingleton<IUiLoopBound>(harness.Settings)
            .BuildServiceProvider();

        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default) => harness.Recorder.StopAsync(cancellationToken);

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => harness.DisposeAsync();
    }
}
