using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;

namespace Runwind.Sources.Files;

/// <summary>
/// Opens a folder with the desktop's own opener: <c>xdg-open</c>, or <c>explorer.exe</c> on Windows. The program is
/// left running if it stays: the file manager is the user's to close.
/// </summary>
/// <param name="program">The opener to run, the system's when null.</param>
/// <param name="wait">How long to wait for the opener to say it failed.</param>
public sealed class SystemFolderOpener(ILogger<SystemFolderOpener> logger, string? program = null, TimeSpan? wait = null) : IFolderOpener
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly string _program = program ?? (OperatingSystem.IsWindows() ? "explorer.exe" : "xdg-open");

    public async Task<bool> OpenAsync(string folder, CancellationToken cancellationToken)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(folder);
            }
            else
            {
                // Runwind's folders are the user's own, as the files written into them are.
                Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var start = new ProcessStartInfo(_program) { UseShellExecute = false };
            start.ArgumentList.Add(folder);
            using var process = Process.Start(start);
            if (process is null)
            {
                logger.LogError("Could not open {Folder}: {Program} did not start", folder, _program);
                return false;
            }

            using var waited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            waited.CancelAfter(wait ?? Wait);
            try
            {
                await process.WaitForExitAsync(waited.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation("Opened {Folder}: {Program} is still running", folder, _program);
                return true;
            }

            // Explorer ends with 1 when it has opened the folder, so its code says nothing.
            if (process.ExitCode != 0 && !OperatingSystem.IsWindows())
            {
                logger.LogError("Could not open {Folder}: {Program} ended with {ExitCode}", folder, _program, process.ExitCode);
                return false;
            }

            logger.LogInformation("Opened {Folder}: {Program} ended with {ExitCode}", folder, _program, process.ExitCode);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Could not open {Folder} with {Program}", folder, _program);
            return false;
        }
    }
}
