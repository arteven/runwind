using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Mdt;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

/// <summary>The real addon: the latest release of Mythic Dungeon Tools on GitHub, held to the same check as in the app.</summary>
[Live]
public sealed class MdtLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_latest_release_downloads_passes_its_check_and_lists_Den_of_Nalorakk_s_enemies()
    {
        using var client = new HttpClient();
        var source = new HttpMdtGameDataSource(client, TimeProvider.System, "Runwind-tests/0", NullLogger<HttpMdtGameDataSource>.Instance);
        var logger = new FakeLogger<MdtGameDataReader>();
        var reader = new MdtGameDataReader(MdtExpectations.Live, logger);

        var release = (await source.FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Fetched>();
        var version = reader.VersionOf(release.Response).ShouldNotBeNull();
        var download = await source.DownloadAsync(version, reader.Files, new Progress<double>(), Cancel);
        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        var part = reader.Load(reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);

        var breeze = part.EnemyAbility(1297696, 586).ShouldNotBeNull(); // Healing Breeze
        breeze.IsInterruptible.ShouldBeTrue();
        breeze.Flags.ShouldContain(DispelType.Magic);
        breeze.Casters.ShouldContain(npc => npc.Id == 241814 && npc.Name == "Earthwhisper Tender");
        logger.Collector.GetSnapshot().ShouldBeEmpty("no table of a real dungeon should be unreadable");
    }
}
