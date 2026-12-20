using System.Text.Json.Nodes;
using static Runwind.Core.JsonFields;

namespace Runwind.Core.Runs;

/// <summary>
/// Picks the adapter that fetches a <see cref="RunOrigin"/>, and says how an origin is written to and read from
/// <c>run.json</c>. Reading a Run's facts is <see cref="RunFactsReaderRegistry"/>'s.
/// </summary>
public sealed class RunOriginRegistry(IEnumerable<IRunOriginSource> sources)
{
    private readonly IRunOriginSource[] _sources = [.. sources];

    /// <exception cref="InvalidOperationException">No adapter handles this kind of origin.</exception>
    public IRunOriginSource SourceFor(RunOrigin origin) =>
        _sources.FirstOrDefault(source => source.Handles(origin))
        ?? throw new InvalidOperationException($"No Run origin adapter for {origin.GetType().Name} ({origin}).");

    /// <summary>True when an adapter fetches Runs of this origin: a recorded Run has none.</summary>
    public bool CanFetch(RunOrigin origin) => _sources.Any(source => source.Handles(origin));

    /// <summary>The origin as <c>run.json</c> keeps it.</summary>
    public static JsonObject Encode(RunOrigin origin) => origin switch
    {
        RunOrigin.RaiderIo raiderIo => new JsonObject { ["type"] = "raiderio", ["season"] = raiderIo.Season, ["id"] = raiderIo.Id },
        RunOrigin.Recorded recorded => new JsonObject { ["type"] = "recorded", ["id"] = recorded.Id.Value },
        _ => throw new InvalidOperationException($"Cannot save a Run of origin {origin.GetType().Name}."),
    };

    /// <exception cref="FormatException">The origin is of an unknown type or is missing a field.</exception>
    public static RunOrigin Decode(JsonObject origin) => Str(origin, "type") switch
    {
        "raiderio" => new RunOrigin.RaiderIo(Str(origin, "season"), Long(origin, "id")),
        "recorded" => new RunOrigin.Recorded(RunId.TryParse(Str(origin, "id"), out var id) ? id : throw new FormatException("a recorded origin with a bad Run id")),
        var type => throw new FormatException($"unknown origin type '{type}'"),
    };
}
