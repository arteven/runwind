using Microsoft.Extensions.Logging.Testing;
using Runwind.Core.Tools;
using Runwind.Sources.Processes;
using Runwind.Sources.Tools;
using Shouldly;

namespace Runwind.Sources.Tests.Tools;

// The real yt-dlp, Deno and ffmpeg of this machine, found on PATH and asked their version. Local only: `mise run test:live`.
[Live]
public class ToolLiveTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ProcessToolProbe Probe(ProgramSpec spec) => new(
        spec,
        new SystemProcessRunner(),
        Environment.GetEnvironmentVariable,
        File.Exists,
        TimeProvider.System,
        new FakeLogger<ProcessToolProbe>());

    [Fact]
    public async Task The_real_yt_dlp_is_found_on_PATH_with_a_version()
    {
        var state = await Probe(ProgramSpec.YtDlp).ProbeAsync(null, Cancel);

        var found = state.ShouldBeOfType<ToolState.Found>();
        File.Exists(found.Location).ShouldBeTrue();
        ToolVersion.TryParse(found.Version).ShouldNotBeNull();
    }

    [Fact]
    public async Task The_real_Deno_is_found_on_PATH_with_a_version()
    {
        var state = await Probe(ProgramSpec.Deno).ProbeAsync(null, Cancel);

        state.ShouldBeOfType<ToolState.Found>().Version.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_real_ffmpeg_is_found_on_PATH_and_answers()
    {
        var state = await Probe(ProgramSpec.Ffmpeg).ProbeAsync(null, Cancel);

        state.ShouldBeOfType<ToolState.Found>().Version.ShouldNotBeEmpty();
    }
}
