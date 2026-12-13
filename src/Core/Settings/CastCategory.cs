namespace Runwind.Core.Settings;

/// <summary>What the Casts row can be filtered by, in the order the filter lists it.</summary>
public enum CastCategory
{
    Healing,
    Raid,
    Personal,
    External,
    Dispel,
    Interrupt,
    Utility,
    Offensive,

    /// <summary>A spell game data says nothing of, some cast of which in the Run was on a party member.</summary>
    UncategorisedOnParty,

    /// <summary>A spell game data says nothing of, never cast on a party member in the Run.</summary>
    UncategorisedOther,
}
