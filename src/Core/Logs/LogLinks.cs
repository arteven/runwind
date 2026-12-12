using Runwind.Core.Runs;

namespace Runwind.Core.Logs;

/// <summary>Warcraft Logs' links: reads a pasted one into a <see cref="LogLocator"/>, and writes the ones the user opens.</summary>
public static class LogLinks
{
    private static readonly string[] WarcraftLogsHosts = ["warcraftlogs.com", "www.warcraftlogs.com"];

    /// <summary>
    /// Reads <c>warcraftlogs.com/reports/&lt;code&gt;</c>, with an optional <c>#fight=&lt;n&gt;</c> (or
    /// <c>?fight=&lt;n&gt;</c>). Regional subdomains (<c>en.</c>, <c>de.</c>, …) are the same site.
    /// <c>fight=last</c> and anything else that isn't a number name no fight.
    /// </summary>
    public static bool TryParse(string? text, out LogLocator.WarcraftLogs locator)
    {
        locator = null!;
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
            || !IsWarcraftLogsHost(uri.Host))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !segments[0].Equals("reports", StringComparison.OrdinalIgnoreCase) || !IsReportCode(segments[1]))
        {
            return false;
        }

        locator = new LogLocator.WarcraftLogs(segments[1], FightIn(uri.Fragment) ?? FightIn(uri.Query));
        return true;
    }

    /// <summary>The page of a character, which lists the Logs it appears in.</summary>
    public static Uri CharacterPage(RunCharacter character) => new(
        $"https://www.warcraftlogs.com/character/{Uri.EscapeDataString(character.Region)}/{Uri.EscapeDataString(character.Realm)}/{Uri.EscapeDataString(character.Name)}");

    private static bool IsWarcraftLogsHost(string host) =>
        WarcraftLogsHosts.Any(known => host.Equals(known, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + known, StringComparison.OrdinalIgnoreCase));

    // Report codes are 16 letters and digits.
    private static bool IsReportCode(string code) => code.Length is >= 8 and <= 32 && code.All(char.IsAsciiLetterOrDigit);

    // "#fight=12&type=damage-done" or "?fight=12": the first number named by a "fight" key.
    private static int? FightIn(string part)
    {
        foreach (var pair in part.TrimStart('#', '?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var halves = pair.Split('=', 2);
            if (halves.Length == 2
                && halves[0].Equals("fight", StringComparison.OrdinalIgnoreCase)
                && halves[1].Length is > 0 and <= 6
                && halves[1].All(char.IsAsciiDigit))
            {
                return int.Parse(halves[1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return null;
    }
}

/// <summary>Where the user may find a Run's Log by hand: a character's name and the page to open in the browser.</summary>
public sealed record LogSearchLink(string Name, Uri Page);
