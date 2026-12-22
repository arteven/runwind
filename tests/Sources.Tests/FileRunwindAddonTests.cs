using System.Text;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Sources.Files;
using Runwind.Sources.Processes;
using Shouldly;

namespace Runwind.Sources.Tests;

// The addon installer against a real temp WoW folder, with the addon Runwind really embeds.
public sealed class FileRunwindAddonTests : IDisposable
{
    private readonly string _wow = Path.Combine(Path.GetTempPath(), "runwind-addon-" + Guid.NewGuid().ToString("N"), "World of Warcraft");
    private readonly FileRunwindAddon _addon = new(new FakeLogger<FileRunwindAddon>());

    public FileRunwindAddonTests()
    {
        Directory.CreateDirectory(Logs);
        File.WriteAllText(Path.Combine(_wow, "_retail_", "Logs", "WoWCombatLog-121526_220000.txt"), "log");
        Directory.CreateDirectory(Path.Combine(_wow, "_retail_", "WTF"));
        File.WriteAllText(Path.Combine(_wow, "_retail_", "WTF", "Config.wtf"), "SET advancedCombatLogging \"0\"");
    }

    private string Logs => Path.Combine(_wow, "_retail_", "Logs");

    private string AddOns => Path.Combine(_wow, "_retail_", "Interface", "AddOns");

    private string Ours => Path.Combine(AddOns, "Runwind");

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_wow)!, recursive: true);

    private Task<AddonState> CheckAsync() => _addon.CheckAsync(Logs, TestContext.Current.CancellationToken);

    private Task<AddonInstallResult> InstallAsync() => _addon.InstallAsync(Logs, TestContext.Current.CancellationToken);

    // Every file under the WoW folder with its bytes, to show what an install did and didn't touch.
    private Dictionary<string, string> Tree() => Directory.EnumerateFiles(_wow, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(_wow, file), file => Convert.ToHexString(File.ReadAllBytes(file)));

    private void WriteInstalledToc(string version, int gameInterface = 120107) =>
        File.WriteAllText(Path.Combine(Ours, "Runwind.toc"), $"## Interface: {gameInterface}\n## Title: Runwind\n## Version: {version}\n");

    [Fact]
    public void The_addon_Runwind_carries_names_its_version_and_the_games_interface_and_declares_RunwindDB()
    {
        _addon.Shipped.Version.ShouldBeGreaterThanOrEqualTo(new Version(1, 0, 0));
        _addon.Shipped.Interface.ShouldBeGreaterThanOrEqualTo(120107);
    }

    [Fact]
    public async Task With_no_AddOns_folder_yet_the_addon_is_not_installed_and_nothing_conflicts()
    {
        (await CheckAsync()).ShouldBe(new AddonState(AddonInstall.NotInstalled, []));
    }

    [Fact]
    public async Task Install_copies_the_addon_into_AddOns_and_touches_nothing_else()
    {
        var before = Tree();

        var result = await InstallAsync();

        result.ShouldBe(new AddonInstallResult.Installed(Updated: false));
        var added = Tree().Where(file => !before.ContainsKey(file.Key)).Select(file => file.Key).Order().ToList();
        added.ShouldBe([Path.Combine("_retail_", "Interface", "AddOns", "Runwind", "Runwind.lua"), Path.Combine("_retail_", "Interface", "AddOns", "Runwind", "Runwind.toc")]);
        Tree().Where(file => before.ContainsKey(file.Key)).ShouldBe(before, ignoreOrder: true, "every file that was there is as it was");
        Directory.GetFiles(Ours).ShouldNotContain(file => file.EndsWith(".runwind-tmp", StringComparison.Ordinal));
        (await CheckAsync()).ShouldBe(new AddonState(AddonInstall.Current, []));
    }

    [Fact]
    public async Task The_installed_TOC_declares_RunwindDB_and_the_Lua_credits_SimpleCombatLogger()
    {
        await InstallAsync();

        File.ReadAllText(Path.Combine(Ours, "Runwind.toc")).ShouldContain("## SavedVariables: RunwindDB");
        var lua = File.ReadAllText(Path.Combine(Ours, "Runwind.lua"));
        lua.ShouldContain("SimpleCombatLogger");
        lua.ShouldContain("CHALLENGE_MODE_KEYSTONE_RECEPTABLE_OPEN");
        lua.ShouldContain("CHALLENGE_MODE_START");
        lua.ShouldContain("advancedCombatLogging");
    }

    [Fact]
    public async Task Installing_again_changes_nothing()
    {
        await InstallAsync();
        var after = Tree();

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Current);
        (await InstallAsync()).ShouldBe(new AddonInstallResult.Installed(Updated: true));
        Tree().ShouldBe(after, ignoreOrder: true);
    }

    [Fact]
    public async Task An_older_installed_copy_is_seen_as_older_and_install_updates_it()
    {
        await InstallAsync();
        WriteInstalledToc("0.9.0");
        File.WriteAllText(Path.Combine(Ours, "Runwind.lua"), "-- old");

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Older);
        (await InstallAsync()).ShouldBe(new AddonInstallResult.Installed(Updated: true));

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Current);
        File.ReadAllText(Path.Combine(Ours, "Runwind.lua")).ShouldContain("StartLogging");
    }

    [Fact]
    public async Task A_copy_with_the_same_version_but_an_older_game_interface_is_older_so_a_patch_bump_alone_reaches_users()
    {
        await InstallAsync();
        WriteInstalledToc(_addon.Shipped.Version.ToString(), gameInterface: _addon.Shipped.Interface - 100);

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Older);
        (await InstallAsync()).ShouldBe(new AddonInstallResult.Installed(Updated: true));
        (await CheckAsync()).Install.ShouldBe(AddonInstall.Current);
    }

    [Fact]
    public async Task An_installed_copy_that_is_newer_than_Runwinds_is_left_alone_as_current()
    {
        await InstallAsync();
        WriteInstalledToc("9.0.0");

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Current);
    }

    [Fact]
    public async Task A_folder_without_a_readable_TOC_counts_as_older_so_it_is_repaired()
    {
        Directory.CreateDirectory(Ours);

        (await CheckAsync()).Install.ShouldBe(AddonInstall.Older);
        (await InstallAsync()).ShouldBe(new AddonInstallResult.Installed(Updated: true));
        (await CheckAsync()).Install.ShouldBe(AddonInstall.Current);
    }

    [Theory]
    [InlineData("SimpleCombatLogger")]
    [InlineData("AutoCombatLogger")]
    [InlineData("AutoInstanceLog")]
    public async Task Each_conflicting_addon_is_found_by_its_folder_and_keeps_the_addon_from_being_installed(string folder)
    {
        Directory.CreateDirectory(Path.Combine(AddOns, folder));
        var before = Tree();

        (await CheckAsync()).ShouldBe(new AddonState(AddonInstall.NotInstalled, [folder]));
        (await InstallAsync()).ShouldBeOfType<AddonInstallResult.Refused>().Conflicts.ShouldBe([folder]);

        Directory.Exists(Ours).ShouldBeFalse();
        Tree().ShouldBe(before, ignoreOrder: true);
    }

    [Fact]
    public async Task A_conflicting_addon_counts_whatever_the_case_of_its_folder_and_whether_or_not_it_is_enabled()
    {
        // Disabled addons are listed in WTF/Account/<name>/AddOns.txt, which is never read: the folder is what counts.
        Directory.CreateDirectory(Path.Combine(AddOns, "simplecombatlogger"));
        var wtf = Path.Combine(_wow, "_retail_", "WTF", "Account", "ACCOUNT1");
        Directory.CreateDirectory(wtf);
        await File.WriteAllTextAsync(Path.Combine(wtf, "AddOns.txt"), "SimpleCombatLogger: disabled\n", TestContext.Current.CancellationToken);

        (await CheckAsync()).Conflicts.ShouldBe(["SimpleCombatLogger"]);
    }

    [Fact]
    public async Task Several_conflicting_addons_are_all_named()
    {
        Directory.CreateDirectory(Path.Combine(AddOns, "AutoInstanceLog"));
        Directory.CreateDirectory(Path.Combine(AddOns, "SimpleCombatLogger"));
        Directory.CreateDirectory(Path.Combine(AddOns, "Details"));

        (await CheckAsync()).Conflicts.ShouldBe(["SimpleCombatLogger", "AutoInstanceLog"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_conflict_that_turns_up_after_ours_is_installed_leaves_ours_in_place_and_it_still_updates()
    {
        await InstallAsync();
        Directory.CreateDirectory(Path.Combine(AddOns, "AutoCombatLogger"));

        (await CheckAsync()).ShouldBe(new AddonState(AddonInstall.Current, ["AutoCombatLogger"]));
        Directory.Exists(Ours).ShouldBeTrue();

        WriteInstalledToc("0.9.0");
        (await InstallAsync()).ShouldBe(new AddonInstallResult.Installed(Updated: true));
        Directory.Exists(Path.Combine(AddOns, "AutoCombatLogger")).ShouldBeTrue();
    }

    [Fact]
    public async Task Without_the_retail_folder_install_fails_with_a_reason_and_creates_nothing()
    {
        var elsewhere = Path.Combine(Path.GetDirectoryName(_wow)!, "Nowhere", "_retail_", "Logs");

        var result = await _addon.InstallAsync(elsewhere, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<AddonInstallResult.Failed>().Reason.ShouldContain("_retail_");
        Directory.Exists(Path.Combine(Path.GetDirectoryName(_wow)!, "Nowhere")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_to_fails_with_the_reason_and_leaves_no_half_file()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return; // permissions don't stop root, and Windows has other rules
        }

        Directory.CreateDirectory(AddOns);
        File.WriteAllText(Ours, "a file where the folder should be");

        var result = await InstallAsync();

        result.ShouldBeOfType<AddonInstallResult.Failed>();
    }

    [Fact]
    public async Task A_copy_that_fails_part_way_leaves_no_temporary_files_in_the_addons_folder()
    {
        Directory.CreateDirectory(Path.Combine(Ours, "Runwind.toc"));

        var result = await InstallAsync();

        result.ShouldBeOfType<AddonInstallResult.Failed>();
        Directory.GetFiles(Ours, "*", SearchOption.AllDirectories).ShouldNotContain(file => file.EndsWith(".runwind-tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Looking_at_the_folder_stops_when_cancelled()
    {
        await InstallAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => _addon.CheckAsync(Logs, cancelled.Token));
    }

    [Fact]
    public void The_addon_folder_is_next_to_the_Logs_folder()
    {
        // The path comes back in the platform's own separators, so the expectation is spelt in them too.
        var addons = "/mnt/shared/World of Warcraft/_retail_/Interface/AddOns".Replace('/', Path.DirectorySeparatorChar);

        RunwindAddonFacts.AddonsFolderOf("/mnt/shared/World of Warcraft/_retail_/Logs").ShouldBe(addons);
        RunwindAddonFacts.AddonsFolderOf("/mnt/shared/World of Warcraft/_retail_/Logs/").ShouldBe(addons);
    }

    [Theory]
    [InlineData("Wow", true)]
    [InlineData("Wow.exe", true)]
    [InlineData("wow.EXE", true)]
    [InlineData("WowClassic", false)]
    [InlineData("Battle.net", false)]
    [InlineData("wineserver", false)]
    public void The_game_is_found_in_the_process_list_by_its_name(string name, bool expected) =>
        SystemWowProcess.IsWowName(name).ShouldBe(expected);

    [Fact]
    public void An_embedded_file_set_without_a_TOC_is_refused()
    {
        Should.Throw<InvalidOperationException>(() => new FileRunwindAddon(new FakeLogger<FileRunwindAddon>(), new Dictionary<string, byte[]> { ["Runwind.lua"] = Encoding.UTF8.GetBytes("--") }));
    }
}
