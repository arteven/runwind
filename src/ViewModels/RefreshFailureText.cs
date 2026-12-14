using Runwind.Core.Library;

namespace Runwind.ViewModels;

/// <summary>
/// Why a Run couldn't be refreshed, as the tooltip of the red ! on it. Every one ends in what is true: the Run is
/// as it was.
/// </summary>
internal static class RefreshFailureText
{
    public static string Of(RefreshRunOutcome outcome) => $"Can't refresh: {Reason(outcome)} Keeping your copy.";

    private static string Reason(RefreshRunOutcome outcome) => outcome switch
    {
        RefreshRunOutcome.UnknownRun => "Raider.IO doesn't know this run any more.",
        RefreshRunOutcome.NetworkError error => $"{error.Reason}.",
        RefreshRunOutcome.RateLimited => "Raider.IO is still limiting requests.",
        RefreshRunOutcome.UnreadableResponse => "Raider.IO sent something Runwind can't read.",
        RefreshRunOutcome.Mismatched mismatched => LogFailureText.Mismatch(mismatched.Differences),
        RefreshRunOutcome.NotBuilt => "no timeline builds from the Log with the new data.",
        RefreshRunOutcome.NotSaved => "the new data couldn't be saved.",
        RefreshRunOutcome.NotRefreshed => "something went wrong. Details are in the log.",
        _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}"),
    };
}
