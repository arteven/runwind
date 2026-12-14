using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;
using Shouldly;
using Casting = Runwind.Testing.WarcraftLogsReportJson.EnemyCasting;

namespace Runwind.ViewModels.Tests;

// The zoomed-out look: what a row draws when its marks would overlap. Run A's marks are SampleLogs'.
public partial class ReplayTests
{
    // How wide the plot is in a 1280 px window.
    private const double PlotWidth = 1112;

    private static TimelineViewport Plot(ReplayViewModel replay) => new(replay.ViewStart, replay.ViewSpan, PlotWidth);

    private static RowMarks MarksOn(ReplayViewModel replay, TimelineRow row, int lane = 0) => replay.MarksOn(replay.Layout.Of(row, lane), Plot(replay));

    private static long Milliseconds(PointMark mark) => mark.Time.Milliseconds;

    [Theory]
    [InlineData(ZoomedOutLook.Merge)]
    [InlineData(ZoomedOutLook.Bin)]
    [InlineData(ZoomedOutLook.Thin)]
    public async Task At_the_whole_Run_every_death_and_Near_death_is_drawn_on_its_own_under_each_look(ZoomedOutLook look)
    {
        var replay = await ReplayOfRunAAsync();
        replay.SetZoomedOutCommand.Execute(look);

        replay.WholeRunCommand.Execute(null);

        var drawn = Enumerable.Range(0, 5)
            .SelectMany(lane => MarksOn(replay, TimelineRow.Lane, lane).Items)
            .Select(item => item.ShouldBeOfType<RowItem.Single>().Mark)
            .ToList();
        drawn.Where(mark => mark.Kind == MarkKind.Death).Select(Milliseconds).Order().ShouldBe([481_000L, 961_000L]);
        drawn.Where(mark => mark.Kind == MarkKind.NearDeath).Select(Milliseconds).Order().ShouldBe([450_000L, 1_350_000L, 1_371_000L, 1_395_000L, 1_410_000L]);
    }

    // Casts by their seconds from dungeonstart, the abilities as SampleLogs numbers them: 40 is Nalorakk, 9001 Crushing
    // Smash, 9002 Primal Roar, 9003 Savage Rend. All three are Dangerous in Run A.
    private Task<ReplayViewModel> ReplayWithCastsAsync(params (double At, int Ability)[] casts) =>
        ReplayOfRunAWithAsync(report => report with { EnemyCasts = [.. casts.Select(cast => new Casting((long)(cast.At * 1000), 40, cast.Ability))] });

    private static string Drawn(RowItem item) => item switch
    {
        RowItem.Single single => $"{single.Mark.Name} at {single.Mark.Time.Milliseconds}",
        RowItem.Group group => $"bar of {group.Casts} from {group.Marks[0].Time.Milliseconds} to {group.Marks[^1].Time.Milliseconds}",
        RowItem.Column column => $"column of {column.Marks.Length} from {column.Marks[0].Time.Milliseconds}",
        _ => throw new InvalidOperationException(item.GetType().Name),
    };

    [Fact]
    public async Task Merge_is_the_look_until_another_is_chosen_and_it_makes_one_bar_of_marks_that_would_overlap()
    {
        // At 3 minutes over the plot an icon is 1.9 s wide.
        var replay = await ReplayWithCastsAsync((489, 9001), (490.5, 9002), (492, 9001), (500, 9003));

        replay.ZoomedOut.ShouldBe(ZoomedOutLook.Merge);
        MarksOn(replay, TimelineRow.Enemy).Items.ShouldBeEmpty("they are past the view");
        replay.SeekTo(Seconds(489));

        MarksOn(replay, TimelineRow.Enemy).Items.Select(Drawn).ShouldBe(["bar of 3 from 489000 to 492000", "Savage Rend at 500000"]);
    }

    [Fact]
    public async Task A_merged_bar_s_tooltip_counts_the_casts_gives_their_times_and_lists_the_abilities_most_cast_first()
    {
        var replay = await ReplayWithCastsAsync((489, 9002), (490.5, 9001), (492, 9001));

        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(491)).ShouldNotBeNull();

        tip.Title.ShouldBe("3 casts · 8:00–8:03");
        tip.Detail.ShouldBe("Crushing Smash ×2\nPrimal Roar ×1");
    }

    [Fact]
    public async Task A_merged_bar_takes_the_colour_most_of_its_marks_have_and_the_one_that_matters_more_on_a_tie()
    {
        var replay = await ReplayOfRunAAsync();
        await ShowAllCastsAsync(replay);
        replay.WholeRunCommand.Execute(null);

        var bars = MarksOn(replay, TimelineRow.Enemy).Items.OfType<RowItem.Group>().ToList();

        bars.ShouldNotBeEmpty();
        foreach (var bar in bars)
        {
            var counts = bar.Marks.GroupBy(mark => mark.Kind).ToDictionary(kind => kind.Key, kind => kind.Count());
            counts[bar.Kind].ShouldBe(counts.Values.Max());
            bar.Kind.ShouldBe(counts.Where(kind => kind.Value == counts.Values.Max()).Max(kind => kind.Key));
        }
    }

    [Fact]
    public async Task Merge_applies_zoomed_in_too_and_marks_that_no_longer_overlap_come_apart()
    {
        var replay = await ReplayWithCastsAsync((489, 9001), (490.5, 9002));
        replay.SeekTo(Seconds(489));

        for (var step = 0; step < 4; step++)
        {
            replay.ZoomInCommand.Execute(null);
        }

        // Zoomed to 36 s an icon is 0.4 s wide.
        MarksOn(replay, TimelineRow.Enemy).Items.Select(Drawn).ShouldBe(["Crushing Smash at 489000", "Primal Roar at 490500"]);
    }

    [Fact]
    public async Task Cast_bars_stay_bars_under_every_look_and_overlapping_ones_are_one()
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts =
            [
                new Casting(489_000, 40, 9001) { CastMs = 3000 },
                new Casting(490_000, 41, 9001) { CastMs = 4000 },
                new Casting(496_000, 40, 9002) { CastMs = 2000 },
            ],
        });
        replay.SeekTo(Seconds(489));

        foreach (var look in Enum.GetValues<ZoomedOutLook>())
        {
            replay.SetZoomedOutCommand.Execute(look);

            MarksOn(replay, TimelineRow.Enemy).Bars.Select(bar => (bar.Start.Milliseconds, bar.End.Milliseconds, bar.Name))
                .ShouldBe([(489_000L, 494_000L, "Crushing Smash"), (496_000L, 498_000L, "Primal Roar")], $"{look}");
        }
    }

    // The second cast's mark is merged, counted in a column or hidden, but its bar is drawn whatever became of it.
    [Theory]
    [InlineData(ZoomedOutLook.Merge)]
    [InlineData(ZoomedOutLook.Bin)]
    [InlineData(ZoomedOutLook.Thin)]
    public async Task A_cast_bar_says_its_cast_under_every_look_though_the_cast_s_mark_is_not_drawn_on_its_own(ZoomedOutLook look)
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts = [new Casting(489_000, 40, 9001), new Casting(489_500, 40, 9002) { CastMs = 5000 }],
        });
        replay.SetZoomedOutCommand.Execute(look);
        replay.SeekTo(Seconds(489));

        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(493)).ShouldNotBeNull();

        tip.Title.ShouldBe("Primal Roar");
    }

    [Theory]
    [InlineData(ZoomedOutLook.Merge)]
    [InlineData(ZoomedOutLook.Bin)]
    [InlineData(ZoomedOutLook.Thin)]
    public async Task Where_the_cast_bars_of_several_casts_overlap_the_tooltip_sums_them_up(ZoomedOutLook look)
    {
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            EnemyCasts =
            [
                new Casting(489_000, 40, 9001) { CastMs = 5000 },
                new Casting(490_500, 40, 9002) { CastMs = 5000 },
            ],
        });
        replay.SetZoomedOutCommand.Execute(look);
        replay.SeekTo(Seconds(489));

        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(493)).ShouldNotBeNull();

        tip.Title.ShouldBe("2 casts · 8:00–8:01");
        tip.Detail.ShouldBe("Crushing Smash ×1\nPrimal Roar ×1");
    }

    [Fact]
    public async Task Debuffs_that_overlap_are_one_bar_named_only_when_they_share_a_name()
    {
        // Player 2 is the healer. Savage Rend (9003) and Crushing Smash (9001) are Dangerous, so their debuffs show.
        var replay = await ReplayOfRunAWithAsync(report => report with
        {
            Debuffs =
            [
                new(50_000, 2, 40, 9003, 5000),
                new(53_000, 2, 41, 9003, 5000),
                new(70_000, 2, 40, 9003, 5000),
                new(72_000, 2, 40, 9001, 5000),
                new(90_000, 2, 40, 9001, 5000),
            ],
        });

        var bars = MarksOn(replay, TimelineRow.Debuffs, HealerLane).Bars;

        bars.Select(bar => (bar.Start.Milliseconds, bar.End.Milliseconds, bar.Name))
            .ShouldBe([(50_000L, 58_000L, "Savage Rend"), (70_000L, 77_000L, ""), (90_000L, 95_000L, "Crushing Smash")]);
    }

    // Bin

    private async Task<ReplayViewModel> ZoomedOutAsync(ZoomedOutLook look, params (double At, int Ability)[] casts)
    {
        var replay = await ReplayWithCastsAsync(casts);
        replay.SetZoomedOutCommand.Execute(look);
        replay.SeekTo(Seconds(casts[0].At));
        return replay;
    }

    [Fact]
    public async Task Bin_counts_marks_that_would_overlap_in_4_px_columns_and_leaves_a_mark_on_its_own_alone()
    {
        // At 3 minutes over the plot a column is 647 ms, the columns counted from dungeonstart, and drawn 3 px wide.
        var replay = await ZoomedOutAsync(ZoomedOutLook.Bin, (489, 9001), (489.1, 9002), (490, 9001), (500, 9003));

        var items = MarksOn(replay, TimelineRow.Enemy).Items;

        items.Select(Drawn).ShouldBe(["column of 2 from 489000", "column of 1 from 490000", "Savage Rend at 500000"], ignoreOrder: true);
        var column = items.OfType<RowItem.Column>().First();
        (column.End - column.Start).TotalMilliseconds.ShouldBe(3 * 180_000 / PlotWidth, 1);
        (489_000 - column.Start.Milliseconds).ShouldBeInRange(0, 647);
    }

    [Fact]
    public async Task A_column_is_taller_on_a_log_scale_the_more_it_holds()
    {
        var replay = await ZoomedOutAsync(
            ZoomedOutLook.Bin,
            [
                .. new[] { 489, 489.01, 492, 492.01, 492.02, 492.03, 495 }.Select(at => (at, 9001)),
                .. Enumerable.Range(0, 30).Select(index => (498 + (index * 0.001), 9001)),
            ]);

        var fills = MarksOn(replay, TimelineRow.Enemy).Items.OfType<RowItem.Column>().OrderBy(column => column.Start).Select(column => column.Fill).ToList();

        // A quarter of the row and then log(1 + n) over log(13) of the rest: 2 marks, 4, and 30, which is full.
        fills.Count.ShouldBe(3);
        fills[0].ShouldBe(0.57, 0.01);
        fills[1].ShouldBe(0.72, 0.01);
        fills[2].ShouldBe(1);
    }

    [Fact]
    public async Task A_column_takes_the_colour_that_matters_most_in_it_and_its_tooltip_reads_like_a_bar_s()
    {
        var replay = await ReplayOfRunAAsync();
        await ShowAllCastsAsync(replay);
        replay.SetZoomedOutCommand.Execute(ZoomedOutLook.Bin);
        replay.WholeRunCommand.Execute(null);

        var columns = MarksOn(replay, TimelineRow.Enemy).Items.OfType<RowItem.Column>().ToList();

        // A Dangerous cast colours its column however many others are in it.
        columns.ShouldContain(column => column.Marks.Count(mark => mark.Kind == MarkKind.DangerousEnemyCast) * 2 < column.Marks.Length
            && column.Kind == MarkKind.DangerousEnemyCast);
        columns.ShouldAllBe(column => column.Kind == column.Marks.Max(mark => mark.Kind));
        var full = MarksOn(replay, TimelineRow.Enemy).Items.OfType<RowItem.Column>().First(column => column.Marks.Length > 1);
        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), full.Start).ShouldNotBeNull();
        tip.Title.ShouldStartWith($"{full.Marks.Length} casts · ");
        tip.Detail.ShouldContain(" ×");
    }

    [Fact]
    public async Task A_tooltip_names_no_more_than_five_abilities()
    {
        // Six abilities, all shown with Show all casts, within one icon's width of each other.
        var replay = await ReplayWithCastsAsync([.. new[] { 9001, 9002, 9003, 9101, 9102, 9103 }.Select((ability, index) => (489 + (index * 0.1), ability))]);
        await ShowAllCastsAsync(replay);
        replay.SeekTo(Seconds(489));

        var tip = replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(489.3)).ShouldNotBeNull();

        tip.Title.ShouldBe("6 casts · 8:00–8:00");
        tip.Detail.Split('\n').Length.ShouldBe(5);
    }

    // Thin

    [Fact]
    public async Task Thin_places_the_marks_that_matter_most_first_then_by_time_and_counts_the_rest()
    {
        // 9101 (Shoot) is not Dangerous; 9001 and 9002 are. The Dangerous cast at 489.5 wins its place over the
        // earlier Shoot, and of the two Dangerous ones at 489.5 and 490 the earlier.
        var replay = await ReplayWithCastsAsync((489, 9101), (489.5, 9001), (490, 9002), (495, 9101));
        await ShowAllCastsAsync(replay);
        replay.SetZoomedOutCommand.Execute(ZoomedOutLook.Thin);
        replay.SeekTo(Seconds(489));

        var marks = MarksOn(replay, TimelineRow.Enemy);

        marks.Items.Select(Drawn).ShouldBe(["Crushing Smash at 489500", "Shoot at 495000"]);
        marks.Hidden.ShouldBe(2);
    }

    [Fact]
    public async Task Thin_counts_only_the_hidden_marks_in_view()
    {
        var replay = await ReplayWithCastsAsync((489, 9001), (489.5, 9001), (900, 9001), (900.5, 9001), (901, 9001));
        replay.SetZoomedOutCommand.Execute(ZoomedOutLook.Thin);

        MarksOn(replay, TimelineRow.Enemy).Hidden.ShouldBe(0);
        replay.SeekTo(Seconds(489));
        MarksOn(replay, TimelineRow.Enemy).Hidden.ShouldBe(1);
        replay.WholeRunCommand.Execute(null);
        MarksOn(replay, TimelineRow.Enemy).Hidden.ShouldBe(3);
    }

    [Fact]
    public async Task Panning_moves_the_marks_without_changing_which_are_drawn()
    {
        var replay = await ReplayOfRunAAsync();
        replay.WholeRunCommand.Execute(null);

        foreach (var look in Enum.GetValues<ZoomedOutLook>())
        {
            replay.SetZoomedOutCommand.Execute(look);
            for (var step = 0; step < 4; step++)
            {
                replay.ZoomInCommand.Execute(null);
            }

            var before = MarksOn(replay, TimelineRow.Casts, HealerLane).Items.Select(Drawn).ToList();
            replay.Pan(TimeSpan.FromSeconds(1));
            var after = MarksOn(replay, TimelineRow.Casts, HealerLane).Items.Select(Drawn).ToList();

            before.Intersect(after).Count().ShouldBeGreaterThanOrEqualTo(before.Count - 2, $"{look}");
            replay.WholeRunCommand.Execute(null);
        }
    }

    // Icons and ticks

    private static double PixelsWide(ReplayViewModel replay, RowItem item) => Plot(replay).XOf(item.End) - Plot(replay).XOf(item.Start);

    [Fact]
    public async Task Marks_are_icons_up_to_a_3_minute_window_and_2_px_ticks_beyond_it()
    {
        var replay = await ReplayWithCastsAsync((20, 9001));

        var at3 = MarksOn(replay, TimelineRow.Enemy);
        at3.AsIcons.ShouldBeTrue();
        PixelsWide(replay, at3.Items.ShouldHaveSingleItem()).ShouldBe(12, 0.1);

        replay.ZoomOutCommand.Execute(null);
        var beyond = MarksOn(replay, TimelineRow.Enemy);
        beyond.AsIcons.ShouldBeFalse();
        PixelsWide(replay, beyond.Items.ShouldHaveSingleItem()).ShouldBe(2, 0.1);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(300)]
    public async Task The_switch_from_icons_to_ticks_follows_Icons_up_to(int seconds)
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomSpanMs: seconds * 1000L);
        var replay = await ReplayOfRunAAsync();
        _shell.Settings.IconsUpTo = _shell.Settings.IconsUpToChoices.Single(choice => choice.Threshold.Window.TotalSeconds == seconds);
        await _shell.Settings.SaveTask;

        MarksOn(replay, TimelineRow.Enemy).AsIcons.ShouldBeTrue();

        replay.ZoomOutCommand.Execute(null);
        MarksOn(replay, TimelineRow.Enemy).AsIcons.ShouldBeFalse();
    }

    [Fact]
    public async Task A_plot_wider_than_the_boards_keeps_icons_for_a_proportionally_longer_window()
    {
        var replay = await ReplayWithCastsAsync((20, 9001));
        bool IconsOn(double width) => replay.MarksOn(replay.Layout.Of(TimelineRow.Enemy), new TimelineViewport(replay.ViewStart, replay.ViewSpan, width)).AsIcons;

        replay.ZoomOutCommand.Execute(null); // 4:30

        IconsOn(PlotWidth).ShouldBeFalse();
        IconsOn(2 * PlotWidth).ShouldBeTrue("twice as wide, icons hold up to 6:00");

        replay.ZoomOutCommand.Execute(null); // 6:45

        IconsOn(2 * PlotWidth).ShouldBeFalse();
    }

    [Fact]
    public async Task A_narrower_plot_keeps_icons_for_the_whole_of_Icons_up_to()
    {
        var replay = await ReplayWithCastsAsync((20, 9001));

        replay.MarksOn(replay.Layout.Of(TimelineRow.Enemy), new TimelineViewport(replay.ViewStart, replay.ViewSpan, PlotWidth / 2)).AsIcons.ShouldBeTrue();
    }

    [Fact]
    public async Task Past_the_threshold_a_mark_on_its_own_in_Bin_is_a_column_too()
    {
        var replay = await ZoomedOutAsync(ZoomedOutLook.Bin, (20, 9001));
        replay.ZoomOutCommand.Execute(null);

        MarksOn(replay, TimelineRow.Enemy).Items.ShouldHaveSingleItem().ShouldBeOfType<RowItem.Column>();
        replay.HitTest(TimelineRow.Enemy, Plot(replay), Seconds(20.5)).ShouldNotBeNull().Title.ShouldBe("Crushing Smash");
    }

    // The controls

    [Fact]
    public async Task M_takes_the_next_look_and_says_which_in_the_fading_note()
    {
        var replay = await ReplayOfRunAAsync();
        var notes = new List<string>();

        for (var press = 0; press < 3; press++)
        {
            replay.NextZoomedOutLookCommand.Execute(null);
            replay.Note.IsShown.ShouldBeTrue();
            notes.Add(replay.Note.Text);
        }

        notes.ShouldBe(["Zoomed out: Bin", "Zoomed out: Thin", "Zoomed out: Merge"]);
        _harness.Time.Advance(FadingNote.Duration);
        replay.Note.IsShown.ShouldBeFalse();
    }

    [Fact]
    public async Task The_look_and_the_threshold_are_one_setting_each_for_the_menu_and_Settings_and_are_remembered()
    {
        var replay = await ReplayOfRunAAsync();
        _shell.Settings.ZoomedOut!.Look.ShouldBe(ZoomedOutLook.Merge);
        _shell.Settings.ZoomedOutChoices.Select(choice => choice.ToString()).ShouldBe(["Merge", "Bin", "Thin"]);
        _shell.Settings.IconsUpTo!.ToString().ShouldBe("3 min");
        _shell.Settings.IconsUpToChoices.Select(choice => choice.ToString()).ShouldBe(["30 s", "1 min", "90 s", "3 min", "5 min"]);
        replay.ZoomedOutChoices.Single(choice => choice.IsSelected).Label.ShouldBe("Merge");

        replay.SetZoomedOutCommand.Execute(ZoomedOutLook.Thin);
        await replay.SaveTask;

        _shell.Settings.ZoomedOut!.Look.ShouldBe(ZoomedOutLook.Thin);
        _harness.ViewSettingsStore.Saved.ZoomedOut.ShouldBe("thin");

        _shell.Settings.ZoomedOut = _shell.Settings.ZoomedOutChoices[1];
        await _shell.Settings.SaveTask;
        _shell.Settings.IconsUpTo = _shell.Settings.IconsUpToChoices[0];
        await _shell.Settings.SaveTask;

        replay.ZoomedOutChoices.Single(choice => choice.IsSelected).Label.ShouldBe("Bin");
        _harness.ViewSettingsStore.Saved.ZoomedOut.ShouldBe("bin");
        _harness.ViewSettingsStore.Saved.IconsUpToSeconds.ShouldBe(30);

        replay.BackCommand.Execute(null);
        var (shell, _) = await RestartAsync();
        shell.Settings.ZoomedOut!.Look.ShouldBe(ZoomedOutLook.Bin);
        shell.Settings.IconsUpTo!.ToString().ShouldBe("30 s");
    }

    [Fact]
    public async Task A_saved_look_or_threshold_that_is_none_of_the_choices_is_the_default()
    {
        _harness.ViewSettingsStore.Saved = new ViewSettings(ZoomedOut: "squash", IconsUpToSeconds: 45);

        await ReplayOfRunAAsync();

        _shell.Settings.ZoomedOut!.Look.ShouldBe(ZoomedOutLook.Merge);
        _shell.Settings.IconsUpTo!.ToString().ShouldBe("3 min");
    }

    [Fact]
    public async Task A_choice_that_cannot_be_saved_still_applies_and_both_screens_say_so()
    {
        var replay = await ReplayOfRunAAsync();
        _harness.ViewSettingsStore.SaveFailure = new IOException("disk full");

        replay.SetZoomedOutCommand.Execute(ZoomedOutLook.Bin);
        await replay.SaveTask;

        replay.ZoomedOut.ShouldBe(ZoomedOutLook.Bin);
        replay.ShowsViewSettingUnsaved.ShouldBeTrue();

        _shell.Settings.ZoomedOut = _shell.Settings.ZoomedOutChoices[2];
        await _shell.Settings.SaveTask;
        _shell.Settings.IconsUpTo = _shell.Settings.IconsUpToChoices[1];
        await _shell.Settings.SaveTask;

        _shell.Settings.ShowsZoomedOutSaveError.ShouldBeTrue();
        _shell.Settings.ShowsIconsUpToSaveError.ShouldBeTrue();
        replay.ZoomedOut.ShouldBe(ZoomedOutLook.Thin);
    }

    [Fact]
    public async Task A_bar_that_ends_just_before_the_view_is_not_drawn()
    {
        // The view starts at 489 s, and a 12 px reach is 2 s: this one ends 1 s before it.
        var before = await ReplayOfRunAWithAsync(report => report with { Debuffs = [new(480_000, 2, 40, 9003, 8000)] });
        before.Pan(Seconds(489) - before.ViewStart);

        MarksOn(before, TimelineRow.Debuffs, HealerLane).Bars.ShouldBeEmpty();
    }
}
