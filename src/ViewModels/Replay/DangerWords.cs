using Runwind.Core.Replay;

namespace Runwind.ViewModels.Replay;

/// <summary>Why something is dangerous, as a tooltip says it.</summary>
internal static class DangerWords
{
    public static string Of(DangerReason reason) => reason switch
    {
        DangerReason.KillingBlow => "killing blow in this Run",
        DangerReason.NearDeath => "caused a Near-death in this Run",
        _ => throw new InvalidOperationException($"Unhandled danger reason {reason}"),
    };
}
