using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.GameData;
using Runwind.Core.GameData.Db2;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

/// <summary>The real tables: some 150 MB from wago.tools, held to the same check as in the app.</summary>
[Live]
public sealed class WagoLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_newest_retail_tables_download_pass_their_check_and_know_the_spells()
    {
        var folder = Directory.CreateTempSubdirectory("runwind-wago-live-").FullName;
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
            var source = new HttpWagoGameDataSource(client, TimeProvider.System, "Runwind-tests/0", Path.Combine(folder, "download"), NullLogger<HttpWagoGameDataSource>.Instance);
            var reader = new Db2GameDataReader(Db2Expectations.Live);

            var release = (await source.FetchReleaseAsync(Cancel)).ShouldBeOfType<GameDataRelease.Fetched>();
            var version = reader.VersionOf(release.Response).ShouldNotBeNull();
            var download = await source.DownloadAsync(version, reader.Files, new Progress<double>(), Cancel);
            using var files = download.ShouldBeOfType<GameDataDownload.Downloaded>().Files;
            var part = reader.Load(reader.Read(files).ShouldBeOfType<GameDataRead.Copy>().Content);

            var painSuppression = part.Spell(33206).ShouldNotBeNull();
            painSuppression.Name.ShouldBe("Pain Suppression");
            painSuppression.Description.ShouldContain("%");
            painSuppression.Cooldown.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(30));
            part.Spell(1238439).ShouldNotBeNull().Dispel.ShouldBe(DispelType.Bleed);
            part.Spell(57724).ShouldNotBeNull().LocksOutLust.ShouldBeTrue();
            part.JournalSpells(3209).ShouldContain(warned => warned.SpellId == 1243002 && warned.Flags.HasFlag(JournalFlags.Important)); // Fury of the War God
            part.BossTimelineSpells.ShouldContain(1243011); // the same ability on the boss timeline
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
