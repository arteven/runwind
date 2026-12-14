using System.Collections.Immutable;

namespace Runwind.Core.Settings;

/// <summary>What the user chose to leave off the lanes of one role: rows, and categories of the Casts row.</summary>
public sealed record LaneFilters(ImmutableHashSet<LaneRow> HiddenRows, ImmutableHashSet<CastCategory> CategoriesOff)
{
    /// <summary>Off for every role until the user says otherwise.</summary>
    private static readonly ImmutableHashSet<CastCategory> DefaultOff = [CastCategory.Offensive, CastCategory.UncategorisedOther];

    /// <summary>Every row, and the categories that are on by default.</summary>
    public static LaneFilters Default { get; } = new([], DefaultOff);

    public bool Shows(LaneRow row) => !HiddenRows.Contains(row);

    public bool Shows(CastCategory category) => !CategoriesOff.Contains(category);

    /// <summary>Whether the categories are as they are by default.</summary>
    public bool HasDefaultCategories => CategoriesOff.SetEquals(DefaultOff);

    /// <summary>These filters with the default categories, and the rows as they are.</summary>
    public LaneFilters WithDefaultCategories() => this with { CategoriesOff = DefaultOff };

    /// <summary>Whether both leave the same off.</summary>
    public bool Matches(LaneFilters other) => HiddenRows.SetEquals(other.HiddenRows) && CategoriesOff.SetEquals(other.CategoriesOff);
}
