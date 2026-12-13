using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;

namespace Runwind.Sources.Footage;

/// <summary>Resolves Twitch Footage with yt-dlp: one stream with picture and sound.</summary>
public sealed class YtDlpTwitchResolver(
    IToolPrograms tools,
    IProcessRunner processes,
    TimeProvider timeProvider,
    ILogger<YtDlpTwitchResolver> logger) : YtDlpFootageResolver(tools, processes, timeProvider, logger)
{
    protected override string Platform => "Twitch";

    // The best single stream with picture and sound.
    protected override string Format => "b";

    public override bool Handles(FootageLocator locator) => locator is FootageLocator.Twitch;

    protected override (string Id, string? Page) VideoOf(FootageLocator locator)
    {
        var id = ((FootageLocator.Twitch)locator).VideoId;
        // Twitch writes a video's id with or without a "v" before the number.
        var number = id.StartsWith('v') ? id[1..] : id;
        return (id, number.Length > 0 && number.All(char.IsAsciiDigit) ? $"https://www.twitch.tv/videos/{number}" : null);
    }

    protected override (string Reason, bool AboutTheVideo)? Explain(string message)
    {
        if (message.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return ("the video was removed", true);
        }

        if (message.Contains("subscriber", StringComparison.OrdinalIgnoreCase))
        {
            return ("the video is for subscribers only", true);
        }

        if (message.Contains("private video", StringComparison.OrdinalIgnoreCase))
        {
            return ("the video is private", true);
        }

        return null;
    }
}
