using Avalonia.Controls;

namespace VisualCheck;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // VISUALCHECK_VIDEO_MODE=gl|sw picks the libmpv render path (default: none, placeholder only).
        switch (Environment.GetEnvironmentVariable("VISUALCHECK_VIDEO_MODE"))
        {
            case "gl": GlVideo.IsVisible = true; break;
            case "sw": SwVideo.IsVisible = true; break;
        }
    }
}
