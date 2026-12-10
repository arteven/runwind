using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Runwind.Playback;
using Runwind.Sources;
using Runwind.ViewModels;

namespace Runwind.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The only place that builds the container. Core registers nothing, so it has no call here.
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services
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
            .LogToTrace();
}
