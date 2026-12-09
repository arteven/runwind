using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace TimelinePoc;

public sealed class App : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }
}

/// <summary>
/// Throwaway spike for "Drawing the timeline in Avalonia". Modes:
///   --snapshot out.png [--hover X,Y] [--naive] [--density D]   headless Skia render of the timeline (board window 9:30–12:30)
///   --bench [--density D]                                        headless frame-cost measurements
///   (no mode)  real window: plays the playhead at 1×; --zoom-loop, --naive, --cache, --video FILE, --seconds N
/// </summary>
public static class Program
{
    const double BoardStart = 570_000, BoardEnd = 750_000, BoardPlayhead = 602_400;

    [STAThread]
    public static int Main(string[] args)
    {
        var density = Opt(args, "--density", 1.0);
        if (Has(args, "--snapshot")) return Snapshot(Arg(args, "--snapshot")!, density, Arg(args, "--hover"), Has(args, "--naive"));
        if (Has(args, "--bench")) return Bench(density);
        return BuildAvaloniaApp().AfterSetup(_ => Live(args, density)).StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var b = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
        // As in #18: llvmpipe is blacklisted for GLX, so force EGL for Xvfb/sway runs.
        if (Environment.GetEnvironmentVariable("POC_X11_GL") == "egl")
            b = b.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Egl] });
        if (Environment.GetEnvironmentVariable("POC_X11_GL") == "sw")
            b = b.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
        return b;
    }

    static AppBuilder BuildHeadless() =>
        AppBuilder.Configure<App>().UseSkia().UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont();

    static (Window, TimelineView) MakeWindow(TimelineModel model, bool layered, double width, double height)
    {
        var view = new TimelineView(model, new IconAtlas(), layered);
        var w = new Window { Width = width, Height = height, Content = view, Background = Ui.Ground };
        return (w, view);
    }

    // ---------- snapshot ----------

    static int Snapshot(string path, double density, string? hover, bool naive)
    {
        BuildHeadless().SetupWithoutStarting();
        var model = Synthetic.Create(density);
        var (win, view) = MakeWindow(model, !naive, 1280, model.Rows.Sum(r => r.Height));
        // Tooltips are popups (separate top-levels); put them in the window's overlay layer so the capture includes them.
        ToolTip.SetShouldUseOverlayLayer(view.Plot, true);
        win.Show();
        view.SetWindow(BoardStart, BoardEnd);
        view.SetPlayhead(BoardPlayhead);
        Dispatcher.UIThread.RunJobs();
        if (hover is not null)
        {
            var xy = hover.Split(',').Select(double.Parse).ToArray();
            win.MouseMove(new Point(xy[0], xy[1]));
            Dispatcher.UIThread.RunJobs();
            // Let the show-delay timer elapse.
            var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 2;
            while (Stopwatch.GetTimestamp() < until) { Thread.Sleep(20); Dispatcher.UIThread.RunJobs(); }
        }
        var frame = win.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame");
        frame.Save(path);
        Console.WriteLine($"wrote {path} ({frame.PixelSize.Width}x{frame.PixelSize.Height}); marks in model {model.MarkCount}, drawn {view.Canvas.LastMarksDrawn}, render {view.Canvas.LastRenderMs:0.00} ms");
        return 0;
    }

    // ---------- headless bench ----------

    static int Bench(double density)
    {
        BuildHeadless().SetupWithoutStarting();
        var model = Synthetic.Create(density);
        Console.WriteLine($"density {density}: {model.MarkCount} marks in the Run, timeline {model.Rows.Sum(r => r.Height)} px tall, 1280 px window (1110 px plot)");
        Console.WriteLine("scenario | window | marks drawn | Render() ms median/p95 | frame ms median/p95 (Render + compose + CPU raster)");

        Run("warm-up (discarded)", 180_000, layered: true, cache: false, (v, i) => { var s = 300_000 + i * 200.0; v.SetWindow(s, s + 180_000); });
        Run("idle frame (nothing changed)", 180_000, layered: true, cache: false, (v, i) => { });
        foreach (var spanMin in new[] { 3.0, 10.0, 28.0 })
        {
            var span = Math.Min(spanMin * 60_000, model.DurationMs);
            Run($"pan/zoom (static layer re-rendered)", span, layered: true, cache: false, (v, i) =>
            { var s = 300_000 + i * span / 1110; v.SetWindow(s, s + span); });
            Run($"playhead, layered", span, layered: true, cache: false, (v, i) => v.SetPlayhead(BoardStart + 5_000 + i * 16.7));
            Run($"playhead, layered + BitmapCache", span, layered: true, cache: true, (v, i) => v.SetPlayhead(BoardStart + 5_000 + i * 16.7));
            Run($"playhead, single layer (naive)", span, layered: false, cache: false, (v, i) => v.SetPlayhead(BoardStart + 5_000 + i * 16.7));
        }

        // Hit testing cost.
        {
            var (win, view) = MakeWindow(model, true, 1280, model.Rows.Sum(r => r.Height));
            win.Show();
            view.SetWindow(BoardStart, BoardEnd);
            Dispatcher.UIThread.RunJobs();
            var rng = new Random(1);
            var hits = 0;
            var sw = Stopwatch.StartNew();
            const int n = 200_000;
            for (var i = 0; i < n; i++)
                if (view.Canvas.HitTest(new Point(rng.NextDouble() * 1110, rng.NextDouble() * view.Canvas.Bounds.Height)) is not null) hits++;
            Console.WriteLine($"hit test: {sw.Elapsed.TotalMilliseconds * 1000 / n:0.00} µs per lookup ({hits * 100.0 / n:0}% of random points hit a mark)");
            win.Close();
        }
        return 0;

        void Run(string name, double span, bool layered, bool cache, Action<TimelineView, int> step)
        {
            var (win, view) = MakeWindow(model, layered, 1280, model.Rows.Sum(r => r.Height));
            if (cache) view.Canvas.CacheMode = new BitmapCache();
            win.Show();
            view.SetWindow(BoardStart, BoardStart + span);
            view.SetPlayhead(BoardStart + 5_000);
            for (var i = 0; i < 5; i++) Frame();
            var frames = new List<double>();
            var renders = new List<double>();
            for (var i = 0; i < 240; i++)
            {
                var before = view.Canvas.Renders;
                var t0 = Stopwatch.GetTimestamp();
                step(view, i);
                Frame();
                frames.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                renders.Add(view.Canvas.Renders > before ? view.Canvas.LastRenderMs : 0);
            }
            Console.WriteLine($"{name} | {span / 60_000:0.#} min | {view.Canvas.LastMarksDrawn} | {P(renders, 50):0.00}/{P(renders, 95):0.00} | {P(frames, 50):0.00}/{P(frames, 95):0.00}");
            win.Close();
        }

        static void Frame()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    static double P(List<double> xs, int pct) { var s = xs.Order().ToArray(); return s[Math.Min(s.Length - 1, s.Length * pct / 100)]; }

    // ---------- live window ----------

    static void Live(string[] args, double density)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var model = Synthetic.Create(density);
            var naive = Has(args, "--naive");
            var view = new TimelineView(model, new IconAtlas(), !naive);
            if (Has(args, "--cache")) view.Canvas.CacheMode = new BitmapCache();
            var root = new DockPanel { Background = Ui.Ground };
            DockPanel.SetDock(view, Avalonia.Controls.Dock.Bottom);
            root.Children.Add(view);
            Control top = Arg(args, "--video") is { } video
                ? new MpvGlView { Path = video }
                : new Border { Background = new LinearGradientBrush { GradientStops = { new(Color.Parse("#1d2a30"), 0), new(Color.Parse("#0b0f11"), 1) } } };
            root.Children.Add(top);
            var win = new Window { Width = 1280, Height = 720, Content = root, Title = "timeline spike" };
            win.Show();
            view.SetWindow(BoardStart, BoardEnd);

            var zoomLoop = Has(args, "--zoom-loop");
            var still = Has(args, "--still");
            var seconds = Opt(args, "--seconds", 0.0);
            var proc = Process.GetCurrentProcess();
            var clock = Stopwatch.StartNew();
            var playhead = BoardStart;
            long last = 0, frames = 0, totalFrames = 0;
            int renders0 = 0, seenRenders = 0;
            var cpu0 = proc.TotalProcessorTime;
            double renderMsSum = 0;
            var summary = new List<string>();
            var zoomIn = true;

            void Tick(TimeSpan _)
            {
                var now = clock.ElapsedMilliseconds;
                if (!still) playhead += now - last;
                last = now;
                if (playhead > model.DurationMs - 1_000) playhead = 30_000;
                view.SetPlayhead(playhead);
                frames++; totalFrames++;
                if (view.Canvas.Renders != seenRenders) { renderMsSum += view.Canvas.LastRenderMs; seenRenders = view.Canvas.Renders; }
                if (zoomLoop && now / 700 % 2 == (zoomIn ? 1 : 0))
                {
                    zoomIn = !zoomIn;
                    var c = playhead;
                    if (zoomIn) view.ZoomTo(c - 60_000, c + 60_000); else view.ZoomTo(c - 300_000, c + 300_000);
                }
                win.RequestAnimationFrame(Tick);
            }
            win.RequestAnimationFrame(Tick);

            var stats = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            var lastStat = Stopwatch.StartNew();
            stats.Tick += (_, _) =>
            {
                proc.Refresh();
                var cpu = (proc.TotalProcessorTime - cpu0).TotalMilliseconds / lastStat.Elapsed.TotalMilliseconds * 100;
                var r = view.Canvas.Renders - renders0;
                var line = $"fps {frames / lastStat.Elapsed.TotalSeconds:0.0} | static-layer renders {r} | avg Render {(r == 0 ? 0 : renderMsSum / r):0.00} ms | CPU {cpu:0}% (of one core)";
                Console.WriteLine(line);
                summary.Add(line);
                frames = 0; renderMsSum = 0; renders0 = view.Canvas.Renders; cpu0 = proc.TotalProcessorTime; lastStat.Restart();
                if (seconds > 0 && clock.Elapsed.TotalSeconds >= seconds) win.Close();
            };
            stats.Start();
        });
    }

    static bool Has(string[] a, string n) => Array.IndexOf(a, n) >= 0;
    static string? Arg(string[] a, string n) { var i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
    static double Opt(string[] a, string n, double d) => Arg(a, n) is { } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : d;
}
