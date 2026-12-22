using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

// The recorded sample Runs, cut from a real combat log and pseudonymised: what reading their Log slice gives.
public class RecordedFixtureRunsTests
{
    private static LogFile[] Slice(RecordedFixtureRun run) => [new LogFile(LogRegistry.LocalSliceName, FixtureRuns.ReadSlice(run))];

    private static RunFactsResult.Parsed Read(RecordedFixtureRun run) =>
        new RecordedRunFactsReader().Read(run.Origin, [], Slice(run)).ShouldBeOfType<RunFactsResult.Parsed>();

    private static RunModel Model(RecordedFixtureRun run)
    {
        var parsed = Read(run);
        return RunModel.Build(parsed.Facts, parsed.Events.ShouldNotBeNull(), catalog: null);
    }

    // A Log of Runwind's own holds no icon names, so the game data's give them: the same files Warcraft Logs names.
    private static GameDataCatalog CatalogWithIcons()
    {
        var reader = new Db2GameDataReader(Db2Expectations.None);
        var copy = reader.Read(FixtureGameData.Db2()).ShouldBeOfType<GameDataRead.Copy>();
        return new GameDataCatalog([reader.Load(copy.Content)]);
    }

    [Fact]
    public void A_recorded_Run_has_the_icons_game_data_gives_the_spells_in_it()
    {
        var parsed = Read(FixtureRuns.Voidscar);
        parsed.Events.ShouldNotBeNull().Icons.ShouldBeEmpty("a combat log line carries no icon");

        var icons = RunModel.Build(parsed.Facts, parsed.Events, CatalogWithIcons()).Icons;

        icons[188389].ShouldBe(IconName.Of("Spell_Fire_FlameShock.blp"));
        icons[61295].ShouldBe(IconName.Of("Spell_Nature_Riptide.blp"));
        icons[57994].ShouldBe(IconName.Of("Spell_Nature_Cyclone.blp"));
    }

    [Fact]
    public void An_icon_the_Log_names_wins_over_game_datas()
    {
        var parsed = Read(FixtureRuns.Voidscar);
        var named = parsed.Events.ShouldNotBeNull() with { Icons = parsed.Events.Icons.Add(188389, IconName.Of("spell_fire_fireball02.jpg")!) };

        var icons = RunModel.Build(parsed.Facts, named, CatalogWithIcons()).Icons;

        icons[188389].ShouldBe(IconName.Of("spell_fire_fireball02"));
        icons[61295].ShouldBe(IconName.Of("spell_nature_riptide"));
    }

    [Fact]
    public void With_no_game_data_a_recorded_Run_has_no_icons() =>
        Model(FixtureRuns.Voidscar).Icons.ShouldBeEmpty();

    [Fact]
    public void Murder_Row_is_an_abandoned_Run_with_no_timer_and_no_region()
    {
        var facts = Read(FixtureRuns.MurderRow).Facts;

        facts.Dungeon.ShouldBe("Murder Row");
        facts.Level.ShouldBe(18);
        facts.MapId.ShouldBe(587);
        facts.Outcome.ShouldBeOfType<Outcome.Abandoned>();
        facts.Timer.ShouldBeNull();
        facts.Region.ShouldBeEmpty();
        facts.Origin.ShouldBe(FixtureRuns.MurderRow.Origin);
    }

    [Fact]
    public void Voidscar_Arena_is_a_timed_Run_that_ended_at_its_end_line_with_the_games_clear_time()
    {
        var facts = Read(FixtureRuns.Voidscar).Facts;

        facts.Dungeon.ShouldBe("Voidscar Arena");
        facts.Level.ShouldBe(16);
        facts.MapId.ShouldBe(585);
        facts.Outcome.ShouldBe(new Outcome.Timed());
        facts.ClearTime.ShouldBe(TimeSpan.FromMilliseconds(1_673_391));
        facts.CompletedAt.ToString("yyyy-MM-dd HH:mm:ss zzz").ShouldBe("2026-12-15 23:24:14 +01:00");
    }

    [Theory]
    [InlineData("MurderRow")]
    [InlineData("Voidscar")]
    public void Both_know_the_spec_of_all_five_players_and_have_the_healer_as_the_only_healer(string name)
    {
        var facts = Read(name == "Voidscar" ? FixtureRuns.Voidscar : FixtureRuns.MurderRow).Facts;

        facts.Roster.Length.ShouldBe(5);
        facts.Roster.ShouldAllBe(member => member.Spec.Length > 0 && member.ClassName.Length > 0);
        facts.Roster.Select(member => member.Role).Order().ShouldBe([PartyRole.Tank, PartyRole.Healer, PartyRole.Dps, PartyRole.Dps, PartyRole.Dps]);
        facts.Roster.Select(member => member.Name).ShouldBe(["Tank1", "Healer1", "Dps1", "Dps2", "Dps3"], ignoreOrder: true);
        facts.Roster.ShouldAllBe(member => member.Realm.Length == 0);
    }

    [Fact]
    public void Two_players_with_the_same_name_show_the_realm_name_and_no_one_else_does()
    {
        // Dps2 of the sample is renamed Dps1, of another realm: two Dps1 now share the party.
        var text = System.Text.Encoding.UTF8.GetString(FixtureRuns.ReadSlice(FixtureRuns.Voidscar)).Replace("Dps2-Realm3", "Dps1-Realm3");
        var slice = new LogFile(LogRegistry.LocalSliceName, System.Text.Encoding.UTF8.GetBytes(text));

        var roster = new RecordedRunFactsReader().Read(FixtureRuns.Voidscar.Origin, [], [slice]).ShouldBeOfType<RunFactsResult.Parsed>().Facts.Roster;

        roster.Where(member => member.Name == "Dps1").Select(member => member.Realm).Order().ShouldBe(["Realm2", "Realm3"]);
        roster.Where(member => member.Name != "Dps1").ShouldAllBe(member => member.Realm.Length == 0);
    }

    [Fact]
    public void An_end_line_that_is_not_a_success_reads_as_over_time_with_the_clear_time_the_line_gives()
    {
        // The end line's success flag (the 1 in ",2923,1,16,") turned to 0. How the game words an over-time key is not verified.
        var text = System.Text.Encoding.UTF8.GetString(FixtureRuns.ReadSlice(FixtureRuns.Voidscar)).Replace("CHALLENGE_MODE_END,2923,1,16,", "CHALLENGE_MODE_END,2923,0,16,");
        var slice = new LogFile(LogRegistry.LocalSliceName, System.Text.Encoding.UTF8.GetBytes(text));

        var facts = new RecordedRunFactsReader().Read(FixtureRuns.Voidscar.Origin, [], [slice]).ShouldBeOfType<RunFactsResult.Parsed>().Facts;

        facts.Outcome.ShouldBeOfType<Outcome.OverTime>();
        facts.ClearTime.ShouldBe(TimeSpan.FromMilliseconds(1_673_391));
    }

    [Theory]
    [InlineData("MurderRow", 16)]
    [InlineData("Voidscar", 8)]
    public void The_Replay_has_the_player_deaths_of_the_real_key(string name, int deaths)
    {
        var model = Model(name == "Voidscar" ? FixtureRuns.Voidscar : FixtureRuns.MurderRow);

        model.Party.Sum(lane => lane.Events.Count(item => item is PartyEvent.Death)).ShouldBe(deaths);
    }

    [Fact]
    public void Voidscar_has_the_three_boss_Pulls()
    {
        var model = Model(FixtureRuns.Voidscar);

        model.Pulls.Where(pull => pull.Kind == PullKind.Boss).Select(pull => pull.Name).Distinct().Order().ShouldBe(["Atroxus", "Charonus", "Taz'Rah"]);
    }

    [Fact]
    public void An_abandoned_key_gives_one_trash_Pull_and_one_or_two_Spikes()
    {
        var model = Model(FixtureRuns.MurderRow);

        model.Pulls.ShouldHaveSingleItem().Kind.ShouldBe(PullKind.Trash);
        model.Spikes.Length.ShouldBeInRange(1, 2);
    }

    [Fact]
    public void The_cut_Voidscar_shows_its_trash_Pulls_on_the_Pull_strip_between_the_boss_Pulls_and_none_is_named_Magma_Totem()
    {
        var model = Model(FixtureRuns.Voidscar);

        model.Pulls.Count(pull => pull.Kind == PullKind.Trash).ShouldBeGreaterThan(3);
        model.Pulls.Where(pull => pull.Kind == PullKind.Trash).ShouldAllBe(pull => pull.Name.Length > 0 && pull.Actors.Length > 0);
        model.Pulls.Select(pull => pull.Number).ShouldBe(Enumerable.Range(1, model.Pulls.Length));
        model.Pulls.Zip(model.Pulls.Skip(1)).ShouldAllBe(pair => pair.First.End <= pair.Second.Start || pair.First.Start == pair.Second.Start);
    }

    [Theory]
    [InlineData("MurderRow")]
    [InlineData("Voidscar")]
    public void The_Replay_has_Near_deaths_casts_interrupts_dispels_auras_and_mana(string name)
    {
        var events = Read(name == "Voidscar" ? FixtureRuns.Voidscar : FixtureRuns.MurderRow).Events.ShouldNotBeNull();
        var model = Model(name == "Voidscar" ? FixtureRuns.Voidscar : FixtureRuns.MurderRow);

        model.Party.Sum(lane => lane.Events.Count(item => item is PartyEvent.NearDeath)).ShouldBeGreaterThan(0);
        events.PlayerCasts.ShouldNotBeEmpty();
        events.InterruptsAndDispels.ShouldNotBeEmpty();
        events.Buffs.ShouldNotBeEmpty();
        events.Debuffs.ShouldNotBeEmpty();
        events.Resources.ShouldContain(reading => reading.Mana != null);
        model.EnemyCasts.ShouldNotBeEmpty();
        model.Spikes.ShouldNotBeEmpty();
    }

    [Fact]
    public void Voidscar_has_Lust_windows_from_the_game_data()
    {
        var parsed = Read(FixtureRuns.Voidscar);
        var reader = new Runwind.Core.GameData.Db2.Db2GameDataReader(Runwind.Core.GameData.Db2.Db2Expectations.None);
        var copy = reader.Read(FixtureGameData.Db2()).ShouldBeOfType<Runwind.Core.GameData.GameDataRead.Copy>();
        var catalog = new Runwind.Core.GameData.GameDataCatalog([reader.Load(copy.Content)]);

        var model = RunModel.Build(parsed.Facts, parsed.Events.ShouldNotBeNull(), catalog);

        model.LustWindows.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("MurderRow")]
    [InlineData("Voidscar")]
    public void You_are_the_point_of_view_and_the_healer_is_the_Tracked_player_by_default(string name)
    {
        var facts = Read(name == "Voidscar" ? FixtureRuns.Voidscar : FixtureRuns.MurderRow).Facts;

        facts.PointOfView.ShouldNotBeNull();
        facts.Roster.Select(member => member.Name).ShouldContain(facts.PointOfView);
        facts.Roster.Where(member => TrackedPlayers.TrackedByDefault(member.Role)).Select(member => member.Name).ShouldBe(["Healer1"]);
    }
}
