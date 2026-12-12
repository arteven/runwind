using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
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
    }
}
