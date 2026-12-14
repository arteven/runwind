using System.Text;
using System.Text.Json.Nodes;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class RunPseudonymiserTests
{
    private const string Raw = """
        {
          "roster": [
            { "role": "dps", "character": { "name": "Zorp", "class": {"name":"Mage"}, "path": "/characters/eu/some-realm/Zorp", "stream": { "channel": "zorptv" } },
              "guild": { "name": "Real Guild", "displayName": "Real Guild", "path": "/guilds/eu/some-realm/Real%20Guild" } },
            { "role": "healer", "character": { "name": "Élodie", "class": {"name":"Priest"}, "path": "/characters/eu/some-realm/%C3%89lodie" } },
            { "role": "tank", "character": { "name": "Grum", "class": {"name":"Warrior"}, "path": "/characters/eu/some-realm/Grum" } }
          ],
          "videos": [
            { "videoType": "twitch", "videoId": "1234567890", "thumbnailUrl": "https://x/zorptv.jpg", "character": { "name": "Élodie", "class": {"name":"Priest"} } },
            { "videoType": "youtube", "videoId": "abcDEF12345", "character": { "name": "Grum", "class": {"name":"Warrior"} } }
          ],
          "loggedSources": [ { "name": "RealTag", "avatar": "https://x/a.png", "characterName": "Élodie", "anonymized": false } ],
          "dungeon": { "name": "Some Dungeon" }, "mythic_level": 12
        }
        """;

    private static JsonNode Apply(out RunPseudonymiser.Result result)
    {
        result = RunPseudonymiser.Apply(Encoding.UTF8.GetBytes(Raw));
        return JsonNode.Parse(result.Body)!;
    }

    [Fact]
    public void Characters_become_stable_fake_names_by_role_everywhere_they_appear()
    {
        var json = Apply(out _);

        json["roster"]![0]!["character"]!["name"]!.GetValue<string>().ShouldBe("Dps1");
        json["roster"]![1]!["character"]!["name"]!.GetValue<string>().ShouldBe("Healer1");
        json["roster"]![2]!["character"]!["name"]!.GetValue<string>().ShouldBe("Tank1");
        json["roster"]![0]!["character"]!["path"]!.GetValue<string>().ShouldBe("/characters/eu/some-realm/Dps1");
        json["roster"]![1]!["character"]!["path"]!.GetValue<string>().ShouldBe("/characters/eu/some-realm/Healer1");
        json["videos"]![0]!["character"]!["name"]!.GetValue<string>().ShouldBe("Healer1");
        json["loggedSources"]![0]!["characterName"]!.GetValue<string>().ShouldBe("Healer1");
    }

    [Fact]
    public void Guilds_battle_net_tags_and_Twitch_details_are_replaced()
    {
        var json = Apply(out _);

        json["roster"]![0]!["guild"]!["name"]!.GetValue<string>().ShouldBe("Guild1");
        json["roster"]![0]!["guild"]!["displayName"]!.GetValue<string>().ShouldBe("Guild1");
        json["roster"]![0]!["guild"]!["path"]!.GetValue<string>().ShouldBe("/guilds/eu/some-realm/Guild1");
        json["loggedSources"]![0]!["name"]!.GetValue<string>().ShouldBe("Logger1");
        json["loggedSources"]![0]!["avatar"]!.GetValue<string>().ShouldBeEmpty();
        json["roster"]![0]!["character"]!["stream"]!["channel"]!.GetValue<string>().ShouldBe("channel1");
        json["videos"]![0]!["videoId"]!.GetValue<string>().ShouldNotBe("1234567890");
        json["videos"]![0]!["thumbnailUrl"].ShouldBeNull();
    }

    [Fact]
    public void Structure_timings_and_YouTube_ids_stay()
    {
        var json = Apply(out _);

        json["videos"]![1]!["videoId"]!.GetValue<string>().ShouldBe("abcDEF12345");
        json["dungeon"]!["name"]!.GetValue<string>().ShouldBe("Some Dungeon");
        json["mythic_level"]!.GetValue<int>().ShouldBe(12);
    }

    [Fact]
    public void The_same_response_always_gives_the_same_result()
    {
        Apply(out var first);
        Apply(out var second);

        first.Body.ShouldBe(second.Body);
        first.DeniedHashes.ShouldBe(second.DeniedHashes);
    }

    [Fact]
    public void The_deny_list_finds_every_replaced_name_and_none_survives_in_the_output()
    {
        Apply(out var result);

        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("Zorp"));
        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("Élodie"));
        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("Real Guild"));
        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("RealTag"));
        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("zorptv"));
        result.DeniedHashes.ShouldContain(RunPseudonymiser.Hash("1234567890"));
        RunPseudonymiser.FindDenied(result.Body, result.DeniedHashes.ToHashSet()).ShouldBeEmpty();
        RunPseudonymiser.FindDenied(Encoding.UTF8.GetBytes(Raw), result.DeniedHashes.ToHashSet()).Count.ShouldBeGreaterThanOrEqualTo(6);
    }
}
