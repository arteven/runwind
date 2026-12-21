using System.Text.Json;
using System.Text.Json.Serialization;

namespace Runwind.Core.Settings;

/// <summary>
/// The recorder's settings. They live in a file of their own, apart from the view settings, so resetting the view
/// leaves them alone.
/// </summary>
/// <param name="AutoRecord">Whether Runwind records every key it sees start; null for off.</param>
/// <param name="RecordingsFolder">Where recordings go; null for the default folder.</param>
/// <param name="TailSeconds">How long the Recording runs on past a key's end, in seconds; null for the default.</param>
/// <param name="GraceMinutes">How long a player may be out of the dungeon before the key counts as abandoned, in minutes; null for the default.</param>
/// <param name="SilenceMinutes">How long the log may stay silent before the Recording stops, in minutes; null for the default.</param>
/// <param name="SizeCapGb">The most the Temporary recordings may take, in GB; null for the default.</param>
/// <param name="FreeSpaceFloorGb">The free space to keep on the recordings disk, in GB; null for the default.</param>
/// <param name="WowLogsFolder">The game's <c>Logs</c> folder, found from the folder the user chose; null when none is chosen.</param>
/// <param name="YourCharacters">The characters the user added by hand, by name, to the ones recorded Runs give; null for none.</param>
public sealed record RecorderSettings(
    [property: JsonPropertyName("autoRecord")] bool? AutoRecord = null,
    [property: JsonPropertyName("recordingsFolder")] string? RecordingsFolder = null,
    [property: JsonPropertyName("tailSeconds")] int? TailSeconds = null,
    [property: JsonPropertyName("graceMinutes")] int? GraceMinutes = null,
    [property: JsonPropertyName("silenceMinutes")] int? SilenceMinutes = null,
    [property: JsonPropertyName("wowLogsFolder")] string? WowLogsFolder = null,
    [property: JsonPropertyName("yourCharacters")] IReadOnlyList<string>? YourCharacters = null,
    [property: JsonPropertyName("sizeCapGb")] int? SizeCapGb = null,
    [property: JsonPropertyName("freeSpaceFloorGb")] int? FreeSpaceFloorGb = null)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    /// <summary>Reads settings; null when the bytes aren't valid settings JSON.</summary>
    public static RecorderSettings? TryParse(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonSerializer.Deserialize<RecorderSettings>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
