using System.Collections.Immutable;
using System.Globalization;
using Runwind.Core.GameData;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;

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

    /// <summary>
    /// The row a press of a player of this role is drawn on with what their role leaves off, or null for none. A press
    /// whose own row is hidden is among the casts, and there it is drawn when its category is on.
    /// </summary>
    public static TimelineRow? DrawnOn(PlayerPress press, PartyRole role, LaneFilters filters)
    {
        if (RowOf(press, role) is not { } own)
        {
            return null;
        }

        if (own != TimelineRow.Casts && filters.Shows(KeyOf(own, own == TimelineRow.Cooldown ? CooldownKeyOf(press) : "")))
        {
            return own;
        }

        // A tank's lane has no Casts row to move to.
        return role != PartyRole.Tank && filters.Shows(KeyOf(TimelineRow.Casts)) && filters.Shows(CategoryOf(press))
            ? TimelineRow.Casts
            : null;
    }

    /// <summary>What tells a tank's cooldown rows apart: the ability's name, or the Log's id of one it names no.</summary>
    public static string CooldownKeyOf(PlayerPress press) =>
        press.Ability.Length > 0 ? press.Ability : string.Create(CultureInfo.InvariantCulture, $"#{press.AbilityId}");

    /// <summary>The row as the row chooser keeps it.</summary>
    public static LaneRow KeyOf(TimelineRow row, string ability = "") => new(
        row switch
        {
            TimelineRow.HealingCooldowns => LaneRowKind.HealingCooldowns,
            TimelineRow.Defensives => LaneRowKind.Defensives,
            TimelineRow.Externals => LaneRowKind.Externals,
            TimelineRow.Cooldown => LaneRowKind.Cooldown,
            TimelineRow.DamageTaken => LaneRowKind.DamageTaken,
            TimelineRow.DispelsAndInterrupts => LaneRowKind.DispelsAndInterrupts,
            TimelineRow.Debuffs => LaneRowKind.Debuffs,
            TimelineRow.Casts => LaneRowKind.Casts,
            TimelineRow.Mana => LaneRowKind.Mana,
            _ => throw new InvalidOperationException($"{row} is no row of a Tracked player"),
        },
        ability);

    /// <summary>Which category of the Casts row's filter a press is in. Without game data every one is uncategorised.</summary>
    public static CastCategory CategoryOf(PlayerPress press) => press.Category switch
    {
        AbilityCategory.Healing => CastCategory.Healing,
        AbilityCategory.Raid => CastCategory.Raid,
        AbilityCategory.Personal => CastCategory.Personal,
        AbilityCategory.External => CastCategory.External,
        AbilityCategory.Dispel => CastCategory.Dispel,
        AbilityCategory.Interrupt => CastCategory.Interrupt,
        AbilityCategory.Utility => CastCategory.Utility,
        AbilityCategory.Offensive => CastCategory.Offensive,
        null => press.OnParty ? CastCategory.UncategorisedOnParty : CastCategory.UncategorisedOther,
        _ => throw new InvalidOperationException($"Unhandled ability category {press.Category}"),
    };

    /// <summary>The kind of mark a press is: a dispel, an interrupt, or its category's.</summary>
    public static MarkKind KindOf(PlayerPress press) => press switch
    {
        _ when !press.Dispelled.IsEmpty => MarkKind.Dispel,
        _ when press.IsInterrupt => MarkKind.Interrupt,
        _ => KindOf(CategoryOf(press)),
    };

    /// <summary>The kind of mark a cooldown of this category is.</summary>
    public static MarkKind KindOf(AbilityCategory category) => category switch
    {
        AbilityCategory.Healing => MarkKind.Healing,
        AbilityCategory.Raid => MarkKind.Raid,
        AbilityCategory.Personal => MarkKind.Personal,
        AbilityCategory.External => MarkKind.External,
        _ => throw new InvalidOperationException($"No cooldown is of the category {category}"),
    };

    /// <summary>The kind of mark a cast of this category is: the colour of its square in the filter.</summary>
    public static MarkKind KindOf(CastCategory category) => category switch
    {
        CastCategory.Healing => MarkKind.Healing,
        CastCategory.Raid => MarkKind.Raid,
        CastCategory.Personal => MarkKind.Personal,
        CastCategory.External => MarkKind.External,
        CastCategory.Dispel => MarkKind.Dispel,
        CastCategory.Interrupt => MarkKind.Interrupt,
        CastCategory.Utility => MarkKind.Utility,
        CastCategory.Offensive => MarkKind.Offensive,
        CastCategory.UncategorisedOnParty => MarkKind.CastOnParty,
        CastCategory.UncategorisedOther => MarkKind.Cast,
        _ => throw new InvalidOperationException($"Unhandled cast category {category}"),
    };

    public static string LabelOf(CastCategory category) => category switch
    {
        CastCategory.UncategorisedOnParty => "Uncategorised · on party",
        CastCategory.UncategorisedOther => "Uncategorised · other",
        _ => category.ToString(),
    };

    /// <summary>Whether a category is one only game data can tell.</summary>
    public static bool NeedsGameData(CastCategory category) =>
        category is not (CastCategory.UncategorisedOnParty or CastCategory.UncategorisedOther);

    public static string RoleName(PartyRole role) => role switch
    {
        PartyRole.Tank => "Tank",
        PartyRole.Healer => "Healer",
        PartyRole.Dps => "DPS",
        _ => throw new InvalidOperationException($"Unhandled role {role}"),
    };

    /// <summary>The players of a role: "healers", as in "applies to every healer".</summary>
    public static string PlayersOf(PartyRole role) => role switch
    {
        PartyRole.Tank => "tanks",
        PartyRole.Healer => "healers",
        PartyRole.Dps => "DPS",
        _ => throw new InvalidOperationException($"Unhandled role {role}"),
    };

    /// <summary>One player of a role, as in "every healer".</summary>
    public static string PlayerOf(PartyRole role) => role == PartyRole.Dps ? "DPS" : RoleName(role).ToLowerInvariant();

    /// <summary>A row's line in the row chooser: its label, without the arrows that tell received from given.</summary>
    public static string ChooserLabelOf(TimelineRow row) => row == TimelineRow.Externals ? "Externals" : LabelOf(row);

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
    /// <param name="filters">What the role leaves off: the Casts row names its categories that are off.</param>
    public static MarkTooltip HelpOf(TimelineRow row, PartyRole role, GameDataKinds gameData, CooldownThreshold cooldownFrom, LaneFilters filters)
    {
        var dispellable = gameData.HasFlag(GameDataKinds.DispelTypes);
        var tank = role == PartyRole.Tank;
        var dangerous = gameData.HasFlag(GameDataKinds.DangerFlags)
            ? "Dangerous: flagged by boss mods or the game, or it killed or nearly killed someone in this Run"
            : "Dangerous: it killed or nearly killed someone in this Run";
        var (holds, applied) = row switch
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
                $"{dangerous}{(dispellable ? "" : "\nDispellable debuffs need game data")}"),
            TimelineRow.Casts => ("Casts not drawn in another row of this lane", HiddenOn(filters)),
            TimelineRow.DamageTaken => ("Damage enemies did to this player, absorbed damage included", "Each column stands against the tallest of the Run"),
            TimelineRow.Mana => ("Mana", "How full their mana was at each of their casts"),
            _ => throw new InvalidOperationException($"{row} is no row of a Tracked player"),
        };
        var waiting = NeedsGameData(row) && !gameData.HasFlag(GameDataKinds.CooldownCategories);
        if (NeedsGameData(row) && !waiting)
        {
            applied = $"Cooldowns of {cooldownFrom} or longer";
        }

        return new MarkTooltip(holds, waiting ? $"Needs game data\n{applied}" : applied);
    }

    private static string HiddenOn(LaneFilters filters) => filters.CategoriesOff.IsEmpty
        ? ""
        : $"Hidden: {string.Join(", ", filters.CategoriesOff.Order().Select(LabelOf))}";
}
