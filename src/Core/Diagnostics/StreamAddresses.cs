using System.Text.RegularExpressions;

namespace Runwind.Core.Diagnostics;

/// <summary>Makes text another program wrote safe to log or show: streams are signed, so a full address never leaves.</summary>
public static partial class StreamAddresses
{
    /// <summary>Cuts every web address in <paramref name="text"/> down to its host.</summary>
    public static string Redact(string text) =>
        Address().Replace(text, match => $"{match.Groups["scheme"].Value}://{match.Groups["host"].Value}/…");

    [GeneratedRegex(@"(?<scheme>https?|rtmps?|rtsp)://(?<host>[^/\s?#""']+)[^\s""']*", RegexOptions.IgnoreCase)]
    private static partial Regex Address();
}
