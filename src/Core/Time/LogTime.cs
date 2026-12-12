namespace Runwind.Core.Time;

/// <summary>
/// A position in a Run, in milliseconds from <c>dungeonstart</c>, the moment the Log's clock starts.
/// The Replay timeline counts from <see cref="KeyStart"/> instead, but only on screen: that
/// is display formatting and belongs to the presentation layer.
/// </summary>
public readonly record struct LogTime(long Milliseconds) : IComparable<LogTime>
{
    /// <summary>The start of the Log.</summary>
    public static LogTime Zero => new(0);

    /// <summary>
    /// Key start: the countdown reaches zero nine seconds after <c>dungeonstart</c>. The Replay counts
    /// from here, so <c>dungeonstart</c> reads as −0:09.
    /// </summary>
    public static LogTime KeyStart => new(9000);

    /// <summary>The first frame on which the start countdown shows "1": one second before <see cref="KeyStart"/>.</summary>
    public static LogTime CountdownOne => new(8000);

    public static LogTime FromSeconds(double seconds) => new((long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero));

    public static LogTime Min(LogTime a, LogTime b) => a <= b ? a : b;

    public static LogTime Max(LogTime a, LogTime b) => a >= b ? a : b;

    /// <summary>This time held between <paramref name="low"/> and <paramref name="high"/>.</summary>
    public LogTime Clamp(LogTime low, LogTime high) => Max(low, Min(this, high));

    public int CompareTo(LogTime other) => Milliseconds.CompareTo(other.Milliseconds);

    public static bool operator <(LogTime a, LogTime b) => a.Milliseconds < b.Milliseconds;

    public static bool operator >(LogTime a, LogTime b) => a.Milliseconds > b.Milliseconds;

    public static bool operator <=(LogTime a, LogTime b) => a.Milliseconds <= b.Milliseconds;

    public static bool operator >=(LogTime a, LogTime b) => a.Milliseconds >= b.Milliseconds;

    public static LogTime operator +(LogTime time, TimeSpan length) => new(time.Milliseconds + (long)length.TotalMilliseconds);

    public static LogTime operator -(LogTime time, TimeSpan length) => new(time.Milliseconds - (long)length.TotalMilliseconds);

    public static TimeSpan operator -(LogTime later, LogTime earlier) => TimeSpan.FromMilliseconds(later.Milliseconds - earlier.Milliseconds);

    public override string ToString() => $"{Milliseconds} ms";
}
