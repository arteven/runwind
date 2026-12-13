using System.Globalization;
using Runwind.Core.Footage;
using Runwind.Core.Library;

namespace Runwind.ViewModels;

/// <summary>Why a Footage can't play, as its tooltips say it.</summary>
internal static class FootageProblemText
{
    /// <summary>Something just learnt: "Twitch: the video was removed · checked on open".</summary>
    public static string Unplayable(string platform, string reason) => $"{platform}: {reason.TrimEnd('.')} · checked on open";

    /// <summary>What a check of this opening found; null when it found the Footage available.</summary>
    public static string? Of(string platform, FootageAvailability availability) => availability switch
    {
        FootageAvailability.Available => null,
        FootageAvailability.Gone gone => Unplayable(platform, gone.Reason),
        FootageAvailability.ToolMissing missing => ToolText.Problem(missing.Problem),
        FootageAvailability.Unknown unknown => Unplayable(platform, unknown.Reason),
        _ => throw new InvalidOperationException($"Unhandled availability {availability.GetType().Name}"),
    };

    /// <summary>What an earlier check kept, with its day; null when it found the Footage available, or there was none.</summary>
    public static string? Kept(string platform, FootageCheck? check, TimeProvider timeProvider) => check?.Problem is { } problem
        ? $"{platform}: {problem.TrimEnd('.')} · checked {TimeZoneInfo.ConvertTime(check.At, timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture)}"
        : null;
}
