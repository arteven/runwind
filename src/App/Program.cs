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
        LoggingSetup.LogUnhandledExceptions(logger);
        logger.Information("Runwind {Version} starting", Version());

        // The only place that builds the container. Core registers nothing, so it has no call here.
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.ClearProviders().AddSerilog(logger, dispose: true);
        builder.Services
            .AddSingleton(logger)
            .AddSingleton(locations)
            .AddSingleton(new AppInfo(Version()))
            .AddRunwindSources()
            .AddRunwindPlayback()
            .AddRunwindViewModels()
            .AddRunwindApp();

        // Avalonia owns the main thread, so the host is built for its container and configuration
        // but not started: there are no hosted services yet. The first hosted service must start
        // the host (and stop it on exit), or it will silently never run.
        using var host = builder.Build();

        return BuildAvaloniaApp(host.Services).StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp(IServiceProvider services) =>
        AppBuilder.Configure(() => new App(services))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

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
