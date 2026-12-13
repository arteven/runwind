using Runwind.Core.Runs;

namespace Runwind.Core.Library;

/// <summary>A player of a Run the user tracked or untracked against their role's default, told apart by name and realm.</summary>
public sealed record TrackedChange(string Name, string Realm, bool Tracked);

/// <summary>
/// Which players of a Run are Tracked players: the healers, but for what the user changed in that Run. Only the changes
/// are kept, so a player put back to their role's default leaves nothing behind.
/// </summary>
public static class TrackedPlayers
{
    public static bool TrackedByDefault(PartyRole role) => role == PartyRole.Healer;

    public static bool IsTracked(RunRecord run, RosterMember member) =>
        run.TrackedChanges.FirstOrDefault(change => Of(change, member))?.Tracked ?? TrackedByDefault(member.Role);

    /// <summary>The Run with <paramref name="member"/> tracked or not.</summary>
    public static RunRecord With(RunRecord run, RosterMember member, bool tracked)
    {
        var others = run.TrackedChanges.RemoveAll(change => Of(change, member));
        return run with { TrackedChanges = tracked == TrackedByDefault(member.Role) ? others : others.Add(new TrackedChange(member.Name, member.Realm, tracked)) };
    }

    private static bool Of(TrackedChange change, RosterMember member) =>
        string.Equals(change.Name, member.Name, StringComparison.OrdinalIgnoreCase)
        && string.Equals(change.Realm, member.Realm, StringComparison.OrdinalIgnoreCase);
}
