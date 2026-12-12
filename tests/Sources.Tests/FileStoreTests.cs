using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.Files;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class FileStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runwind-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLogger<FileCredentialsStore> _credentialsLogger = new();

    private string CredentialsPath => Path.Combine(_folder, "config", "credentials.json");

    private string SettingsPath => Path.Combine(_folder, "config", "settings.json");

    private FileCredentialsStore Credentials() => new(CredentialsPath, _credentialsLogger);

    private FileViewSettingsStore Settings() => new(SettingsPath, new FakeLogger<FileViewSettingsStore>());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task Saved_credentials_are_read_back()
    {
        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1", "secret-1"), TestContext.Current.CancellationToken);

        var loaded = await Credentials().LoadAsync(TestContext.Current.CancellationToken);

        loaded.ShouldBe(new WarcraftLogsCredentials("id-1", "secret-1"));
    }

    [Fact]
    public async Task With_no_file_there_are_no_credentials()
    {
        (await Credentials().LoadAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"clientId":"","clientSecret":""}""")]
    public async Task A_credentials_file_that_is_unusable_gives_no_credentials_and_a_warning(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CredentialsPath)!);
        await File.WriteAllTextAsync(CredentialsPath, content, TestContext.Current.CancellationToken);

        (await Credentials().LoadAsync(TestContext.Current.CancellationToken)).ShouldBeNull();

        _credentialsLogger.Collector.GetSnapshot().ShouldContain(r => r.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task Saving_again_replaces_the_credentials()
    {
        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1", "secret-1"), TestContext.Current.CancellationToken);
        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-2", "secret-2"), TestContext.Current.CancellationToken);

        (await Credentials().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new WarcraftLogsCredentials("id-2", "secret-2"));
        Directory.GetFiles(Path.GetDirectoryName(CredentialsPath)!).ShouldBe([CredentialsPath]);
    }

    [Fact]
    public async Task Credentials_and_view_settings_are_separate_files_so_resetting_one_cannot_touch_the_other()
    {
        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1", "secret-1"), TestContext.Current.CancellationToken);
        await Settings().SaveAsync(new ViewSettings("Debug"), TestContext.Current.CancellationToken);

        File.Delete(SettingsPath);

        (await Credentials().LoadAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull();
        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new ViewSettings());
        (await File.ReadAllTextAsync(SettingsPath.Replace("settings", "credentials"), TestContext.Current.CancellationToken)).ShouldContain("secret-1");
    }

    [Fact]
    public async Task View_settings_are_read_back_and_default_when_missing()
    {
        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new ViewSettings());

        await Settings().SaveAsync(new ViewSettings("Debug"), TestContext.Current.CancellationToken);

        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new ViewSettings("Debug"));
    }

    [Fact]
    public async Task A_view_settings_file_that_is_unusable_gives_the_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "garbage", TestContext.Current.CancellationToken);

        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new ViewSettings());
    }

    [Fact]
    public async Task On_Linux_both_files_are_created_readable_by_the_user_only()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes");
            return;
        }


        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1", "secret-1"), TestContext.Current.CancellationToken);
        await Settings().SaveAsync(new ViewSettings("Debug"), TestContext.Current.CancellationToken);

        File.GetUnixFileMode(CredentialsPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(SettingsPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(Path.GetDirectoryName(CredentialsPath)!).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task A_leftover_temporary_file_with_looser_rights_does_not_loosen_the_saved_file()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes");
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(CredentialsPath)!);
        await File.WriteAllTextAsync(CredentialsPath + ".tmp", "old", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(CredentialsPath + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1", "secret-1"), TestContext.Current.CancellationToken);

        File.GetUnixFileMode(CredentialsPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task Neither_store_logs_the_client_it_handles()
    {
        await Credentials().SaveAsync(new WarcraftLogsCredentials("id-1234", "secret-5678"), TestContext.Current.CancellationToken);
        await Credentials().LoadAsync(TestContext.Current.CancellationToken);

        foreach (var record in _credentialsLogger.Collector.GetSnapshot())
        {
            record.Message.ShouldNotContain("secret-5678");
            record.Message.ShouldNotContain("id-1234");
        }
    }
}
