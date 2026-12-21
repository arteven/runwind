using System.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

public class NotifySendNotifierTests
{
    private readonly ScriptedChildProcessHost _host = new();
    private readonly FakeLogger<NotifySendNotifier> _log = new();

    private NotifySendNotifier Notifier() => new(_host, _log);

    [Fact]
    public async Task A_notification_is_shown_by_notify_send_with_a_default_action_under_Runwinds_name()
    {
        using var notifier = Notifier();

        await notifier.NotifyAsync("Runwind isn't recording video", "screen capture didn't start", TestContext.Current.CancellationToken);

        var process = _host.Processes.ShouldHaveSingleItem();
        process.Program.ShouldBe("notify-send");
        process.Arguments.ShouldBe(["--app-name=Runwind", "--action=default=Show Runwind", "--wait", "Runwind isn't recording video", "screen capture didn't start"]);
    }

    [Fact]
    public async Task A_click_prints_the_default_action_and_raises_Clicked()
    {
        using var notifier = Notifier();
        var clicked = new TaskCompletionSource();
        notifier.Clicked += (_, _) => clicked.TrySetResult();
        await notifier.NotifyAsync("s", "b", TestContext.Current.CancellationToken);

        var process = _host.Processes.Single();
        process.Print("default");
        process.Exit(0);

        await clicked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_notification_closed_without_a_click_raises_nothing()
    {
        using var notifier = Notifier();
        var clicks = 0;
        notifier.Clicked += (_, _) => clicks++;
        await notifier.NotifyAsync("s", "b", TestContext.Current.CancellationToken);

        _host.Processes.Single().Exit(0);
        await Task.Delay(100, TestContext.Current.CancellationToken);

        clicks.ShouldBe(0);
        _host.Processes.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_notify_send_that_fails_is_run_again_without_the_action_so_the_notification_is_not_lost()
    {
        using var notifier = Notifier();
        await notifier.NotifyAsync("s", "b", TestContext.Current.CancellationToken);

        _host.Processes.Single().Exit(1);
        await RecorderHarness.UntilAsync(() => _host.Processes.Count == 2, "the plain notification");

        _host.Processes[1].Arguments.ShouldBe(["--app-name=Runwind", "s", "b"]);
        _log.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_desktop_without_notify_send_gets_a_warning_and_no_exception()
    {
        _host.OnStart = _ => throw new Win32Exception("No such file or directory");
        using var notifier = Notifier();

        await notifier.NotifyAsync("s", "b", TestContext.Current.CancellationToken);

        _log.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task Disposing_the_notifier_ends_the_notifications_it_still_waits_for()
    {
        var notifier = Notifier();
        await notifier.NotifyAsync("s", "b", TestContext.Current.CancellationToken);

        notifier.Dispose();

        _host.Processes.Single().Disposed.ShouldBeTrue();
    }
}
