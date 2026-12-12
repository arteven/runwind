using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// One row of the Library table: a Run's summary as text, and the Log status line under it while
/// the Log is downloading or has failed to attach.
/// </summary>
public sealed partial class RunRowViewModel : ObservableObject
{
    private const string NoFootageText = "—";

    private readonly Action<RunRecord> _open;
    private readonly TimeProvider _timeProvider;

    /// <param name="open">What Open does: the Library shows the Run's Replay.</param>
    public RunRowViewModel(RunRecord run, TimeProvider timeProvider, Action<RunRecord> open)
    {
        _open = open;
        _timeProvider = timeProvider;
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
        Update(run);
    }

    /// <summary>Opens the Run's Replay. Only a Run whose Log is in can: Open shows on its row only then.</summary>
    [RelayCommand(CanExecute = nameof(HasLog))]
    private void Open() => _open(Run);

    /// <summary>The Run as the Library keeps it. Replaced, with the cells that depend on it, when a Log is attached.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Id))]
    public partial RunRecord Run { get; private set; }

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNoLog))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial bool HasLog { get; private set; }

    /// <summary>
    /// The text of the row's cells in one string, as they read on screen, for the filter to search.
    /// Computed, because a Log attaching changes the Log cell.
    /// </summary>
    public string SearchText => string.Join(' ', DungeonLevel, Region, Date, Result, HealerName, Party, Run.Footage.Length == 0 ? string.Empty : FootagePlatforms, ShowsNoLog ? "No Log" : string.Empty);

    /// <summary>True when every word of <paramref name="terms"/> is in the row's text, ignoring case.</summary>
    public bool Matches(IReadOnlyList<string> terms)
    {
        var text = SearchText;
        return terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>True when the Log column shows its amber "No Log". A Log that is downloading, or waiting for points to download, is not missing.</summary>
    public bool ShowsNoLog => !HasLog && !ShowsLogProgress && !ShowsLogWait;

    /// <summary>The Log status line's words, or null when there is no line. Only a download in progress or a failure has one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogStatus))]
    [NotifyPropertyChangedFor(nameof(ShowsLogProgress))]
    [NotifyPropertyChangedFor(nameof(ShowsLogWait))]
    [NotifyPropertyChangedFor(nameof(ShowsLogFailure))]
    [NotifyPropertyChangedFor(nameof(ShowsNoLog))]
    public partial string? LogStatusText { get; private set; }

    /// <summary>
    /// <see cref="StatusState.Busy"/> (the ring) while downloading, <see cref="StatusState.Warning"/> (the amber clock)
    /// while it waits for Warcraft Logs points, <see cref="StatusState.Error"/> when the Log failed to attach.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogProgress))]
    [NotifyPropertyChangedFor(nameof(ShowsLogWait))]
    [NotifyPropertyChangedFor(nameof(ShowsLogFailure))]
    [NotifyPropertyChangedFor(nameof(ShowsNoLog))]
    public partial StatusState LogStatusState { get; private set; }

    /// <summary>How much of the download is done, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double LogProgressFraction { get; private set; }

    public bool ShowsLogStatus => LogStatusText is not null;

    public bool ShowsLogProgress => ShowsLogStatus && LogStatusState == StatusState.Busy;

    /// <summary>True while the download waits for Warcraft Logs points: an amber line with the time it resumes. It goes by itself.</summary>
    public bool ShowsLogWait => ShowsLogStatus && LogStatusState == StatusState.Warning;

    /// <summary>True when the status line is a red failure, which stays on screen until the Library is left.</summary>
    public bool ShowsLogFailure => ShowsLogStatus && LogStatusState == StatusState.Error;

    /// <summary>Takes the Library's current record of this Run.</summary>
    public void Update(RunRecord run)
    {
        Run = run;
        HasLog = run.Summary.HasLog;
    }

    /// <summary>The Log is downloading: the ring, how far it is and a short line. While it waits for Warcraft Logs points: the amber clock and the time it resumes.</summary>
    public void ShowLogDownloading(LogProgress progress)
    {
        LogProgressFraction = progress.Total == 0 ? 0 : (double)progress.Done / progress.Total;
        if (progress.ResumesAt is { } resumesAt)
        {
            LogStatusState = StatusState.Warning;
            LogStatusText = ClockText.PointsUsedUp(resumesAt, _timeProvider);
            return;
        }

        LogStatusState = StatusState.Busy;
        LogStatusText = progress.Done == 0 ? "Downloading Log…" : $"Downloading {Math.Min(progress.Done + 1, progress.Total)} of {progress.Total}…";
    }

    /// <summary>The Log failed to attach: a red line with the reason. It stays until the Library is left.</summary>
    public void ShowLogFailure(string reason)
    {
        LogStatusState = StatusState.Error;
        LogProgressFraction = 0;
        LogStatusText = reason;
    }

    /// <summary>The Log is in: its line goes, with nothing in its place.</summary>
    public void ClearLogStatus() => LogStatusText = null;

    private static string PlatformName(FootagePlatform platform) => platform switch
    {
        FootagePlatform.Twitch => "Twitch",
        FootagePlatform.YouTube => "YouTube",
        _ => throw new InvalidOperationException($"Unhandled platform {platform}"),
    };

    private static string Duration(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
