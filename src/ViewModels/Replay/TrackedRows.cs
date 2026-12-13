using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Runs;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// What a Tracked player's lane expands into: which rows their role has, what each is called and holds, and which of
/// them a press is drawn on. A lane with no rows can't be tracked yet. These are view rules over the model.
/// </summary>
public static class TrackedRows
{
    private const string Once = "Presses of one ability within 1.5 s are one mark";

    private static readonly ImmutableArray<TimelineRow> Healer =
    [
        TimelineRow.HealingCooldowns, TimelineRow.Defensives, TimelineRow.Externals, TimelineRow.DispelsAndInterrupts,
        TimelineRow.Debuffs, TimelineRow.Casts, TimelineRow.Mana,
    ];

    /// <summary>The rows under the lane's header, top to bottom. A player who uses no mana has no mana row.</summary>
    public static ImmutableArray<TimelineRow> For(PartyLane lane) => lane.Member.Role switch
    {
        PartyRole.Healer => lane.Mana.IsEmpty ? Healer.Remove(TimelineRow.Mana) : Healer,
        _ => [],
    };

    /// <summary>
    /// The one row a press is drawn on. The cooldown rows take none until game data says which abilities are
    /// cooldowns, so those are among the casts. A cooldown cast by a Tracked player is on its category's row: a raid cooldown
    /// among the healing ones, an external among the externals as given.
    /// </summary>
    public static TimelineRow RowOf(PlayerPress press) => press switch
    {
        _ when press.IsInterrupt || !press.Dispelled.IsEmpty => TimelineRow.DispelsAndInterrupts,
        { Cooldown: AbilityCategory.Healing or AbilityCategory.Raid } => TimelineRow.HealingCooldowns,
        { Cooldown: AbilityCategory.Personal } => TimelineRow.Defensives,
        { Cooldown: AbilityCategory.External } => TimelineRow.Externals,
        _ => TimelineRow.Casts,
    };

    /// <summary>The kind of mark a press is: its cooldown's category, an interrupt, a dispel, or a plain cast.</summary>
    public static MarkKind KindOf(PlayerPress press) => press switch
    {
        _ when !press.Dispelled.IsEmpty => MarkKind.Dispel,
        _ when press.IsInterrupt => MarkKind.Interrupt,
        { Cooldown: { } category } => KindOf(category),
        _ => MarkKind.Cast,
    };

    /// <summary>The kind of mark a cooldown of this category is.</summary>
    public static MarkKind KindOf(AbilityCategory category) => category switch
    {
        AbilityCategory.Healing => MarkKind.Healing,
        AbilityCategory.Raid => MarkKind.Raid,
        AbilityCategory.Personal => MarkKind.Personal,
        AbilityCategory.External => MarkKind.External,
        _ => throw new InvalidOperationException($"Unhandled ability category {category}"),
    };

    public static string LabelOf(TimelineRow row) => row switch
    {
        TimelineRow.HealingCooldowns => "Healing & raid CDs",
        TimelineRow.Defensives => "Defensives",
        TimelineRow.Externals => "Externals ↙ ↗",
        TimelineRow.DispelsAndInterrupts => "Dispels & interrupts",
        TimelineRow.Debuffs => "Debuffs",
        TimelineRow.Casts => "Casts",
        TimelineRow.Mana => "Mana",
        _ => throw new InvalidOperationException($"{row} is no row of a Tracked player"),
    };

    /// <summary>Whether the row's marks are told apart by ability categories, which only game data has.</summary>
    public static bool NeedsGameData(TimelineRow row) =>
        row is TimelineRow.HealingCooldowns or TimelineRow.Defensives or TimelineRow.Externals;

    /// <summary>What the row's header explains: what the row holds, then which filters apply to it.</summary>
    /// <param name="cooldownFrom">The cooldown threshold the model was built with: the cooldown rows say it.</param>
    public static MarkTooltip HelpOf(TimelineRow row, GameDataKinds gameData, CooldownThreshold cooldownFrom)
    {
        var dispellable = gameData.HasFlag(GameDataKinds.DispelTypes);
        var (holds, filters) = row switch
        {
            TimelineRow.HealingCooldowns => ("Healing and raid cooldowns this player pressed", "Until then those presses are on Casts"),
            TimelineRow.Defensives => ("Personal defensive cooldowns this player pressed", "Until then those presses are on Casts"),
            TimelineRow.Externals => ("Externals and raid cooldowns of others received ↙, and externals given ↗", "Until then those given are on Casts"),
            TimelineRow.DispelsAndInterrupts => ("Interrupts and dispels", $"Every interrupt, and each dispel that removed something\n{Once}"),
            TimelineRow.Debuffs => (
                dispellable ? "Dispellable debuffs, and debuffs from Dangerous abilities" : "Debuffs on this player from Dangerous abilities",
                $"Dangerous: it killed or nearly killed someone in this Run{(dispellable ? "" : "\nDispellable debuffs need game data")}"),
            TimelineRow.Casts => ("Casts not drawn in another row of this lane", Once),
            TimelineRow.Mana => ("Mana", "How full their mana was at each of their casts"),
            _ => throw new InvalidOperationException($"{row} is no row of a Tracked player"),
        };
        var waiting = NeedsGameData(row) && !gameData.HasFlag(GameDataKinds.CooldownCategories);
        if (NeedsGameData(row) && !waiting)
        {
            filters = $"Cooldowns of {cooldownFrom} or longer";
        }

        return new MarkTooltip(holds, waiting ? $"Needs game data\n{filters}" : filters);
    }
}
