namespace Runwind.Core.Settings;

/// <summary>
/// What the timeline does with point marks that would overlap. A view setting, saved globally. In the order M steps
/// through them.
/// </summary>
public enum ZoomedOutLook
{
    /// <summary>They become one rounded bar with a count.</summary>
    Merge,

    /// <summary>They are counted in narrow columns, the taller the more.</summary>
    Bin,

    /// <summary>The ones that matter most are drawn and the rest counted as hidden.</summary>
    Thin,
}
