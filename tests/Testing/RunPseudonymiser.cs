using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Runwind.Testing;

/// <summary>
/// Makes a real Raider.IO run-details response safe to commit as a test fixture (CODING_STANDARDS.md,
/// Tests → Fixtures). Character names become stable fake names (<c>Healer1</c>, <c>Tank1</c>,
/// <c>Dps1</c>…), guild names, Battle.net tags (the names under <c>loggedSources</c>), Twitch channel
/// names and Twitch video ids are replaced, and so are the links built from them. Structure,
/// timings and ids stay. What it replaced is returned as a deny-list of hashes, so a test can fail on
/// any real name that survives.
/// </summary>
public static class RunPseudonymiser
{
    public static Result Apply(byte[] raw)
    {
        var root = JsonNode.Parse(raw) ?? throw new FormatException("Not JSON.");
        var denied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var characters = NameCharacters(root, denied);

        string Character(string name) => characters.TryGetValue(name, out var fake) ? fake : throw new InvalidOperationException($"A character the roster doesn't have: a name in the response is not one of the party.");

        var guilds = new Dictionary<string, string>(StringComparer.Ordinal);
        var loggers = new Dictionary<string, string>(StringComparer.Ordinal);
        var channels = new Dictionary<string, string>(StringComparer.Ordinal);
        var videoIds = new Dictionary<string, string>(StringComparer.Ordinal);

        string Fake(Dictionary<string, string> map, string real, string prefix, int first = 1)
        {
            denied.Add(real);
            if (!map.TryGetValue(real, out var fake))
            {
                fake = prefix + (map.Count + first);
                map[real] = fake;
            }

            return fake;
        }

        Walk(root, node =>
        {
            if (node is not JsonObject obj)
            {
                return;
            }

            // A character: has a name and a class.
            if (obj["name"] is JsonValue && obj["class"] is JsonObject && obj["name"]!.GetValue<string>() is { } realName)
            {
                obj["name"] = Character(realName);
                if (obj["path"] is JsonValue path && path.TryGetValue<string>(out var characterPath))
                {
                    obj["path"] = ReplaceLastSegment(characterPath, realName, Character(realName));
                }

                if (obj["stream"] is JsonObject stream)
                {
                    foreach (var (key, value) in stream.ToArray())
                    {
                        if (value is JsonValue leaf && leaf.TryGetValue<string>(out var channel))
                        {
                            stream[key] = Fake(channels, channel, "channel");
                        }
                    }
                }
            }

            // A guild: has a name and a guild path.
            if (obj["path"] is JsonValue guildPath && guildPath.TryGetValue<string>(out var guildPathText)
                && guildPathText.StartsWith("/guilds/", StringComparison.Ordinal) && obj["name"] is JsonValue guildName && guildName.TryGetValue<string>(out var realGuild))
            {
                var fake = Fake(guilds, realGuild, "Guild");
                obj["name"] = fake;
                if (obj["displayName"] is JsonValue display && display.TryGetValue<string>(out var realDisplay))
                {
                    denied.Add(realDisplay);
                    obj["displayName"] = fake;
                }

                obj["path"] = ReplaceLastSegment(guildPathText, realGuild, fake);
            }

            // Raider.IO's "logged by" entries: the tag of whoever uploaded the Log, and the character.
            if (obj["characterName"] is JsonValue loggedBy && loggedBy.TryGetValue<string>(out var loggedCharacter))
            {
                obj["characterName"] = Character(loggedCharacter);
                if (obj["name"] is JsonValue tag && tag.TryGetValue<string>(out var realTag))
                {
                    obj["name"] = Fake(loggers, realTag, "Logger");
                }

                if (obj["avatar"] is JsonValue)
                {
                    obj["avatar"] = string.Empty;
                }
            }

            // A video: Twitch ids and thumbnails say whose channel it is.
            if (obj["videoType"] is JsonValue type && type.TryGetValue<string>(out var videoType) && obj.ContainsKey("videoId"))
            {
                if (videoType.Equals("twitch", StringComparison.OrdinalIgnoreCase) && obj["videoId"] is JsonValue id)
                {
                    var realId = id.ToString();
                    obj["videoId"] = Fake(videoIds, realId, "20000000", first: 10);
                }

                if (obj.ContainsKey("thumbnailUrl"))
                {
                    obj["thumbnailUrl"] = null;
                }
            }
        });

        return new Result(Encoding.UTF8.GetBytes(root.ToJsonString()), [.. denied.Where(name => name.Length > 0).Select(Hash).Order(StringComparer.Ordinal)]);
    }

    /// <summary>The hash a deny-list holds for a name: SHA-256 of its lower-cased UTF-8, in hex.</summary>
    public static string Hash(string name) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToLowerInvariant())));

    /// <summary>
    /// The deny-listed names that appear in <paramref name="json"/>: as a whole string, or as one
    /// segment of a path in a string. Never returns the real names it finds as hashes' preimages:
    /// the caller gets the hashes of what matched.
    /// </summary>
    public static IReadOnlyList<string> FindDenied(ReadOnlySpan<byte> json, IReadOnlySet<string> denyList)
    {
        var node = JsonNode.Parse(json);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Walk(node, current =>
        {
            if (current is JsonValue value && value.TryGetValue<string>(out var text))
            {
                foreach (var candidate in Candidates(text))
                {
                    var hash = Hash(candidate);
                    if (denyList.Contains(hash))
                    {
                        found.Add(hash);
                    }
                }
            }
        });

        return [.. found];
    }

    private static IEnumerable<string> Candidates(string text)
    {
        yield return text;
        foreach (var segment in text.Split('/', '?', '&', '='))
        {
            if (segment.Length > 0 && segment != text)
            {
                yield return segment;
                yield return Uri.UnescapeDataString(segment);
            }
        }
    }

    // Every roster entry gets a fake by role, in roster order: Tank1, Healer1, Dps1, Dps2, Dps3.
    private static Dictionary<string, string> NameCharacters(JsonNode root, HashSet<string> denied)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>();
        foreach (var entry in root["roster"]?.AsArray() ?? [])
        {
            var name = entry?["character"]?["name"]?.GetValue<string>();
            if (name is null || map.ContainsKey(name))
            {
                continue;
            }

            var prefix = entry!["role"]?.GetValue<string>() switch
            {
                "tank" => "Tank",
                "healer" => "Healer",
                _ => "Dps",
            };
            counts[prefix] = counts.GetValueOrDefault(prefix) + 1;
            map[name] = prefix + counts[prefix];
            denied.Add(name);
        }

        // A character in the response who isn't in the party (a Footage's point of view, say).
        var others = 0;
        Walk(root, node =>
        {
            if (node is JsonObject obj && obj["class"] is JsonObject && obj["name"] is JsonValue value && value.TryGetValue<string>(out var name) && !map.ContainsKey(name))
            {
                map[name] = "Player" + ++others;
                denied.Add(name);
            }
        });

        return map;
    }

    private static string ReplaceLastSegment(string path, string real, string fake)
    {
        var segments = path.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i] == real || segments[i] == Uri.EscapeDataString(real) || Uri.UnescapeDataString(segments[i]) == real)
            {
                segments[i] = fake;
            }
        }

        return string.Join('/', segments);
    }

    private static void Walk(JsonNode? node, Action<JsonNode> visit)
    {
        switch (node)
        {
            case JsonObject obj:
                visit(obj);
                foreach (var child in obj.Select(pair => pair.Value).ToArray())
                {
                    Walk(child, visit);
                }

                break;
            case JsonArray array:
                foreach (var child in array.ToArray())
                {
                    Walk(child, visit);
                }

                break;
            case JsonValue value:
                visit(value);
                break;
        }
    }

    /// <param name="Body">The response with every name replaced.</param>
    /// <param name="DeniedHashes">Hashes (<see cref="Hash"/>) of what was replaced, sorted.</param>
    public sealed record Result(byte[] Body, IReadOnlyList<string> DeniedHashes);
}
