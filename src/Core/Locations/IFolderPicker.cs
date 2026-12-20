namespace Runwind.Core.Locations;

/// <summary>Asks the user for a folder, with the desktop's folder dialog.</summary>
public interface IFolderPicker
{
    /// <param name="title">What the dialog is headed.</param>
    /// <param name="startIn">The folder it opens in, or null for the dialog's own choice.</param>
    /// <returns>What came of it; why a dialog could not be shown is logged.</returns>
    Task<FolderPick> PickFolderAsync(string title, string? startIn, CancellationToken cancellationToken);
}

/// <summary>What asking for a folder came to. A closed type.</summary>
public abstract record FolderPick
{
    private FolderPick() { }

    public sealed record Chosen(string Path) : FolderPick;

    /// <summary>The user closed the dialog.</summary>
    public sealed record Cancelled : FolderPick;

    /// <param name="Reason">One line for the screen.</param>
    public sealed record Unavailable(string Reason) : FolderPick;
}
