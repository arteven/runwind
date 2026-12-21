using Runwind.Core.Runs;

namespace Runwind.ViewModels;

/// <summary>How an <see cref="Outcome"/> reads on a screen: its text, whether it shows muted, and the tooltip an Unknown one carries.</summary>
public static class OutcomeDisplay
{
    /// <summary>The Library's cell: "+2" for a Timed with upgrades, else "Timed", "Over time", "Abandoned" or a "?".</summary>
    public static string Cell(Outcome outcome) => outcome switch
    {
        Outcome.Timed { Upgrades: { } upgrades } => $"+{upgrades}",
        Outcome.Unknown => "?",
        _ => Name(outcome),
    };

    /// <summary>The Replay's chip: the Outcome's name, with no upgrades.</summary>
    public static string Name(Outcome outcome) => outcome switch
    {
        Outcome.Timed => "Timed",
        Outcome.OverTime => "Over time",
        Outcome.Abandoned => "Abandoned",
        Outcome.Unknown => "Unknown",
        _ => throw new InvalidOperationException($"Unhandled Outcome {outcome.GetType().Name}"),
    };

    /// <summary>True for every Outcome but Timed: it shows muted.</summary>
    public static bool IsMuted(Outcome outcome) => outcome is not Outcome.Timed;

    /// <summary>The reason of an Unknown Outcome; null for the others, which need no tooltip.</summary>
    public static string? Tooltip(Outcome outcome) => outcome is Outcome.Unknown unknown
        ? unknown.Reason switch
        {
            UnknownReason.LogWentSilent => "Unknown · the log went silent",
            UnknownReason.GameClosed => "Unknown · the game closed",
            UnknownReason.RecoveredAfterCrash => "Unknown · recovered after a crash",
            _ => throw new InvalidOperationException($"Unhandled reason {unknown.Reason}"),
        }
        : null;
}
