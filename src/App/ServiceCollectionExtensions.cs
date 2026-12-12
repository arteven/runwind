using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Runwind.Core.Library;
using Runwind.Core.Runs;
using Runwind.Core.WarcraftLogs;

namespace Runwind.App;

public static class ServiceCollectionExtensions
{
    // Registers this project's services, and the Core ones: Core registers nothing itself.
    // The clock is the system's unless the caller registered another first (the design-data scenes do).
    public static IServiceCollection AddRunwindApp(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services
            .AddSingleton<WarcraftLogsSession>()
            .AddSingleton<RunOriginRegistry>()
            .AddSingleton<RunLibrary>()
            .AddSingleton<OpenRunWorkflow>()
            .AddSingleton<MainWindow>();
    }
}
