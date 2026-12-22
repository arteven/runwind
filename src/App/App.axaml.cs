using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Runwind.Core.Settings;
using Runwind.ViewModels;

namespace Runwind.App;

public partial class App : Application
{
    public App(IServiceProvider services)
    {
        Services = services;
    }

    private TrayController? _tray;

    public IServiceProvider Services { get; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Logging.LoggingSetup.LogUnhandledUiExceptions(Services.GetRequiredService<Serilog.ILogger>());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = Services.GetRequiredService<MainWindow>();
            window.DataContext = Services.GetRequiredService<ShellViewModel>();
            window.Opened += async (_, _) => await StartAsync();
            if (Services.GetService<SingleInstance>() is { } instance)
            {
                // A second launch asks this window to come forward. The signal arrives on another thread.
                instance.ActivationRequested += (_, _) => Dispatcher.UIThread.Post(window.BringToFront);
            }

            // Clicking the notification of a capture failure brings the window forward. The click arrives on another thread.
            Services.GetRequiredService<Runwind.Core.Recording.INotifier>().Clicked += (_, _) => Dispatcher.UIThread.Post(window.BringToFront);

            // Ctrl+C or SIGTERM in the terminal: the console lifetime swallows the signal and only calls StopApplication, so the window is
            // closed here without the question a key's recording would raise: nobody is at the window to answer, and the Recorder keeps
            // the key as the app goes down. The signal arrives on another thread.
            Services.GetService<IHostApplicationLifetime>()?.ApplicationStopping.Register(() => Dispatcher.UIThread.Post(window.QuitWithoutAsking));

            desktop.MainWindow = window;
            // Not in snapshots, which never reach here: only the running app has a tray.
            _tray = new TrayController(window, Services.GetRequiredService<Runwind.ViewModels.Recording.RecordingNowViewModel>());
            TrayIcon.SetIcons(this, [_tray.Icon]);
            desktop.Exit += (_, _) => _tray.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    // An event handler, so async void is allowed here; the edge of the start-up workflow, so it
    // catches and logs. The window is already up either way.
    private async Task StartAsync()
    {
        try
        {
            await Services.GetRequiredService<ShellViewModel>().StartAsync(CancellationToken.None);
            // Now the view settings are read.
            Services.GetRequiredService<MainWindow>().UseVideoRender(Services.GetRequiredService<ViewSettingsSession>().VideoRender);
        }
        catch (Exception ex)
        {
            Services.GetRequiredService<ILogger<App>>().LogError(ex, "Starting up failed");
        }
    }
}
