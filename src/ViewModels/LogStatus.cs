using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// Where one Run's Log is on its way in: downloading, waiting for Warcraft Logs points, or failed to
/// attach. A Run has one of these (<see cref="LogStatuses"/>), shown on its Library row and in its
/// Replay's attach block, so that both say the same wherever the Log was asked for.
/// </summary>
public sealed partial class LogStatus(TimeProvider timeProvider) : ObservableObject
{
    /// <summary>The line's words, or null when there is no line. Only a download in progress or a failure has one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    [NotifyPropertyChangedFor(nameof(IsUnderWay))]
    [NotifyPropertyChangedFor(nameof(ShowsProgress))]
    [NotifyPropertyChangedFor(nameof(ShowsWait))]
    [NotifyPropertyChangedFor(nameof(ShowsFailure))]
    public partial string? Text { get; private set; }

    /// <summary>
    /// <see cref="StatusState.Busy"/> (the ring) while downloading, <see cref="StatusState.Warning"/> (the amber clock)
    /// while it waits for Warcraft Logs points, <see cref="StatusState.Error"/> when the Log failed to attach.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnderWay))]
    [NotifyPropertyChangedFor(nameof(ShowsProgress))]
    [NotifyPropertyChangedFor(nameof(ShowsWait))]
    [NotifyPropertyChangedFor(nameof(ShowsFailure))]
    public partial StatusState State { get; private set; }

    /// <summary>How much of the download is done, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Fraction { get; private set; }

    public bool IsShown => Text is not null;

    /// <summary>True while the Log is on its way: downloading, or waiting for points to download. Such a Log is not missing.</summary>
    public bool IsUnderWay => ShowsProgress || ShowsWait;

    public bool ShowsProgress => IsShown && State == StatusState.Busy;

    /// <summary>True while the download waits for Warcraft Logs points: an amber line with the time it resumes. It goes by itself.</summary>
    public bool ShowsWait => IsShown && State == StatusState.Warning;

    /// <summary>True when the line is a red failure.</summary>
    public bool ShowsFailure => IsShown && State == StatusState.Error;

    /// <summary>The Log is downloading: the ring, how far it is and a short line. While it waits for Warcraft Logs points: the amber clock and the time it resumes.</summary>
    public void ShowDownloading(LogProgress progress)
    {
        Fraction = progress.Total == 0 ? 0 : (double)progress.Done / progress.Total;
        if (progress.ResumesAt is { } resumesAt)
        {
            State = StatusState.Warning;
            Text = ClockText.PointsUsedUp(resumesAt, timeProvider);
            return;
        }

        State = StatusState.Busy;
        Text = progress.Done == 0 ? "Downloading Log…" : $"Downloading {Math.Min(progress.Done + 1, progress.Total)} of {progress.Total}…";
    }

    /// <summary>What attaching came to: nothing to say once the Log is in, else a red line with the reason.</summary>
    public void Show(AttachLogOutcome outcome)
    {
        if (outcome is AttachLogOutcome.Attached)
        {
            Clear();
            return;
        }

        State = StatusState.Error;
        Fraction = 0;
        Text = LogFailureText.Of(outcome);
    }

    /// <summary>A failure has been seen, so its line goes. A download in progress stays.</summary>
    public void ClearFailure()
    {
        if (ShowsFailure)
        {
            Clear();
        }
    }

    private void Clear() => Text = null;
}

/// <summary>Every Run's <see cref="LogStatus"/>, for as long as the app runs. Nothing of it is saved.</summary>
public sealed class LogStatuses(TimeProvider timeProvider)
{
    private readonly Dictionary<RunId, LogStatus> _statuses = [];

    public LogStatus Of(RunId run)
    {
        if (!_statuses.TryGetValue(run, out var status))
        {
            _statuses[run] = status = new LogStatus(timeProvider);
        }

        return status;
    }
}
