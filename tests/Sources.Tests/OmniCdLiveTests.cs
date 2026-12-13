using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.GameData;
using Runwind.Core.GameData.OmniCd;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

/// <summary>The real list: the latest release of the OmniCD mirror on GitHub, held to the same check as in the app.</summary>
[Live]
public sealed class OmniCdLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_latest_release_downloads_passes_its_check_and_knows_the_cooldowns()
    {
        using var client = new HttpClient();
        var source = new HttpOmniCdGameDataSource(client, TimeProvider.System, "Runwind-tests/0", NullLogger<HttpOmniCdGameDataSource>.Instance);
        var reader = new OmniCdGameDataReader(OmniCdExpectations.Live);

        var release = (await source.FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Fetched>();
        var version = reader.VersionOf(release.Response).ShouldNotBeNull();
        var download = await source.DownloadAsync(version, reader.Files, new Progress<double>(), Cancel);
        using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
        var part = reader.Load(reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);

        part.Ability(102342).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.External); // Ironbark
        part.Ability(98008).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Raid); // Spirit Link Totem
        part.Ability(5394).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Healing); // Healing Stream Totem
        part.Ability(22812).ShouldNotBeNull().Category.ShouldBe(AbilityCategory.Personal); // Barkskin
    }
}
