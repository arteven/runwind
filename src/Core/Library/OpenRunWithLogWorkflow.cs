using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>
/// "Open a Run, with its Log": checks the Log link first, opens the Run from its link and, when a
/// Log link was given and the Run has no Log yet, attaches the Log it names. Reports through
/// <c>progress</c> the moment the Run is in the Library (the Log may take a while after that) and
/// how far the Log's download is. A failed Log never undoes the Run.
/// </summary>
public sealed class OpenRunWithLogWorkflow(OpenRunWorkflow openRun, AttachLogWorkflow attachLog)
{
    /// <param name="runLink">The text typed for the Run.</param>
    /// <param name="logLink">The text typed for the Log, or null / empty to open the Run alone.</param>
    /// <param name="logIsUnderWay">True for a Run whose Log is already on its way: only one Log action runs for a Run at a time, so none is started.</param>
    public async Task<OpenRunWithLogOutcome> OpenAsync(string runLink, string? logLink, Func<RunId, bool> logIsUnderWay, IProgress<OpenRunWithLogProgress>? progress, CancellationToken cancellationToken)
    {
        var wantsLog = !string.IsNullOrWhiteSpace(logLink);
        if (wantsLog && !LogLinks.TryParse(logLink, out _))
        {
            // Refused before anything is fetched or kept.
            return new OpenRunWithLogOutcome.BadLogLink();
        }

        RunRecord run;
        var wasInLibrary = false;
        var attachesLog = wantsLog;
        switch (await openRun.OpenAsync(runLink, cancellationToken))
        {
            case OpenRunOutcome.Created created:
                run = created.Run;
                break;
            case OpenRunOutcome.AlreadyInLibrary existing:
                run = existing.Run;
                wasInLibrary = true;

                // A Run that has no Log yet takes the one given, so a Log that failed once can be tried again.
                attachesLog = wantsLog && !run.Summary.HasLog;
                break;
            case var refused:
                return new OpenRunWithLogOutcome.RunRefused(refused);
        }

        progress?.Report(new OpenRunWithLogProgress.RunOpened(run));
        if (!attachesLog || logIsUnderWay(run.Id))
        {
            return new OpenRunWithLogOutcome.Opened(run, null, wasInLibrary);
        }

        progress?.Report(new OpenRunWithLogProgress.LogDownloading(run, new LogProgress(0, 0)));
        var logProgress = new InlineProgress(value => progress?.Report(new OpenRunWithLogProgress.LogDownloading(run, value)));
        return new OpenRunWithLogOutcome.Opened(run, await attachLog.AttachAsync(run, logLink!.Trim(), logProgress, cancellationToken), wasInLibrary);
    }

    // Progress<T> posts to the thread that made it; the caller's progress already runs where it should.
    private sealed class InlineProgress(Action<LogProgress> report) : IProgress<LogProgress>
    {
        public void Report(LogProgress value) => report(value);
    }
}

/// <summary>What opening a Run with a Log came to. A closed type.</summary>
public abstract record OpenRunWithLogOutcome
{
    private OpenRunWithLogOutcome() { }

    /// <summary>The Log link is not a link to a Log. Nothing was opened.</summary>
    public sealed record BadLogLink : OpenRunWithLogOutcome;

    /// <summary>The Run did not open. <paramref name="Outcome"/> says why.</summary>
    public sealed record RunRefused(OpenRunOutcome Outcome) : OpenRunWithLogOutcome;

    /// <summary>
    /// The Run is in the Library. <paramref name="Log"/> is what attaching its Log came to, or null when
    /// none was tried. <paramref name="WasInLibrary"/> is true when the link named a Run the Library already had.
    /// </summary>
    public sealed record Opened(RunRecord Run, AttachLogOutcome? Log, bool WasInLibrary = false) : OpenRunWithLogOutcome;
}

/// <summary>What happens while a Run opens with its Log. A closed type.</summary>
public abstract record OpenRunWithLogProgress
{
    private OpenRunWithLogProgress() { }

    /// <summary>The Run is in the Library; its Log, if any, comes next.</summary>
    public sealed record RunOpened(RunRecord Run) : OpenRunWithLogProgress;

    /// <summary>The Log of <paramref name="Run"/> is downloading, <paramref name="Progress"/> of the way.</summary>
    public sealed record LogDownloading(RunRecord Run, LogProgress Progress) : OpenRunWithLogProgress;
}
