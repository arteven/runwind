using CommunityToolkit.Mvvm.Input;

namespace Runwind.ViewModels;

/// <summary>
/// The question asked when the window is closed, or Quit chosen in the tray, while a key records. Stop and quit ends the app, and
/// the Recorder stops the Recording cleanly and keeps the Run as the app goes down; Cancel leaves everything as it was.
/// </summary>
public sealed partial class QuitWhileRecordingViewModel
{
    public const string Question = "A key is recording. Stop it and quit?";

    /// <summary>The user chose to keep the app open.</summary>
    public event EventHandler? Cancelled;

    /// <summary>The user chose to stop the Recording and quit.</summary>
    public event EventHandler? Confirmed;

    [RelayCommand]
    private void Cancel() => Cancelled?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void StopAndQuit() => Confirmed?.Invoke(this, EventArgs.Empty);
}
