using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Core.Recording;
using Runwind.Recorder.Capture;
using Runwind.Sources.Processes;
using Runwind.Testing;
using Shouldly;

namespace Runwind.Recorder.Tests;

// The trimmer and the duration probe against the real ffmpeg and the committed 2 s clips.
[Native]
public sealed class FfmpegFootageTrimmerTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "runwind-trim-" + Guid.NewGuid().ToString("N")[..8]);

    public FfmpegFootageTrimmerTests() => Directory.CreateDirectory(_work);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temp cleaning.
        }
    }

    [Theory]
    [InlineData("clip-30fps-2s.mp4")]
    [InlineData("clip-30fps-2s-sound.mp4")]
    public async Task The_duration_of_a_2_second_clip_is_2_seconds(string clip)
    {
        var duration = await Trimmer().DurationOfAsync(Clip(clip), TestContext.Current.CancellationToken);

        duration.ShouldNotBeNull().Milliseconds.ShouldBeInRange(1900, 2200);
    }

    [Fact]
    public async Task A_file_that_is_not_a_video_has_no_duration()
    {
        var path = Path.Combine(_work, "not-a-video.mp4");
        await File.WriteAllTextAsync(path, "not a video", TestContext.Current.CancellationToken);

        (await Trimmer().DurationOfAsync(path, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task A_file_that_is_not_there_has_no_duration()
    {
        (await Trimmer().DurationOfAsync(Path.Combine(_work, "missing.mp4"), TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Trimming_keeps_the_first_second_of_a_clip_in_place_without_re_encoding()
    {
        var path = CopyOfClip("clip-30fps-2s-sound.mp4");
        var trimmer = Trimmer();

        var result = await trimmer.TrimAsync(path, FootageTime.FromSeconds(1), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TrimResult.Trimmed>();
        var duration = await trimmer.DurationOfAsync(path, TestContext.Current.CancellationToken);
        duration.ShouldNotBeNull().Milliseconds.ShouldBeInRange(800, 1300);
        Directory.GetFiles(_work).ShouldBe([path], "the trimmed copy took the original's place");
    }

    [Fact]
    public async Task A_trim_that_fails_leaves_the_file_as_it_was()
    {
        var path = Path.Combine(_work, "broken.mp4");
        await File.WriteAllTextAsync(path, "not a video", TestContext.Current.CancellationToken);

        var result = await Trimmer().TrimAsync(path, FootageTime.FromSeconds(1), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TrimResult.Failed>();
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ShouldBe("not a video");
        Directory.GetFiles(_work).ShouldBe([path]);
    }

    [Fact]
    public async Task Without_ffmpeg_nothing_is_known_and_nothing_is_trimmed()
    {
        var trimmer = new FfmpegFootageTrimmer(new SystemProcessRunner(), new InMemoryToolPrograms(), new FakeLogger<FfmpegFootageTrimmer>());
        var path = CopyOfClip("clip-30fps-2s.mp4");

        (await trimmer.DurationOfAsync(path, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await trimmer.TrimAsync(path, FootageTime.FromSeconds(1), TestContext.Current.CancellationToken)).ShouldBeOfType<TrimResult.Failed>();
    }

    private static FfmpegFootageTrimmer Trimmer()
    {
        var tools = new InMemoryToolPrograms();
        tools.Found[Tool.Ffmpeg] = "ffmpeg";
        return new FfmpegFootageTrimmer(new SystemProcessRunner(), tools, new FakeLogger<FfmpegFootageTrimmer>());
    }

    private static string Clip(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "footage", name);

    private string CopyOfClip(string name)
    {
        var path = Path.Combine(_work, name);
        File.Copy(Clip(name), path);
        return path;
    }
}
