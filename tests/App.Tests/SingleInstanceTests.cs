using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Shouldly;

namespace Runwind.App.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runwind-single-instance-" + Guid.NewGuid().ToString("N"));
    private readonly string _pipeName = "runwind-test-" + Guid.NewGuid().ToString("N");
    private readonly FakeLogger _logger = new();
    private readonly List<SingleInstance> _acquired = [];

    private string LockFile => Path.Combine(_folder, "state", "runwind.lock");

    public void Dispose()
    {
        foreach (var instance in _acquired)
        {
            instance.Dispose();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void The_first_launch_gets_the_lock()
    {
        Acquire().ShouldNotBeNull();
        File.Exists(LockFile).ShouldBeTrue();
    }

    [Fact]
    public void A_second_launch_does_not_get_the_lock()
    {
        Acquire().ShouldNotBeNull();

        Acquire().ShouldBeNull();
    }

    [Fact]
    public void The_lock_can_be_taken_again_after_the_first_instance_is_disposed()
    {
        var first = Acquire();
        first.ShouldNotBeNull();
        first.Dispose();

        Acquire().ShouldNotBeNull();
    }

    [Fact]
    public async Task Signalling_raises_ActivationRequested_on_the_primary()
    {
        var primary = Acquire();
        primary.ShouldNotBeNull();
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        primary.ActivationRequested += (_, _) => activated.TrySetResult();

        var delivered = await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken);

        delivered.ShouldBeTrue();
        await activated.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_primary_keeps_listening_after_an_activation()
    {
        var primary = Acquire();
        primary.ShouldNotBeNull();
        var activations = 0;
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        primary.ActivationRequested += (_, _) =>
        {
            if (Interlocked.Increment(ref activations) == 2)
            {
                second.TrySetResult();
            }
        };

        (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();

        await second.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_handler_that_throws_does_not_stop_the_listener()
    {
        var primary = Acquire();
        primary.ShouldNotBeNull();
        var attempts = 0;
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        primary.ActivationRequested += (_, _) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw new InvalidOperationException("boom");
            }

            second.TrySetResult();
        };

        (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();

        await second.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Signalling_with_no_primary_returns_false_and_warns()
    {
        var delivered = await SingleInstance.SignalPrimaryAsync(
            _pipeName, TimeSpan.FromMilliseconds(300), _logger, TestContext.Current.CancellationToken);

        delivered.ShouldBeFalse();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_listener_comes_back_on_a_pipe_name_a_disposed_instance_used()
    {
        Acquire()!.Dispose();
        var primary = Acquire();
        primary.ShouldNotBeNull();
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        primary.ActivationRequested += (_, _) => activated.TrySetResult();

        (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();

        await activated.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_pipe_socket_left_by_a_crashed_process_does_not_stop_the_listener()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Named pipes are Unix sockets only on Linux.");
        var socketPath = Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + _pipeName);

        // A bound socket that nothing listens on is what a crashed process leaves behind. Disposing it would unlink the file.
        using var stale = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        stale.Bind(new UnixDomainSocketEndPoint(socketPath));

        Directory.EnumerateFileSystemEntries(Path.GetTempPath(), Path.GetFileName(socketPath)).ShouldNotBeEmpty();
        try
        {
            var primary = Acquire();
            primary.ShouldNotBeNull();
            var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            primary.ActivationRequested += (_, _) => activated.TrySetResult();

            (await SingleInstance.SignalPrimaryAsync(_pipeName, Patience, _logger, TestContext.Current.CancellationToken)).ShouldBeTrue();

            await activated.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(socketPath);
        }
    }

    [Fact]
    public void The_pipe_name_is_stable_for_a_state_folder_and_differs_between_folders()
    {
        SingleInstance.PipeNameFor("/a/state").ShouldBe(SingleInstance.PipeNameFor("/a/state"));
        SingleInstance.PipeNameFor("/a/state").ShouldNotBe(SingleInstance.PipeNameFor("/b/state"));
    }

    private SingleInstance? Acquire()
    {
        var instance = SingleInstance.TryAcquire(LockFile, _pipeName, _logger);
        if (instance is not null)
        {
            _acquired.Add(instance);
        }

        return instance;
    }
}
