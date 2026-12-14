using System.Globalization;

namespace Runwind.Core.Time;

/// <summary>How fast the Replay plays. There are four choices, and no other value exists.</summary>
public sealed record PlaybackSpeed
{
    private PlaybackSpeed(double rate) => Rate = rate;

    /// <summary>Run time passed per unit of wall time: 2 is twice as fast.</summary>
    public double Rate { get; }

    /// <summary>The choices, slowest first: what the View settings menu shows and <c>[</c> <c>]</c> step through.</summary>
    public static IReadOnlyList<PlaybackSpeed> Choices { get; } = [new(0.5), new(1), new(2), new(4)];

    /// <summary>1×.</summary>
    public static PlaybackSpeed Default => Choices[1];

    /// <summary>The next faster choice, or this one at the fastest.</summary>
    public PlaybackSpeed Faster => Choices.FirstOrDefault(speed => speed.Rate > Rate) ?? this;

    /// <summary>The next slower choice, or this one at the slowest.</summary>
    public PlaybackSpeed Slower => Choices.LastOrDefault(speed => speed.Rate < Rate) ?? this;

    /// <summary>The choice with this rate, or null when it is none of them.</summary>
    public static PlaybackSpeed? FromRate(double? rate) => Choices.FirstOrDefault(speed => speed.Rate == rate);

    /// <summary>"2×".</summary>
    public override string ToString() => Rate.ToString(CultureInfo.InvariantCulture) + "×";
}
