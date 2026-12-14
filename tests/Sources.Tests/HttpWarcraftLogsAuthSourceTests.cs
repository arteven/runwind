using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.WarcraftLogs;
using Shouldly;

namespace Runwind.Sources.Tests;

public class HttpWarcraftLogsAuthSourceTests
{
    private const string ClientId = "client-id-1234";
    private const string ClientSecret = "super-secret-5678";
    private const string AccessTokenValue = "tok-abcdef";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<HttpWarcraftLogsAuthSource> _logger = new();
    private readonly WarcraftLogsCredentials _credentials = new(ClientId, ClientSecret);

    private HttpWarcraftLogsAuthSource Source(Func<HttpRequestMessage, HttpResponseMessage> respond, out StubHandler handler)
    {
        handler = new StubHandler(_time, respond);
        return new HttpWarcraftLogsAuthSource(new HttpClient(handler), _time, _logger);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task A_valid_client_is_granted_a_token_through_the_client_credentials_flow()
    {
        var source = Source(_ => Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessTokenValue}}","expires_in":3600}"""), out var handler);

        var result = await source.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<WarcraftLogsAuthResult.Granted>().Token.Value.ShouldBe(AccessTokenValue);
        handler.Method.ShouldBe(HttpMethod.Post);
        handler.Uri.ShouldBe(new Uri("https://www.warcraftlogs.com/oauth/token"));
        handler.Authorization.ShouldBe("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}")));
        handler.Body.ShouldBe("grant_type=client_credentials");
    }

    [Fact]
    public async Task A_refused_client_is_rejected()
    {
        var source = Source(_ => Json(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"Client authentication failed"}"""), out _);

        var result = await source.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<WarcraftLogsAuthResult.Rejected>().Reason.ShouldBe("Client authentication failed");
    }

    [Fact]
    public async Task Being_offline_is_unavailable_and_logged_as_a_warning()
    {
        var source = Source(_ => throw new HttpRequestException("Name or service not known"), out _);

        var result = await source.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<WarcraftLogsAuthResult.Unavailable>();
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task A_cancel_by_the_caller_is_not_swallowed()
    {
        var source = Source(_ => throw new TaskCanceledException(), out _);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<TaskCanceledException>(() => source.RequestAccessTokenAsync(_credentials, cancelled.Token));
    }

    [Fact]
    public async Task Every_request_logs_source_endpoint_status_and_duration()
    {
        var source = Source(_ => Json(HttpStatusCode.OK, """{"access_token":"x"}"""), out var handler);
        handler.Duration = TimeSpan.FromMilliseconds(42);

        await source.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);

        var record = _logger.Collector.GetSnapshot().Single(r => r.Level == Microsoft.Extensions.Logging.LogLevel.Information);
        var state = record.StructuredState!.ToDictionary(p => p.Key, p => p.Value);
        state["Source"].ShouldBe("WarcraftLogs");
        state["Endpoint"].ShouldBe("oauth/token");
        state["Status"].ShouldBe("200");
        state["ElapsedMs"].ShouldBe("42");
    }

    [Fact]
    public async Task Credentials_tokens_and_authorization_headers_never_reach_the_log()
    {
        var granted = Source(_ => Json(HttpStatusCode.OK, $$"""{"access_token":"{{AccessTokenValue}}"}"""), out _);
        var rejected = Source(_ => Json(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}"""), out _);
        var offline = Source(_ => throw new HttpRequestException("offline"), out _);
        await granted.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);
        await rejected.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);
        await offline.RequestAccessTokenAsync(_credentials, TestContext.Current.CancellationToken);

        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        _logger.Collector.GetSnapshot().ShouldNotBeEmpty();
        foreach (var record in _logger.Collector.GetSnapshot())
        {
            var text = record.Message + string.Join(' ', record.StructuredState?.Select(p => p.Value) ?? []) + record.Exception;
            text.ShouldNotContain(ClientId);
            text.ShouldNotContain(ClientSecret);
            text.ShouldNotContain(AccessTokenValue);
            text.ShouldNotContain(basic);
            (record.Message + string.Join(' ', record.StructuredState?.Select(p => p.Value) ?? [])).ShouldNotContain("Authorization", Case.Insensitive);
        }
    }

    private sealed class StubHandler(FakeTimeProvider time, Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public TimeSpan Duration { get; set; }

        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Authorization { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            time.Advance(Duration);
            return respond(request);
        }
    }
}
