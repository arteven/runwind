using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Runwind.App.Views;

public partial class ReplayView : UserControl
{
    // The video band is this high in a window of the boards' size, and takes half of what a bigger one adds.
    private const double BandHeight = 252;
    private const double BandHeightAt = 696;
    private const double SmallestBand = 180;

    public ReplayView()
    {
        InitializeComponent();

        // The attach block goes when the timeline takes its place, and the field in it may have had the keys.
        AttachBlock.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && e.NewValue is false)
            {
                Dispatcher.UIThread.Post(() => Focus());
            }
        };
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var height = Math.Round(Math.Max(SmallestBand, BandHeight + ((e.NewSize.Height - BandHeightAt) / 2)));
        VideoBand.Height = height;
        VideoHost.Width = Math.Round(height * 16 / 9);
    }

    // Choosing Footage closes the picker, and the keys go on working. Posted: a button raises Click
    // before it runs its command, and a picker closed here would take the command away with it.
    private void OnFootageChosen(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        FootagePicker.Flyout?.Hide();
        Focus();
    });

    // The keys work as soon as the screen is up, without a click to focus it first.
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
    }
}
