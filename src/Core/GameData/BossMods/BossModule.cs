using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Runwind.Core.GameData.Db2;

namespace Runwind.Core.GameData.BossMods;

/// <summary>
/// What one BigWigs or LittleWigs module says: which instances and boss encounters it is for, and which spells it warns of.
/// </summary>
/// <param name="Zones">The instance ids <c>NewBoss</c> names.</param>
/// <param name="Encounters">The encounter ids <c>SetEncounterID</c> names; none for a trash module.</param>
/// <param name="Options">The spells <c>GetOptions</c> lists: the casts the module warns of.</param>
/// <param name="Auras">The spells <c>SetAuraData</c> lists: the debuffs it warns of.</param>
internal sealed record BossModule(ImmutableArray<int> Zones, ImmutableArray<int> Encounters, ImmutableArray<int> Options, ImmutableArray<int> Auras);

/// <summary>
/// Reads the modules of an addon's Lua file: the calls that declare a module and what it warns of. It reads data, not code,
/// wherever in the file the calls are, and passes over everything it doesn't know.
/// </summary>
internal static partial class BossModuleReader
{
    /// <summary>The modules <paramref name="lua"/> declares, and how many of their lists couldn't be read.</summary>
    public static (ImmutableArray<BossModule> Modules, int Unreadable) Read(string lua)
    {
        var text = WithoutComments(lua);
        var declarations = NewBoss().Matches(text);
        var modules = ImmutableArray.CreateBuilder<BossModule>(declarations.Count);
        var unreadable = 0;
        for (var index = 0; index < declarations.Count; index++)
        {
            var start = declarations[index].Index + declarations[index].Length;
            var end = index + 1 < declarations.Count ? declarations[index + 1].Index : text.Length;
            var body = text[start..end];

            // The zone is the second argument: a number, a table of them, or an expression that picks one.
            var arguments = Arguments(text, start);
            if (arguments.Count < 2)
            {
                unreadable++;
                continue;
            }

            modules.Add(new BossModule(
                Ids(arguments[1]),
                [.. SetEncounterId().Matches(body).SelectMany(call => Ids(call.Groups[1].Value)).Distinct()],
                Spells(body, OptionTables(body), everyItem: false, ref unreadable),
                Spells(body, SetAuraData().Matches(body).Select(call => call.Index + call.Length - 1), everyItem: true, ref unreadable)));
        }

        return (modules.ToImmutable(), unreadable);
    }

    // The spells of the tables whose braces are at these places. Each entry is a spell, or a table that starts with one; an
    // aura's may name several, one after another.
    private static ImmutableArray<int> Spells(string body, IEnumerable<int> braces, bool everyItem, ref int unreadable)
    {
        var spells = new SortedSet<int>();
        foreach (var brace in braces)
        {
            LuaTable table;
            try
            {
                table = LuaReader.ReadAt(body, brace);
            }
            catch (GameDataRejectedException)
            {
                unreadable++;
                continue;
            }

            foreach (var item in table.Items)
            {
                IEnumerable<object?> ids = item is LuaTable entry ? everyItem ? entry.Items : entry.Items.Take(1) : [item];

                // Negative numbers are the journal's section ids, and words are a module's own options.
                spells.UnionWith(ids.OfType<double>().Where(id => id is > 0 and <= int.MaxValue).Select(id => (int)id));
            }
        }

        return [.. spells];
    }

    // The braces of the tables each GetOptions returns. A module may define it more than once, one for each game it runs on.
    private static IEnumerable<int> OptionTables(string body)
    {
        foreach (Match function in GetOptions().Matches(body))
        {
            // It ends with the `end` that lines up with it.
            var indent = function.Groups[1].Value;
            var end = Regex.Match(body[(function.Index + function.Length)..], $@"^{indent}end\b", RegexOptions.Multiline);
            var length = end.Success ? end.Index : body.Length - function.Index - function.Length;
            foreach (Match returned in ReturnTable().Matches(body.Substring(function.Index + function.Length, length)))
            {
                yield return function.Index + function.Length + returned.Index + returned.Length - 1;
            }
        }
    }

    // The arguments of the call whose opening parenthesis is just before `start`, as they are written.
    private static List<string> Arguments(string text, int start)
    {
        var arguments = new List<string>();
        var nesting = 0;
        var from = start;
        for (var at = start; at < text.Length; at++)
        {
            switch (text[at])
            {
                case '"' or '\'':
                    at = EndOfString(text, at);
                    break;
                case '(' or '{':
                    nesting++;
                    break;
                case ')' when nesting == 0:
                    arguments.Add(text[from..at]);
                    return arguments;
                case ')' or '}':
                    nesting--;
                    break;
                case ',' when nesting == 0:
                    arguments.Add(text[from..at]);
                    from = at + 1;
                    break;
            }
        }

        return arguments;
    }

    // The positive whole numbers an argument names. A world boss's negative map is none.
    private static ImmutableArray<int> Ids(string argument) =>
    [
        .. Number().Matches(argument)
            .Select(match => int.TryParse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0),
    ];

    // The file with its comments blanked, so that none of them reads as a call or breaks a list off. Line breaks stay.
    private static string WithoutComments(string lua)
    {
        var text = new StringBuilder(lua.Length);
        for (var at = 0; at < lua.Length; at++)
        {
            var c = lua[at];
            if (c is '"' or '\'')
            {
                var close = EndOfString(lua, at);
                text.Append(lua, at, Math.Min(close + 1, lua.Length) - at);
                at = close;
            }
            else if (c == '-' && at + 1 < lua.Length && lua[at + 1] == '-')
            {
                var block = string.CompareOrdinal(lua, at + 2, "[[", 0, 2) == 0;
                var close = block ? lua.IndexOf("]]", at + 4, StringComparison.Ordinal) : lua.IndexOf('\n', at);
                var end = close < 0 ? lua.Length : block ? close + 2 : close;
                text.Append('\n', lua.AsSpan(at, end - at).Count('\n'));
                at = end - 1;
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    // Where the string that opens at `quote` closes, or the last character of a text it never does in.
    private static int EndOfString(string text, int quote)
    {
        for (var at = quote + 1; at < text.Length; at++)
        {
            if (text[at] == '\\')
            {
                at++;
            }
            else if (text[at] == text[quote] || text[at] == '\n')
            {
                return at;
            }
        }

        return text.Length - 1;
    }

    [GeneratedRegex(@"BigWigs\s*:\s*NewBoss\s*\(")]
    private static partial Regex NewBoss();

    [GeneratedRegex(@":\s*SetEncounterID\s*\(((?:[^()]|\([^()]*\))*)\)")]
    private static partial Regex SetEncounterId();

    [GeneratedRegex(@":\s*SetAuraData\s*\(\s*\{")]
    private static partial Regex SetAuraData();

    [GeneratedRegex(@"^([ \t]*)function\s+\w+\s*[:.]\s*GetOptions\s*\(", RegexOptions.Multiline)]
    private static partial Regex GetOptions();

    [GeneratedRegex(@"\breturn\s*\{")]
    private static partial Regex ReturnTable();

    [GeneratedRegex(@"(?<![\w.\-])\d+(?![\w.])")]
    private static partial Regex Number();
}
