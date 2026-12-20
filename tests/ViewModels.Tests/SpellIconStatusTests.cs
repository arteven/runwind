using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.GameData;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

/// <summary>Spell icons as the status list and Settings show them: a line beside the game data, amber only when a download failed.</summary>
public sealed class SpellIconStatusTests
{
    private static readonly IconName[] Three = [IconName.Of("a.jpg")!, IconName.Of("b.jpg")!, IconName.Of("c.jpg")!];

    private readonly Harness _harness;
    private readonly StatusBarViewModel _statusBar;

    public SpellIconStatusTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        session.LoadSavedAsync(CancellationToken.None).GetAwaiter().GetResult();
        _harness = new Harness(session);
        _statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private GameDataSourceViewModel Line => _statusBar.GameData.Sources[^1];

    private Task FetchAsync(params IconName[] names) => _harness.SpellIcons.FetchAsync(names, Cancellation);

    [Fact]
    public void Before_any_download_the_line_is_up_to_date()
    {
        Line.Name.ShouldBe("Spell icons (Wowhead)");
        Line.SettingsName.ShouldBe("Spell icons");
        Line.SettingsVersion.ShouldBe("Wowhead");
        Line.State.ShouldBe(StatusState.Ok);
        Line.Line.ShouldBeNull();
        _statusBar.GameData.HasSources.ShouldBeTrue();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Downloads_under_way_are_a_ring_with_how_far_they_are()
    {
        _harness.IconSource.Gate = new TaskCompletionSource();

        var fetch = FetchAsync(Three);

        Line.State.ShouldBe(StatusState.Busy);
        Line.Line.ShouldBe("Downloading 0 of 3");
        Line.IsQuiet.ShouldBeTrue();
        _statusBar.Overall.ShouldBe(StatusState.Busy);

        _harness.IconSource.Gate.SetResult();
        await fetch;

        Line.State.ShouldBe(StatusState.Ok);
        Line.Line.ShouldBeNull();
        _statusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_failed_download_turns_the_line_amber_and_says_why()
    {
        _harness.IconSource.Missing.Add(Three[1]);

        await FetchAsync(Three);

        Line.State.ShouldBe(StatusState.Warning);
        Line.IsWarning.ShouldBeTrue();
        Line.Line.ShouldBe("1 icon failed: HTTP 404");
        Line.TooltipTitle.ShouldBe("Downloads failed");
        Line.TooltipDetail.ShouldBe("1 icon from wow.zamimg.com shows a generic glyph. It is asked for again at the next start.");
        _statusBar.Overall.ShouldBe(StatusState.Warning);
        _harness.IconLogger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Message.Contains("HTTP 404", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_download_that_breaks_is_degraded_but_working_not_an_error()
    {
        _harness.IconSource.Body = _ => throw new InvalidOperationException("broke");

        await FetchAsync(Three[0]);

        Line.State.ShouldBe(StatusState.Warning);
        _harness.IconLogger.Collector.GetSnapshot().ShouldContain(record => record.Exception is InvalidOperationException);
        _harness.IconLogger.Collector.GetSnapshot().ShouldAllBe(record => record.Level < LogLevel.Error);
    }

    [Fact]
    public async Task With_no_network_every_icon_fails_and_the_line_counts_them()
    {
        _harness.IconSource.Offline = "offline";

        await FetchAsync(Three);

        Line.Line.ShouldBe("3 icons failed: offline");
        Line.TooltipDetail.ShouldBe("3 icons from wow.zamimg.com show a generic glyph. They are asked for again at the next start.");
    }

    [Fact]
    public async Task A_stalled_download_holds_up_no_icon_the_cache_has()
    {
        var gate = _harness.IconSource.Gate = new TaskCompletionSource();
        _harness.GameDataStore.Icons[Three[1]] = [0xFF, 0xD8, 0xFF];
        var stalled = FetchAsync(Three[0]);

        await FetchAsync(Three[1]).WaitAsync(TimeSpan.FromSeconds(5), Cancellation);

        _harness.SpellIcons.Of(Three[1]).ShouldNotBeNull();
        stalled.IsCompleted.ShouldBeFalse();
        gate.SetResult();
        await stalled;
    }

    [Fact]
    public async Task A_stalled_download_leaves_the_free_slots_to_icons_asked_for_later()
    {
        var gate = _harness.IconSource.Gate = new TaskCompletionSource();
        var first = FetchAsync(Three[0]);

        var later = FetchAsync(Three[1]);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (_harness.IconSource.Requests.Count < 2)
        {
            await Task.Delay(1, timeout.Token);
        }

        Line.Line.ShouldBe("Downloading 0 of 2");
        gate.SetResult();
        await Task.WhenAll(first, later);
    }

    [Fact]
    public async Task Icons_the_cache_has_are_no_download()
    {
        foreach (var name in Three)
        {
            _harness.GameDataStore.Icons[name] = [0xFF, 0xD8, 0xFF];
        }

        _harness.IconSource.Offline = "offline";
        await FetchAsync(Three);

        _harness.IconSource.Requests.ShouldBeEmpty();
        Line.State.ShouldBe(StatusState.Ok);
    }
}
