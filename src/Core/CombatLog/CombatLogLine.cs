using System.Globalization;
using System.Text;

namespace Runwind.Core.CombatLog;

/// <summary>
/// One complete line of the game's own combat log: when it happened, which event it is and its fields.
/// A line is <c>M/D/YYYY HH:MM:SS.fff±H  EVENT,field,field,…</c>.
/// </summary>
/// <remarks>
/// The stamp is the computer's clock. The number after the milliseconds is its UTC offset in hours, and a positive
/// offset has no plus sign: <c>.5261</c> is .526 s at UTC+1 and <c>.247-5</c> is .247 s at UTC-5. The stamp is
/// returned as the instant it names, so a daylight-saving change in the middle of a key is not a jump.
/// </remarks>
public sealed class CombatLogLine
{
    private readonly string _body;
    private IReadOnlyList<string>? _fields;

    private CombatLogLine(DateTimeOffset time, string name, string body)
    {
        Time = time;
        Event = name;
        _body = body;
    }

    /// <summary>The instant the line is stamped with.</summary>
    public DateTimeOffset Time { get; }

    /// <summary>The event's name, such as <c>SPELL_DAMAGE</c>.</summary>
    public string Event { get; }

    /// <summary>
    /// The fields after the event's name. A quoted field comes without its quotes, so a name with a comma in it is one
    /// field; a bracketed or parenthesised group stays one field, brackets included.
    /// </summary>
    public IReadOnlyList<string> Fields => _fields ??= Split(_body);

    /// <summary>
    /// Reads one line, without its line break (a trailing <c>\r</c> is dropped). Null when the line is not a combat log
    /// line: a blank one, or one whose stamp does not read.
    /// </summary>
    public static CombatLogLine? Parse(ReadOnlySpan<char> line)
    {
        line = line.TrimEnd('\r');
        var gap = line.IndexOf("  ", StringComparison.Ordinal);
        if (gap < 0 || !TryReadStamp(line[..gap], out var time))
        {
            return null;
        }

        var rest = line[(gap + 2)..];
        var comma = rest.IndexOf(',');
        return comma < 0
            ? new CombatLogLine(time, rest.ToString(), string.Empty)
            : new CombatLogLine(time, rest[..comma].ToString(), rest[(comma + 1)..].ToString());
    }

    /// <summary>Reads one line from UTF-8 bytes, as <see cref="Parse(ReadOnlySpan{char})"/> does.</summary>
    public static CombatLogLine? Parse(ReadOnlySpan<byte> line) => Parse(Encoding.UTF8.GetString(line));

    private static bool TryReadStamp(ReadOnlySpan<char> stamp, out DateTimeOffset time)
    {
        time = default;
        var dot = stamp.IndexOf('.');
        if (dot < 0 || stamp.Length < dot + 4)
        {
            return false;
        }

        var clock = stamp[..dot];
        var milliseconds = stamp.Slice(dot + 1, 3);
        var offset = stamp[(dot + 4)..];

        var space = clock.IndexOf(' ');
        if (space < 0)
        {
            return false;
        }

        var date = clock[..space];
        var time24 = clock[(space + 1)..];
        Span<Range> dateParts = stackalloc Range[3];
        Span<Range> timeParts = stackalloc Range[3];
        if (date.Split(dateParts, '/') != 3 || time24.Split(timeParts, ':') != 3)
        {
            return false;
        }

        if (!TryInt(date[dateParts[0]], out var month)
            || !TryInt(date[dateParts[1]], out var day)
            || !TryInt(date[dateParts[2]], out var year)
            || !TryInt(time24[timeParts[0]], out var hour)
            || !TryInt(time24[timeParts[1]], out var minute)
            || !TryInt(time24[timeParts[2]], out var second)
            || !TryInt(milliseconds, out var ms)
            || !double.TryParse(offset, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hours))
        {
            return false;
        }

        try
        {
            // DateTimeOffset wants whole minutes, which every real zone is.
            var zone = TimeSpan.FromMinutes(Math.Round(hours * 60));
            time = new DateTimeOffset(year, month, day, hour, minute, second, ms, zone);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool TryInt(ReadOnlySpan<char> text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>Splits on commas that sit outside quotes, brackets and parentheses.</summary>
    private static List<string> Split(string text)
    {
        var fields = new List<string>();
        if (text.Length == 0)
        {
            return fields;
        }

        var depth = 0;
        var quoted = false;
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i == text.Length)
            {
                fields.Add(Unquote(text.AsSpan(start)));
                break;
            }

            switch (text[i])
            {
                case '"':
                    quoted = !quoted;
                    break;
                case '[' or '(' when !quoted:
                    depth++;
                    break;
                case ']' or ')' when !quoted:
                    depth = Math.Max(0, depth - 1);
                    break;
                case ',' when !quoted && depth == 0:
                    fields.Add(Unquote(text.AsSpan(start, i - start)));
                    start = i + 1;
                    break;
            }
        }

        return fields;
    }

    private static string Unquote(ReadOnlySpan<char> field) =>
        field is ['"', .., '"'] && field.Length >= 2 ? field[1..^1].ToString() : field.ToString();
}
