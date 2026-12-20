using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.Replay;

namespace Runwind.Core.CombatLog;

/// <summary>
/// What the game's own combat log text says, read by <see cref="LocalLogParser"/>: the keys in it, each with the
/// combat events a Replay uses and the facts its key lines give.
/// </summary>
/// <param name="Keys">The Mythic+ keys the text holds, in the order they began. Lines outside a key are not read.</param>
/// <param name="ConsumedBytes">
/// How many bytes of the input were complete lines. A half line at the end is left out and not counted; a caller that
/// is following a growing file reads again from here.
/// </param>
/// <param name="SkippedLines">How many non-blank complete lines were not combat log lines at all.</param>
public sealed record LocalLog(ImmutableArray<LocalKey> Keys, int ConsumedBytes, int SkippedLines)
{
    /// <summary>The file's version header (<c>COMBAT_LOG_VERSION</c>), or null when the text has none.</summary>
    public LocalLogHeader? Header { get; init; }
}

/// <summary>
/// The version header a combat log file starts with: <c>COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1</c>.
/// <paramref name="Advanced"/> only says what the game meant to write: the parser looks at each line for the extra fields.
/// </summary>
public sealed record LocalLogHeader(int Version, bool Advanced, string Build)
{
    /// <summary>The header a whole line is, such as <c>12/20/2026 10:00:00.000-5  COMBAT_LOG_VERSION,22,…</c>; null for any other line.</summary>
    public static LocalLogHeader? TryRead(string line) =>
        CombatLogLine.Parse(line) is { Event: "COMBAT_LOG_VERSION" } header ? FromFields(header.Fields) : null;

    /// <summary>The header from the fields after the event's name: <c>22,ADVANCED_LOG_ENABLED,1,BUILD_VERSION,12.1.7,PROJECT_ID,1</c>.</summary>
    public static LocalLogHeader? FromFields(IReadOnlyList<string> fields)
    {
        string? Value(string name)
        {
            for (var i = 0; i + 1 < fields.Count; i++)
            {
                if (fields[i] == name)
                {
                    return fields[i + 1];
                }
            }

            return null;
        }

        return fields.Count > 0 && int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? new LocalLogHeader(version, Value("ADVANCED_LOG_ENABLED") == "1", Value("BUILD_VERSION") ?? string.Empty)
            : null;
    }
}

/// <summary>
/// One Mythic+ key in the log, from its <c>CHALLENGE_MODE_START</c> line. <see cref="Events"/> is in <see cref="LogTime"/>
/// counted from that line, which is <c>dungeonstart</c>.
/// </summary>
/// <param name="Start">When the start line was written.</param>
/// <param name="Dungeon">The dungeon's name.</param>
/// <param name="InstanceId">The game's id of the dungeon's instance.</param>
/// <param name="ChallengeMapId">The game's id of the dungeon's challenge-mode map: the map id of a Run.</param>
/// <param name="Level">The key level.</param>
/// <param name="Affixes">The ids of the key's affixes.</param>
/// <param name="Combatants">The party, from the <c>COMBATANT_INFO</c> lines, in the order they were first seen.</param>
/// <param name="End">How the key ended in the log, or null when it didn't say: abandoned, still running, or the log cut.</param>
/// <param name="LastLine">When the key's last line was written: the end of a key with no <paramref name="End"/>.</param>
/// <param name="Events">What happened in the key.</param>
public sealed record LocalKey(
    DateTimeOffset Start,
    string Dungeon,
    int InstanceId,
    int ChallengeMapId,
    int Level,
    ImmutableArray<int> Affixes,
    ImmutableArray<LocalCombatant> Combatants,
    LocalKeyEnd? End,
    DateTimeOffset LastLine,
    CombatEvents Events)
{
    /// <summary>The zone changes the log wrote during the key. The game writes them late, so they time nothing precisely.</summary>
    public ImmutableArray<LocalZoneChange> ZoneChanges { get; init; } = [];

    /// <summary>
    /// When a zeroed <c>CHALLENGE_MODE_END</c> came while the key was open, which is all an abandoned key leaves: the
    /// game writes it when the next keystone goes in or the dungeon is reset. Null when none came.
    /// </summary>
    public DateTimeOffset? ResetAt { get; init; }

    /// <summary>The character whose game wrote the log, from the unit flagged as mine; null when no line shows one.</summary>
    public LocalCombatant? Me => Combatants.FirstOrDefault(combatant => combatant.IsMine);
}

/// <summary>A real <c>CHALLENGE_MODE_END</c>: the key was finished, in time or not.</summary>
/// <param name="At">When the line was written.</param>
/// <param name="Success">The line's success flag: 1 for a finished key. Over time is assumed to be a finished key with 0 here, which is not verified.</param>
/// <param name="TotalTime">The key's time with death penalties, as the line gives it.</param>
public sealed record LocalKeyEnd(DateTimeOffset At, bool Success, TimeSpan TotalTime);

/// <summary>A <c>ZONE_CHANGE</c> line.</summary>
public sealed record LocalZoneChange(DateTimeOffset At, int ZoneId, string Name);

/// <summary>
/// One member of the party. <paramref name="SpecId"/> is the last number before the first <c>[</c> of their
/// <c>COMBATANT_INFO</c> line, and the class and role follow from it. <paramref name="Name"/> is empty until a unit line
/// names them. <paramref name="Realm"/> is the realm name in their <c>Name-Realm</c>, empty until a unit line gives it.
/// </summary>
public sealed record LocalCombatant(string Guid, string Name, string Realm, int SpecId, bool IsMine);
