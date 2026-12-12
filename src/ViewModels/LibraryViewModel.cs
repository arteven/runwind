using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;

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
    private readonly OpenRunWorkflow _openRun;
    private readonly AttachLogWorkflow _attachLog;
    private readonly TimeProvider _timeProvider;

    public LibraryViewModel(WarcraftLogsSession session, RunLibrary library, OpenRunWorkflow openRun, AttachLogWorkflow attachLog, TimeProvider timeProvider)
    {
        _session = session;
        _library = library;
        _openRun = openRun;
        _attachLog = attachLog;
        _timeProvider = timeProvider;
        ConnectForm = new ClientFormViewModel(session, changesSavedClient: false);
        session.StatusChanged += (_, _) => RefreshConnection();
        library.Changed += (_, _) => RefreshRuns();
        RefreshConnection();
    }

    /// <summary>Raised when the user asks for Settings (the gear).</summary>
    public event EventHandler? SettingsRequested;

    public ClientFormViewModel ConnectForm { get; }

    /// <summary>The table, newest first.</summary>
    public ObservableCollection<RunRowViewModel> Runs { get; } = [];

    public int RunCount => Runs.Count;

    public bool HasRuns => Runs.Count > 0;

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

    partial void OnLinkChanged(string value) => ErrorMessage = null;

    partial void OnLogLinkChanged(string value) => LogLinkErrorMessage = null;

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    // Concurrent: the Run is in the table as soon as Raider.IO answers, and while its Log downloads
    // another can be opened. IsOpening gates only the part that waits on Raider.IO.
    [RelayCommand(CanExecute = nameof(CanOpen), AllowConcurrentExecutions = true)]
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        var logLink = ShowsLogLinkStrip ? LogLink.Trim() : string.Empty;
        ErrorMessage = null;
        LogLinkErrorMessage = null;
        if (logLink.Length > 0 && !LogLinks.TryParse(logLink, out _))
        {
            // Refused before anything is fetched or kept.
            LogLinkErrorMessage = BadLogLinkText;
            return;
        }

        RunRecord? run;
        IsOpening = true;
        try
        {
            var outcome = await _openRun.OpenAsync(Link, cancellationToken);
            RunRecord opened;
            switch (outcome)
            {
                case OpenRunOutcome.Created created:
                    opened = created.Run;
                    run = opened;
                    break;
                case OpenRunOutcome.AlreadyInLibrary existing:
                    opened = existing.Run;

                    // A Run that has no Log yet takes the one given, so a Log that failed once can be tried again.
                    run = opened.Summary.HasLog ? null : opened;
                    break;
                default:
                    ErrorMessage = ErrorText(outcome);
                    return;
            }

            Select(opened);
            Link = string.Empty;
            LogLink = string.Empty;
        }
        finally
        {
            IsOpening = false;
        }

        if (run is not null && logLink.Length > 0 && Runs.FirstOrDefault(row => row.Id == run.Id) is { } row)
        {
            await AttachLogAsync(row, logLink, cancellationToken);
        }
    }

    private async Task AttachLogAsync(RunRowViewModel row, string link, CancellationToken cancellationToken)
    {
        row.ShowLogDownloading(new LogProgress(0, 0));
        var outcome = await _attachLog.AttachAsync(row.Run, link, new InlineProgress(row.ShowLogDownloading), cancellationToken);
        if (outcome is AttachLogOutcome.Attached)
        {
            row.ClearLogStatus();
        }
        else
        {
            row.ShowLogFailure(LogFailureText(outcome));
        }
    }

    private bool CanOpen() => CanPaste && !IsOpening && Link.Trim().Length > 0;

    private void Select(RunRecord run) => SelectedRun = Runs.FirstOrDefault(row => row.Id == run.Id);

    private void RefreshConnection()
    {
        ShowsConnectForm = _session.HasLoadedCredentials && _session.Credentials is null;
        CanPaste = _session.Credentials is not null;
    }

    // The library only grows at the top, one Run at a time, so a change either appends the new first
    // row or (at startup) rebuilds the lot.
    private void RefreshRuns()
    {
        var runs = _library.Runs;
        if (Runs.Count > 0 && runs.Count == Runs.Count && Runs.Select(row => row.Id).SequenceEqual(runs.Select(run => run.Id)))
        {
            // The same Runs, one of them changed (its Log was attached): the rows stay, with their status lines.
            for (var i = 0; i < runs.Count; i++)
            {
                Runs[i].Update(runs[i]);
            }
        }
        else if (Runs.Count > 0 && runs.Count == Runs.Count + 1 && Runs.Select(row => row.Id).SequenceEqual(runs.Skip(1).Select(run => run.Id)))
        {
            Runs.Insert(0, new RunRowViewModel(runs[0], _timeProvider));
        }
        else
        {
            Runs.Clear();
            foreach (var run in runs)
            {
                Runs.Add(new RunRowViewModel(run, _timeProvider));
            }
        }

        OnPropertyChanged(nameof(RunCount));
        OnPropertyChanged(nameof(HasRuns));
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

    private static string LogFailureText(AttachLogOutcome outcome) => outcome switch
    {
        AttachLogOutcome.BadLink => BadLogLinkText,
        AttachLogOutcome.Mismatched mismatched => $"This Log doesn't match the Run: {string.Join(", ", mismatched.Differences.Select(DifferenceText))}.",
        AttachLogOutcome.Private => "This Log is private. Make it unlisted or public on Warcraft Logs.",
        AttachLogOutcome.NotFound => "Warcraft Logs doesn't know this report. Check the link.",
        AttachLogOutcome.RateLimited => "Warcraft Logs points used up.",
        AttachLogOutcome.CredentialsRejected => "Warcraft Logs rejected the API client. Check it in Settings.",
        AttachLogOutcome.Unavailable unavailable => $"{unavailable.Reason}. Try again later.",
        AttachLogOutcome.Unreadable => "Warcraft Logs sent something Runwind can't read. Details are in the log.",
        AttachLogOutcome.NotSaved => "Couldn't save the Log to the Library. Details are in the log.",
        AttachLogOutcome.NotAttached => "Something went wrong. Details are in the log.",
        _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
    };

    private static string DifferenceText(LogDifference difference) => difference switch
    {
        LogDifference.NotMythicPlus => "not a Mythic+ run",
        LogDifference.Dungeon => "different dungeon",
        LogDifference.KeyLevel => "different key level",
        LogDifference.ClearTime => "different clear time",
        _ => throw new InvalidOperationException($"Unhandled difference {difference}"),
    };

    // Progress<T> posts to the thread that made it; this reports where the download is, which is already the UI thread.
    private sealed class InlineProgress(Action<LogProgress> report) : IProgress<LogProgress>
    {
        public void Report(LogProgress value) => report(value);
    }

    private static string Wait(TimeSpan wait) => wait.TotalSeconds switch
    {
        < 90 => $"{Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))} seconds",
        _ => $"{(int)Math.Ceiling(wait.TotalMinutes)} minutes",
    };
}
