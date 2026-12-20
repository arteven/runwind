using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Recorder;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the Recorder, its log tailer and its hosted service. Needs the Core services of the app (settings, Library, the workflow).</summary>
    public static IServiceCollection AddRunwindRecorder(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ILogTail>(provider => new FileLogTail(provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<FileLogTail>>()));
        services.AddSingleton<RunRecorder>();
        services.AddSingleton<IRecorderStatusSource>(provider => provider.GetRequiredService<RunRecorder>());
        services.AddHostedService<RecorderService>();
        return services;
    }
}
