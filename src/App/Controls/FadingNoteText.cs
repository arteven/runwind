using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;

namespace Runwind.App.Controls;

/// <summary>
/// The text of a fading note: there at once when <see cref="IsShown"/> turns on, and faded out when it
/// turns off. It keeps its place in the layout either way, so nothing beside it moves.
/// </summary>
public sealed class FadingNoteText : TextBlock
{
    public static readonly StyledProperty<bool> IsShownProperty = AvaloniaProperty.Register<FadingNoteText, bool>(nameof(IsShown));

    public FadingNoteText()
    {
        Opacity = 0;
        IsHitTestVisible = false;
    }

    public bool IsShown
    {
        get => GetValue(IsShownProperty);
        set => SetValue(IsShownProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsShownProperty)
        {
            // Only going away is animated: a key press is answered at once.
            Transitions = IsShown ? null : [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(400) }];
            Opacity = IsShown ? 1 : 0;
        }
    }
}
