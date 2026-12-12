using System.Text.RegularExpressions;

namespace Runwind.Playback.Mpv;

/// <summary>Makes mpv's own log text safe to write to Runwind's log.</summary>
internal static partial class MpvLogText
{
    /// <summary>
    /// Cuts every web address down to its host. Streams are signed, so the full address (its path and
    /// query) never reaches the log, and mpv often quotes it.
    /// </summary>
    internal static string RedactAddresses(string text) =>
        Address().Replace(text, match => $"{match.Groups["scheme"].Value}://{match.Groups["host"].Value}/…");

    [GeneratedRegex(@"(?<scheme>https?|rtmps?|rtsp)://(?<host>[^/\s?#""']+)[^\s""']*", RegexOptions.IgnoreCase)]
    private static partial Regex Address();
}
