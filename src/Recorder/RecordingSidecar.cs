using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Runwind.Recorder;

/// <summary>
/// <c>&lt;id&gt;.recording.json</c>, written next to a Recording's MP4 at the start line. It is what is needed to make the Run
/// from the video if Runwind dies before it does: where the key's lines are in the log and which clocks to read the video by.
/// Removed once the Run exists.
/// </summary>
/// <param name="RunId">The Run the Recording becomes: the video is named by it.</param>
/// <param name="StartedAt">The start line's stamp.</param>
/// <param name="LogFile">The combat log file the start line is in.</param>
/// <param name="StartOffset">The byte offset of the start line in that file.</param>
/// <param name="VideoClockMark">The wall-clock time of the video's first frame, in microseconds since 1970; null while it isn't known.</param>
/// <param name="CapturePid">The capture child's process id, so a leftover one can be found and stopped after a crash.</param>
/// <param name="VideoFile">
/// The name of the file the capture engine is writing the video to, in the recordings folder: it is the engine's own until the
/// recording ends, when it becomes the Run's id. Null when the engine didn't say, and the id's is then looked for.
/// </param>
public sealed record RecordingSidecar(string RunId, DateTimeOffset StartedAt, string LogFile, long StartOffset, long? VideoClockMark, int? CapturePid, string? VideoFile = null)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public const string Suffix = ".recording.json";

    /// <summary>The file's name for a Run.</summary>
    public static string FileNameOf(string runId) => runId + Suffix;

    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

    public static RecordingSidecar? Decode(byte[] bytes, ILogger logger)
    {
        try
        {
            return JsonSerializer.Deserialize<RecordingSidecar>(bytes, Options);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "A recording sidecar could not be read");
            return null;
        }
    }
}
