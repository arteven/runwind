using Runwind.Core.Footage;
using Runwind.Sources.Footage;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

public class LocalFootageResolverTests
{
    [Fact]
    public async Task The_local_resolver_handles_only_recordings_needs_no_tool_and_has_nothing_to_play_yet()
    {
        var resolver = new LocalFootageResolver();
        var local = new FootageLocator.Local("01J0KEYHHHHHHHHHHHHHHHHHHH.mp4");

        resolver.Handles(local).ShouldBeTrue();
        resolver.Handles(new FootageLocator.Twitch("1")).ShouldBeFalse();
        resolver.ToolsFor(local).ShouldBeEmpty();
        (await resolver.ResolveAsync(local, TestContext.Current.CancellationToken)).ShouldBeOfType<FootageResolution.Unavailable>();
        (await resolver.CheckAsync(local, TestContext.Current.CancellationToken)).ShouldBeOfType<FootageAvailability.Unknown>();
    }
}
