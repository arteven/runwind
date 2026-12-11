namespace Runwind.ViewModels.Status;

/// <summary>How one component, or the app as a whole, is doing. Each state is one icon.</summary>
public enum StatusState
{
    /// <summary>Up to date, connected: muted check.</summary>
    Ok,

    /// <summary>Needs attention, not connected: amber clock.</summary>
    Warning,

    /// <summary>An error or a missing piece: red.</summary>
    Error,

    /// <summary>Working on it: teal ring.</summary>
    Busy,
}
