using Runwind.Core.Locations;
using Shouldly;

namespace Runwind.Core.Tests;

public class AppLocationsTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] variables) =>
        name => variables.Where(v => v.Name == name).Select(v => v.Value).FirstOrDefault();

    [Fact]
    public void Linux_falls_back_to_the_XDG_defaults_under_home()
    {
        var home = Path.Combine(Path.DirectorySeparatorChar.ToString(), "home", "ada");

        var locations = AppLocations.Resolve(isWindows: false, Env(), home);

        locations.DataDir.ShouldBe(Path.Combine(home, ".local", "share", "runwind"));
        locations.ConfigDir.ShouldBe(Path.Combine(home, ".config", "runwind"));
        locations.CacheDir.ShouldBe(Path.Combine(home, ".cache", "runwind"));
        locations.StateDir.ShouldBe(Path.Combine(home, ".local", "state", "runwind"));
    }

    [Fact]
    public void Linux_honours_the_XDG_variables()
    {
        var root = Path.Combine(Path.DirectorySeparatorChar.ToString(), "xdg");

        var locations = AppLocations.Resolve(
            isWindows: false,
            Env(("XDG_DATA_HOME", Path.Combine(root, "d")), ("XDG_CONFIG_HOME", Path.Combine(root, "c")),
                ("XDG_CACHE_HOME", Path.Combine(root, "k")), ("XDG_STATE_HOME", Path.Combine(root, "s"))),
            "/home/ada");

        locations.DataDir.ShouldBe(Path.Combine(root, "d", "runwind"));
        locations.ConfigDir.ShouldBe(Path.Combine(root, "c", "runwind"));
        locations.CacheDir.ShouldBe(Path.Combine(root, "k", "runwind"));
        locations.StateDir.ShouldBe(Path.Combine(root, "s", "runwind"));
    }

    [Fact]
    public void Linux_ignores_a_relative_XDG_variable_as_the_spec_says()
    {
        var home = Path.Combine(Path.DirectorySeparatorChar.ToString(), "home", "ada");

        var locations = AppLocations.Resolve(isWindows: false, Env(("XDG_CONFIG_HOME", "relative/path")), home);

        locations.ConfigDir.ShouldBe(Path.Combine(home, ".config", "runwind"));
    }

    [Fact]
    public void Windows_puts_data_and_config_in_roaming_app_data_and_cache_and_state_in_local()
    {
        var locations = AppLocations.Resolve(isWindows: true, Env(("APPDATA", "roaming"), ("LOCALAPPDATA", "local")), "home");

        locations.DataDir.ShouldBe(Path.Combine("roaming", "Runwind"));
        locations.ConfigDir.ShouldBe(Path.Combine("roaming", "Runwind"));
        locations.CacheDir.ShouldStartWith(Path.Combine("local", "Runwind"));
        locations.StateDir.ShouldStartWith(Path.Combine("local", "Runwind"));
    }

    [Fact]
    public void Credentials_and_view_settings_are_separate_files_in_the_config_folder()
    {
        var home = Path.Combine(Path.DirectorySeparatorChar.ToString(), "home", "ada");

        var locations = AppLocations.Resolve(isWindows: false, Env(), home);

        locations.CredentialsFile.ShouldNotBe(locations.ViewSettingsFile);
        Path.GetDirectoryName(locations.CredentialsFile).ShouldBe(locations.ConfigDir);
        Path.GetDirectoryName(locations.ViewSettingsFile).ShouldBe(locations.ConfigDir);
    }

    [Fact]
    public void Logs_go_under_the_state_folder()
    {
        var locations = AppLocations.Resolve(isWindows: false, Env(), "/home/ada");

        locations.LogDir.ShouldStartWith(locations.StateDir);
    }

    [Fact]
    public void A_Linux_path_under_home_is_written_from_the_tilde_and_any_other_whole()
    {
        var root = Path.DirectorySeparatorChar.ToString();
        var home = Path.Combine(root, "home", "ada");
        var locations = AppLocations.Resolve(isWindows: false, Env(), home);

        locations.Shorten(locations.ConfigDir).ShouldBe(Path.Combine("~", ".config", "runwind"));
        locations.Shorten(Path.Combine(root, "home", "adam", "runwind")).ShouldBe(Path.Combine(root, "home", "adam", "runwind"));
        locations.Shorten(Path.Combine(root, "srv", "runwind")).ShouldBe(Path.Combine(root, "srv", "runwind"));
    }

    [Fact]
    public void A_Windows_path_is_written_whole()
    {
        var locations = AppLocations.Resolve(isWindows: true, Env(), "C:\\Users\\ada");

        locations.Shorten(locations.LibraryDir).ShouldBe(locations.LibraryDir);
    }
}
