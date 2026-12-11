using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.Files;
using Runwind.Sources.WarcraftLogs;

namespace Runwind.Sources;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers this project's services. Needs <see cref="AppLocations"/>, <see cref="TimeProvider"/> and
    /// logging registered by the caller.
    /// </summary>
    public static IServiceCollection AddRunwindSources(this IServiceCollection services)
    {
        services.AddSingleton<IWarcraftLogsAuthSource>(provider => new HttpWarcraftLogsAuthSource(
            new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<HttpWarcraftLogsAuthSource>>()));
        services.AddSingleton<ICredentialsStore>(provider => new FileCredentialsStore(
            provider.GetRequiredService<AppLocations>().CredentialsFile,
            provider.GetRequiredService<ILogger<FileCredentialsStore>>()));
        services.AddSingleton<IViewSettingsStore>(provider => new FileViewSettingsStore(
            provider.GetRequiredService<AppLocations>().ViewSettingsFile,
            provider.GetRequiredService<ILogger<FileViewSettingsStore>>()));
        return services;
    }
}
