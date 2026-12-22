using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Playback;
using Runwind.Playback.Mpv;
using Runwind.Recorder;
using Runwind.Sources;
using Runwind.ViewModels;
using Shouldly;

namespace Runwind.App.Tests;

public class CompositionTests
{
    [Fact]
    public async Task The_container_can_build_the_shell_with_everything_it_needs()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(AppLocations.Resolve(false, _ => null, "/home/nobody"))
            .AddSingleton(new AppInfo("0.0.0"))
            .AddRunwindSources()
            .AddRunwindPlayback()
            .AddRunwindViewModels()
            .AddRunwindApp()
            .AddRunwindRecorder();

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });

        provider.GetRequiredService<ShellViewModel>().ShouldNotBeNull();
        provider.GetRequiredService<RunRecorder>().ShouldBeSameAs(provider.GetRequiredService<IRecorderStatusSource>());
        // What the shutdown tells the UI's loop has ended: both sessions that post to it.
        provider.GetServices<Runwind.Core.Threading.IUiLoopBound>().ShouldBe([provider.GetRequiredService<Runwind.Core.Settings.RecorderSettingsSession>(), provider.GetRequiredService<RunLibrary>()], ignoreOrder: true);
        provider.GetServices<IHostedService>().ShouldHaveSingleItem().ShouldBeOfType<RecorderService>();
        provider.GetRequiredService<WarcraftLogsSession>().ShouldBeSameAs(provider.GetRequiredService<WarcraftLogsSession>());
        provider.GetRequiredService<IWarcraftLogsAuthSource>().ShouldNotBeNull();
        provider.GetRequiredService<ICredentialsStore>().ShouldNotBeNull();
        provider.GetRequiredService<ILibraryStore>().ShouldNotBeNull();
        provider.GetRequiredService<IFolderOpener>().ShouldNotBeNull();
        provider.GetRequiredService<OpenRunWorkflow>().ShouldBeSameAs(provider.GetRequiredService<OpenRunWorkflow>());
        provider.GetRequiredService<RunOriginRegistry>().SourceFor(new RunOrigin.RaiderIo("season-x", 1)).ShouldNotBeNull();
    }

    [Fact]
    public void Each_ViewModel_service_is_registered_once() =>
        new ServiceCollection().AddRunwindViewModels()
            .GroupBy(service => service.ServiceType)
            .Where(registrations => registrations.Count() > 1)
            .Select(registrations => registrations.Key.Name)
            .ShouldBeEmpty();

    [Fact]
    public async Task The_app_builds_and_the_player_answers_with_a_result_when_libmpv_is_absent()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IToolPrograms>(NoToolPrograms.Instance)
            .AddSingleton(new MpvPlayerOptions(LibraryPath: "/no/such/place/libmpv.so.2", SearchUsualNames: false))
            .AddRunwindPlayback();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var player = provider.GetRequiredService<IFootagePlayer>();

        player.ShouldBeSameAs(provider.GetRequiredService<MpvFootagePlayer>());
        var result = await player.OpenAsync(new FootageSource.LocalFile("clip.mp4"), TestContext.Current.CancellationToken);
        result.ShouldBeOfType<FootagePlayerResult.PlayerUnavailable>();
    }
}
