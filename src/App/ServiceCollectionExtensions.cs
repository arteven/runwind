using Microsoft.Extensions.DependencyInjection;

namespace Runwind.App;

public static class ServiceCollectionExtensions
{
    // Registers this project's services.
    public static IServiceCollection AddRunwindApp(this IServiceCollection services) =>
        services.AddSingleton<MainWindow>();
}
