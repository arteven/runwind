using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The person column of the Library and Your characters in Settings → Recording, over the real Core.
public sealed class YourCharactersTests
{
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;

    public YourCharactersTests()
    {
        var session = new WarcraftLogsSession(new InMemoryWarcraftLogsAuthSource(TimeProvider.System), new InMemoryCredentialsStore(), TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(session);
        _shell = new ShellViewModel(session, _harness.Library, _harness.NewSettings(session), new StatusBarViewModel(session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView), _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private RecordingSettingsViewModel Recording => _shell.Settings.Recording;

    private async Task KeepAsync(RecordedFixtureRun fixture)
    {
        var workflow = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), _harness.RunLibrary, NullLogger<AddRecordedRunWorkflow>.Instance);
        (await workflow.AddAsync(new RecordedRun(fixture.Id, FixtureRuns.ReadSlice(fixture), fixture.FootageFile, new VideoState.Recorded()), Cancel)).ShouldBeOfType<AddRecordedRunOutcome.Created>();
    }

    // A Raider.IO Run of a key whose healer is called <healer>.
    private async Task OpenRaiderIoRunWithHealerAsync(string healer)
    {
        var listing = new RaiderIoRunJson
        {
            Dungeon = "Blinding Vale",
            Level = 20,
            Roster =
            [
                new("Tank1", "tank", "Protection", "Paladin"),
                new(healer, "healer", "Restoration", "Shaman"),
                new("Dps1", "dps", "Havoc", "Demon Hunter"),
                new("Dps2", "dps", "Frost", "Mage"),
                new("Dps3", "dps", "Marksmanship", "Hunter"),
            ],
        };
        _harness.Know(listing);
        _harness.Library.Link = listing.Link;
        await _harness.Library.OpenCommand.ExecuteAsync(null);
    }

    private RunRowViewModel RowOf(string dungeonLevel) => _harness.Library.Runs.Single(row => row.DungeonLevel == dungeonLevel);

    [Fact]
    public async Task Every_recorded_Run_has_the_person_icon_with_its_character_in_the_tooltip()
    {
        await _shell.StartAsync(Cancel);
        await KeepAsync(FixtureRuns.Voidscar);
        await KeepAsync(FixtureRuns.MurderRow);

        foreach (var row in _harness.Library.Runs)
        {
            row.IsYours.ShouldBeTrue();
            row.YouPlayedTooltip.ShouldBe("You played · Healer1");
        }
    }

    [Fact]
    public async Task A_Raider_IO_Run_of_a_stranger_has_no_person_icon()
    {
        await _shell.StartAsync(Cancel);
        await OpenRaiderIoRunWithHealerAsync("Brannox");

        RowOf("Blinding Vale +20").IsYours.ShouldBeFalse();
    }

    [Fact]
    public async Task Recorded_Runs_fill_Your_characters_and_a_Raider_IO_Run_of_one_of_them_gets_the_icon()
    {
        await _shell.StartAsync(Cancel);
        await OpenRaiderIoRunWithHealerAsync("Healer1");
        RowOf("Blinding Vale +20").IsYours.ShouldBeFalse("nothing is recorded yet, so no character is yours");
        Recording.CharactersText.ShouldBe("None yet");

        await KeepAsync(FixtureRuns.Voidscar);

        Recording.CharactersText.ShouldBe("Healer1");
        var row = RowOf("Blinding Vale +20");
        row.IsYours.ShouldBeTrue();
        row.YouPlayedTooltip.ShouldBe("You played · Healer1");
    }

    [Fact]
    public async Task A_character_added_by_hand_gives_the_icon_to_a_Raider_IO_Run_of_theirs_and_is_kept()
    {
        await _shell.StartAsync(Cancel);
        await OpenRaiderIoRunWithHealerAsync("Brannox");
        var changed = new List<string?>();
        _harness.Library.Runs.Single().PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Recording.BeginAddCharacterCommand.Execute(null);
        Recording.IsAddingCharacter.ShouldBeTrue();
        Recording.NewCharacter = "  Brannox ";
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        Recording.IsAddingCharacter.ShouldBeFalse();
        Recording.CharactersText.ShouldBe("Brannox");
        var row = _harness.Library.Runs.Single();
        row.IsYours.ShouldBeTrue();
        row.YouPlayedTooltip.ShouldBe("You played · Brannox");
        changed.ShouldContain(nameof(RunRowViewModel.IsYours));
        _harness.RecorderSettingsStore.Saved.YourCharacters.ShouldBe(["Brannox"]);
    }

    [Fact]
    public async Task A_character_is_matched_by_name_whatever_its_case()
    {
        await _shell.StartAsync(Cancel);
        await OpenRaiderIoRunWithHealerAsync("Brannox");

        Recording.NewCharacter = "brannox";
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        _harness.Library.Runs.Single().IsYours.ShouldBeTrue();
    }

    [Fact]
    public async Task Your_characters_lists_the_recorded_ones_first_then_the_added_ones_each_once()
    {
        await _shell.StartAsync(Cancel);
        await KeepAsync(FixtureRuns.Voidscar);
        await KeepAsync(FixtureRuns.MurderRow);
        Recording.NewCharacter = "Brannox";
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        Recording.CharactersText.ShouldBe("Healer1, Brannox");
        Recording.HasNoCharacters.ShouldBeFalse();
    }

    [Theory]
    [InlineData("", "Type the character's name.")]
    [InlineData("   ", "Type the character's name.")]
    [InlineData("Healer1", "Healer1 is already one of your characters.")]
    [InlineData("healer1", "healer1 is already one of your characters.")]
    public async Task A_blank_or_known_name_is_refused_with_the_reason_and_the_field_stays(string typed, string reason)
    {
        await _shell.StartAsync(Cancel);
        await KeepAsync(FixtureRuns.Voidscar);

        Recording.BeginAddCharacterCommand.Execute(null);
        Recording.NewCharacter = typed;
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        Recording.CharacterError.ShouldBe(reason);
        Recording.ShowsCharacterError.ShouldBeTrue();
        Recording.IsAddingCharacter.ShouldBeTrue();
        Recording.CharactersText.ShouldBe("Healer1");
        _harness.RecorderSettingsStore.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancel_takes_the_field_and_its_reason_away()
    {
        await _shell.StartAsync(Cancel);
        Recording.BeginAddCharacterCommand.Execute(null);
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        Recording.CancelAddCharacterCommand.Execute(null);

        Recording.IsAddingCharacter.ShouldBeFalse();
        Recording.CharacterError.ShouldBeNull();
        Recording.NewCharacter.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_character_that_could_not_be_saved_still_counts_and_the_page_says_so()
    {
        await _shell.StartAsync(Cancel);
        _harness.RecorderSettingsStore.SaveFailure = new IOException("disk full");

        Recording.NewCharacter = "Brannox";
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        Recording.CharactersText.ShouldBe("Brannox");
        Recording.SaveError.ShouldBe(SettingsViewModel.CouldNotSave);
    }

    [Fact]
    public async Task Characters_added_by_hand_are_there_after_a_restart()
    {
        await _shell.StartAsync(Cancel);
        Recording.NewCharacter = "Brannox";
        await Recording.AddCharacterCommand.ExecuteAsync(null);

        _harness.Restart();
        await _harness.Recording.LoadAsync(Cancel);

        _harness.Recording.CharactersText.ShouldBe("Brannox");
    }

    [Fact]
    public async Task A_recorded_Run_whose_Log_flagged_no_player_says_You_played_alone_and_adds_no_character()
    {
        await _shell.StartAsync(Cancel);
        var id = RunId.Parse("01J0KEYZZZZZZZZZZZZZZZZZZZ");
        var kept = new AddRecordedRunWorkflow(new RunFactsReaderRegistry([new RecordedRunFactsReader()]), _harness.RunLibrary, NullLogger<AddRecordedRunWorkflow>.Instance);
        var created = (await kept.AddAsync(new RecordedRun(FixtureRuns.Voidscar.Id, FixtureRuns.ReadSlice(FixtureRuns.Voidscar), null, new VideoState.NoVideo("none")), Cancel)).ShouldBeOfType<AddRecordedRunOutcome.Created>();
        await _harness.RunLibrary.RemoveAsync(created.Run.Id, Cancel);
        var unflagged = created.Run with { Id = id, Origin = new RunOrigin.Recorded(id), Summary = created.Run.Summary with { PlayedAs = null }, Footage = [] };
        await _harness.RunLibrary.AddAsync(unflagged, [], Cancel);

        var row = _harness.Library.Runs.Single();
        row.IsYours.ShouldBeTrue();
        row.YouPlayedTooltip.ShouldBe("You played");
        Recording.CharactersText.ShouldBe("None yet");
    }

    [Fact]
    public async Task Removing_the_last_recorded_Run_of_a_character_takes_them_off_Your_characters_but_not_one_added_by_hand()
    {
        await _shell.StartAsync(Cancel);
        await KeepAsync(FixtureRuns.Voidscar);
        Recording.CharactersText.ShouldBe("Healer1");

        await _harness.RunLibrary.RemoveAsync(FixtureRuns.Voidscar.Id, Cancel);

        Recording.CharactersText.ShouldBe("None yet");

        await KeepAsync(FixtureRuns.Voidscar);
        Recording.NewCharacter = "Brannox";
        await Recording.AddCharacterCommand.ExecuteAsync(null);
        await _harness.RunLibrary.RemoveAsync(FixtureRuns.Voidscar.Id, Cancel);

        Recording.CharactersText.ShouldBe("Brannox");
    }

    [Fact]
    public async Task Changing_another_recorder_setting_does_not_tell_the_rows_Your_characters_changed()
    {
        await _shell.StartAsync(Cancel);
        await KeepAsync(FixtureRuns.Voidscar);
        var changed = 0;
        _harness.Library.Runs.Single().PropertyChanged += (_, e) => changed += e.PropertyName == nameof(RunRowViewModel.IsYours) ? 1 : 0;

        Recording.AutoRecord = true;
        await Recording.SaveTask;

        changed.ShouldBe(0);
    }
}
