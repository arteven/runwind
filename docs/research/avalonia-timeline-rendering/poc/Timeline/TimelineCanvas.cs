using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TimelinePoc;

/// <summary>
/// The static layer: everything except the playhead, drawn in one Render override with DrawingContext.
/// Re-rendered only when the time window, the data or the size changes. Only marks inside the window are drawn.
/// </summary>
public sealed class TimelineCanvas : Control
{
    public TimelineModel? Model { get; set; }
    public IconAtlas? Atlas { get; set; }
    public double Start { get; private set; }
    public double End { get; private set; } = 1;

    /// <summary>"Naive" variant for comparison: draw the playhead in this layer too, so every playhead move re-renders all.</summary>
    public bool DrawPlayhead { get; set; }
    public double PlayheadMs { get; set; }

    public double LastRenderMs { get; private set; }
    public int LastMarksDrawn { get; private set; }
    public int Renders { get; private set; }

    public double[] RowTops { get; private set; } = [];

    readonly Dictionary<(string, bool, double), FormattedText> _text = new();
    static readonly StreamGeometry s_triangle = StreamGeometry.Parse("M 0,-6 L 6,5 L -6,5 Z");

    public void SetWindow(double start, double end)
    {
        Start = start; End = end;
        InvalidateVisual();
    }

    public double X(double t) => (t - Start) * Bounds.Width / (End - Start);
    public double T(double x) => Start + x * (End - Start) / Bounds.Width;

    protected override Size MeasureOverride(Size availableSize) =>
        new(0, Model?.Rows.Sum(r => r.Height) ?? 0);

    public override void Render(DrawingContext ctx)
    {
        var started = Stopwatch.GetTimestamp();
        var m = Model; var atlas = Atlas;
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (m is null || atlas is null || w <= 0) return;
        double s = Start, k = w / (End - Start);
        double X(double t) => (t - s) * k;
        var drawn = 0;

        ctx.FillRectangle(Ui.Surface, new Rect(0, 0, w, h));
        var tops = new double[m.Rows.Length + 1];
        for (var i = 0; i < m.Rows.Length; i++) tops[i + 1] = tops[i] + m.Rows[i].Height;
        RowTops = tops;
        var bodyTop = tops[1];

        // Behind everything: Spike bands, Lust hatching.
        foreach (var sp in m.Spikes)
            if (sp.End >= s && sp.Start <= End)
                ctx.FillRectangle(Ui.Spike, new Rect(X(sp.Start), bodyTop, Math.Max(1, (sp.End - sp.Start) * k), h - bodyTop));
        foreach (var (ls, le) in m.Lust)
        {
            if (le < s || ls > End) continue;
            var r = new Rect(X(ls), bodyTop, (le - ls) * k, h - bodyTop);
            using (ctx.PushClip(r))
                for (var x = r.X - h; x < r.Right; x += 9)
                    ctx.DrawLine(Ui.LustHatch, new Point(x, h), new Point(x + h, bodyTop));
            ctx.DrawLine(Ui.LustEdge, r.TopLeft, r.BottomLeft);
            ctx.DrawLine(Ui.LustEdge, r.TopRight, r.BottomRight);
            var tag = Text("Lust " + Clock(ls), false, 10);
            var tr = new Rect(r.X + 3, tops[2] + 2, tag.Width + 8, 14);
            ctx.DrawRectangle(Ui.LustTag, null, tr, 3, 3);
            ctx.DrawText(tag, tr.TopLeft + new Point(4, 1));
            drawn++;
        }

        // Time axis: pick a tick step that leaves >= 90 px between labels.
        var step = new[] { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600 }.Select(x => x * 1000.0).First(x => x * k >= 90 || x >= 600_000);
        for (var t = Math.Floor(s / step) * step; t <= End; t += step)
        {
            var x = X(t);
            ctx.DrawLine(Ui.Line, new Point(x, 0), new Point(x, h));
            ctx.DrawText(Text(Clock(t), false, 11), new Point(x + 4, 4));
        }

        for (var i = 0; i < m.Rows.Length; i++)
        {
            var row = m.Rows[i];
            var (y0, rh) = (tops[i], row.Height);
            if (i > 0) ctx.DrawLine(Ui.Line, new Point(0, y0), new Point(w, y0));
            var (from, to) = row.Visible(s, End);
            var lastX = new[] { double.MinValue, double.MinValue };
            for (var j = from; j < to; j++)
            {
                var mk = row.Marks[j];
                var x = X(mk.Start);
                var x1 = X(mk.End);
                if (x1 < -20 || x > w + 20) continue;
                switch (mk.Kind)
                {
                    case MarkKind.Spike:
                        ctx.DrawRectangle(Ui.SpikeChip, null, new Rect(x, 6, Math.Max(10, x1 - x), 12), 3, 3);
                        break;
                    case MarkKind.Pull:
                        var pr = new Rect(x, y0 + 2, x1 - x, rh - 4);
                        ctx.DrawRectangle(mk.Cat == Cat.Boss ? Ui.Boss : Ui.Trash, null, pr, 2, 2);
                        ctx.DrawLine(mk.Cat == Cat.Boss ? Ui.BossEdge : Ui.TrashEdge, pr.TopLeft, pr.BottomLeft);
                        if (pr.Width > 50)
                            using (ctx.PushClip(pr))
                                ctx.DrawText(Text((mk.Cat == Cat.Boss ? "Boss " : "Pull ") + (mk.Id + 1), false, 11), new Point(Math.Max(x, 0) + 6, y0 + 2));
                        break;
                    case MarkKind.Icon:
                    {
                        const double size = 13;
                        // Compact rows stack overlapping icons into a second line when the row is tall enough.
                        var lines = rh >= 30 ? 2 : 1;
                        var line = 0;
                        while (line < lines && x < lastX[line] + size + 1) line++;
                        if (line == lines)
                        {
                            if (x - lastX[0] < 2) continue; // level of detail: fully overlapped, skip
                            line = 0;
                        }
                        lastX[line] = x;
                        var top = lines == 2 ? y0 + 3 + line * (size + 2) : y0 + (rh - size) / 2;
                        var dest = new Rect(x, top, size, size);
                        if (mk.End > mk.Start)
                            ctx.FillRectangle(Ui.Fill(mk.Cat), new Rect(x + size, top + size - 2, Math.Max(0, x1 - x - size), 2));
                        ctx.DrawImage(atlas.Bitmap, atlas.Source(mk.Icon), dest);
                        ctx.DrawRectangle(null, Ui.Border(mk.Cat), dest.Deflate(0.75), 2, 2);
                        break;
                    }
                    case MarkKind.Bar:
                        ctx.DrawRectangle(Ui.DebuffBar, null, new Rect(x, y0 + rh / 2 - 4, Math.Max(2, x1 - x), 8), 2, 2);
                        break;
                    case MarkKind.Tick:
                        if (x - lastX[0] < 1.5) continue; // level of detail when zoomed out
                        lastX[0] = x;
                        ctx.FillRectangle(Ui.CastTick, new Rect(x, y0 + rh / 2 - 4, 1.5, 8));
                        break;
                    case MarkKind.Death:
                        ctx.DrawEllipse(Ui.Death, null, new Point(x, y0 + rh / 2), 8, 8);
                        ctx.DrawEllipse(Ui.White, null, new Point(x, y0 + rh / 2 - 1), 3.5, 3.5);
                        ctx.DrawLine(Ui.DeathLine, new Point(x, y0 + rh / 2 + 8), new Point(x, h));
                        break;
                    case MarkKind.NearDeath:
                        using (ctx.PushTransform(Matrix.CreateTranslation(x, y0 + rh / 2)))
                            ctx.DrawGeometry(Ui.NearDeath, null, s_triangle);
                        break;
                }
                drawn++;
            }

            if (row.Series is { Length: > 1 } series)
            {
                var a = Math.Max(0, LowerBound(series, (int)s) - 1);
                var b = Math.Min(series.Length, LowerBound(series, (int)End) + 1);
                if (b - a > 1)
                {
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        gc.BeginFigure(new Point(X(series[a].T), y0 + rh - 2 - series[a].V * (rh - 4)), false);
                        for (var j = a + 1; j < b; j++)
                            gc.LineTo(new Point(X(series[j].T), y0 + rh - 2 - series[j].V * (rh - 4)));
                        gc.EndFigure(false);
                    }
                    ctx.DrawGeometry(null, Ui.ManaPen, g);
                    drawn += b - a;
                }
            }
        }

        if (DrawPlayhead) PlayheadLayer.DrawPlayhead(ctx, X(PlayheadMs), h, Text(Clock(PlayheadMs, true), true, 11));

        LastMarksDrawn = drawn;
        Renders++;
        LastRenderMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    static int LowerBound((int T, float V)[] a, int t)
    {
        int lo = 0, hi = a.Length;
        while (lo < hi) { var mid = (lo + hi) >> 1; if (a[mid].T < t) lo = mid + 1; else hi = mid; }
        return lo;
    }

    /// <summary>Hit test in O(log n): row from y, then a window query of ±6 px around x in that row.</summary>
    public (Row Row, Mark Mark)? HitTest(Point p)
    {
        if (Model is null || RowTops.Length == 0) return null;
        var i = Array.BinarySearch(RowTops, p.Y);
        i = i >= 0 ? i : ~i - 1;
        if (i < 0 || i >= Model.Rows.Length) return null;
        var row = Model.Rows[i];
        var tol = 7 * (End - Start) / Bounds.Width;
        var t = T(p.X);
        var (from, to) = row.Visible(t - tol, t + tol);
        (Row, Mark)? best = null;
        var bestD = double.MaxValue;
        for (var j = from; j < to; j++)
        {
            var mk = row.Marks[j];
            var d = t >= mk.Start && t <= mk.End ? 0 : Math.Min(Math.Abs(t - mk.Start), Math.Abs(t - mk.End));
            if (d <= tol && d < bestD) { bestD = d; best = (row, mk); }
        }
        return best;
    }

    FormattedText Text(string s, bool bold, double size)
    {
        if (!_text.TryGetValue((s, bold, size), out var ft))
        {
            if (_text.Count > 512) _text.Clear();
            _text[(s, bold, size)] = ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                bold ? Ui.FontBold : Ui.Font, size, bold ? Ui.OnAccent : Ui.Muted);
        }
        return ft;
    }

    public static string Clock(double ms, bool tenths = false)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return tenths ? $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
