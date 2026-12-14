using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Core.Tests;

public class WarcraftLogsSessionTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<WarcraftLogsSession> _logger = new();
    private readonly InMemoryWarcraftLogsAuthSource _auth;
    private readonly InMemoryCredentialsStore _store = new();
    private readonly WarcraftLogsSession _session;
    private readonly WarcraftLogsCredentials _credentials = new(ClientId, ClientSecret);

    public WarcraftLogsSessionTests()
    {
        _auth = new InMemoryWarcraftLogsAuthSource(_time);
        _auth.AddClient(ClientId, ClientSecret);
        _session = new WarcraftLogsSession(_auth, _store, _time, _logger);
    }

    [Fact]
    public async Task Starting_with_no_saved_client_is_not_connected_and_asks_Warcraft_Logs_nothing()
    {
        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _session.HasLoadedCredentials.ShouldBeTrue();
        _session.Credentials.ShouldBeNull();
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.NotConnected>();
        _auth.RequestCount.ShouldBe(0);
    }

    [Fact]
    public async Task Starting_with_a_valid_saved_client_connects_without_asking_the_user()
    {
        _store.Saved = _credentials;

        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Connected>();
        _session.Credentials.ShouldBe(_credentials);
    }

    [Fact]
    public async Task Starting_with_a_saved_client_Warcraft_Logs_now_rejects_marks_it_rejected_and_keeps_the_client()
    {
        _store.Saved = _credentials;
        _auth.RemoveClient(ClientId);

        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Rejected>().Reason.ShouldBe("invalid_client");
        _session.Credentials.ShouldBe(_credentials);
        _store.Saved.ShouldBe(_credentials);
    }

    [Fact]
    public async Task Starting_offline_with_a_saved_client_marks_it_unavailable_not_rejected()
    {
        _store.Saved = _credentials;
        _auth.UnavailableReason = "offline";

        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Unavailable>().Reason.ShouldBe("offline");
    }

    [Fact]
    public async Task Connecting_a_valid_client_saves_it_and_reports_connected()
    {
        var outcome = await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<ConnectOutcome.Connected>();
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Connected>();
        _session.Credentials.ShouldBe(_credentials);
        _store.Saved.ShouldBe(_credentials);
    }

    [Fact]
    public async Task Connecting_a_rejected_client_saves_nothing_and_leaves_the_status_alone()
    {
        var outcome = await _session.ConnectAsync(new WarcraftLogsCredentials("nope", "nope"), TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<ConnectOutcome.Rejected>();
        _store.Saved.ShouldBeNull();
        _session.Credentials.ShouldBeNull();
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.NotConnected>();
    }

    [Fact]
    public async Task Connecting_a_rejected_client_while_connected_keeps_the_saved_client_and_its_status()
    {
        _store.Saved = _credentials;
        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        await _session.ConnectAsync(new WarcraftLogsCredentials("nope", "nope"), TestContext.Current.CancellationToken);

        _store.Saved.ShouldBe(_credentials);
        _session.Credentials.ShouldBe(_credentials);
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Connected>();
    }

    [Fact]
    public async Task Connecting_while_Warcraft_Logs_is_unreachable_saves_nothing()
    {
        _auth.UnavailableReason = "offline";

        var outcome = await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<ConnectOutcome.Unavailable>().Reason.ShouldBe("offline");
        _store.Saved.ShouldBeNull();
    }

    [Fact]
    public async Task A_client_that_cannot_be_saved_is_not_connected()
    {
        _store.SaveFailure = new IOException("disk full");

        var outcome = await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<ConnectOutcome.SaveFailed>().Reason.ShouldBe("disk full");
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.NotConnected>();
        _session.Credentials.ShouldBeNull();
    }

    [Fact]
    public async Task An_unexpected_failure_while_connecting_ends_in_an_outcome_and_a_logged_error()
    {
        _auth.Failure = new InvalidOperationException("boom");

        var outcome = await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        outcome.ShouldBeOfType<ConnectOutcome.Failed>();
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.NotConnected>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error && record.Exception != null);
    }

    [Fact]
    public async Task An_unexpected_failure_while_starting_ends_in_an_unavailable_icon_and_a_logged_error()
    {
        _store.Saved = _credentials;
        _auth.Failure = new InvalidOperationException("boom");

        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Unavailable>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error && record.Exception != null);
    }

    [Fact]
    public async Task Cancelling_is_not_an_error()
    {
        using var cancelled = new CancellationTokenSource();
        _auth.Failure = new OperationCanceledException();

        await Should.ThrowAsync<OperationCanceledException>(() => _session.ConnectAsync(_credentials, cancelled.Token));
    }

    [Fact]
    public async Task Cancelling_a_connect_puts_the_previous_status_back()
    {
        using var cancelled = new CancellationTokenSource();
        _auth.Failure = new OperationCanceledException();

        await Should.ThrowAsync<OperationCanceledException>(() => _session.ConnectAsync(_credentials, cancelled.Token));

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.NotConnected>();
    }

    [Fact]
    public async Task Cancelling_the_start_up_check_does_not_leave_the_status_on_checking()
    {
        _store.Saved = _credentials;
        _auth.Failure = new OperationCanceledException();

        await Should.ThrowAsync<OperationCanceledException>(() => _session.LoadSavedAsync(TestContext.Current.CancellationToken));

        _session.Status.ShouldNotBeOfType<WarcraftLogsStatus.Checking>();
    }

    [Fact]
    public async Task A_start_up_check_of_the_old_client_that_ends_after_a_new_client_is_saved_changes_nothing()
    {
        _store.Saved = new WarcraftLogsCredentials("revoked", "revoked");
        var oldCheckAnswers = new TaskCompletionSource();
        _auth.Gate = oldCheckAnswers.Task;
        var startUp = _session.LoadSavedAsync(TestContext.Current.CancellationToken);

        _auth.Gate = null;
        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);
        oldCheckAnswers.SetResult();
        await startUp;

        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Connected>();
        _session.Credentials.ShouldBe(_credentials);
        (await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Status_changes_are_announced_through_checking_to_connected()
    {
        var seen = new List<WarcraftLogsStatus>();
        _session.StatusChanged += (_, _) => seen.Add(_session.Status);

        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        seen.Count.ShouldBe(2);
        seen[0].ShouldBeOfType<WarcraftLogsStatus.Checking>();
        seen[1].ShouldBeOfType<WarcraftLogsStatus.Connected>();
    }

    [Fact]
    public async Task The_access_token_from_connecting_is_reused_until_it_expires()
    {
        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);

        var first = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        var second = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        second.ShouldBe(first);
        _auth.RequestCount.ShouldBe(1);

        _time.Advance(TimeSpan.FromHours(1));
        var third = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        third.ShouldNotBe(first);
        _auth.RequestCount.ShouldBe(2);
    }

    [Fact]
    public async Task A_token_Warcraft_Logs_answered_401_or_403_to_is_fetched_again()
    {
        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);
        var first = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        _session.AccessTokenRejected();
        var second = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        second.ShouldNotBeNull();
        second.ShouldNotBe(first);
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Connected>();
    }

    [Fact]
    public async Task When_the_new_token_is_refused_there_is_no_token_and_the_client_is_marked_rejected()
    {
        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);
        _auth.RemoveClient(ClientId);

        _session.AccessTokenRejected();
        var token = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        token.ShouldBeNull();
        _session.Status.ShouldBeOfType<WarcraftLogsStatus.Rejected>();
    }

    [Fact]
    public async Task With_no_saved_client_there_is_no_token()
    {
        var token = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        token.ShouldBeNull();
        _auth.RequestCount.ShouldBe(0);
    }

    [Fact]
    public async Task Neither_the_client_nor_a_token_ever_reaches_the_log()
    {
        _store.Saved = _credentials;
        await _session.LoadSavedAsync(TestContext.Current.CancellationToken);
        var token = await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        await _session.ConnectAsync(_credentials, TestContext.Current.CancellationToken);
        await _session.ConnectAsync(new WarcraftLogsCredentials(ClientId, "wrong-secret-9999"), TestContext.Current.CancellationToken);
        _session.AccessTokenRejected();
        _auth.UnavailableReason = "offline";
        await _session.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        _logger.Collector.GetSnapshot().ShouldNotBeEmpty();
        foreach (var record in _logger.Collector.GetSnapshot())
        {
            var text = record.Message + string.Join(' ', record.StructuredState?.Select(p => p.Value) ?? []) + record.Exception;
            text.ShouldNotContain(ClientId);
            text.ShouldNotContain(ClientSecret);
            text.ShouldNotContain("wrong-secret-9999");
            text.ShouldNotContain(token!.Value);
        }
    }

    [Fact]
    public void The_client_and_the_token_hide_themselves_when_printed()
    {
        _credentials.ToString().ShouldNotContain(ClientSecret);
        _credentials.ToString().ShouldNotContain(ClientId);
        new AccessToken("tok-abc").ToString().ShouldNotContain("tok-abc");
    }
}
