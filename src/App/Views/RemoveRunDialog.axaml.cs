using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Runwind.App.Views;

public partial class RemoveRunDialog : UserControl
{
    public RemoveRunDialog() => InitializeComponent();

    // The keys are the dialog's as soon as it is up, on Cancel, which changes nothing. Posted at the lowest priority a
    // focus is moved at, so that the menu it was chosen from has closed and doesn't take the focus back.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => RemoveCancel.Focus(), DispatcherPriority.Input);
    }
}
