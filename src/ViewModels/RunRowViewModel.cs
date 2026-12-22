using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.ViewModels.Replay;

namespace Runwind.ViewModels;

/// <summary>One Footage in a row's Footage column.</summary>
/// <param name="Platform">"Twitch" or "YouTube".</param>
/// <param name="IsUnavailable">True when the last check found the video can't be played: it shows struck through.</param>
/// <param name="IsTemporary">True for a Recording the user hasn't Saved: it shows with a muted hourglass.</param>
/// <param name="IsPartial">True for a Recording whose video stops before the key does: it shows with a warning mark.</param>
public sealed record FootageCell(string Platform, bool IsUnavailable, bool IsTemporary = false, bool IsPartial = false);

/// <summary>
/// One row of the Library table: a Run's summary as text, and the status lines under it: the Log's
/// while it is downloading or has failed to attach (<see cref="LogStatus"/>), and while the Run is
/// being opened one per Footage still being checked or with a problem (<see cref="FootageLines"/>).
/// </summary>
public sealed partial class RunRowViewModel : ObservableObject
{
    private const string NoFootageText = "—";
    private const string NoVideoText = "No video";

    /// <summary>What the hourglass on a Temporary Recording says.</summary>
    public const string TemporaryText = "Temporary · deleted with its Run when space runs out";

    private readonly Action<RunRecord> _open;
    private readonly Action<RunRecord> _remove;
    private readonly RunLibrary _library;
    private readonly LogActions _logActions;
    private readonly RefreshActions _refreshActions;
    private readonly TimeProvider _timeProvider;
    private readonly YourCharacters _yourCharacters;

    // True from the Run being opened from a link until it is opened or the Library is left.
    private bool _isOpening;

    /// <param name="open">What Open does: the Library shows the Run's Replay.</param>
    /// <param name="remove">What Remove from Library does: the app asks before the Run goes.</param>
    public RunRowViewModel(RunRecord run, RunLibrary library, LogStatus logStatus, LogActions logActions, RefreshStatus refreshStatus, RefreshActions refreshActions, YourCharacters yourCharacters, TimeProvider timeProvider, Action<RunRecord> open, Action<RunRecord> remove)
    {
        _open = open;
        _remove = remove;
        _library = library;
        _logActions = logActions;
        _refreshActions = refreshActions;
        _yourCharacters = yourCharacters;
        _timeProvider = timeProvider;
        LogStatus = logStatus;
        logStatus.PropertyChanged += OnLogStatusChanged;
        RefreshStatus = refreshStatus;
        refreshStatus.PropertyChanged += OnRefreshStatusChanged;
        Run = run;
        Update(run);
    }

    /// <summary>Opens the Run's Replay. Without a Log that is where one is attached.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenReplay))]
    private void Open() => _open(Run);

    /// <summary>True unless the Run's Log is on its way: then Open waits for it, and shows on the row once it is in or has failed.</summary>
    public bool CanOpenReplay => HasLog || !LogStatus.IsUnderWay;

    /// <summary>The Log status line under the row.</summary>
    public LogStatus LogStatus { get; }

    // The row's ⋯ menu: Refresh from Raider.IO, what can be done to the Run's Log, then Remove from Library.

    /// <summary>The refresh's ring, amber clock or red !, in the Footage column.</summary>
    public RefreshStatus RefreshStatus { get; }

    public bool ShowsRefreshIcon => RefreshStatus.IsShown;

    /// <summary>True unless a refresh is running for this Run: the menu item is then disabled.</summary>
    public bool CanRefresh => !RefreshStatus.IsUnderWay;

    /// <summary>Asks Raider.IO for the Run again, to add the Footage linked since.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync(CancellationToken cancellationToken) => _refreshActions.RefreshAsync(Run, cancellationToken);

    /// <summary>True when the ⋯ menu holds Refresh from Raider.IO: a recorded Run has no Raider.IO to ask.</summary>
    public bool ShowsRefresh => _refreshActions.CanRefresh(Run);

    /// <summary>True when the ⋯ menu holds the Log items: they are for a Run that has a downloaded Log, not a local one.</summary>
    public bool ShowsLogItems => LogActions.CanChange(Run);

    /// <summary>True unless a Log action or a refresh is running for this Run: Remove from Library is then disabled.</summary>
    public bool CanRemove => !LogStatus.IsUnderWay && !RefreshStatus.IsUnderWay;

    /// <summary>Asks to remove the Run from the Library.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => _remove(Run);

    /// <summary>True on a Temporary row: Save is on its hover.</summary>
    public bool ShowsSave => Run.IsTemporary;

    /// <summary>True on a Saved row: Make temporary is in its ⋯ menu. A Run with no Recording has neither.</summary>
    public bool ShowsMakeTemporary => Run.Saved && Run.HasRecording;

    /// <summary>Keeps the Run's Recording: it is no longer deleted with its Run when space runs out.</summary>
    [RelayCommand]
    private Task SaveAsync(CancellationToken cancellationToken) => _library.SetSavedAsync(Run.Id, true, cancellationToken);

    /// <summary>Takes a Saved Run's Recording back to Temporary.</summary>
    [RelayCommand]
    private Task MakeTemporaryAsync(CancellationToken cancellationToken) => _library.SetSavedAsync(Run.Id, false, cancellationToken);

    /// <summary>True unless a Log action is running for this Run: the Log items are then disabled.</summary>
    public bool CanChangeLog => HasLog && !LogStatus.IsUnderWay;

    /// <summary>Downloads the Run's Log again, keeping the copy it has until the new one has built.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeLog))]
    private Task RedownloadLogAsync(CancellationToken cancellationToken)
    {
        // The replace field is for another Log: it goes, so the download's progress isn't said under it.
        DismissRefusal();
        CloseReplaceField();
        return _logActions.RedownloadAsync(Run, cancellationToken);
    }

    /// <summary>Puts up the field for a link to the Log that takes this one's place, next to the row.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeLog))]
    private void ReplaceLog()
    {
        ReplaceLink = string.Empty;
        IsReplacing = true;
    }

    /// <summary>True while the replace field is up under the row.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogLine))]
    [NotifyPropertyChangedFor(nameof(ShowsLogIcon))]
    [NotifyPropertyChangedFor(nameof(ShowsStatusLines))]
    [NotifyCanExecuteChangedFor(nameof(ReplaceCommand))]
    public partial bool IsReplacing { get; private set; }

    /// <summary>What is in the replace field.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReplaceCommand))]
    public partial string ReplaceLink { get; set; } = string.Empty;

    /// <summary>
    /// True while the replace field has a refusal of its own to show: what was pasted into it could not take the Log's
    /// place. Any other failure, as of a re-download, stays with the icon and is not the field's to take away.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogLine))]
    [NotifyPropertyChangedFor(nameof(ShowsLogIcon))]
    [NotifyPropertyChangedFor(nameof(ShowsStatusLines))]
    public partial bool ShowsRefusal { get; private set; }

    // Editing the link takes the refusal of the last one away.
    partial void OnReplaceLinkChanged(string value) => DismissRefusal();

    private void DismissRefusal()
    {
        if (ShowsRefusal)
        {
            ShowsRefusal = false;
            LogStatus.ClearFailure();
        }
    }

    private bool CanReplace() => IsReplacing && !LogStatus.IsUnderWay && ReplaceLink.Trim().Length > 0;

    /// <summary>Replaces the Log with the one the pasted link names. The field stays, with the reason, if it can't.</summary>
    [RelayCommand(CanExecute = nameof(CanReplace))]
    private async Task ReplaceAsync(CancellationToken cancellationToken)
    {
        await _logActions.AttachAsync(Run, ReplaceLink, cancellationToken);
        if (LogStatus.ShowsFailure)
        {
            ShowsRefusal = true;
        }
        else
        {
            CloseReplaceField();
        }
    }

    /// <summary>Takes the replace field away and the refusal under it, and stops the replacement if it is still on its way.</summary>
    [RelayCommand]
    private void CancelReplace()
    {
        ReplaceCommand.Cancel();
        DismissRefusal();
        CloseReplaceField();
    }

    private void CloseReplaceField()
    {
        IsReplacing = false;
        ReplaceLink = string.Empty;
    }

    /// <summary>The Log status line under the row: for a Log on its way in, or under the replace field. A Run that has its Log shows its status as an icon in the Log column instead.</summary>
    public bool ShowsLogLine => LogStatus.IsShown && (!HasLog || (IsReplacing && (LogStatus.IsUnderWay || ShowsRefusal)));

    /// <summary>
    /// The icon in the Log column of a Run that has its Log: the ring while a Log action runs, the amber clock while
    /// it waits for points, a red ! with the reason when it failed. Nothing otherwise.
    /// </summary>
    public bool ShowsLogIcon => HasLog && LogStatus.IsShown && !ShowsRefusal;

    /// <summary>The Run as the Library keeps it. Replaced, with the cells that depend on it, when a Log is attached or it is refreshed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Id))]
    [NotifyPropertyChangedFor(nameof(IsYours))]
    [NotifyPropertyChangedFor(nameof(YouPlayedTooltip))]
    [NotifyPropertyChangedFor(nameof(DungeonLevel))]
    [NotifyPropertyChangedFor(nameof(Date))]
    [NotifyPropertyChangedFor(nameof(Clear))]
    [NotifyPropertyChangedFor(nameof(IsClearMuted))]
    [NotifyPropertyChangedFor(nameof(Timer))]
    [NotifyPropertyChangedFor(nameof(OutcomeText))]
    [NotifyPropertyChangedFor(nameof(IsOutcomeMuted))]
    [NotifyPropertyChangedFor(nameof(OutcomeTooltip))]
    [NotifyPropertyChangedFor(nameof(HealerName))]
    [NotifyPropertyChangedFor(nameof(HealerClassSlug))]
    [NotifyPropertyChangedFor(nameof(HealerTooltip))]
    [NotifyPropertyChangedFor(nameof(Party))]
    [NotifyPropertyChangedFor(nameof(FootageCells))]
    [NotifyPropertyChangedFor(nameof(FootagePlatforms))]
    [NotifyPropertyChangedFor(nameof(FootageTooltip))]
    [NotifyPropertyChangedFor(nameof(HasTimer))]
    [NotifyPropertyChangedFor(nameof(ShowsSave))]
    [NotifyPropertyChangedFor(nameof(ShowsMakeTemporary))]
    public partial RunRecord Run { get; private set; }

    public RunId Id => Run.Id;

    /// <summary>True when the user played this Run: the person icon in the first column. Every recorded Run, and a Raider.IO Run whose roster holds one of Your characters.</summary>
    public bool IsYours => _yourCharacters.Of(Run) is not null;

    /// <summary>"You played · Pookiexo"; just "You played" for a recorded Run whose Log flagged no character.</summary>
    public string YouPlayedTooltip => _yourCharacters.Of(Run) is { Character: { } character } ? $"You played · {character}" : "You played";

    /// <summary>Says the icon may be different: Your characters changed.</summary>
    public void YourCharactersChanged()
    {
        OnPropertyChanged(nameof(IsYours));
        OnPropertyChanged(nameof(YouPlayedTooltip));
    }

    /// <summary>"Den of Nalorakk +24".</summary>
    public string DungeonLevel => $"{Run.Summary.Dungeon} +{Run.Summary.Level}";

    /// <summary>Month and day, in the user's time zone: "Dec 5".</summary>
    public string Date => TimeZoneInfo.ConvertTime(Run.Summary.CompletedAt, _timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture);

    /// <summary>"28:27".</summary>
    public string Clear => Duration(Run.Summary.ClearTime);

    /// <summary>"33:00"; empty for a Run with no par time (a recorded Run).</summary>
    public string Timer => Run.Summary.Timer is { } timer ? Duration(timer) : string.Empty;

    /// <summary>True when the Run has a timer to show beside its Clear time.</summary>
    public bool HasTimer => Run.Summary.Timer is not null;

    /// <summary>"+1" to "+3" when timed with upgrades, "Timed" without, "Over time", "Abandoned", or "?" when unknown.</summary>
    public string OutcomeText => OutcomeDisplay.Cell(Run.Summary.Outcome);

    /// <summary>True unless the Run was timed: its Outcome shows muted.</summary>
    public bool IsOutcomeMuted => OutcomeDisplay.IsMuted(Run.Summary.Outcome);

    /// <summary>True for an Abandoned or Unknown Run: its Clear time is where the key was left, not a clear, and shows muted.</summary>
    public bool IsClearMuted => Run.Summary.Outcome is Outcome.Abandoned or Outcome.Unknown;

    /// <summary>Why the Outcome is unknown; null for the other Outcomes, which have no tooltip.</summary>
    public string? OutcomeTooltip => OutcomeDisplay.Tooltip(Run.Summary.Outcome);

    public string HealerName => Healer?.Name ?? string.Empty;

    /// <summary>The healer's class, as a lower-case hyphenated slug ("death-knight"), for its colour bar. Empty with no healer.</summary>
    public string HealerClassSlug => Healer?.ClassSlug ?? string.Empty;

    public string HealerTooltip => Healer is { } healer ? $"{healer.Spec} {healer.ClassName}".Trim() : string.Empty;

    /// <summary>The other players, two spaces apart.</summary>
    public string Party => string.Join("  ", Run.Summary.Roster.Where(member => member != Healer).Select(member => member.Name));

    private RosterMember? Healer => Run.Summary.Roster.FirstOrDefault(member => member.Role == PartyRole.Healer);

    /// <summary>
    /// The Footage column, none for a Run without: each platform once, or twice when some of its Footage
    /// can't play and some can, so that a struck name is never cut off the end of a long list.
    /// </summary>
    public IReadOnlyList<FootageCell> FootageCells => Run.Video is VideoState.NoVideo
        ? [new FootageCell(NoVideoText, false)]
        :
        [
            .. Run.Footage
                .Select(footage => new FootageCell(FootagePlatformName.Of(footage.Platform), footage.Check?.Problem is not null, Run.IsTemporary && footage.IsRecording, Run.Video is VideoState.Partial && footage.IsRecording))
                .GroupBy(cell => cell.Platform)
                .SelectMany(platform => platform.Distinct()),
        ];

    /// <summary>The Footage column as text, for the filter: "Twitch, YouTube", or "—" for none.</summary>
    public string FootagePlatforms => FootageCells.Count == 0 ? NoFootageText : string.Join(", ", FootageCells.Select(cell => cell.Platform));

    /// <summary>
    /// One line per Footage: "Healer1 · Twitch", with why and when for one that can't play; what Temporary means for a Recording
    /// that is; where the video of a Recording stops and why, when it stops before the key does ("Video stops at 12:40 · capture stopped");
    /// for a Run with no video, why there is none.
    /// </summary>
    public string FootageTooltip => Run.Video is VideoState.NoVideo noVideo
        ? noVideo.Reason
        : string.Join(Environment.NewLine, Run.Footage.SelectMany(FootageTooltipLines));

    private IEnumerable<string> FootageTooltipLines(RunFootage footage)
    {
        if (FootageProblemText.Kept(FootagePlatformName.Of(footage.Platform), footage.Check, _timeProvider) is { } problem)
        {
            yield return $"{footage.Pov} · {problem}";
            yield break;
        }

        var partial = footage.IsRecording && Run.Video is VideoState.Partial stops ? stops : null;
        if (partial is not null)
        {
            yield return PartialText(partial);
        }

        if (Run.IsTemporary && footage.IsRecording)
        {
            yield return TemporaryText;
        }
        else if (partial is null)
        {
            yield return $"{footage.Pov} · {FootagePlatformName.Of(footage.Platform)}";
        }
    }

    /// <summary>"Video stops at 12:40 · capture stopped".</summary>
    public static string PartialText(VideoState.Partial partial) =>
        $"Video stops at {ReplayTime.Length(TimeSpan.FromMilliseconds(partial.StopsAt.Milliseconds))} · {partial.Reason}";

    /// <summary>The Footage lines under a Run being opened: each goes once its Footage checks out.</summary>
    public ObservableCollection<FootageStatus> FootageLines { get; } = [];

    /// <summary>
    /// True for a Run being opened whose Log is in or on the way: Open then shows without the pointer on the
    /// row, off until the Log is in. Turning on is the only sign that it is, so the last line going
    /// doesn't take it away.
    /// </summary>
    public bool ShowsOpenWithoutHover => _isOpening && (HasLog || LogStatus.IsUnderWay);

    /// <summary>True when there is any status line under the row.</summary>
    public bool ShowsStatusLines => ShowsLogLine || IsReplacing || FootageLines.Count > 0;

    /// <summary>True when the row has an Open button, on or off.</summary>
    public bool ShowsOpenButton => CanOpenReplay || ShowsOpenWithoutHover;

    /// <summary>The Run is being opened from a link: puts up a line per Footage, before its checks start.</summary>
    public void ShowOpening(IReadOnlyList<FootageStatus> footage)
    {
        DismissOpening();
        _isOpening = true;
        foreach (var status in footage)
        {
            status.PropertyChanged += OnFootageStatusChanged;
            FootageLines.Add(status);
        }

        RefreshStatusLines();
    }

    /// <summary>The Run was opened or the Library left: its Footage lines go. Checks under way carry on.</summary>
    public void DismissOpening()
    {
        _isOpening = false;
        foreach (var status in FootageLines)
        {
            status.PropertyChanged -= OnFootageStatusChanged;
        }

        FootageLines.Clear();
        RefreshStatusLines();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsNoLog))]
    [NotifyPropertyChangedFor(nameof(CanOpenReplay))]
    [NotifyPropertyChangedFor(nameof(ShowsOpenButton))]
    [NotifyPropertyChangedFor(nameof(ShowsOpenWithoutHover))]
    [NotifyPropertyChangedFor(nameof(ShowsLogItems))]
    [NotifyPropertyChangedFor(nameof(CanChangeLog))]
    [NotifyPropertyChangedFor(nameof(ShowsLogLine))]
    [NotifyPropertyChangedFor(nameof(ShowsLogIcon))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    [NotifyCanExecuteChangedFor(nameof(RedownloadLogCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReplaceLogCommand))]
    public partial bool HasLog { get; private set; }

    /// <summary>
    /// The text of the row's cells in one string, as they read on screen, for the filter to search.
    /// Computed, because a Log attaching changes the Log cell.
    /// </summary>
    public string SearchText => string.Join(' ', DungeonLevel, Date, OutcomeText, HealerName, Party, Run.Footage.Length == 0 ? string.Empty : FootagePlatforms, ShowsNoLog ? "No Log" : string.Empty);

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
            // Another action has begun: the refusal of the last link is over.
            if (LogStatus.IsUnderWay)
            {
                ShowsRefusal = false;
            }

            OnPropertyChanged(nameof(ShowsNoLog));
            OnPropertyChanged(nameof(CanOpenReplay));
            OnPropertyChanged(nameof(CanChangeLog));
            OnPropertyChanged(nameof(CanRemove));
            RemoveCommand.NotifyCanExecuteChanged();
            OpenCommand.NotifyCanExecuteChanged();
            RedownloadLogCommand.NotifyCanExecuteChanged();
            ReplaceLogCommand.NotifyCanExecuteChanged();
            ReplaceCommand.NotifyCanExecuteChanged();
            RefreshStatusLines();
        }
        else if (e.PropertyName == nameof(LogStatus.IsShown))
        {
            RefreshStatusLines();
        }
    }

    private void OnRefreshStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ShowsRefreshIcon));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(CanRemove));
        RefreshCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    private void OnFootageStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FootageStatus.IsChecking) or nameof(FootageStatus.Problem) && sender is FootageStatus { IsChecking: false, Problem: null } status)
        {
            status.PropertyChanged -= OnFootageStatusChanged;
            FootageLines.Remove(status);
            RefreshStatusLines();
        }
    }

    private void RefreshStatusLines()
    {
        OnPropertyChanged(nameof(ShowsStatusLines));
        OnPropertyChanged(nameof(ShowsLogLine));
        OnPropertyChanged(nameof(ShowsLogIcon));
        OnPropertyChanged(nameof(ShowsOpenWithoutHover));
        OnPropertyChanged(nameof(ShowsOpenButton));
    }

    private static string Duration(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
