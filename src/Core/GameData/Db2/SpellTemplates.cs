namespace Runwind.Core.GameData.Db2;

/// <summary>What the description templates draw on, by spell id.</summary>
internal sealed class SpellTemplates
{
    public Dictionary<int, string> Names { get; } = [];

    public Dictionary<int, string> Descriptions { get; } = [];

    public Dictionary<int, string> AuraDescriptions { get; } = [];

    /// <summary>Keyed by spell and effect number, from 1, as a token writes it.</summary>
    public Dictionary<(int Spell, int Effect), SpellEffect> Effects { get; } = [];

    /// <summary>How long the spell lasts, in milliseconds; below zero for one that lasts until it is ended.</summary>
    public Dictionary<int, int> Durations { get; } = [];

    public Dictionary<int, int> MaxStacks { get; } = [];

    public Dictionary<int, int> ProcCharges { get; } = [];

    public Dictionary<int, int> ProcChances { get; } = [];
}

/// <summary>One effect of a spell: what a description's numbers are taken from.</summary>
/// <param name="IsAmount">True for damage, healing and absorbs: how much is worked out as it happens, not read from the table.</param>
/// <param name="IsScaled">True when the value grows with the caster's stats or the level.</param>
internal readonly record struct SpellEffect(
    float Points,
    bool IsAmount,
    bool IsScaled,
    int PeriodMs,
    float Radius,
    float Amplitude,
    int ChainTargets);
