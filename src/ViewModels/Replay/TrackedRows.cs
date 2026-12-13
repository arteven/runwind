using System.Collections.Immutable;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Runs;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// What a Tracked player's lane expands into: which rows their role has, what each is called and holds, and which of
/// them a press is drawn on. These are view rules over the model.
/// </summary>
public static class TrackedRows
{
    private const string Once = "Presses of one ability within 1.5 s are one mark";

    private static readonly ImmutableArray<TimelineRow> Healer =
    [
        TimelineRow.HealingCooldowns, TimelineRow.Defensives, TimelineRow.Externals, TimelineRow.DispelsAndInterrupts,
        TimelineRow.Debuffs, TimelineRow.Casts, TimelineRow.Mana,
    ];

    // Defensives stands for the tank's cooldown rows, which take its place once game data tells the cooldowns apart.
    // No casts row and no mana row, though some tanks use mana.
    private static readonly ImmutableArray<TimelineRow> Tank =
    [
        TimelineRow.Defensives, TimelineRow.DamageTaken, TimelineRow.Externals, TimelineRow.DispelsAndInterrupts, TimelineRow.Debuffs,
    ];

    // The healer's category rows, without the healing cooldowns.
    private static readonly ImmutableArray<TimelineRow> Dps = Healer.Remove(TimelineRow.HealingCooldowns);

    /// <summary>The rows under the lane's header, top to bottom. A player who uses no mana has no mana row.</summary>
    public static ImmutableArray<TimelineRow> For(PartyLane lane) => lane.Member.Role switch
    {
        PartyRole.Healer => WithManaOf(lane, Healer),
        PartyRole.Dps => WithManaOf(lane, Dps),
        PartyRole.Tank => Tank,
        _ => throw new InvalidOperationException($"Unhandled role {lane.Member.Role}"),
    };

    private static ImmutableArray<TimelineRow> WithManaOf(PartyLane lane, ImmutableArray<TimelineRow> rows) =>
        lane.Mana.IsEmpty ? rows.Remove(TimelineRow.Mana) : rows;

    /// <summary>
    /// The one row a press of a player of this role is drawn on, or null when their role has none for it. The cooldown
    /// rows take none until game data says which abilities are cooldowns. An external is among the externals as given.
    /// A raid cooldown is among a healer's healing ones, and given from anyone else, who has no such row. A tank's
    /// personal and healing cooldowns each have a row of their own, and their other casts none; a DPS's healing
    /// cooldowns are casts.
    /// </summary>
    public static TimelineRow? RowOf(PlayerPress press, PartyRole role) => (press, role) switch
    {
        _ when press.IsInterrupt || !press.Dispelled.IsEmpty => TimelineRow.DispelsAndInterrupts,
        ({ Cooldown: AbilityCategory.External }, _) => TimelineRow.Externals,
        ({ Cooldown: AbilityCategory.Healing or AbilityCategory.Raid }, PartyRole.Healer) => TimelineRow.HealingCooldowns,
        ({ Cooldown: AbilityCategory.Raid }, _) => TimelineRow.Externals,
        ({ Cooldown: AbilityCategory.Personal or AbilityCategory.Healing }, PartyRole.Tank) => TimelineRow.Cooldown,
        ({ Cooldown: AbilityCategory.Personal }, _) => TimelineRow.Defensives,
        (_, PartyRole.Tank) => null,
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
        TimelineRow.DamageTaken => "Damage taken",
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
    public static MarkTooltip HelpOf(TimelineRow row, PartyRole role, GameDataKinds gameData, CooldownThreshold cooldownFrom)
    {
        var dispellable = gameData.HasFlag(GameDataKinds.DispelTypes);
        var tank = role == PartyRole.Tank;
        var (holds, filters) = row switch
        {
            TimelineRow.HealingCooldowns => ("Healing and raid cooldowns this player pressed", "Until then those presses are on Casts"),
            TimelineRow.Defensives => (
                tank ? "Defensive cooldowns this player pressed, each on a row of its own" : "Personal defensive cooldowns this player pressed",
                tank ? "Until then none is told apart" : "Until then those presses are on Casts"),
            TimelineRow.Externals => (
                $"Externals and raid cooldowns of others received ↙, and externals{(role == PartyRole.Healer ? "" : " and raid cooldowns")} given ↗",
                tank ? "Until then none is told apart" : "Until then those given are on Casts"),
            TimelineRow.DispelsAndInterrupts => ("Interrupts and dispels", $"Every interrupt, and each dispel that removed something\n{Once}"),
            TimelineRow.Debuffs => (
                dispellable ? "Dispellable debuffs, and debuffs from Dangerous abilities" : "Debuffs on this player from Dangerous abilities",
                $"Dangerous: it killed or nearly killed someone in this Run{(dispellable ? "" : "\nDispellable debuffs need game data")}"),
            TimelineRow.Casts => ("Casts not drawn in another row of this lane", Once),
            TimelineRow.DamageTaken => ("Damage enemies did to this player, absorbed damage included", "Each column stands against the tallest of the Run"),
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
