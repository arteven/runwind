using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Runwind.App.Views;

public partial class ReplayView : UserControl
{
    public ReplayView()
    {
        InitializeComponent();
    }

    // The keys work as soon as the screen is up, without a click to focus it first.
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
    }
}
