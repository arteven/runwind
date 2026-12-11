using Microsoft.Extensions.DependencyInjection;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers this project's services. Needs <see cref="Runwind.Core.WarcraftLogs.WarcraftLogsSession"/>
    /// and <see cref="AppInfo"/> registered by the caller.
    /// </summary>
    public static IServiceCollection AddRunwindViewModels(this IServiceCollection services) => services
        .AddSingleton<StatusBarViewModel>()
        .AddSingleton<LibraryViewModel>()
        .AddSingleton<SettingsViewModel>()
        .AddSingleton<ShellViewModel>();
}
