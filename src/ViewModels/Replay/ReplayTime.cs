using System.Globalization;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// How times read on the Replay's screen. The timeline counts from Key start, so
/// <c>dungeonstart</c> (LogTime 0) reads −0:09 and Key start reads 0:00. This is display formatting
/// and happens only here, never in Core.
/// </summary>
public static class ReplayTime
{
    /// <summary>The minus sign used for the countdown, U+2212.</summary>
    public const string Minus = "−";

    /// <summary>A tick or time tag on the axis: <c>0:00</c>, <c>−0:09</c>, <c>10:02</c>.</summary>
    public static string Axis(LogTime time) => Format(time.Milliseconds - LogTime.KeyStart.Milliseconds, withTenths: false);

    /// <summary>The play bar's clock: <c>10:02.4</c>, <c>−0:03.5</c>. Tenths are cut, not rounded, so the clock never reads ahead.</summary>
    public static string Clock(LogTime time) => Format(time.Milliseconds - LogTime.KeyStart.Milliseconds, withTenths: true);

    /// <summary>How long the Replay lasts, as the play bar shows it: <c>27:56</c>.</summary>
    public static string Total(TimeSpan duration) => Format((long)duration.TotalMilliseconds, withTenths: false);

    /// <summary>A time in a video, which counts from its own start: <c>3:16:35.3</c>, <c>0:41.3</c>.</summary>
    public static string Video(FootageTime time) => Format(Math.Max(0, time.Milliseconds), withTenths: true);

    /// <summary>A length of time: <c>1:28</c>.</summary>
    public static string Length(TimeSpan length) => Format((long)length.TotalMilliseconds, withTenths: false);

    private static string Format(long fromKeyStart, bool withTenths)
    {
        var magnitude = Math.Abs(fromKeyStart);
        var totalSeconds = magnitude / 1000;
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds / 60 % 60;
        var seconds = totalSeconds % 60;

        var text = hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes}:{seconds:00}");
        if (withTenths)
        {
            text += "." + (magnitude % 1000 / 100).ToString(CultureInfo.InvariantCulture);
        }

        // A time before Key start that rounds to nothing is still before it: only 0 itself has no sign.
        return fromKeyStart < 0 ? Minus + text : text;
    }
}
