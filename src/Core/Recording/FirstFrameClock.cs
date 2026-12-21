namespace Runwind.Core.Recording;

/// <summary>
/// Reads the file gpu-screen-recorder writes beside a recording when it is asked to (<c>-write-first-frame-ts</c>): the clock
/// time of the recording's first frame. It is the one fact that puts the video's clock against the combat log's.
/// </summary>
public static class FirstFrameClock
{
    /// <summary>
    /// The wall-clock time of the first frame, from the file's text: a line of two whole numbers, the engine's monotonic clock
    /// and then the system clock, both in microseconds. Null when the text holds no such line.
    /// </summary>
    public static DateTimeOffset? Parse(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && long.TryParse(parts[0], out _) && long.TryParse(parts[1], out var realtime) && realtime > 0)
            {
                return DateTimeOffset.UnixEpoch.AddTicks(realtime * (TimeSpan.TicksPerMillisecond / 1000));
            }
        }

        return null;
    }
}
