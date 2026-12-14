using System.Text.Json;
using System.Text.Json.Serialization;

namespace Runwind.Core.Settings;

/// <summary>The user's view settings. They live in their own file, never beside the credentials.</summary>
/// <param name="LogLevel">Minimum log level by name (<c>Debug</c>, <c>Information</c>, …); null for the default.</param>
/// <param name="VideoRender">How video is drawn: <c>OpenGl</c> or <c>Software</c> (see <see cref="VideoRenderModes.Resolve"/>); null for the default.</param>
/// <param name="NearDeathAt">The Near-death threshold, as a percentage of maximum health (see <see cref="Replay.NearDeathThreshold.FromPercent"/>); null for the default.</param>
/// <param name="CooldownFromSeconds">How long an ability must take to come back for its presses to be cooldown marks, in seconds (see <see cref="Replay.CooldownThreshold.FromSeconds"/>); null for the default.</param>
/// <param name="ShowAllCasts">Whether the Enemy row shows every cast, not only the ones that show by default; null for off.</param>
/// <param name="MouseWheel">What the mouse wheel does on the timeline: <c>zooms</c> or <c>pans</c> (see <see cref="MouseWheelMode"/>); null for the default.</param>
/// <param name="ZoomSpanMs">How much of a Run the timeline shows, in milliseconds: the last zoom used; null for none yet.</param>
/// <param name="FollowMode">How the timeline tracks the playhead: <c>page</c>, <c>scroll</c>, <c>edgescroll</c> or <c>stayput</c> (see <see cref="Settings.FollowMode"/>); null for the default.</param>
/// <param name="Speed">How fast the Replay plays, as a rate (see <see cref="Time.PlaybackSpeed.FromRate"/>); null for the default.</param>
/// <param name="ZoomedOut">What overlapping marks on the timeline become: <c>merge</c>, <c>bin</c> or <c>thin</c> (see <see cref="ZoomedOutLook"/>); null for the default.</param>
/// <param name="IconsUpToSeconds">The widest window that draws marks as icons, in seconds (see <see cref="IconThreshold.FromSeconds"/>); null for the default.</param>
/// <param name="HiddenSpells">The spells hidden everywhere, in the order they were hidden; null for none.</param>
/// <param name="HiddenRows">The rows hidden on the lanes of each role (<c>tank</c>, <c>healer</c>, <c>dps</c>): a <see cref="LaneRowKind"/> in lower case, or <c>cooldown:</c> and the ability for a tank's cooldown row. Null for none.</param>
/// <param name="CastCategoriesOff">For each role whose Casts row is filtered other than by default, the <see cref="CastCategory"/>s it leaves off, in lower case. Null for every role at its default.</param>
/// <param name="ToolPaths">The path the user set for a tool, by its name (see <see cref="Tools.ToolNames.Name"/>). Null for every tool looked up.</param>
public sealed record ViewSettings(
    [property: JsonPropertyName("logLevel")] string? LogLevel = null,
    [property: JsonPropertyName("videoRender")] string? VideoRender = null,
    [property: JsonPropertyName("nearDeathAt")] int? NearDeathAt = null,
    [property: JsonPropertyName("cooldownFromSeconds")] int? CooldownFromSeconds = null,
    [property: JsonPropertyName("showAllCasts")] bool? ShowAllCasts = null,
    [property: JsonPropertyName("mouseWheel")] string? MouseWheel = null,
    [property: JsonPropertyName("zoomSpanMs")] long? ZoomSpanMs = null,
    [property: JsonPropertyName("followMode")] string? FollowMode = null,
    [property: JsonPropertyName("speed")] double? Speed = null,
    [property: JsonPropertyName("zoomedOut")] string? ZoomedOut = null,
    [property: JsonPropertyName("iconsUpToSeconds")] int? IconsUpToSeconds = null,
    [property: JsonPropertyName("hiddenSpells")] IReadOnlyList<HiddenSpellEntry?>? HiddenSpells = null,
    [property: JsonPropertyName("hiddenRows")] IReadOnlyDictionary<string, IReadOnlyList<string?>?>? HiddenRows = null,
    [property: JsonPropertyName("castCategoriesOff")] IReadOnlyDictionary<string, IReadOnlyList<string?>?>? CastCategoriesOff = null,
    [property: JsonPropertyName("toolPaths")] IReadOnlyDictionary<string, string?>? ToolPaths = null)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    /// <summary>Reads settings; null when the bytes aren't valid settings JSON.</summary>
    public static ViewSettings? TryParse(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonSerializer.Deserialize<ViewSettings>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>A hidden spell as the settings file writes it (see <see cref="SpellKey"/>).</summary>
/// <param name="Side"><c>player</c> or <c>enemy</c>.</param>
/// <param name="Name">The ability's name, empty when the Log has none.</param>
/// <param name="AbilityId">The id of an ability with no name; 0 for one with a name.</param>
public sealed record HiddenSpellEntry(
    [property: JsonPropertyName("side")] string? Side,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("abilityId")] int AbilityId = 0);
