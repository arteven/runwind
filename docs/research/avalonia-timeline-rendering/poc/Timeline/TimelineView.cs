using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace TimelinePoc;

/// <summary>
/// Row headers are ordinary Avalonia controls (they need buttons, menus, focus); the plot area is two custom-drawn layers.
/// Owns the time window: zoom (wheel, eased), pan (drag, shift+wheel), click to seek, hover tooltips.
/// </summary>
public sealed class TimelineView : Grid
{
    public TimelineCanvas Canvas { get; } = new();
    public PlayheadLayer Playhead { get; } = new();
    public Panel Plot { get; } = new() { ClipToBounds = true };
    public TimelineModel Model { get; }

    public double PlayheadMs { get; private set; }
    public event Action<double>? SeekRequested;

    double _targetStart, _targetEnd;
    bool _easing;
    Point? _pressAt;
    double _pressStart;
    (Row, Mark)? _hover;

    public TimelineView(TimelineModel model, IconAtlas atlas, bool layered)
    {
        Model = model;
        Canvas.Model = model;
        Canvas.Atlas = atlas;
        Canvas.DrawPlayhead = !layered;
        ColumnDefinitions = new ColumnDefinitions("170,*");
        Background = Ui.Ground;

        var headers = new StackPanel();
        foreach (var row in model.Rows) headers.Children.Add(Header(row));
        Children.Add(new Border { Child = headers, Background = Ui.Surface2, BorderBrush = Ui.Line.Brush, BorderThickness = new Thickness(0, 0, 1, 0) });

        Plot.Children.Add(Canvas);
        if (layered) Plot.Children.Add(Playhead);
        SetColumn(Plot, 1);
        Children.Add(Plot);

        // Tooltips for drawn marks: one ToolTip on the plot whose content follows the hit-tested mark.
        ToolTip.SetShowDelay(Plot, 250);
        ToolTip.SetPlacement(Plot, PlacementMode.Pointer);
        Plot.PointerMoved += OnMoved;
        Plot.PointerExited += (_, _) => SetHover(null);
        Plot.PointerPressed += (_, e) => { _pressAt = e.GetPosition(Plot); _pressStart = Canvas.Start; e.Pointer.Capture(Plot); };
        Plot.PointerReleased += OnReleased;
        Plot.PointerWheelChanged += OnWheel;
        Plot.SizeChanged += (_, _) => Relayout();
    }

    Control Header(Row row)
    {
        var name = new TextBlock
        {
            Text = row.Label, FontSize = row.LaneHeader ? 13 : 11, FontWeight = row.LaneHeader || row.Sub is not null ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center,
        };
        var panel = new StackPanel { Orientation = row.Sub is not null && !row.LaneHeader ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = row.LaneHeader ? 6 : 0, Margin = new Thickness(row.LaneHeader ? 8 : 18, 0, 4, 0) };
        if (row.LaneHeader) panel.Children.Add(new Border { Width = 3, Height = 14, Background = Ui.Fill(Cat.Personal) });
        panel.Children.Add(name);
        if (row.Sub is not null) panel.Children.Add(new TextBlock { Text = row.Sub, FontSize = 11, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center });
        if (row.Sub == "Healer")
            panel.Children.Add(new Button { Content = "☰", FontSize = 10, Padding = new Thickness(4, 0), MinHeight = 0, Height = 18 });
        return new Border { Height = row.Height, Child = panel, BorderBrush = Ui.Line.Brush, BorderThickness = new Thickness(0, 0, 0, 1) };
    }

    public void SetWindow(double start, double end)
    {
        _targetStart = start; _targetEnd = end;
        Canvas.SetWindow(start, end);
        Relayout();
    }

    public void SetPlayhead(double ms, bool follow = true)
    {
        PlayheadMs = ms;
        var span = Canvas.End - Canvas.Start;
        // Follow by paging: one full re-render when the playhead leaves the window, not one per frame.
        if (follow && !_easing && (ms > Canvas.End - span * 0.05 || ms < Canvas.Start))
            SetWindow(ms - span * 0.1, ms + span * 0.9);
        Relayout();
    }

    void Relayout()
    {
        if (Canvas.DrawPlayhead) { Canvas.PlayheadMs = PlayheadMs; Canvas.InvalidateVisual(); }
        else Playhead.MoveTo(Canvas.X(PlayheadMs), PlayheadMs);
    }

    /// <summary>Eased zoom: each animation frame moves the window 35% of the way to the target and re-renders the static layer.</summary>
    public void ZoomTo(double start, double end)
    {
        (_targetStart, _targetEnd) = Clamp(start, end);
        if (_easing) return;
        _easing = true;
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Ease);
    }

    void Ease(TimeSpan _)
    {
        var s = Canvas.Start + (_targetStart - Canvas.Start) * 0.35;
        var e = Canvas.End + (_targetEnd - Canvas.End) * 0.35;
        var done = Math.Abs(e - _targetEnd) + Math.Abs(s - _targetStart) < (e - s) / Plot.Bounds.Width;
        Canvas.SetWindow(done ? _targetStart : s, done ? _targetEnd : e);
        Relayout();
        if (done) _easing = false;
        else TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Ease);
    }

    (double, double) Clamp(double s, double e)
    {
        var span = Math.Clamp(e - s, 10_000, Model.DurationMs);
        s = Math.Clamp(s, 0, Model.DurationMs - span);
        return (s, s + span);
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        var x = e.GetPosition(Plot).X;
        var (s, en) = (_targetStart, _targetEnd);
        var span = en - s;
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0 || e.Delta.X != 0)
        {
            var d = (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * span * 0.1;
            ZoomTo(s - d, en - d);
        }
        else
        {
            var anchor = s + x / Plot.Bounds.Width * span;
            var f = Math.Pow(1.25, -e.Delta.Y);
            ZoomTo(anchor - (anchor - s) * f, anchor + (en - anchor) * f);
        }
        e.Handled = true;
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(Plot);
        if (_pressAt is { } a && e.GetCurrentPoint(Plot).Properties.IsLeftButtonPressed && Math.Abs(p.X - a.X) > 4)
        {
            var dt = (p.X - a.X) * (Canvas.End - Canvas.Start) / Plot.Bounds.Width;
            var (s, en) = Clamp(_pressStart - dt, _pressStart - dt + (Canvas.End - Canvas.Start));
            SetWindow(s, en);
            return;
        }
        SetHover(Canvas.HitTest(p));
    }

    void SetHover((Row, Mark)? hit)
    {
        if (hit == _hover) return;
        _hover = hit;
        // Null closes an open tooltip; a new value replaces the content of an open one (ToolTipService.TipChanged).
        ToolTip.SetTip(Plot, hit is { } h ? Model.Tooltip(h.Item1, h.Item2) : null);
        if (hit is not null) ToolTip.SetIsOpen(Plot, true);
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressAt is { } a && Math.Abs(e.GetPosition(Plot).X - a.X) <= 4)
        {
            var t = _hover is { } h ? h.Item2.Start : Canvas.T(a.X);
            SetPlayhead(t, follow: false);
            SeekRequested?.Invoke(t);
        }
        _pressAt = null;
        e.Pointer.Capture(null);
    }
}
