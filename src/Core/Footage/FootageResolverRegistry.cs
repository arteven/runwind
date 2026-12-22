using System.Text.Json.Nodes;
using Runwind.Core.Tools;
using static Runwind.Core.JsonFields;

namespace Runwind.Core.Footage;

/// <summary>
/// Picks the <see cref="IFootageResolver"/> for a <see cref="FootageLocator"/>, and asks it only once the
/// tools it needs are there: otherwise the answer names the one that isn't. Also knows how a locator is written
/// to and read from <c>run.json</c>: with the picking, the one place that switches on the locator type.
/// </summary>
public sealed class FootageResolverRegistry(IEnumerable<IFootageResolver> resolvers, ToolsSession tools)
{
    private readonly IFootageResolver[] _resolvers = [.. resolvers];

    /// <summary>True when some adapter resolves <paramref name="locator"/>.</summary>
    public bool Handles(FootageLocator locator) => _resolvers.Any(resolver => resolver.Handles(locator));

    /// <summary>The tools playing <paramref name="locator"/> takes: its adapter's, then the player's.</summary>
    /// <exception cref="InvalidOperationException">No adapter resolves this kind of locator.</exception>
    public IReadOnlyList<Tool> ToolsToPlay(FootageLocator locator) => [.. For(locator).ToolsFor(locator), Tool.Libmpv];

    /// <exception cref="InvalidOperationException">No adapter resolves this kind of locator.</exception>
    public async Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        var resolver = For(locator);
        if (await tools.RequireAsync(resolver.ToolsFor(locator), cancellationToken) is { } problem)
        {
            return new FootageResolution.ToolMissing(problem);
        }

        var resolution = await resolver.ResolveAsync(locator, cancellationToken);
        if (resolution is FootageResolution.ToolMissing missing)
        {
            // It was there a moment ago: what is known of it is out of date.
            await tools.CheckAsync(missing.Problem.Tool, cancellationToken);
        }

        return resolution;
    }

    /// <exception cref="InvalidOperationException">No adapter checks this kind of locator.</exception>
    public async Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        var resolver = For(locator);
        if (await tools.RequireAsync(resolver.ToolsFor(locator), cancellationToken) is { } problem)
        {
            return new FootageAvailability.ToolMissing(problem);
        }

        var availability = await resolver.CheckAsync(locator, cancellationToken);
        if (availability is FootageAvailability.ToolMissing missing)
        {
            await tools.CheckAsync(missing.Problem.Tool, cancellationToken);
        }

        return availability;
    }

    /// <summary>The locator as <c>run.json</c> keeps it.</summary>
    public static JsonObject Encode(FootageLocator locator) => locator switch
    {
        FootageLocator.Twitch twitch => new JsonObject { ["type"] = "twitch", ["videoId"] = twitch.VideoId },
        FootageLocator.YouTube youTube => new JsonObject { ["type"] = "youtube", ["videoId"] = youTube.VideoId },
        FootageLocator.Local local => new JsonObject { ["type"] = "local", ["file"] = local.FileName },
        _ => throw new InvalidOperationException($"Cannot save Footage located by {locator.GetType().Name}."),
    };

    /// <exception cref="FormatException">The locator is of an unknown type or is missing a field.</exception>
    public static FootageLocator Decode(JsonObject locator) => Str(locator, "type") switch
    {
        "twitch" => new FootageLocator.Twitch(Str(locator, "videoId")),
        "youtube" => new FootageLocator.YouTube(Str(locator, "videoId")),
        "local" => new FootageLocator.Local(Str(locator, "file")),
        var type => throw new FormatException($"unknown Footage type '{type}'"),
    };

    private IFootageResolver For(FootageLocator locator) =>
        _resolvers.FirstOrDefault(resolver => resolver.Handles(locator))
            ?? throw new InvalidOperationException($"No Footage resolver for {locator.GetType().Name}.");
}
