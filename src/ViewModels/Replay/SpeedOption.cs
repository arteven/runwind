using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

/// <summary>A speed's segment in the View settings menu, marked while it is the one in use.</summary>
public sealed partial class SpeedOption(PlaybackSpeed speed, bool isSelected) : ObservableObject
{
    public PlaybackSpeed Speed => speed;

    /// <summary>"2×".</summary>
    public string Label => speed.ToString();

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = isSelected;
}
