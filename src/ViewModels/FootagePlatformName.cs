using Runwind.Core.Footage;

namespace Runwind.ViewModels;

/// <summary>What a screen calls a Footage's platform: the Library and the Replay say the same.</summary>
internal static class FootagePlatformName
{
    public static string Of(FootagePlatform platform) => platform switch
    {
        FootagePlatform.Twitch => "Twitch",
        FootagePlatform.YouTube => "YouTube",
        FootagePlatform.Local => "Recorded",
        _ => throw new InvalidOperationException($"Unhandled platform {platform}"),
    };
}
