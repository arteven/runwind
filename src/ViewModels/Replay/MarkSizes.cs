namespace Runwind.ViewModels.Replay;

/// <summary>
/// How wide the timeline's marks are, in pixels. The layout needs them to know which marks would overlap, and the plot
/// draws each as wide as the layout made it. These are the sizes on the boards: a bigger window draws the icons, deaths
/// and Near-deaths larger (<see cref="TimelineLayout.MarkScale"/>).
/// </summary>
public static class MarkSizes
{
    /// <summary>An Enemy ability's icon.</summary>
    public const double Icon = 12;

    /// <summary>A press's icon on a Tracked player's row, smaller than an Enemy ability's: the rows are.</summary>
    public const double RowIcon = 10;

    /// <summary>A press's mark on the Casts row, which is never an icon: presses come too close together there.</summary>
    public const double Press = 3;

    /// <summary>A point mark past the "Icons up to" window.</summary>
    public const double Tick = 2;

    /// <summary>How far apart two ticks must start to be two: a tick and a pixel of ground.</summary>
    public const double TickSlot = 3;

    /// <summary>A column of the Bin look, and the next one starts <see cref="ColumnSlot"/> after it.</summary>
    public const double Column = 3;

    /// <inheritdoc cref="Column"/>
    public const double ColumnSlot = 4;

    /// <summary>A death's disc with the gap around it.</summary>
    public const double Death = 20;

    /// <summary>A Near-death's triangle.</summary>
    public const double NearDeath = 12;

    /// <summary>The narrowest a debuff's bar is drawn.</summary>
    public const double Bar = 4;

    /// <summary>How narrow a Spike's chip is drawn, however short its Spike: wide enough to point at.</summary>
    public const double Chip = 8;

    /// <summary>Half the width of the widest mark with its ring: how far past the view a mark can still show.</summary>
    public const double Reach = 12;

    /// <summary>How much of the Pull strip a Lust window's tag takes: room for "Lust 59:59".</summary>
    public const double LustTag = 62;
}
