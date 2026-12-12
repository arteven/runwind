using Runwind.Core.Footage;

namespace Runwind.Testing;

/// <summary>
/// A Footage resolver that runs no program: every Twitch video resolves to a made-up signed stream
/// unless a test says otherwise (<see cref="Set"/>), and <see cref="Gate"/> holds it mid-resolve.
/// </summary>
public sealed class ScriptedFootageResolver : IFootageResolver
{
    private readonly Dictionary<FootageLocator, FootageResolution> _answers = [];

    /// <summary>False leaves every locator unhandled, as before Runwind could play any Footage.</summary>
    public bool HandlesTwitch { get; set; } = true;

    /// <summary>While set, a resolve waits for this task.</summary>
    public Task? Gate { get; set; }

    /// <summary>Every locator asked for, in order.</summary>
    public List<FootageLocator> Resolved { get; } = [];

    /// <summary>The stream a Twitch video resolves to, so that a player can be told to know it.</summary>
    public static FootageSource.Remote StreamOf(string videoId) =>
        new(new Uri($"https://stream.example.net/vod/{videoId}/index-dvr.m3u8?sig=SECRET-SIGNATURE&token=SECRET-TOKEN"), videoId);

    /// <summary>What resolving <paramref name="locator"/> gives from now on.</summary>
    public void Set(FootageLocator locator, FootageResolution resolution) => _answers[locator] = resolution;

    public bool Handles(FootageLocator locator) => HandlesTwitch && locator is FootageLocator.Twitch;

    public async Task<FootageResolution> ResolveAsync(FootageLocator locator, CancellationToken cancellationToken)
    {
        Resolved.Add(locator);
        if (Gate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        return _answers.TryGetValue(locator, out var answer)
            ? answer
            : new FootageResolution.Resolved(StreamOf(((FootageLocator.Twitch)locator).VideoId).Address);
    }
}
