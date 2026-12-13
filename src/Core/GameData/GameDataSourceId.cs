namespace Runwind.Core.GameData;

/// <summary>
/// One of the places game data comes from. A closed type: a new source is a new case here, with an
/// <see cref="IGameDataSource"/> that fetches it and an <see cref="IGameDataReader"/> that reads it.
/// </summary>
public sealed record GameDataSourceId
{
    /// <summary>The game's own DB2 tables, as wago.tools serves them.</summary>
    public static readonly GameDataSourceId Db2 = new("db2", "DB2 (wago.tools)", "Game data", "wago.tools", "build ");

    /// <summary>The OmniCD addon's spell list, as its GitHub mirror releases it.</summary>
    public static readonly GameDataSourceId OmniCd = new("omnicd", "OmniCD", "OmniCD", "github.com", "v");

    /// <summary>The boss modules of the BigWigs and LittleWigs addons, from their GitHub releases.</summary>
    public static readonly GameDataSourceId BossMods = new("bossmods", "BigWigs + LittleWigs", "BigWigs + LittleWigs", "github.com", "");

    /// <summary>The enemies and spells of each dungeon, from the Mythic Dungeon Tools (MDT) addon's GitHub releases.</summary>
    public static readonly GameDataSourceId Mdt = new("mdt", "Mythic Dungeon Tools", "Mythic Dungeon Tools", "github.com", "v");

    private GameDataSourceId(string key, string name, string settingsName, string host, string versionPrefix)
    {
        Key = key;
        Name = name;
        SettingsName = settingsName;
        Host = host;
        VersionPrefix = versionPrefix;
    }

    /// <summary>The source in the cache's folder names and in the app's log.</summary>
    public string Key { get; }

    /// <summary>The source's line in the status list.</summary>
    public string Name { get; }

    /// <summary>The source's line in Settings → Game data.</summary>
    public string SettingsName { get; }

    /// <summary>Who serves it, for the words of a failure.</summary>
    public string Host { get; }

    /// <summary>What a version is called where it stands alone: "build 12.1.7.71423".</summary>
    public string VersionPrefix { get; }

    public override string ToString() => Key;
}
