using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Runwind.Core.Footage;
using Runwind.Core.Time;
using Runwind.Core.Tools;
using Runwind.Playback.Clock;
using Runwind.Playback.Mpv;

namespace Runwind.Playback;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers this project's services. Needs <see cref="TimeProvider"/>, <see cref="IToolPrograms"/> and logging registered by the
    /// caller. libmpv is not loaded here, nor when the player is built: only when a command first needs it.
    /// </summary>
    public static IServiceCollection AddRunwindPlayback(this IServiceCollection services)
    {
        services.TryAddSingleton(new MpvPlayerOptions());
        services.AddSingleton<MpvFootagePlayer>();
        services.AddSingleton<IToolProbe, MpvToolProbe>();
        // One adapter for now, so it is injected directly: a registry arrives with a second player.
        services.AddSingleton<IFootagePlayer>(provider => provider.GetRequiredService<MpvFootagePlayer>());
        services.AddSingleton<IPlayheadClockFactory, FootagePlayheadClockFactory>();
        return services;
    }
}
