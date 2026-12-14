using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Runwind.App.Controls;

/// <summary>
/// A running clock that never moves what is beside it: its digits are all one width, and it takes the room of the
/// earliest and the latest time it can show, with the time at the right of it.
/// </summary>
public sealed class ClockText : TextBlock
{
    public static readonly StyledProperty<string?> EarliestProperty = AvaloniaProperty.Register<ClockText, string?>(nameof(Earliest));

    public static readonly StyledProperty<string?> LatestProperty = AvaloniaProperty.Register<ClockText, string?>(nameof(Latest));

    static ClockText() => AffectsMeasure<ClockText>(EarliestProperty, LatestProperty);

    public ClockText()
    {
        FontFeatures = [FontFeature.Parse("tnum")];
        TextAlignment = TextAlignment.Right;
    }

    public string? Earliest
    {
        get => GetValue(EarliestProperty);
        set => SetValue(EarliestProperty, value);
    }

    public string? Latest
    {
        get => GetValue(LatestProperty);
        set => SetValue(LatestProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return size.WithWidth(Math.Max(size.Width, Math.Max(WidthOf(Earliest), WidthOf(Latest))));
    }

    private double WidthOf(string? time)
    {
        if (string.IsNullOrEmpty(time))
        {
            return 0;
        }

        using var layout = new TextLayout(time, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, null, fontFeatures: FontFeatures);
        return Math.Ceiling(layout.WidthIncludingTrailingWhitespace);
    }
}
