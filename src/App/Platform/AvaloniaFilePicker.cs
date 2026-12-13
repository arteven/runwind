using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;

namespace Runwind.App.Platform;

/// <summary>The file dialog of the desktop, through the main window's storage provider.</summary>
public sealed class AvaloniaFilePicker(ILogger<AvaloniaFilePicker> logger) : IFilePicker
{
    public async Task<FilePick> PickFileAsync(string title, string? startIn, CancellationToken cancellationToken)
    {
        try
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
                || window.StorageProvider is not { CanOpen: true } storage)
            {
                logger.LogWarning("There is no file dialog to ask for {Title}", title);
                return new FilePick.Unavailable("Couldn't open a file dialog.");
            }

            var start = startIn is not null && Directory.Exists(startIn) ? await storage.TryGetFolderFromPathAsync(startIn) : null;
            var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, SuggestedStartLocation = start });
            if (picked.Count == 0)
            {
                return new FilePick.Cancelled();
            }

            // A file the platform gives no local path for (a sandbox portal's) can't be run or loaded.
            if (picked[0].TryGetLocalPath() is not { } path)
            {
                logger.LogWarning("The file chosen for {Title} has no local path", title);
                return new FilePick.Unavailable("That file has no path on this computer.");
            }

            logger.LogInformation("{Title}: {Path} chosen", title, path);
            return new FilePick.Chosen(path);
        }
        catch (Exception ex)
        {
            // The edge of the action: whatever went wrong ends as a line on the screen, not a crash.
            logger.LogError(ex, "The file dialog for {Title} failed", title);
            return new FilePick.Unavailable("Couldn't open a file dialog.");
        }
    }
}
