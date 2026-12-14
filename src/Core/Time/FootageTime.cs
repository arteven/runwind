namespace Runwind.Core.Time;

/// <summary>A position in a piece of Footage, in milliseconds from the start of the video.</summary>
public readonly record struct FootageTime(long Milliseconds)
{
    public static FootageTime FromSeconds(double seconds) => new((long)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero));

    public override string ToString() => $"{Milliseconds} ms";
}
