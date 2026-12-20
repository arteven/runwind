using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Sources.Processes;

/// <summary>Looks for the game in the system's process list: <c>Wow</c> on Windows, <c>Wow.exe</c> as Wine (Lutris) names it.</summary>
public sealed class SystemWowProcess(ILogger<SystemWowProcess> logger) : IWowProcess
{
    public Task<bool> IsRunningAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        try
        {
            var processes = Process.GetProcesses();
            try
            {
                return processes.Any(process => IsWowName(process.ProcessName));
            }
            finally
            {
                foreach (var process in processes)
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            logger.LogWarning(ex, "The process list can't be read, taking the game as not running");
            return false;
        }
    }, cancellationToken);

    /// <summary>Whether a process name is retail's: <c>Wow</c> or <c>Wow.exe</c>, in any case.</summary>
    public static bool IsWowName(string name) =>
        string.Equals(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name, "Wow", StringComparison.OrdinalIgnoreCase);
}
