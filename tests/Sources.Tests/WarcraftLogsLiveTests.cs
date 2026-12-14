using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.WarcraftLogs;
using Shouldly;

namespace Runwind.Sources.Tests;

// Real Warcraft Logs. Local only: `mise run test:live`.
[Live]
public class WarcraftLogsLiveTests
{
    private static HttpWarcraftLogsAuthSource Source() =>
        new(new HttpClient(), TimeProvider.System, NullLogger<HttpWarcraftLogsAuthSource>.Instance);

    [Fact]
    public async Task A_made_up_client_is_rejected()
    {
        var result = await Source().RequestAccessTokenAsync(
            new WarcraftLogsCredentials("00000000-0000-0000-0000-000000000000", "not-a-real-secret"),
            TestContext.Current.CancellationToken);

        result.ShouldBeOfType<WarcraftLogsAuthResult.Rejected>();
    }

    // Set WCL_CLIENT_ID and WCL_CLIENT_SECRET to your own client to run this one.
    [Fact]
    public async Task The_users_own_client_is_granted_a_token()
    {
        var id = Environment.GetEnvironmentVariable("WCL_CLIENT_ID");
        var secret = Environment.GetEnvironmentVariable("WCL_CLIENT_SECRET");
        Assert.SkipWhen(string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret), "Set WCL_CLIENT_ID and WCL_CLIENT_SECRET.");

        var result = await Source().RequestAccessTokenAsync(new WarcraftLogsCredentials(id!, secret!), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<WarcraftLogsAuthResult.Granted>().ExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
    }
}
