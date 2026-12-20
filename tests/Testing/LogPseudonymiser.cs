using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// Makes a slice of a real combat log safe to commit as a test fixture (CODING_STANDARDS.md, Tests → Fixtures). Players
/// become stable fakes by role in the order of their <c>COMBATANT_INFO</c> lines (<c>Tank1</c>, <c>Healer1</c>, <c>Dps1</c>…),
/// their realms become <c>Realm1</c>…, and their GUIDs, which name the player and their realm, become stable fakes, pet owners
/// included. Time stamps and spell ids stay. What it replaced is returned as a deny-list of hashes, so a test can fail on any
/// real name that survives.
/// </summary>
public static partial class LogPseudonymiser
{
    [GeneratedRegex("""(Player-\d+-[0-9A-F]{8}),"([^"]*)",""")]
    private static partial Regex NamedPlayer();

    [GeneratedRegex(@"Player-\d+-[0-9A-F]{8}")]
    private static partial Regex PlayerGuid();

    [GeneratedRegex("""(Player-\d+-[0-9A-F]{8})(,"([^"]*)",)?""")]
    private static partial Regex PlayerWithName();

    [GeneratedRegex("\"([^\"]*)\"")]
    private static partial Regex Quoted();

    // The spec is the last number before the first "[" of a COMBATANT_INFO line.
    [GeneratedRegex(@",(\d+),\[")]
    private static partial Regex SpecBeforeTalents();

    public static LogResult Apply(string text)
    {
        var realNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in NamedPlayer().Matches(text))
        {
            realNames.TryAdd(match.Groups[1].Value, match.Groups[2].Value);
        }

        var fakes = new Dictionary<string, (string Guid, string Name)>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var realms = new Dictionary<string, string>(StringComparer.Ordinal);
        var denied = new SortedSet<string>(StringComparer.Ordinal);

        string FakeRealm(string realm) =>
            realm.Length == 0 ? string.Empty : realms.TryGetValue(realm, out var fake) ? fake : realms[realm] = "Realm" + (realms.Count + 1).ToString(CultureInfo.InvariantCulture);

        (string Guid, string Name) Fake(string guid, string prefix)
        {
            if (fakes.TryGetValue(guid, out var known))
            {
                return known;
            }

            counts[prefix] = counts.GetValueOrDefault(prefix) + 1;
            var real = realNames.GetValueOrDefault(guid, string.Empty);
            var dash = real.IndexOf('-', StringComparison.Ordinal);
            var name = dash > 0 ? real[..dash] : real;
            var realm = dash > 0 ? real[(dash + 1)..] : string.Empty;
            foreach (var secret in new[] { real, name, realm })
            {
                if (secret.Length > 0)
                {
                    denied.Add(RunPseudonymiser.Hash(secret));
                }
            }

            var index = fakes.Count + 1;
            var fakeName = prefix + counts[prefix].ToString(CultureInfo.InvariantCulture);
            var fakeRealm = FakeRealm(realm);
            var realmNumber = fakeRealm.Length > 0 ? int.Parse(fakeRealm["Realm".Length..], CultureInfo.InvariantCulture) : 0;
            var fakeGuid = $"Player-{9000 + realmNumber}-{index:X8}";
            return fakes[guid] = (fakeGuid, fakeRealm.Length > 0 ? $"{fakeName}-{fakeRealm}" : fakeName);
        }

        // The party first, by role, in the order the game lists them.
        foreach (var line in text.Split('\n'))
        {
            if (!line.Contains("  COMBATANT_INFO,", StringComparison.Ordinal))
            {
                continue;
            }

            var guid = PlayerGuid().Match(line);
            var spec = SpecBeforeTalents().Match(line);
            if (guid.Success && spec.Success && int.TryParse(spec.Groups[1].Value, CultureInfo.InvariantCulture, out var specId))
            {
                Fake(guid.Value, Specializations.Find(specId)?.Role switch
                {
                    PartyRole.Tank => "Tank",
                    PartyRole.Healer => "Healer",
                    _ => "Dps",
                });
            }
        }

        // One pass over every player GUID, so that a fake is never taken for a real one; a GUID that is followed by its name gets that too.
        var result = PlayerWithName().Replace(text, match =>
        {
            var fake = Fake(match.Groups[1].Value, "Player");
            return match.Groups[2].Success ? $"{fake.Guid},\"{fake.Name}\"," : fake.Guid;
        });
        return new LogResult(result, [.. denied]);
    }

    /// <summary>
    /// The deny-listed names that appear in a combat log's text: as a whole quoted string, or as the name or the realm of a
    /// <c>Name-Realm</c> one. Returns the hashes of what matched, never the names.
    /// </summary>
    public static IReadOnlyList<string> FindDenied(ReadOnlySpan<byte> text, IReadOnlySet<string> denyList)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Quoted().Matches(Encoding.UTF8.GetString(text)))
        {
            var quoted = match.Groups[1].Value;
            if (!seen.Add(quoted))
            {
                continue;
            }

            foreach (var candidate in quoted.Split('-').Append(quoted))
            {
                var hash = RunPseudonymiser.Hash(candidate);
                if (candidate.Length > 0 && denyList.Contains(hash))
                {
                    found.Add(hash);
                }
            }
        }

        return [.. found];
    }

    /// <param name="Text">The log with every name and player GUID replaced.</param>
    /// <param name="DeniedHashes">Hashes (<see cref="RunPseudonymiser.Hash"/>) of what was replaced, sorted.</param>
    public sealed record LogResult(string Text, IReadOnlyList<string> DeniedHashes);
}
