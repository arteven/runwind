using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// The Replay screen of one Run: the run header, the timeline and the play bar. It builds the
/// <see cref="RunModel"/> off the UI thread (a ring shows if that takes more than about 300 ms) and
/// swaps it in whole, then follows the playhead clock. This ticket's Replay has the Pull strip and no
/// Footage, so the internal clock drives it.
/// </summary>
public sealed partial class ReplayViewModel : ObservableObject, IDisposable
{
    /// <summary>How much of the Run the view shows when it opens.</summary>
    public static readonly TimeSpan DefaultSpan = TimeSpan.FromMinutes(3);

    /// <summary>How far ← and → move the playhead.</summary>
    public static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    /// <summary>How long a build may take before the loading ring shows.</summary>
    public static readonly TimeSpan LoadingRingDelay = TimeSpan.FromMilliseconds(300);

    private readonly RunRecord _run;
    private readonly LoadReplayWorkflow _workflow;
    private readonly PlayheadClockRegistry _clocks;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ReplayViewModel> _logger;
    private readonly CancellationTokenSource _lifetime = new();
    private IPlayheadClock? _clock;
    private bool _disposed;

    public ReplayViewModel(RunRecord run, LoadReplayWorkflow workflow, PlayheadClockRegistry clocks, TimeProvider timeProvider, ILogger<ReplayViewModel> logger)
    {
        _run = run;
        _workflow = workflow;
        _clocks = clocks;
        _timeProvider = timeProvider;
        _logger = logger;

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
    public partial RunModel? Model { get; private set; }

    /// <summary>The Pull strip's queries over <see cref="Model"/>.</summary>
    [ObservableProperty]
    public partial PullStrip Pulls { get; private set; } = PullStrip.Empty;

    /// <summary>True while the build has run longer than <see cref="LoadingRingDelay"/>: the teal ring shows where the timeline will be.</summary>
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

    /// <summary>Starts building the model. Returns at once; <see cref="LoadTask"/> is the work.</summary>
    public void StartLoading() => LoadTask = LoadAsync(_lifetime.Token);

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var load = _workflow.LoadAsync(_run, cancellationToken);
            using var ringDelay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var delay = Task.Delay(LoadingRingDelay, _timeProvider, ringDelay.Token);
            if (await Task.WhenAny(load, delay) == delay && !load.IsCompleted)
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
                IsLoading = false;
            }

            // The build can finish after the screen was left (a started build isn't stopped): then there is nothing to show.
            cancellationToken.ThrowIfCancellationRequested();
            Show(outcome);
        }
        catch (OperationCanceledException)
        {
            // Left the screen before it finished: nothing to show.
            _logger.LogDebug("Loading the Replay of {RunId} was cancelled", _run.Id);
        }
        catch (Exception ex)
        {
            // The edge of the screen: whatever went wrong ends as a message, not a crash.
            _logger.LogError(ex, "Showing the Replay of {RunId} failed", _run.Id);
            ErrorMessage = "Something went wrong opening this Run. Details are in the log.";
        }
    }

    private void Show(ReplayLoadOutcome outcome)
    {
        switch (outcome)
        {
            case ReplayLoadOutcome.Loaded loaded:
                // This ticket's Replay has no Footage, so the internal clock drives it.
                var clock = _clocks.Create(new PlayheadSource.Internal(), LogTime.KeyStart, loaded.Model.End);
                clock.Changed += OnClockChanged;
                _clock = clock;

                // The model goes in whole, with the clock that plays it.
                Pulls = new PullStrip(loaded.Model.Pulls);
                Position = clock.Position;
                ViewStart = ClampViewStart(LogTime.KeyStart, loaded.Model);
                Model = loaded.Model;
                break;
            case ReplayLoadOutcome.NoLog:
                ErrorMessage = "This Run has no Log yet.";
                break;
            case ReplayLoadOutcome.Unreadable:
                ErrorMessage = "Runwind can't read this Run's Log. Details are in the log.";
                break;
            default:
                ErrorMessage = "Something went wrong opening this Run. Details are in the log.";
                break;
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

    /// <summary>Moves the playhead. The view follows it.</summary>
    public void SeekTo(LogTime time) => _clock?.Seek(time);

    /// <summary>Slides the view later (positive) or earlier (negative), kept inside the Run.</summary>
    public void Pan(TimeSpan by)
    {
        if (Model is { } model)
        {
            ViewStart = ClampViewStart(ViewStart + by, model);
        }
    }

    /// <summary>What the plot's tooltip says at <paramref name="time"/> on <paramref name="row"/>, or null for nothing.</summary>
    public MarkTooltip? HitTest(TimelineRow row, LogTime time, TimeSpan tolerance) => row switch
    {
        TimelineRow.Pulls when Pulls.PullAt(time, tolerance) is { } pull => PullStrip.TooltipOf(pull),
        _ => null,
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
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
