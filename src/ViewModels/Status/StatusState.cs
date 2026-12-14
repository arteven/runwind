namespace Runwind.ViewModels.Status;

/// <summary>How one component, or the app as a whole, is doing. Each state is one icon.</summary>
public enum StatusState
{
    /// <summary>Up to date, connected: muted check.</summary>
    Ok,

    /// <summary>Needs attention, not connected: amber clock.</summary>
    Warning,

    /// <summary>An error, such as a failed update or a refused client: red.</summary>
    Error,

    /// <summary>Working on it: teal ring.</summary>
    Busy,

    /// <summary>Not there at all, no copy to fall back on: red cross.</summary>
    Missing,
}
