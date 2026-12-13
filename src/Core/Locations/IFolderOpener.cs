namespace Runwind.Core.Locations;

/// <summary>Shows a folder in the desktop's file manager.</summary>
public interface IFolderOpener
{
    /// <summary>
    /// Opens <paramref name="folder"/>, making it first when nothing has been written there yet. False when it could not
    /// be opened; why is logged.
    /// </summary>
    Task<bool> OpenAsync(string folder, CancellationToken cancellationToken);
}
