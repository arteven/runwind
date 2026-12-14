using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Runwind.Core.Runs;
using Runwind.Sources.RaiderIo;
using Shouldly;

namespace Runwind.Sources.Tests;

public class HttpRaiderIoRunOriginSourceTests
{
    private const string UserAgent = "Runwind/9.9.9";
    private static readonly RunOrigin.RaiderIo Origin = new("season-mn-1", 39954426);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<HttpRaiderIoRunOriginSource> _logger = new();

    private HttpRaiderIoRunOriginSource Source(Func<int, HttpResponseMessage> respond, out StubHandler handler)
    {
        handler = new StubHandler(_time, respond);
        return new HttpRaiderIoRunOriginSource(new HttpClient(handler), _time, UserAgent, _logger);
    }

    private static HttpResponseMessage Status(HttpStatusCode status, string body = "{}") => new(status) { Content = new StringContent(body) };

    private static HttpResponseMessage RateLimit(int? seconds)
    {
        var response = Status(HttpStatusCode.TooManyRequests);
        if (seconds is not null)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds.Value));
        }

        return response;
    }

    [Fact]
    public async Task A_Run_is_fetched_without_authentication_and_with_Runwinds_own_User_Agent()
    {
        var source = Source(_ => Status(HttpStatusCode.OK, """{"season":"season-mn-1"}"""), out var handler);

        var response = await source.FetchAsync(Origin, TestContext.Current.CancellationToken);

        response.ShouldBeOfType<RunOriginResponse.Fetched>().Body.ShouldBe("""{"season":"season-mn-1"}"""u8.ToArray());
        handler.Requests.Single().Uri.ShouldBe(new Uri("https://raider.io/api/v1/mythic-plus/run-details?season=season-mn-1&id=39954426"));
        handler.Requests.Single().UserAgent.ShouldBe(UserAgent);
        handler.Requests.Single().Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task Every_request_logs_the_endpoint_status_and_duration()
    {
        var source = Source(_ => Status(HttpStatusCode.OK), out var handler);
        handler.Duration = TimeSpan.FromMilliseconds(120);

        await source.FetchAsync(Origin, TestContext.Current.CancellationToken);

        var entry = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Information);
        entry.Message.ShouldBe("RaiderIo api/v1/mythic-plus/run-details answered 200 in 120 ms");
    }

    [Fact]
    public async Task An_unknown_Run_is_not_found()
    {
        var source = Source(_ => Status(HttpStatusCode.NotFound), out _);

        (await source.FetchAsync(Origin, TestContext.Current.CancellationToken)).ShouldBeOfType<RunOriginResponse.NotFound>();
    }

    [Fact]
    public async Task A_server_error_is_unavailable()
    {
        var source = Source(_ => Status(HttpStatusCode.InternalServerError), out _);

        (await source.FetchAsync(Origin, TestContext.Current.CancellationToken)).ShouldBeOfType<RunOriginResponse.Unavailable>();
    }

    [Fact]
    public async Task Being_offline_is_unavailable_and_logged_as_a_warning()
    {
        var source = Source(_ => throw new HttpRequestException("Name or service not known"), out _);

        var response = await source.FetchAsync(Origin, TestContext.Current.CancellationToken);

        response.ShouldBeOfType<RunOriginResponse.Unavailable>().Reason.ShouldBe("Can't reach Raider.IO");
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task A_timeout_is_unavailable()
    {
        var source = Source(_ => throw new TaskCanceledException("timed out"), out _);

        (await source.FetchAsync(Origin, TestContext.Current.CancellationToken)).ShouldBeOfType<RunOriginResponse.Unavailable>().Reason.ShouldBe("Raider.IO timed out");
    }

    [Fact]
    public async Task A_429_is_waited_out_for_as_long_as_Retry_After_says_and_asked_again()
    {
        var source = Source(call => call == 1 ? RateLimit(seconds: 7) : Status(HttpStatusCode.OK, """{"ok":true}"""), out var handler);

        var pending = source.FetchAsync(Origin, TestContext.Current.CancellationToken);
        var waited = await AdvanceUntilDoneAsync(pending);

        (await pending).ShouldBeOfType<RunOriginResponse.Fetched>();
        handler.Requests.Count.ShouldBe(2);
        waited.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task A_429_that_comes_back_is_a_rate_limit()
    {
        var source = Source(_ => RateLimit(seconds: 2), out var handler);

        var pending = source.FetchAsync(Origin, TestContext.Current.CancellationToken);
        await AdvanceUntilDoneAsync(pending);

        (await pending).ShouldBe(new RunOriginResponse.RateLimited(TimeSpan.FromSeconds(2)));
        handler.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(600)]
    public async Task A_429_with_no_Retry_After_or_a_very_long_one_is_a_rate_limit_at_once(int? seconds)
    {
        var source = Source(_ => RateLimit(seconds), out var handler);

        var response = await source.FetchAsync(Origin, TestContext.Current.CancellationToken);

        response.ShouldBeOfType<RunOriginResponse.RateLimited>().RetryAfter.ShouldBe(seconds is null ? null : TimeSpan.FromSeconds(seconds.Value));
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public void It_handles_Raider_IO_origins()
    {
        Source(_ => Status(HttpStatusCode.OK), out _).Handles(Origin).ShouldBeTrue();
    }

    // Moves the fake clock a second at a time until the call is done, and says how far it moved.
    // A step taken before the back-off has started waiting is simply lost, so the total can only be too high, never too low.
    private async Task<TimeSpan> AdvanceUntilDoneAsync(Task pending)
    {
        var waited = TimeSpan.Zero;
        while (!pending.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            waited += TimeSpan.FromSeconds(1);
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }

        return waited;
    }

    private sealed record Seen(Uri? Uri, string? UserAgent, string? Authorization);

    private sealed class StubHandler(FakeTimeProvider time, Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private readonly List<Seen> _requests = [];

        public TimeSpan Duration { get; set; }

        public IReadOnlyList<Seen> Requests
        {
            get
            {
                lock (_requests)
                {
                    return [.. _requests];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int call;
            lock (_requests)
            {
                _requests.Add(new Seen(request.RequestUri, request.Headers.UserAgent.ToString(), request.Headers.Authorization?.ToString()));
                call = _requests.Count;
            }

            time.Advance(Duration);
            return Task.FromResult(respond(call));
        }
    }
}
