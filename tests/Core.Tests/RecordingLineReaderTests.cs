using Runwind.Core.Recording;
using Shouldly;

namespace Runwind.Core.Tests;

// One hand-written line per shape the Recorder sorts, and the scanner that tells whether a key is running.
public class RecordingLineReaderTests
{
    private const string Start = "12/15/2026 22:58:12.6441  CHALLENGE_MODE_START,\"Voidscar Arena\",2923,585,16,[10,9,147]";

    [Fact]
    public void A_start_line_names_the_key_by_dungeon_instance_and_level()
    {
        var input = RecordingLineReader.Read(Start).ShouldBeOfType<RecordingInput.StartLine>();

        input.Key.ShouldBe(new RecordingKey("Voidscar Arena", 2923, 16));
        input.At.ShouldBe(new DateTimeOffset(2026, 12, 15, 22, 58, 12, 644, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void An_end_line_has_its_success_flag_and_total_time_and_a_zeroed_one_says_the_key_was_left()
    {
        var end = RecordingLineReader.Read("12/15/2026 23:24:14.5161  CHALLENGE_MODE_END,2923,1,16,1673391,427.637695,3391.907227").ShouldBeOfType<RecordingInput.EndLine>();
        var zeroed = RecordingLineReader.Read("12/15/2026 23:43:17.1821  CHALLENGE_MODE_END,1762,0,0,0,0.000000,0.000000").ShouldBeOfType<RecordingInput.EndLine>();

        end.ShouldSatisfyAllConditions(
            line => line.InstanceId.ShouldBe(2923),
            line => line.Level.ShouldBe(16),
            line => line.Success.ShouldBeTrue(),
            line => line.TotalMs.ShouldBe(1673391),
            line => line.IsZeroed.ShouldBeFalse());
        zeroed.IsZeroed.ShouldBeTrue();
    }

    [Fact]
    public void A_zone_change_line_has_its_instance_and_difficulty_and_a_keystone_dungeon_is_difficulty_8()
    {
        var dungeon = RecordingLineReader.Read("12/15/2026 22:00:01.0001  ZONE_CHANGE,2923,\"Voidscar Arena\",8").ShouldBeOfType<RecordingInput.ZoneChange>();
        var city = RecordingLineReader.Read("12/15/2026 23:45:42.6601  ZONE_CHANGE,0,\"Silvermoon City\",0").ShouldBeOfType<RecordingInput.ZoneChange>();

        dungeon.InstanceId.ShouldBe(2923);
        dungeon.IsKeystone.ShouldBeTrue();
        city.IsKeystone.ShouldBeFalse();
    }

    [Fact]
    public void Any_other_line_only_shows_the_log_is_alive_and_a_line_with_no_stamp_is_not_one()
    {
        RecordingLineReader.Read("12/15/2026 22:58:12.6441  SPELL_DAMAGE,Player-1,\"Name, with comma\",0x511").ShouldBeOfType<RecordingInput.OtherLine>();
        RecordingLineReader.Read("").ShouldBeNull();
        RecordingLineReader.Read("not a combat log line").ShouldBeNull();
    }

    [Fact]
    public void A_start_line_with_too_few_fields_is_just_a_line()
    {
        RecordingLineReader.Read("12/15/2026 22:58:12.6441  CHALLENGE_MODE_START,\"Voidscar Arena\"").ShouldBeOfType<RecordingInput.OtherLine>();
    }

    [Fact]
    public void The_scanner_sees_a_key_running_until_it_ends_is_zeroed_or_is_left()
    {
        var scanner = new RunningKeyScanner();
        scanner.Add(RecordingLineReader.Read(Start));
        scanner.RunningInstanceId.ShouldBe(2923);

        scanner.Add(RecordingLineReader.Read("12/15/2026 22:59:00.0001  ZONE_CHANGE,2923,\"Voidscar Arena\",8"));
        scanner.RunningInstanceId.ShouldBe(2923, "the same instance is not leaving");

        scanner.Add(RecordingLineReader.Read("12/15/2026 23:00:00.0001  ZONE_CHANGE,0,\"Silvermoon City\",0"));
        scanner.RunningInstanceId.ShouldBeNull();

        scanner.Add(RecordingLineReader.Read(Start));
        scanner.Add(RecordingLineReader.Read("12/15/2026 23:24:14.5161  CHALLENGE_MODE_END,2923,1,16,1673391,0,0"));
        scanner.RunningInstanceId.ShouldBeNull();

        scanner.Add(RecordingLineReader.Read(Start));
        scanner.Add(RecordingLineReader.Read("12/15/2026 23:43:17.1821  CHALLENGE_MODE_END,1762,0,0,0,0,0"));
        scanner.RunningInstanceId.ShouldBeNull("a zeroed end closes whichever key was running");
    }
}
