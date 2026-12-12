using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

/// <summary>A follow mode's line in the View settings menu, marked while it is the one in use.</summary>
public sealed partial class FollowOption(FollowChoice choice, bool isSelected) : ObservableObject
{
    public FollowMode Mode => choice.Mode;

    public string Label => choice.Label;

    public string Tip => choice.Tip;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = isSelected;
}
