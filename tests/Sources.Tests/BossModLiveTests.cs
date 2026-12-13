using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Core.GameData.BossMods;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

/// <summary>The real addons: the latest releases of BigWigs and LittleWigs on GitHub, held to the same check as in the app.</summary>
[Live]
public sealed class BossModLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_latest_releases_download_pass_their_check_and_warn_of_Den_of_Nalorakk_s_abilities()
    {
        using var client = new HttpClient();
        var source = new HttpBossModGameDataSource(client, TimeProvider.System, "Runwind-tests/0", NullLogger<HttpBossModGameDataSource>.Instance);
        var logger = new FakeLogger<BossModGameDataReader>();
        var reader = new BossModGameDataReader(BossModExpectations.Live, logger);

        var release = (await source.FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Fetched>();
        var version = reader.VersionOf(release.Response).ShouldNotBeNull();
        var download = await source.DownloadAsync(version, reader.Files, new Progress<double>(), Cancel);
        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        var part = reader.Load(reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);

        var den = part.BossModSpells(2825, new HashSet<int> { 3207, 3208, 3209 }).ToHashSet();
        den.ShouldContain(1238439); // Razor Dive's bleed, from the trash module's SetAuraData
        den.ShouldContain(1242860); // Echoing Maul, among Nalorakk's options
        logger.Collector.GetSnapshot().ShouldBeEmpty("no list of a real module should be unreadable");
    }
}
