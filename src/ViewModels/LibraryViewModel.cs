using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Recording;

namespace Runwind.ViewModels;

/// <summary>
/// Home: the Runs the user has opened, newest first, and the bar to open another from a Raider.IO
/// link. Once a link is typed, a strip takes the Warcraft Logs link too, and the Log is attached to
/// the new Run. Until a Warcraft Logs client is saved the paste field is off and the Connect
/// Warcraft Logs form shows.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    public const string ConnectFirstPlaceholder = "Connect Warcraft Logs first";
    public const string PastePlaceholder = "Paste a Raider.IO run link";
    public const string LogLinkPlaceholder = "warcraftlogs.com report link (optional)";
    public const string BadLogLinkText = "That isn't a Warcraft Logs report link. It should look like warcraftlogs.com/reports/…";

    private readonly WarcraftLogsSession _session;
    private readonly RunLibrary _library;
    private readonly OpenRunWithLogWorkflow _openRun;
    private readonly LogStatuses _logStatuses;
    private readonly LogActions _logActions;
    private readonly FootageStatuses _footageStatuses;
    private readonly RefreshStatuses _refreshStatuses;
    private readonly RefreshActions _refreshActions;
    private readonly YourCharacters _yourCharacters;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LibraryViewModel> _logger;
    private List<RunRowViewModel> _rows = [];
    private CancellationTokenSource _openings = new();

    public LibraryViewModel(WarcraftLogsSession session, RunLibrary library, OpenRunWithLogWorkflow openRun, LogStatuses logStatuses, LogActions logActions, FootageStatuses footageStatuses, RefreshStatuses refreshStatuses, RefreshActions refreshActions, YourCharacters yourCharacters, RecordingSettingsViewModel recording, RecordingNowViewModel activeRecording, TimeProvider timeProvider, ILogger<LibraryViewModel> logger)
    {
        Recording = recording;
        ActiveRecording = activeRecording;
        activeRecording.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RecordingNowViewModel.IsRecording))
            {
                OnPropertyChanged(nameof(ShowsTable));
            }
        };
        _logger = logger;
        _session = session;
        _library = library;
        _openRun = openRun;
        _logStatuses = logStatuses;
        _logActions = logActions;
        _footageStatuses = footageStatuses;
        _refreshStatuses = refreshStatuses;
        _refreshActions = refreshActions;
        _yourCharacters = yourCharacters;
        _timeProvider = timeProvider;
        ConnectForm = new ClientFormViewModel(session, changesSavedClient: false);
        session.StatusChanged += (_, _) => RefreshConnection();
        library.Changed += (_, _) => RefreshRuns();
        yourCharacters.Changed += (_, _) => _rows.ForEach(row => row.YourCharactersChanged());
        RefreshConnection();
    }

    /// <summary>Raised when the user asks for Settings (the gear).</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Raised with the Run when the user opens its Replay: Open on a row, or a pasted link to a Run the Library already has.</summary>
    public event EventHandler<RunRecord>? ReplayRequested;

    /// <summary>Raised with the Run when the user chooses Remove from Library on its row.</summary>
    public event EventHandler<RunRecord>? RemoveRequested;

    /// <summary>The recording row that tops the table while a key records.</summary>
    public RecordingNowViewModel ActiveRecording { get; }

    /// <summary>The Auto-record switch on the bar.</summary>
    public RecordingSettingsViewModel Recording { get; }

    public ClientFormViewModel ConnectForm { get; }

    /// <summary>The table, newest first: the Runs that match <see cref="Filter"/>.</summary>
    public ObservableCollection<RunRowViewModel> Runs { get; } = [];

    /// <summary>The count in the title: the Runs shown.</summary>
    public int RunCount => Runs.Count;

    /// <summary>True when the Library holds any Run at all, shown or not: the table and the filter are there.</summary>
    public bool HasLibraryRuns => _rows.Count > 0;

    /// <summary>True when the table is drawn: the Library holds a Run, or a key records and its row tops an otherwise empty table.</summary>
    public bool ShowsTable => HasLibraryRuns || ActiveRecording.IsRecording;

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
    [NotifyPropertyChangedFor(nameof(ShowsLogLinkStrip))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial bool CanPaste { get; private set; }

    public string Placeholder => CanPaste ? PastePlaceholder : ConnectFirstPlaceholder;

    /// <summary>What is in the paste field.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogLinkStrip))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial string Link { get; set; } = string.Empty;

    /// <summary>What is in the Warcraft Logs link field of the strip under the bar.</summary>
    [ObservableProperty]
    public partial string LogLink { get; set; } = string.Empty;

    /// <summary>True once a Raider.IO link is typed: the strip for the optional Warcraft Logs link shows. An error under the bar hides it until the link is edited.</summary>
    public bool ShowsLogLinkStrip => CanPaste && ErrorMessage is null && RunLinks.TryParse(Link, out _);

    /// <summary>The red line under the Warcraft Logs link field, or null.</summary>
    [ObservableProperty]
    public partial string? LogLinkErrorMessage { get; private set; }

    /// <summary>The one red line under the bar, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLogLinkStrip))]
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

    /// <summary>Another screen is taking the Library's place: the Footage lines under Runs being opened go, and aren't kept.</summary>
    public void DismissOpeningLines()
    {
        foreach (var row in _rows)
        {
            row.DismissOpening();
        }
    }

    /// <summary>Stops every opening still under way: a Run that is in stays, and its Log download ends without a word.</summary>
    public void CancelOpenings()
    {
        var openings = _openings;
        _openings = new();
        openings.Cancel();
        openings.Dispose();
    }

    partial void OnLinkChanged(string value) => ErrorMessage = null;

    partial void OnLogLinkChanged(string value) => LogLinkErrorMessage = null;

    partial void OnFilterChanged(string value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(NoMatchText));
    }

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    // Concurrent: the Run is in the table as soon as Raider.IO answers, and while its Log downloads
    // another can be opened. IsOpening gates only the part that waits on Raider.IO. The command takes no
    // token: the toolkit cancels a command's token on its next execution, which would end the download.
    [RelayCommand(CanExecute = nameof(CanOpen), AllowConcurrentExecutions = true)]
    private async Task OpenAsync()
    {
        var cancellationToken = _openings.Token;
        var logLink = ShowsLogLinkStrip ? LogLink : null;
        ErrorMessage = null;
        LogLinkErrorMessage = null;
        IsOpening = true;
        RunRecord? opening = null;
        var downloading = false;
        try
        {
            var outcome = await _openRun.OpenAsync(Link, logLink, run => _logStatuses.Of(run).IsUnderWay, new InlineProgress<OpenRunWithLogProgress>(progress =>
            {
                opening = (progress as OpenRunWithLogProgress.RunOpened)?.Run ?? opening;
                downloading |= progress is OpenRunWithLogProgress.LogDownloading;
                Show(progress);
            }), cancellationToken);
            switch (outcome)
            {
                case OpenRunWithLogOutcome.BadLogLink:
                    LogLinkErrorMessage = BadLogLinkText;
                    break;
                case OpenRunWithLogOutcome.RunRefused refused:
                    ErrorMessage = ErrorText(refused.Outcome);
                    break;
                case OpenRunWithLogOutcome.Opened opened:
                    if (RowOf(opened.Run) is { } row)
                    {
                        if (opened.Log is { } log)
                        {
                            row.LogStatus.Show(log);
                        }

                        // A link to a Run that is already here opens it, unless the Log given with it just
                        // failed (the reason is on its row) or one is still on its way.
                        if (opened.WasInLibrary && opened.Log is null or AttachLogOutcome.Attached && row.CanOpenReplay)
                        {
                            OpenReplay(row.Run);
                        }
                    }

                    break;
            }
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation(ex, "Opening a Run was cancelled");

            // Only a download this opening started is its to clear.
            if (downloading)
            {
                _logStatuses.Of(opening!.Id).Cancelled();
            }
        }
        finally
        {
            // Once the Run is in, the gate was already opened for the next one; it is not this call's to close again.
            if (opening is null)
            {
                IsOpening = false;
            }
        }
    }

    private void Show(OpenRunWithLogProgress progress)
    {
        switch (progress)
        {
            case OpenRunWithLogProgress.RunOpened opened:
                ShowRow(opened.Run);
                SelectedRun = RowOf(opened.Run);

                // Its Footage is checked beside the Log, a line each. Nothing waits for that.
                SelectedRun?.ShowOpening(_footageStatuses.Of(opened.Run));
                _footageStatuses.Check(opened.Run);
                Link = string.Empty;
                LogLink = string.Empty;

                // The Log, if any, takes longer: the next Run may open while it downloads.
                IsOpening = false;
                break;
            case OpenRunWithLogProgress.LogDownloading downloading:
                _logStatuses.Of(downloading.Run.Id).ShowDownloading(downloading.Progress);
                break;
        }
    }

    // Every Run's row, shown or filtered out: a Log's status line must be on its row when the filter lifts.
    private RunRowViewModel? RowOf(RunRecord run) => _rows.FirstOrDefault(row => row.Id == run.Id);

    // A Run the filter hides would be opened out of sight: show everything instead.
    private void ShowRow(RunRecord run)
    {
        if (!Runs.Any(row => row.Id == run.Id))
        {
            Filter = string.Empty;
        }
    }

    private void OpenReplay(RunRecord run) => ReplayRequested?.Invoke(this, run);

    private void AskToRemove(RunRecord run) => RemoveRequested?.Invoke(this, run);

    private bool CanOpen() => CanPaste && !IsOpening && Link.Trim().Length > 0;

    private void RefreshConnection()
    {
        ShowsConnectForm = _session.HasLoadedCredentials && _session.Credentials is null;
        CanPaste = _session.Credentials is not null;
    }

    // Rows are kept per Run, so a change to the Library leaves the others (and the selection) alone.
    private void RefreshRuns()
    {
        var existing = _rows.ToDictionary(row => row.Id);
        _rows = [.. _library.Runs.Select(run => Refresh(existing.GetValueOrDefault(run.Id), run))];

        // A Run that was removed takes its row with it, and whatever the row was still listening to.
        foreach (var gone in existing.Values.Except(_rows))
        {
            gone.DismissOpening();
            if (SelectedRun == gone)
            {
                SelectedRun = null;
            }
        }

        ApplyFilter();
    }

    // The same Run with a change (its Log was attached) keeps its row and status line.
    private RunRowViewModel Refresh(RunRowViewModel? row, RunRecord run)
    {
        if (row is null)
        {
            return new RunRowViewModel(run, _library, _logStatuses.Of(run.Id), _logActions, _refreshStatuses.Of(run.Id), _refreshActions, _yourCharacters, _timeProvider, OpenReplay, AskToRemove);
        }

        row.Update(run);
        return row;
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
        OnPropertyChanged(nameof(ShowsTable));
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
