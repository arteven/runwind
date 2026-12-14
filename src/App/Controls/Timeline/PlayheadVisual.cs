using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The playhead: a solid teal line with its time on a tag, or during a Resync a dashed white one tagged "unlinked". A visual of its own, moved by
/// <see cref="Control.RenderTransform"/> so a tick never redraws the timeline under it. Its line is
/// at the middle of its width; <see cref="TimelinePlot"/> places it.
/// </summary>
public sealed class PlayheadVisual : Control
{
    /// <summary>The width of the visual: room for the tag either side of the line.</summary>
    public const double VisualWidth = 144;

    public static readonly StyledProperty<string> TimeTextProperty =
        AvaloniaProperty.Register<PlayheadVisual, string>(nameof(TimeText), string.Empty);

    public static readonly StyledProperty<bool> IsUnlinkedProperty =
        AvaloniaProperty.Register<PlayheadVisual, bool>(nameof(IsUnlinked));

    static PlayheadVisual()
    {
        AffectsRender<PlayheadVisual>(TimeTextProperty, IsUnlinkedProperty);
    }

    /// <summary>True while the timeline moves apart from the video.</summary>
    public bool IsUnlinked
    {
        get => GetValue(IsUnlinkedProperty);
        set => SetValue(IsUnlinkedProperty, value);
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
        if (IsUnlinked)
        {
            context.DrawLine(TimelinePalette.UnlinkedPen, new Point(middle, 0), new Point(middle, Bounds.Height));
        }
        else
        {
            context.FillRectangle(TimelinePalette.Accent, new Rect(middle - 1, 0, 2, Bounds.Height));
        }

        if (TimeText.Length > 0)
        {
            var (ground, ink) = IsUnlinked ? (TimelinePalette.Unlinked, TimelinePalette.OnUnlinked) : (TimelinePalette.Accent, TimelinePalette.OnAccent);
            var words = IsUnlinked ? $"{TimeText} · unlinked" : TimeText;
            var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), 11, ink);
            var tag = new Rect(middle - (text.Width / 2) - 6, 3, text.Width + 12, 16);
            context.DrawRectangle(ground, null, tag, 2, 2);
            context.DrawText(text, new Point(tag.X + 6, tag.Y + ((tag.Height - text.Height) / 2)));
        }
    }
}
