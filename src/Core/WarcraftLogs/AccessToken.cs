namespace Runwind.Core.WarcraftLogs;

/// <summary>A Warcraft Logs access token. Held in memory only and never written anywhere.</summary>
public sealed record AccessToken(string Value)
{
    public override string ToString() => "AccessToken { *** }";
}
