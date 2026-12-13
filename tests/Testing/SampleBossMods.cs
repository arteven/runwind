using System.Globalization;

namespace Runwind.Testing;

/// <summary>
/// Hand-written boss modules in the shape BigWigs' and LittleWigs' take. The real ones are all rights reserved, so no line
/// of theirs is committed: only the calls a module makes, and ids of the sample Runs.
/// </summary>
public static class SampleBossMods
{
    /// <summary>The instance Den of Nalorakk is, as the game and the Log number it.</summary>
    public const int DenOfNalorakk = 2825;

    /// <summary>A trash module of <paramref name="zone"/> that warns of these debuffs.</summary>
    public static string Trash(int zone, params int[] auras) =>
        $$"""
        local mod, CL = BigWigs:NewBoss("Sample Trash", {{Number(zone)}})
        if not mod then return end
        mod:SetTrashModule(true)

        mod:SetAuraData({
        {{Lines(auras, id => $"\t{{{Number(id)}, header = 1, dispel = \"bleed\", tip = CL.note:format(mod:SpellName({Number(id)}))}},")}}
        })
        """;

    /// <summary>A boss module of <paramref name="zone"/> for <paramref name="encounter"/> whose options are these abilities.</summary>
    public static string Boss(int zone, int encounter, params int[] options) =>
        $$"""
        local mod, CL = BigWigs:NewBoss("Sample Boss", {{Number(zone)}}, 1)
        if not mod then return end
        mod:SetEncounterID({{Number(encounter)}})

        function mod:GetOptions()
            return {
        {{Lines(options, id => $"\t\t{Number(id)}, -- an ability")}}
            }
        end
        """;

    /// <summary>A download holding these modules, each a file of LittleWigs; with none, one module that warns of nothing.</summary>
    public static IReadOnlyDictionary<string, string> Files(params string[] modules) => (modules.Length > 0 ? modules : [Trash(1)])
        .Select((module, index) => ($"LittleWigs/LittleWigs/Midnight/Sample/Module{Number(index + 1)}.lua", module))
        .ToDictionary(file => file.Item1, file => file.module);

    private static string Lines(IEnumerable<int> ids, Func<int, string> line) => string.Join('\n', ids.Select(line));

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
