using System.Globalization;

namespace Runwind.ViewModels;

/// <summary>Times of day as the screens write them.</summary>
internal static class ClockText
{
    /// <summary>"14:32", in the user's time zone.</summary>
    public static string Of(DateTimeOffset time, TimeProvider timeProvider) =>
        TimeZoneInfo.ConvertTime(time, timeProvider.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"Warcraft Logs points used up · resumes 14:32": the Log's status line while the points come back.</summary>
    public static string PointsUsedUp(DateTimeOffset resumesAt, TimeProvider timeProvider) =>
        $"Warcraft Logs points used up · resumes {Of(resumesAt, timeProvider)}";
}
