using Runwind.Core.CombatLog;
using Runwind.Core.Recording;
using Shouldly;

namespace Runwind.Core.Tests;

// The Combat logging row's judgement, a pure function of what the addon folder holds, the addon Runwind ships and the newest log.
public class CombatLoggingCheckTests
{
    private static readonly AddonToc Shipped = new(new Version(1, 0, 0), 120107);
    private static readonly AddonState Installed = new(AddonInstall.Current, []);
    private static readonly CombatLogFacts Fine = new("12.1.7", true);

    private static CombatLoggingReport Evaluate(AddonState? addon, CombatLogFacts? log = null, bool restart = false, string? failure = null) =>
        CombatLoggingCheck.Evaluate(addon, Shipped, log, restart, failure).ShouldNotBeNull();

    [Fact]
    public void While_the_game_folder_is_not_known_there_is_nothing_to_say() =>
        CombatLoggingCheck.Evaluate(null, Shipped, Fine, false, null).ShouldBeNull();

    [Fact]
    public void An_installed_addon_and_a_good_log_is_fine_and_names_the_addons_version()
    {
        var report = Evaluate(Installed, Fine);

        report.ShouldBe(new CombatLoggingReport(CheckSeverity.Ok, "Runwind addon 1.0.0", null, CanInstall: false));
    }

    [Fact]
    public void With_no_log_seen_yet_an_installed_addon_is_fine() => Evaluate(Installed).Severity.ShouldBe(CheckSeverity.Ok);

    [Fact]
    public void An_addon_that_is_not_installed_warns_and_offers_Install()
    {
        var report = Evaluate(new AddonState(AddonInstall.NotInstalled, []));

        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("Runwind's addon isn't installed");
        report.CanInstall.ShouldBeTrue();
    }

    [Fact]
    public void A_conflict_without_ours_names_the_addon_to_remove_hides_Install_and_says_keys_still_record()
    {
        var report = Evaluate(new AddonState(AddonInstall.NotInstalled, ["SimpleCombatLogger"]));

        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("SimpleCombatLogger is installed");
        report.CanInstall.ShouldBeFalse();
        report.Detail.ShouldNotBeNull().ShouldContain("Remove SimpleCombatLogger from Interface/AddOns");
        report.Detail.ShouldContain("disabling isn't enough");
        report.Detail.ShouldContain("Keys still record from its log");
    }

    [Fact]
    public void Several_conflicts_are_named_together() =>
        Evaluate(new AddonState(AddonInstall.NotInstalled, ["AutoCombatLogger", "AutoInstanceLog"])).Summary.ShouldBe("AutoCombatLogger and AutoInstanceLog are installed");

    [Fact]
    public void A_conflict_after_ours_is_a_warning_and_Install_stays_hidden()
    {
        var report = Evaluate(new AddonState(AddonInstall.Current, ["AutoCombatLogger"]), Fine);

        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("AutoCombatLogger is installed too");
        report.CanInstall.ShouldBeFalse();
    }

    [Theory]
    [InlineData("12.1.8")]
    [InlineData("12.2.0")]
    [InlineData("13.0.0")]
    public void A_log_from_a_game_build_newer_than_the_addons_interface_says_the_addon_is_out_of_date(string build)
    {
        var report = Evaluate(Installed, new CombatLogFacts(build, true));

        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe($"Runwind's addon is out of date for {build}, update Runwind");
    }

    [Fact]
    public void Another_addon_in_the_way_of_ours_is_not_told_to_update_Runwind_for_a_newer_game()
    {
        var report = Evaluate(new AddonState(AddonInstall.NotInstalled, ["SimpleCombatLogger"]), new CombatLogFacts("12.2.0", true));

        report.Summary.ShouldBe("SimpleCombatLogger is installed");
        (report.Detail ?? string.Empty).ShouldNotContain("out of date");
    }

    [Theory]
    [InlineData("12.1.7")]
    [InlineData("12.1.5")]
    [InlineData("11.2.7")]
    [InlineData("")]
    [InlineData("not a build")]
    public void A_log_of_the_same_older_or_unreadable_build_does_not_say_out_of_date(string build) =>
        Evaluate(Installed, new CombatLogFacts(build, true)).Severity.ShouldBe(CheckSeverity.Ok);

    [Fact]
    public void A_log_without_advanced_lines_warns_naming_the_game_option_and_says_the_key_still_records()
    {
        var report = Evaluate(Installed, new CombatLogFacts("12.1.7", false));

        report.Severity.ShouldBe(CheckSeverity.Warning);
        report.Summary.ShouldBe("The combat log has no advanced lines");
        report.Detail.ShouldNotBeNull().ShouldContain("System → Network → Advanced Combat Logging");
        report.Detail.ShouldContain("health, Spikes or Near-deaths");
        report.Detail.ShouldContain("The key still records.");
    }

    [Fact]
    public void Problems_are_listed_worst_first_with_the_first_as_the_summary()
    {
        var report = Evaluate(new AddonState(AddonInstall.NotInstalled, []), new CombatLogFacts("12.2.0", false));

        report.Summary.ShouldBe("Runwind's addon isn't installed");
        report.Detail.ShouldNotBeNull().ShouldContain("Runwind's addon is out of date for 12.2.0, update Runwind");
        report.Detail.ShouldContain("The combat log has no advanced lines");
    }

    [Fact]
    public void An_update_while_the_game_runs_says_to_restart_WoW()
    {
        Evaluate(Installed, Fine, restart: true).Detail.ShouldBe("Restart WoW to load the addon.");
        Evaluate(Installed, Fine, restart: true).Severity.ShouldBe(CheckSeverity.Ok);
    }

    [Fact]
    public void A_failed_install_is_the_summary_with_its_reason()
    {
        var report = Evaluate(new AddonState(AddonInstall.NotInstalled, []), failure: "No permission.");

        report.Summary.ShouldBe("The addon couldn't be installed");
        report.Detail.ShouldNotBeNull().ShouldStartWith("No permission.");
        report.CanInstall.ShouldBeTrue();
    }

    [Theory]
    [InlineData("12.1.7", 120107)]
    [InlineData("12.0.0", 120000)]
    [InlineData("11.2.7", 110207)]
    [InlineData("12.1.7.71423", 120107)]
    public void A_build_is_its_interface_number(string build, int expected) => GameBuild.InterfaceOf(build).ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("12.1")]
    [InlineData("twelve.one.seven")]
    public void A_build_that_does_not_read_has_no_interface_number(string build) => GameBuild.InterfaceOf(build).ShouldBeNull();

    [Fact]
    public void A_TOC_gives_its_version_and_the_highest_interface_it_names()
    {
        var toc = AddonToc.TryRead("## Interface: 110207, 120000, 120107\r\n## Title: X\r\n## Version: 1.6.16\r\n");

        toc.ShouldBe(new AddonToc(new Version(1, 6, 16), 120107));
    }

    [Theory]
    [InlineData("## Title: X\n")]
    [InlineData("## Interface: 120107\n## Version: later\n")]
    [InlineData("## Version: 1.0.0\n")]
    public void A_TOC_without_a_readable_version_or_interface_is_none(string text) => AddonToc.TryRead(text).ShouldBeNull();

    [Fact]
    public void The_conflict_list_is_the_three_addons_named_in_the_spec() =>
        RunwindAddonFacts.ConflictingFolders.ShouldBe(["SimpleCombatLogger", "AutoCombatLogger", "AutoInstanceLog"]);

    [Fact]
    public void A_header_line_gives_the_version_the_advanced_flag_and_the_build()
    {
        LocalLogHeader.TryRead("12/15/2026 22:00:00.0001  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,0,BUILD_VERSION,12.1.7,PROJECT_ID,1")
            .ShouldBe(new LocalLogHeader(22, false, "12.1.7"));
        LocalLogHeader.TryRead("12/15/2026 22:00:01.0001  ZONE_CHANGE,0,\"Silvermoon City\",0").ShouldBeNull();
        LocalLogHeader.TryRead(string.Empty).ShouldBeNull();
    }
}
