using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.ViewModels;

/// <summary>
/// Where one Footage's availability check is: under way, or what it found. A Footage has one of these
/// (<see cref="FootageStatuses"/>), shown under its Run's Library row and followed by its Replay.
/// </summary>
public sealed partial class FootageStatus : ObservableObject
{
    internal FootageStatus(RunFootage footage)
    {
        Locator = footage.Locator;
        Platform = footage.Platform.ToString();
        Name = $"{footage.Pov} · {Platform}";
    }

    internal FootageLocator Locator { get; }

    public string Platform { get; }

    /// <summary>"Healer1 · Twitch".</summary>
    public string Name { get; }

    /// <summary>True while a check is under way. <see cref="Availability"/> is in by the time this turns false.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsProblem))]
    public partial bool IsChecking { get; private set; }

    /// <summary>What the last check found; null before the first answer.</summary>
    public FootageAvailability? Availability { get; private set; }

    /// <summary>Why the Footage can't play, one line for a tooltip; null when the last check found nothing wrong.</summary>
    public string? Problem => Availability is null ? null : FootageProblemText.Of(Platform, Availability);

    /// <summary>True once a check has answered that the Footage can't play.</summary>
    public bool ShowsProblem => !IsChecking && Problem is not null;

    /// <summary>The check under way, or the last one.</summary>
    public Task Check { get; private set; } = Task.CompletedTask;

    internal void Follow(Task<FootageAvailability> check)
    {
        IsChecking = true;
        Check = AnswerAsync(check);
    }

    private async Task AnswerAsync(Task<FootageAvailability> check)
    {
        try
        {
            Availability = await check;
        }
        catch (OperationCanceledException)
        {
            // Runwind is closing: nobody is left to tell.
            return;
        }

        OnPropertyChanged(nameof(Problem));
        IsChecking = false;
    }
}

/// <summary>
/// Every Footage's <see cref="FootageStatus"/>, for as long as the app runs. Nothing here is saved:
/// the workflow keeps the answers that last.
/// </summary>
public sealed class FootageStatuses(CheckFootageWorkflow workflow) : IDisposable
{
    private readonly Dictionary<(RunId, FootageLocator), FootageStatus> _statuses = [];
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>The statuses of the Run's Footage that Runwind can check.</summary>
    public IReadOnlyList<FootageStatus> Of(RunRecord run) => [.. run.Footage.Where(workflow.CanCheck).Select(footage => Of(run.Id, footage)).Distinct()];

    /// <summary>
    /// The Run is being opened: checks each of its Footage in the background, joining a check already
    /// under way. Returns at once.
    /// </summary>
    public void Check(RunRecord run)
    {
        foreach (var footage in run.Footage.Where(workflow.CanCheck))
        {
            var status = Of(run.Id, footage);
            if (!status.IsChecking)
            {
                status.Follow(workflow.CheckAsync(run.Id, footage, _lifetime.Token));
            }
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private FootageStatus Of(RunId run, RunFootage footage)
    {
        if (!_statuses.TryGetValue((run, footage.Locator), out var status))
        {
            _statuses[(run, footage.Locator)] = status = new FootageStatus(footage);
        }

        return status;
    }
}
