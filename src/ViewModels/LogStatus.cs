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
    [NotifyPropertyChangedFor(nameof(Tooltip))]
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
    [NotifyPropertyChangedFor(nameof(Tooltip))]
    public partial StatusState State { get; private set; }

    /// <summary>How much of the download is done, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Fraction { get; private set; }

    public bool IsShown => Text is not null;

    /// <summary>
    /// What the icon on a Run that has its Log says: "Re-downloading Log" or "Replacing Log" while the ring turns, and
    /// the same words as the line for the amber wait and the red failure.
    /// </summary>
    public string? Tooltip => State switch
    {
        _ when !IsShown => null,
        StatusState.Busy => _action == LogAction.Redownload ? "Re-downloading Log" : _action == LogAction.Replace ? "Replacing Log" : Text,
        _ => Text,
    };

    /// <summary>True while the Log is on its way: downloading, or waiting for points to download. Such a Log is not missing.</summary>
    public bool IsUnderWay => ShowsProgress || ShowsWait;

    public bool ShowsProgress => IsShown && State == StatusState.Busy;

    /// <summary>True while the download waits for Warcraft Logs points: an amber line with the time it resumes. It goes by itself.</summary>
    public bool ShowsWait => IsShown && State == StatusState.Warning;

    /// <summary>True when the line is a red failure.</summary>
    public bool ShowsFailure => IsShown && State == StatusState.Error;

    private LogAction _action = LogAction.Attach;

    /// <summary>
    /// A Log action starts: its line goes to the ring at once, and what comes next is worded for the action.
    /// It takes the line of an earlier attempt's failure away.
    /// </summary>
    public void Begin(LogAction action)
    {
        _action = action;
        ShowDownloading(new LogProgress(0, 0));
    }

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
        var action = _action;
        _action = LogAction.Attach;
        if (outcome is AttachLogOutcome.Attached)
        {
            Clear();
            return;
        }

        State = StatusState.Error;
        Fraction = 0;
        Text = action == LogAction.Redownload ? LogFailureText.OfRedownload(outcome) : LogFailureText.Of(outcome);
    }

    /// <summary>The action was called off: there is nothing to say about it.</summary>
    public void Cancelled()
    {
        _action = LogAction.Attach;
        Fraction = 0;
        Clear();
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

/// <summary>What is being done to a Run's Log, which words its progress and its failure.</summary>
public enum LogAction
{
    /// <summary>A Log is attached to a Run that has none.</summary>
    Attach,

    /// <summary>A pasted link takes the place of the Log the Run has.</summary>
    Replace,

    /// <summary>The Log the Run has is downloaded again.</summary>
    Redownload,
}
