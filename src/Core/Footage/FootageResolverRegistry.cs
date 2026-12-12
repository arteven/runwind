namespace Runwind.Core.Footage;

/// <summary>Picks the <see cref="IFootageResolver"/> for a <see cref="FootageLocator"/>.</summary>
public sealed class FootageResolverRegistry(IEnumerable<IFootageResolver> resolvers)
{
    private readonly IFootageResolver[] _resolvers = [.. resolvers];

    /// <summary>True when some adapter resolves <paramref name="locator"/>.</summary>
    public bool Handles(FootageLocator locator) => _resolvers.Any(resolver => resolver.Handles(locator));

    /// <exception cref="InvalidOperationException">No adapter resolves this kind of locator.</exception>
    public Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken) =>
        (_resolvers.FirstOrDefault(resolver => resolver.Handles(locator))
            ?? throw new InvalidOperationException($"No Footage resolver for {locator.GetType().Name}."))
        .ResolveAsync(locator, cancellationToken);
}
