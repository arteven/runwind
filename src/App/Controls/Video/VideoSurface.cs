using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Runwind.Core.Settings;
using Runwind.Playback.Mpv;

namespace Runwind.App.Controls.Video;

/// <summary>
/// Where Footage is drawn: mpv's video over a plain dark placeholder. The placeholder is always there,
/// so a headless render (which can't draw video) still shows the panel, and the panel stays put while
/// libmpv is missing or has not started drawing.
/// </summary>
public sealed class VideoSurface : Panel
{
    // Both are inherited, so that the window sets them once for every surface under it.
    public static readonly AttachedProperty<MpvFootagePlayer?> PlayerProperty =
        AvaloniaProperty.RegisterAttached<VideoSurface, Control, MpvFootagePlayer?>("Player", inherits: true);

    public static readonly AttachedProperty<VideoRenderMode> RenderModeProperty =
        AvaloniaProperty.RegisterAttached<VideoSurface, Control, VideoRenderMode>("RenderMode", VideoRenderModes.Default, inherits: true);

    /// <summary>The video band's colour, from the design boards.</summary>
    public static readonly Color PlaceholderColor = Color.Parse("#08090a");

    private Control? _surface;

    public VideoSurface() => Children.Add(new Border { Background = new SolidColorBrush(PlaceholderColor) });

    /// <summary>The player whose video this draws. Null draws only the placeholder.</summary>
    public MpvFootagePlayer? Player
    {
        get => GetValue(PlayerProperty);
        set => SetValue(PlayerProperty, value);
    }

    /// <summary>How the video is drawn. The software fallback is a setting from day one.</summary>
    public VideoRenderMode RenderMode
    {
        get => GetValue(RenderModeProperty);
        set => SetValue(RenderModeProperty, value);
    }

    /// <summary>Frames drawn so far and why drawing failed, for the video check.</summary>
    internal IVideoRenderSurface? Surface => _surface as IVideoRenderSurface;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlayerProperty || change.Property == RenderModeProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        if (_surface is not null)
        {
            Children.Remove(_surface);
            _surface = null;
        }

        if (Player is not { } player)
        {
            return;
        }

        _surface = RenderMode == VideoRenderMode.Software
            ? new MpvSoftwareSurface(player)
            : new MpvOpenGlSurface(player);
        Children.Add(_surface);
        _ = FallBackIfOpenGlCannotBeShownAsync(player);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Player is { } player)
        {
            _ = FallBackIfOpenGlCannotBeShownAsync(player);
        }
    }

    // A window that is drawn in software (no usable GPU, a virtual machine) can't show an OpenGL
    // surface: it stays black and only Avalonia's trace says so. Then the software surface draws.
    // Nothing waits for it, so whatever goes wrong ends here, in the fallback.
    private async Task FallBackIfOpenGlCannotBeShownAsync(MpvFootagePlayer player)
    {
        if (_surface is not MpvOpenGlSurface openGl || ElementComposition.GetElementVisual(this)?.Compositor is not { } compositor)
        {
            return;
        }

        string problem;
        try
        {
            if (await compositor.TryGetCompositionGpuInterop() is not null)
            {
                return;
            }

            problem = "the window can't share an OpenGL surface";
        }
        catch (Exception ex)
        {
            player.LogOpenGlFailure(ex);
            problem = $"asking the window for OpenGL failed: {ex.Message}";
        }

        // Still the same surface: nothing rebuilt it while the answer was on its way.
        if (ReferenceEquals(_surface, openGl))
        {
            Children.Remove(openGl);
            _surface = new MpvSoftwareSurface(player, problem);
            Children.Add(_surface);
        }
    }
}
