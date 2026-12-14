namespace Runwind.Core.Runs;

/// <summary>Turns what the user pasted into a <see cref="RunOrigin"/>.</summary>
public static class RunLinks
{
    private static readonly string[] RaiderIoHosts = ["raiderio.com", "www.raiderio.com", "raider.io", "www.raider.io"];
    private const string RaiderIoPrefix = "mythic-plus-runs";

    /// <summary>
    /// Reads a Raider.IO run link: <c>raiderio.com/mythic-plus-runs/&lt;season&gt;/&lt;id&gt;-…</c>. The
    /// old <c>raider.io</c> host is the same page (it redirects), so it is read the same way
    /// without a request. A missing scheme, a trailing slug, a query and a fragment are all fine.
    /// </summary>
    public static bool TryParse(string? text, out RunOrigin origin)
    {
        origin = null!;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return false;
        }

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "https://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !RaiderIoHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3 || !segments[0].Equals(RaiderIoPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var season = segments[1].ToLowerInvariant();
        if (!IsSeasonSlug(season))
        {
            return false;
        }

        // "<id>-<level>-<dungeon-slug>", or just "<id>".
        var idText = segments[2].Split('-', 2)[0];
        if (idText.Length == 0 || idText.Length > 12 || !idText.All(char.IsAsciiDigit) || !long.TryParse(idText, out var id) || id <= 0)
        {
            return false;
        }

        origin = new RunOrigin.RaiderIo(season, id);
        return true;
    }

    private static bool IsSeasonSlug(string season) =>
        season.Length > 0 && season.Length <= 40 && char.IsAsciiLetterOrDigit(season[0]) && season.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
}
