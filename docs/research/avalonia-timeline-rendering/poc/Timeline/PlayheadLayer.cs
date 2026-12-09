using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TimelinePoc;

/// <summary>
/// The playhead as its own visual on top of the static layer. Moving it changes only a RenderTransform,
/// a compositor property: no Render call on the UI thread, and the compositor redraws only the old and new strips.
/// Render runs again only when the 0.1 s time tag changes.
/// </summary>
public sealed class PlayheadLayer : Control
{
    readonly TranslateTransform _move = new();
    string _tag = "";

    public PlayheadLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Width = 1;
        RenderTransform = _move;
        RenderTransformOrigin = RelativePoint.TopLeft;
    }

    public void MoveTo(double x, double ms)
    {
        _move.X = x;
        var tag = TimelineCanvas.Clock(ms, tenths: true);
        if (tag != _tag) { _tag = tag; InvalidateVisual(); }
    }

    public override void Render(DrawingContext ctx)
    {
        var ft = new FormattedText(_tag, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ui.FontBold, 11, Ui.OnAccent);
        DrawPlayhead(ctx, 0, Bounds.Height, ft);
    }

    public static void DrawPlayhead(DrawingContext ctx, double x, double h, FormattedText tag)
    {
        ctx.DrawLine(Ui.AccentPen, new Point(x, 0), new Point(x, h));
        var r = new Rect(x - tag.Width / 2 - 6, 1, tag.Width + 12, 17);
        ctx.DrawRectangle(Ui.Accent, null, r, 3, 3);
        ctx.DrawText(tag, new Point(r.X + 6, r.Y + 1));
    }
}
