using System.Collections.Immutable;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Replay screen of one Run: the run header, the Footage, the timeline and the play bar. It builds
/// the <see cref="RunModel"/> off the UI thread (a ring shows if that takes more than about 300 ms) and
/// swaps it in whole, then follows the playhead clock: the one that follows the video, or the internal
/// one when there is no Footage that can play. A new Near-death threshold builds the model again and
/// swaps it, leaving the playhead, the view and whether it is playing as they were.
///
/// The view is the stretch of the Run the timeline shows. It is zoomed by key, by wheel and by the Run
/// overview, and the last span zoomed to is the one every Run opens with. It follows a playhead that is
/// sought or plays out of it, and otherwise stays where it was put.
///
/// A Resync unlinks the two: the video moves on its own (<see cref="Unlinked"/>) and the playhead on the
/// internal clock, until a mark links them again through a new Sync. Footage that has no Sync yet (YouTube
/// gives no start time to estimate one from) opens that way, and the first mark is its first Sync.
///
/// A Run without a Log has no timeline yet: the screen shows its Footage, still, and an attach block.
/// Once the Log is in, however it got there, the model is built and takes the block's place.
/// </summary>
public sealed partial class ReplayViewModel : ObservableObject, IDisposable
{
    /// <summary>How much of the Run the view shows when it opens and it has never been zoomed.</summary>
    public static readonly TimeSpan DefaultSpan = TimeSpan.FromMinutes(3);

    /// <summary>How far ← and → move the playhead.</summary>
    public static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    /// <summary>How long a build may take before the loading ring shows.</summary>
    public static readonly TimeSpan LoadingRingDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>How long a rebuild may take before the ring shows over the timeline it will replace.</summary>
    public static readonly TimeSpan RebuildRingDelay = TimeSpan.FromSeconds(1);

    // One notch of the wheel: how much it changes the span by, and how much of the span it pans.
    private const double WheelZoom = 1.25;
    private const double WheelPan = 0.1;

    /// <summary>What the attach block's empty field says.</summary>
    public const string AttachLinkPlaceholder = "https://www.warcraftlogs.com/reports/…";

    private readonly LoadReplayWorkflow _workflow;
    private readonly OpenFootageWorkflow _openFootage;
    private readonly LogActions _logActions;
    private readonly RefreshActions _refreshActions;
    private readonly RunLibrary _library;
    private readonly WarcraftLogsSession _session;
    private readonly PlayheadClockRegistry _clocks;
    private readonly ViewSettingsSession _viewSettings;
    private readonly GameDataSession _gameData;
    private readonly SpellIcons _icons;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReplayViewModel> _logger;
    private readonly CancellationTokenSource _lifetime = new();
    private RunRecord _run;
    private IPlayheadClock? _clock;

    // Where the Run ends, once the model says; null while there is no Log to say it.
    private LogTime? _end;
    private CancellationTokenSource? _load;
    private CancellationTokenSource? _footageLoad;
    private bool _disposed;
    private readonly FootageStatuses _footageStatuses;
    private readonly List<FootageStatus> _checks;
    private bool _checksStarted;

    // True once the screen knows what it shows: from then, Footage found playable can be started.
    private bool _canStartFootage;
    private bool _showAllCastsUnsaved;
    // How many view settings this screen has saved, so that only the last says whether it is kept.
    private int _viewSaves;

    private readonly TimelineFollow _follow = new();

    // True while the screen itself moves the playhead: the view is then brought along by what asked, not by the clock.
    private bool _seeking;

    // Set while an edge of the Run overview's window is held, to where the playhead was when the hold began: the drag
    // has the view, and follow waits for its end.
    private LogTime? _edgeHeldFrom;

    // The member whose tracking could not be saved, and how many such saves this screen has begun, so that only the last
    // says whether the Run is kept.
    private RosterMember? _trackedUnsaved;
    private int _trackedSaves;

    public ReplayViewModel(
        RunRecord run,
        LoadReplayWorkflow workflow,
        OpenFootageWorkflow openFootage,
        FootageStatuses footageStatuses,
        LogActions logActions,
        RunLibrary library,
        LogStatus logStatus,
        RefreshActions refreshActions,
        RefreshStatus refreshStatus,
        WarcraftLogsSession session,
        PlayheadClockRegistry clocks,
        ViewSettingsSession viewSettings,
        GameDataSession gameData,
        SpellIcons icons,
        TimeProvider timeProvider,
        ILogger<ReplayViewModel> logger)
    {
        _run = run;
        _workflow = workflow;
        _openFootage = openFootage;
        _footageStatuses = footageStatuses;
        _logActions = logActions;
        _library = library;
        _session = session;
        LogStatus = logStatus;
        _refreshActions = refreshActions;
        RefreshStatus = refreshStatus;
        IsAwaitingLog = run.Log is null;
        _clocks = clocks;
        _viewSettings = viewSettings;
        _gameData = gameData;
        _icons = icons;
        _timeProvider = timeProvider;
        _logger = logger;
        Note = new FadingNote(timeProvider);
        viewSettings.Changed += OnViewSettingsChanged;
        gameData.CatalogChanged += OnCatalogChanged;
        icons.Arrived += OnIconArrived;
        viewSettings.FiltersChanged += OnViewFiltersChanged;
        viewSettings.WasReset += OnViewSettingsReset;
        viewSettings.FollowModeChanged += OnFollowModeChanged;
        viewSettings.SpeedChanged += OnSpeedChanged;
        viewSettings.MarkLookChanged += OnMarkLookChanged;
        ZoomedOutChoices = [.. ZoomedOutChoice.All.Select(choice => new ZoomedOutOption(choice, choice.Look == viewSettings.ZoomedOut))];
        SpeedChoices = [.. PlaybackSpeed.Choices.Select(speed => new SpeedOption(speed, speed == viewSettings.Speed))];
        _follow.Use(viewSettings.FollowMode);
        FollowChoices = [.. FollowChoice.All.Select(choice => new FollowOption(choice, choice.Mode == viewSettings.FollowMode))];

        Position = LogTime.KeyStart;
        View = new TimelineWindow(LogTime.KeyStart, viewSettings.ZoomSpan ?? DefaultSpan);
        LoadTask = Task.CompletedTask;
        Footage = new ReplayFootage(
            run.Footage.Where(openFootage.CanOpen),
            run.Summary.Roster,
            SelectFootageCommand,
            footageStatuses.SetPathCommand,
            footage => FootageProblemText.Kept(FootagePlatformName.Of(footage.Platform), footage.Check, timeProvider));
        FootageTask = Task.CompletedTask;
        ChecksTask = Task.CompletedTask;
        Footage.PropertyChanged += OnFootageSelectionChanged;
        _checks = [.. footageStatuses.Of(run)];
        foreach (var check in _checks)
        {
            check.PropertyChanged += OnFootageChecked;
        }

        // Opening the Run is what a failure line waited for. The attach block starts clean. A Run that has its Log keeps
        // a failure of a Log action: its red ! lasts until the next attempt.
        if (run.Log is null)
        {
            logStatus.ClearFailure();
        }

        logStatus.PropertyChanged += OnLogStatusChanged;
        refreshStatus.PropertyChanged += OnRefreshStatusChanged;
        library.Changed += OnLibraryChanged;
        library.LogReplaced += OnLogReplaced;
        library.Refreshed += OnRefreshed;
        session.StatusChanged += OnSessionChanged;
    }

    /// <summary>Raised when the user presses the back arrow.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Raised with the Run when the user chooses Remove from Library in the Replay's menu.</summary>
    public event EventHandler<RunRecord>? RemoveRequested;

    /// <summary>"Den of Nalorakk +24".</summary>
    public string Title => $"{_run.Summary.Dungeon} +{_run.Summary.Level}";

    /// <summary>"US · Dec 5 · Clear 28:27"; a Run with no region (a recorded Run) starts at the date.</summary>
    public string Subtitle => string.Join(" · ", new[]
    {
        _run.Summary.Region,
        TimeZoneInfo.ConvertTime(_run.Summary.CompletedAt, _timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture),
        $"Clear {(int)_run.Summary.ClearTime.TotalMinutes}:{_run.Summary.ClearTime.Seconds:00}",
    }.Where(part => part.Length > 0));

    /// <summary>"Timed", "Over time", "Abandoned" or "Unknown".</summary>
    public string OutcomeText => OutcomeDisplay.Name(_run.Summary.Outcome);

    /// <summary>True unless the Run was timed: the chip shows muted.</summary>
    public bool IsOutcomeMuted => OutcomeDisplay.IsMuted(_run.Summary.Outcome);

    /// <summary>Why the Outcome is unknown; null for the other Outcomes, which have no tooltip.</summary>
    public string? OutcomeTooltip => OutcomeDisplay.Tooltip(_run.Summary.Outcome);

    /// <summary>The Run's model, once built. Replaced whole, never changed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTimeline))]
    [NotifyPropertyChangedFor(nameof(ShowsFootageArea))]
    [NotifyPropertyChangedFor(nameof(ShowsDockedFootageArea))]
    [NotifyPropertyChangedFor(nameof(ShowsFootageBar))]
    [NotifyPropertyChangedFor(nameof(ShowsFootagePicker))]
    [NotifyPropertyChangedFor(nameof(IsResyncing))]
    [NotifyPropertyChangedFor(nameof(CanRestoreSync))]
    [NotifyPropertyChangedFor(nameof(DurationText))]
    [NotifyPropertyChangedFor(nameof(LastPositionText))]
    [NotifyCanExecuteChangedFor(nameof(TogglePlayCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleTimelinePlayCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResyncCommand))]
    [NotifyCanExecuteChangedFor(nameof(KeyStartIsHereCommand))]
    [NotifyCanExecuteChangedFor(nameof(SeekBackCommand))]
    [NotifyCanExecuteChangedFor(nameof(SeekForwardCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomOutCommand))]
    [NotifyCanExecuteChangedFor(nameof(WholeRunCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousEventCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextEventCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousSpikeCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextSpikeCommand))]
    [NotifyCanExecuteChangedFor(nameof(JumpToPlayheadCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextFollowModeCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextZoomedOutLookCommand))]
    [NotifyCanExecuteChangedFor(nameof(SpeedUpCommand))]
    [NotifyCanExecuteChangedFor(nameof(SlowDownCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetSpeedCommand))]
    [NotifyPropertyChangedFor(nameof(ShowsJumpToPlayhead))]
    public partial RunModel? Model { get; private set; }

    /// <summary>The Pull strip's queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial PullStrip Pulls { get; private set; } = PullStrip.Empty;

    /// <summary>The party lanes' queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial PartyTimeline Party { get; private set; } = PartyTimeline.Empty;

    /// <summary>The Spike chips' and band's queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial SpikeTimeline Spikes { get; private set; } = SpikeTimeline.Empty;

    /// <summary>The Lust windows' queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial LustTimeline Lust { get; private set; } = LustTimeline.Empty;

    /// <summary>The Enemy row: the casts of <see cref="Model"/> that the view filter leaves.</summary>
    [ObservableProperty]
    public partial EnemyRow Enemies { get; private set; } = EnemyRow.Empty;

    /// <summary>Whether the Enemy row has a row per ability for the Pull in view, not one chronological row. Not saved.</summary>
    [ObservableProperty]
    public partial bool IsEnemyRowExpanded { get; private set; }

    /// <summary>Whether the Enemy row shows every cast, not only the ones that show by default. A view setting, saved globally.</summary>
    public bool ShowAllCasts => _viewSettings.ShowAllCasts;

    /// <summary>The save that the last change of a view setting on this screen began.</summary>
    public Task SaveTask { get; private set; } = Task.CompletedTask;

    /// <summary>The timeline's rows for <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial TimelineLayout Layout { get; private set; } = TimelineLayout.Empty;

    /// <summary>The death or Near-death last clicked or stepped to, which keeps a ring so the user keeps their place; or null.</summary>
    [ObservableProperty]
    public partial PartyEvent? Selected { get; private set; }

    /// <summary>The muted note a key puts on screen when it has nothing else to show.</summary>
    public FadingNote Note { get; }

    /// <summary>Why the timeline on screen could not be rebuilt, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRebuildError))]
    public partial string? RebuildError { get; private set; }

    public bool ShowsRebuildError => RebuildError is not null;

    /// <summary>True while a build has run longer than its ring delay: the teal ring shows where the result will be.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>One line saying why there is no timeline, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsError))]
    public partial string? ErrorMessage { get; private set; }

    public bool ShowsError => ErrorMessage is not null;

    public bool ShowsTimeline => Model is not null;

    /// <summary>
    /// True for a Run without a Log, until its model is built: "No Log" in the header, and the attach
    /// block where the play bar and the timeline will be.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsFootageArea))]
    [NotifyPropertyChangedFor(nameof(ShowsDockedFootageArea))]
    [NotifyPropertyChangedFor(nameof(ShowsFootageBar))]
    [NotifyPropertyChangedFor(nameof(ShowsFootagePicker))]
    public partial bool IsAwaitingLog { get; private set; }

    /// <summary>True when the screen has its Footage bar and video: over a timeline, or over the attach block.</summary>
    public bool ShowsFootageArea => ShowsTimeline || IsAwaitingLog;

    /// <summary>True when the main window has the Footage bar and video band: the area is there, and the video is not in its own window.</summary>
    public bool ShowsDockedFootageArea => ShowsFootageArea && !IsDetached;

    /// <summary>True when the Footage bar has its picker: the Run has Footage, over a timeline or an attach block.</summary>
    public bool ShowsFootagePicker => ShowsFootageArea && Footage.HasFootage;

    /// <summary>
    /// True when the main window has the Footage bar: with the picker, or with what a refresh has to say, which needs the
    /// bar on a Run without Footage and on a Replay that couldn't open too.
    /// </summary>
    public bool ShowsFootageBar => !IsDetached && (ShowsFootagePicker || ShowsRefreshIcon);

    /// <summary>The refresh's ring, amber clock or red !, at the right end of the Footage bar, shared with the Run's Library row.</summary>
    public RefreshStatus RefreshStatus { get; }

    public bool ShowsRefreshIcon => RefreshStatus.IsShown;

    /// <summary>The attach's progress or why it failed, shared with the Run's Library row.</summary>
    public LogStatus LogStatus { get; }

    /// <summary>What is in the attach block's Warcraft Logs link field.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AttachCommand))]
    public partial string AttachLink { get; set; } = string.Empty;

    /// <summary>False while the Log is on its way, or with no Warcraft Logs client to fetch it with.</summary>
    public bool CanAttach => (_run.Log is null || IsReplacingLog) && !LogStatus.IsUnderWay && _session.Credentials is not null;

    // The Run's ⋯ menu, at the right end of the run header: Refresh from Raider.IO, what can be done to its Log, then
    // Remove from Library.

    /// <summary>True unless a refresh is running for this Run: the menu item is then disabled.</summary>
    public bool CanRefresh => !RefreshStatus.IsUnderWay;

    /// <summary>Asks Raider.IO for the Run again, to add the Footage linked since. The Run keeps what it has until then.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync(CancellationToken cancellationToken) => _refreshActions.RefreshAsync(_run, cancellationToken);

    /// <summary>True when the ⋯ menu holds Refresh from Raider.IO: a recorded Run has no Raider.IO to ask.</summary>
    public bool ShowsRefresh => _refreshActions.CanRefresh(_run);

    /// <summary>True when the ⋯ menu holds the Log items: they are for a Run that has a downloaded Log, not a local one.</summary>
    public bool ShowsLogItems => LogActions.CanChange(_run);

    /// <summary>True unless a Log action or a refresh is running for this Run: Remove from Library is then disabled.</summary>
    public bool CanRemove => !LogStatus.IsUnderWay && !RefreshStatus.IsUnderWay;

    /// <summary>Asks to remove the Run from the Library.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => RemoveRequested?.Invoke(this, _run);

    /// <summary>True unless a Log action is running for this Run: the Log items are then disabled.</summary>
    public bool CanChangeLog => _run.Log is not null && !LogStatus.IsUnderWay;

    /// <summary>
    /// True while the field for the link to the Log that takes this one's place is up above the timeline.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAttach))]
    [NotifyPropertyChangedFor(nameof(ShowsReplaceLine))]
    [NotifyCanExecuteChangedFor(nameof(AttachCommand))]
    public partial bool IsReplacingLog { get; private set; }

    /// <summary>
    /// True while the replace field has a refusal of its own to show: what was pasted into it could not take the Log's
    /// place. Any other failure, as of a re-download, stays with the icon and is not the field's to take away.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogIcon))]
    [NotifyPropertyChangedFor(nameof(ShowsReplaceLine))]
    public partial bool ShowsRefusal { get; private set; }

    /// <summary>The line under the replace field: how its download is going, or why the link was refused.</summary>
    public bool ShowsReplaceLine => IsReplacingLog && LogStatus.IsShown && (LogStatus.IsUnderWay || ShowsRefusal);

    /// <summary>
    /// The icon next to ⋯ for a Run that has its Log: the ring while a Log action runs, the amber clock while it waits
    /// for points, a red ! with the reason when it failed. A refusal of a pasted link is said under its field instead.
    /// </summary>
    public bool ShowsLogIcon => _run.Log is not null && LogStatus.IsShown && !ShowsRefusal;

    /// <summary>Downloads the Log again. The copy the Run has stays in use until the new one has built.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeLog))]
    private Task RedownloadLogAsync(CancellationToken cancellationToken)
    {
        // The replace field is for another Log: it goes, so the download's progress isn't said under it.
        DismissRefusal();
        CloseReplaceField();
        return _logActions.RedownloadAsync(_run, cancellationToken);
    }

    /// <summary>Puts up the field for the Log that takes this one's place, above the timeline.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeLog))]
    private void ReplaceLog()
    {
        AttachLink = string.Empty;
        IsReplacingLog = true;
    }

    /// <summary>Takes the replace field away and the refusal under it, and stops the replacement if it is still on its way.</summary>
    [RelayCommand]
    private void CancelReplaceLog()
    {
        // The command is also the attach block's: only the replace field's own run of it is Cancel's to stop.
        if (IsReplacingLog)
        {
            AttachCommand.Cancel();
        }

        DismissRefusal();
        CloseReplaceField();
    }

    private void CloseReplaceField()
    {
        IsReplacingLog = false;
        AttachLink = string.Empty;
    }

    public string AttachPlaceholder => _session.Credentials is null ? LibraryViewModel.ConnectFirstPlaceholder : AttachLinkPlaceholder;

    /// <summary>The pages of the characters who may have logged the Run, for the user to look through.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFindLinks))]
    public partial IReadOnlyList<FindLink> FindLinks { get; private set; } = [];

    public bool HasFindLinks => FindLinks.Count > 0;

    /// <summary>The load that <see cref="StartLoading"/> began; completed when the model is in or the load has failed.</summary>
    public Task LoadTask { get; private set; }

    /// <summary>The Footage bar.</summary>
    public ReplayFootage Footage { get; }

    /// <summary>The resolving and opening of the chosen Footage; completed when it is ready or has failed.</summary>
    public Task FootageTask { get; private set; }

    /// <summary>The availability checks this opening of the Run started.</summary>
    public Task ChecksTask { get; private set; }

    /// <summary>What the Sync status icon says, or null when the Replay follows no video.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsEstimatedSync))]
    [NotifyPropertyChangedFor(nameof(ShowsSetSync))]
    [NotifyPropertyChangedFor(nameof(ShowsRecordedSync))]
    [NotifyPropertyChangedFor(nameof(ShowsUnlinked))]
    public partial SyncStatus? SyncStatus { get; private set; }

    public bool ShowsEstimatedSync => SyncStatus is { State: SyncState.Estimated };

    public bool ShowsSetSync => SyncStatus is { State: SyncState.SetByUser };

    public bool ShowsRecordedSync => SyncStatus is { State: SyncState.Recorded };

    public bool ShowsUnlinked => SyncStatus is { State: SyncState.Unlinked };

    /// <summary>True when the playhead follows video, which can step by frames.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StepFrameBackCommand))]
    [NotifyCanExecuteChangedFor(nameof(StepFrameForwardCommand))]
    public partial bool CanStepFrames { get; private set; }

    /// <summary>Where the playhead is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    [NotifyPropertyChangedFor(nameof(ShowsJumpToPlayhead))]
    public partial LogTime Position { get; private set; }

    /// <summary>"10:02.4".</summary>
    public string PositionText => ReplayTime.Clock(Position);

    /// <summary>The earliest <see cref="PositionText"/> can read, the start of the countdown: the clock keeps room for it.</summary>
    public string FirstPositionText { get; } = ReplayTime.Clock(LogTime.Zero);

    /// <summary>The latest <see cref="PositionText"/> can read, empty before the model is built.</summary>
    public string LastPositionText => Model is { } model ? ReplayTime.Clock(model.End) : string.Empty;

    /// <summary>"/ 27:56", or empty before the model is built.</summary>
    public string DurationText => Model is { } model ? $"/ {ReplayTime.Total(model.Duration)}" : string.Empty;

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    /// <summary>The stretch of the Run the timeline shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewStart))]
    [NotifyPropertyChangedFor(nameof(ViewSpan))]
    [NotifyPropertyChangedFor(nameof(ZoomText))]
    [NotifyPropertyChangedFor(nameof(ShowsJumpToPlayhead))]
    public partial TimelineWindow View { get; private set; }

    /// <summary>The left edge of the view.</summary>
    public LogTime ViewStart => View.Start;

    /// <summary>How much of the Run the view shows.</summary>
    public TimeSpan ViewSpan => View.Span;

    /// <summary>True when the last change of zoom, follow mode or speed could not be saved.</summary>
    [ObservableProperty]
    public partial bool ShowsViewSettingUnsaved { get; private set; }

    /// <summary>Goes up with each spell icon that arrives, so that the marks are drawn again.</summary>
    [ObservableProperty]
    public partial int IconsArrived { get; private set; }

    /// <summary>The wait for the Run's spell icons: done when each is in or has failed.</summary>
    public Task IconsTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts building the model, dropping a build still running. Returns at once;
    /// <see cref="LoadTask"/> is the work.
    /// </summary>
    public void StartLoading()
    {
        if (_disposed)
        {
            return;
        }

        CheckFootage();
        CancelLoad();
        _load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        LoadTask = LoadAsync(_load.Token);
    }

    // Once for each time the Run is opened, not for each build.
    private void CheckFootage()
    {
        if (_checksStarted)
        {
            return;
        }

        _checksStarted = true;
        _footageStatuses.Check(_run);

        // One joined from the Library was under way already, and says nothing about it now.
        RefreshChecking();
        ChecksTask = Task.WhenAll(_checks.Select(check => check.Check));
    }

    private void RefreshChecking() => Footage.IsChecking = _checks.Any(check => check.IsChecking);

    private void OnFootageChecked(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FootageStatus.IsChecking))
        {
            return;
        }

        RefreshChecking();
        if (sender is not FootageStatus { IsChecking: false, Availability: { } availability } status
            || Footage.Items.FirstOrDefault(item => item.Footage.Locator == status.Locator) is not { } item)
        {
            return;
        }

        // A check that couldn't find out learnt nothing: the Footage stays as it was. And a video that was
        // asked for speaks for itself.
        // The exception is the chosen Footage that a missing tool kept from playing: it is asked for again once
        // the tool is back. Another Footage getting its tool back must not reopen the one on screen.
        var retries = item == Footage.Selected && item.NeedsTool;
        if (availability is FootageAvailability.Unknown || (item == Footage.Selected && _footageLoad is not null && !retries))
        {
            return;
        }

        Footage.Checked(item, status.Problem, status.ShowsToolProblem);
        if (_footageLoad is not null && !retries)
        {
            return;
        }

        // Nothing has been asked for yet, so the choice is still the screen's: if the chosen Footage
        // can't play, another may.
        if (!Footage.ShowsVideo)
        {
            Footage.SelectDefault();
        }

        // The video comes on now if the screen was waiting for one that can play.
        if (_canStartFootage && Footage.Selected is { IsUnavailable: false } selected)
        {
            ShowFootage(selected);
        }
    }

    private void CancelLoad()
    {
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var load = _workflow.LoadAsync(_run, _viewSettings.NearDeathAt, _viewSettings.CooldownFrom, _gameData.Catalog, cancellationToken);
            using var ringDelay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var delay = Task.Delay(Model is null ? LoadingRingDelay : RebuildRingDelay, _timeProvider, ringDelay.Token);
            if (await Task.WhenAny(load, delay) == delay && !load.IsCompleted && !cancellationToken.IsCancellationRequested)
            {
                IsLoading = true;
            }

            ReplayLoadOutcome outcome;
            try
            {
                outcome = await load;
            }
            finally
            {
                await ringDelay.CancelAsync();

                // A build that was dropped leaves the ring to the one that took over.
                if (!cancellationToken.IsCancellationRequested)
                {
                    IsLoading = false;
                }
            }

            // The build can finish after the screen was left (a started build isn't stopped): then there is nothing to show.
            cancellationToken.ThrowIfCancellationRequested();
            Show(outcome);
        }
        catch (OperationCanceledException)
        {
            // Left the screen, or a newer build took over: nothing to show.
            _logger.LogDebug("Loading the Replay of {RunId} was cancelled", _run.Id);
        }
        catch (Exception ex)
        {
            // The edge of the screen: whatever went wrong ends as a message, not a crash.
            _logger.LogError(ex, "Showing the Replay of {RunId} failed", _run.Id);
            Fail("Something went wrong opening this Run. Details are in the log.");
        }
    }

    private void Show(ReplayLoadOutcome outcome)
    {
        switch (outcome)
        {
            case ReplayLoadOutcome.Loaded loaded:
                Swap(loaded.Model);
                IconsTask = FetchIconsAsync(loaded.Model);
                break;
            case ReplayLoadOutcome.NoLog noLog:
                AwaitLog(noLog.FindOn);
                break;
            case ReplayLoadOutcome.Unreadable:
                Fail("Runwind can't read this Run's Log. Details are in the log.");
                break;
            default:
                Fail("Something went wrong opening this Run. Details are in the log.");
                break;
        }
    }

    // The model goes in whole. The first one brings the clock that plays it; a rebuilt one keeps the
    // playhead and the view, which belong to the screen.
    private void Swap(RunModel model)
    {
        var first = Model is null;
        _end = model.End;
        Pulls = new PullStrip(model.Pulls);
        Party = PartyOf(model);
        Spikes = new SpikeTimeline(model.Spikes);
        Lust = new LustTimeline(model.LustWindows);
        if (Selected is { } selected && !Party.Contains(selected))
        {
            Selected = null;
        }

        View = TimelineZoom.Clamp(first ? View with { Start = LogTime.KeyStart } : View, model.End);
        if (first)
        {
            if (_clock is IFootagePlayheadClock onScreen)
            {
                // The video that was on while the Log was awaited stays as it is.
                onScreen.EndAt(model.End);
            }
            else if (Unlinked is not null)
            {
                // A video with no Sync was on while the Log was awaited: the timeline joins it, apart.
                FollowApart(LogTime.KeyStart, playing: false, model.End);
            }
            else if (Footage.Selected is { IsUnavailable: false } footage)
            {
                ShowFootage(footage);
            }
            else
            {
                Follow(new PlayheadSource.Internal(), LogTime.KeyStart, playing: false, model.End);
            }

            Position = _clock!.Position;
            View = _follow.Pinned(View, Position, model.End);
            _canStartFootage = true;
        }

        ErrorMessage = null;
        RebuildError = null;
        Model = model;
        IsAwaitingLog = false;
        RefreshEnemies();
        RefreshStepping();
    }

    // No timeline yet: the Footage is shown still, at Key start, so it is checked and can be chosen.
    private void AwaitLog(ImmutableArray<LogSearchLink> findOn)
    {
        FindLinks = [.. findOn.Select(link => new FindLink(link.Name, link.Page.AbsoluteUri))];
        _canStartFootage = true;
        if (_clock is null && Unlinked is null && Footage.Selected is { IsUnavailable: false } footage)
        {
            ShowFootage(footage);
        }
    }

    // Before the model there is only what Raider.IO says: the Run ends its clear time after Key start.
    private LogTime RunEnd => _end ?? LogTime.KeyStart + _run.Summary.ClearTime;

    // Opens the Footage and has the playhead follow it, from where the playhead is and as it was. With no Sync
    // to follow it by, it opens in the Resync split instead: the video still at its start, the timeline beside it.
    private void ShowFootage(FootageItem item)
    {
        // The video being left goes first, so that closing it can't close the one opened next.
        DropResync();
        var (position, playing) = Release();
        CancelFootage();
        _reconnectedAt = null;
        Footage.Select(item);
        SyncSaveError = null;
        _footageLoad = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var opening = _openFootage.OpenAsync(item.Footage, _footageLoad.Token);
        _opening = opening;
        Footage.IsResolving = true;
        if (item.Footage.Sync is { } sync)
        {
            SyncStatus = StatusOf(sync);
            Follow(new PlayheadSource.Footage(sync, opening), position, playing, RunEnd);
        }
        else
        {
            // Nothing runs until the user says so: a playhead left running would leave the frame being looked for.
            _previousSync = null;
            Unlink(opening, new FootageTime(0), position, playing: false);
        }

        Await(item, opening, reconnecting: false, _footageLoad);
    }

    // Watches an opening to its end. One that failed at once has already moved on to other Footage, whose task stands.
    private void Await(FootageItem item, Task<FootageOpenOutcome> opening, bool reconnecting, CancellationTokenSource load)
    {
        var awaiting = AwaitFootageAsync(item, opening, reconnecting, load.Token);
        if (ReferenceEquals(_footageLoad, load))
        {
            FootageTask = awaiting;
        }
    }

    private async Task AwaitFootageAsync(FootageItem item, Task<FootageOpenOutcome> opening, bool reconnecting, CancellationToken cancellationToken)
    {
        string problem;
        var needsTool = false;
        try
        {
            var outcome = await opening;
            cancellationToken.ThrowIfCancellationRequested();
            Footage.IsResolving = false;
            if (outcome is FootageOpenOutcome.Ready)
            {
                _reconnectedAt = reconnecting ? _timeProvider.GetTimestamp() : null;
                Footage.IsReconnecting = false;
                IsVideoReady = true;
                return;
            }

            needsTool = outcome is FootageOpenOutcome.ToolMissing;

            // A video lost part way was checked long ago: only one that never opened says it was on open.
            string Failed(string reason) => reconnecting ? $"{item.Platform}: {reason.TrimEnd('.')}" : item.Unplayable(reason);
            problem = outcome switch
            {
                FootageOpenOutcome.ToolMissing missing => ToolText.Problem(missing.Problem),
                FootageOpenOutcome.PlayerUnavailable unavailable => Failed(unavailable.Reason),
                FootageOpenOutcome.Unavailable unavailable => Failed(unavailable.Reason),
                _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
            };
        }
        catch (OperationCanceledException)
        {
            // Left the screen, or other Footage was chosen.
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Opening the Footage of {RunId} failed", _run.Id);
            Footage.IsResolving = false;
            problem = item.Unplayable("something went wrong (details are in the log)");
        }

        // The Replay carries on along the timeline alone, playing if that was asked of a video that never opened.
        // One that was lost part way leaves it paused where it was.
        FallBack(item, problem, !reconnecting && (_clock?.IsPlaying ?? false), needsTool);
    }

    private void FallBack(FootageItem item, string problem, bool playing, bool needsTool = false)
    {
        IsVideoReady = false;
        Footage.IsReconnecting = false;
        Footage.Failed(item, problem, needsTool);
        DropResync();
        var (position, _) = Release();

        // With no model there is no timeline for a clock of its own to run along.
        if (_end is { } end)
        {
            Follow(new PlayheadSource.Internal(), position, playing, end);
        }

        // The timeline goes on alone only when no other Footage can play. Each one that fails is marked so,
        // so this runs out. The new one takes the position and the pause state from the clock just made.
        if (Footage.Items.Any(other => !other.IsUnavailable))
        {
            Footage.SelectDefault();
            ShowFootage(Footage.Selected!);
        }
    }

    // Makes the clock for the source and follows it.
    private void Follow(PlayheadSource source, LogTime position, bool playing, LogTime end)
    {
        var clock = _clocks.Create(source, position, end);
        clock.Speed = _viewSettings.Speed;
        clock.Changed += OnClockChanged;
        if (clock is IFootagePlayheadClock footage)
        {
            footage.Failed += OnFootageFailed;
        }
        else
        {
            SyncStatus = null;
        }

        _clock = clock;
        RefreshStepping();
        if (playing)
        {
            clock.Play();
        }

        OnClockChanged(clock, EventArgs.Empty);
    }

    // Lets go of the clock, and says where it was.
    private (LogTime Position, bool Playing) Release()
    {
        if (_clock is not { } clock)
        {
            return (LogTime.KeyStart, false);
        }

        var was = (clock.Position, clock.IsPlaying);
        // A tick already posted to the UI context finds no clock and does nothing.
        clock.Changed -= OnClockChanged;
        if (clock is IFootagePlayheadClock footage)
        {
            footage.Failed -= OnFootageFailed;
        }

        _clock = null;
        RefreshSpeedError();
        (clock as IDisposable)?.Dispose();
        RefreshStepping();
        return was;
    }

    // Frames step only along a timeline: without one the keys belong to the attach field.
    private void RefreshStepping()
    {
        CanStepFrames = Model is not null && (IsResyncing || _clock is IFootagePlayheadClock);
        RefreshSyncCommands();
    }

    private void CancelFootage()
    {
        _footageLoad?.Cancel();
        _footageLoad?.Dispose();
        _footageLoad = null;

        // A cancelled open says nothing more, so the ring it put up goes with it.
        Footage.IsResolving = false;
        Footage.IsReconnecting = false;
        IsVideoReady = false;
    }

    // With a timeline already on screen it stays, and the failure is said beside it.
    private void Fail(string message)
    {
        if (Model is null)
        {
            // A Log that is in but can't be shown is not an awaited one.
            DropResync();
            CancelFootage();
            Release();
            IsAwaitingLog = false;
            ErrorMessage = message;
        }
        else
        {
            RebuildError = message;
        }
    }

    private PartyTimeline PartyOf(RunModel model) =>
        new(model.Party, model.NearDeathAt, model.Spells, _viewSettings.HiddenSpells, FiltersByRole()) { RunLength = model.Duration };

    private EnemyRow EnemiesOf(RunModel model, Pull? expandedOn) =>
        new(model.EnemyCasts, ShowAllCasts, expandedOn, model.Spells, _viewSettings.HiddenSpells);

    // The casts the view filter leaves, and the rows for them.
    private void RefreshEnemies()
    {
        if (Model is { } model)
        {
            Enemies = EnemiesOf(model, PullToExpand());
            RefreshLayout();
        }
    }

    /// <summary>
    /// The view says how much room the timeline has, in pixels: the rows and marks grow into height to spare.
    /// </summary>
    public void FitTimeline(double width, double height)
    {
        if (_timelineRoom != (width, height))
        {
            _timelineRoom = (width, height);
            RefreshLayout();
        }
    }

    // The rows are rebuilt only when they differ: expanded, they are checked at every move of the playhead.
    private void RefreshLayout()
    {
        if (Model is not { } model)
        {
            return;
        }

        // Another Pull in view moves casts between the row and its ability rows, even when the rows stay the same.
        if (PullToExpand() is var expandOn && expandOn != Enemies.ExpandedOn)
        {
            Enemies = EnemiesOf(model, expandOn);
        }

        var header = new EnemyHeader(
            ShowAllCasts ? "All casts" : model.GameData.HasFlag(GameDataKinds.DangerFlags) ? "Dangerous only" : "Needs game data",
            _showAllCastsUnsaved ? new MarkTooltip("Couldn't save this", "It lasts until Runwind closes.") : null,
            Enemies.Abilities)
        {
            Help = EnemyHelp(model),
            AbilityRoom = IsEnemyRowExpanded ? Enemies.MostAbilitiesOfAPull : 0,
        };
        var layout = new TimelineLayout(Party.Lanes, header, LaneViewOf(model), _timelineRoom.Width, _timelineRoom.Height);
        if (!layout.Rows.SequenceEqual(Layout.Rows) || layout.MarkScale != Layout.MarkScale)
        {
            Layout = layout;
        }

        _laneMenu?.Refresh();
    }

    // Which lanes are the Tracked players' and what else the lanes' rows go by.
    private LaneView LaneViewOf(RunModel model)
    {
        var tracked = new HashSet<int>();
        var cooldowns = new Dictionary<int, ImmutableArray<CooldownRow>>();
        var unsaved = new HashSet<int>();
        for (var lane = 0; lane < Party.Lanes.Length; lane++)
        {
            var member = Party.Lanes[lane].Member;
            if (TrackedPlayers.IsTracked(_run, member))
            {
                tracked.Add(lane);
                if (member.Role == PartyRole.Tank)
                {
                    cooldowns[lane] = Party.CooldownRows(lane);
                }
            }

            if (member == _trackedUnsaved || (_laneFiltersUnsaved.Contains(member.Role) && tracked.Contains(lane)))
            {
                unsaved.Add(lane);
            }
        }

        return new LaneView(model.NearDeathAt, tracked, model.GameData)
        {
            CooldownFrom = model.CooldownFrom,
            Cooldowns = cooldowns,
            Unsaved = unsaved,
            Filters = FiltersByRole(),
        };
    }

    // What the Enemy row holds, and the filters on it now.
    private MarkTooltip EnemyHelp(RunModel model)
    {
        var shows = ShowAllCasts ? "Every cast" : "A boss's casts on its Pull, and Dangerous abilities elsewhere";
        var dangerous = !ShowAllCasts && !model.GameData.HasFlag(GameDataKinds.DangerFlags) ? "\nDangerous: it killed or nearly killed someone in this Run" : "";
        return new MarkTooltip("Enemy abilities", shows + dangerous);
    }

    private Pull? PullToExpand() => IsEnemyRowExpanded ? PullInView() : null;

    // The Pull the expanded Enemy row lists the abilities of: the one the playhead is in, while it is in view,
    // and otherwise the one that fills most of the view.
    private Pull? PullInView()
    {
        var (start, end) = (ViewStart, ViewStart + ViewSpan);
        if (Position >= start && Position <= end && Pulls.PullAt(Position, TimeSpan.Zero) is { } under)
        {
            return under;
        }

        return Pulls.Visible(start, end).MaxBy(pull => LogTime.Min(pull.End, end) - LogTime.Max(pull.Start, start));
    }

    partial void OnPositionChanged(LogTime value) => RefreshExpandedRows();

    partial void OnViewChanged(TimelineWindow value) => RefreshExpandedRows();

    partial void OnIsEnemyRowExpandedChanged(bool value) => RefreshLayout();

    private void RefreshExpandedRows()
    {
        if (IsEnemyRowExpanded)
        {
            RefreshLayout();
        }
    }

    private void OnViewFiltersChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ShowAllCasts));
        if (Model is { } model)
        {
            Party = PartyOf(model);
            RefreshEnemies();
        }
    }

    /// <summary>
    /// A click on a lane's header: its player is tracked, and the lane expands into their role's rows, or no longer is.
    /// The choice is this Run's, kept with it.
    /// </summary>
    [RelayCommand]
    private void ToggleTracked(int lane)
    {
        var member = Party.Lanes[lane].Member;
        var tracked = !TrackedPlayers.IsTracked(_run, member);
        _run = TrackedPlayers.With(_run, member, tracked);
        RefreshLayout();
        SaveTask = SaveTrackedAsync(member, tracked);
    }

    // The save outlives the screen: leaving it must not lose the choice.
    private async Task SaveTrackedAsync(RosterMember member, bool tracked)
    {
        var number = ++_trackedSaves;
        bool saved;
        try
        {
            saved = await _library.SetTrackedAsync(_run.Id, member, tracked, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The edge of the screen: whatever went wrong ends as an icon, not a crash.
            _logger.LogError(ex, "Saving the Tracked players of {RunId} failed", _run.Id);
            saved = false;
        }

        // A save writes the whole Run, so the last one's answer is the Run's.
        if (number == _trackedSaves)
        {
            _trackedUnsaved = saved ? null : member;
            if (!_disposed)
            {
                RefreshLayout();
            }
        }
    }

    [RelayCommand]
    private void ToggleEnemyRow() => IsEnemyRowExpanded = !IsEnemyRowExpanded;

    [RelayCommand]
    private void ToggleShowAllCasts() => SaveTask = SaveShowAllCastsAsync(!ShowAllCasts);

    // The save outlives the screen: leaving it must not lose the setting.
    private async Task SaveShowAllCastsAsync(bool showAllCasts)
    {
        var saved = await _viewSettings.SetShowAllCastsAsync(showAllCasts, CancellationToken.None);
        _showAllCastsUnsaved = !saved;
        if (!_disposed)
        {
            RefreshLayout();
        }
    }

    /// <summary>Hides a spell everywhere, as a right-click on one of its marks offers. A view setting, saved globally.</summary>
    [RelayCommand]
    private void HideSpell(SpellKey spell) => SaveViewSetting(_viewSettings.HideSpellAsync(spell, CancellationToken.None));

    private void OnViewSettingsChanged(object? sender, EventArgs e) => Rebuild();

    private void OnCatalogChanged(object? sender, EventArgs e) => Rebuild();

    private void OnIconArrived(object? sender, EventArgs e) => IconsArrived++;

    // The Run's icons are asked for once it has its model: the Log names them. The timeline is whole without them.
    private async Task FetchIconsAsync(RunModel model)
    {
        try
        {
            await _icons.FetchAsync(model.Icons.Values, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            // Left the screen: the icons still come into the cache.
        }
    }

    // A setting or new game data shapes the model, so the open Run is built again at once. With no Log there is none.
    private void Rebuild()
    {
        if (_load is not null && _run.Log is not null)
        {
            StartLoading();
        }
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    // The play key and button: the video's during a Resync.
    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void TogglePlay()
    {
        if (Unlinked is { } video)
        {
            video.TogglePlayCommand.Execute(null);
        }
        else
        {
            TogglePlayhead();
        }
    }

    private void TogglePlayhead()
    {
        if (_clock is null)
        {
            return;
        }

        if (_clock.IsPlaying)
        {
            _clock.Pause();
        }
        else
        {
            var clock = _clock;
            var was = clock.Position;
            MovePlayhead(clock.Play);

            // Playing from the end starts again from Key start, which is a seek.
            if (clock.Position != was)
            {
                BringViewTo(clock.Position);
            }
        }
    }

    [RelayCommand]
    private void SelectFootage(FootageItem item)
    {
        if (ShowsFootageArea && item is { IsSelected: false, IsUnavailable: false })
        {
            ShowFootage(item);
        }
    }

    // The attach block takes whatever is in its field and says why not. The replace field's button waits for a link, as the row's does.
    private bool CanRunAttach() => CanAttach && (!IsReplacingLog || AttachLink.Trim().Length > 0);

    [RelayCommand(CanExecute = nameof(CanRunAttach))]
    private async Task AttachAsync(CancellationToken cancellationToken)
    {
        // The line is up, and the field off, before the first answer comes. The download is the Run's, not
        // this screen's: it goes on if the screen is left, and its line is then on the Run's Library row.
        await _logActions.AttachAsync(_run, AttachLink, cancellationToken);

        // A Log that replaced the old one closes the field. A refusal keeps it, with the reason under it.
        if (!IsReplacingLog)
        {
            return;
        }

        if (LogStatus.ShowsFailure)
        {
            ShowsRefusal = true;
        }
        else
        {
            CloseReplaceField();
        }
    }

    // Editing the link takes the refusal of the last one away: the attach block's line, or the replace field's own.
    partial void OnAttachLinkChanged(string value)
    {
        if (_run.Log is null)
        {
            LogStatus.ClearFailure();
        }
        else
        {
            DismissRefusal();
        }
    }

    private void DismissRefusal()
    {
        if (ShowsRefusal)
        {
            ShowsRefusal = false;
            LogStatus.ClearFailure();
        }
    }

    private void OnLogStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LogStatus.IsUnderWay) or nameof(LogStatus.IsShown))
        {
            // Another action has begun: the refusal of the last link is over.
            if (LogStatus.IsUnderWay)
            {
                ShowsRefusal = false;
            }

            RefreshAttach();
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(AttachPlaceholder));
        RefreshAttach();
    }

    // The Log can arrive from here or from a download the Library started: either way, build the timeline.
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (_run.Log is not null || _library.Runs.FirstOrDefault(run => run.Id == _run.Id) is not { Log: not null } withLog)
        {
            return;
        }

        _run = withLog;
        RefreshAttach();
        if (_load is not null)
        {
            StartLoading();
        }
    }

    // A Log that replaced the one this Replay was built from, or the same one downloaded again: build the model anew.
    // The model is swapped in whole, and the playhead, the zoom and the Sync stay as they are.
    private void OnLogReplaced(object? sender, RunId id)
    {
        if (id != _run.Id || _library.Runs.FirstOrDefault(run => run.Id == id) is not { } replaced)
        {
            return;
        }

        _run = replaced;
        RefreshAttach();
        if (_load is not null)
        {
            StartLoading();
        }
    }

    private void OnRefreshStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ShowsRefreshIcon));
        OnPropertyChanged(nameof(ShowsFootageBar));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(CanRemove));
        RefreshCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    // The Run has a new Raider.IO snapshot: what was built from the old one is built again, and the Footage it added
    // joins the picker. The playhead, the zoom, the Sync and the chosen Footage stay as they are.
    private void OnRefreshed(object? sender, RunId id)
    {
        if (id != _run.Id || _library.Runs.FirstOrDefault(run => run.Id == id) is not { } refreshed)
        {
            return;
        }

        _run = refreshed;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(OutcomeText));
        OnPropertyChanged(nameof(IsOutcomeMuted));
        Footage.Update(refreshed.Footage.Where(_openFootage.CanOpen), refreshed.Summary.Roster);
        OnPropertyChanged(nameof(ShowsFootagePicker));
        OnPropertyChanged(nameof(ShowsFootageBar));
        foreach (var check in _footageStatuses.Of(refreshed).Except(_checks))
        {
            _checks.Add(check);
            check.PropertyChanged += OnFootageChecked;
        }

        // A Run that had nothing to show now does: it comes on as it would have on opening. Before the screen knows what
        // it shows, choosing it is enough.
        if (Footage.Selected is null)
        {
            Footage.SelectDefault();
            if (_canStartFootage && Footage.Selected is { IsUnavailable: false } added)
            {
                ShowFootage(added);
            }
        }

        if (_load is not null)
        {
            StartLoading();
        }
    }

    private void RefreshAttach()
    {
        OnPropertyChanged(nameof(CanAttach));
        OnPropertyChanged(nameof(ShowsLogItems));
        OnPropertyChanged(nameof(CanChangeLog));
        OnPropertyChanged(nameof(CanRemove));
        RemoveCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowsLogIcon));
        OnPropertyChanged(nameof(ShowsReplaceLine));
        AttachCommand.NotifyCanExecuteChanged();
        RedownloadLogCommand.NotifyCanExecuteChanged();
        ReplaceLogCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStepFrames))]
    private void StepFrameBack()
    {
        if (Unlinked is { } video)
        {
            video.StepBackCommand.Execute(null);
        }
        else
        {
            StepFrame(clock => clock.StepBack());
        }
    }

    [RelayCommand(CanExecute = nameof(CanStepFrames))]
    private void StepFrameForward()
    {
        if (Unlinked is { } video)
        {
            video.StepForwardCommand.Execute(null);
        }
        else
        {
            StepFrame(clock => clock.StepForward());
        }
    }

    // Stepping is for looking at the playhead, so a view that was elsewhere comes to it.
    private void StepFrame(Action<IFootagePlayheadClock> step)
    {
        if (_clock is IFootagePlayheadClock clock)
        {
            BringViewTo(clock.Position);
            step(clock);
        }
    }

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void ZoomIn() => Zoom(1 / TimelineZoom.KeyStep, ZoomAnchor);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void ZoomOut() => Zoom(TimelineZoom.KeyStep, ZoomAnchor);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void WholeRun()
    {
        if (Model is { } model)
        {
            ShowZoomed(TimelineZoom.Clamp(View with { Span = TimelineZoom.Widest(model.End) }, model.End));
        }
    }

    // The keys zoom about the playhead, or about the middle of a view that hasn't got it.
    private LogTime ZoomAnchor => View.Contains(Position) ? Position : ViewStart + (ViewSpan / 2);

    private void Zoom(double factor, LogTime anchor)
    {
        if (Model is { } model)
        {
            ShowZoomed(TimelineZoom.Zoom(View, factor, anchor, model.End));
        }
    }

    // Where the user's zooms end: shown at once, and the span kept for the next Run.
    private void ShowZoomed(TimelineWindow view)
    {
        if (Model is not { } model)
        {
            return;
        }

        var zoomed = view.Span != ViewSpan;
        // Pinning each step of an edge drag would move the edge that isn't dragged.
        View = _edgeHeldFrom is null ? _follow.Pinned(view, Position, model.End) : view;
        if (zoomed)
        {
            // The save outlives the screen: leaving it must not lose the zoom.
            SaveViewSetting(_viewSettings.SetZoomSpanAsync(view.Span, CancellationToken.None));
        }
    }

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SeekBack() => SeekBy(-SeekStep);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SeekForward() => SeekBy(SeekStep);

    // ← and → are transport keys: during a Resync they are the video's, like play and the frame steps.
    private void SeekBy(TimeSpan by)
    {
        if (Unlinked is { } video)
        {
            video.SeekBy(by);
        }
        else
        {
            StepAlong(Position + by);
        }
    }

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void PreviousSpike() => StepToSpike(Spikes.Previous, "No earlier Spike");

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void NextSpike() => StepToSpike(Spikes.Next, "No later Spike");

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void PreviousEvent() => Step(Party.Previous, "No earlier death or Near-death");

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void NextEvent() => Step(Party.Next, "No later death or Near-death");

    // A step to a Spike is a seek like any step. The death or Near-death selected stays as it was.
    private void StepToSpike(Func<LogTime, Spike?> find, string atTheEnd)
    {
        if (_clock is null)
        {
            return;
        }

        if (find(_clock.Position) is not { } spike)
        {
            Note.Show(atTheEnd);
            return;
        }

        SeekTo(SpikeTimeline.LandingOf(spike));
    }

    // A step is a seek: it leaves play or pause as it was, and the view follows.
    private void Step(Func<LogTime, PartyEvent?> find, string atTheEnd)
    {
        if (_clock is null)
        {
            return;
        }

        if (find(_clock.Position) is not { } to)
        {
            Note.Show(atTheEnd);
            return;
        }

        Selected = to;
        SeekTo(Stepping.LandingOf(to.Time));
    }

    /// <summary>Moves the playhead. A view that hasn't got it comes to it.</summary>
    public void SeekTo(LogTime time)
    {
        if (_clock is { } clock)
        {
            MovePlayhead(() => clock.Seek(time));
            BringViewTo(clock.Position);
        }
    }

    // A short seek by key: the view follows the playhead as it would a playing one.
    private void StepAlong(LogTime time)
    {
        if (_clock is { } clock && Model is { } model)
        {
            var was = clock.Position;
            MovePlayhead(() => clock.Seek(time));
            View = _follow.Stepped(View, was, clock.Position, model.End);
        }
    }

    /// <summary>Pauses the playhead, as when the screen is left for a while.</summary>
    public void Pause()
    {
        Unlinked?.Pause();
        _clock?.Pause();
    }

    /// <summary>
    /// A click on the timeline at <paramref name="time"/>: the playhead goes there, and the mark under
    /// the pointer, if there is one on <paramref name="lane"/>, is selected.
    /// </summary>
    public void Click(LogTime time, TimelineRow? row, int lane, TimeSpan tolerance)
    {
        Selected = row == TimelineRow.Lane ? Party.EventAt(lane, time, tolerance) : null;
        SeekTo(time);
    }

    /// <summary>
    /// A click on the time axis at <paramref name="time"/>. When a Spike's chip is under it, the playhead goes to the
    /// Spike's landing point and this is true. Otherwise nothing moves and this is false, for the caller to treat it as the
    /// ordinary click it is. <paramref name="chipLength"/> is how long the narrowest chip is on screen.
    /// </summary>
    public bool ClickSpikeChip(LogTime time, TimeSpan chipLength)
    {
        if (Spikes.SpikeAt(time, chipLength) is not { } spike)
        {
            return false;
        }

        SeekTo(SpikeTimeline.LandingOf(spike));
        return true;
    }

    /// <summary>Slides the view later (positive) or earlier (negative), kept inside the Run.</summary>
    public void Pan(TimeSpan by)
    {
        if (Model is { } model)
        {
            var view = TimelineZoom.Clamp(View with { Start = ViewStart + by }, model.End);
            if (view != View)
            {
                _follow.Panned();
                View = view;
            }
        }
    }

    /// <summary>
    /// A turn of the mouse wheel over the timeline, the pointer at <paramref name="at"/>. Whether it zooms
    /// there or pans is the "Mouse wheel" setting's to say. A positive delta is a turn up or left.
    /// </summary>
    public void Wheel(LogTime at, double deltaX, double deltaY, bool shift, bool ctrl)
    {
        var step = TimelineWheel.Read(deltaX, deltaY, shift, ctrl, _viewSettings.MouseWheel);
        if (step.Zooms)
        {
            Zoom(Math.Pow(WheelZoom, -step.Notches), _follow.ZoomAnchor(at, Position));
        }
        else
        {
            Pan(ViewSpan * (-step.Notches * WheelPan));
        }
    }

    /// <summary>
    /// A drag of the view window on the Run overview: the window pans, its edges zoom. A zoom keeps follow on,
    /// which takes the view back at <see cref="EndDrag"/>.
    /// </summary>
    public void DragView(OverviewDrag drag)
    {
        if (Model is { } model)
        {
            if (drag.Part is OverviewPart.StartEdge or OverviewPart.EndEdge)
            {
                _edgeHeldFrom ??= Position;
            }

            var view = TimelineZoom.Drag(drag.Part, drag.From, drag.By, model.End);
            if (view != View)
            {
                if (drag.Part == OverviewPart.Window)
                {
                    _follow.Panned();
                }

                ShowZoomed(view);
            }
        }
    }

    /// <summary>The press on the Run overview is over, however it ended.</summary>
    public void EndDrag()
    {
        if (_edgeHeldFrom is { } heldFrom && Model is { } model)
        {
            _edgeHeldFrom = null;
            View = _follow.Released(View, heldFrom, Position, model.End);
        }
    }

    /// <summary>
    /// The spells of the marks at <paramref name="time"/> on <paramref name="row"/>, which a right-click offers to hide:
    /// one, or each of a merged bar's, the most cast first. None where there is no spell's mark.
    /// </summary>
    public ImmutableArray<SpellKey> SpellsAt(TimelineRow row, TimelineViewport viewport, LogTime time, int lane = 0, string ability = "") => row switch
    {
        TimelineRow.Debuffs => SpellsOf(Party.Debuffs(lane, time - viewport.LengthOf(PressSlack), time + viewport.LengthOf(PressSlack))
            .Select(debuff => ((SpellKey?)SpellKeys.Of(debuff), 1))),
        TimelineRow.Enemy or TimelineRow.EnemyAbility or TimelineRow.Lane or TimelineRow.HealingCooldowns or TimelineRow.Defensives
            or TimelineRow.Externals or TimelineRow.Cooldown or TimelineRow.DispelsAndInterrupts or TimelineRow.Casts =>
            SpellsOfMarksAt(Layout.Of(row, lane, ability), viewport, time),
        _ => [],
    };

    /// <summary>The spell a right-click on the name of a tank's cooldown row offers to hide.</summary>
    public ImmutableArray<SpellKey> SpellsOfCooldownRow(int lane, string ability) =>
        SpellsOf(Party.Presses(lane, TimelineRow.Cooldown, ability).Select(press => ((SpellKey?)SpellKeys.Of(press), press.Casts)));

    /// <summary>The spells a right-click on the name of an Enemy ability's row offers to hide.</summary>
    public ImmutableArray<SpellKey> SpellsOfAbility(string ability) =>
        SpellsOf(Enemies.OnAbilityRow(ability).Select(cast => ((SpellKey?)SpellKeys.Of(cast), 1)));

    /// <summary>
    /// What the plot's tooltip says at <paramref name="time"/> on <paramref name="row"/>, or null for nothing.
    /// <paramref name="viewport"/> is the plot at its width, which says how much time a mark takes, and
    /// <paramref name="lane"/> which lane or ability row, and <paramref name="ability"/> which of a lane's cooldown rows.
    /// </summary>
    public MarkTooltip? HitTest(TimelineRow row, TimelineViewport viewport, LogTime time, int lane = 0, string ability = "")
    {
        // A Lust window's tag is on the Pull strip and over it.
        if (row == TimelineRow.Pulls && Lust.TagAt(time, viewport) is { } tagged)
        {
            return LustTimeline.TooltipOf(tagged);
        }

        // Its hatching is under the axis, and speaks only where nothing drawn on it does.
        return MarkTooltipAt(row, viewport, time, lane, ability)
            ?? (row != TimelineRow.Axis && Lust.WindowAt(time) is { } window ? LustTimeline.TooltipOf(window) : null);
    }

    private MarkTooltip? MarkTooltipAt(TimelineRow row, TimelineViewport viewport, LogTime time, int lane, string ability) => row switch
    {
        TimelineRow.Axis when Spikes.SpikeAt(time, viewport.LengthOf(MarkSizes.Chip)) is { } spike => SpikeTimeline.TooltipOf(spike, _viewSettings.HiddenSpells),
        TimelineRow.Pulls when Pulls.PullAt(time, viewport.LengthOf(PressSlack)) is { } pull => PullStrip.TooltipOf(pull),
        TimelineRow.Lane when Party.EventAt(lane, time, viewport.LengthOf(Layout.Reach)) is { } item => Party.TooltipOf(item),
        TimelineRow.Debuffs when Party.DebuffAt(lane, time, viewport.LengthOf(PressSlack)) is { } debuff => Party.TooltipOf(debuff, lane),
        TimelineRow.DamageTaken => Party.DamageTooltipAt(lane, time, viewport),
        TimelineRow.Mana when Party.ManaAt(lane, time) is { } mana => PartyTimeline.TooltipOf(mana, time),

        // What a lane that isn't expanded has of cooldowns, where it has no death or Near-death.
        TimelineRow.Lane or TimelineRow.HealingCooldowns or TimelineRow.Defensives or TimelineRow.Externals or TimelineRow.Enemy
            or TimelineRow.EnemyAbility or TimelineRow.Cooldown or TimelineRow.DispelsAndInterrupts or TimelineRow.Casts =>
            TooltipAt(Layout.Of(row, lane, ability), viewport, time),
        _ => null,
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _viewSettings.Changed -= OnViewSettingsChanged;
        _gameData.CatalogChanged -= OnCatalogChanged;
        _icons.Arrived -= OnIconArrived;
        _viewSettings.FiltersChanged -= OnViewFiltersChanged;
        _viewSettings.WasReset -= OnViewSettingsReset;
        _viewSettings.FollowModeChanged -= OnFollowModeChanged;
        _viewSettings.SpeedChanged -= OnSpeedChanged;
        _viewSettings.MarkLookChanged -= OnMarkLookChanged;
        _library.Changed -= OnLibraryChanged;
        _library.LogReplaced -= OnLogReplaced;
        _library.Refreshed -= OnRefreshed;
        RefreshStatus.PropertyChanged -= OnRefreshStatusChanged;
        _session.StatusChanged -= OnSessionChanged;
        LogStatus.PropertyChanged -= OnLogStatusChanged;
        foreach (var check in _checks)
        {
            check.PropertyChanged -= OnFootageChecked;
        }

        // A refusal shown in the attach block or under the replace field has been seen. A failure of a Log action on
        // a Run that has its Log stays, as the red ! on its Library row.
        if (_run.Log is null || ShowsRefusal)
        {
            LogStatus.ClearFailure();
        }
        _lifetime.Cancel();
        CancelLoad();
        Note.Dispose();
        CancelFootage();
        DropResync();
        Release();

        _lifetime.Dispose();
    }

    private void OnClockChanged(object? sender, EventArgs e)
    {
        // Before the Run has its model too: a video can be open by then.
        RefreshSpeedError();
        if (_clock is not { } clock || Model is not { } model)
        {
            return;
        }

        var was = Position;
        var played = IsPlaying || clock.IsPlaying;
        Position = clock.Position;
        IsPlaying = clock.IsPlaying;

        // A seek of the screen's own brings the view along itself.
        if (_seeking || _edgeHeldFrom is not null || Position == was)
        {
            return;
        }

        var view = _follow.Moved(View, was, Position, model.End);

        // At rest the playhead moves only by a step, and a step out of the view takes it along in every mode.
        if (!played && View.Contains(was) && !view.Contains(Position))
        {
            view = _follow.Jump(view, Position, model.End);
        }

        View = view;
    }

    private void MovePlayhead(Action move)
    {
        _seeking = true;
        try
        {
            move();
        }
        finally
        {
            _seeking = false;
        }
    }

    // A seek: a view without the playhead comes to it.
    private void BringViewTo(LogTime time)
    {
        if (Model is { } model)
        {
            View = _follow.Sought(View, time, model.End);
        }
    }
}

/// <summary>A character's page on Warcraft Logs, as the attach block links to it.</summary>
public sealed record FindLink(string Name, string Url);
