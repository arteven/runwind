using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Replay screen of one Run: the run header, the timeline and the play bar. It builds the
/// <see cref="RunModel"/> off the UI thread (a ring shows if that takes more than about 300 ms) and
/// swaps it in whole, then follows the playhead clock. It has no Footage yet, so the internal clock
/// drives it. A new Near-death threshold builds the model again and swaps it, leaving the playhead,
/// the view and whether it is playing as they were.
/// </summary>
public sealed partial class ReplayViewModel : ObservableObject, IDisposable
{
    /// <summary>How much of the Run the view shows when it opens.</summary>
    public static readonly TimeSpan DefaultSpan = TimeSpan.FromMinutes(3);

    /// <summary>How far ← and → move the playhead.</summary>
    public static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    /// <summary>How long a build may take before the loading ring shows.</summary>
    public static readonly TimeSpan LoadingRingDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>How long a rebuild may take before the ring shows over the timeline it will replace.</summary>
    public static readonly TimeSpan RebuildRingDelay = TimeSpan.FromSeconds(1);

    private readonly RunRecord _run;
    private readonly LoadReplayWorkflow _workflow;
    private readonly PlayheadClockRegistry _clocks;
    private readonly ViewSettingsSession _viewSettings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReplayViewModel> _logger;
    private readonly CancellationTokenSource _lifetime = new();
    private IPlayheadClock? _clock;
    private CancellationTokenSource? _load;
    private bool _disposed;

    public ReplayViewModel(RunRecord run, LoadReplayWorkflow workflow, PlayheadClockRegistry clocks, ViewSettingsSession viewSettings, TimeProvider timeProvider, ILogger<ReplayViewModel> logger)
    {
        _run = run;
        _workflow = workflow;
        _clocks = clocks;
        _viewSettings = viewSettings;
        _timeProvider = timeProvider;
        _logger = logger;
        Note = new FadingNote(timeProvider);
        viewSettings.Changed += OnViewSettingsChanged;

        var summary = run.Summary;
        Title = $"{summary.Dungeon} +{summary.Level}";
        Subtitle = $"{summary.Region} · {TimeZoneInfo.ConvertTime(summary.CompletedAt, timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture)} · Clear {(int)summary.ClearTime.TotalMinutes}:{summary.ClearTime.Seconds:00}";
        ResultText = summary.Result switch
        {
            RunResult.Timed => "Timed",
            RunResult.Depleted => "Depleted",
            _ => throw new InvalidOperationException($"Unhandled result {summary.Result.GetType().Name}"),
        };
        IsDepleted = summary.Result is RunResult.Depleted;
        Position = LogTime.KeyStart;
        ViewStart = LogTime.KeyStart;
        LoadTask = Task.CompletedTask;
    }

    /// <summary>Raised when the user presses the back arrow.</summary>
    public event EventHandler? BackRequested;

    /// <summary>"Den of Nalorakk +24".</summary>
    public string Title { get; }

    /// <summary>"US · Dec 5 · Clear 28:27".</summary>
    public string Subtitle { get; }

    /// <summary>"Timed" or "Depleted".</summary>
    public string ResultText { get; }

    public bool IsDepleted { get; }

    /// <summary>The Run's model, once built. Replaced whole, never changed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTimeline))]
    [NotifyPropertyChangedFor(nameof(DurationText))]
    [NotifyCanExecuteChangedFor(nameof(TogglePlayCommand))]
    [NotifyCanExecuteChangedFor(nameof(SeekBackCommand))]
    [NotifyCanExecuteChangedFor(nameof(SeekForwardCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousEventCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextEventCommand))]
    public partial RunModel? Model { get; private set; }

    /// <summary>The Pull strip's queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial PullStrip Pulls { get; private set; } = PullStrip.Empty;

    /// <summary>The party lanes' queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial PartyTimeline Party { get; private set; } = PartyTimeline.Empty;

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

    /// <summary>The load that <see cref="StartLoading"/> began; completed when the model is in or the load has failed.</summary>
    public Task LoadTask { get; private set; }

    /// <summary>Where the playhead is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    public partial LogTime Position { get; private set; }

    /// <summary>"10:02.4".</summary>
    public string PositionText => ReplayTime.Clock(Position);

    /// <summary>"/ 27:56", or empty before the model is built.</summary>
    public string DurationText => Model is { } model ? $"/ {ReplayTime.Total(model.Duration)}" : string.Empty;

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    /// <summary>The left edge of the view.</summary>
    [ObservableProperty]
    public partial LogTime ViewStart { get; private set; }

    /// <summary>How much of the Run the view shows. Fixed for now: zoom comes later.</summary>
    public TimeSpan ViewSpan { get; } = DefaultSpan;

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

        CancelLoad();
        _load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        LoadTask = LoadAsync(_load.Token);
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
            var load = _workflow.LoadAsync(_run, _viewSettings.NearDeathAt, cancellationToken);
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
                break;
            case ReplayLoadOutcome.NoLog:
                Fail("This Run has no Log yet.");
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
        var first = _clock is null;
        if (first)
        {
            // There is no Footage yet, so the internal clock drives the Replay.
            var clock = _clocks.Create(new PlayheadSource.Internal(), LogTime.KeyStart, model.End);
            clock.Changed += OnClockChanged;
            _clock = clock;
        }

        Pulls = new PullStrip(model.Pulls);
        Party = new PartyTimeline(model.Party, model.NearDeathAt);
        Layout = new TimelineLayout(Party.Lanes);
        if (Selected is { } selected && !Party.Contains(selected))
        {
            Selected = null;
        }

        if (first)
        {
            Position = _clock!.Position;
            ViewStart = ClampViewStart(LogTime.KeyStart, model);
        }

        ErrorMessage = null;
        RebuildError = null;
        Model = model;
    }

    // With a timeline already on screen it stays, and the failure is said beside it.
    private void Fail(string message)
    {
        if (Model is null)
        {
            ErrorMessage = message;
        }
        else
        {
            RebuildError = message;
        }
    }

    private void OnViewSettingsChanged(object? sender, EventArgs e)
    {
        // Every setting here shapes the model, so the open Run is built again at once.
        if (_load is not null)
        {
            StartLoading();
        }
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void TogglePlay()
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
            _clock.Play();
        }
    }

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SeekBack() => SeekTo(Position - SeekStep);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SeekForward() => SeekTo(Position + SeekStep);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void PreviousEvent() => Step(Party.Previous, "No earlier death or Near-death");

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void NextEvent() => Step(Party.Next, "No later death or Near-death");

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

    /// <summary>Moves the playhead. The view follows it.</summary>
    public void SeekTo(LogTime time) => _clock?.Seek(time);

    /// <summary>Pauses the playhead, as when the screen is left for a while.</summary>
    public void Pause() => _clock?.Pause();

    /// <summary>
    /// A click on the timeline at <paramref name="time"/>: the playhead goes there, and the mark under
    /// the pointer, if there is one on <paramref name="lane"/>, is selected.
    /// </summary>
    public void Click(LogTime time, TimelineRow? row, int lane, TimeSpan tolerance)
    {
        Selected = row == TimelineRow.Lane ? Party.EventAt(lane, time, tolerance) : null;
        SeekTo(time);
    }

    /// <summary>Slides the view later (positive) or earlier (negative), kept inside the Run.</summary>
    public void Pan(TimeSpan by)
    {
        if (Model is { } model)
        {
            ViewStart = ClampViewStart(ViewStart + by, model);
        }
    }

    /// <summary>What the plot's tooltip says at <paramref name="time"/> on <paramref name="row"/>, or null for nothing.</summary>
    public MarkTooltip? HitTest(TimelineRow row, LogTime time, TimeSpan tolerance, int lane = 0) => row switch
    {
        TimelineRow.Pulls when Pulls.PullAt(time, tolerance) is { } pull => PullStrip.TooltipOf(pull),
        TimelineRow.Lane when Party.EventAt(lane, time, tolerance) is { } item => Party.TooltipOf(item),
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
        _lifetime.Cancel();
        CancelLoad();
        Note.Dispose();
        if (_clock is { } clock)
        {
            // A tick already posted to the UI context finds no clock and does nothing.
            clock.Changed -= OnClockChanged;
            _clock = null;
            (clock as IDisposable)?.Dispose();
        }

        _lifetime.Dispose();
    }

    private void OnClockChanged(object? sender, EventArgs e)
    {
        if (_clock is not { } clock || Model is not { } model)
        {
            return;
        }

        Position = clock.Position;
        IsPlaying = clock.IsPlaying;
        ViewStart = Follow(Position, model);
    }

    // Page by page: when the playhead runs past an edge, the view moves a whole span the way it went, so it is never out of view.
    private LogTime Follow(LogTime playhead, RunModel model)
    {
        var start = ViewStart;
        var end = start + ViewSpan;
        if (playhead > end)
        {
            var pages = (long)Math.Ceiling((playhead - end).TotalMilliseconds / ViewSpan.TotalMilliseconds);
            return ClampViewStart(start + TimeSpan.FromTicks(ViewSpan.Ticks * pages), model);
        }

        if (playhead < start)
        {
            var pages = (long)Math.Ceiling((start - playhead).TotalMilliseconds / ViewSpan.TotalMilliseconds);
            return ClampViewStart(start - TimeSpan.FromTicks(ViewSpan.Ticks * pages), model);
        }

        return start;
    }

    private LogTime ClampViewStart(LogTime start, RunModel model) =>
        start.Clamp(LogTime.Zero, LogTime.Max(LogTime.Zero, model.End - ViewSpan));
}
