using Runwind.Core.CombatLog;

namespace Runwind.Core.Recording;

/// <summary>
/// Sorts one line of the combat log into the <see cref="RecordingInput"/> the start/stop rules take. Pure.
/// </summary>
public static class RecordingLineReader
{
    /// <summary>Mythic+ keys run at this difficulty id, which a <c>ZONE_CHANGE</c> line names.</summary>
    public const int KeystoneDifficulty = 8;

    /// <summary>The input a line is, or null when it isn't a combat log line (a blank one, or one whose stamp doesn't read).</summary>
    public static RecordingInput? Read(string text)
    {
        if (CombatLogLine.Parse(text) is not { } line)
        {
            return null;
        }

        var fields = line.Fields;
        switch (line.Event)
        {
            case "CHALLENGE_MODE_START" when fields.Count >= 4
                && int.TryParse(fields[1], out var instance) && int.TryParse(fields[3], out var level):
                return new RecordingInput.StartLine(new RecordingKey(fields[0], instance, level), line.Time);
            case "CHALLENGE_MODE_END" when fields.Count >= 4
                && int.TryParse(fields[0], out var endInstance) && int.TryParse(fields[2], out var endLevel)
                && long.TryParse(fields[3], out var totalMs):
                return new RecordingInput.EndLine(endInstance, endLevel, fields[1] == "1", totalMs, line.Time);
            case "ZONE_CHANGE" when fields.Count >= 3 && int.TryParse(fields[0], out var zone) && int.TryParse(fields[2], out var difficulty):
                return new RecordingInput.ZoneChange(zone, line.Time, difficulty);
            default:
                return new RecordingInput.OtherLine(line.Time);
        }
    }
}

/// <summary>
/// Tells from the lines of a log, in order, whether a key is running at the end of them: one that began and has neither ended,
/// been left by a zone change nor been closed by a zeroed end line. Pure.
/// </summary>
public sealed class RunningKeyScanner
{
    /// <summary>The instance id of the key running now; null when none is.</summary>
    public int? RunningInstanceId { get; private set; }

    /// <summary>Takes the next line.</summary>
    public void Add(RecordingInput? input)
    {
        switch (input)
        {
            case RecordingInput.StartLine start:
                RunningInstanceId = start.Key.InstanceId;
                break;
            case RecordingInput.EndLine end when RunningInstanceId is { } running && (end.IsZeroed || end.InstanceId == running):
                RunningInstanceId = null;
                break;
            case RecordingInput.ZoneChange zone when RunningInstanceId is { } running && zone.InstanceId != running:
                RunningInstanceId = null;
                break;
        }
    }
}
