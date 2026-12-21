using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Recording;
using Runwind.Core.Settings;
using Runwind.Sources.Files;
using Shouldly;

namespace Runwind.Sources.Tests;

public sealed class RecorderFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runwind-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_folder, "config", "recorder.json");

    private FileRecorderSettingsStore Settings() => new(SettingsPath, new FakeLogger<FileRecorderSettingsStore>());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            foreach (var directory in Directory.GetDirectories(_folder, "*", SearchOption.AllDirectories))
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task Recorder_settings_are_read_back_and_default_when_missing()
    {
        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new RecorderSettings());

        await Settings().SaveAsync(new RecorderSettings(true, "/mnt/video", 8), TestContext.Current.CancellationToken);

        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new RecorderSettings(true, "/mnt/video", 8));
    }

    [Fact]
    public async Task A_recorder_settings_file_that_is_unusable_gives_the_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "garbage", TestContext.Current.CancellationToken);

        (await Settings().LoadAsync(TestContext.Current.CancellationToken)).ShouldBe(new RecorderSettings());
    }

    [Fact]
    public async Task The_files_of_the_recordings_folder_are_listed_with_their_sizes()
    {
        var recordings = Path.Combine(_folder, "Videos");
        Directory.CreateDirectory(recordings);
        await File.WriteAllBytesAsync(Path.Combine(recordings, "b.mp4"), new byte[1234], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(recordings, "a.recording.json"), new byte[7], TestContext.Current.CancellationToken);
        var folder = new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>());

        (await folder.ListFileSizesAsync(recordings, TestContext.Current.CancellationToken)).ShouldBe([new FolderFile("a.recording.json", 7), new FolderFile("b.mp4", 1234)]);
        (await folder.ListFileSizesAsync(Path.Combine(_folder, "nowhere"), TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_free_space_is_told_for_a_folder_that_is_not_made_yet_too()
    {
        var folder = new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>());
        Directory.CreateDirectory(_folder);

        (await folder.FreeSpaceAsync(_folder, TestContext.Current.CancellationToken)).ShouldNotBeNull().ShouldBeGreaterThan(0);
        (await folder.FreeSpaceAsync(Path.Combine(_folder, "Videos", "Runwind"), TestContext.Current.CancellationToken)).ShouldNotBeNull().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_missing_recordings_folder_is_made_and_leaves_nothing_in_it()
    {
        var recordings = Path.Combine(_folder, "Videos", "Runwind");

        var check = await new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>()).EnsureWritableAsync(recordings, TestContext.Current.CancellationToken);

        check.ShouldBeOfType<FolderCheck.Writable>();
        Directory.Exists(recordings).ShouldBeTrue();
        Directory.GetFileSystemEntries(recordings).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_is_unwritable_with_a_warning()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            Assert.Skip("Needs Unix permissions that a non-root user is held to");
            return;
        }

        var locked = Path.Combine(_folder, "locked");
        Directory.CreateDirectory(locked);
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var logger = new FakeLogger<FileRecordingsFolder>();

        var check = await new FileRecordingsFolder(logger).EnsureWritableAsync(locked, TestContext.Current.CancellationToken);

        check.ShouldBeOfType<FolderCheck.Unwritable>();
        logger.Collector.GetSnapshot().ShouldContain(r => r.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task A_folder_that_is_a_file_is_unwritable()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "afile");
        await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

        var check = await new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>()).EnsureWritableAsync(file, TestContext.Current.CancellationToken);

        check.ShouldBeOfType<FolderCheck.Unwritable>();
    }

    [Fact]
    public async Task The_files_of_a_folder_are_listed_by_name_and_a_missing_folder_has_none()
    {
        var folder = Path.Combine(_folder, "Videos");
        var files = new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>());
        (await files.ListFilesAsync(folder, TestContext.Current.CancellationToken)).ShouldBeEmpty();

        await files.WriteFileAsync(folder, "b.recording.json", [1], TestContext.Current.CancellationToken);
        await files.WriteFileAsync(folder, "a.mp4", [2], TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.Combine(folder, "subfolder"));

        (await files.ListFilesAsync(folder, TestContext.Current.CancellationToken)).ShouldBe(["a.mp4", "b.recording.json"]);
    }

    [Fact]
    public async Task A_file_is_read_back_and_a_missing_one_is_null()
    {
        var folder = Path.Combine(_folder, "Videos");
        var files = new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>());
        await files.WriteFileAsync(folder, "x.json", [4, 5, 6], TestContext.Current.CancellationToken);

        (await files.ReadFileAsync(folder, "x.json", TestContext.Current.CancellationToken)).ShouldBe([4, 5, 6]);
        (await files.ReadFileAsync(folder, "missing.json", TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task A_file_is_renamed_over_one_of_the_new_name()
    {
        var folder = Path.Combine(_folder, "Videos");
        var files = new FileRecordingsFolder(new FakeLogger<FileRecordingsFolder>());
        await files.WriteFileAsync(folder, "old.mp4", [1], TestContext.Current.CancellationToken);
        await files.WriteFileAsync(folder, "new.mp4", [2], TestContext.Current.CancellationToken);

        await files.MoveFileAsync(folder, "old.mp4", "new.mp4", TestContext.Current.CancellationToken);

        (await files.ListFilesAsync(folder, TestContext.Current.CancellationToken)).ShouldBe(["new.mp4"]);
        (await files.ReadFileAsync(folder, "new.mp4", TestContext.Current.CancellationToken)).ShouldBe([1]);
    }
}
