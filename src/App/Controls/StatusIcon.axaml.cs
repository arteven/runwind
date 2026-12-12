using Avalonia;
using Avalonia.Controls;
using Runwind.ViewModels.Status;

namespace Runwind.App.Controls;

/// <summary>The 14 px status icon: one glyph per <see cref="StatusState"/>.</summary>
public partial class StatusIcon : UserControl
{
    public static readonly StyledProperty<StatusState> StateProperty =
        AvaloniaProperty.Register<StatusIcon, StatusState>(nameof(State));

    /// <summary>Whether a new icon's ring spins. Off only for snapshots, so the ring is the same pixels in every frame.</summary>
    public static bool AnimateByDefault { get; set; } = true;

    public static readonly StyledProperty<bool> AnimatesProperty =
        AvaloniaProperty.Register<StatusIcon, bool>(nameof(Animates), defaultValue: true);

    public StatusIcon()
    {
        InitializeComponent();
        Animates = AnimateByDefault;
    }

    /// <summary>True while the busy ring spins.</summary>
    public bool Animates
    {
        get => GetValue(AnimatesProperty);
        set => SetValue(AnimatesProperty, value);
    }

    public StatusState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }
}
