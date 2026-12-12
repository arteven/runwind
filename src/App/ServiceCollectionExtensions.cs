using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Runwind.Core.Footage;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Replay;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Time;
using Runwind.Core.WarcraftLogs;

namespace Runwind.App;

public static class ServiceCollectionExtensions
{
    // Registers this project's services, and the Core ones: Core registers nothing itself.
    // The clock is the system's unless the caller registered another first (the design-data scenes do).
    public static IServiceCollection AddRunwindApp(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ILogFinder, PastedLinkLogFinder>();
        services.AddSingleton<ILogParser, WarcraftLogsLogParser>();
        services.AddSingleton<IDangerRule, LogPromotionRule>();
        services.AddSingleton<IPlayheadClockFactory, InternalPlayheadClockFactory>();
        return services
            .AddSingleton<ViewSettingsSession>()
            .AddSingleton<WarcraftLogsSession>()
            .AddSingleton<WarcraftLogsBudget>()
            .AddSingleton<LogRegistry>()
            .AddSingleton<LogParserRegistry>()
            .AddSingleton<PlayheadClockRegistry>()
            .AddSingleton<LoadReplayWorkflow>()
            .AddSingleton<FootageResolverRegistry>()
            .AddSingleton<OpenFootageWorkflow>()
            .AddSingleton<CheckFootageWorkflow>()
            .AddSingleton<AttachLogWorkflow>()
            .AddSingleton<RedownloadLogWorkflow>()
            .AddSingleton<RunOriginRegistry>()
            .AddSingleton<RunLibrary>()
            .AddSingleton<OpenRunWorkflow>()
            .AddSingleton<OpenRunWithLogWorkflow>()
            .AddSingleton<MainWindow>();
    }
}
