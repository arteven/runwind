using System.Text;

namespace Runwind.Core.WarcraftLogs;

/// <summary>The user's own Warcraft Logs API client.</summary>
/// <remarks>The secret never shows in <see cref="object.ToString"/>, so it can't reach a log by accident.</remarks>
public sealed record WarcraftLogsCredentials(string ClientId, string ClientSecret)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ClientId = ***, ClientSecret = ***");
        return true;
    }
}
