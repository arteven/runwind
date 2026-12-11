using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;
using Runwind.Core.WarcraftLogs;
using Runwind.Playback;
using Runwind.Sources;
using Runwind.ViewModels;
using Shouldly;

namespace Runwind.App.Tests;

public class CompositionTests
{
    [Fact]
    public void The_container_can_build_the_shell_with_everything_it_needs()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(AppLocations.Resolve(false, _ => null, "/home/nobody"))
            .AddSingleton(new AppInfo("0.0.0"))
            .AddRunwindSources()
            .AddRunwindPlayback()
            .AddRunwindViewModels()
            .AddRunwindApp();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });

        provider.GetRequiredService<ShellViewModel>().ShouldNotBeNull();
        provider.GetRequiredService<WarcraftLogsSession>().ShouldBeSameAs(provider.GetRequiredService<WarcraftLogsSession>());
        provider.GetRequiredService<IWarcraftLogsAuthSource>().ShouldNotBeNull();
        provider.GetRequiredService<ICredentialsStore>().ShouldNotBeNull();
    }
}
