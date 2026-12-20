using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels.Status;
using Shouldly;

namespace Runwind.ViewModels.Tests;

// The ViewModels over the real Core, with the in-memory auth source and credentials store.
public class ShellTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";

    private readonly InMemoryWarcraftLogsAuthSource _auth = new(TimeProvider.System);
    private readonly InMemoryCredentialsStore _store = new();
    private readonly Harness _harness;
    private readonly ShellViewModel _shell;
    private readonly WarcraftLogsSession _session;

    public ShellTests()
    {
        _auth.AddClient(ClientId, ClientSecret);
        _session = new WarcraftLogsSession(_auth, _store, TimeProvider.System, NullLogger<WarcraftLogsSession>.Instance);
        _harness = new Harness(_session);
        var statusBar = new StatusBarViewModel(_session, _harness.Budget, _harness.Time, new AppInfo("0.1.0"), _harness.GameDataView, _harness.ToolsView, _harness.RecorderView);
        _shell = new ShellViewModel(_session, _harness.Library, _harness.NewSettings(_session), statusBar, _harness.Replays, _harness.ViewSettings, _harness.GameData, _harness.RunLibrary, _harness.ToolSession, _harness.Footage);
    }

    private LibraryViewModel Library => _shell.Library;

    private SettingsViewModel Settings => _shell.Settings;

    private StatusBarViewModel StatusBar => _shell.StatusBar;

    private Task StartAsync() => _shell.StartAsync(TestContext.Current.CancellationToken);

    private async Task ConnectFirstRunFormAsync(string id, string secret)
    {
        Library.ConnectForm.ClientId = id;
        Library.ConnectForm.ClientSecret = secret;
        await Library.ConnectForm.ConnectCommand.ExecuteAsync(null);
    }

    // First run

    [Theory]
    [MemberData(nameof(UnreadableLibraryFolder))]
    public async Task A_Library_folder_that_cannot_be_read_still_loads_the_saved_client_and_says_so(Exception failure)
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        _harness.Store.ScanFailure = failure;

        await StartAsync();

        Library.CanPaste.ShouldBeTrue();
        Library.RunCount.ShouldBe(0);
        Library.LoadErrorMessage.ShouldNotBeNull().ShouldContain("Library");
    }

    public static TheoryData<Exception> UnreadableLibraryFolder() => new() { new IOException("disk gone"), new UnauthorizedAccessException("denied") };

    [Fact]
    public void The_app_opens_to_the_Library()
    {
        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public async Task First_launch_with_no_client_shows_the_empty_Library_with_the_Connect_form()
    {
        await StartAsync();

        Library.ShowsConnectForm.ShouldBeTrue();
        Library.RunCount.ShouldBe(0);
        Library.ConnectForm.ClientId.ShouldBeEmpty();
        Library.ConnectForm.ClientSecret.ShouldBeEmpty();
        Library.ConnectForm.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public void Nothing_shows_before_the_saved_client_has_been_read_so_a_returning_user_never_sees_the_form_flash()
    {
        Library.ShowsConnectForm.ShouldBeFalse();
    }

    [Fact]
    public async Task Connect_waits_for_both_fields()
    {
        await StartAsync();
        var form = Library.ConnectForm;

        form.ConnectCommand.CanExecute(null).ShouldBeFalse();
        form.ClientId = ClientId;
        form.ConnectCommand.CanExecute(null).ShouldBeFalse();
        form.ClientSecret = ClientSecret;
        form.ConnectCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task A_valid_client_connects_the_form_gives_way_and_the_client_is_saved()
    {
        await StartAsync();

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);

        Library.ShowsConnectForm.ShouldBeFalse();
        StatusBar.WarcraftLogs.State.ShouldBe(StatusState.Ok);
        _store.Saved.ShouldBe(new WarcraftLogsCredentials(ClientId, ClientSecret));
    }

    [Fact]
    public async Task The_next_launch_starts_connected_without_asking()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);

        await StartAsync();

        Library.ShowsConnectForm.ShouldBeFalse();
        StatusBar.WarcraftLogs.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_client_Warcraft_Logs_rejects_shows_one_red_line_under_the_form_and_is_not_saved()
    {
        await StartAsync();

        await ConnectFirstRunFormAsync("wrong", "wrong");

        Library.ConnectForm.ErrorMessage.ShouldNotBeNullOrEmpty();
        Library.ShowsConnectForm.ShouldBeTrue();
        _store.Saved.ShouldBeNull();
    }

    [Fact]
    public async Task The_red_line_goes_when_the_user_tries_again_with_a_valid_client()
    {
        await StartAsync();
        await ConnectFirstRunFormAsync("wrong", "wrong");

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);

        Library.ConnectForm.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task When_Warcraft_Logs_cannot_be_reached_the_form_says_so_and_nothing_is_saved()
    {
        await StartAsync();
        _auth.UnavailableReason = "Can't reach Warcraft Logs";

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);

        Library.ConnectForm.ErrorMessage.ShouldBe("Can't reach Warcraft Logs");
        _store.Saved.ShouldBeNull();
    }

    [Fact]
    public async Task A_client_that_cannot_be_saved_ends_in_a_message_not_a_crash()
    {
        await StartAsync();
        _store.SaveFailure = new UnauthorizedAccessException("read-only folder");

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);

        Library.ConnectForm.ErrorMessage.ShouldNotBeNullOrEmpty();
        Library.ShowsConnectForm.ShouldBeTrue();
    }

    [Fact]
    public async Task While_checking_the_form_is_busy_and_the_status_bar_shows_the_ring()
    {
        await StartAsync();
        var gate = new TaskCompletionSource();
        _auth.Gate = gate.Task;
        Library.ConnectForm.ClientId = ClientId;
        Library.ConnectForm.ClientSecret = ClientSecret;

        var connecting = Library.ConnectForm.ConnectCommand.ExecuteAsync(null);

        Library.ConnectForm.IsBusy.ShouldBeTrue();
        Library.ConnectForm.ConnectCommand.CanExecute(null).ShouldBeFalse();
        StatusBar.Overall.ShouldBe(StatusState.Busy);

        gate.SetResult();
        await connecting;

        Library.ConnectForm.IsBusy.ShouldBeFalse();
        StatusBar.Overall.ShouldBe(StatusState.Ok);
    }

    // Status bar

    [Fact]
    public async Task The_status_bar_is_amber_until_Warcraft_Logs_is_connected_then_muted()
    {
        await StartAsync();
        StatusBar.Overall.ShouldBe(StatusState.Warning);
        StatusBar.WarcraftLogs.Summary.ShouldBe("Not connected");

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);

        StatusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Saved_credentials_that_are_rejected_later_turn_the_status_bar_red_with_the_reason()
    {
        _store.Saved = new WarcraftLogsCredentials("revoked", "revoked");

        await StartAsync();

        StatusBar.Overall.ShouldBe(StatusState.Error);
        StatusBar.WarcraftLogs.State.ShouldBe(StatusState.Error);
        StatusBar.WarcraftLogs.Detail.ShouldBe("invalid_client");
        Library.ShowsConnectForm.ShouldBeFalse();
    }

    [Fact]
    public async Task Saved_credentials_that_cannot_be_checked_offline_are_amber_not_red()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        _auth.UnavailableReason = "Can't reach Warcraft Logs";

        await StartAsync();

        StatusBar.Overall.ShouldBe(StatusState.Warning);
    }

    [Fact]
    public void The_status_bar_shows_the_app_version_and_starts_closed()
    {
        StatusBar.AppVersion.ShouldBe("0.1.0");
        StatusBar.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void The_component_list_names_Warcraft_Logs()
    {
        StatusBar.Components.Select(component => component.Name).ShouldBe(["Warcraft Logs"]);
    }

    // Navigation

    [Fact]
    public void The_gear_opens_Settings_and_the_back_arrow_returns_to_the_Library()
    {
        Library.OpenSettingsCommand.Execute(null);
        _shell.CurrentScreen.ShouldBeSameAs(Settings);

        Settings.BackCommand.Execute(null);
        _shell.CurrentScreen.ShouldBeSameAs(Library);
    }

    [Fact]
    public void Open_Settings_in_the_popover_closes_it_and_opens_Settings()
    {
        StatusBar.IsOpen = true;

        StatusBar.OpenSettingsCommand.Execute(null);

        StatusBar.IsOpen.ShouldBeFalse();
        _shell.CurrentScreen.ShouldBeSameAs(Settings);
    }

    [Fact]
    public void The_status_bar_is_the_same_on_both_screens()
    {
        var before = _shell.StatusBar;

        Library.OpenSettingsCommand.Execute(null);

        _shell.StatusBar.ShouldBeSameAs(before);
    }

    // Settings

    [Fact]
    public async Task Settings_shows_the_saved_client_id_and_a_connected_icon()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await StartAsync();

        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ClientId.ShouldBe(ClientId);
        Settings.WarcraftLogsStatus.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Settings_marks_rejected_saved_credentials_red_with_the_reason()
    {
        _store.Saved = new WarcraftLogsCredentials("revoked", "revoked");
        await StartAsync();

        Settings.WarcraftLogsStatus.State.ShouldBe(StatusState.Error);
        Settings.WarcraftLogsStatus.Detail.ShouldBe("invalid_client");
    }

    [Fact]
    public async Task A_new_client_in_Settings_replaces_the_saved_one()
    {
        _store.Saved = new WarcraftLogsCredentials("revoked", "revoked");
        await StartAsync();
        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ClientId = ClientId;
        Settings.WarcraftLogsForm.ClientSecret = ClientSecret;
        await Settings.WarcraftLogsForm.ConnectCommand.ExecuteAsync(null);

        _store.Saved.ShouldBe(new WarcraftLogsCredentials(ClientId, ClientSecret));
        Settings.WarcraftLogsStatus.State.ShouldBe(StatusState.Ok);
        StatusBar.Overall.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task A_new_client_Warcraft_Logs_rejects_in_Settings_is_not_saved_and_the_old_one_stays()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await StartAsync();
        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ClientId = "wrong";
        Settings.WarcraftLogsForm.ClientSecret = "wrong";
        await Settings.WarcraftLogsForm.ConnectCommand.ExecuteAsync(null);

        Settings.WarcraftLogsForm.ErrorMessage.ShouldNotBeNullOrEmpty();
        _store.Saved.ShouldBe(new WarcraftLogsCredentials(ClientId, ClientSecret));
        Settings.WarcraftLogsStatus.State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task Leaving_the_secret_blank_in_Settings_keeps_the_saved_secret()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await StartAsync();
        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ConnectCommand.CanExecute(null).ShouldBeTrue();
        await Settings.WarcraftLogsForm.ConnectCommand.ExecuteAsync(null);

        _auth.LastRequest.ShouldBe(new WarcraftLogsCredentials(ClientId, ClientSecret));
        Settings.WarcraftLogsForm.ErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task A_different_client_id_in_Settings_needs_its_own_secret()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await StartAsync();
        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ClientId = "another-client";

        Settings.WarcraftLogsForm.ConnectCommand.CanExecute(null).ShouldBeFalse();
        Settings.WarcraftLogsForm.ClientSecret = "another-secret";
        Settings.WarcraftLogsForm.ConnectCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task The_Settings_secret_field_says_the_saved_secret_stays_only_when_there_is_one()
    {
        await StartAsync();
        Settings.WarcraftLogsForm.SecretPlaceholder.ShouldBeEmpty();
        Library.ConnectForm.SecretPlaceholder.ShouldBeEmpty();

        await ConnectFirstRunFormAsync(ClientId, ClientSecret);
        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.SecretPlaceholder.ShouldBe("Unchanged");
    }

    [Fact]
    public async Task Reopening_Settings_drops_what_was_half_typed()
    {
        _store.Saved = new WarcraftLogsCredentials(ClientId, ClientSecret);
        await StartAsync();
        Library.OpenSettingsCommand.Execute(null);
        Settings.WarcraftLogsForm.ClientId = "half typed";
        Settings.WarcraftLogsForm.ClientSecret = "half typed";
        Settings.BackCommand.Execute(null);

        Library.OpenSettingsCommand.Execute(null);

        Settings.WarcraftLogsForm.ClientId.ShouldBe(ClientId);
        Settings.WarcraftLogsForm.ClientSecret.ShouldBeEmpty();
    }
}
