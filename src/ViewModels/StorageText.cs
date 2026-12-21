using System.Globalization;
using Runwind.Core.Recording;

namespace Runwind.ViewModels;

/// <summary>How the screens write an amount of disk space: in GB, a whole number from 10 up and one decimal below.</summary>
internal static class StorageText
{
    private const double Gigabyte = StorageLimits.Gigabyte;

    /// <summary>The number of GB, without the unit: "63", "412", "7.4".</summary>
    public static string Gb(long bytes)
    {
        var gb = Math.Max(bytes, 0) / Gigabyte;
        return gb < 10
            ? (Math.Floor(gb * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture)
            : Math.Round(gb).ToString("0", CultureInfo.InvariantCulture);
    }
}
