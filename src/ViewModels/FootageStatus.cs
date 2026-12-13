using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.Tools;

namespace Runwind.ViewModels;

/// <summary>
/// Where one Footage's availability check is: under way, or what it found. A Footage has one of these
/// (<see cref="FootageStatuses"/>), shown under its Run's Library row and followed by its Replay.
/// </summary>
public sealed partial class FootageStatus : ObservableObject
{
    internal FootageStatus(RunFootage footage, IReadOnlyList<Tool> tools, ICommand setPathCommand)
    {
        Tools = tools;
        SetPathCommand = setPathCommand;
        Locator = footage.Locator;
        Platform = footage.Platform.ToString();
        Name = $"{footage.Pov} · {Platform}";
    }

    internal FootageLocator Locator { get; }

    /// <summary>What playing it takes.</summary>
    internal IReadOnlyList<Tool> Tools { get; }

    /// <summary>"Set path": to Settings → Tools.</summary>
    public ICommand SetPathCommand { get; }

    public string Platform { get; }

    /// <summary>"Healer1 · Twitch".</summary>
    public string Name { get; }

    /// <summary>True while a check is under way. <see cref="Availability"/> is in by the time this turns false.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsProblem))]
    [NotifyPropertyChangedFor(nameof(ShowsToolProblem))]
    public partial bool IsChecking { get; private set; }

    /// <summary>What the last check found; null before the first answer.</summary>
    public FootageAvailability? Availability { get; private set; }

    /// <summary>The tool that stands in the way of playing it, or null.</summary>
    internal ToolProblem? ToolProblem { get; private set; }

    /// <summary>
    /// Why the Footage can't play, one line; null when nothing says it can't. A video that is gone says so
    /// whatever tool is missing, as no tool brings it back; otherwise the tool is what there is to do something about.
    /// </summary>
    public string? Problem => Availability switch
    {
        FootageAvailability.Gone => VideoProblem,
        _ => ToolProblem is { } tool ? ToolText.Problem(tool) : VideoProblem,
    };

    /// <summary>What the last check found wrong, apart from the tools there are now.</summary>
    internal string? VideoProblem => Availability is null ? null : FootageProblemText.Of(Platform, Availability);

    private bool IsAboutATool => Availability is not FootageAvailability.Gone && (ToolProblem is not null || Availability is FootageAvailability.ToolMissing);

    /// <summary>True once a check has answered that the video can't play, or couldn't find out.</summary>
    public bool ShowsProblem => !IsChecking && Problem is not null && !IsAboutATool;

    /// <summary>True when a missing or too old tool is what stands in the way: "Set path" is offered.</summary>
    public bool ShowsToolProblem => !IsChecking && Problem is not null && IsAboutATool;

    /// <summary>The check under way, or the last one.</summary>
    public Task Check { get; private set; } = Task.CompletedTask;

    /// <summary>Takes the problem the tools have now.</summary>
    internal void Show(ToolProblem? problem)
    {
        if (problem == ToolProblem)
        {
            return;
        }

        ToolProblem = problem;
        OnProblemChanged();
    }

    private void OnProblemChanged()
    {
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(ShowsProblem));
        OnPropertyChanged(nameof(ShowsToolProblem));
    }

    internal void Follow(Func<Task<FootageAvailability>> check)
    {
        // Before the check starts: a check that answers from the call itself must find itself under way.
        IsChecking = true;
        Check = AnswerAsync(check());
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

        OnProblemChanged();
        IsChecking = false;
    }
}

/// <summary>
/// Every Footage's <see cref="FootageStatus"/>, for as long as the app runs. Nothing here is saved:
/// the workflow keeps the answers that last. A tool that comes or goes shows on each at once, and
/// Footage that was waiting for one is checked then.
/// </summary>
public sealed partial class FootageStatuses : IDisposable
{
    private readonly CheckFootageWorkflow _workflow;
    private readonly ToolsSession _tools;
    private readonly Dictionary<(RunId, FootageLocator), (FootageStatus Status, RunFootage Footage)> _statuses = [];
    private readonly CancellationTokenSource _lifetime = new();

    public FootageStatuses(CheckFootageWorkflow workflow, ToolsSession tools)
    {
        _workflow = workflow;
        _tools = tools;
        tools.Changed += OnToolsChanged;
    }

    /// <summary>Raised when "Set path" is chosen on Footage that lacks a tool.</summary>
    public event EventHandler? SetPathRequested;

    /// <summary>The statuses of the Run's Footage that Runwind can check.</summary>
    public IReadOnlyList<FootageStatus> Of(RunRecord run) => [.. run.Footage.Where(_workflow.CanCheck).Select(footage => Of(run.Id, footage)).Distinct()];

    /// <summary>
    /// The Run is being opened: checks each of its Footage in the background, joining a check already
    /// under way. Returns at once.
    /// </summary>
    public void Check(RunRecord run) => Check(run.Id, run.Footage);

    /// <summary>The same for some of a Run's Footage, as what a refresh has just added.</summary>
    public void Check(RunId run, IEnumerable<RunFootage> footage)
    {
        foreach (var item in footage.Where(_workflow.CanCheck))
        {
            Check(run, item, Of(run, item));
        }
    }

    public void Dispose()
    {
        _tools.Changed -= OnToolsChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    [RelayCommand]
    private void SetPath() => SetPathRequested?.Invoke(this, EventArgs.Empty);

    private void Check(RunId run, RunFootage footage, FootageStatus status)
    {
        if (!status.IsChecking)
        {
            status.Follow(() => _workflow.CheckAsync(run, footage, _lifetime.Token));
        }
    }

    private void OnToolsChanged(object? sender, EventArgs e)
    {
        foreach (var ((run, _), (status, footage)) in _statuses.ToArray())
        {
            var waited = status.ToolProblem is not null || status.Availability is FootageAvailability.ToolMissing;
            status.Show(_tools.FirstProblem(status.Tools));
            if (waited && status.ToolProblem is null)
            {
                Check(run, footage, status);
            }
        }
    }

    private FootageStatus Of(RunId run, RunFootage footage)
    {
        if (!_statuses.TryGetValue((run, footage.Locator), out var entry))
        {
            var status = new FootageStatus(footage, _workflow.ToolsToPlay(footage), SetPathCommand);
            status.Show(_tools.FirstProblem(status.Tools));
            _statuses[(run, footage.Locator)] = entry = (status, footage);
        }

        return entry.Status;
    }
}
