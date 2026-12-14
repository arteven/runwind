using System.Text;
using Runwind.Core.WarcraftLogs;
using Shouldly;

namespace Runwind.Core.Tests;

public class WarcraftLogsTokenResponseParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static WarcraftLogsAuthResult Parse(int status, string body) =>
        WarcraftLogsTokenResponseParser.Parse(status, Encoding.UTF8.GetBytes(body), Now);

    [Fact]
    public void A_granted_token_expires_when_Warcraft_Logs_says_it_does()
    {
        var result = Parse(200, """{"token_type":"Bearer","expires_in":3600,"access_token":"abc"}""");

        var granted = result.ShouldBeOfType<WarcraftLogsAuthResult.Granted>();
        granted.Token.Value.ShouldBe("abc");
        granted.ExpiresAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void A_token_without_an_expiry_is_short_lived()
    {
        var granted = Parse(200, """{"access_token":"abc"}""").ShouldBeOfType<WarcraftLogsAuthResult.Granted>();

        granted.ExpiresAt.ShouldBeLessThanOrEqualTo(Now.AddMinutes(10));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    public void A_refused_client_is_rejected_with_the_reason_Warcraft_Logs_gave(int status)
    {
        var result = Parse(status, """{"error":"invalid_client","error_description":"Client authentication failed"}""");

        result.ShouldBeOfType<WarcraftLogsAuthResult.Rejected>().Reason.ShouldBe("Client authentication failed");
    }

    [Fact]
    public void A_refusal_with_no_readable_body_is_rejected_with_the_status()
    {
        Parse(401, "<html>").ShouldBeOfType<WarcraftLogsAuthResult.Rejected>().Reason.ShouldBe("HTTP 401");
    }

    [Theory]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public void A_rate_limit_or_server_error_is_unavailable_not_a_rejected_client(int status)
    {
        Parse(status, "{}").ShouldBeOfType<WarcraftLogsAuthResult.Unavailable>();
    }

    [Fact]
    public void A_success_without_a_token_is_unavailable()
    {
        Parse(200, "{}").ShouldBeOfType<WarcraftLogsAuthResult.Unavailable>();
        Parse(200, "not json").ShouldBeOfType<WarcraftLogsAuthResult.Unavailable>();
    }
}
