using Runwind.Core.Footage;
using Runwind.Core.Tools;

namespace Runwind.Testing;

/// <summary>
/// A Footage resolver that runs no program: every Twitch video resolves to a made-up signed stream,
/// and every YouTube video to one for the picture and one for the sound,
/// unless a test says otherwise (<see cref="Set"/>), and <see cref="Gate"/> holds it mid-resolve.
/// A check finds what a resolve would (an unplayable video is gone) unless <see cref="SetCheck"/> says
/// otherwise, and <see cref="CheckGate"/> holds it.
/// </summary>
public sealed class ScriptedFootageResolver : IFootageResolver
{
    private readonly Dictionary<FootageLocator, FootageResolution> _answers = [];
    private readonly Dictionary<FootageLocator, FootageAvailability> _checks = [];

    /// <summary>False leaves every locator unhandled, as before Runwind could play any Footage.</summary>
    public bool HandlesTwitch { get; set; } = true;

    /// <summary>False leaves YouTube unhandled.</summary>
    public bool HandlesYouTube { get; set; } = true;

    /// <summary>
    /// The recordings folder a local recording is looked for in, as the real adapter does: a file there resolves to itself, any
    /// other is unavailable. Null leaves every recording missing.
    /// </summary>
    public string? RecordingsFolder { get; set; }

    /// <summary>While set, a resolve waits for this task.</summary>
    public Task? Gate { get; set; }

    /// <summary>Every locator asked for, in order.</summary>
    public List<FootageLocator> Resolved { get; } = [];

    /// <summary>While set, a check waits for this task.</summary>
    public Task? CheckGate { get; set; }

    /// <summary>Every locator checked, in order.</summary>
    public List<FootageLocator> Checked { get; } = [];

    /// <summary>The stream a Twitch video resolves to, so that a player can be told to know it.</summary>
    public static FootageSource.Remote StreamOf(string videoId) =>
        new(new Uri($"https://stream.example.net/vod/{videoId}/index-dvr.m3u8?sig=SECRET-SIGNATURE&token=SECRET-TOKEN"), videoId);

    /// <summary>The streams a YouTube video resolves to: the picture, and the sound beside it.</summary>
    public static FootageSource.Remote YouTubeStreamOf(string videoId) =>
        new(
            new Uri($"https://video.example.net/{videoId}?sig=SECRET-SIGNATURE"),
            videoId,
            new Uri($"https://audio.example.net/{videoId}?sig=SECRET-SIGNATURE"));

    /// <summary>What resolving <paramref name="locator"/> gives from now on.</summary>
    public void Set(FootageLocator locator, FootageResolution resolution) => _answers[locator] = resolution;

    /// <summary>Takes back what <see cref="Set"/> said of <paramref name="locator"/>: it resolves as any other again.</summary>
    public void Reset(FootageLocator locator) => _answers.Remove(locator);

    /// <summary>What checking <paramref name="locator"/> finds from now on.</summary>
    public void SetCheck(FootageLocator locator, FootageAvailability availability) => _checks[locator] = availability;

    public bool Handles(FootageLocator locator) => locator switch
    {
        FootageLocator.Twitch => HandlesTwitch,
        FootageLocator.YouTube => HandlesYouTube,
        FootageLocator.Local => true,
        _ => false,
    };

    public IReadOnlyList<Tool> ToolsFor(FootageLocator locator) =>
        locator switch
        {
            FootageLocator.YouTube => [Tool.YtDlp, Tool.Deno],
            FootageLocator.Local => [],
            _ => [Tool.YtDlp],
        };

    public async Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        Resolved.Add(locator);
        if (Gate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        if (_answers.TryGetValue(locator, out var answer))
        {
            return answer;
        }

        if (locator is FootageLocator.Local local)
        {
            return RecordingFile(local) is { } file
                ? new FootageResolution.LocalFile(file)
                : new FootageResolution.Unavailable(MissingRecording);
        }

        var stream = locator switch
        {
            FootageLocator.Twitch twitch => StreamOf(twitch.VideoId),
            FootageLocator.YouTube youTube => YouTubeStreamOf(youTube.VideoId),
            _ => throw new InvalidOperationException($"Unhandled locator {locator.GetType().Name}"),
        };
        return new FootageResolution.Resolved(stream.Address, stream.Audio);
    }

    private const string MissingRecording = "the recording isn't in the recordings folder";

    private string? RecordingFile(FootageLocator.Local local) =>
        RecordingsFolder is { } folder && Path.Combine(folder, local.FileName) is var path && File.Exists(path) ? path : null;

    public async Task<FootageAvailability> CheckAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        Checked.Add(locator);
        if (CheckGate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        if (_checks.TryGetValue(locator, out var check))
        {
            return check;
        }

        if (locator is FootageLocator.Local local)
        {
            return RecordingFile(local) is null ? new FootageAvailability.Gone(MissingRecording) : new FootageAvailability.Available();
        }

        return _answers.GetValueOrDefault(locator) switch
        {
            FootageResolution.ToolMissing missing => new FootageAvailability.ToolMissing(missing.Problem),
            FootageResolution.Unavailable unavailable => new FootageAvailability.Gone(unavailable.Reason),
            _ => new FootageAvailability.Available(),
        };
    }
}
