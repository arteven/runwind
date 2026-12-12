using Runwind.Core.Time;

namespace Runwind.Core.Footage;

/// <summary>
/// What a Footage player did with a command. These are expected outcomes, so none of them is an
/// exception: the caller shows a message or an icon.
/// </summary>
public abstract record FootagePlayerResult
{
    private FootagePlayerResult() { }

    /// <summary>The command finished. The player is at <paramref name="Position"/>.</summary>
    public sealed record Done(FootageTime Position) : FootagePlayerResult;

    /// <summary>The player cannot run on this machine, for example because libmpv is not installed.</summary>
    public sealed record PlayerUnavailable(string Reason) : FootagePlayerResult;

    /// <summary>The command needs Footage, and none is open.</summary>
    public sealed record NoFootage : FootagePlayerResult;

    /// <summary>The player refused or lost the Footage: it is gone, unreadable or the stream dropped.</summary>
    public sealed record Failed(string Reason) : FootagePlayerResult;
}
