using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Runwind.Core.Footage;
using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.Runs;

/// <summary>
/// Reads the body of Raider.IO's run-details call into <see cref="RunFacts"/>. The only place that
/// knows Raider.IO's field names. Fields the app doesn't use are ignored, and Footage of a platform
/// the app can't play is left out.
/// </summary>
public static class RaiderIoRunParser
{
    public static RunFactsResult Parse(RunOrigin.RaiderIo origin, ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new RunFactsResult.Unreadable("The response is not a JSON object");
            }

            var dungeon = Text(root, "dungeon", "name");
            var level = Number(root, "mythic_level");
            var clearMs = Number(root, "clear_time_ms");
            var timerMs = Number(root, "keystone_time_ms");
            var chests = Number(root, "num_chests");
            var completedText = Text(root, "completed_at");
            if (dungeon is null || level is null || clearMs is null || timerMs is null || chests is null || completedText is null)
            {
                return new RunFactsResult.Unreadable("The response lacks the dungeon, level, times, chests or completion date");
            }

            if (!DateTimeOffset.TryParse(completedText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var completedAt))
            {
                return new RunFactsResult.Unreadable("The completion date is not a date");
            }

            var roster = ReadRoster(root);
            if (roster.Length == 0)
            {
                return new RunFactsResult.Unreadable("The response has no roster");
            }

            Outcome outcome = chests.Value > 0 ? new Outcome.Timed((int)chests.Value) : new Outcome.OverTime();
            return new RunFactsResult.Parsed(new RunFacts(
                origin,
                dungeon,
                (int)level.Value,
                completedAt,
                Region(root),
                roster,
                TimeSpan.FromMilliseconds(clearMs.Value),
                TimeSpan.FromMilliseconds(timerMs.Value),
                outcome,
                ReadLoggers(root),
                ReadFootage(root),
                ReadCharacters(root))
            {
                // The dungeon is an object here: its name was read from it.
                MapId = (int)(Number(root.GetProperty("dungeon"), "map_challenge_mode_id") ?? 0),
            });
        }
        catch (JsonException ex)
        {
            return new RunFactsResult.Unreadable($"The response is not valid JSON: {ex.Message}");
        }
    }

    private static ImmutableArray<RosterMember> ReadRoster(JsonElement root)
    {
        var members = ImmutableArray.CreateBuilder<RosterMember>();
        foreach (var entry in Array(root, "roster"))
        {
            if (!entry.TryGetProperty("character", out var character) || Text(character, "name") is not { } name)
            {
                continue;
            }

            var role = Text(entry, "role") switch
            {
                "tank" => PartyRole.Tank,
                "healer" => PartyRole.Healer,
                _ => PartyRole.Dps,
            };
            var className = Text(character, "class", "name") ?? string.Empty;
            members.Add(new RosterMember(
                name,
                role,
                Text(character, "spec", "name") ?? string.Empty,
                className,
                Text(character, "class", "slug") ?? className.ToLowerInvariant().Replace(' ', '-'))
            {
                Realm = Text(character, "realm", "slug") ?? string.Empty,
            });
        }

        return members.ToImmutable();
    }

    // A character without a region or realm has no page anywhere, so it isn't listed.
    private static ImmutableArray<RunCharacter> ReadCharacters(JsonElement root)
    {
        var characters = ImmutableArray.CreateBuilder<RunCharacter>();
        foreach (var entry in Array(root, "roster"))
        {
            if (entry.TryGetProperty("character", out var character)
                && Text(character, "name") is { } name
                && Text(character, "region", "slug") is { Length: > 0 } region
                && Text(character, "realm", "slug") is { Length: > 0 } realm)
            {
                characters.Add(new RunCharacter(name, region, realm));
            }
        }

        return characters.ToImmutable();
    }

    private static string Region(JsonElement root)
    {
        foreach (var entry in Array(root, "roster"))
        {
            if (entry.TryGetProperty("character", out var character) && Text(character, "region", "short_name") is { Length: > 0 } region)
            {
                return region;
            }
        }

        return string.Empty;
    }

    private static ImmutableArray<string> ReadLoggers(JsonElement root) =>
        [.. Array(root, "loggedSources")
            .Select(source => Text(source, "characterName"))
            .OfType<string>()
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)];

    private static ImmutableArray<FootageOffer> ReadFootage(JsonElement root)
    {
        var offers = ImmutableArray.CreateBuilder<FootageOffer>();
        foreach (var video in Array(root, "videos"))
        {
            var platform = Text(video, "videoType")?.ToLowerInvariant() switch
            {
                "twitch" => FootagePlatform.Twitch,
                "youtube" => FootagePlatform.YouTube,
                _ => (FootagePlatform?)null,
            };
            if (platform is null || VideoId(video) is not { Length: > 0 } videoId)
            {
                continue;
            }

            FootageTime? twitchStart = platform == FootagePlatform.Twitch && Double(video, "startVideoTimeSeconds") is { } seconds
                ? FootageTime.FromSeconds(seconds)
                : null;
            offers.Add(new FootageOffer(FootageLocator.For(platform.Value, videoId), twitchStart, Text(video, "character", "name") ?? string.Empty));
        }

        return offers.ToImmutable();
    }

    // Twitch ids are numbers on some responses and text on others.
    private static string? VideoId(JsonElement video) =>
        video.TryGetProperty("videoId", out var id)
            ? id.ValueKind switch
            {
                JsonValueKind.String => id.GetString(),
                JsonValueKind.Number => id.GetRawText(),
                _ => null,
            }
            : null;

    private static IEnumerable<JsonElement> Array(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

    private static string? Text(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }

    private static long? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    private static double? Double(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : null;
}

/// <summary>What reading a response gave.</summary>
public abstract record RunFactsResult
{
    private RunFactsResult() { }

    /// <param name="Facts">What the Run is.</param>
    /// <param name="Events">
    /// What happened in the Run, when reading the facts read the Log too (a recorded Run's facts come from its Log slice, so the
    /// events come with them); null when the Log is read on its own.
    /// </param>
    public sealed record Parsed(RunFacts Facts, CombatEvents? Events = null) : RunFactsResult;

    /// <summary>The response is not what the origin is meant to send.</summary>
    public sealed record Unreadable(string Reason) : RunFactsResult;
}
