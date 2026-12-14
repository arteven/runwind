using System.Text.Json.Nodes;
using static Runwind.Core.JsonFields;

namespace Runwind.Core.Runs;

/// <summary>
/// Picks the adapter for a <see cref="RunOrigin"/>, the parser that reads what it fetched, and how
/// an origin is written to and read from <c>run.json</c>. The one place that switches on the origin type.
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

    /// <summary>The origin as <c>run.json</c> keeps it.</summary>
    public static JsonObject Encode(RunOrigin origin) => origin switch
    {
        RunOrigin.RaiderIo raiderIo => new JsonObject { ["type"] = "raiderio", ["season"] = raiderIo.Season, ["id"] = raiderIo.Id },
        _ => throw new InvalidOperationException($"Cannot save a Run of origin {origin.GetType().Name}."),
    };

    /// <exception cref="FormatException">The origin is of an unknown type or is missing a field.</exception>
    public static RunOrigin Decode(JsonObject origin) => Str(origin, "type") switch
    {
        "raiderio" => new RunOrigin.RaiderIo(Str(origin, "season"), Long(origin, "id")),
        var type => throw new FormatException($"unknown origin type '{type}'"),
    };
}
