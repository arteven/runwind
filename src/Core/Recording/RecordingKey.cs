namespace Runwind.Core.Recording;

/// <summary>
/// Which key a Recording is of, as the <c>CHALLENGE_MODE_START</c> line names it. Two start lines are of the
/// same key when <paramref name="MapId"/> and <paramref name="Level"/> match.
/// </summary>
/// <param name="Dungeon">The dungeon's name.</param>
/// <param name="MapId">
/// The map id of the dungeon's instance. A <c>ZONE_CHANGE</c> line names the same id for the zone it enters, which is
/// how the rules tell that the player has left the dungeon.
/// </param>
/// <param name="Level">The keystone level.</param>
public sealed record RecordingKey(string Dungeon, int MapId, int Level)
{
    /// <summary>Whether <paramref name="other"/> is the same dungeon at the same level.</summary>
    public bool IsSameKey(RecordingKey other) => MapId == other.MapId && Level == other.Level;
}
