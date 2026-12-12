using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.ViewModels;

/// <summary>
/// One row of the Library table: a Run's summary as text, and the Log status line under it while
/// the Log is downloading or has failed to attach (<see cref="LogStatus"/>).
/// </summary>
public sealed partial class RunRowViewModel : ObservableObject
{
    private const string NoFootageText = "—";

    private readonly Action<RunRecord> _open;

    /// <param name="open">What Open does: the Library shows the Run's Replay.</param>
    public RunRowViewModel(RunRecord run, LogStatus logStatus, TimeProvider timeProvider, Action<RunRecord> open)
    {
        _open = open;
        LogStatus = logStatus;
        logStatus.PropertyChanged += OnLogStatusChanged;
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

    /// <summary>Opens the Run's Replay. Without a Log that is where one is attached.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenReplay))]
    private void Open() => _open(Run);

    /// <summary>True unless the Run's Log is on its way: then Open waits for it, and shows on the row once it is in or has failed.</summary>
    public bool CanOpenReplay => HasLog || !LogStatus.IsUnderWay;

    /// <summary>The Log status line under the row.</summary>
    public LogStatus LogStatus { get; }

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
    [NotifyPropertyChangedFor(nameof(CanOpenReplay))]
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
    public bool ShowsNoLog => !HasLog && !LogStatus.IsUnderWay;

    /// <summary>Takes the Library's current record of this Run.</summary>
    public void Update(RunRecord run)
    {
        Run = run;
        HasLog = run.Summary.HasLog;
    }

    private void OnLogStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogStatus.IsUnderWay))
        {
            OnPropertyChanged(nameof(ShowsNoLog));
            OnPropertyChanged(nameof(CanOpenReplay));
            OpenCommand.NotifyCanExecuteChanged();
        }
    }

    private static string PlatformName(FootagePlatform platform) => platform switch
    {
        FootagePlatform.Twitch => "Twitch",
        FootagePlatform.YouTube => "YouTube",
        _ => throw new InvalidOperationException($"Unhandled platform {platform}"),
    };

    private static string Duration(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
