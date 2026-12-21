namespace Runwind.Core.Recording;

/// <summary>Where the capture engine stands with the system's window picker, as the Screen capture row shows it.</summary>
public enum CaptureState
{
    /// <summary>Not capturing and nothing wrong: the engine isn't started (the game isn't running, or it was stopped), or is starting with a saved permission.</summary>
    Idle,

    /// <summary>The system's window picker is expected or open, and waits for the user for as long as it takes.</summary>
    PickerWaiting,

    /// <summary>The picker was cancelled: the engine ended without capturing a frame, having asked for the picker.</summary>
    Declined,

    /// <summary>It shows frames.</summary>
    Running,
}
