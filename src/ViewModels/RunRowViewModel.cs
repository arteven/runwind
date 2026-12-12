using System.Globalization;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.ViewModels;

/// <summary>One row of the Library table: a Run's summary as text.</summary>
public sealed class RunRowViewModel
{
    private const string NoFootageText = "—";

    public RunRowViewModel(RunRecord run, TimeProvider timeProvider)
    {
        Run = run;
        var summary = run.Summary;

        DungeonLevel = $"{summary.Dungeon} +{summary.Level}";
        Region = summary.Region;
        Date = TimeZoneInfo.ConvertTime(summary.CompletedAt, timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture);
        Clear = Duration(summary.ClearTime);
        Timer = Duration(summary.Timer);
        Result = summary.Result switch
        {
            RunResult.Timed timed => $"+{timed.Upgrades}",
            RunResult.Depleted => "Depleted",
            _ => throw new InvalidOperationException($"Unhandled result {summary.Result.GetType().Name}"),
        };

        IsDepleted = summary.Result is RunResult.Depleted;

        var healer = summary.Roster.FirstOrDefault(member => member.Role == PartyRole.Healer);
        HealerName = healer?.Name ?? string.Empty;
        HealerClassSlug = healer?.ClassSlug ?? string.Empty;
        HealerTooltip = healer is null ? string.Empty : $"{healer.Spec} {healer.ClassName}".Trim();
        Party = string.Join("  ", summary.Roster.Where(member => member != healer).Select(member => member.Name));

        FootagePlatforms = run.Footage.Length == 0
            ? NoFootageText
            : string.Join(", ", run.Footage.Select(offer => PlatformName(offer.Platform)).Distinct());
        FootageTooltip = string.Join(Environment.NewLine, run.Footage.Select(offer => $"{offer.Pov} · {PlatformName(offer.Platform)}"));
        HasLog = summary.HasLog;

        // What the filter looks at: the words of the cells above, as they read on screen.
        SearchText = string.Join(' ', DungeonLevel, Region, Date, Result, HealerName, Party, run.Footage.Length == 0 ? string.Empty : FootagePlatforms, HasLog ? string.Empty : "No Log");
    }

    public RunRecord Run { get; }

    public RunId Id => Run.Id;

    /// <summary>"Den of Nalorakk +24".</summary>
    public string DungeonLevel { get; }

    public string Region { get; }

    /// <summary>Month and day, in the user's time zone: "Dec 5".</summary>
    public string Date { get; }

    /// <summary>"28:27".</summary>
    public string Clear { get; }

    /// <summary>"33:00".</summary>
    public string Timer { get; }

    /// <summary>"+1" to "+3" when timed, "Depleted" when not.</summary>
    public string Result { get; }

    /// <summary>True when the Run ran over the timer: its result shows muted.</summary>
    public bool IsDepleted { get; }

    public string HealerName { get; }

    /// <summary>The healer's class, as a lower-case hyphenated slug ("death-knight"), for its colour bar. Empty with no healer.</summary>
    public string HealerClassSlug { get; }

    public string HealerTooltip { get; }

    /// <summary>The other players, two spaces apart.</summary>
    public string Party { get; }

    /// <summary>"Twitch, YouTube", or "—" for none.</summary>
    public string FootagePlatforms { get; }

    /// <summary>One line per Footage: "Healer1 · Twitch".</summary>
    public string FootageTooltip { get; }

    public bool HasLog { get; }

    /// <summary>The text of the row's cells in one string, for the filter to search.</summary>
    public string SearchText { get; }

    /// <summary>True when every whitespace-separated word of <paramref name="terms"/> is in the row's text, ignoring case.</summary>
    public bool Matches(IReadOnlyList<string> terms) =>
        terms.All(term => SearchText.Contains(term, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the Log column shows its amber "No Log".</summary>
    public bool ShowsNoLog => !HasLog;

    private static string PlatformName(FootagePlatform platform) => platform switch
    {
        FootagePlatform.Twitch => "Twitch",
        FootagePlatform.YouTube => "YouTube",
        _ => throw new InvalidOperationException($"Unhandled platform {platform}"),
    };

    private static string Duration(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
