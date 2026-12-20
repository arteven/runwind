using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class LogPseudonymiserTests
{
    private const string Tank = "Player-1402-0B5166BA";
    private const string Healer = "Player-1597-0FE457B5";
    private const string Stranger = "Player-3674-0AE1F308";

    private static string Info(string guid, int spec) => $"12/15/2026 23:43:17.1821  COMBATANT_INFO,{guid},0,235,479,48030,3757,0,0,0,0,1141,1141,1141,66,130,1012,1012,1012,167,1019,174,174,174,1347,{spec},[(71918,91425,1)],(1,2),[0,0],[],[]";

    private static string Log() => string.Join("\n",
        "12/15/2026 23:43:17.1821  CHALLENGE_MODE_START,\"Murder Row\",2813,587,18,[10,9,147]",
        Info(Healer, 264),
        Info(Tank, 73),
        $"12/15/2026 23:43:18.0001  SPELL_HEAL,{Healer},\"Mender-Tarrenmill\",0x511,0x0,{Tank},\"Shieldy-Draenor\",0x512,0x0,774,\"Rejuvenation\",0x8,{Healer},1,2",
        $"12/15/2026 23:43:19.0001  SPELL_CAST_SUCCESS,{Stranger},\"Passerby-Draenor\",0x548,0x0,{Healer},\"Mender-Tarrenmill\",0x511,0x0,1,\"Hi\",0x1,Pet-0-1-2-3-4-5,{Stranger}",
        "");

    [Fact]
    public void Players_become_fakes_by_role_in_the_order_of_their_COMBATANT_INFO_lines()
    {
        var text = LogPseudonymiser.Apply(Log()).Text;

        text.ShouldContain("\"Healer1-Realm1\"");
        text.ShouldContain("\"Tank1-Realm2\"");
        text.ShouldContain("\"Player1-Realm2\"");
        text.ShouldNotContain("Mender");
        text.ShouldNotContain("Shieldy");
        text.ShouldNotContain("Passerby");
        text.ShouldNotContain("Tarrenmill");
        text.ShouldNotContain("Draenor");
    }

    [Fact]
    public void Player_GUIDs_become_stable_fakes_everywhere_pet_owners_included()
    {
        var text = LogPseudonymiser.Apply(Log()).Text;

        new[] { Tank, Healer, Stranger }.ShouldAllBe(guid => !text.Contains(guid, StringComparison.Ordinal));
        System.Text.RegularExpressions.Regex.Matches(text, @"Player-\d+-[0-9A-F]{8}").Select(match => match.Value).Distinct().Count().ShouldBe(3);
        LogPseudonymiser.Apply(Log()).Text.ShouldBe(text);
    }

    [Fact]
    public void Stamps_spell_ids_and_creature_GUIDs_stay()
    {
        var text = LogPseudonymiser.Apply(Log()).Text;

        text.ShouldContain("12/15/2026 23:43:19.0001  SPELL_CAST_SUCCESS");
        text.ShouldContain(",1,\"Hi\",0x1,Pet-0-1-2-3-4-5,");
        text.ShouldContain(",774,\"Rejuvenation\",0x8,");
        text.ShouldContain("CHALLENGE_MODE_START,\"Murder Row\",2813,587,18,[10,9,147]");
    }

    [Fact]
    public void What_it_replaced_is_returned_as_hashes_and_the_deny_list_finds_it_in_the_original_only()
    {
        var result = LogPseudonymiser.Apply(Log());
        var denyList = result.DeniedHashes.ToHashSet();

        denyList.ShouldContain(RunPseudonymiser.Hash("Mender"));
        denyList.ShouldContain(RunPseudonymiser.Hash("Tarrenmill"));
        denyList.ShouldContain(RunPseudonymiser.Hash("Passerby-Draenor"));
        LogPseudonymiser.FindDenied(System.Text.Encoding.UTF8.GetBytes(Log()), denyList).ShouldNotBeEmpty();
        LogPseudonymiser.FindDenied(System.Text.Encoding.UTF8.GetBytes(result.Text), denyList).ShouldBeEmpty();
    }
}
