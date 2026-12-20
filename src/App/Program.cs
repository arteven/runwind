using System.Reflection;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Runwind.App.Diagnostics;
using Runwind.App.Logging;
using Runwind.App.Snapshots;
using Runwind.Core.Locations;
using Runwind.Core.Settings;
using Runwind.Playback;
using Runwind.Recorder;
using Runwind.Sources;
using Runwind.ViewModels;
using Serilog;

namespace Runwind.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // `--snapshot` is a developer mode: it renders a design-data state and exits, before any
        // logging, settings or credentials are touched.
        if (SnapshotCommand.Handles(args))
        {
            return SnapshotCommand.Run(args, Console.Out, Console.Error);
        }

        // `--video-check` is a developer mode too: it plays a clip through the video surface and exits.
        if (VideoCheckCommand.Handles(args))
        {
            return VideoCheckCommand.Run(args, Console.Out, Console.Error);
        }

        var locations = AppLocations.Resolve(
            OperatingSystem.IsWindows(),
            Environment.GetEnvironmentVariable,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        // Logging comes first so that nothing after it can fail unseen. The level may come from the
        // view settings file, which is read here, once, before any async context exists.
        var logger = LoggingSetup.CreateLogger(
            locations.LogDir,
            LoggingSetup.ResolveLevel(Environment.GetEnvironmentVariable(LoggingSetup.LevelVariable), ReadLogLevelSetting(locations)));
        // The one logger for the controls, which the container doesn't build.
        Log.Logger = logger;
        LoggingSetup.LogUnhandledExceptions(logger);
        logger.Information("Runwind {Version} starting", Version());

        // Two copies must never write the same Run: a second launch asks the running one to show its
        // window, and exits. Everything below (the container, the window) is the first copy's alone.
        using var instance = AcquireSingleInstance(locations, logger);
        if (instance is null)
        {
            return 0;
        }

        // The only place that builds the container. Core registers nothing, so it has no call here.
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.ClearProviders().AddSerilog(logger, dispose: true);
        builder.Services
            .AddSingleton(logger)
            .AddSingleton(locations)
            .AddSingleton(new AppInfo(Version()))
            .AddSingleton(instance)
            .AddRunwindSources()
            .AddRunwindPlayback()
            .AddRunwindViewModels()
            .AddRunwindApp()
            .AddRunwindRecorder();

        // Avalonia owns the main thread and does not start the host, so the app starts it here and stops it
        // when the UI loop ends: the Recorder is its one hosted service. Starting only registers the
        // Recorder, which follows the log once the Library is loaded and Auto-record is on.
        var host = builder.Build();
        try
        {
            host.StartAsync().GetAwaiter().GetResult();
            return BuildAvaloniaApp(host.Services).StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            // Like the wait on a running copy, these are synchronous: the UI loop has ended (or never began)
            // and no async context is left. A Recording open is stopped cleanly and kept before the container goes.
            host.StopAsync().GetAwaiter().GetResult();
            // The Footage player only disposes asynchronously.
            ((IAsyncDisposable)host).DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    public static AppBuilder BuildAvaloniaApp(IServiceProvider services) =>
        AppBuilder.Configure(() => new App(services))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    // Startup bootstrap, like the settings read below: it runs before the UI loop and any async context
    // exist, so the one wait on the running copy is synchronous. Null means another copy is running and was told to show itself.
    private static SingleInstance? AcquireSingleInstance(AppLocations locations, Serilog.ILogger logger)
    {
        var instanceLogger = new Serilog.Extensions.Logging.SerilogLoggerFactory(logger).CreateLogger<SingleInstance>();
        var pipeName = SingleInstance.PipeNameFor(locations.StateDir);
        var instance = SingleInstance.TryAcquire(Path.Combine(locations.StateDir, "runwind.lock"), pipeName, instanceLogger);
        if (instance is not null)
        {
            return instance;
        }

        logger.Information("Runwind is already running: asking it to show its window");
        var delivered = Task.Run(() => SingleInstance.SignalPrimaryAsync(pipeName, TimeSpan.FromSeconds(3), instanceLogger, CancellationToken.None)).GetAwaiter().GetResult();
        if (!delivered)
        {
            logger.Warning("The running Runwind did not answer");
        }

        return null;
    }

    private static string Version()
    {
        // "0.1.0+<commit>" shows as "0.1.0".
        var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    // Startup bootstrap: the one synchronous read of the settings file, so that the log level it holds
    // can apply to everything that follows. A missing or unreadable file just means the default.
    private static string? ReadLogLevelSetting(AppLocations locations)
    {
        try
        {
            return ViewSettings.TryParse(File.ReadAllBytes(locations.ViewSettingsFile))?.LogLevel;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
