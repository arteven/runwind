using Avalonia;
using Avalonia.Controls;

namespace Runwind.App.Controls;

/// <summary>The red dot of a key being recorded: still, or blinking about once a second.</summary>
public partial class RecordingDot : UserControl
{
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<RecordingDot, double>(nameof(Size), defaultValue: 10);

    public static readonly StyledProperty<bool> BlinksProperty =
        AvaloniaProperty.Register<RecordingDot, bool>(nameof(Blinks));

    public static readonly DirectProperty<RecordingDot, bool> IsBlinkingProperty =
        AvaloniaProperty.RegisterDirect<RecordingDot, bool>(nameof(IsBlinking), dot => dot.IsBlinking);

    private bool _isBlinking;

    public RecordingDot()
    {
        InitializeComponent();
    }

    /// <summary>The dot's diameter.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Whether the dot blinks. It stays still in snapshots (<see cref="StatusIcon.AnimateByDefault"/> off), so a golden is the same pixels every time.</summary>
    public bool Blinks
    {
        get => GetValue(BlinksProperty);
        set => SetValue(BlinksProperty, value);
    }

    /// <summary>True while the dot blinks: it is asked to, and animations are on.</summary>
    public bool IsBlinking
    {
        get => _isBlinking;
        private set => SetAndRaise(IsBlinkingProperty, ref _isBlinking, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BlinksProperty)
        {
            IsBlinking = Blinks && StatusIcon.AnimateByDefault;
        }
    }
}
