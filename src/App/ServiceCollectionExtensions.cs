using Microsoft.Extensions.DependencyInjection;
using Runwind.Core.WarcraftLogs;

namespace Runwind.App;

public static class ServiceCollectionExtensions
{
    // Registers this project's services, and the Core ones: Core registers nothing itself.
    public static IServiceCollection AddRunwindApp(this IServiceCollection services) => services
        .AddSingleton(TimeProvider.System)
        .AddSingleton<WarcraftLogsSession>()
        .AddSingleton<MainWindow>();
}
