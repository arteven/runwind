using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

/// <summary>
/// Where one Run's "Refresh from Raider.IO" is: running, waiting for Raider.IO to take requests again, or failed.
/// A Run has one of these (<see cref="RefreshStatuses"/>), shown in the Footage column of its Library row and at the
/// end of its Replay's Footage bar.
/// </summary>
public sealed partial class RefreshStatus(TimeProvider timeProvider) : ObservableObject
{
    public const string RunningText = "Refreshing from Raider.IO";

    /// <summary>What the icon's tooltip says, or null when there is no icon.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    [NotifyPropertyChangedFor(nameof(IsUnderWay))]
    public partial string? Tooltip { get; private set; }

    /// <summary>
    /// <see cref="StatusState.Busy"/> (the ring) while it runs, <see cref="StatusState.Warning"/> (the amber clock) while it
    /// waits for Raider.IO, <see cref="StatusState.Error"/> when it failed.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnderWay))]
    public partial StatusState State { get; private set; }

    public bool IsShown => Tooltip is not null;

    public bool IsUnderWay => IsShown && State is StatusState.Busy or StatusState.Warning;

    /// <summary>A refresh starts: the ring at once, in place of an earlier attempt's failure.</summary>
    public void Begin()
    {
        State = StatusState.Busy;
        Tooltip = RunningText;
    }

    /// <summary>The amber clock and when it carries on while Raider.IO is limiting requests; the ring again with null.</summary>
    public void Waiting(DateTimeOffset? resumesAt)
    {
        if (resumesAt is not { } resumes)
        {
            Begin();
            return;
        }

        State = StatusState.Warning;
        Tooltip = $"Raider.IO is limiting requests · resumes {ClockText.Of(resumes, timeProvider)}";
    }

    /// <summary>What the refresh came to: nothing to say once it is in, else the red ! with the reason.</summary>
    public void Show(RefreshRunOutcome outcome)
    {
        if (outcome is RefreshRunOutcome.Refreshed)
        {
            Clear();
            return;
        }

        State = StatusState.Error;
        Tooltip = RefreshFailureText.Of(outcome);
    }

    public void Clear() => Tooltip = null;
}

/// <summary>Every Run's <see cref="RefreshStatus"/>, for as long as the app runs. Nothing of it is saved.</summary>
public sealed class RefreshStatuses(TimeProvider timeProvider)
{
    private readonly Dictionary<RunId, RefreshStatus> _statuses = [];

    public RefreshStatus Of(RunId run)
    {
        if (!_statuses.TryGetValue(run, out var status))
        {
            _statuses[run] = status = new RefreshStatus(timeProvider);
        }

        return status;
    }
}
