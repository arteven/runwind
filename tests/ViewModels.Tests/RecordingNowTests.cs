using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Recording;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// What shows while a key records, over a scripted Recorder status and the fake clock: the red dot and its tooltip, the
// recording row at the top of the Library, and the question asked before the app quits.
public class RecordingNowTests
{
    private static readonly RecordingKey Key = new("Voidscar Arena", 2923, 16);

    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public RecordingNowTests()
    {
        var auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        auth.AddClient("id", "secret");
        var session = new WarcraftLogsSession(auth, new InMemoryCredentialsStore { Saved = new("id", "secret") }, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        var statusBar = new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), statusBar, _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private RecordingNowViewModel Now => _harness.RecordingNow;

    private void StartRecording(TimeSpan ago = default) =>
        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, _harness.Time.GetUtcNow() - ago);

    [Fact]
    public void Nothing_shows_while_no_key_records()
    {
        Now.IsRecording.ShouldBeFalse();
        Now.TooltipTitle.ShouldBeEmpty();
        _harness.RecorderSource.Current = new RecorderStatus.Following();
        Now.IsRecording.ShouldBeFalse();
    }

    [Fact]
    public void While_a_key_records_the_dot_says_what_and_for_how_long()
    {
        StartRecording(new TimeSpan(0, 12, 4));

        Now.IsRecording.ShouldBeTrue();
        Now.TooltipTitle.ShouldBe("Recording · Voidscar Arena +16");
        Now.Elapsed.ShouldBe("12:04");
        _shell.StatusBar.Recorder.Now.ShouldBeSameAs(Now);
    }

    [Fact]
    public void A_key_without_video_reads_Log_only_and_the_error_icon_replaces_the_dot()
    {
        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, _harness.Time.GetUtcNow() - new TimeSpan(0, 3, 0), LogOnly: true);

        Now.IsRecording.ShouldBeTrue("its Log is still recorded, so quitting still asks");
        Now.IsLogOnly.ShouldBeTrue();
        Now.ShowsDot.ShouldBeFalse();
        Now.TooltipTitle.ShouldBe("Not recording video · Voidscar Arena +16");
        Now.FootageText.ShouldBe("Log only");
        _shell.StatusBar.Overall.ShouldBe(StatusState.Error);
    }

    [Fact]
    public void A_key_whose_video_stopped_keeps_recording_its_Log_and_the_error_icon_replaces_the_dot()
    {
        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, _harness.Time.GetUtcNow() - new TimeSpan(0, 3, 0), VideoStopped: true);

        Now.IsRecording.ShouldBeTrue("its Log is still recorded, so quitting still asks");
        Now.IsVideoStopped.ShouldBeTrue();
        Now.IsLogOnly.ShouldBeFalse("there is a video, which stops short");
        Now.ShowsDot.ShouldBeFalse();
        Now.ShowsErrorIcon.ShouldBeTrue();
        Now.TooltipTitle.ShouldBe("Not recording video · Voidscar Arena +16");
        Now.FootageText.ShouldBe("Log only", "video is no longer being recorded");
        _shell.StatusBar.Overall.ShouldBe(StatusState.Error);

        _harness.RecorderSource.Current = new RecorderStatus.Following();

        Now.IsVideoStopped.ShouldBeFalse();
        Now.ShowsErrorIcon.ShouldBeFalse();
        _shell.StatusBar.Overall.ShouldNotBe(StatusState.Error);
    }

    [Fact]
    public void A_key_whose_video_begins_late_goes_back_to_the_red_dot()
    {
        var since = _harness.Time.GetUtcNow();
        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, since, LogOnly: true);

        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, since);

        Now.IsLogOnly.ShouldBeFalse();
        Now.ShowsDot.ShouldBeTrue();
        Now.TooltipTitle.ShouldBe("Recording · Voidscar Arena +16");
        Now.FootageText.ShouldBe("Recording");
        _shell.StatusBar.Overall.ShouldNotBe(StatusState.Error);
    }

    [Fact]
    public void A_Log_only_key_that_ends_clears_the_error_icon()
    {
        _harness.RecorderSource.Current = new RecorderStatus.Recording(Key, _harness.Time.GetUtcNow(), LogOnly: true);

        _harness.RecorderSource.Current = new RecorderStatus.Following();

        Now.IsLogOnly.ShouldBeFalse();
        _shell.StatusBar.Overall.ShouldNotBe(StatusState.Error);
    }

    [Fact]
    public void The_elapsed_time_counts_every_second_and_gains_hours_past_the_first()
    {
        StartRecording(new TimeSpan(0, 59, 58));
        Now.Elapsed.ShouldBe("59:58");

        _harness.Time.Advance(TimeSpan.FromSeconds(1));
        Now.Elapsed.ShouldBe("59:59");

        _harness.Time.Advance(TimeSpan.FromSeconds(3));
        Now.Elapsed.ShouldBe("1:00:02");
    }

    [Fact]
    public void A_start_in_the_future_counts_from_zero()
    {
        StartRecording(TimeSpan.FromSeconds(-30));

        Now.Elapsed.ShouldBe("0:00");
    }

    [Fact]
    public void The_dot_goes_when_the_key_ends_and_the_count_stops()
    {
        StartRecording(new TimeSpan(0, 1, 0));
        _harness.RecorderSource.Current = new RecorderStatus.Following();

        Now.IsRecording.ShouldBeFalse();
        Now.Elapsed.ShouldBeEmpty();
        var changes = 0;
        Now.PropertyChanged += (_, _) => changes++;
        _harness.Time.Advance(TimeSpan.FromSeconds(5));
        changes.ShouldBe(0);
    }

    [Fact]
    public void A_tick_that_lands_after_the_key_ended_leaves_the_count_empty()
    {
        // On a UI thread the tick is posted, and can run after the status has already cleared the count.
        var queue = new QueuedContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            using var now = new RecordingNowViewModel(_harness.RecorderSource, _harness.Time);
            StartRecording(new TimeSpan(0, 1, 0));
            queue.RunAll();
            now.Elapsed.ShouldBe("1:00");

            _harness.Time.Advance(TimeSpan.FromSeconds(1));
            _harness.RecorderSource.Current = new RecorderStatus.Following();
            queue.RunAll();

            now.IsRecording.ShouldBeFalse();
            now.Elapsed.ShouldBeEmpty();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

        public void RunAll()
        {
            while (_posted.TryDequeue(out var item))
            {
                item.Callback(item.State);
            }
        }
    }

    [Fact]
    public void The_Library_tops_its_table_with_the_recording_row_only_while_a_key_records()
    {
        var row = _harness.Library.ActiveRecording;
        row.IsRecording.ShouldBeFalse();

        StartRecording(new TimeSpan(0, 12, 4));

        row.IsRecording.ShouldBeTrue();
        row.Dungeon.ShouldBe("Voidscar Arena +16");
        row.Date.ShouldBe("Today");
        row.Elapsed.ShouldBe("12:04");
        row.FootageText.ShouldBe("Recording");
        _harness.Library.HasLibraryRuns.ShouldBeFalse("the row is not a Run in the Library");
    }

    [Fact]
    public void The_status_icon_keeps_the_other_problems_for_the_popover_while_the_dot_shows()
    {
        // Warcraft Logs is not connected here, so the overall state is a warning; the dot replaces the icon but not the popover's lines.
        StartRecording();

        _shell.StatusBar.Recorder.Now.IsRecording.ShouldBeTrue();
        _shell.StatusBar.Components.ShouldNotBeEmpty();
    }

    [Fact]
    public void Closing_with_nothing_recording_quits_at_once()
    {
        var approved = false;
        _shell.QuitApproved += (_, _) => approved = true;

        _shell.RequestQuit().ShouldBeTrue();

        _shell.QuitConfirmation.ShouldBeNull();
        approved.ShouldBeFalse("the caller closes the window itself");
    }

    [Fact]
    public void Closing_while_a_key_records_asks_first()
    {
        StartRecording();

        _shell.RequestQuit().ShouldBeFalse();

        _shell.QuitConfirmation.ShouldNotBeNull();
        QuitWhileRecordingViewModel.Question.ShouldBe("A key is recording. Stop it and quit?");
    }

    [Fact]
    public void Asking_twice_keeps_the_one_question()
    {
        StartRecording();
        _shell.RequestQuit();
        var first = _shell.QuitConfirmation;

        _shell.RequestQuit().ShouldBeFalse();

        _shell.QuitConfirmation.ShouldBeSameAs(first);
    }

    [Fact]
    public void Cancel_takes_the_question_down_and_the_key_keeps_recording()
    {
        StartRecording();
        var approved = false;
        _shell.QuitApproved += (_, _) => approved = true;
        _shell.RequestQuit();

        _shell.QuitConfirmation!.CancelCommand.Execute(null);

        _shell.QuitConfirmation.ShouldBeNull();
        approved.ShouldBeFalse();
        Now.IsRecording.ShouldBeTrue();
    }

    [Fact]
    public void Stop_and_quit_approves_the_quit()
    {
        StartRecording();
        var approved = 0;
        _shell.QuitApproved += (_, _) => approved++;
        _shell.RequestQuit();

        _shell.QuitConfirmation!.StopAndQuitCommand.Execute(null);

        approved.ShouldBe(1);
        _shell.QuitConfirmation.ShouldBeNull();
    }

    [Fact]
    public void The_question_goes_when_the_key_ends_while_it_is_up()
    {
        StartRecording();
        _shell.RequestQuit();

        _harness.RecorderSource.Current = new RecorderStatus.Following();

        _shell.QuitConfirmation.ShouldBeNull();
        _shell.RequestQuit().ShouldBeTrue();
    }
}
