using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

/// <summary>A zoomed-out look's line in the View settings menu, marked while it is the one in use.</summary>
public sealed partial class ZoomedOutOption(ZoomedOutChoice choice, bool isSelected) : ObservableObject
{
    public ZoomedOutLook Look => choice.Look;

    public string Label => choice.Label;

    public string Tip => choice.Tip;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = isSelected;
}
