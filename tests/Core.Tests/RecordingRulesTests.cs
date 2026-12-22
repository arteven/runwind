using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.Core.Tests;

public class RecordingRulesTests
{
    private static readonly RecordingKey Key = new("Pit of Saron", 658, 12);
    private static readonly RecordingKey OtherLevel = Key with { Level = 13 };
    private static readonly RecordingKey OtherDungeon = new("Skyreach", 1209, 12);
    private const int City = 2552;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero));
    private readonly DateTimeOffset _t0;
    private readonly RecordingRules _rules;

    public RecordingRulesTests()
    {
        _t0 = _time.GetUtcNow();
        _rules = new RecordingRules(_time);
    }

    // Game time and wall-clock time move together; a log line is written "now".
    private DateTimeOffset Now => _time.GetUtcNow();

    private void Wait(TimeSpan span) => _time.Advance(span);

    // A key in progress: the game writes a line at least once a minute.
    private void Play(double seconds)
    {
        for (var left = seconds; left > 0; left -= 60)
        {
            Wait(Seconds(Math.Min(60, left)));
            Line();
        }
    }

    private IReadOnlyList<RecordingAction> Send(RecordingInput input) => _rules.Handle(input);

    private IReadOnlyList<RecordingAction> Tick() => Send(new RecordingInput.Tick());

    private IReadOnlyList<RecordingAction> Start(RecordingKey? key = null) => Send(new RecordingInput.StartLine(key ?? Key, Now));

    private IReadOnlyList<RecordingAction> End(bool success = true) => Send(new RecordingInput.EndLine(Key.InstanceId, Key.Level, success, 1_500_000, Now));

    // The line the game writes for a key that was left: the instance id kept, everything else zero.
    private IReadOnlyList<RecordingAction> ZeroedEnd() => Send(new RecordingInput.EndLine(Key.InstanceId, 0, false, 0, Now));

    private IReadOnlyList<RecordingAction> Zone(int mapId) => Send(new RecordingInput.ZoneChange(mapId, Now));

    private IReadOnlyList<RecordingAction> Line() => Send(new RecordingInput.OtherLine(Now));

    private static RecordingAction.Stop OnlyStop(IReadOnlyList<RecordingAction> actions) => actions.OfType<RecordingAction.Stop>().ShouldHaveSingleItem();

    private static void ShouldNotStop(IReadOnlyList<RecordingAction> actions) => actions.OfType<RecordingAction.Stop>().ShouldBeEmpty();

    private static TimeSpan Seconds(double s) => TimeSpan.FromSeconds(s);

    // --- Start ---

    [Fact]
    public void A_start_line_begins_a_Recording_and_shows_it_in_the_status()
    {
        var actions = Start();

        actions.ShouldBe([new RecordingAction.Start(Key, _t0), new RecordingAction.StatusChanged(new RecordingStatus.Recording(Key))]);
        _rules.Status.ShouldBe(new RecordingStatus.Recording(Key));
    }

    [Fact]
    public void Nothing_starts_without_a_start_line()
    {
        Line().ShouldBeEmpty();
        Zone(Key.InstanceId).ShouldBeEmpty();
        End().ShouldBeEmpty();
        Tick().ShouldBeEmpty();
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void A_repeated_start_line_for_the_same_key_is_a_re_entry_and_changes_nothing()
    {
        Start();
        Wait(Seconds(30));

        Start().ShouldBeEmpty();

        _rules.Status.ShouldBe(new RecordingStatus.Recording(Key));
    }

    [Fact]
    public void A_repeated_start_line_for_the_same_key_keeps_the_dungeon_running_after_a_zone_change()
    {
        Start();
        Zone(City);
        Wait(Seconds(30));
        Start().ShouldBeEmpty();
        Zone(Key.InstanceId);
        Wait(Seconds(60));

        ShouldNotStop(Tick());
    }

    [Fact]
    public void A_start_line_for_a_different_level_closes_the_Recording_and_opens_a_new_one()
    {
        Start();
        Wait(Seconds(100));

        var actions = Start(OtherLevel);

        OnlyStop(actions).ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), Now, Now));
        actions.OfType<RecordingAction.Start>().ShouldHaveSingleItem().Key.ShouldBe(OtherLevel);
        _rules.Status.ShouldBe(new RecordingStatus.Recording(OtherLevel));
    }

    [Fact]
    public void A_start_line_for_a_different_dungeon_closes_the_Recording_and_opens_a_new_one()
    {
        Start();
        Wait(Seconds(100));

        var actions = Start(OtherDungeon);

        OnlyStop(actions).Outcome.ShouldBe(new Outcome.Abandoned());
        actions.OfType<RecordingAction.Start>().ShouldHaveSingleItem().Key.ShouldBe(OtherDungeon);
    }

    [Fact]
    public void A_different_key_after_leaving_the_dungeon_ends_the_old_Run_at_the_exit()
    {
        Start();
        Wait(Seconds(100));
        var exit = Now;
        Zone(City);
        Wait(Seconds(4));

        var actions = Start(OtherLevel);

        // The footage is cut where the new Recording begins, which is before the exit's 10 s tail.
        OnlyStop(actions).ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), exit, Now));
    }

    [Fact]
    public void A_zeroed_end_line_closes_the_Recording_as_Abandoned()
    {
        Start();
        Play(200);

        var actions = ZeroedEnd();

        OnlyStop(actions).ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), Now, Now));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void A_zeroed_end_line_while_idle_is_ignored()
    {
        ZeroedEnd().ShouldBeEmpty();
    }

    [Fact]
    public void A_zeroed_end_line_after_leaving_the_dungeon_stops_as_Abandoned_at_the_exit()
    {
        Start();
        Wait(Seconds(100));
        var exit = Now;
        Zone(City);
        Wait(Seconds(4));

        OnlyStop(ZeroedEnd()).ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), exit, Now));
    }

    [Fact]
    public void A_zeroed_end_line_right_before_a_start_line_closes_the_previous_Recording()
    {
        Start();
        Wait(Seconds(100));
        ZeroedEnd();

        var actions = Start(OtherLevel);

        ShouldNotStop(actions);
        actions.OfType<RecordingAction.Start>().ShouldHaveSingleItem().Key.ShouldBe(OtherLevel);
    }

    [Fact]
    public void An_end_line_for_another_key_is_ignored()
    {
        Start();
        Play(300);

        ShouldNotStop(Send(new RecordingInput.EndLine(OtherDungeon.InstanceId, OtherDungeon.Level, true, 1_500_000, Now)));
        ShouldNotStop(Send(new RecordingInput.EndLine(Key.InstanceId, OtherLevel.Level, true, 1_500_000, Now)));
        Wait(Seconds(10));
        ShouldNotStop(Tick());
        _rules.Status.ShouldBe(new RecordingStatus.Recording(Key));
    }

    // --- Completed ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_completed_key_stops_after_the_tail_with_the_Outcome_from_the_success_flag(bool success)
    {
        Start();
        Play(1500);
        var endedAt = Now;
        ShouldNotStop(End(success));

        Wait(Seconds(4.9));
        ShouldNotStop(Tick());
        Wait(Seconds(0.1));
        var stop = OnlyStop(Tick());

        stop.ShouldBe(new RecordingAction.Stop(success ? new Outcome.Timed() : new Outcome.OverTime(), endedAt, null));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void The_tail_is_a_setting_and_zero_stops_on_the_end_line()
    {
        var rules = new RecordingRules(_time, new RecordingRulesSettings { Tail = TimeSpan.Zero });
        rules.Handle(new RecordingInput.StartLine(Key, Now));

        var actions = rules.Handle(new RecordingInput.EndLine(Key.InstanceId, Key.Level, true, 1_500_000, Now));

        OnlyStop(actions).Outcome.ShouldBe(new Outcome.Timed());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public void A_tail_outside_zero_to_sixty_seconds_is_refused(double seconds)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new RecordingRules(_time, new RecordingRulesSettings { Tail = Seconds(seconds) }));
    }

    [Fact]
    public void A_grace_or_silence_that_is_not_positive_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new RecordingRules(_time, new RecordingRulesSettings { Grace = TimeSpan.Zero }));
        Should.Throw<ArgumentOutOfRangeException>(() => new RecordingRules(_time, new RecordingRulesSettings { Silence = TimeSpan.Zero }));
    }

    [Fact]
    public void A_grace_that_is_not_shorter_than_the_silence_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new RecordingRules(_time, new RecordingRulesSettings { Grace = Seconds(60), Silence = Seconds(60) }));
    }

    [Fact]
    public void Lines_after_the_end_line_do_not_change_a_completed_Recording()
    {
        Start();
        Play(900);
        var endedAt = Now;
        End();
        Wait(Seconds(1));
        Zone(City);
        ZeroedEnd().ShouldBeEmpty();
        Wait(Seconds(4));

        OnlyStop(Tick()).ShouldBe(new RecordingAction.Stop(new Outcome.Timed(), endedAt, null));
    }

    [Fact]
    public void Leaving_the_dungeon_during_the_tail_does_not_make_a_completed_key_Abandoned()
    {
        Start();
        End();
        Zone(City);
        Wait(Seconds(5));

        OnlyStop(Tick()).Outcome.ShouldBe(new Outcome.Timed());
    }

    [Fact]
    public void A_start_line_during_the_tail_finishes_the_completed_Recording_and_opens_a_new_one()
    {
        Start();
        Play(1500);
        var endedAt = Now;
        End(success: false);
        Wait(Seconds(2));

        var actions = Start(OtherLevel);

        OnlyStop(actions).ShouldBe(new RecordingAction.Stop(new Outcome.OverTime(), endedAt, null));
        _rules.Status.ShouldBe(new RecordingStatus.Recording(OtherLevel));
    }

    [Fact]
    public void The_game_closing_during_the_tail_keeps_the_completed_Outcome()
    {
        Start();
        End();

        OnlyStop(Send(new RecordingInput.GameGone())).Outcome.ShouldBe(new Outcome.Timed());
    }

    // --- Left the dungeon ---

    [Fact]
    public void Leaving_the_dungeon_and_not_coming_back_stops_as_Abandoned_trimmed_to_the_exit_plus_ten_seconds()
    {
        Start();
        Play(600);
        var exit = Now;
        ShouldNotStop(Zone(City));

        Wait(Seconds(59));
        ShouldNotStop(Line());
        Wait(Seconds(1));
        var stop = OnlyStop(Tick());

        stop.ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), exit, exit + Seconds(10)));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void An_abandon_vote_teleport_with_no_line_after_it_stops_as_Abandoned_on_ticks_alone()
    {
        // The vote writes no end line: the previous key's zeroed end shows right before this key's start, and after the teleport out the log is quiet.
        ZeroedEnd();
        Start();
        Play(90);
        var exit = Now;
        Zone(City);

        for (var second = 0; second < 59; second++)
        {
            Wait(Seconds(1));
            ShouldNotStop(Tick());
        }

        Wait(Seconds(1));
        var stop = OnlyStop(Tick());

        stop.ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), exit, exit + Seconds(10)));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void Coming_back_within_the_grace_continues_the_same_Recording()
    {
        Start();
        Play(600);
        Zone(City);
        Wait(Seconds(40));
        ShouldNotStop(Zone(Key.InstanceId));

        Play(600);
        ShouldNotStop(Tick());
        _rules.Status.ShouldBe(new RecordingStatus.Recording(Key));
    }

    [Fact]
    public void Coming_back_clears_the_grace_so_a_later_exit_starts_a_new_one()
    {
        Start();
        Zone(City);
        Wait(Seconds(40));
        Zone(Key.InstanceId);
        Wait(Seconds(40));
        var secondExit = Now;
        Zone(City);

        Wait(Seconds(59));
        ShouldNotStop(Line());
        Wait(Seconds(1));

        OnlyStop(Tick()).EndedAt.ShouldBe(secondExit);
    }

    [Fact]
    public void A_second_zone_change_out_does_not_restart_the_grace()
    {
        Start();
        var exit = Now;
        Zone(City);
        Wait(Seconds(40));
        Zone(City + 1);
        Wait(Seconds(20));

        OnlyStop(Tick()).EndedAt.ShouldBe(exit);
    }

    [Fact]
    public void The_grace_is_a_setting()
    {
        var rules = new RecordingRules(_time, new RecordingRulesSettings { Grace = Seconds(30) });
        rules.Handle(new RecordingInput.StartLine(Key, Now));
        rules.Handle(new RecordingInput.ZoneChange(City, Now));
        Wait(Seconds(30));

        rules.Handle(new RecordingInput.Tick()).OfType<RecordingAction.Stop>().ShouldHaveSingleItem().Outcome.ShouldBe(new Outcome.Abandoned());
    }

    [Fact]
    public void A_zone_change_out_read_late_counts_the_grace_from_its_own_time()
    {
        // The game wrote the teleport out 40 s before the host read it (a batched write): only 20 s of the grace are left.
        Start();
        Play(90);
        var exit = Now;
        Wait(Seconds(40));
        Send(new RecordingInput.ZoneChange(City, exit));

        Wait(Seconds(19));
        ShouldNotStop(Tick());
        Wait(Seconds(1));

        OnlyStop(Tick()).ShouldBe(new RecordingAction.Stop(new Outcome.Abandoned(), exit, exit + Seconds(10)));
    }

    [Fact]
    public void A_late_zone_change_back_after_the_grace_ran_out_does_not_save_the_Recording()
    {
        Start();
        Zone(City);
        Wait(Seconds(90)); // no tick arrived in time

        OnlyStop(Zone(Key.InstanceId)).Outcome.ShouldBe(new Outcome.Abandoned());
    }

    // --- Silence ---

    [Fact]
    public void A_silent_log_stops_as_Unknown_ending_at_the_last_line_and_trimmed_to_it()
    {
        Start();
        Play(300);
        var lastLine = Now;

        Wait(Seconds(119));
        ShouldNotStop(Tick());
        Wait(Seconds(1));
        var stop = OnlyStop(Tick());

        stop.ShouldBe(new RecordingAction.Stop(new Outcome.Unknown(UnknownReason.LogWentSilent), lastLine, lastLine));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void Every_line_resets_the_silence()
    {
        Start();
        for (var i = 0; i < 5; i++)
        {
            Wait(Seconds(100));
            Line();
            ShouldNotStop(Tick());
        }
    }

    [Fact]
    public void The_silence_limit_is_a_setting()
    {
        var rules = new RecordingRules(_time, new RecordingRulesSettings { Grace = Seconds(30), Silence = Seconds(60) });
        rules.Handle(new RecordingInput.StartLine(Key, Now));
        Wait(Seconds(60));

        rules.Handle(new RecordingInput.Tick()).OfType<RecordingAction.Stop>().ShouldHaveSingleItem().Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.LogWentSilent));
    }

    [Fact]
    public void After_a_suspend_the_first_line_finds_the_silence_already_ran_out()
    {
        Start();
        var lastLine = Now;
        Wait(Seconds(3600));

        var actions = Line();

        OnlyStop(actions).ShouldBe(new RecordingAction.Stop(new Outcome.Unknown(UnknownReason.LogWentSilent), lastLine, lastLine));
    }

    [Fact]
    public void The_silence_alone_does_not_stop_a_Recording_that_is_waiting_out_the_tail()
    {
        Start();
        End();
        Wait(Seconds(5));

        OnlyStop(Tick()).Outcome.ShouldBe(new Outcome.Timed());
    }

    // --- Game gone ---

    [Fact]
    public void The_game_disappearing_stops_as_Unknown_ending_at_the_last_line_with_nothing_trimmed()
    {
        Start();
        Play(300);
        var lastLine = Now;
        Wait(Seconds(8));

        var stop = OnlyStop(Send(new RecordingInput.GameGone()));

        stop.ShouldBe(new RecordingAction.Stop(new Outcome.Unknown(UnknownReason.GameClosed), lastLine, null));
        _rules.Status.ShouldBe(new RecordingStatus.Idle());
    }

    [Fact]
    public void A_start_line_after_a_game_crash_is_recorded_so_the_tailer_must_not_replay_it()
    {
        // The rules only know what they are told: a key re-entered after a crash is kept out by the tailer
        // following the log from its end, not by the rules.
        Start();
        Play(300);
        Send(new RecordingInput.GameGone());

        Start().OfType<RecordingAction.Start>().ShouldHaveSingleItem();
    }

    [Fact]
    public void The_game_disappearing_while_idle_does_nothing()
    {
        Send(new RecordingInput.GameGone()).ShouldBeEmpty();
    }

    // --- After a stop ---

    [Fact]
    public void A_new_start_line_after_a_stop_begins_the_next_Recording()
    {
        Start();
        End();
        Wait(Seconds(5));
        Tick();

        var actions = Start(OtherDungeon);

        actions.OfType<RecordingAction.Start>().ShouldHaveSingleItem().Key.ShouldBe(OtherDungeon);
        ShouldNotStop(actions);
    }

    [Fact]
    public void The_same_key_started_again_after_it_stopped_is_a_new_Recording()
    {
        Start();
        Zone(City);
        Wait(Seconds(120));
        Tick();

        Start().OfType<RecordingAction.Start>().ShouldHaveSingleItem().Key.ShouldBe(Key);
    }

    [Fact]
    public void The_status_is_reported_only_when_it_changes()
    {
        Start();

        Line().ShouldBeEmpty();
        Tick().ShouldBeEmpty();
        Start().ShouldBeEmpty();
    }

    // --- Warnings ---

    [Theory]
    [InlineData(RecordingWarning.KeyRunningWhenRunwindOpened)]
    [InlineData(RecordingWarning.KeyRunningWhenLoggingStarted)]
    public void A_key_already_running_raises_its_warning(RecordingWarning warning)
    {
        var actions = Send(new RecordingInput.KeyAlreadyRunning(warning, Key.InstanceId));

        actions.ShouldBe([new RecordingAction.StatusChanged(new RecordingStatus.Idle(warning))]);
        _rules.Status.ShouldBe(new RecordingStatus.Idle(warning));
    }

    [Theory]
    [InlineData(RecordingWarning.KeyRunningWhenRunwindOpened)]
    [InlineData(RecordingWarning.KeyRunningWhenLoggingStarted)]
    public void A_warning_clears_at_the_next_start_line(RecordingWarning warning)
    {
        Send(new RecordingInput.KeyAlreadyRunning(warning, Key.InstanceId));

        var actions = Start(OtherDungeon);

        actions.ShouldBe([new RecordingAction.Start(OtherDungeon, _t0), new RecordingAction.StatusChanged(new RecordingStatus.Recording(OtherDungeon))]);
    }

    [Theory]
    [InlineData(RecordingWarning.KeyRunningWhenRunwindOpened)]
    [InlineData(RecordingWarning.KeyRunningWhenLoggingStarted)]
    public void A_warning_clears_on_leaving_the_dungeon(RecordingWarning warning)
    {
        Send(new RecordingInput.KeyAlreadyRunning(warning, Key.InstanceId));
        Zone(Key.InstanceId).ShouldBeEmpty(); // still in it

        var actions = Zone(City);

        actions.ShouldBe([new RecordingAction.StatusChanged(new RecordingStatus.Idle())]);
    }

    [Fact]
    public void A_warning_clears_when_the_game_closes()
    {
        Send(new RecordingInput.KeyAlreadyRunning(RecordingWarning.KeyRunningWhenRunwindOpened, Key.InstanceId));

        Send(new RecordingInput.GameGone()).ShouldBe([new RecordingAction.StatusChanged(new RecordingStatus.Idle())]);
    }

    [Fact]
    public void The_warning_does_not_stop_a_Recording_or_get_raised_over_one()
    {
        Start();

        Send(new RecordingInput.KeyAlreadyRunning(RecordingWarning.KeyRunningWhenLoggingStarted, OtherDungeon.InstanceId)).ShouldBeEmpty();

        _rules.Status.ShouldBe(new RecordingStatus.Recording(Key));
    }

    [Fact]
    public void The_warning_stays_through_silence_and_other_lines()
    {
        Send(new RecordingInput.KeyAlreadyRunning(RecordingWarning.KeyRunningWhenRunwindOpened, Key.InstanceId));

        Line().ShouldBeEmpty();
        Wait(Seconds(3600));
        Tick().ShouldBeEmpty();
        _rules.Status.ShouldBe(new RecordingStatus.Idle(RecordingWarning.KeyRunningWhenRunwindOpened));
    }
}
