namespace Runwind.Core.Locations;

/// <summary>
/// Where Runwind keeps its files: the four base folders for data, config, cache and state.
/// </summary>
/// <remarks>
/// Linux follows the XDG base directory spec. Windows keeps data and config under
/// <c>%APPDATA%</c> and cache and state under <c>%LOCALAPPDATA%</c>. Pure: the caller reads the
/// environment and the home folder, so tests need no filesystem.
/// </remarks>
public sealed record AppLocations(string DataDir, string ConfigDir, string CacheDir, string StateDir)
{
    private const string LinuxFolder = "runwind";
    private const string WindowsFolder = "Runwind";

    /// <summary>The home folder a path is shortened against on screen (Linux); null where paths are shown whole.</summary>
    public string? HomeDir { get; init; }

    /// <summary>Warcraft Logs client id and secret. Kept apart from the view settings.</summary>
    public string CredentialsFile => Path.Combine(ConfigDir, "credentials.json");

    /// <summary>View settings. Resetting them never touches the credentials.</summary>
    public string ViewSettingsFile => Path.Combine(ConfigDir, "settings.json");

    /// <summary>The recorder's settings: auto-record, the recordings folder and the start/stop times. Kept apart from the view settings.</summary>
    public string RecorderSettingsFile => Path.Combine(ConfigDir, "recorder.json");

    /// <summary>Where recordings go until the user picks a folder: <c>Videos/Runwind</c> under the home folder.</summary>
    public string DefaultRecordingsDir
    {
        get => field ?? Path.Combine(DataDir, "recordings");
        init;
    }

    /// <summary>The Library: one folder per Run (ADR 0001).</summary>
    public string LibraryDir => Path.Combine(DataDir, "library");

    /// <summary>The downloaded game data: a disposable cache.</summary>
    public string GameDataDir => Path.Combine(CacheDir, "gamedata");

    /// <summary>The daily rolling log files.</summary>
    public string LogDir => Path.Combine(StateDir, "logs");

    /// <summary>A path as written on screen: <c>~</c> for the home folder it is under.</summary>
    public string Shorten(string path) =>
        HomeDir is { Length: > 1 } home && path.StartsWith(home, StringComparison.Ordinal) && path.Length > home.Length
            && (path[home.Length] == Path.DirectorySeparatorChar || path[home.Length] == Path.AltDirectorySeparatorChar)
            ? $"~{path[home.Length..]}"
            : path;

    /// <param name="isWindows">True for Windows layout, false for the XDG layout.</param>
    /// <param name="getEnvironmentVariable">Reads an environment variable; null when unset.</param>
    /// <param name="homeDir">The user's home folder, the XDG fallback root.</param>
    public static AppLocations Resolve(bool isWindows, Func<string, string?> getEnvironmentVariable, string homeDir)
    {
        if (isWindows)
        {
            var roaming = NonEmpty(getEnvironmentVariable("APPDATA")) ?? Path.Combine(homeDir, "AppData", "Roaming");
            var local = NonEmpty(getEnvironmentVariable("LOCALAPPDATA")) ?? Path.Combine(homeDir, "AppData", "Local");
            return new AppLocations(
                DataDir: Path.Combine(roaming, WindowsFolder),
                ConfigDir: Path.Combine(roaming, WindowsFolder),
                CacheDir: Path.Combine(local, WindowsFolder, "Cache"),
                StateDir: Path.Combine(local, WindowsFolder, "State"))
            {
                DefaultRecordingsDir = Path.Combine(homeDir, "Videos", WindowsFolder),
            };
        }

        return new AppLocations(
            DataDir: XdgDir(getEnvironmentVariable, "XDG_DATA_HOME", Path.Combine(homeDir, ".local", "share")),
            ConfigDir: XdgDir(getEnvironmentVariable, "XDG_CONFIG_HOME", Path.Combine(homeDir, ".config")),
            CacheDir: XdgDir(getEnvironmentVariable, "XDG_CACHE_HOME", Path.Combine(homeDir, ".cache")),
            StateDir: XdgDir(getEnvironmentVariable, "XDG_STATE_HOME", Path.Combine(homeDir, ".local", "state")))
        {
            HomeDir = homeDir,
            DefaultRecordingsDir = Path.Combine(homeDir, "Videos", WindowsFolder),
        };
    }

    // The XDG spec says a relative path in these variables is invalid and must be ignored.
    private static string XdgDir(Func<string, string?> getEnvironmentVariable, string variable, string fallback)
    {
        var value = NonEmpty(getEnvironmentVariable(variable));
        var root = value is not null && Path.IsPathRooted(value) ? value : fallback;
        return Path.Combine(root, LinuxFolder);
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
