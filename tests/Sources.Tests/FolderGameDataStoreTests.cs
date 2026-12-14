using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.GameData;
using Runwind.Sources.GameData;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class FolderGameDataStoreTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("runwind-gamedata-").FullName;
    private readonly FakeLogger<FolderGameDataStore> _logger = new();

    private FolderGameDataStore Store => new(_folder, _logger);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task There_is_no_copy_before_one_is_saved()
    {
        (await Store.LoadAsync(GameDataSourceId.Db2, Cancel)).ShouldBeNull();
        _logger.Collector.Count.ShouldBe(0);
    }

    [Fact]
    public async Task A_saved_copy_is_read_back_as_it_was()
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1, 2, 3]), Cancel);

        var copy = (await Store.LoadAsync(GameDataSourceId.Db2, Cancel)).ShouldNotBeNull();

        copy.Info.ShouldBe(new GameDataCopyInfo("12.1.7.1", 1, At, At));
        copy.Content.ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task A_version_that_is_no_file_name_is_saved_and_read_back_as_it_is()
    {
        await Store.SaveAsync(GameDataSourceId.BossMods, Copy("v430.1 / v12.1.31", [1]), Cancel);

        var copy = (await Store.LoadAsync(GameDataSourceId.BossMods, Cancel)).ShouldNotBeNull();

        copy.Info.Version.ShouldBe("v430.1 / v12.1.31");
        copy.Content.ShouldBe([1]);
    }

    [Fact]
    public async Task An_icon_is_kept_flat_under_its_name_and_read_back()
    {
        var name = IconName.Of("Spell_Holy_FlashHeal.jpg")!;
        (await Store.LoadIconAsync(name, Cancel)).ShouldBeNull();

        await Store.SaveIconAsync(name, [1, 2, 3], Cancel);

        (await Store.LoadIconAsync(name, Cancel)).ShouldBe([1, 2, 3]);
        Directory.GetFiles(Path.Combine(_folder, "icons")).Select(Path.GetFileName).ShouldBe(["spell_holy_flashheal.jpg"]);
        _logger.Collector.Count.ShouldBe(0);
    }

    [Fact]
    public async Task An_update_of_the_game_data_leaves_the_icons()
    {
        var name = IconName.Of("a.jpg")!;
        await Store.SaveIconAsync(name, [9], Cancel);

        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.2", [2]), Cancel);

        (await Store.LoadIconAsync(name, Cancel)).ShouldBe([9]);
    }

    [Fact]
    public async Task Only_the_latest_copy_is_kept()
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.2", [2]), Cancel);

        (await Store.LoadAsync(GameDataSourceId.Db2, Cancel))!.Content.ShouldBe([2]);
        Directory.GetFiles(Path.Combine(_folder, "db2")).Select(Path.GetFileName).Order()
            .ShouldBe(["copy-12.1.7.2-1.gz", "manifest.json"]);
    }

    // A process that died in the middle of a save.
    [Fact]
    public async Task What_a_cut_off_save_left_behind_is_deleted_by_the_next_one()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "db2"));
        await File.WriteAllTextAsync(Path.Combine(_folder, "db2", "copy-12.1.7.0-1.gz.tmp"), "half", Cancel);

        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);

        Directory.GetFiles(Path.Combine(_folder, "db2")).Select(Path.GetFileName).Order()
            .ShouldBe(["copy-12.1.7.1-1.gz", "manifest.json"]);
    }

    [Fact]
    public async Task A_save_that_fails_leaves_nothing_of_its_own_behind()
    {
        // A folder of that name is in the way of the copy taking its place.
        Directory.CreateDirectory(Path.Combine(_folder, "db2", "copy-12.1.7.1-1.gz"));

        await Should.ThrowAsync<Exception>(() => Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel));

        Directory.GetFiles(Path.Combine(_folder, "db2")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Noting_a_check_changes_only_when_it_was_checked()
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);

        await Store.MarkCheckedAsync(GameDataSourceId.Db2, new GameDataCopyInfo("12.1.7.1", 1, At, At.AddDays(9)), Cancel);

        var copy = (await Store.LoadAsync(GameDataSourceId.Db2, Cancel))!;
        copy.Info.CheckedAt.ShouldBe(At.AddDays(9));
        copy.Content.ShouldBe([1]);
    }

    [Fact]
    public async Task Noting_a_check_over_a_damaged_manifest_only_says_so_in_the_log()
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);
        await File.WriteAllTextAsync(Path.Combine(_folder, "db2", "manifest.json"), "not json", Cancel);

        await Store.MarkCheckedAsync(GameDataSourceId.Db2, new GameDataCopyInfo("12.1.7.1", 1, At, At.AddDays(9)), Cancel);

        _logger.Collector.LatestRecord.Level.ShouldBe(LogLevel.Warning);
    }

    [Theory]
    [InlineData("manifest.json", "not json")]
    [InlineData("manifest.json", "{}")]
    [InlineData("copy-12.1.7.1-1.gz", "not gzip")]
    public async Task A_damaged_cache_is_no_copy(string file, string content)
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);
        await File.WriteAllTextAsync(Path.Combine(_folder, "db2", file), content, Cancel);

        (await Store.LoadAsync(GameDataSourceId.Db2, Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task A_cache_that_cannot_be_read_says_so_in_the_log()
    {
        await Store.SaveAsync(GameDataSourceId.Db2, Copy("12.1.7.1", [1]), Cancel);
        File.Delete(Path.Combine(_folder, "db2", "copy-12.1.7.1-1.gz"));

        (await Store.LoadAsync(GameDataSourceId.Db2, Cancel)).ShouldBeNull();

        _logger.Collector.LatestRecord.Level.ShouldBe(LogLevel.Warning);
    }

    private static GameDataCopy Copy(string version, byte[] content) => new(new GameDataCopyInfo(version, 1, At, At), content);
}
