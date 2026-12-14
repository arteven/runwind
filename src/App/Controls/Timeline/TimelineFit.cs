using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// Draws the timeline larger where there is room for it: rows, icons and words alike, as large as lets all the rows
/// still fit, never more than twice, and never so large that it is narrower than on the boards. The child is laid out
/// in the smaller space and scaled up, so the pointer and the drawing go on in the timeline's own pixels.
/// </summary>
public sealed class TimelineFit : Decorator
{
    /// <summary>How tall the rows to fit are, in the timeline's own pixels.</summary>
    public static readonly StyledProperty<double> RowsHeightProperty = AvaloniaProperty.Register<TimelineFit, double>(nameof(RowsHeight));

    private const double BoardWidth = 1280;
    private const double Largest = 2;

    static TimelineFit() => AffectsMeasure<TimelineFit>(RowsHeightProperty);

    public double RowsHeight
    {
        get => GetValue(RowsHeightProperty);
        set => SetValue(RowsHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var scale = ScaleFor(availableSize);
        Child?.Measure(availableSize / scale);
        return (Child?.DesiredSize ?? default) * scale;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            var scale = ScaleFor(finalSize);
            child.RenderTransformOrigin = RelativePoint.TopLeft;
            child.RenderTransform = scale > 1 ? new ScaleTransform(scale, scale) : null;
            child.Arrange(new Rect(finalSize / scale));
        }

        return finalSize;
    }

    // Down to whole hundredths, so that a rounding never makes the rows a hair too tall and brings in a scrollbar.
    private double ScaleFor(Size room) => RowsHeight > 0
        ? Math.Floor(Math.Clamp(Math.Min(room.Width / BoardWidth, room.Height / RowsHeight), 1, Largest) * 100) / 100
        : 1;
}
