using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Logs;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.WarcraftLogs;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Sources.Tests;

public class HttpWarcraftLogsLogSourceTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";
    private const string UserAgent = "Runwind/9.9.9";
    private const string Code = "aBcDeFgH12345678";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<HttpWarcraftLogsLogSource> _logger = new();
    private readonly InMemoryWarcraftLogsAuthSource _auth;
    private readonly WarcraftLogsSession _session;

    public HttpWarcraftLogsLogSourceTests()
    {
        _auth = new InMemoryWarcraftLogsAuthSource(_time);
        _auth.AddClient(ClientId, ClientSecret);
        var credentials = new InMemoryCredentialsStore { Saved = new WarcraftLogsCredentials(ClientId, ClientSecret) };
        _session = new WarcraftLogsSession(_auth, credentials, _time, new FakeLogger<WarcraftLogsSession>());
        _session.LoadSavedAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
    }

    private HttpWarcraftLogsLogSource Source(Func<int, HttpResponseMessage> respond, out StubHandler handler)
    {
        handler = new StubHandler(_time, respond);
        return new HttpWarcraftLogsLogSource(new HttpClient(handler), _session, _time, UserAgent, _logger);
    }

    private static HttpResponseMessage Status(HttpStatusCode status, string body = "{}") => new(status) { Content = new StringContent(body) };

    private static JsonObject Query(StubHandler handler, int index = 0) => JsonNode.Parse(handler.Requests[index].Body)!.AsObject();

    [Fact]
    public async Task A_request_is_one_authorised_POST_with_the_query_and_its_values_as_variables()
    {
        var source = Source(_ => Status(HttpStatusCode.OK, """{"data":{}}"""), out var handler);

        var response = await source.FetchAsync(new WarcraftLogsRequest.FightHeader(Code, 3), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.Fetched>().Body.ShouldBe("""{"data":{}}"""u8.ToArray());
        var request = handler.Requests.Single();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri.ShouldBe(new Uri("https://www.warcraftlogs.com/api/v2/client"));
        request.Authorization.ShouldNotBeNull().ShouldStartWith("Bearer ");
        request.UserAgent.ShouldBe(UserAgent);
        var query = Query(handler);
        query["query"]!.GetValue<string>().ShouldContain("dungeonPulls");
        query["variables"]!["code"]!.GetValue<string>().ShouldBe(Code);
        query["variables"]!["fight"]!.GetValue<int>().ShouldBe(3);
        query["query"]!.GetValue<string>().ShouldNotContain(Code);
    }

    [Fact]
    public async Task The_ability_table_is_asked_for_by_game_id_name_and_icon()
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out var handler);

        await source.FetchAsync(new WarcraftLogsRequest.Abilities(Code), TestContext.Current.CancellationToken);

        Query(handler)["query"]!.GetValue<string>().ShouldContain("masterData { abilities { gameID name icon");
    }

    [Theory]
    [InlineData(LogStream.PlayerCasts, "dataType: Casts", "Friendlies", true)]
    [InlineData(LogStream.Buffs, "dataType: Buffs", "Friendlies", false)]
    [InlineData(LogStream.Debuffs, "dataType: Debuffs", "Friendlies", false)]
    [InlineData(LogStream.DamageTaken, "dataType: DamageTaken", "Friendlies", true)]
    [InlineData(LogStream.Deaths, "dataType: Deaths", "Friendlies", false)]
    [InlineData(LogStream.Interrupts, "dataType: Interrupts", "Friendlies", false)]
    [InlineData(LogStream.Dispels, "dataType: Dispels", "Friendlies", false)]
    [InlineData(LogStream.EnemyCasts, "dataType: Casts", "Enemies", false)]
    public async Task Each_stream_is_asked_for_the_whole_party_with_resources_where_lanes_need_them(LogStream stream, string dataType, string hostility, bool resources)
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out var handler);

        await source.FetchAsync(new WarcraftLogsRequest.Events(Code, 3, stream, 1000, 900000), TestContext.Current.CancellationToken);

        var query = Query(handler);
        var text = query["query"]!.GetValue<string>();
        text.ShouldContain(dataType);
        text.ShouldContain($"hostilityType: {hostility}");
        text.Contains("includeResources: true", StringComparison.Ordinal).ShouldBe(resources);
        text.ShouldContain("nextPageTimestamp");
        text.ShouldNotContain("sourceID");
        query["variables"]!["from"]!.GetValue<long>().ShouldBe(1000);
        query["variables"]!["to"]!.GetValue<long>().ShouldBe(900000);
    }

    [Fact]
    public async Task Enemy_casts_leave_out_melee_and_no_stream_is_healing()
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out var handler);

        foreach (var stream in Enum.GetValues<LogStream>())
        {
            await source.FetchAsync(new WarcraftLogsRequest.Events(Code, 3, stream, 0, 1), TestContext.Current.CancellationToken);
        }

        var queries = handler.Requests.Select((_, i) => Query(handler, i)["query"]!.GetValue<string>()).ToList();
        queries.ShouldAllBe(text => !text.Contains("Healing", StringComparison.Ordinal));
        queries[(int)LogStream.EnemyCasts].ShouldContain("ability.id != 1");
        queries.Count(text => text.Contains("ability.id != 1", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Every_request_logs_endpoint_status_duration_and_the_points_spent()
    {
        var body = """{"data":{"rateLimitData":{"pointsSpentThisHour":12.5,"limitPerHour":3600,"pointsResetIn":1800}}}""";
        var source = Source(_ => Status(HttpStatusCode.OK, body), out var handler);
        handler.Duration = TimeSpan.FromMilliseconds(250);

        await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        var entry = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Debug);
        entry.Message.ShouldBe("WarcraftLogs api/v2/client fights answered 200 in 250 ms, 12.5 of 3600 points spent this hour");
    }

    [Fact]
    public async Task A_request_without_a_budget_in_its_answer_still_logs_without_points()
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out _);

        await source.FetchAsync(new WarcraftLogsRequest.Abilities(Code), TestContext.Current.CancellationToken);

        _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Debug).Message.ShouldBe("WarcraftLogs api/v2/client abilities answered 200 in 0 ms");
    }

    [Fact]
    public async Task Nothing_secret_is_logged_not_the_client_the_token_or_the_report()
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out var handler);

        await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);
        await source.FetchAsync(new WarcraftLogsRequest.Events(Code, 3, LogStream.Buffs, 0, 1), TestContext.Current.CancellationToken);

        var token = handler.Requests[0].Authorization!["Bearer ".Length..];
        foreach (var record in _logger.Collector.GetSnapshot())
        {
            var text = record.Message + string.Join(' ', record.StructuredState?.Select(p => p.Value) ?? []) + record.Exception;
            text.ShouldNotContain(ClientId);
            text.ShouldNotContain(ClientSecret);
            text.ShouldNotContain(token);
            text.ShouldNotContain(Code);
            text.ShouldNotContain("Authorization", Case.Insensitive);
        }
    }

    [Fact]
    public async Task A_rejected_token_is_replaced_once_and_the_request_asked_again()
    {
        var source = Source(call => call == 1 ? Status(HttpStatusCode.Unauthorized) : Status(HttpStatusCode.OK, """{"data":{}}"""), out var handler);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.Fetched>();
        handler.Requests.Count.ShouldBe(2);
        _auth.RequestCount.ShouldBe(2); // at start-up, then a new token after the 401
    }

    [Fact]
    public async Task A_token_that_is_rejected_again_means_the_client_is_refused()
    {
        var source = Source(_ => Status(HttpStatusCode.Forbidden), out var handler);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.CredentialsRejected>();
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task With_no_saved_client_nothing_is_sent()
    {
        var session = new WarcraftLogsSession(_auth, new InMemoryCredentialsStore(), _time, new FakeLogger<WarcraftLogsSession>());
        var handler = new StubHandler(_time, _ => Status(HttpStatusCode.OK));
        var source = new HttpWarcraftLogsLogSource(new HttpClient(handler), session, _time, UserAgent, _logger);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.CredentialsRejected>();
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rate_limit_carries_how_long_to_wait()
    {
        var source = Source(_ =>
        {
            var response = Status(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(20));
            return response;
        }, out _);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.RateLimited>().ResetsIn.ShouldBe(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public async Task A_server_error_is_unavailable()
    {
        var source = Source(_ => Status(HttpStatusCode.BadGateway), out _);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.Unavailable>().Reason.ShouldBe("Warcraft Logs answered 502");
    }

    [Fact]
    public async Task A_network_failure_is_unavailable_and_logged_as_a_warning()
    {
        var source = Source(_ => throw new HttpRequestException("offline"), out _);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.Unavailable>().Reason.ShouldBe("Can't reach Warcraft Logs");
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning && record.Exception is HttpRequestException);
    }

    [Fact]
    public async Task A_timeout_is_unavailable()
    {
        var source = Source(_ => throw new TaskCanceledException("timeout"), out _);

        var response = await source.FetchAsync(new WarcraftLogsRequest.ReportFights(Code), TestContext.Current.CancellationToken);

        response.ShouldBeOfType<LogResponse.Unavailable>().Reason.ShouldBe("Warcraft Logs timed out");
    }

    private sealed record Seen(HttpMethod Method, Uri? Uri, string? Authorization, string? UserAgent, string Body);

    private sealed class StubHandler(FakeTimeProvider time, Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public TimeSpan Duration { get; set; }

        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Seen(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), request.Headers.UserAgent.ToString(), body));
            time.Advance(Duration);
            return respond(Requests.Count);
        }
    }
}
