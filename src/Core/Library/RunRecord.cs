using System.Collections.Immutable;
using Runwind.Core.Footage;
using Runwind.Core.Logs;
using Runwind.Core.Runs;
using Runwind.Core.Time;

namespace Runwind.Core.Library;

/// <summary>
/// A Run as the Library keeps it (<c>run.json</c>): its identity and origin, the Footage it was
/// offered, each one's Sync and last availability check, the summary the Library table shows and where its Log is. Everything else is derived
/// from the raw responses kept with the Run.
/// </summary>
/// <param name="Log">The Log kept with the Run, naming its fight; null until one is attached.</param>
public sealed record RunRecord(RunId Id, RunOrigin Origin, RunSummary Summary, ImmutableArray<RunFootage> Footage, LogLocator? Log = null)
{
    /// <summary>
    /// The players the user tracked or untracked in this Run against their role's default, one entry each: see
    /// <see cref="TrackedPlayers"/>.
    /// </summary>
    public ImmutableArray<TrackedChange> TrackedChanges { get; init; } = [];

    /// <summary>What became of the video of a recorded Run; null for a Run of any other origin, whose video is somebody else's.</summary>
    public VideoState? Video { get; init; }

    /// <summary>
    /// True once the user kept the Run's Recording (Save); false is Temporary, so the Recording goes with its Run when space runs out.
    /// Meaningless for a Run with no Recording, which is never <see cref="IsTemporary"/>.
    /// </summary>
    public bool Saved { get; init; }

    /// <summary>The files of the Run's Recording, by name in the recordings folder: none for a Run of another origin, or with no video.</summary>
    public IEnumerable<string> RecordingFiles => Footage.Select(footage => footage.RecordingFile).OfType<string>();

    /// <summary>True when the Run has a Recording.</summary>
    public bool HasRecording => Footage.Any(footage => footage.IsRecording);

    /// <summary>True when the Run has a Recording the user hasn't Saved. A Run with no video has no Recording, so it is never Temporary.</summary>
    public bool IsTemporary => !Saved && HasRecording;

    public static RunRecord From(RunId id, RunFacts facts) => new(id, facts.Origin, RunSummary.From(facts), [.. facts.Footage.Select(RunFootage.From)]);

    /// <summary>
    /// The Run with what its origin says now. The summary is the new one, and what the user and Runwind added stays:
    /// the Log, the Tracked players, and each Footage's Sync and last check. Footage is matched by locator;
    /// new Footage is added at the end as <see cref="RunFootage.From"/> first keeps it, and Footage the origin no longer
    /// lists is kept. Doing it twice with the same facts changes nothing the second time.
    /// </summary>
    public RunRecord Refreshed(RunFacts facts)
    {
        var listed = facts.Footage.Select(RunFootage.From).DistinctBy(footage => footage.Locator).ToList();
        var known = Footage.Select(footage => listed.FirstOrDefault(footage.IsSameVideo) is { } now
            ? footage with { Pov = now.Pov, TwitchStart = now.TwitchStart, Sync = footage.Sync ?? now.Sync }
            : footage);
        return this with
        {
            Summary = RunSummary.From(facts) with { HasLog = Log is not null },
            Footage = [.. known, .. listed.Where(footage => !Footage.Any(footage.IsSameVideo))],
        };
    }
}

/// <summary>
/// One piece of a Run's Footage as the Library keeps it: its locator, what its origin listed, and its Sync.
/// </summary>
/// <param name="Sync">How its time maps onto the Run's; null while nothing says, so it can't be played in step.</param>
/// <param name="Check">The last answer about whether the video can still be played; null before the first.</param>
public sealed record RunFootage(FootageLocator Locator, FootageTime? TwitchStart, string Pov, Sync? Sync, FootageCheck? Check = null)
{
    /// <summary>The platform the video is on, derived from <see cref="Locator"/>.</summary>
    public FootagePlatform Platform => Locator.Platform;

    /// <summary>The name of the Recording in the recordings folder when this Footage is one; null otherwise.</summary>
    public string? RecordingFile => Locator.RecordingFile;

    /// <summary>True when this Footage is a Recording, a file the Recorder wrote.</summary>
    public bool IsRecording => RecordingFile is not null;

    /// <summary>True when both name the same video.</summary>
    public bool IsSameVideo(RunFootage other) => Locator == other.Locator;

    /// <summary>Footage as first kept: Twitch Footage with a start time has its estimated Sync at once.</summary>
    public static RunFootage From(FootageOffer offer) => new(
        offer.Locator,
        offer.TwitchStart,
        offer.Pov,
        offer is { Locator.Platform: FootagePlatform.Twitch, TwitchStart: { } start } ? Sync.EstimateTwitch(start) : null);
}

/// <summary>What the last availability check of a Footage found about its video.</summary>
/// <param name="At">When it was checked.</param>
/// <param name="Problem">Why it can't be played, one line for the screen; null when it can.</param>
public sealed record FootageCheck(DateTimeOffset At, string? Problem);

/// <summary>What became of the video of a recorded Run. A closed type.</summary>
public abstract record VideoState
{
    private VideoState() { }

    /// <summary>The whole key was recorded.</summary>
    public sealed record Recorded : VideoState;

    /// <summary>The video stops before the key does, at <paramref name="StopsAt"/> into the Recording, for <paramref name="Reason"/>.</summary>
    public sealed record Partial(FootageTime StopsAt, string Reason) : VideoState;

    /// <summary>There is no video at all, for <paramref name="Reason"/>: the Run is its Log alone.</summary>
    public sealed record NoVideo(string Reason) : VideoState;
}

/// <summary>What a row of the Library table shows. <paramref name="HasLog"/> is false until a Log is attached.</summary>
public sealed record RunSummary(
    string Dungeon,
    int Level,
    string Region,
    DateTimeOffset CompletedAt,
    TimeSpan ClearTime,
    TimeSpan? Timer,
    Outcome Outcome,
    ImmutableArray<RosterMember> Roster,
    bool HasLog)
{
    /// <summary>
    /// The character the user played a recorded Run as: the unit their game flagged as theirs in the Log. Null when the Log flags
    /// none, and always null for a Run of any other origin, whose player is somebody else: those are matched against
    /// <see cref="YourCharacters"/> instead. It is kept with the summary, not derived on open, because the Library lists
    /// Your characters from every Run at startup without opening any (ADR 0001).
    /// </summary>
    public string? PlayedAs { get; init; }

    public static RunSummary From(RunFacts facts) =>
        new(facts.Dungeon, facts.Level, facts.Region, facts.CompletedAt, facts.ClearTime, facts.Timer, facts.Outcome, facts.Roster, HasLog: false) { PlayedAs = facts.PointOfView };
}
