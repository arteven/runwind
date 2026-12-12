using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The playhead: a solid teal line with its time on a tag. A visual of its own, moved by
/// <see cref="Control.RenderTransform"/> so a tick never redraws the timeline under it. Its line is
/// at the middle of its width; <see cref="TimelinePlot"/> places it.
/// </summary>
public sealed class PlayheadVisual : Control
{
    /// <summary>The width of the visual: room for the tag either side of the line.</summary>
    public const double VisualWidth = 72;

    public static readonly StyledProperty<string> TimeTextProperty =
        AvaloniaProperty.Register<PlayheadVisual, string>(nameof(TimeText), string.Empty);

    static PlayheadVisual()
    {
        AffectsRender<PlayheadVisual>(TimeTextProperty);
    }

    public string TimeText
    {
        get => GetValue(TimeTextProperty);
        set => SetValue(TimeTextProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(VisualWidth, double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);

    public override void Render(DrawingContext context)
    {
        var middle = VisualWidth / 2;
        context.FillRectangle(TimelinePalette.Accent, new Rect(middle - 1, 0, 2, Bounds.Height));

        if (TimeText.Length > 0)
        {
            var text = new FormattedText(TimeText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), 11, TimelinePalette.OnAccent);
            var tag = new Rect(middle - (text.Width / 2) - 6, 3, text.Width + 12, 16);
            context.DrawRectangle(TimelinePalette.Accent, null, tag, 2, 2);
            context.DrawText(text, new Point(tag.X + 6, tag.Y + ((tag.Height - text.Height) / 2)));
        }
    }
}
