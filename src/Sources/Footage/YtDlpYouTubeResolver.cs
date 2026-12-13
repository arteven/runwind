using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;

namespace Runwind.Sources.Footage;

/// <summary>
/// Resolves YouTube Footage with yt-dlp, which needs Deno for it: the picture at most 1080p and the
/// original sound beside it, as two streams.
/// </summary>
public sealed class YtDlpYouTubeResolver(
    IToolPrograms tools,
    IProcessRunner processes,
    TimeProvider timeProvider,
    ILogger<YtDlpYouTubeResolver> logger) : YtDlpFootageResolver(tools, processes, timeProvider, logger)
{
    // What YouTube says, what it comes to, and whether that is about the video. The first that matches counts:
    // YouTube turning requests away, or asking for a captcha, can say "Video unavailable" too.
    private static readonly (string Says, string Reason, bool AboutTheVideo)[] Messages =
    [
        ("try again later", "YouTube is turning requests away for now", false),
        ("not a bot", "YouTube asks for a sign-in to show this is not a bot", false),
        ("captcha", "YouTube asks for a captcha before playback", false),
        ("private video", "the video is private", true),
        ("video is private", "the video is private", true),
        ("members-only", "the video is for members only", true),
        ("join this channel", "the video is for members only", true),
        ("confirm your age", "the video is age-restricted", true),
        ("in your country", "the video is not available in your country", true),
        ("video is unavailable", "the video was removed", true),
        ("video unavailable", "the video was removed", true),
        ("has been removed", "the video was removed", true),
        ("no longer available", "the video was removed", true),
    ];

    protected override string Platform => "YouTube";

    // H.264, then VP9, then anything, each at most 1080p. yt-dlp gives the original sound a language preference
    // of 10, above a dub's; a video with one track has none. The last choice is one stream with both.
    protected override string Format =>
        "(bv[height<=1080][vcodec^=avc1]/bv[height<=1080][vcodec~='^vp0?9']/bv[height<=1080])"
        + "+(ba[language_preference>=10]/ba)/b[height<=1080]";

    protected override bool NeedsDeno => true;

    public override bool Handles(FootageLocator locator) => locator is FootageLocator.YouTube;

    protected override (string Id, string? Page) VideoOf(FootageLocator locator)
    {
        var id = ((FootageLocator.YouTube)locator).VideoId;
        var isId = id.Length > 0 && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
        return (id, isId ? $"https://www.youtube.com/watch?v={id}" : null);
    }

    protected override (string Reason, bool AboutTheVideo)? Explain(string message)
    {
        foreach (var (says, reason, aboutTheVideo) in Messages)
        {
            if (message.Contains(says, StringComparison.OrdinalIgnoreCase))
            {
                return (reason, aboutTheVideo);
            }
        }

        return null;
    }
}
