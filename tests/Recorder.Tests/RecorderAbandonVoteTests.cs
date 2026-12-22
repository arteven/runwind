using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Shouldly;

namespace Runwind.Recorder.Tests;

// A key ended in game by a successful abandon vote: the game writes no end line then, only the teleport out, and the zeroed end line
// of the key only shows before the next key's start. The Recording must stop by itself.
//
// The lines are the real sequence of the owner's vote (Voidscar +18, 12/21/2026), pseudonymised under the fixture rules and cut to
// the stretch that matters: the previous key's zeroed end, the start, the ordinary combat, the last line the Recorder read at
// 23:06:28.139, and then the teleport out 0.5 s later. The longest gap between two lines of a real key is 10 s.
public class RecorderAbandonVoteTests
{
    private const string Header = "12/21/2026 23:03:08.1001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1";
    private const string Teleport = "12/21/2026 23:06:28.6381  ZONE_CHANGE,2771,\"Slayer's Rise\",0";

    private static readonly RecorderSettings AppDefaults = new(AutoRecord: true, WowLogsFolder: RecorderHarness.LogsFolder);

    private static string Aura(string time, string spell = "Battle Shout") =>
        $"12/21/2026 {time}  SPELL_AURA_APPLIED,Player-9004-00000001,\"Tank1-Realm1\",0x511,0x80000000,Player-9004-00000001,\"Tank1-Realm1\",0x511,0x80000000,6673,\"{spell}\",0x1,BUFF";

    private static string Damage(string time) =>
        $"12/21/2026 {time}  SPELL_DAMAGE,Player-9004-00000002,\"Dps1-Realm2\",0x511,0x80000000,Creature-0-1-2923-1-1-0000000001,\"Voidscar Guard\",0x10a48,0x80000000,100,\"Strike\",0x1";

    // The key up to the last line the Recorder read: the previous key's zeroed end right before this key's start, then combat.
    private static readonly string[] UpToTheLastLineRead =
    [
        Header,
        "12/21/2026 23:04:15.4561  CHALLENGE_MODE_END,2923,0,0,0,0.000000,0.000000",
        "12/21/2026 23:04:15.5991  CHALLENGE_MODE_START,\"Voidscar Arena\",2923,585,18,[9,10,147]",
        Aura("23:04:16.0021"),
        "12/21/2026 23:04:41.9021  MAP_CHANGE,2574,\"Voidscar Arena\",0.000000,1000.000000,0.000000,1000.000000",
        Damage("23:04:50.2001"),
        Damage("23:05:00.1001"),
        Aura("23:05:09.9001", "Power Word: Fortitude"),
        Damage("23:05:30.3001"),
        Damage("23:06:00.4001"),
        Aura("23:06:28.1391", "Heroism"),
    ];

    [Fact]
    public async Task A_vote_whose_teleport_was_never_read_stops_the_Recording_within_the_silence_and_the_dot_goes()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(saved: AppDefaults);

        await harness.PlayAsync(UpToTheLastLineRead);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording, "the Recording");

        harness.Time.Advance(new RecordingRulesSettings().Silence + TimeSpan.FromSeconds(1));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the silent Run");

        harness.Library.Runs.ShouldHaveSingleItem().Summary.Outcome.ShouldBe(new Outcome.Unknown(UnknownReason.LogWentSilent));
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Following>("the dot is gone, and Auto-record was not touched");
        harness.Capture.IsRunning.ShouldBeTrue("the engine goes on for the next key");
    }

    [Fact]
    public async Task A_teleport_out_read_late_counts_the_grace_from_its_own_time()
    {
        await using var harness = await RecorderHarness.StartedWithCaptureAsync(saved: AppDefaults);
        await harness.PlayAsync(UpToTheLastLineRead);
        await RecorderHarness.UntilAsync(() => harness.Recorder.Current is RecorderStatus.Recording, "the Recording");

        // The write reaches the file 40 s late: the teleport is read at 23:07:08, and 20 s of the grace are left.
        harness.Time.Advance(TimeSpan.FromSeconds(40));
        await harness.Tail.FeedAsync(Teleport);
        harness.Time.Advance(TimeSpan.FromSeconds(21));
        await RecorderHarness.UntilAsync(() => harness.Library.Runs.Count == 1, "the Abandoned Run");

        harness.Library.Runs.ShouldHaveSingleItem().Summary.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        harness.Recorder.Current.ShouldBeOfType<RecorderStatus.Following>();
    }
}
