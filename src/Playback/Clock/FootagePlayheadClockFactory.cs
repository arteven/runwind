using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Time;

namespace Runwind.Playback.Clock;

/// <summary>Makes <see cref="FootagePlayheadClock"/>s for <see cref="PlayheadSource.Footage"/>, over the one Footage player.</summary>
public sealed class FootagePlayheadClockFactory(IFootagePlayer player, TimeProvider timeProvider, ILoggerFactory loggerFactory) : IPlayheadClockFactory
{
    public bool Handles(PlayheadSource source) => source is PlayheadSource.Footage;

    public IPlayheadClock Create(PlayheadSource source, LogTime start, LogTime end)
    {
        var footage = (PlayheadSource.Footage)source;
        return new FootagePlayheadClock(player, timeProvider, footage.Sync, footage.Opened, start, end, loggerFactory.CreateLogger<FootagePlayheadClock>());
    }
}
