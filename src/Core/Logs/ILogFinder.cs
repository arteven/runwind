namespace Runwind.Core.Logs;

/// <summary>
/// Finds the <see cref="LogLocator"/> of a Run's Log from what the user gave. Today that is a
/// pasted link; finding a Log from the Run's roster is another adapter.
/// </summary>
public interface ILogFinder
{
    bool Handles(LogSearch search);

    Task<LogFindResult> FindAsync(LogSearch search, CancellationToken cancellationToken);
}

/// <summary>What to find a Log from. A closed type.</summary>
public abstract record LogSearch
{
    private LogSearch() { }

    /// <summary>A link the user pasted.</summary>
    public sealed record PastedLink(string Text) : LogSearch;
}

/// <summary>What a finder came up with.</summary>
public abstract record LogFindResult
{
    private LogFindResult() { }

    public sealed record Found(LogLocator Locator) : LogFindResult;

    /// <summary>The search holds no Log: a pasted text that isn't a link to one.</summary>
    public sealed record NotFound : LogFindResult;
}

/// <summary>The finder for <see cref="LogSearch.PastedLink"/>: reads the link, no I/O.</summary>
public sealed class PastedLinkLogFinder : ILogFinder
{
    public bool Handles(LogSearch search) => search is LogSearch.PastedLink;

    public Task<LogFindResult> FindAsync(LogSearch search, CancellationToken cancellationToken)
    {
        var pasted = (LogSearch.PastedLink)search;
        LogFindResult result = LogLinks.TryParse(pasted.Text, out var locator) ? new LogFindResult.Found(locator) : new LogFindResult.NotFound();
        return Task.FromResult(result);
    }
}
