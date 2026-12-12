namespace Runwind.Testing;

/// <summary>The committed game-data excerpts (<c>tests/fixtures/gamedata</c>).</summary>
public static class FixtureGameData
{
    /// <summary>The DB2 tables as wago.tools serves them, cut down to a few spells.</summary>
    public static string Db2Folder => Path.Combine(FixtureRuns.Root, "gamedata", "db2");

    public static InMemoryGameDataFiles Db2() => InMemoryGameDataFiles.Folder(Db2Folder);
}
