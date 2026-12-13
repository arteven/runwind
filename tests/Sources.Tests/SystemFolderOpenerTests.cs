using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Runwind.Sources.Files;
using Shouldly;

namespace Runwind.Sources.Tests;

// The real opener, with a stand-in for xdg-open: a script of its own, so nothing is opened on the machine running the tests.
public sealed class SystemFolderOpenerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("runwind-opener").FullName;
    private readonly FakeLogger<SystemFolderOpener> _logger = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task It_hands_the_folder_to_the_desktop_s_opener()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The stand-in is a shell script");
        var folder = Path.Combine(_root, "a folder with 'quotes' and $spaces");
        Directory.CreateDirectory(folder);
        var asked = Path.Combine(_root, "asked");

        var opened = await OpenerRunning($"printf '%s' \"$1\" > '{asked}'").OpenAsync(folder, Cancel);

        opened.ShouldBeTrue();
        (await File.ReadAllTextAsync(asked, Cancel)).ShouldBe(folder);
        _logger.Collector.GetSnapshot().ShouldContain(record => record.Level == LogLevel.Information);
    }

    [Fact]
    public async Task A_folder_nothing_has_been_written_to_yet_is_made_first_for_the_user_only()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The stand-in is a shell script");
        var folder = Path.Combine(_root, "library", "runs");

        var opened = await OpenerRunning("exit 0").OpenAsync(folder, Cancel);

        opened.ShouldBeTrue();
        Directory.Exists(folder).ShouldBeTrue();
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(folder).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task An_opener_that_fails_is_reported_and_logged()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The stand-in is a shell script");

        var opened = await OpenerRunning("exit 3").OpenAsync(_root, Cancel);

        opened.ShouldBeFalse();
        _logger.LatestRecord.Level.ShouldBe(LogLevel.Error);
        _logger.LatestRecord.Message.ShouldContain("3");
    }

    [Fact]
    public async Task An_opener_still_running_after_a_while_is_taken_to_have_opened_the_folder_and_is_left_running()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The stand-in is a shell script");
        var finished = Path.Combine(_root, "finished");

        var opened = await OpenerRunning($"sleep 0.5; touch '{finished}'", TimeSpan.FromMilliseconds(20)).OpenAsync(_root, Cancel);

        opened.ShouldBeTrue();
        File.Exists(finished).ShouldBeFalse();
        for (var tries = 0; !File.Exists(finished) && tries < 500; tries++)
        {
            await Task.Delay(10, Cancel);
        }

        File.Exists(finished).ShouldBeTrue("closing the file manager is the user's to do");
    }

    [Fact]
    public async Task A_missing_opener_is_reported_not_thrown()
    {
        var opener = new SystemFolderOpener(_logger, Path.Combine(_root, "no-such-program"));

        (await opener.OpenAsync(_root, Cancel)).ShouldBeFalse();
        _logger.LatestRecord.Level.ShouldBe(LogLevel.Error);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_made_is_reported_not_thrown()
    {
        var file = Path.Combine(_root, "a-file");
        await File.WriteAllTextAsync(file, "", Cancel);
        var opener = new SystemFolderOpener(_logger, Path.Combine(_root, "no-such-program"));

        (await opener.OpenAsync(Path.Combine(file, "inside"), Cancel)).ShouldBeFalse();
        _logger.LatestRecord.Level.ShouldBe(LogLevel.Error);
    }

    private SystemFolderOpener OpenerRunning(string script, TimeSpan? wait = null)
    {
        var program = Path.Combine(_root, "open.sh");
        File.WriteAllText(program, $"#!/bin/sh\n{script}\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return new SystemFolderOpener(_logger, program, wait);
    }
}
