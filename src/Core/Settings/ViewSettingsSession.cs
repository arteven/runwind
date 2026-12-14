using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Time;
using Runwind.Core.Tools;

namespace Runwind.Core.Settings;

/// <summary>
/// The view settings the running app goes by: read once at start, changed from Settings and saved as
/// they change. A change applies at once, whether or not it can be saved. Used from one thread, the
/// UI's, and its events are raised on it.
/// </summary>
public sealed class ViewSettingsSession(IViewSettingsStore store, ILogger<ViewSettingsSession> logger)
{
    // No Run is anywhere near a day long: a saved span beyond it is a damaged file.
    private static readonly long LongestSpanMs = (long)TimeSpan.FromDays(1).TotalMilliseconds;

    // One save at a time: each writes the whole file.
    private readonly SemaphoreSlim _saving = new(1, 1);

    // A tank's cooldown row is written with its ability after this.
    private const string CooldownRowPrefix = "cooldown:";

    // What the lanes of each role that differs from the default leave off.
    private ImmutableDictionary<PartyRole, LaneFilters> _laneFilters = ImmutableDictionary<PartyRole, LaneFilters>.Empty;

    // The changes no save has written yet because one failed, by setting. The next save writes them too, so one that
    // succeeds leaves nothing unsaved. Each reads its setting as it is by then.
    private readonly Dictionary<string, Func<ViewSettings, ViewSettings>> _unsaved = [];

    // The name a reset that could not be written is kept under.
    private const string ResetSave = nameof(ResetAsync);

    // How many times the zoom span has changed, so a save waiting its turn knows a later one will say more.
    private int _zoomChanges;

    private ImmutableDictionary<Tool, string> _toolPaths = ImmutableDictionary<Tool, string>.Empty;

    /// <summary>How low health must fall to be a Near-death.</summary>
    public NearDeathThreshold NearDeathAt { get; private set; } = NearDeathThreshold.Default;

    /// <summary>How long an ability must take to come back for its presses to be cooldown marks.</summary>
    public CooldownThreshold CooldownFrom { get; private set; } = CooldownThreshold.Default;

    /// <summary>How video is drawn. Only the settings file sets it, so it takes effect at start.</summary>
    public VideoRenderMode VideoRender { get; private set; } = VideoRenderModes.Default;

    /// <summary>Whether the Enemy row shows every cast, not only the ones that show by default.</summary>
    public bool ShowAllCasts { get; private set; }

    /// <summary>The spells hidden everywhere, in the order they were hidden.</summary>
    public ImmutableArray<SpellKey> HiddenSpells { get; private set; } = [];

    /// <summary>What the lanes of a role leave off: the rows hidden on them and the categories off on their Casts rows.</summary>
    public LaneFilters LaneFiltersOf(PartyRole role) => _laneFilters.GetValueOrDefault(role, LaneFilters.Default);

    /// <summary>What the mouse wheel does on the timeline. It is read at each turn of the wheel.</summary>
    public MouseWheelMode MouseWheel { get; private set; } = MouseWheelMode.Zooms;

    /// <summary>How much of a Run the timeline shows, as last zoomed; null before the first zoom.</summary>
    public TimeSpan? ZoomSpan { get; private set; }

    /// <summary>How the timeline's view tracks the playhead.</summary>
    public FollowMode FollowMode { get; private set; } = FollowMode.Page;

    /// <summary>How fast the Replay plays.</summary>
    public PlaybackSpeed Speed { get; private set; } = PlaybackSpeed.Default;

    /// <summary>What overlapping marks on the timeline become.</summary>
    public ZoomedOutLook ZoomedOut { get; private set; } = ZoomedOutLook.Merge;

    /// <summary>The widest window that draws marks as icons.</summary>
    public IconThreshold IconsUpTo { get; private set; } = IconThreshold.Default;

    /// <summary>Raised when <see cref="ZoomedOut"/> or <see cref="IconsUpTo"/> takes a new value: the marks are drawn differently.</summary>
    public event EventHandler? MarkLookChanged;

    /// <summary>Raised when <see cref="FollowMode"/> takes a new value.</summary>
    public event EventHandler? FollowModeChanged;

    /// <summary>Raised when <see cref="Speed"/> takes a new value.</summary>
    public event EventHandler? SpeedChanged;

    /// <summary>Raised when a setting that goes into the model takes a new value: an open Run needs building again.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when a view filter takes a new value: the model stands, what is shown of it changes.</summary>
    public event EventHandler? FiltersChanged;

    /// <summary>Raised when every view setting has gone back to its default, after the events of the ones that changed.</summary>
    public event EventHandler? WasReset;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = await store.LoadAsync(cancellationToken);
        var threshold = NearDeathThreshold.FromPercent(settings.NearDeathAt);
        if (threshold is null && settings.NearDeathAt is { } unknown)
        {
            logger.LogWarning("The saved Near-death threshold of {Percent}% is not a choice, using the default", unknown);
        }

        var cooldownFrom = CooldownThreshold.FromSeconds(settings.CooldownFromSeconds);
        if (cooldownFrom is null && settings.CooldownFromSeconds is { } unknownLength)
        {
            logger.LogWarning("The saved cooldown threshold of {Seconds} s is not a choice, using the default", unknownLength);
        }

        VideoRender = VideoRenderModes.Resolve(settings.VideoRender);
        MouseWheel = Named(settings.MouseWheel, MouseWheelMode.Zooms, "mouse wheel choice");
        ApplyFollowMode(Named(settings.FollowMode, FollowMode.Page, "follow mode"));
        ApplySpeed(SpeedOf(settings.Speed));
        ApplyMarkLook(Named(settings.ZoomedOut, ZoomedOutLook.Merge, "zoomed-out look"), IconsUpToOf(settings.IconsUpToSeconds));
        ZoomSpan = ZoomSpanOf(settings.ZoomSpanMs);
        Apply(threshold ?? NearDeathThreshold.Default);
        Apply(cooldownFrom ?? CooldownThreshold.Default);
        ApplyShowAllCasts(settings.ShowAllCasts ?? false);
        ApplyHiddenSpells(HiddenSpellsOf(settings.HiddenSpells));
        ApplyLaneFilters(LaneFiltersIn(settings));
        _toolPaths = ToolPathsIn(settings);
    }

    /// <summary>The path the user set for <paramref name="tool"/>, or null to look it up.</summary>
    public string? ToolPathOf(Tool tool) => _toolPaths.GetValueOrDefault(tool);

    /// <summary>Changes the path of a tool, null to look it up again, and saves that. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetToolPathAsync(Tool tool, string? path, CancellationToken cancellationToken)
    {
        _toolPaths = path is null ? _toolPaths.Remove(tool) : _toolPaths.SetItem(tool, path);
        return await SaveAsync(
            $"ToolPath.{tool}",
            settings => settings with { ToolPaths = ToolPathsToSave() },
            overtaken: null,
            cancellationToken);
    }

    private static ImmutableDictionary<Tool, string> ToolPathsIn(ViewSettings settings) =>
        Enum.GetValues<Tool>()
            .Select(tool => (tool, path: settings.ToolPaths?.GetValueOrDefault(tool.Name())))
            .Where(entry => !string.IsNullOrWhiteSpace(entry.path))
            .ToImmutableDictionary(entry => entry.tool, entry => entry.path!);

    private Dictionary<string, string?>? ToolPathsToSave() =>
        _toolPaths.Count == 0 ? null : _toolPaths.OrderBy(entry => entry.Key).ToDictionary(entry => entry.Key.Name(), entry => (string?)entry.Value);

    /// <summary>Changes the Near-death threshold and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetNearDeathAtAsync(NearDeathThreshold threshold, CancellationToken cancellationToken)
    {
        if (threshold == NearDeathAt)
        {
            return true;
        }

        logger.LogInformation("Near-death threshold set to {Percent}%", threshold.Percent);
        Apply(threshold);
        return await SaveAsync(nameof(NearDeathAt), settings => settings with { NearDeathAt = NearDeathAt.Percent }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes the cooldown threshold and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetCooldownFromAsync(CooldownThreshold threshold, CancellationToken cancellationToken)
    {
        if (threshold == CooldownFrom)
        {
            return true;
        }

        logger.LogInformation("Cooldown threshold set to {Threshold}", threshold);
        Apply(threshold);
        return await SaveAsync(nameof(CooldownFrom), settings => settings with { CooldownFromSeconds = (int)CooldownFrom.Length.TotalSeconds }, overtaken: null, cancellationToken);
    }

    /// <summary>Turns "Show all casts" on or off and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetShowAllCastsAsync(bool showAllCasts, CancellationToken cancellationToken)
    {
        if (showAllCasts == ShowAllCasts)
        {
            return true;
        }

        logger.LogInformation("Show all casts set to {ShowAllCasts}", showAllCasts);
        ApplyShowAllCasts(showAllCasts);
        return await SaveAsync(nameof(ShowAllCasts), settings => settings with { ShowAllCasts = ShowAllCasts }, overtaken: null, cancellationToken);
    }

    /// <summary>Hides a spell everywhere and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> HideSpellAsync(SpellKey spell, CancellationToken cancellationToken)
    {
        if (HiddenSpells.Contains(spell))
        {
            return true;
        }

        logger.LogInformation("Hid the {Side} spell {Spell}", spell.Side, spell.Label);
        ApplyHiddenSpells(HiddenSpells.Add(spell));
        return await SaveHiddenSpellsAsync(cancellationToken);
    }

    /// <summary>Shows a hidden spell again and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> ShowSpellAsync(SpellKey spell, CancellationToken cancellationToken)
    {
        if (!HiddenSpells.Contains(spell))
        {
            return true;
        }

        logger.LogInformation("Showing the {Side} spell {Spell} again", spell.Side, spell.Label);
        ApplyHiddenSpells(HiddenSpells.Remove(spell));
        return await SaveHiddenSpellsAsync(cancellationToken);
    }

    /// <summary>
    /// Hides a row on every lane of a role, or shows it again, and saves it. False when it could not be saved: it then
    /// lasts until the app closes.
    /// </summary>
    public async Task<bool> SetRowHiddenAsync(PartyRole role, LaneRow row, bool hidden, CancellationToken cancellationToken)
    {
        var filters = LaneFiltersOf(role);
        if (filters.Shows(row) != hidden)
        {
            return true;
        }

        logger.LogInformation(hidden ? "Hid the {Row} row of the {Role} lanes" : "Showing the {Row} row of the {Role} lanes again", NameOf(row), role);
        ApplyLaneFilters(role, filters with { HiddenRows = hidden ? filters.HiddenRows.Add(row) : filters.HiddenRows.Remove(row) });
        return await SaveHiddenRowsAsync(cancellationToken);
    }

    /// <summary>Shows every row of a role's lanes again and saves it, leaving its categories. False when it could not be saved.</summary>
    public async Task<bool> ResetRowsAsync(PartyRole role, CancellationToken cancellationToken)
    {
        var filters = LaneFiltersOf(role);
        if (filters.HiddenRows.IsEmpty)
        {
            return true;
        }

        logger.LogInformation("Showing every row of the {Role} lanes again", role);
        ApplyLaneFilters(role, filters with { HiddenRows = [] });
        return await SaveHiddenRowsAsync(cancellationToken);
    }

    /// <summary>
    /// Turns a category of a role's Casts rows on or off and saves it. False when it could not be saved: it then lasts
    /// until the app closes.
    /// </summary>
    public async Task<bool> SetCastCategoryAsync(PartyRole role, CastCategory category, bool shown, CancellationToken cancellationToken)
    {
        var filters = LaneFiltersOf(role);
        if (filters.Shows(category) == shown)
        {
            return true;
        }

        logger.LogInformation("Casts of category {Category} on the {Role} lanes set to {Shown}", category, role, shown);
        ApplyLaneFilters(role, filters with { CategoriesOff = shown ? filters.CategoriesOff.Remove(category) : filters.CategoriesOff.Add(category) });
        return await SaveCastCategoriesAsync(cancellationToken);
    }

    /// <summary>Puts a role's categories back to the defaults and saves it, leaving its rows. False when it could not be saved.</summary>
    public async Task<bool> ResetCastCategoriesAsync(PartyRole role, CancellationToken cancellationToken)
    {
        var filters = LaneFiltersOf(role);
        if (filters.HasDefaultCategories)
        {
            return true;
        }

        logger.LogInformation("Casts categories of the {Role} lanes reset to their defaults", role);
        ApplyLaneFilters(role, filters.WithDefaultCategories());
        return await SaveCastCategoriesAsync(cancellationToken);
    }

    /// <summary>
    /// Puts every view setting back to its default and saves that. The log level, the way video is drawn and the tools'
    /// paths are not of the view, so they stay. False when it could not be saved: it then lasts until
    /// the app closes.
    /// </summary>
    public async Task<bool> ResetAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("View settings reset to their defaults");
        MouseWheel = MouseWheelMode.Zooms;
        ApplyFollowMode(FollowMode.Page);
        ApplySpeed(PlaybackSpeed.Default);
        ApplyMarkLook(ZoomedOutLook.Merge, IconThreshold.Default);
        ZoomSpan = null;

        // A save of the old span still waiting its turn has nothing left to say.
        _zoomChanges++;
        Apply(NearDeathThreshold.Default);
        Apply(CooldownThreshold.Default);
        ApplyShowAllCasts(false);
        ApplyHiddenSpells([]);
        ApplyLaneFilters(ImmutableDictionary<PartyRole, LaneFilters>.Empty);
        WasReset?.Invoke(this, EventArgs.Empty);

        // A new record, so a view setting added later is reset without being named here.
        return await SaveAsync(
            ResetSave,
            settings => new ViewSettings(LogLevel: settings.LogLevel, VideoRender: settings.VideoRender, ToolPaths: settings.ToolPaths),
            overtaken: null,
            cancellationToken);
    }

    /// <summary>Changes what the mouse wheel does and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetMouseWheelAsync(MouseWheelMode mode, CancellationToken cancellationToken)
    {
        if (mode == MouseWheel)
        {
            return true;
        }

        logger.LogInformation("Mouse wheel set to {MouseWheel}", mode);
        MouseWheel = mode;
        return await SaveAsync(nameof(MouseWheel), settings => settings with { MouseWheel = NameOf(MouseWheel) }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes how the view tracks the playhead and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetFollowModeAsync(FollowMode mode, CancellationToken cancellationToken)
    {
        if (mode == FollowMode)
        {
            return true;
        }

        logger.LogInformation("Follow mode set to {FollowMode}", mode);
        ApplyFollowMode(mode);
        return await SaveAsync(nameof(FollowMode), settings => settings with { FollowMode = NameOf(FollowMode) }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes how fast the Replay plays and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetSpeedAsync(PlaybackSpeed speed, CancellationToken cancellationToken)
    {
        if (speed == Speed)
        {
            return true;
        }

        logger.LogInformation("Speed set to {Rate}", speed.Rate);
        ApplySpeed(speed);
        return await SaveAsync(nameof(Speed), settings => settings with { Speed = Speed.Rate }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes what overlapping marks become and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetZoomedOutAsync(ZoomedOutLook look, CancellationToken cancellationToken)
    {
        if (look == ZoomedOut)
        {
            return true;
        }

        logger.LogInformation("Zoomed-out look set to {ZoomedOut}", look);
        ApplyMarkLook(look, IconsUpTo);
        return await SaveAsync(nameof(ZoomedOut), settings => settings with { ZoomedOut = NameOf(ZoomedOut) }, overtaken: null, cancellationToken);
    }

    /// <summary>Changes the widest window that draws icons and saves it. False when it could not be saved: it then lasts until the app closes.</summary>
    public async Task<bool> SetIconsUpToAsync(IconThreshold threshold, CancellationToken cancellationToken)
    {
        if (threshold == IconsUpTo)
        {
            return true;
        }

        logger.LogInformation("Icons up to set to {IconsUpToSeconds} s", (int)threshold.Window.TotalSeconds);
        ApplyMarkLook(ZoomedOut, threshold);
        return await SaveAsync(nameof(IconsUpTo), settings => settings with { IconsUpToSeconds = (int)IconsUpTo.Window.TotalSeconds }, overtaken: null, cancellationToken);
    }

    /// <summary>
    /// Keeps the timeline's zoom span and saves it. A turn of the wheel changes it many times over, so a
    /// save that a later change has overtaken writes nothing. False when it could not be saved: it then
    /// lasts until the app closes.
    /// </summary>
    public async Task<bool> SetZoomSpanAsync(TimeSpan span, CancellationToken cancellationToken)
    {
        if (span == ZoomSpan)
        {
            return true;
        }

        logger.LogDebug("Zoom span set to {ZoomSpanMs} ms", (long)span.TotalMilliseconds);
        ZoomSpan = span;
        var change = ++_zoomChanges;
        return await SaveAsync(
            nameof(ZoomSpan),
            settings => settings with { ZoomSpanMs = (long?)ZoomSpan?.TotalMilliseconds },
            overtaken: () => change != _zoomChanges,
            cancellationToken);
    }

    private async Task<bool> SaveAsync(
        string setting,
        Func<ViewSettings, ViewSettings> change,
        Func<bool>? overtaken,
        CancellationToken cancellationToken)
    {
        await _saving.WaitAsync(cancellationToken);
        try
        {
            if (overtaken?.Invoke() == true)
            {
                return true;
            }

            // Read again, so a setting edited in the file since the start is kept.
            var settings = await store.LoadAsync(cancellationToken);
            foreach (var earlier in _unsaved.Values)
            {
                settings = earlier(settings);
            }

            await store.SaveAsync(change(settings), cancellationToken);
            _unsaved.Clear();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The view settings can't be saved");

            // A reset says more than every change before it: none of them is written after it.
            if (setting == ResetSave)
            {
                _unsaved.Clear();
            }

            _unsaved[setting] = change;
            return false;
        }
        finally
        {
            _saving.Release();
        }
    }

    // The choice the settings file names, or the default when it names none or one there isn't.
    private T Named<T>(string? saved, T fallback, string what)
        where T : struct, Enum
    {
        if (Enum.GetValues<T>().Where(value => NameOf(value).Equals(saved, StringComparison.OrdinalIgnoreCase)).ToArray() is [var known])
        {
            return known;
        }

        if (saved is not null)
        {
            logger.LogWarning("The saved {Setting} {Value} is not one, using the default", what, saved);
        }

        return fallback;
    }

    private PlaybackSpeed SpeedOf(double? rate)
    {
        if (PlaybackSpeed.FromRate(rate) is { } speed)
        {
            return speed;
        }

        if (rate is not null)
        {
            logger.LogWarning("The saved speed of {Rate} is not a choice, using the default", rate);
        }

        return PlaybackSpeed.Default;
    }

    private IconThreshold IconsUpToOf(int? seconds)
    {
        if (IconThreshold.FromSeconds(seconds) is { } threshold)
        {
            return threshold;
        }

        if (seconds is not null)
        {
            logger.LogWarning("The saved icon threshold of {IconsUpToSeconds} s is not a choice, using the default", seconds);
        }

        return IconThreshold.Default;
    }

    private TimeSpan? ZoomSpanOf(long? milliseconds)
    {
        if (milliseconds is null)
        {
            return null;
        }

        if (milliseconds > 0 && milliseconds <= LongestSpanMs)
        {
            return TimeSpan.FromMilliseconds(milliseconds.Value);
        }

        logger.LogWarning("The saved zoom span of {ZoomSpanMs} ms makes no sense, using the default", milliseconds);
        return null;
    }

    private Task<bool> SaveHiddenRowsAsync(CancellationToken cancellationToken) => SaveAsync(
        "HiddenRows",
        settings => settings with { HiddenRows = ByRole(filters => !filters.HiddenRows.IsEmpty, filters => filters.HiddenRows.Select(NameOf)) },
        overtaken: null,
        cancellationToken);

    private Task<bool> SaveCastCategoriesAsync(CancellationToken cancellationToken) => SaveAsync(
        "CastCategoriesOff",
        settings => settings with { CastCategoriesOff = ByRole(filters => !filters.HasDefaultCategories, filters => filters.CategoriesOff.Order().Select(NameOf)) },
        overtaken: null,
        cancellationToken);

    // What the file writes of the roles that have something to write; null when none has.
    private Dictionary<string, IReadOnlyList<string?>?>? ByRole(Func<LaneFilters, bool> written, Func<LaneFilters, IEnumerable<string>> names)
    {
        var roles = _laneFilters.Where(item => written(item.Value))
            .OrderBy(item => item.Key)
            .ToDictionary(item => NameOf(item.Key), item => (IReadOnlyList<string?>?)[.. names(item.Value)]);
        return roles.Count > 0 ? roles : null;
    }

    private static string NameOf(LaneRow row) => row.Kind == LaneRowKind.Cooldown ? CooldownRowPrefix + row.Ability : NameOf(row.Kind);

    private delegate bool NameParser<T>(string? name, out T value);

    // The row a saved name says, if it says one.
    private static bool TryRow(string? name, out LaneRow row)
    {
        row = null!;
        if (name?.StartsWith(CooldownRowPrefix, StringComparison.OrdinalIgnoreCase) == true && name.Length > CooldownRowPrefix.Length)
        {
            row = new LaneRow(LaneRowKind.Cooldown, name[CooldownRowPrefix.Length..]);
        }
        else if (TryNamed(name, out LaneRowKind kind) && kind != LaneRowKind.Cooldown)
        {
            row = new LaneRow(kind);
        }

        return row is not null;
    }

    private static bool TryNamed<T>(string? name, out T value)
        where T : struct, Enum
    {
        foreach (var known in Enum.GetValues<T>())
        {
            if (NameOf(known).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = known;
                return true;
            }
        }

        value = default;
        return false;
    }

    // What the file says each role leaves off. A name of no row or category is left out and said so, and the rest stand.
    private ImmutableDictionary<PartyRole, LaneFilters> LaneFiltersIn(ViewSettings settings)
    {
        var filters = ImmutableDictionary.CreateBuilder<PartyRole, LaneFilters>();
        foreach (var role in Enum.GetValues<PartyRole>())
        {
            var rows = Saved(settings.HiddenRows, role) is { } hidden ? Known<LaneRow>(hidden, TryRow, "hidden row") : [];
            var off = Saved(settings.CastCategoriesOff, role) is { } categories
                ? Known<CastCategory>(categories, TryNamed, "Casts category")
                : LaneFilters.Default.CategoriesOff;
            filters[role] = new LaneFilters(rows, off);
        }

        return filters.ToImmutable();
    }

    private static IReadOnlyList<string?>? Saved(IReadOnlyDictionary<string, IReadOnlyList<string?>?>? byRole, PartyRole role) =>
        byRole?.FirstOrDefault(item => item.Key.Equals(NameOf(role), StringComparison.OrdinalIgnoreCase)).Value;

    private ImmutableHashSet<T> Known<T>(IReadOnlyList<string?> names, NameParser<T> parse, string what)
    {
        var known = ImmutableHashSet.CreateBuilder<T>();
        foreach (var name in names)
        {
            if (parse(name, out var value))
            {
                known.Add(value);
            }
            else
            {
                logger.LogWarning("The saved {Setting} {Value} is not one, leaving it out", what, name);
            }
        }

        return known.ToImmutable();
    }

    private void ApplyLaneFilters(PartyRole role, LaneFilters filters) => ApplyLaneFilters(_laneFilters.SetItem(role, filters));

    private void ApplyLaneFilters(ImmutableDictionary<PartyRole, LaneFilters> filters)
    {
        var same = Enum.GetValues<PartyRole>().All(role => filters.GetValueOrDefault(role, LaneFilters.Default).Matches(LaneFiltersOf(role)));
        _laneFilters = filters;
        if (!same)
        {
            FiltersChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Task<bool> SaveHiddenSpellsAsync(CancellationToken cancellationToken) => SaveAsync(
        nameof(HiddenSpells),
        settings => settings with { HiddenSpells = [.. HiddenSpells.Select(spell => new HiddenSpellEntry(NameOf(spell.Side), spell.Name, spell.AbilityId))] },
        overtaken: null,
        cancellationToken);

    // The spells the file names. One it names badly is left out and said so, and the rest stand.
    private ImmutableArray<SpellKey> HiddenSpellsOf(IReadOnlyList<HiddenSpellEntry?>? entries)
    {
        var spells = new List<SpellKey>();
        foreach (var entry in entries ?? [])
        {
            if (entry is { Name: { } name }
                && Enum.GetValues<SpellSide>().Where(side => NameOf(side).Equals(entry.Side, StringComparison.OrdinalIgnoreCase)).ToArray() is [var side]
                && (name.Length > 0 || entry.AbilityId != 0))
            {
                spells.Add(SpellKey.Of(side, name, entry.AbilityId));
            }
            else
            {
                logger.LogWarning("A saved hidden spell names no spell, leaving it out");
            }
        }

        return [.. spells.Distinct()];
    }

    // As the settings file writes it.
    private static string NameOf<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();

    private void Apply(NearDeathThreshold threshold)
    {
        if (threshold != NearDeathAt)
        {
            NearDeathAt = threshold;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Apply(CooldownThreshold threshold)
    {
        if (threshold != CooldownFrom)
        {
            CooldownFrom = threshold;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyFollowMode(FollowMode mode)
    {
        if (mode != FollowMode)
        {
            FollowMode = mode;
            FollowModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplySpeed(PlaybackSpeed speed)
    {
        if (speed != Speed)
        {
            Speed = speed;
            SpeedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyMarkLook(ZoomedOutLook look, IconThreshold threshold)
    {
        if (look != ZoomedOut || threshold != IconsUpTo)
        {
            ZoomedOut = look;
            IconsUpTo = threshold;
            MarkLookChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyHiddenSpells(ImmutableArray<SpellKey> spells)
    {
        if (!spells.SequenceEqual(HiddenSpells))
        {
            HiddenSpells = spells;
            FiltersChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyShowAllCasts(bool showAllCasts)
    {
        if (showAllCasts != ShowAllCasts)
        {
            ShowAllCasts = showAllCasts;
            FiltersChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
