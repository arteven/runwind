using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Runwind.ViewModels.Replay;

/// <summary>One ticked or unticked line of a lane's popover.</summary>
public sealed partial class LaneMenuChoice : ObservableObject
{
    private readonly Func<bool> _isOn;
    private readonly Func<string?> _disabledTip;

    /// <param name="isOn">Whether the line is ticked, asked again at each <see cref="Refresh"/>.</param>
    /// <param name="choose">Ticks or unticks it, given what it is to be.</param>
    /// <param name="disabledTip">Why the line can't be chosen now, or null when it can.</param>
    public LaneMenuChoice(string label, Func<bool> isOn, Action<bool> choose, Func<string?>? disabledTip = null, MarkKind? swatch = null)
    {
        Label = label;
        Swatch = swatch;
        _isOn = isOn;
        _disabledTip = disabledTip ?? (() => null);
        ToggleCommand = new RelayCommand(() => choose(!_isOn()), () => IsEnabled);
        Refresh();
    }

    public string Label { get; }

    /// <summary>The kind of mark whose colour the line's square is, as a legend; null for no square.</summary>
    public MarkKind? Swatch { get; }

    public IRelayCommand ToggleCommand { get; }

    [ObservableProperty]
    public partial bool IsOn { get; private set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; private set; }

    [ObservableProperty]
    public partial string? DisabledTip { get; private set; }

    public void Refresh()
    {
        IsOn = _isOn();
        DisabledTip = _disabledTip();
        IsEnabled = DisabledTip is null;
        ToggleCommand?.NotifyCanExecuteChanged();
    }
}

/// <summary>A popover of a Tracked player's lane: what of one role to show, and a Reset.</summary>
/// <param name="Title">Whose it is: "Healer rows", "DPS casts".</param>
public sealed record LaneMenu(string Title, ImmutableArray<LaneMenuChoice> Choices, IRelayCommand ResetCommand)
{
    public void Refresh()
    {
        foreach (var choice in Choices)
        {
            choice.Refresh();
        }
    }
}
