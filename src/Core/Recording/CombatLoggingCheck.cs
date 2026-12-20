using System.Collections.Immutable;

namespace Runwind.Core.Recording;

/// <summary>What the Recorder learned from the newest combat log's header and lines.</summary>
/// <param name="Build">The game build the header names, such as <c>12.1.7</c>.</param>
/// <param name="Advanced">
/// Whether the log has advanced lines: the header says so, or a damage line carries the advanced block (a header has been seen to
/// say <c>0</c> over advanced lines).
/// </param>
public sealed record CombatLogFacts(string Build, bool Advanced);

/// <summary>How serious a check's result is.</summary>
public enum CheckSeverity
{
    Ok,

    /// <summary>Degraded: still works, or is yours to fix.</summary>
    Warning,
}

/// <summary>The Combat logging row: what it says, in how many words, and whether "Install addon" is offered.</summary>
public sealed record CombatLoggingReport(CheckSeverity Severity, string Summary, string? Detail, bool CanInstall);

/// <summary>Judges the Combat logging row from the addon folder, the copy Runwind ships and the newest log. Pure.</summary>
public static class CombatLoggingCheck
{
    /// <summary>
    /// The row's report. Problems are listed worst first: the first is the summary and the rest follow in the detail.
    /// <paramref name="addon"/> is null while the game's folder isn't known, and then there is nothing to say.
    /// </summary>
    /// <param name="restartNeeded">Whether the addon was installed or updated while the game was running.</param>
    /// <param name="failure">Why the last install didn't work, or null.</param>
    public static CombatLoggingReport? Evaluate(AddonState? addon, AddonToc shipped, CombatLogFacts? log, bool restartNeeded, string? failure)
    {
        if (addon is null)
        {
            return null;
        }

        var problems = new List<(string Summary, string? Fix)>();
        var others = Names(addon.Conflicts);
        var are = addon.Conflicts.Length == 1 ? "is" : "are";
        var removeIt = $"Remove {others} from Interface/AddOns (disabling isn't enough).";

        if (failure is not null)
        {
            problems.Add(("The addon couldn't be installed", failure));
        }

        switch (addon.Install, addon.HasConflict)
        {
            case (AddonInstall.NotInstalled, true):
                problems.Add(($"{others} {are} installed", $"Runwind's addon isn't installed next to another combat logging addon. {removeIt} Keys still record from its log."));
                break;
            case (AddonInstall.NotInstalled, false):
                problems.Add(("Runwind's addon isn't installed", "It turns combat logging on for every key. Without it, type /combatlog in game."));
                break;
            case (_, true):
                problems.Add(($"{others} {are} installed too", $"Combat logging addons fight over turning logging off. {removeIt}"));
                break;
        }

        // Another addon in the way means ours isn't the one writing the log, and updating Runwind can't help.
        if (log is not null && !(addon.Install == AddonInstall.NotInstalled && addon.HasConflict) && GameBuild.InterfaceOf(log.Build) is { } built && built > shipped.Interface)
        {
            problems.Add(($"Runwind's addon is out of date for {log.Build}, update Runwind", null));
        }

        if (log is { Advanced: false })
        {
            problems.Add(("The combat log has no advanced lines", "Runs from it have no health, Spikes or Near-deaths. Tick System → Network → Advanced Combat Logging. The key still records."));
        }

        var canInstall = addon.Install == AddonInstall.NotInstalled && !addon.HasConflict;
        if (problems.Count == 0)
        {
            return new CombatLoggingReport(
                CheckSeverity.Ok,
                $"Runwind addon {shipped.Version}",
                restartNeeded ? "Restart WoW to load the addon." : null,
                canInstall);
        }

        var detail = problems.SelectMany((problem, index) => index == 0 ? [problem.Fix] : new[] { problem.Summary, problem.Fix }).Where(line => line is not null);
        if (restartNeeded)
        {
            detail = detail.Append("Restart WoW to load the addon.");
        }

        return new CombatLoggingReport(CheckSeverity.Warning, problems[0].Summary, string.Join('\n', detail) is { Length: > 0 } text ? text : null, canInstall);
    }

    private static string Names(ImmutableArray<string> folders) => folders.IsDefaultOrEmpty ? string.Empty : string.Join(" and ", folders);
}
