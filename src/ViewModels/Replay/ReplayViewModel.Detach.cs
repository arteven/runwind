using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Runwind.ViewModels.Replay;

// The video in its own window. The Replay is one: the window only shows the picture, the picker and the clock, and hands
// every key to this ViewModel, so moving the video out and back changes nothing about the playhead, the Sync or a Resync.
public sealed partial class ReplayViewModel
{
    /// <summary>True while the video is in its own window. The Footage bar and video band leave the main window, and the timeline takes their height.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsDockedFootageArea))]
    [NotifyPropertyChangedFor(nameof(ShowsFootageBar))]
    public partial bool IsDetached { get; private set; }

    /// <summary>"Pookiexo POV in its own window": what the run header's chip says while the video is out.</summary>
    public string DetachedCaption => $"{Footage.Selected?.PovCaption} in its own window";

    // The chip names whose video is out, which the picker in the video window can change.
    private void OnFootageSelectionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReplayFootage.Selected))
        {
            OnPropertyChanged(nameof(DetachedCaption));
        }
    }

    /// <summary>Moves the video into its own window. Nothing happens without a video to move.</summary>
    [RelayCommand]
    private void Detach()
    {
        if (_disposed || IsDetached || !ShowsFootageArea || !Footage.ShowsVideo)
        {
            return;
        }

        IsDetached = true;
        Footage.SetDetached(true);
        OnPropertyChanged(nameof(DetachedCaption));
        _logger.LogInformation("The video of {RunId} is in its own window", _run.Id);
    }

    /// <summary>Brings the video back into the main window.</summary>
    [RelayCommand]
    private void Dock()
    {
        if (!IsDetached)
        {
            return;
        }

        IsDetached = false;
        Footage.SetDetached(false);
        _logger.LogInformation("The video of {RunId} is docked in the main window", _run.Id);
    }
}
