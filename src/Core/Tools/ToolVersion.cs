namespace Runwind.Core.Tools;

/// <summary>A tool's version as dotted numbers: "2026.12.06", "2.9.8", "2.5". Anything after the numbers is ignored.</summary>
public static class ToolVersion
{
    /// <summary>The numbers at the start of <paramref name="text"/>, or null when it doesn't start with any.</summary>
    public static int[]? TryParse(string text)
    {
        var numbers = new List<int>();
        var rest = text.AsSpan().Trim();
        while (!rest.IsEmpty)
        {
            var digits = 0;
            while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
            {
                digits++;
            }

            if (digits == 0 || !int.TryParse(rest[..digits], out var number))
            {
                break;
            }

            numbers.Add(number);
            rest = rest[digits..];
            if (rest.Length > 1 && rest[0] == '.' && char.IsAsciiDigit(rest[1]))
            {
                rest = rest[1..];
            }
            else
            {
                break;
            }
        }

        return numbers.Count == 0 ? null : [.. numbers];
    }

    /// <summary>True when <paramref name="version"/> is <paramref name="minimum"/> or newer; a missing number counts as 0.</summary>
    public static bool AtLeast(int[] version, int[] minimum)
    {
        for (var index = 0; index < Math.Max(version.Length, minimum.Length); index++)
        {
            var have = index < version.Length ? version[index] : 0;
            var need = index < minimum.Length ? minimum[index] : 0;
            if (have != need)
            {
                return have > need;
            }
        }

        return true;
    }
}
