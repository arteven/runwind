namespace Runwind.Core.Runs;

/// <summary>
/// Picks the adapter for a <see cref="RunOrigin"/> and the parser that reads what it fetched.
/// The one place that switches on the origin type.
/// </summary>
public sealed class RunOriginRegistry(IEnumerable<IRunOriginSource> sources)
{
    private readonly IRunOriginSource[] _sources = [.. sources];

    /// <exception cref="InvalidOperationException">No adapter handles this kind of origin.</exception>
    public IRunOriginSource SourceFor(RunOrigin origin) =>
        _sources.FirstOrDefault(source => source.Handles(origin))
        ?? throw new InvalidOperationException($"No Run origin adapter for {origin.GetType().Name} ({origin}).");

    public RunFactsResult Parse(RunOrigin origin, ReadOnlyMemory<byte> body) => origin switch
    {
        RunOrigin.RaiderIo raiderIo => RaiderIoRunParser.Parse(raiderIo, body),
        _ => throw new InvalidOperationException($"No Run origin parser for {origin.GetType().Name} ({origin})."),
    };
}
