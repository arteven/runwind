using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Shouldly;

namespace Runwind.Recorder.Tests;

// A key ended in game by a successful abandon vote: the game writes no end line then, only the teleport out, and the zeroed end line
// of the key only shows before the next key's start. The Recording must stop as Abandoned by itself.
public class RecorderAbandonVoteTests
{
    private const string Header = "12/15/2026 23:00:00.0001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1";

    // The sequence of a vote: the previous key's zeroed end right before this key's start, the key, then the teleport out and nothing more.
    private static readonly string[] Vote =
    [
        Header,
        "12/15/2026 23:04:15.1001  CHALLENGE_MODE_END,2923,0,0,0,0.000000,0.000000",
        "12/15/2026 23:04:15.1011  CHALLENGE_MODE_START,\"Voidscar Arena\",2923,585,18,[10,9,147]",
        "12/15/2026 23:04:20.2001  SPELL_AURA_APPLIED,Player-9004-00000001,\"Tank1-Realm1\",0x511,0x80000000,Player-9004-00000001,\"Tank1-Realm1\",0x511,0x80000000,6673,\"Battle Shout\",0x1,BUFF",
        "12/15/2026 23:05:10.3001  SPELL_DAMAGE,Player-9004-00000002,\"Dps1-Realm2\",0x511,0x80000000,Creature-0-1-2923-1-1-0000000001,\"Voidscar Guard\",0x10a48,0x80000000,100,\"Strike\",0x1",
        "12/15/2026 23:06:30.4001  ZONE_CHANGE,0,\"Silvermoon City\",0",
    ];

    [Fact]
    public async Task A_teleport_out_after_an_abandon_vote_stops_the_Recording_as_Abandoned_once_the_grace_ran_out_with_no_further_lines()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync();

        await harness.PlayAsync(Vote);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording, "the Recording");
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Recording>("the grace has not run out");

        harness.Time.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(1));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Abandoned Run");

        harness.Library.Runs.ShouldHaveSingleItem().Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Following>();
        harness.Capture.IsRunning.ShouldBeTrue("the engine goes on for the next key");
    }
}
