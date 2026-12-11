using Avalonia;
using Avalonia.Controls;
using Runwind.ViewModels.Status;

namespace Runwind.App.Controls;

/// <summary>The 14 px status icon: one glyph per <see cref="StatusState"/>.</summary>
public partial class StatusIcon : UserControl
{
    public static readonly StyledProperty<StatusState> StateProperty =
        AvaloniaProperty.Register<StatusIcon, StatusState>(nameof(State));

    public StatusIcon() => InitializeComponent();

    public StatusState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }
}
