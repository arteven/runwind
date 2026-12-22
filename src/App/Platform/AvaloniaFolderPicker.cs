using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;

namespace Runwind.App.Platform;

/// <summary>The folder dialog of the desktop, through the main window's storage provider.</summary>
public sealed class AvaloniaFolderPicker(ILogger<AvaloniaFolderPicker> logger) : IFolderPicker
{
    public async Task<FolderPick> PickFolderAsync(string title, string? startIn, CancellationToken cancellationToken)
    {
        try
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
                || window.StorageProvider is not { CanPickFolder: true } storage)
            {
                logger.LogWarning("There is no folder dialog to ask for {Title}", title);
                return new FolderPick.Unavailable("Couldn't open a folder dialog.");
            }

            var start = startIn is not null && Directory.Exists(startIn) ? await storage.TryGetFolderFromPathAsync(startIn) : null;
            var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false, SuggestedStartLocation = start });
            if (picked.Count == 0)
            {
                return new FolderPick.Cancelled();
            }

            // A folder the platform gives no local path for (a sandbox portal's) can't be written to by path.
            if (picked[0].TryGetLocalPath() is not { } path)
            {
                logger.LogWarning("The folder chosen for {Title} has no local path", title);
                return new FolderPick.Unavailable("That folder has no path on this computer.");
            }

            logger.LogInformation("{Title}: {Path} chosen", title, path);
            return new FolderPick.Chosen(path);
        }
        catch (Exception ex)
        {
            // The edge of the action: whatever went wrong ends as a line on the screen, not a crash.
            logger.LogError(ex, "The folder dialog for {Title} failed", title);
            return new FolderPick.Unavailable("Couldn't open a folder dialog.");
        }
    }
}
