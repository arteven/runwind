namespace Runwind.Core.Logs;

/// <summary>Picks the <see cref="ILogParser"/> for a <see cref="LogLocator"/>.</summary>
public sealed class LogParserRegistry(IEnumerable<ILogParser> parsers)
{
    private readonly ILogParser[] _parsers = [.. parsers];

    /// <exception cref="InvalidOperationException">No adapter reads this kind of Log.</exception>
    public ILogParser ParserFor(LogLocator locator) =>
        _parsers.FirstOrDefault(parser => parser.Handles(locator))
        ?? throw new InvalidOperationException($"No Log parser for {locator.GetType().Name} ({locator}).");
}
