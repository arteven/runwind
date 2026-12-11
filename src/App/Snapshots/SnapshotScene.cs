using Microsoft.Extensions.DependencyInjection;
using Runwind.Core.WarcraftLogs;
using Runwind.Testing;
using Runwind.ViewModels;

namespace Runwind.App.Snapshots;

/// <summary>
/// One design-data scene: the real ViewModels and window over the in-memory adapters, with no
/// network and no files. Each scene has its own container, so states never leak into one another.
/// </summary>
public sealed class SnapshotScene : IDisposable
{
    /// <summary>A client the in-memory Warcraft Logs accepts, for states that start connected.</summary>
    public static readonly WarcraftLogsCredentials ValidClient = new("9d2e41c7-5b1a-4f3e-8a60-c7d2f1e0b3a4", "design-data-secret");

    /// <summary>A client the in-memory Warcraft Logs refuses.</summary>
    public static readonly WarcraftLogsCredentials RejectedClient = new("3f8a6b20-91c4-4d7e-b5a2-0e6c4d8f1a79", "wrong-secret");

    private readonly ServiceProvider _services;

    private SnapshotScene()
    {
        Auth = new InMemoryWarcraftLogsAuthSource(TimeProvider.System);
        Credentials = new InMemoryCredentialsStore();

        // The same registrations as Program, with the in-memory adapters standing in for the real ones.
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Serilog.Core.Logger.None)
            .AddSingleton<IWarcraftLogsAuthSource>(Auth)
            .AddSingleton<ICredentialsStore>(Credentials)
            .AddSingleton(new AppInfo(DesignVersion))
            .AddRunwindViewModels()
            .AddRunwindApp()
            .BuildServiceProvider();

        Shell = _services.GetRequiredService<ShellViewModel>();
        Window = _services.GetRequiredService<MainWindow>();
        Window.DataContext = Shell;
    }

    /// <summary>Fixed, so the version at the right of the status bar never changes a golden image.</summary>
    public const string DesignVersion = "0.1.0";

    public InMemoryWarcraftLogsAuthSource Auth { get; }

    public InMemoryCredentialsStore Credentials { get; }

    public ShellViewModel Shell { get; }

    public MainWindow Window { get; }

    /// <summary>The Warcraft Logs client is saved and valid, as after a first connect.</summary>
    public void SaveValidClient()
    {
        Auth.AddClient(ValidClient.ClientId, ValidClient.ClientSecret);
        Credentials.Saved = ValidClient;
    }

    /// <summary>A client is saved that Warcraft Logs no longer accepts.</summary>
    public void SaveRejectedClient() => Credentials.Saved = RejectedClient;

    public static SnapshotScene Create() => new();

    public void Dispose()
    {
        Window.Close();
        _services.Dispose();
    }
}
