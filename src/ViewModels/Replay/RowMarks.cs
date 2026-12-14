using System.Collections.Immutable;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// What a point mark is. It says its colour, and how much it matters when marks would overlap. A death and a Near-death
/// are never merged or dropped.
/// </summary>
public enum MarkKind
{
    /// <summary>A press that game data doesn't list, of a spell never cast on a party member in the Run.</summary>
    Cast,

    /// <summary>A press that game data doesn't list, of a spell cast on a party member in the Run.</summary>
    CastOnParty,

    /// <summary>A press of crowd control, movement or anything else game data lists as none of the others.</summary>
    Utility,

    /// <summary>A press of an offensive ability.</summary>
    Offensive,

    /// <summary>An Enemy ability cast the row shows that is not dangerous.</summary>
    EnemyCast,

    Interrupt,

    Dispel,

    /// <summary>A press of a healing cooldown, or a mark standing for one.</summary>
    Healing,

    /// <summary>A press of a raid cooldown, as given, or one received.</summary>
    Raid,

    /// <summary>A press of a personal defensive cooldown.</summary>
    Personal,

    /// <summary>A press of an external cooldown, as given, or one received.</summary>
    External,

    /// <summary>A cast of a Dangerous ability.</summary>
    DangerousEnemyCast,

    NearDeath,

    Death,
}

/// <summary>One moment a row draws.</summary>
/// <param name="Name">The ability, or what happened.</param>
/// <param name="Subject">The thing of the model it stands for: an Enemy ability cast, a press or a party event.</param>
public sealed record PointMark(LogTime Time, MarkKind Kind, string Name, object Subject)
{
    /// <summary>A cast that was interrupted, or an interrupt that stopped nothing: drawn dimmed.</summary>
    public bool IsFaint { get; init; }

    /// <summary>How many casts it stands for: presses of one ability close together are one mark.</summary>
    public int Casts { get; init; } = 1;
}

/// <summary>
/// One thing drawn for a row's point marks, from <paramref name="Start"/> to <paramref name="End"/>: as wide as it is
/// drawn, not as long as anything lasted.
/// </summary>
public abstract record RowItem(LogTime Start, LogTime End)
{
    /// <summary>A mark on its own: an icon or a tick.</summary>
    public sealed record Single(PointMark Mark, LogTime Start, LogTime End) : RowItem(Start, End);

    /// <summary>Marks that would overlap, as one bar with their count, in the colour most of them have.</summary>
    public sealed record Group(ImmutableArray<PointMark> Marks, MarkKind Kind, LogTime Start, LogTime End) : RowItem(Start, End)
    {
        /// <summary>How many casts the bar stands for.</summary>
        public int Casts => Marks.Sum(mark => mark.Casts);
    }

    /// <summary>A column of the Bin look, <paramref name="Fill"/> of the row's height, in the colour that matters most in it.</summary>
    public sealed record Column(ImmutableArray<PointMark> Marks, MarkKind Kind, double Fill, LogTime Start, LogTime End) : RowItem(Start, End);
}

/// <summary>
/// Something that lasted, as a bar: a cast bar or a debuff. Bars that overlap are one, which keeps the name only when
/// they all have it.
/// </summary>
public sealed record DurationBar(LogTime Start, LogTime End, string Name)
{
    public bool IsFaint { get; init; }

    /// <summary>
    /// What kind of mark a cast bar is under: its category's colour. A debuff's bar is drawn in a colour of its own and
    /// leaves this unset.
    /// </summary>
    public MarkKind Kind { get; init; }
}

/// <summary>What one row draws in the view.</summary>
/// <param name="Items">The point marks as the look has them, in the order they are drawn: the later on top.</param>
/// <param name="Bars">What lasted, drawn under the items.</param>
/// <param name="AsIcons">Whether single marks are icons, not ticks.</param>
/// <param name="Hidden">How many marks in view the Thin look left out.</param>
public sealed record RowMarks(ImmutableArray<RowItem> Items, ImmutableArray<DurationBar> Bars, bool AsIcons, int Hidden);
