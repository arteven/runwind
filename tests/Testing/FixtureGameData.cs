using Runwind.Core.GameData;
using Runwind.Core.GameData.OmniCd;

namespace Runwind.Testing;

/// <summary>The committed game-data excerpts (<c>tests/fixtures/gamedata</c>).</summary>
public static class FixtureGameData
{
    /// <summary>The DB2 tables as wago.tools serves them, cut down to a few spells.</summary>
    public static string Db2Folder => Path.Combine(FixtureRuns.Root, "gamedata", "db2");

    public static InMemoryGameDataFiles Db2() => new(Db2Tables());

    /// <summary>The same tables as text, for a test that changes one.</summary>
    public static Dictionary<string, string> Db2Tables() =>
        Directory.GetFiles(Db2Folder, "*.csv").ToDictionary(file => Path.GetFileNameWithoutExtension(file), File.ReadAllText);

    /// <summary>
    /// OmniCD's spell list, cut down to a dozen spells (<c>tests/fixtures/gamedata/omnicd</c>). It is embedded in this assembly, since
    /// the design-data states of App serve it too.
    /// </summary>
    public static string OmniCdList
    {
        get
        {
            using var stream = typeof(FixtureGameData).Assembly.GetManifestResourceStream("omnicd/Spells_Mainline.lua")
                ?? throw new InvalidOperationException("The OmniCD excerpt is not embedded.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    /// <summary>The copy the cache would keep of <paramref name="files"/> of OmniCD's list: an empty one, that says nothing of any ability, for none.</summary>
    public static GameDataCopy OmniCdCopy(IReadOnlyDictionary<string, string>? files, string version, DateTimeOffset at)
    {
        var reader = new OmniCdGameDataReader(OmniCdExpectations.None);
        var read = reader.Read(new InMemoryGameDataFiles(files ?? EmptyOmniCd)) as GameDataRead.Copy
            ?? throw new InvalidOperationException("The sample OmniCD list fails its own check.");
        return new GameDataCopy(new GameDataCopyInfo(version, reader.Format, at, at), read.Content);
    }

    /// <summary>A list with no spell in it.</summary>
    public static IReadOnlyDictionary<string, string> EmptyOmniCd { get; } = new Dictionary<string, string> { ["Spells_Mainline"] = "E.spell_db = {\n}\n" };

    /// <summary>The files of the OmniCD download: the one list.</summary>
    public static IReadOnlyDictionary<string, string> OmniCd() => new Dictionary<string, string> { ["Spells_Mainline"] = OmniCdList };
}
