using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Runwind.Core.CombatLog;

/// <summary>
/// Reads the game's own combat log text into the keys it holds and the combat events a Replay uses. Pure: text in, a
/// <see cref="LocalLog"/> out, with no file or clock behind it.
/// </summary>
/// <remarks>
/// Lines are complete ones only, with CRLF dropped. Only lines between a key's <c>CHALLENGE_MODE_START</c> and its end
/// are read. A key ends at a real <c>CHALLENGE_MODE_END</c> or a zeroed one (the abandoned key's only trace), or runs to the
/// end of the text. A start for the same dungeon and level with no end between (leaving the instance and coming back,
/// or a reload) continues the key. The zeroed end the game writes just before every start belongs to no key.
/// </remarks>
public static class LocalLogParser
{
    public static LocalLog Parse(string text) => Parse(Encoding.UTF8.GetBytes(text));

    public static LocalLog Parse(ReadOnlySpan<byte> utf8)
    {
        var consumed = utf8.LastIndexOf((byte)'\n') + 1;
        var keys = ImmutableArray.CreateBuilder<LocalKey>();
        LocalLogHeader? header = null;
        KeyReader? current = null;
        var skipped = 0;

        var remaining = utf8[..consumed];
        while (!remaining.IsEmpty)
        {
            var newline = remaining.IndexOf((byte)'\n');
            var raw = remaining[..newline];
            remaining = remaining[(newline + 1)..];

            raw = raw.TrimEnd((byte)'\r');
            if (raw.IsEmpty)
            {
                continue;
            }

            if (CombatLogLine.Parse(raw) is not { } line)
            {
                skipped++;
                continue;
            }

            switch (line.Event)
            {
                case "COMBAT_LOG_VERSION":
                    header ??= ReadHeader(line.Fields);
                    break;
                case "CHALLENGE_MODE_START":
                    if (!StartKey(line, ref current, keys))
                    {
                        skipped++;
                    }

                    break;
                case "CHALLENGE_MODE_END":
                    EndKey(line, current);
                    break;
                default:
                    if (current is { IsClosed: false })
                    {
                        current.Add(line);
                    }

                    break;
            }
        }

        if (current is not null)
        {
            keys.Add(current.Build());
        }

        return new LocalLog(keys.ToImmutable(), consumed, skipped) { Header = header };
    }

    private static LocalLogHeader? ReadHeader(IReadOnlyList<string> fields)
    {
        // COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1
        string? Value(string name)
        {
            var at = fields.ToList().IndexOf(name);
            return at >= 0 && at + 1 < fields.Count ? fields[at + 1] : null;
        }

        return fields.Count > 0 && int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? new LocalLogHeader(version, Value("ADVANCED_LOG_ENABLED") == "1", Value("BUILD_VERSION") ?? string.Empty)
            : null;
    }

    // CHALLENGE_MODE_START,"Kings' Rest",1762,249,13,[9,10,147]
    private static bool StartKey(CombatLogLine line, ref KeyReader? current, ImmutableArray<LocalKey>.Builder keys)
    {
        var fields = line.Fields;
        if (fields.Count < 5
            || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var instance)
            || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var map)
            || !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var level))
        {
            return false;
        }

        if (current is { IsClosed: false } && current.IsSameKey(fields[0], instance, level))
        {
            return true;
        }

        if (current is not null)
        {
            keys.Add(current.Build());
        }

        var affixes = fields.Count > 4
            ? fields[4].Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(affix => int.TryParse(affix, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
                .ToImmutableArray()
            : [];
        current = new KeyReader(line, fields[0], instance, map, level, affixes);
        return true;
    }

    // CHALLENGE_MODE_END,1762,1,13,2151736,316.747437,2983.405762 (zeroed: 1762,0,0,0,0.000000,0.000000)
    private static void EndKey(CombatLogLine line, KeyReader? current)
    {
        var fields = line.Fields;
        if (current is not { IsClosed: false } || fields.Count < 4)
        {
            return;
        }

        var success = fields[1] == "1";
        var level = KeyReader.Int(fields[2]);
        if (!long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var totalMs) || (level == 0 && totalMs == 0 && !success))
        {
            current.Reset(line.Time);
            return;
        }

        current.End(new LocalKeyEnd(line.Time, success, TimeSpan.FromMilliseconds(totalMs)));
    }
}
