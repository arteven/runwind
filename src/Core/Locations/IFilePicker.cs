namespace Runwind.Core.Locations;

/// <summary>Asks the user for a file, with the desktop's file dialog.</summary>
public interface IFilePicker
{
    /// <param name="title">What the dialog is headed.</param>
    /// <param name="startIn">The folder it opens in, or null for the dialog's own choice.</param>
    /// <returns>What came of it; why a dialog could not be shown is logged.</returns>
    Task<FilePick> PickFileAsync(string title, string? startIn, CancellationToken cancellationToken);
}

/// <summary>What asking for a file came to. A closed type.</summary>
public abstract record FilePick
{
    private FilePick() { }

    public sealed record Chosen(string Path) : FilePick;

    /// <summary>The user closed the dialog.</summary>
    public sealed record Cancelled : FilePick;

    /// <param name="Reason">One line for the screen.</param>
    public sealed record Unavailable(string Reason) : FilePick;
}
