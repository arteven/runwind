using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.WarcraftLogs;

namespace Runwind.ViewModels;

/// <summary>
/// Home: the Runs the user has opened, newest first, and the bar to open another from a Raider.IO
/// link. Until a Warcraft Logs client is saved the paste field is off and the Connect Warcraft
/// Logs form shows.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    public const string ConnectFirstPlaceholder = "Connect Warcraft Logs first";
    public const string PastePlaceholder = "Paste a Raider.IO run link";

    private readonly WarcraftLogsSession _session;
    private readonly RunLibrary _library;
    private readonly OpenRunWorkflow _openRun;
    private readonly TimeProvider _timeProvider;
    private List<RunRowViewModel> _rows = [];

    public LibraryViewModel(WarcraftLogsSession session, RunLibrary library, OpenRunWorkflow openRun, TimeProvider timeProvider)
    {
        _session = session;
        _library = library;
        _openRun = openRun;
        _timeProvider = timeProvider;
        ConnectForm = new ClientFormViewModel(session, changesSavedClient: false);
        session.StatusChanged += (_, _) => RefreshConnection();
        library.Changed += (_, _) => RefreshRuns();
        RefreshConnection();
    }

    /// <summary>Raised when the user asks for Settings (the gear).</summary>
    public event EventHandler? SettingsRequested;

    public ClientFormViewModel ConnectForm { get; }

    /// <summary>The table, newest first: the Runs that match <see cref="Filter"/>.</summary>
    public ObservableCollection<RunRowViewModel> Runs { get; } = [];

    /// <summary>The count in the title: the Runs shown.</summary>
    public int RunCount => Runs.Count;

    /// <summary>True when the Library holds any Run at all, shown or not: the table and the filter are there.</summary>
    public bool HasLibraryRuns => _rows.Count > 0;

    /// <summary>True when a filter hides every Run: the table says so instead of showing rows.</summary>
    public bool ShowsNoMatch => HasLibraryRuns && Runs.Count == 0;

    public string NoMatchText => $"No Run matches “{Filter.Trim()}”.";

    /// <summary>What is in the filter field. Not saved: a new session starts with every Run.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = string.Empty;

    /// <summary>
    /// True once the saved client has been read and there is none. While it is still being read
    /// nothing shows, so a returning user never sees the form flash.
    /// </summary>
    [ObservableProperty]
    public partial bool ShowsConnectForm { get; private set; }

    /// <summary>True once a Warcraft Logs client is saved: only then can a Run be opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Placeholder))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial bool CanPaste { get; private set; }

    public string Placeholder => CanPaste ? PastePlaceholder : ConnectFirstPlaceholder;

    /// <summary>What is in the paste field.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial string Link { get; set; } = string.Empty;

    /// <summary>The one red line under the bar, or null.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>A red line when the Library folder could not be read, or null. Separate from <see cref="ErrorMessage"/>, which typing clears.</summary>
    [ObservableProperty]
    public partial string? LoadErrorMessage { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial bool IsOpening { get; private set; }

    /// <summary>The row the last opened Run is on, or the Run a repeated link names.</summary>
    [ObservableProperty]
    public partial RunRowViewModel? SelectedRun { get; set; }

    /// <summary>Reads the Library from disk. The app calls this once, at startup. A folder that can't be read shows <see cref="LoadErrorMessage"/> and never throws.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await _library.LoadAsync(cancellationToken);
        LoadErrorMessage = _library.LoadFailed ? "Couldn't read the Library folder, so no Runs are shown. Details are in the log." : null;
    }

    partial void OnLinkChanged(string value) => ErrorMessage = null;

    partial void OnFilterChanged(string value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(NoMatchText));
    }

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        IsOpening = true;
        ErrorMessage = null;
        try
        {
            var outcome = await _openRun.OpenAsync(Link, cancellationToken);
            switch (outcome)
            {
                case OpenRunOutcome.Created created:
                    Select(created.Run);
                    Link = string.Empty;
                    break;
                case OpenRunOutcome.AlreadyInLibrary existing:
                    Select(existing.Run);
                    Link = string.Empty;
                    break;
                default:
                    ErrorMessage = ErrorText(outcome);
                    break;
            }
        }
        finally
        {
            IsOpening = false;
        }
    }

    private bool CanOpen() => CanPaste && !IsOpening && Link.Trim().Length > 0;

    private void Select(RunRecord run)
    {
        // A Run the filter hides would be opened out of sight: show everything instead.
        if (!Runs.Any(row => row.Id == run.Id))
        {
            Filter = string.Empty;
        }

        SelectedRun = Runs.FirstOrDefault(row => row.Id == run.Id);
    }

    private void RefreshConnection()
    {
        ShowsConnectForm = _session.HasLoadedCredentials && _session.Credentials is null;
        CanPaste = _session.Credentials is not null;
    }

    // Rows are kept per Run, so a change to the Library leaves the others (and the selection) alone.
    private void RefreshRuns()
    {
        var existing = _rows.ToDictionary(row => row.Id);
        _rows = [.. _library.Runs.Select(run => existing.GetValueOrDefault(run.Id) ?? new RunRowViewModel(run, _timeProvider))];
        ApplyFilter();
    }

    // Brings Runs to the rows the filter lets through, in Library order, one insert or remove at a time.
    private void ApplyFilter()
    {
        var terms = Filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var wanted = terms.Length == 0 ? _rows : _rows.Where(row => row.Matches(terms)).ToList();

        for (var i = Runs.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Runs[i]))
            {
                Runs.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i >= Runs.Count || !ReferenceEquals(Runs[i], wanted[i]))
            {
                Runs.Insert(i, wanted[i]);
            }
        }

        OnPropertyChanged(nameof(RunCount));
        OnPropertyChanged(nameof(HasLibraryRuns));
        OnPropertyChanged(nameof(ShowsNoMatch));
    }

    private static string ErrorText(OpenRunOutcome outcome) => outcome switch
    {
        OpenRunOutcome.BadLink => "That isn't a Raider.IO run link. It should look like raider.io/mythic-plus-runs/…",
        OpenRunOutcome.UnknownRun => "Raider.IO doesn't know this run. Check the link.",
        OpenRunOutcome.NetworkError => "Can't reach Raider.IO. Check your connection and try again.",
        OpenRunOutcome.RateLimited { RetryAfter: { } wait } => $"Raider.IO is limiting requests. Try again in {Wait(wait)}.",
        OpenRunOutcome.RateLimited => "Raider.IO is limiting requests. Try again in a minute.",
        OpenRunOutcome.UnreadableResponse => "Raider.IO sent something Runwind can't read. Details are in the log.",
        OpenRunOutcome.NotSaved => "Couldn't save the Run to the Library. Details are in the log.",
        OpenRunOutcome.NotOpened => "Something went wrong. Details are in the log.",
        _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
    };

    private static string Wait(TimeSpan wait) => wait.TotalSeconds switch
    {
        < 90 => $"{Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))} seconds",
        _ => $"{(int)Math.Ceiling(wait.TotalMinutes)} minutes",
    };
}
