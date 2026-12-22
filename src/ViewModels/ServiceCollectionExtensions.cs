using Microsoft.Extensions.DependencyInjection;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Replay;
using Runwind.ViewModels.Status;
using Runwind.ViewModels.Tools;

namespace Runwind.ViewModels;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers this project's services. Needs <see cref="Runwind.Core.WarcraftLogs.WarcraftLogsSession"/>,
    /// <see cref="Runwind.Core.WarcraftLogs.WarcraftLogsBudget"/>,
    /// <see cref="Runwind.Core.Library.RunLibrary"/>, <see cref="Runwind.Core.Library.OpenRunWorkflow"/>, <see cref="Runwind.Core.Library.AttachLogWorkflow"/>, <see cref="Runwind.Core.Library.RedownloadLogWorkflow"/>, <see cref="Runwind.Core.Library.RefreshRunWorkflow"/>,
    /// <see cref="Runwind.Core.Replay.LoadReplayWorkflow"/>, <see cref="Runwind.Core.Footage.OpenFootageWorkflow"/>, <see cref="Runwind.Core.Footage.CheckFootageWorkflow"/>, <see cref="Runwind.Core.Time.PlayheadClockRegistry"/>, <see cref="Runwind.Core.GameData.GameDataSession"/>, <see cref="Runwind.Core.GameData.SpellIcons"/>, <see cref="Microsoft.Extensions.Logging.ILoggerFactory"/>,
    /// <see cref="Runwind.Core.Tools.ToolsSession"/>, <see cref="Runwind.Core.Locations.IFilePicker"/>, <see cref="Runwind.Core.Settings.RecorderSettingsSession"/>, <see cref="Runwind.Core.Recording.IRecordingsFolder"/>, <see cref="Runwind.Core.Locations.IFolderPicker"/>, <see cref="Runwind.Core.Recording.IWowLogsLocator"/>, <see cref="Runwind.Core.Recording.IRecorderStatusSource"/>, <see cref="Runwind.Core.Recording.RunwindAddonSession"/>, <see cref="Runwind.Core.Library.YourCharacters"/>, <see cref="TimeProvider"/> and <see cref="AppInfo"/> registered by the caller.
    /// </summary>
    public static IServiceCollection AddRunwindViewModels(this IServiceCollection services) => services
        .AddSingleton<ToolsViewModel>()
        .AddSingleton<LogStatuses>()
        .AddSingleton<LogActions>()
        .AddSingleton<FootageStatuses>()
        .AddSingleton<RefreshStatuses>()
        .AddSingleton<RefreshActions>()
        .AddSingleton<GameDataViewModel>()
        .AddSingleton<CombatLoggingViewModel>()
        .AddSingleton<RecordingNowViewModel>()
        .AddSingleton<RecorderGroupViewModel>()
        .AddSingleton<StatusBarViewModel>()
        .AddSingleton<RecordingSettingsViewModel>()
        .AddSingleton<VideoAudioSettingsViewModel>()
        .AddSingleton<LibraryViewModel>()
        .AddSingleton<SettingsViewModel>()
        .AddSingleton<ReplayViewModelFactory>()
        .AddSingleton<ShellViewModel>();
}
