using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Runwind.Core.Footage;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Locations;
using Runwind.Core.Logs;
using Runwind.Core.Recording;
using Runwind.Core.Runs;
using Runwind.Core.Settings;
using Runwind.Core.Tools;
using Runwind.Core.WarcraftLogs;
using Runwind.Sources.Files;
using Runwind.Sources.Footage;
using Runwind.Sources.GameData;
using Runwind.Sources.Library;
using Runwind.Sources.Processes;
using Runwind.Sources.RaiderIo;
using Runwind.Sources.Tools;
using Runwind.Sources.WarcraftLogs;

namespace Runwind.Sources;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers this project's services. Needs <see cref="AppLocations"/>, <see cref="WarcraftLogsSession"/>,
    /// <see cref="TimeProvider"/> and logging registered by the caller, and <see cref="IToolPrograms"/> (<see cref="ToolsSession"/>) for the Footage resolvers.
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
        services.AddSingleton<IRecorderSettingsStore>(provider => new FileRecorderSettingsStore(
            provider.GetRequiredService<AppLocations>().RecorderSettingsFile,
            provider.GetRequiredService<ILogger<FileRecorderSettingsStore>>()));
        services.AddSingleton<IRecordingsFolder>(provider => new FileRecordingsFolder(provider.GetRequiredService<ILogger<FileRecordingsFolder>>()));
        services.AddSingleton<IWowLogsLocator>(provider => new FileWowLogsLocator(provider.GetRequiredService<ILogger<FileWowLogsLocator>>()));
        services.AddSingleton<IRunwindAddon>(provider => new FileRunwindAddon(provider.GetRequiredService<ILogger<FileRunwindAddon>>()));
        services.AddSingleton<IWowProcess>(provider => new SystemWowProcess(provider.GetRequiredService<ILogger<SystemWowProcess>>()));
        services.AddSingleton<IFolderOpener>(provider => new SystemFolderOpener(provider.GetRequiredService<ILogger<SystemFolderOpener>>()));
        services.AddSingleton<IRunOriginSource>(provider => new HttpRaiderIoRunOriginSource(
            new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpRaiderIoRunOriginSource>>()));
        services.AddSingleton<IWarcraftLogsLogSource>(provider => new HttpWarcraftLogsLogSource(
            new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
            provider.GetRequiredService<WarcraftLogsSession>(),
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpWarcraftLogsLogSource>>()));
        services.AddSingleton<IGameDataSource>(provider => new HttpWagoGameDataSource(
            // The tables are text and compress to a fraction. The timeout covers the answer's headers; a stalled body is the source's to notice.
            new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(60) },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            Path.Combine(provider.GetRequiredService<AppLocations>().GameDataDir, GameDataSourceId.Db2.Key, "download"),
            provider.GetRequiredService<ILogger<HttpWagoGameDataSource>>()));
        services.AddSingleton<IGameDataSource>(provider => new HttpOmniCdGameDataSource(
            // The list's zip is under a megabyte.
            new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpOmniCdGameDataSource>>()));
        services.AddSingleton<IGameDataSource>(provider => new HttpBossModGameDataSource(
            // The two addons' zips are a few megabytes.
            new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpBossModGameDataSource>>()));
        services.AddSingleton<IGameDataSource>(provider => new HttpMdtGameDataSource(
            // The addon's zip is some 15 MB, mostly map textures.
            new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpMdtGameDataSource>>()));
        services.AddSingleton<IIconSource>(provider => new HttpWowheadIconSource(
            // An icon is a few kilobytes; anything far past that is no icon.
            new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 1 << 20 },
            provider.GetRequiredService<TimeProvider>(),
            UserAgent(),
            provider.GetRequiredService<ILogger<HttpWowheadIconSource>>()));
        services.AddSingleton<IGameDataStore>(provider => new FolderGameDataStore(
            provider.GetRequiredService<AppLocations>().GameDataDir,
            provider.GetRequiredService<ILogger<FolderGameDataStore>>()));
        services.AddSingleton<IProcessRunner, SystemProcessRunner>();
        services.AddSingleton<IToolProbe>(provider => new ProcessToolProbe(
            ProgramSpec.YtDlp,
            provider.GetRequiredService<IProcessRunner>(),
            Environment.GetEnvironmentVariable,
            File.Exists,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ProcessToolProbe>>()));
        services.AddSingleton<IToolProbe>(provider => new ProcessToolProbe(
            ProgramSpec.Deno,
            provider.GetRequiredService<IProcessRunner>(),
            Environment.GetEnvironmentVariable,
            File.Exists,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ProcessToolProbe>>()));
        services.AddSingleton<IToolProbe>(provider => new GpuScreenRecorderProbe(
            new ProcessToolProbe(
                ProgramSpec.GpuScreenRecorder,
                provider.GetRequiredService<IProcessRunner>(),
                Environment.GetEnvironmentVariable,
                File.Exists,
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<ProcessToolProbe>>()),
            provider.GetRequiredService<IProcessRunner>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<GpuScreenRecorderProbe>>()));
        services.AddSingleton<IToolProbe>(provider => new ProcessToolProbe(
            ProgramSpec.Ffmpeg,
            provider.GetRequiredService<IProcessRunner>(),
            Environment.GetEnvironmentVariable,
            File.Exists,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ProcessToolProbe>>()));
        services.AddSingleton<IFootageResolver, YtDlpTwitchResolver>();
        services.AddSingleton<IFootageResolver, YtDlpYouTubeResolver>();
        services.AddSingleton<IFootageResolver>(provider =>
        {
            // Read on every resolve: the Recordings folder setting can change while Runwind runs.
            var settings = provider.GetRequiredService<RecorderSettingsSession>();
            return new LocalFootageResolver(() => settings.RecordingsFolder, provider.GetRequiredService<ILogger<LocalFootageResolver>>());
        });
        services.AddSingleton<ILibraryStore>(provider => new FolderLibraryStore(
            provider.GetRequiredService<AppLocations>().LibraryDir,
            // Read on every removal: the Recordings folder setting can change while Runwind runs.
            () => provider.GetRequiredService<RecorderSettingsSession>().RecordingsFolder,
            RunFileCodec.Current,
            provider.GetRequiredService<ILogger<FolderLibraryStore>>()));
        return services;
    }

    // "Runwind/0.1.0": says who is asking, and nothing about the user.
    private static string UserAgent()
    {
        var version = typeof(ServiceCollectionExtensions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return $"Runwind/{(plus < 0 ? version : version[..plus])}";
    }
}
