using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;
using Runwind.Recorder.Capture;

namespace Runwind.Recorder;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Recorder, its log tailer, its capture engine (gpu-screen-recorder), game process watcher, trimmer (ffmpeg) and notifier (the KDE notification), and its
    /// hosted service. Needs the Core services of the app (settings, Library, the workflow, the tool paths) and the Sources' process runner.
    /// </summary>
    public static IServiceCollection AddRunwindRecorder(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ILogTail>(provider => new FileLogTail(provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<FileLogTail>>()));
        services.TryAddSingleton<IChildProcessHost, SystemChildProcessHost>();
        services.TryAddSingleton<ICaptureEngine, GpuScreenRecorderEngine>();
        services.TryAddSingleton<IGameProcessWatcher>(provider => new ProcGameProcessWatcher(provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<ProcGameProcessWatcher>>()));
        services.TryAddSingleton<IFootageTrimmer, FfmpegFootageTrimmer>();
        services.TryAddSingleton<INotifier, NotifySendNotifier>();
        services.TryAddSingleton<ILeftoverCaptureStopper, ProcLeftoverCaptureStopper>();
        services.AddSingleton<CrashRecovery>();
        services.AddSingleton<RecordingPruner>();
        services.AddSingleton<RunRecorder>();
        services.AddSingleton<IRecorderStatusSource>(provider => provider.GetRequiredService<RunRecorder>());
        services.AddSingleton<ICaptureControl>(provider => provider.GetRequiredService<RunRecorder>());
        services.AddHostedService<RecorderService>();
        return services;
    }
}
