using Microsoft.Extensions.Logging.Abstractions;
using Runwind.Core.Footage;
using Runwind.Sources.Footage;
using Shouldly;

namespace Runwind.Sources.Tests.Footage;

public sealed class LocalFootageResolverTests : IDisposable
{
    private const string File01 = "01J0KEYHHHHHHHHHHHHHHHHHHH.mp4";

    private readonly string _folder = Directory.CreateTempSubdirectory("runwind-recordings-").FullName;
    private string _current;

    public LocalFootageResolverTests() => _current = _folder;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private LocalFootageResolver Resolver() => new(() => _current, NullLogger<LocalFootageResolver>.Instance);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void The_local_resolver_handles_only_recordings_and_needs_no_tool()
    {
        var resolver = Resolver();
        var local = new FootageLocator.Local(File01);

        resolver.Handles(local).ShouldBeTrue();
        resolver.Handles(new FootageLocator.Twitch("1")).ShouldBeFalse();
        resolver.ToolsFor(local).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_recording_in_the_folder_resolves_to_its_file()
    {
        await File.WriteAllBytesAsync(Path.Combine(_folder, File01), [1], Cancel);
        var locator = new FootageLocator.Local(File01);

        (await Resolver().ResolveAsync(locator, Cancel)).ShouldBe(new FootageResolution.LocalFile(Path.Combine(_folder, File01)));
        (await Resolver().CheckAsync(locator, Cancel)).ShouldBeOfType<FootageAvailability.Available>();
    }

    [Fact]
    public async Task A_missing_file_is_unavailable_and_gone()
    {
        var locator = new FootageLocator.Local(File01);

        (await Resolver().ResolveAsync(locator, Cancel)).ShouldBeOfType<FootageResolution.Unavailable>();
        (await Resolver().CheckAsync(locator, Cancel)).ShouldBeOfType<FootageAvailability.Gone>();
    }

    [Fact]
    public async Task Pointing_the_Recordings_folder_at_the_moved_files_breaks_no_Footage()
    {
        var moved = Directory.CreateTempSubdirectory("runwind-moved-").FullName;
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(moved, File01), [1], Cancel);
            var resolver = Resolver();
            var locator = new FootageLocator.Local(File01);
            (await resolver.ResolveAsync(locator, Cancel)).ShouldBeOfType<FootageResolution.Unavailable>();

            _current = moved;

            (await resolver.ResolveAsync(locator, Cancel)).ShouldBe(new FootageResolution.LocalFile(Path.Combine(moved, File01)));
        }
        finally
        {
            Directory.Delete(moved, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("../secret.mp4")]
    [InlineData("sub/clip.mp4")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task A_name_that_is_not_a_bare_file_name_never_leaves_the_folder(string name)
    {
        (await Resolver().ResolveAsync(new FootageLocator.Local(name), Cancel)).ShouldBeOfType<FootageResolution.Unavailable>();
        (await Resolver().CheckAsync(new FootageLocator.Local(name), Cancel)).ShouldBeOfType<FootageAvailability.Gone>();
    }
}
