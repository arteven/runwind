using System.Text.Json.Nodes;

namespace Runwind.Core;

/// <summary>
/// Typed reads from a parsed JSON file. A field that is missing or of the wrong kind throws a
/// <see cref="FormatException"/>, so a reader can tell a bad file from a bug.
/// </summary>
internal static class JsonFields
{
    public static JsonObject Object(JsonObject parent, string name) =>
        parent[name] as JsonObject ?? throw new FormatException($"'{name}' is missing");

    public static IEnumerable<JsonObject> Array(JsonObject parent, string name) =>
        (parent[name] as JsonArray ?? throw new FormatException($"'{name}' is missing"))
            .Select(item => item as JsonObject ?? throw new FormatException($"'{name}' holds a non-object"));

    public static string Str(JsonObject parent, string name) =>
        parent[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new FormatException($"'{name}' is missing");

    public static long Long(JsonObject parent, string name) =>
        parent[name] is JsonValue value && value.TryGetValue<long>(out var number) ? number : throw new FormatException($"'{name}' is missing");

    public static int Int(JsonObject parent, string name) =>
        Long(parent, name) is var number && number is >= int.MinValue and <= int.MaxValue ? (int)number : throw new FormatException($"'{name}' is out of range");

    /// <summary>An optional flag: false when absent, a <see cref="FormatException"/> when present but not a boolean.</summary>
    public static bool Bool(JsonObject parent, string name) =>
        parent[name] is null ? false : parent[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw new FormatException($"'{name}' is not true or false");
}
